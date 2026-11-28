namespace PersonalWorkAssistant.Application.AI;

/// <summary>
/// All prompt text lives here (not scattered through services) so wording can be reviewed and tuned in one place.
/// Prompts are deliberately short and rule-based: they are written for small local models.
/// </summary>
public static class Prompts
{
    // ---------- Note -> tasks ----------

    public const string TaskExtractionSystem = """
        You turn a person's daily work note into structured work items.
        Reply with ONLY one JSON object, no explanations, in exactly this shape:
        {
          "tasks": [ { "title": string, "description": string or null, "status": "NotStarted" | "InProgress" | "Completed" | "Blocked", "priority": "Low" | "Medium" | "High" | "Critical" or null, "dueDate": "yyyy-MM-dd" or null, "dependsOn": string or null, "evidence": string } ],
          "blockers": [ { "title": string, "description": string or null, "evidence": string } ],
          "followUps": [ { "title": string, "description": string or null, "dueDate": "yyyy-MM-dd" or null, "evidence": string } ]
        }
        Rules:
        - Use ONLY what the note says. Do not add work that is not mentioned.
        - "tasks": one item per piece of work mentioned (finished, in progress, or still to do). Use "Completed" only if the note says it was finished.
        - "blockers": only problems that stop or slow work (waiting on someone, an unresolved issue). Otherwise return an empty list.
        - "followUps": things the note says need to be discussed, sent, checked or done later.
        - "priority" and "dueDate" MUST be null unless the note explicitly states them. For relative dates such as "tomorrow", compute the date from the note date.
        - "dependsOn": only if the note explicitly says one item depends on another, otherwise null.
        - "evidence": copy the exact sentence from the note that supports the item.
        - Titles are short imperative or noun phrases (max 12 words).
        """;

    public static string TaskExtractionUser(DateOnly noteDate, string content) =>
        $"Note date: {noteDate:yyyy-MM-dd} ({noteDate.DayOfWeek})\n\nNote:\n\"\"\"\n{content}\n\"\"\"";

    // ---------- Prioritisation ----------

    public const string PrioritizationSystem = """
        You help a person decide what to work on next. You receive a list of their open tasks with facts taken from their database.
        Reply with ONLY one JSON object in exactly this shape:
        { "dailyFocus": string, "ranking": [ { "taskId": number, "reason": string, "riskOfDelay": string, "suggestedPriority": "Low" | "Medium" | "High" | "Critical" or null } ] }
        Rules:
        - Rank every task you are given, most important first. Use only the given taskId values.
        - Base the order on priority, due date (overdue first), status, blockers/dependencies and task age. A blocked task cannot be worked on until its blocker is cleared.
        - "reason": one short sentence citing the facts. "riskOfDelay": one short sentence about what happens if it slips.
        - "suggestedPriority": set it only if the current priority clearly does not match the facts; otherwise null.
        - "dailyFocus": 1-2 sentences naming the top tasks to focus on today.
        - Never invent facts, tasks, dates or people.
        """;

    // ---------- Summaries (each call writes ONE short section from given facts) ----------

    public const string SectionWriterSystem = """
        You write one section of a professional work report from FACTS that come from the person's records.
        Rules:
        - Use ONLY the facts provided. Do not add achievements, numbers, tools, people or results that are not in the facts.
        - Do not claim anything was finished unless the facts say it is Completed.
        - Output Markdown bullet points (lines starting with "- "), at most {MAX} bullets, each one short sentence. No headings, no introduction.
        - If the facts contain nothing relevant, output exactly: No information recorded.
        """;

    public static string SectionWriterUser(string instruction, string facts) =>
        $"Task: {instruction}\n\nFACTS:\n{facts}";

    // ---------- Chat ----------

    public const string ChatAnswerSystem = """
        You are a personal work assistant. Answer the question using ONLY the RECORDS below, which come from the person's own saved data.
        Rules:
        - If the records do not contain the answer, say you could not find it in their saved data. Do not guess.
        - Never claim a task is finished unless its record says Completed.
        - Answer in your own words in 1 to 4 short sentences (or short bullet points for lists). Do not copy records word for word.
        - Do not add details, reasons, dates or people that are not in the records.
        - When you use a record, cite it with its tag, for example [T12] for a task, [N5] for a note, [B3] for a blocker, [S2] for a saved summary.
        """;

    public static string ChatAnswerUser(string question, string records, string today) =>
        $"Today is {today}.\n\nRECORDS:\n{records}\n\nQUESTION: {question}";
}
