namespace PersonalWorkAssistant.Application.Common;

public static class Like
{
    public const string Escape = "\\";

    /// <summary>Builds a contains-pattern for EF.Functions.Like(..., pattern, Like.Escape), escaping wildcards in user input.</summary>
    public static string Contains(string term) =>
        "%" + term.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
