using FluentAssertions;
using PersonalWorkAssistant.Application.AI;
using PersonalWorkAssistant.Application.AI.Chat;
using PersonalWorkAssistant.Application.AI.Prioritization;
using PersonalWorkAssistant.Application.AI.Retrieval;
using PersonalWorkAssistant.Application.AI.Summaries;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.UnitTests;

public class GroundingTests
{
    private const string Facts = "COMPLETED TASKS:\n- Registration API integration (Backend)\n- Fix address validation bug";

    [Fact]
    public void Keeps_supported_bullets_and_drops_invented_ones()
    {
        var model = "Here are the accomplishments:\n- Completed the registration API integration\n- Reduced latency by 40% across the payment gateway\n- Fixed the address validation bug";

        var cleaned = Grounding.CleanBullets(model, Facts, 5);

        cleaned.Should().Contain("registration API integration").And.Contain("address validation bug");
        cleaned.Should().NotContain("latency").And.NotContain("Here are");
    }

    [Fact]
    public void Returns_null_when_nothing_is_supported_so_callers_use_the_deterministic_fallback()
    {
        Grounding.CleanBullets("- Launched the Mars colony programme", Facts, 5).Should().BeNull();
    }

    [Fact]
    public void Respects_the_bullet_limit_and_strips_reasoning()
    {
        var model = "<think>hmm</think>\n- registration API integration\n- address validation bug\n- registration API integration again";
        Grounding.CleanBullets(model, Facts, 2)!.Split('\n').Should().HaveCount(2);
    }

    [Fact]
    public void Honours_the_no_information_answer()
    {
        Grounding.CleanBullets("No information recorded.", Facts, 5).Should().Be(Grounding.NoInformation);
    }

    [Fact]
    public void Completion_claims_need_completed_records_or_a_note_saying_so()
    {
        // Replays the real qwen2.5-1.5b output: the task was only "investigated" (in progress), yet the model wrote "resolved".
        var facts = "COMPLETED TASKS:\n- Registration API integration\nNOTES:\n- I also investigated an issue with address validation.\n- Fixed the payment gateway timeout.";
        var evidence = new[] { "Registration API integration", "Fixed the payment gateway timeout." };
        var model = "- Completed the registration API integration.\n- Investigated and resolved an issue with address validation.\n- Fixed the payment gateway timeout.";

        var cleaned = Grounding.CleanBullets(model, facts, 5, completionEvidence: evidence)!;

        cleaned.Should().Contain("registration API integration").And.Contain("payment gateway timeout");
        cleaned.Should().NotContain("resolved an issue", "the records only say it was being investigated");
    }

    [Fact]
    public void Template_placeholders_are_never_kept()
    {
        var facts = "- Investigate address validation issue";
        Grounding.CleanBullets("- Investigate address validation issue by [Team member], due soon", facts, 5).Should().BeNull();
    }

    [Theory]
    [InlineData("Fixed the gateway", true)]
    [InlineData("Resolved the outage", true)]
    [InlineData("Investigating the outage", false)]
    public void Detects_completion_claims(string text, bool expected) => Grounding.ClaimsCompletion(text).Should().Be(expected);

    [Fact]
    public void Paragraphs_that_drift_from_the_facts_are_rejected()
    {
        Grounding.CleanParagraph("The team shipped a revolutionary quantum database migration delighting customers.", Facts).Should().BeNull();
        Grounding.CleanParagraph("I finished the registration API integration and the address validation bug.", Facts).Should().NotBeNull();
    }
}

public class PrioritizationTests
{
    private static TaskFacts F(int id, TaskPriority p, int? due = null, WorkTaskStatus s = WorkTaskStatus.NotStarted, int age = 0, string? blocker = null, string? waiting = null) =>
        new(id, $"Task {id}", s, p, due, age, blocker, waiting);

    [Fact]
    public void Overdue_work_outranks_equal_priority_future_work()
    {
        var overdue = PrioritizationService.Score(F(1, TaskPriority.High, due: -2));
        var future = PrioritizationService.Score(F(2, TaskPriority.High, due: 10));
        overdue.Should().BeGreaterThan(future);
    }

    [Fact]
    public void Blocked_tasks_are_ranked_below_workable_ones()
    {
        var workable = PrioritizationService.Score(F(1, TaskPriority.Medium));
        var blocked = PrioritizationService.Score(F(2, TaskPriority.Medium, blocker: "Waiting on QA"));
        var waiting = PrioritizationService.Score(F(3, TaskPriority.Medium, waiting: "Other task"));
        workable.Should().BeGreaterThan(blocked);
        workable.Should().BeGreaterThan(waiting);
    }

    [Fact]
    public void Merge_ignores_unknown_and_duplicate_ids_and_appends_skipped_tasks()
    {
        var baseline = new[] { F(1, TaskPriority.Critical), F(2, TaskPriority.Low), F(3, TaskPriority.Medium) };
        var raw = new RawPrioritization
        {
            Ranking =
            [
                new RawRank { TaskId = 2, Reason = "Quick win", SuggestedPriority = "Low" },     // same as current: no suggestion
                new RawRank { TaskId = 99, Reason = "Hallucinated task" },                        // unknown
                new RawRank { TaskId = 2, Reason = "Duplicate" },                                 // duplicate
                new RawRank { TaskId = 1, Reason = "Critical", SuggestedPriority = "High" },
            ],
        };

        var result = PrioritizationService.Merge(baseline, baseline, raw);

        result.Select(r => r.TaskId).Should().Equal(2, 1, 3);
        result[0].AiRanked.Should().BeTrue();
        result[0].SuggestedPriority.Should().BeNull();
        result[1].SuggestedPriority.Should().Be(TaskPriority.High);
        result[2].AiRanked.Should().BeFalse("task 3 was skipped by the model and keeps its deterministic position");
        result.Select(r => r.Rank).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Facts_are_described_from_data_not_by_the_model()
    {
        var text = PrioritizationService.DescribeFacts(F(1, TaskPriority.High, due: -3, age: 5, blocker: "QA"));
        text.Should().Contain("Overdue by 3 days").And.Contain("Open blocker: QA").And.Contain("Created 5 days ago");
    }
}

public class ChatRouterTests
{
    private static readonly DateOnly Today = new(2026, 11, 28); // Saturday

