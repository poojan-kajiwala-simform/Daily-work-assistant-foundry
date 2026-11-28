using FluentAssertions;
using PersonalWorkAssistant.Application.AI;
using PersonalWorkAssistant.Application.AI.Extraction;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.UnitTests;

public class AiJsonTests
{
    [Fact]
    public void Extracts_json_from_prose_and_code_fences()
    {
        var text = "Sure! Here you go:\n```json\n{\"tasks\": [{\"title\": \"A\"}],}\n```\nHope that helps.";

        AiJson.TryParse<RawExtraction>(text, out var result).Should().BeTrue();
        result!.Tasks.Should().ContainSingle().Which.Title.Should().Be("A");
    }

    [Fact]
    public void Ignores_reasoning_blocks_and_braces_inside_strings()
    {
        var text = "<think>I should output {\"fake\": 1}</think>{\"tasks\":[{\"title\":\"Fix {braces} bug\"}]}";

        AiJson.TryParse<RawExtraction>(text, out var result).Should().BeTrue();
        result!.Tasks![0].Title.Should().Be("Fix {braces} bug");
    }

    [Theory]
    [InlineData("no json here")]
    [InlineData("{\"tasks\": [")]
    [InlineData("")]
    public void Returns_false_for_unusable_output(string text)
    {
        AiJson.TryParse<RawExtraction>(text, out _).Should().BeFalse();
    }

    [Fact]
    public void Unterminated_think_block_is_dropped()
    {
        AiJson.CleanVisibleText("Answer<think>still thinking").Should().Be("Answer");
    }
}

public class ExtractionParserTests
{
    [Fact]
    public void Accepts_a_bare_array_which_is_what_the_small_model_really_returned()
    {
        var reply = "```json\n[{\"title\":\"Complete API Integration\",\"status\":\"Completed\"},{\"title\":\"Dashboard API\"}]\n```";

        var raw = ExtractionParser.Parse(reply);

        raw!.Tasks!.Select(t => t.Title).Should().Equal("Complete API Integration", "Dashboard API");
    }

    [Fact]
    public void Accepts_the_full_envelope_with_follow_ups_in_either_spelling()
    {
        var raw = ExtractionParser.Parse("{\"tasks\":[{\"title\":\"A\"}],\"blockers\":[{\"title\":\"B\"}],\"follow_ups\":[\"Email Priya\"]}");

        raw!.Tasks.Should().ContainSingle();
        raw.Blockers.Should().ContainSingle();
        raw.FollowUps!.Single().Title.Should().Be("Email Priya");
    }

    [Fact]
    public void Accepts_a_single_item_object_and_an_empty_object()
    {
        ExtractionParser.Parse("{\"title\":\"Only one\",\"status\":\"NotStarted\"}")!.Tasks!.Single().Title.Should().Be("Only one");
        var empty = ExtractionParser.Parse("{}");
        empty.Should().NotBeNull();
        empty!.Tasks.Should().BeNull();
    }

    [Theory]
    [InlineData("I cannot help with that.")]
    [InlineData("{\"unrelated\": 1}")]
    [InlineData("")]
    public void Unrecognised_replies_return_null_so_the_repair_retry_runs(string reply) =>
        ExtractionParser.Parse(reply).Should().BeNull();
}

public class StructuredCompletionTests
{
    private sealed class ScriptedAi(params string[] replies) : ILocalAIService
    {
        private int _i;
        public int Calls => _i;
        public Task<string> CompleteAsync(AiCompletionRequest request, CancellationToken ct) => Task.FromResult(replies[Math.Min(_i++, replies.Length - 1)]);
    }

    [Fact]
    public async Task Retries_once_when_first_reply_is_not_json()
    {
        var ai = new ScriptedAi("I can't do JSON, sorry.", "{\"tasks\":[]}");

        var result = await StructuredCompletion.RunAsync<RawExtraction>(ai, "t", "sys", "user", CancellationToken.None);

        result.Tasks.Should().BeEmpty();
        ai.Calls.Should().Be(2);
    }

