using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PersonalWorkAssistant.Application.AI;

namespace PersonalWorkAssistant.IntegrationTests;

/// <summary>AI features end to end through the real API, services and database, with a scripted stand-in for the model.</summary>
public class AiWorkflowTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    private HttpClient NewClient()
    {
        factory.Ai.Reset();
        var c = factory.CreateClient();
        c.DefaultRequestHeaders.Add("X-Time-Zone", "UTC");
        return c;
    }

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");

    private static async Task<JsonElement> Json(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"expected {expected} but got {(int)r.StatusCode}: {text}");
        return string.IsNullOrEmpty(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task<int> CreateTask(HttpClient c, string title, string status = "NotStarted", string priority = "Medium", string? due = null) =>
        (await Json(await c.PostAsJsonAsync("/api/tasks", new { title, status, priority, dueDate = due }), HttpStatusCode.Created)).GetProperty("id").GetInt32();

    private static string Facts(AiCompletionRequest r) => r.Messages.Last().Content;

    /// <summary>Body of a "## heading" section in a generated report.</summary>
    private static string SectionOf(string md, string heading)
    {
        var start = md.IndexOf("## " + heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"missing section '{heading}'");
        start += heading.Length + 3;
        var end = md.IndexOf("\n## ", start, StringComparison.Ordinal);
        return md[start..(end < 0 ? md.Length : end)];
    }

    // ------------------------------------------------ note -> tasks (review before saving)

    private const string NoteText = "Today I completed the registration API integration. I also investigated an issue with address validation. " +
                                    "I need to discuss the API response handling with the team tomorrow. The dashboard API is still pending.";

    private const string ModelJson = """
        {"tasks":[
          {"title":"Complete registration API integration","status":"Completed","priority":"High","dueDate":null,"evidence":"Today I completed the registration API integration."},
          {"title":"Investigate address validation issue","status":"InProgress","priority":"Medium","dueDate":"2026-12-25","evidence":"I also investigated an issue with address validation."},
          {"title":"Launch Mars colony programme","status":"NotStarted","priority":"Critical","evidence":"Not in the note."}],
         "blockers":[],
         "followUps":[{"title":"Discuss API response handling with the team","dueDate":"%TOMORROW%","evidence":"I need to discuss the API response handling with the team tomorrow."}]}
        """;

    [Fact]
    public async Task Extraction_returns_a_validated_draft_and_saves_nothing_until_confirmed()
    {
        var c = NewClient();
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1).ToString("yyyy-MM-dd");
        factory.Ai.Handler = _ => ModelJson.Replace("%TOMORROW%", tomorrow);
        var note = await Json(await c.PostAsJsonAsync("/api/notes", new { content = NoteText, noteDate = Today }), HttpStatusCode.Created);
        var noteId = note.GetProperty("id").GetInt32();
        var before = (await Json(await c.GetAsync("/api/tasks"))).GetArrayLength();

        var draft = await Json(await c.PostAsync($"/api/notes/{noteId}/extract", null));

        var tasks = draft.GetProperty("tasks").EnumerateArray().ToList();
        Assert.Equal(3, tasks.Count);                                                   // the invented "Mars" task was discarded
        Assert.DoesNotContain(tasks, t => t.GetProperty("title").GetString()!.Contains("Mars"));
        Assert.All(tasks.Take(2), t => Assert.Equal(JsonValueKind.Null, t.GetProperty("priority").ValueKind)); // note states no priorities
        Assert.Equal(JsonValueKind.Null, tasks[1].GetProperty("dueDate").ValueKind);   // invented date dropped
        Assert.Equal(tomorrow, tasks[2].GetProperty("dueDate").GetString());           // "tomorrow" is in the note: kept
        Assert.Equal("followUp", tasks[2].GetProperty("kind").GetString());
        Assert.Contains("discarded", draft.GetProperty("warnings")[0].GetString());

        Assert.Equal(before, (await Json(await c.GetAsync("/api/tasks"))).GetArrayLength()); // nothing was created

        var confirm = await Json(await c.PostAsJsonAsync($"/api/notes/{noteId}/extract/confirm", new
        {
            tasks = new[]
            {
                new { title = "Registration API integration (edited)", description = (string?)null, status = "Completed", priority = "Medium", startDate = (string?)null, dueDate = (string?)null,
                      categoryName = "Backend", tags = new[] { "ai" }, blockerDescription = (string?)null, comments = (string?)null, dependsOnTaskId = (int?)null },
            },
            blockers = Array.Empty<object>(),
        }));

        Assert.Equal(1, confirm.GetProperty("tasks").GetArrayLength());
        Assert.Equal(before + 1, (await Json(await c.GetAsync("/api/tasks"))).GetArrayLength());
        var linked = (await Json(await c.GetAsync("/api/notes?q=registration"))).EnumerateArray().First(n => n.GetProperty("id").GetInt32() == noteId);
        Assert.Equal("Registration API integration (edited)", linked.GetProperty("tasks")[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task Extraction_reports_503_when_local_ai_is_unavailable_and_ordinary_features_still_work()
    {
        var c = NewClient(); // no handler => AI unavailable
        var noteId = (await Json(await c.PostAsJsonAsync("/api/notes", new { content = NoteText }), HttpStatusCode.Created)).GetProperty("id").GetInt32();

        var response = await c.PostAsync($"/api/notes/{noteId}/extract", null);
        var problem = await Json(response, HttpStatusCode.ServiceUnavailable);

        Assert.Equal("Local AI is unavailable", problem.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/tasks")).StatusCode);   // core features unaffected
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/tasks", new { title = "Still works", status = "NotStarted", priority = "Low" })).StatusCode);
    }

    [Fact]
    public async Task Extraction_returns_502_when_the_model_never_produces_valid_json()
    {
        var c = NewClient();
        factory.Ai.Handler = _ => "I'm sorry, I cannot help with that.";
        var noteId = (await Json(await c.PostAsJsonAsync("/api/notes", new { content = NoteText }), HttpStatusCode.Created)).GetProperty("id").GetInt32();

        await Json(await c.PostAsync($"/api/notes/{noteId}/extract", null), HttpStatusCode.BadGateway);

        Assert.Equal(2, factory.Ai.Features.Count); // first attempt + one repair retry
    }

    [Fact]
    public async Task Confirming_invalid_items_is_rejected_before_anything_is_created()
    {
        var c = NewClient();
        var noteId = (await Json(await c.PostAsJsonAsync("/api/notes", new { content = "x" }), HttpStatusCode.Created)).GetProperty("id").GetInt32();
        var before = (await Json(await c.GetAsync("/api/tasks"))).GetArrayLength();

        var response = await c.PostAsJsonAsync($"/api/notes/{noteId}/extract/confirm", new
        {
            tasks = new[] { new { title = "Valid", status = "NotStarted", priority = "Low" }, new { title = "", status = "NotStarted", priority = "Low" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, (await Json(await c.GetAsync("/api/tasks"))).GetArrayLength());
    }

    // ------------------------------------------------------------- prioritisation

    [Fact]
    public async Task Prioritization_recommends_but_only_changes_priority_when_the_user_applies_it()
    {
        var c = NewClient();
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1).ToString("yyyy-MM-dd");
        var overdue = await CreateTask(c, "Overdue report", priority: "Low", due: yesterday);
        var later = await CreateTask(c, "Someday cleanup", priority: "Low");
        factory.Ai.Handler = _ => $$"""{"dailyFocus":"Finish the overdue report.","ranking":[{"taskId":{{overdue}},"reason":"It is overdue.","riskOfDelay":"Stakeholders wait.","suggestedPriority":"High"},{"taskId":777,"reason":"made up"}]}""";

        var result = await Json(await c.PostAsync("/api/ai/prioritize", null));

        var recs = result.GetProperty("recommendations").EnumerateArray().ToList();
        Assert.Equal(overdue, recs[0].GetProperty("taskId").GetInt32());
        Assert.True(recs[0].GetProperty("aiRanked").GetBoolean());
        Assert.Equal("High", recs[0].GetProperty("suggestedPriority").GetString());
        Assert.Contains("Overdue by 1 day", recs[0].GetProperty("facts").EnumerateArray().Select(f => f.GetString()));
        Assert.DoesNotContain(recs, r => r.GetProperty("taskId").GetInt32() == 777);
        Assert.False(recs.First(r => r.GetProperty("taskId").GetInt32() == later).GetProperty("aiRanked").GetBoolean());
        Assert.Equal("Finish the overdue report.", result.GetProperty("dailyFocus").GetString());

        // nothing changed yet
        Assert.Equal("Low", (await Json(await c.GetAsync($"/api/tasks/{overdue}"))).GetProperty("priority").GetString());

        await Json(await c.PostAsJsonAsync("/api/ai/prioritize/apply", new { changes = new[] { new { taskId = overdue, priority = "High" } } }));

        var after = await Json(await c.GetAsync($"/api/tasks/{overdue}"));
        Assert.Equal("High", after.GetProperty("priority").GetString());
        Assert.Equal(yesterday, after.GetProperty("dueDate").GetString()); // due dates are never touched
    }

    // ----------------------------------------------------------------- summaries

    private static string EchoFirstFact(AiCompletionRequest r)
    {
        // A well-behaved "model": echoes a fact from the prompt, plus one invented claim that grounding must remove.
        var lines = Facts(r).Split('\n').Where(l => l.TrimStart().StartsWith("- ")).ToList();
        return (lines.Count > 0 ? lines[0] : "- nothing") + "\n- Increased company revenue by 300 percent through synergy";
    }

    [Fact]
    public async Task Daily_summary_is_built_from_database_facts_and_removes_unsupported_claims()
    {
        var c = NewClient();
        factory.Ai.Handler = EchoFirstFact;
        await CreateTask(c, "Ship registration endpoint", status: "Completed", priority: "High");
        await CreateTask(c, "Write onboarding docs", status: "NotStarted", priority: "Medium");
        await c.PostAsJsonAsync("/api/blockers", new { title = "Waiting for QA sign-off", status = "Open", impact = "Release delayed" });
        await c.PostAsJsonAsync("/api/notes", new { content = "Need to email the vendor about the licence.", noteDate = Today });

        var draft = await Json(await c.PostAsync($"/api/summaries/daily/{Today}/generate", null));
        var md = draft.GetProperty("markdown").GetString()!;

        foreach (var heading in new[] { "## 1. Work completed", "## 2. Work in progress", "## 3. Pending tasks", "## 4. Blockers encountered",
                                        "## 5. Key accomplishments", "## 6. Follow-ups required", "## 7. Suggested priorities for tomorrow" })
            Assert.Contains(heading, md);

        string Section(string name)
        {
            var start = md.IndexOf(name, StringComparison.Ordinal) + name.Length;
            var end = md.IndexOf("\n## ", start, StringComparison.Ordinal);
            return md[start..(end < 0 ? md.Length : end)];
        }

        Assert.Contains("Ship registration endpoint", Section("## 1. Work completed"));
        Assert.Contains("No information recorded.", Section("## 2. Work in progress"));       // nothing in progress => never fabricated
        Assert.Contains("Write onboarding docs", Section("## 3. Pending tasks"));
        Assert.Contains("Waiting for QA sign-off", Section("## 4. Blockers encountered"));
        Assert.DoesNotContain("300 percent", md);                                              // unsupported claim removed
        Assert.DoesNotContain("revenue", md);
        Assert.Contains(draft.GetProperty("sources").EnumerateArray(), s => s.GetProperty("type").GetString() == "task");
    }

    [Fact]
    public async Task Weekly_report_for_a_week_with_no_data_says_no_information_recorded_and_never_calls_the_model()
    {
        var c = NewClient();
        factory.Ai.Handler = _ => "- should never be used";

        var draft = await Json(await c.PostAsync("/api/summaries/weekly/2020-01-08/generate", null));
        var md = draft.GetProperty("markdown").GetString()!;

        Assert.Contains("# Weekly Progress Report — 6 Jan to 12 Jan 2020", md); // normalised to the Monday of that week
        foreach (var h in new[] { "1. Weekly Overview", "2. Completed Work", "3. Work in Progress", "4. Pending Tasks", "5. Blockers and Challenges", "6. Issues Resolved", "7. Key Learnings" })
            Assert.Contains($"## {h}", md);
        Assert.DoesNotContain("should never be used", md);
        Assert.DoesNotContain(factory.Ai.Features, f => f.StartsWith("weekly.overview") || f == "weekly.learnings");
    }

    [Fact]
    public async Task Weekly_report_separates_completed_from_in_progress_work_and_skips_learnings_without_evidence()
    {
        var c = NewClient();
        factory.Ai.Handler = EchoFirstFact;
        await CreateTask(c, "Finish payment webhook", status: "Completed");
        await CreateTask(c, "Refactor billing module", status: "InProgress");
        await c.PostAsJsonAsync("/api/blockers", new { title = "Staging outage", status = "Open" });
        var blockerId = (await Json(await c.PostAsJsonAsync("/api/blockers", new { title = "Missing API key", status = "Open" }), HttpStatusCode.Created)).GetProperty("id").GetInt32();
        await c.PatchAsJsonAsync($"/api/blockers/{blockerId}/resolve", new { resolutionNotes = "Key issued by platform team" });
        await c.PostAsJsonAsync("/api/notes", new { content = "Busy week with deployments.", noteDate = Today });

        var md = (await Json(await c.PostAsync($"/api/summaries/weekly/{Today}/generate", null))).GetProperty("markdown").GetString()!;

        Assert.Contains("Finish payment webhook", SectionOf(md, "2. Completed Work"));
        Assert.DoesNotContain("Refactor billing module", SectionOf(md, "2. Completed Work"));   // in-progress work is not "completed"
        Assert.Contains("Refactor billing module", SectionOf(md, "3. Work in Progress"));
        Assert.DoesNotContain("Finish payment webhook", SectionOf(md, "3. Work in Progress"));
        Assert.Contains("Missing API key — Key issued by platform team", SectionOf(md, "6. Issues Resolved"));
        Assert.Contains("No information recorded.", SectionOf(md, "7. Key Learnings"));        // notes do not mention learning anything
        Assert.DoesNotContain("weekly.learnings", factory.Ai.Features);
    }

    [Fact]
    public async Task Summary_generation_reports_503_when_ai_is_down_but_saved_summaries_remain_available()
    {
        var c = NewClient();
        await CreateTask(c, "Anything completed", status: "Completed");
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/summaries/daily/2021-05-05")).StatusCode);
        await Json(await c.PutAsJsonAsync("/api/summaries/daily/2021-05-05", new { content = "# Saved by hand", model = (string?)null }));

        await Json(await c.PostAsync($"/api/summaries/daily/{Today}/generate", null), HttpStatusCode.ServiceUnavailable);

        var saved = await Json(await c.GetAsync("/api/summaries/daily/2021-05-05"));
        Assert.Equal("# Saved by hand", saved.GetProperty("content").GetString());
    }

    [Fact]
    public async Task Summaries_can_be_edited_and_saved_per_day_and_per_week()
    {
        var c = NewClient();

        var d1 = await Json(await c.PutAsJsonAsync("/api/summaries/daily/2022-03-02", new { content = "first", model = "m1" }));
        var d2 = await Json(await c.PutAsJsonAsync("/api/summaries/daily/2022-03-02", new { content = "second" }));
        var w = await Json(await c.PutAsJsonAsync("/api/summaries/weekly/2022-03-04", new { content = "week text" })); // Friday -> Monday 2022-02-28

        Assert.Equal("second", d2.GetProperty("content").GetString());
        Assert.Equal("m1", d2.GetProperty("model").GetString());       // model of the original draft is kept
        Assert.Equal("2022-02-28", w.GetProperty("date").GetString());
        Assert.Equal("week text", (await Json(await c.GetAsync("/api/summaries/weekly/2022-03-01"))).GetProperty("content").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/summaries/daily/2022-03-03", new { content = "" })).StatusCode);
    }

    [Fact]
    public async Task Pdf_export_renders_markdown_to_a_pdf_document()
    {
        var c = NewClient();

        var response = await c.PostAsJsonAsync("/api/summaries/export/pdf", new
        {
            title = "End-of-Day Summary",
            markdown = "# Report\n\n## 1. Work completed\n\n- **Shipped** the endpoint\n- _Reviewed_ docs\n\nNo information recorded.",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 1000);
    }

    // ---------------------------------------------------------------------- chat

    private static async Task<JsonElement> Ask(HttpClient c, string q) =>
        await Json(await c.PostAsJsonAsync("/api/chat", new { question = q }));

    [Fact]
    public async Task Exact_questions_are_answered_from_the_database_without_calling_the_model()
    {
        var c = NewClient();
        factory.Ai.Handler = _ => "SHOULD NOT BE USED";
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2).ToString("yyyy-MM-dd");
        var t = await CreateTask(c, "Chat overdue item", due: yesterday);
        await CreateTask(c, "Chat pending item");
        await c.PostAsJsonAsync("/api/blockers", new { title = "Chat blocker item", status = "Open" });

        var overdue = await Ask(c, "Which tasks are overdue?");
        var pending = await Ask(c, "What tasks are still pending?");
        var blockers = await Ask(c, "What blockers do I currently have?");

        Assert.Equal("database", overdue.GetProperty("mode").GetString());
        Assert.False(overdue.GetProperty("aiUsed").GetBoolean());
        Assert.Contains("Chat overdue item", overdue.GetProperty("answer").GetString());
        Assert.Contains("overdue by 2 day", overdue.GetProperty("answer").GetString());
        Assert.Contains(overdue.GetProperty("sources").EnumerateArray(), s => s.GetProperty("id").GetInt32() == t && s.GetProperty("type").GetString() == "task");
        Assert.Contains("Chat pending item", pending.GetProperty("answer").GetString());
        Assert.Contains("Chat blocker item", blockers.GetProperty("answer").GetString());
        Assert.Empty(factory.Ai.Features);
    }

    [Fact]
    public async Task What_did_i_work_on_is_a_database_query_for_the_requested_day_only()
    {
        var c = NewClient();
        await CreateTask(c, "Finished today chat task", status: "Completed");
        await c.PostAsJsonAsync("/api/notes", new { content = "Old note from last year", noteDate = "2024-01-02" });

        var today = await Ask(c, "What did I work on today?");
        var other = await Ask(c, "What did I work on 2024-01-02?");

        Assert.Contains("Finished today chat task", today.GetProperty("answer").GetString());
        Assert.DoesNotContain("Old note", today.GetProperty("answer").GetString());
        Assert.Contains("Old note from last year", other.GetProperty("answer").GetString());
        Assert.DoesNotContain("Finished today chat task", other.GetProperty("answer").GetString());
    }

    [Fact]
    public async Task Open_ended_questions_search_saved_notes_and_cite_them()
    {
        var c = NewClient();
        var noteId = (await Json(await c.PostAsJsonAsync("/api/notes", new { content = "The payment gateway timeout was caused by a stale connection pool.", noteDate = Today }), HttpStatusCode.Created)).GetProperty("id").GetInt32();
        factory.Ai.Handler = r => Facts(r).Contains($"[N{noteId}]") ? $"A stale connection pool caused the gateway timeout [N{noteId}]." : "unrelated";

        var answer = await Ask(c, "What did I note about the gateway timeout?");

        Assert.Equal("keyword", answer.GetProperty("mode").GetString());   // no embedding model in tests => keyword fallback
        Assert.True(answer.GetProperty("aiUsed").GetBoolean());
        Assert.Contains("stale connection pool", answer.GetProperty("answer").GetString());
        Assert.Contains(answer.GetProperty("sources").EnumerateArray(), s => s.GetProperty("id").GetInt32() == noteId && s.GetProperty("type").GetString() == "note");
    }

    [Fact]
    public async Task Task_lists_status_breakdown_and_filters_come_from_the_database_without_the_model()
    {
        var c = NewClient();
        factory.Ai.Handler = _ => "SHOULD NOT BE USED";
        await CreateTask(c, "Lister crit alpha", status: "InProgress", priority: "Critical");
        await CreateTask(c, "Lister blocked beta", status: "Blocked", priority: "Low");
        await CreateTask(c, "Lister done gamma", status: "Completed", priority: "Critical");
        await CreateTask(c, "Lister new delta", status: "NotStarted", priority: "Medium");

        var all = (await Ask(c, "show my tasks")).GetProperty("answer").GetString()!;
        var breakdown = (await Ask(c, "show my tasks status wise")).GetProperty("answer").GetString()!;
        var progress = (await Ask(c, "which tasks are in progress?")).GetProperty("answer").GetString()!;
        var blocked = (await Ask(c, "blocked tasks")).GetProperty("answer").GetString()!;
        var done = (await Ask(c, "show completed tasks")).GetProperty("answer").GetString()!;
        var critical = await Ask(c, "show critical tasks");

        foreach (var title in new[] { "Lister crit alpha", "Lister blocked beta", "Lister done gamma", "Lister new delta" })
        {
            Assert.Contains(title, all);
            Assert.Contains(title, breakdown);
        }
        Assert.Contains("In progress: **", breakdown);
        Assert.Contains("**Completed**", breakdown);
        Assert.Contains("Lister crit alpha", progress);
        Assert.DoesNotContain("Lister new delta", progress);
        Assert.Contains("Lister blocked beta", blocked);
        Assert.DoesNotContain("Lister crit alpha", blocked);
        Assert.Contains("Lister done gamma", done);
        Assert.DoesNotContain("Lister new delta", done);

        var critText = critical.GetProperty("answer").GetString()!;
        Assert.Contains("Lister crit alpha", critText);
        Assert.DoesNotContain("Lister done gamma", critText);          // finished work is no longer a priority
        Assert.DoesNotContain("Lister new delta", critText);
        Assert.Equal("database", critical.GetProperty("mode").GetString());
        Assert.Empty(factory.Ai.Features);
    }

    [Fact]
    public async Task Typing_a_task_title_finds_the_task_even_when_a_note_mentions_the_same_words()
    {
        var c = NewClient();
        factory.Ai.Handler = _ => "SHOULD NOT BE USED";
        var id = await CreateTask(c, "Zephyr gateway migration", status: "InProgress", priority: "High");
        await c.PostAsJsonAsync("/api/notes", new { content = "Spent the day on the zephyr gateway migration.", noteDate = Today });

        foreach (var q in new[] { "Zephyr gateway migration", "zephyr migration", "find task zephyr gateway", "details of Zephyr gateway migration" })
        {
            var answer = await Ask(c, q);
            Assert.Equal("database", answer.GetProperty("mode").GetString());
            Assert.Contains("Zephyr gateway migration", answer.GetProperty("answer").GetString());
            Assert.Contains("in progress", answer.GetProperty("answer").GetString());
            Assert.Contains(answer.GetProperty("sources").EnumerateArray(), s => s.GetProperty("id").GetInt32() == id && s.GetProperty("type").GetString() == "task");
        }
        Assert.Empty(factory.Ai.Features);

        // Explicitly asking about notes still searches notes.
        factory.Ai.Handler = _ => "unused";
        var notes = await Ask(c, "what did I note about the zephyr gateway migration");
        Assert.Equal("keyword", notes.GetProperty("mode").GetString());
    }

    [Fact]
    public async Task Focus_question_is_answered_from_the_computed_urgency_order_without_the_model()
    {
        var c = NewClient();
        factory.Ai.Handler = _ => "SHOULD NOT BE USED";
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1).ToString("yyyy-MM-dd");
        await CreateTask(c, "Focus urgent overdue thing", priority: "Critical", due: yesterday);
        await CreateTask(c, "Focus someday thing", priority: "Low");

        var answer = await Ask(c, "What should I focus on tomorrow?");

        var text = answer.GetProperty("answer").GetString()!;
        Assert.Equal("database", answer.GetProperty("mode").GetString());
        Assert.True(text.IndexOf("Focus urgent overdue thing", StringComparison.Ordinal) < text.IndexOf("Focus someday thing", StringComparison.Ordinal));
        Assert.Contains("overdue by 1 day", text);
        Assert.Empty(factory.Ai.Features);
    }

    [Fact]
    public async Task A_model_answer_that_contradicts_the_records_is_replaced_by_the_matching_records()
    {
        var c = NewClient();
        await c.PostAsJsonAsync("/api/notes", new { content = "Reviewed the kubernetes cluster autoscaling limits with the platform team.", noteDate = Today });
        factory.Ai.Handler = _ => "The marketing budget was tripled and the team celebrated with cake and balloons.";

        var answer = await Ask(c, "What did I note about kubernetes autoscaling?");

        Assert.False(answer.GetProperty("aiUsed").GetBoolean());
        Assert.Contains("kubernetes cluster autoscaling", answer.GetProperty("answer").GetString());
        Assert.DoesNotContain("marketing", answer.GetProperty("answer").GetString());
        Assert.Contains("did not match", answer.GetProperty("notice").GetString());
    }

    [Fact]
    public async Task Weekly_style_chat_answers_cannot_claim_unfinished_work_was_fixed()
    {
        var c = NewClient();
        await CreateTask(c, "Investigate login latency", status: "InProgress");
        await c.PostAsJsonAsync("/api/notes", new { content = "Started looking into the login latency problem.", noteDate = Today });
        factory.Ai.Handler = _ => "- Investigated and fixed the login latency problem.";

        var answer = await Ask(c, "Summarize my work this week.");

        Assert.DoesNotContain("fixed", answer.GetProperty("answer").GetString());
        Assert.False(answer.GetProperty("aiUsed").GetBoolean());
        Assert.Contains("Investigate login latency", answer.GetProperty("answer").GetString());
    }

    [Fact]
    public async Task Open_ended_questions_degrade_gracefully_when_ai_is_offline()
    {
        var c = NewClient(); // AI unavailable
        await c.PostAsJsonAsync("/api/notes", new { content = "Quarterly planning notes about the zeppelin project.", noteDate = Today });

        var answer = await Ask(c, "What did I note about the zeppelin project?");

        Assert.False(answer.GetProperty("aiUsed").GetBoolean());
        Assert.Contains("zeppelin", answer.GetProperty("answer").GetString());
        Assert.Contains("not available", answer.GetProperty("notice").GetString());
    }

    [Fact]
    public async Task Questions_with_no_matching_records_say_so_instead_of_guessing()
    {
        var c = NewClient();
        factory.Ai.Handler = _ => "I made something up";

        var answer = await Ask(c, "What did I note about flibbertigibbet octopus?");

        Assert.Contains("couldn't find", answer.GetProperty("answer").GetString());
        Assert.Empty(answer.GetProperty("sources").EnumerateArray());
        Assert.Empty(factory.Ai.Features);
    }

    [Fact]
    public async Task Chat_validates_input()
    {
        var c = NewClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/chat", new { question = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/chat", new { question = new string('x', 1001) })).StatusCode);
    }
}