    [Theory]
    [InlineData("Which tasks are overdue?", ChatIntent.OverdueTasks)]
    [InlineData("What blockers do I currently have?", ChatIntent.OpenBlockers)]
    [InlineData("What tasks are still pending?", ChatIntent.PendingTasks)]
    [InlineData("What should I focus on tomorrow?", ChatIntent.Focus)]
    [InlineData("What were my key accomplishments last week?", ChatIntent.Accomplishments)]
    [InlineData("Summarize my work this week.", ChatIntent.SummarizeRange)]
    [InlineData("What did I work on yesterday?", ChatIntent.WorkedOn)]
    [InlineData("What did I note about the payment gateway?", ChatIntent.Semantic)]
    public void Routes_the_example_questions_to_the_right_source(string question, ChatIntent expected) =>
        ChatRouter.Plan(question, Today).Intent.Should().Be(expected);

    [Theory]
    [InlineData("show my tasks", ChatIntent.AllTasks)]
    [InlineData("list all tasks", ChatIntent.AllTasks)]
    [InlineData("show my tasks status wise", ChatIntent.StatusBreakdown)]
    [InlineData("tasks by status", ChatIntent.StatusBreakdown)]
    [InlineData("how many tasks do I have?", ChatIntent.StatusBreakdown)]
    [InlineData("what is the status of my tasks", ChatIntent.StatusBreakdown)]
    [InlineData("which tasks are in progress?", ChatIntent.TasksByStatus)]
    [InlineData("show completed tasks", ChatIntent.TasksByStatus)]
    [InlineData("blocked tasks", ChatIntent.TasksByStatus)]
    [InlineData("show critical tasks", ChatIntent.TasksByPriority)]
    [InlineData("high priority tasks", ChatIntent.TasksByPriority)]
    [InlineData("What blockers do I have", ChatIntent.OpenBlockers)]          // blocker records, not blocked tasks
    [InlineData("what tasks did I complete yesterday", ChatIntent.WorkedOn)]  // a date range keeps this a "what did I do" query
    public void Routes_task_listing_status_and_priority_questions_to_database_queries(string question, ChatIntent expected) =>
        ChatRouter.Plan(question, Today).Intent.Should().Be(expected);

    [Fact]
    public void Status_and_priority_filters_are_carried_on_the_plan()
    {
        var inProgress = ChatRouter.Plan("which tasks are in progress", Today);
        inProgress.Status.Should().Be(WorkTaskStatus.InProgress);
        ChatRouter.Plan("blocked tasks", Today).Status.Should().Be(WorkTaskStatus.Blocked);
        ChatRouter.Plan("critical tasks", Today).Priority.Should().Be(TaskPriority.Critical);
    }

    [Fact]
    public void Resolves_relative_ranges_in_the_users_calendar()
    {
        ChatRouter.Plan("what did I work on yesterday", Today).From.Should().Be(new DateOnly(2026, 11, 27));

        var lastWeek = ChatRouter.Plan("key accomplishments last week", Today);
        lastWeek.From.Should().Be(new DateOnly(2026, 11, 16)); // Monday of the previous week
        lastWeek.To.Should().Be(new DateOnly(2026, 11, 22));

        var thisWeek = ChatRouter.Plan("summarize my work this week", Today);
        thisWeek.From.Should().Be(new DateOnly(2026, 11, 23));
        thisWeek.To.Should().Be(new DateOnly(2026, 11, 29));
    }

    [Fact]
    public void Understands_explicit_dates_and_weekdays()
    {
        ChatRouter.Plan("what did I complete on 2026-03-02", Today).From.Should().Be(new DateOnly(2026, 3, 2));
        ChatRouter.Plan("what did I finish on friday", Today).From.Should().Be(new DateOnly(2026, 11, 27));
    }

    [Fact]
    public void Range_questions_default_to_this_week_when_no_date_is_given() =>
        ChatRouter.Plan("give me a summary", Today).RangeLabel.Should().Be("this week");
}

public class VectorAndWeekTests
{
    [Fact]
    public void Embeddings_round_trip_through_bytes_and_compare_by_cosine()
    {
        var a = VectorMath.Normalize([1f, 2f, 3f]);
        var back = VectorMath.FromBytes(VectorMath.ToBytes(a));

        back.Should().Equal(a);
        VectorMath.Dot(a, back).Should().BeApproximately(1.0, 1e-6);
        VectorMath.Dot(VectorMath.Normalize([1f, 0f]), VectorMath.Normalize([0f, 1f])).Should().BeApproximately(0, 1e-6);
    }

    [Theory]
    [InlineData("2026-11-28", "2026-11-23")] // Saturday -> Monday
    [InlineData("2026-11-23", "2026-11-23")] // Monday stays
    [InlineData("2026-11-29", "2026-11-23")] // Sunday belongs to the week that started on Monday
    public void Weeks_run_monday_to_sunday(string day, string monday) =>
        WeekMath.MondayOf(DateOnly.Parse(day)).Should().Be(DateOnly.Parse(monday));
}