    [Fact]
    public async Task Throws_a_clear_error_when_the_repair_also_fails()
    {
        var ai = new ScriptedAi("nope", "still nope");

        var act = () => StructuredCompletion.RunAsync<RawExtraction>(ai, "t", "sys", "user", CancellationToken.None);

        await act.Should().ThrowAsync<AiResponseException>();
    }
}

public class ExtractionNormalizerTests
{
    private static readonly DateOnly NoteDate = new(2026, 11, 28);
    private const string Note = "Today I completed the registration API integration. I also investigated an issue with address validation. " +
                                "I need to discuss the API response handling with the team tomorrow. The dashboard API is still pending.";

    private static (IReadOnlyList<ExtractedTaskDto> Tasks, IReadOnlyList<ExtractedBlockerDto> Blockers, List<string> Warnings) Run(
        RawExtraction raw, string note = Note, params (int, string)[] existing) =>
        ExtractionNormalizer.Normalize(raw, note, NoteDate, existing);

    [Fact]
    public void Priority_is_dropped_when_the_note_does_not_state_one()
    {
        // The real 1.5B model returned "High"/"Critical" for exactly this note.
        var raw = new RawExtraction { Tasks = [new RawItem { Title = "Complete registration API integration", Priority = "Critical", Status = "Completed", Evidence = "I completed the registration API integration." }] };

        var (tasks, _, _) = Run(raw);

        tasks.Should().ContainSingle();
        tasks[0].Priority.Should().BeNull();
        tasks[0].Status.Should().Be(WorkTaskStatus.Completed);
    }

    [Fact]
    public void Priority_is_kept_when_the_note_says_so()
    {
        var raw = new RawExtraction { Tasks = [new RawItem { Title = "Fix login bug", Priority = "High", Evidence = "The login bug is urgent." }] };

        var (tasks, _, _) = Run(raw, note: "The login bug is urgent. Also lunch.");

        tasks[0].Priority.Should().Be(TaskPriority.High);
    }

    [Fact]
    public void Due_date_needs_a_date_cue_in_the_note()
    {
        var invented = new RawExtraction { Tasks = [new RawItem { Title = "Dashboard API", DueDate = "2026-12-01", Evidence = "The dashboard API is still pending." }] };
        var supported = new RawExtraction { Tasks = [new RawItem { Title = "Discuss API response handling", DueDate = "2026-11-29", Evidence = "I need to discuss the API response handling with the team tomorrow." }] };

        Run(invented).Tasks[0].DueDate.Should().BeNull();
        Run(supported).Tasks[0].DueDate.Should().Be(new DateOnly(2026, 11, 29));
    }

    [Fact]
    public void Implausible_dates_are_discarded()
    {
        ExtractionNormalizer.ParseDate("2031-01-01", NoteDate).Should().BeNull();
        ExtractionNormalizer.ParseDate("not a date", NoteDate).Should().BeNull();
        ExtractionNormalizer.ParseDate("2026-11-29", NoteDate).Should().Be(new DateOnly(2026, 11, 29));
    }

    [Fact]
    public void Items_the_note_does_not_support_are_discarded_with_a_warning()
    {
        var raw = new RawExtraction
        {
            Tasks =
            [
                new RawItem { Title = "Migrate database to PostgreSQL cluster", Evidence = "We moved to Postgres." },
                new RawItem { Title = "Investigate address validation issue", Evidence = "I also investigated an issue with address validation." },
            ],
        };

        var (tasks, _, warnings) = Run(raw);

        tasks.Select(t => t.Title).Should().Equal("Investigate address validation issue");
        warnings.Should().ContainSingle().Which.Should().Contain("discarded");
    }

    [Fact]
    public void Duplicates_inside_the_batch_are_merged_and_existing_tasks_are_flagged()
    {
        var raw = new RawExtraction { Tasks = [new RawItem { Title = "Dashboard API" }, new RawItem { Title = "dashboard api" }] };

        var (tasks, _, _) = Run(raw, existing: (42, "Dashboard API"));

        tasks.Should().ContainSingle();
        tasks[0].PossibleDuplicateOfTaskId.Should().Be(42);
    }

