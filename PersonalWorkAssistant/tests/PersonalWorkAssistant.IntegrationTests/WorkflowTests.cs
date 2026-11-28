using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PersonalWorkAssistant.IntegrationTests;

/// <summary>End-to-end API flows against a real (temporary) SQLite database created by the EF migration.</summary>
public class WorkflowTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private HttpClient NewClient()
    {
        var c = factory.CreateClient();
        c.DefaultRequestHeaders.Add("X-Time-Zone", "UTC");
        return c;
    }

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
    private static string Days(int n) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(n).ToString("yyyy-MM-dd");

    private static async Task<JsonElement> Read(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static object TaskBody(string title, string status = "NotStarted", string priority = "Medium", string? due = null,
        string? category = null, string[]? tags = null) => new
    {
        title, status, priority, dueDate = due, categoryName = category, tags = tags ?? Array.Empty<string>(),
    };

    [Fact]
    public async Task Creating_a_task_stores_category_tags_and_history()
    {
        var c = NewClient();
        var t = await Read(await c.PostAsJsonAsync("/api/tasks", TaskBody("Write report", "InProgress", "High", Days(2), "Reporting", ["alpha", "Beta"])));

        Assert.Equal("Reporting", t.GetProperty("categoryName").GetString());
        Assert.Equal(["alpha", "Beta"], t.GetProperty("tags").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.False(t.GetProperty("isOverdue").GetBoolean());

        var id = t.GetProperty("id").GetInt32();
        var history = await Read(await c.GetAsync($"/api/tasks/{id}/history"));
        var fields = history.EnumerateArray().Select(h => h.GetProperty("field").GetString()).ToArray();
        Assert.Contains("Created", fields);
        Assert.Contains("Status", fields); // initial non-default status is recorded for later reporting
    }

    [Fact]
    public async Task Status_changes_set_and_clear_completion_date_and_write_history()
    {
        var c = NewClient();
        var id = (await Read(await c.PostAsJsonAsync("/api/tasks", TaskBody("Ship it")))).GetProperty("id").GetInt32();

        var done = await Read(await c.PatchAsJsonAsync($"/api/tasks/{id}/status", new { status = "Completed" }));
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, done.GetProperty("completedAt").ValueKind);

        var reopened = await Read(await c.PatchAsJsonAsync($"/api/tasks/{id}/status", new { status = "InProgress" }));
        Assert.Equal(JsonValueKind.Null, reopened.GetProperty("completedAt").ValueKind);

        var history = await Read(await c.GetAsync($"/api/tasks/{id}/history"));
        Assert.Equal(3, history.GetArrayLength()); // Created + 2 status changes
        Assert.Equal("Status", history[0].GetProperty("field").GetString());
        Assert.Equal("InProgress", history[0].GetProperty("newValue").GetString());
    }

    [Fact]
    public async Task Overdue_and_today_views_filter_correctly_and_exclude_completed()
    {
        var c = NewClient();
        var tag = $"view-{Guid.NewGuid():N}"[..12];
        await c.PostAsJsonAsync("/api/tasks", TaskBody("late", due: Days(-3), tags: [tag]));
        await c.PostAsJsonAsync("/api/tasks", TaskBody("now", due: Today, tags: [tag]));
        await c.PostAsJsonAsync("/api/tasks", TaskBody("soon", due: Days(5), tags: [tag]));
        await c.PostAsJsonAsync("/api/tasks", TaskBody("late but done", "Completed", due: Days(-3), tags: [tag]));

        async Task<string[]> Titles(string view) =>
            (await Read(await c.GetAsync($"/api/tasks?view={view}&tag={tag}"))).EnumerateArray().Select(x => x.GetProperty("title").GetString()!).ToArray();

        Assert.Equal(["late"], await Titles("Overdue"));
        Assert.Equal(["now"], await Titles("Today"));
        Assert.Equal(["soon"], await Titles("Upcoming"));
    }

    [Fact]
    public async Task Sorting_by_priority_puts_critical_first_and_no_due_date_last_for_due_sort()
    {
        var c = NewClient();
        var tag = $"sort-{Guid.NewGuid():N}"[..12];
        await c.PostAsJsonAsync("/api/tasks", TaskBody("low", priority: "Low", tags: [tag]));
        await c.PostAsJsonAsync("/api/tasks", TaskBody("crit", priority: "Critical", due: Days(9), tags: [tag]));
        await c.PostAsJsonAsync("/api/tasks", TaskBody("med", priority: "Medium", due: Days(1), tags: [tag]));

        var byPriority = (await Read(await c.GetAsync($"/api/tasks?sort=Priority&tag={tag}"))).EnumerateArray().Select(x => x.GetProperty("title").GetString()!).ToArray();
        Assert.Equal(["crit", "med", "low"], byPriority);

        var byDue = (await Read(await c.GetAsync($"/api/tasks?sort=DueDate&desc=false&tag={tag}"))).EnumerateArray().Select(x => x.GetProperty("title").GetString()!).ToArray();
        Assert.Equal(["med", "crit", "low"], byDue);
    }

    [Fact]
    public async Task Invalid_task_returns_400_with_field_errors()
    {
        var response = await NewClient().PostAsJsonAsync("/api/tasks", new { title = "", status = "NotStarted", priority = "Low", startDate = Days(5), dueDate = Days(1) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await Read2(response);
        var errors = body.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Title", out _));
        Assert.True(errors.TryGetProperty("DueDate", out _));
    }

    private static async Task<JsonElement> Read2(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();

    [Fact]
    public async Task Deleted_tasks_disappear_but_return_404_on_get()
    {
        var c = NewClient();
        var id = (await Read(await c.PostAsJsonAsync("/api/tasks", TaskBody("temp")))).GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/tasks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/tasks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/tasks/{id}/history")).StatusCode);
    }

    [Fact]
    public async Task Task_cannot_depend_on_itself_or_form_a_cycle()
    {
        var c = NewClient();
        var a = (await Read(await c.PostAsJsonAsync("/api/tasks", TaskBody("A")))).GetProperty("id").GetInt32();
        var b = (await Read(await c.PostAsJsonAsync("/api/tasks", new { title = "B", status = "NotStarted", priority = "Low", dependsOnTaskId = a }))).GetProperty("id").GetInt32();

        var self = await c.PutAsJsonAsync($"/api/tasks/{a}", new { title = "A", status = "NotStarted", priority = "Low", dependsOnTaskId = a });
        var cycle = await c.PutAsJsonAsync($"/api/tasks/{a}", new { title = "A", status = "NotStarted", priority = "Low", dependsOnTaskId = b });

        Assert.Equal(HttpStatusCode.Conflict, self.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, cycle.StatusCode);
    }

    [Fact]
    public async Task Notes_can_be_linked_to_tasks_searched_and_filtered_by_date()
    {
        var c = NewClient();
        var taskId = (await Read(await c.PostAsJsonAsync("/api/tasks", TaskBody("Registration API")))).GetProperty("id").GetInt32();
        var marker = $"zebra{Guid.NewGuid():N}"[..14];

        var note = await Read(await c.PostAsJsonAsync("/api/notes", new { content = $"Finished {marker} integration", noteDate = "2026-03-02", taskIds = new[] { taskId } }));
        var noteId = note.GetProperty("id").GetInt32();
        Assert.Equal("Registration API", note.GetProperty("tasks")[0].GetProperty("title").GetString());

        Assert.Equal(1, (await Read(await c.GetAsync($"/api/notes?q={marker}"))).GetArrayLength());
        Assert.Equal(1, (await Read(await c.GetAsync($"/api/notes?date=2026-03-02&taskId={taskId}"))).GetArrayLength());
        Assert.Equal(0, (await Read(await c.GetAsync($"/api/notes?date=2026-03-03&q={marker}"))).GetArrayLength());
        Assert.Contains(noteId, (await Read(await c.GetAsync($"/api/tasks/{taskId}"))).GetProperty("noteIds").EnumerateArray().Select(x => x.GetInt32()));

        // unlink via update
        var updated = await Read(await c.PutAsJsonAsync($"/api/notes/{noteId}", new { content = "changed", taskIds = Array.Empty<int>() }));
        Assert.Equal(0, updated.GetProperty("tasks").GetArrayLength());
    }

    [Fact]
    public async Task Linking_a_note_to_an_unknown_task_is_rejected()
    {
        var r = await NewClient().PostAsJsonAsync("/api/notes", new { content = "x", taskIds = new[] { 987654 } });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
    }

    [Fact]
    public async Task Blocker_lifecycle_open_resolve_reopen()
    {
        var c = NewClient();
        var taskId = (await Read(await c.PostAsJsonAsync("/api/tasks", TaskBody("Blocked work", "Blocked")))).GetProperty("id").GetInt32();
        var b = await Read(await c.PostAsJsonAsync("/api/blockers", new { title = "Waiting on API spec", taskId, status = "Open", impact = "Cannot start" }));
        var id = b.GetProperty("id").GetInt32();
        Assert.Equal("Blocked work", b.GetProperty("taskTitle").GetString());

        var open = await Read(await c.GetAsync("/api/blockers?openOnly=true"));
        Assert.Contains(id, open.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));

        var resolved = await Read(await c.PatchAsJsonAsync($"/api/blockers/{id}/resolve", new { resolutionNotes = "Spec received" }));
        Assert.Equal("Resolved", resolved.GetProperty("status").GetString());
        Assert.Equal("Spec received", resolved.GetProperty("resolutionNotes").GetString());
        Assert.NotEqual(JsonValueKind.Null, resolved.GetProperty("resolvedAt").ValueKind);
        Assert.DoesNotContain(id, (await Read(await c.GetAsync("/api/blockers?openOnly=true"))).EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));

        var reopened = await Read(await c.PutAsJsonAsync($"/api/blockers/{id}", new { title = "Waiting on API spec", taskId, status = "Open" }));
        Assert.Equal(JsonValueKind.Null, reopened.GetProperty("resolvedAt").ValueKind);
    }

    [Fact]
    public async Task Dashboard_reflects_real_data()
    {
        var c = NewClient();
        await c.PostAsJsonAsync("/api/tasks", TaskBody("dash-overdue", "InProgress", "Critical", Days(-1)));
        var doneId = (await Read(await c.PostAsJsonAsync("/api/tasks", TaskBody("dash-done")))).GetProperty("id").GetInt32();
        await c.PatchAsJsonAsync($"/api/tasks/{doneId}/status", new { status = "Completed" });
        await c.PostAsJsonAsync("/api/blockers", new { title = "dash-blocker", status = "Open" });
        await c.PostAsJsonAsync("/api/notes", new { content = "dash note" });

        var d = await Read(await c.GetAsync("/api/dashboard"));
        var stats = d.GetProperty("stats");

        Assert.True(stats.GetProperty("total").GetInt32() >= 2);
        Assert.True(stats.GetProperty("completed").GetInt32() >= 1);
        Assert.True(stats.GetProperty("overdue").GetInt32() >= 1);
        Assert.True(stats.GetProperty("highPriority").GetInt32() >= 1);
        Assert.True(stats.GetProperty("openBlockers").GetInt32() >= 1);
        Assert.Equal(7, d.GetProperty("weeklyCompletion").GetArrayLength());
        Assert.Equal(Today, d.GetProperty("weeklyCompletion")[6].GetProperty("date").GetString());
        Assert.True(d.GetProperty("weeklyCompletion")[6].GetProperty("completed").GetInt32() >= 1);
        Assert.Equal(4, d.GetProperty("statusDistribution").GetArrayLength());
        Assert.Contains("dash-overdue", d.GetProperty("todaysFocus").EnumerateArray().Select(x => x.GetProperty("title").GetString()));
        Assert.True(d.GetProperty("recentActivity").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Search_finds_across_tasks_notes_and_blockers_and_escapes_wildcards()
    {
        var c = NewClient();
        var m = $"qx{Guid.NewGuid():N}"[..10];
        await c.PostAsJsonAsync("/api/tasks", TaskBody($"task {m}"));
        await c.PostAsJsonAsync("/api/notes", new { content = $"note {m}" });
        await c.PostAsJsonAsync("/api/blockers", new { title = $"blocker {m}", status = "Open" });

        var r = await Read(await c.GetAsync($"/api/search?q={m}"));
        Assert.Equal(1, r.GetProperty("tasks").GetArrayLength());
        Assert.Equal(1, r.GetProperty("notes").GetArrayLength());
        Assert.Equal(1, r.GetProperty("blockers").GetArrayLength());

        var wildcard = await Read(await c.GetAsync("/api/search?q=%25"));
        Assert.Equal(0, wildcard.GetProperty("tasks").GetArrayLength()); // a literal '%' matches nothing here
    }
}