    [Fact]
    public void Follow_ups_become_tasks_and_blockers_stay_separate()
    {
        var note = "Waiting on QA sign-off before publishing. I must send the release notes to Priya.";
        var raw = new RawExtraction
        {
            Blockers = [new RawItem { Title = "Waiting on QA sign-off", Evidence = "Waiting on QA sign-off before publishing." }],
            FollowUps = [new RawItem { Title = "Send release notes to Priya", Evidence = "I must send the release notes to Priya." }],
        };

        var (tasks, blockers, _) = Run(raw, note);

        blockers.Should().ContainSingle().Which.Title.Should().Be("Waiting on QA sign-off");
        tasks.Should().ContainSingle().Which.Kind.Should().Be("followUp");
    }

    [Fact]
    public void Model_supplied_due_dates_are_replaced_by_dates_derived_from_the_notes_own_words()
    {
        // Real behaviour of the 1.5B model: it answered "2027-01-04" for a note that said "tomorrow".
        var raw = new RawExtraction { Tasks = [new RawItem { Title = "Discuss API response handling", DueDate = "2027-01-04", Evidence = "The team needs to discuss the API response handling tomorrow." }] };

        var (tasks, _, _) = Run(raw);

        tasks[0].DueDate.Should().Be(NoteDate.AddDays(1));
        tasks[0].Evidence.Should().Be("I need to discuss the API response handling with the team tomorrow."); // real sentence, not the paraphrase
    }

    // NoteDate (28 Nov 2026) is a Saturday.
    [Theory]
    [InlineData("Send the report by Monday.", "2026-11-30")]
    [InlineData("Send the report by friday.", "2026-12-04")]
    [InlineData("Send the report by next saturday.", "2026-12-05")]   // "next" on the same weekday means a week later
    [InlineData("Demo is on 2026-12-03.", "2026-12-03")]
    [InlineData("Finish this today.", "2026-11-28")]
    [InlineData("Finish this tomorrow.", "2026-11-29")]
    public void Derives_relative_and_explicit_dates(string sentence, string expected) =>
        ExtractionNormalizer.DeriveDate(sentence, NoteDate).Should().Be(DateOnly.Parse(expected));

    [Fact]
    public void No_date_is_derived_from_vague_wording()
    {
        ExtractionNormalizer.DeriveDate("I will look at it sometime soon.", NoteDate).Should().BeNull();
        ExtractionNormalizer.DeriveDate("Finish it next week.", NoteDate).Should().BeNull();
    }

    [Fact]
    public void Priority_cue_must_be_in_the_supporting_sentence_not_elsewhere_in_the_note()
    {
        var note = "The login outage is critical. I also tidied the docs folder.";
        var raw = new RawExtraction { Tasks = [new RawItem { Title = "Tidy docs folder", Priority = "Critical", Evidence = "I also tidied the docs folder." }] };

        Run(raw, note).Tasks[0].Priority.Should().BeNull();
    }

    [Theory]
    [InlineData("In Progress", WorkTaskStatus.InProgress)]
    [InlineData("done", WorkTaskStatus.Completed)]
    [InlineData("BLOCKED", WorkTaskStatus.Blocked)]
    [InlineData("whatever", WorkTaskStatus.NotStarted)]
    [InlineData(null, WorkTaskStatus.NotStarted)]
    public void Status_parsing_is_forgiving_but_safe(string? raw, WorkTaskStatus expected) =>
        ExtractionNormalizer.ParseStatus(raw).Should().Be(expected);

    [Theory]
    [InlineData("null")]
    [InlineData("None")]
    [InlineData("")]
    public void Placeholder_strings_mean_not_specified(string value) =>
        ExtractionNormalizer.ParsePriority(value).Should().BeNull();
}
