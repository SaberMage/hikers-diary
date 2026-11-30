namespace HikersDiary.Core;

/// <summary>
/// The text of the two hint signs on the notice board of the start area (#15, T4). The host writes a hint only on a
/// sign that is empty or that shows an old hint. Then the notes of the players stay.
/// </summary>
// [impl->REQ-HINT-SIGNS]
public static class SignHint
{
    private const string NewHead = "MAKE A SAVE";
    private const string GotoHead = "GO TO A SAVE";

    public static string New() => $"{NewHead}\nSit. Chat:\nnew: Title\nThen sleep.";

    /// <summary>The <c>goto:</c> hint with the title and the session ID of the current session.</summary>
    public static string Goto(string title, string code) =>
        $"{GotoHead}\nSit. Chat:\ngoto: Title\nThen sleep.\nHere: \"{title}\"\nID: {(string.IsNullOrEmpty(code) ? "-" : code)}";

    public static bool IsHint(string? text) =>
        text != null && (text.StartsWith(NewHead + "\n") || text.StartsWith(GotoHead + "\n"));

    /// <summary>The text to write on a sign, or null if the sign must not change.</summary>
    public static string? Next(string? current, string wanted) =>
        current == wanted ? null : string.IsNullOrWhiteSpace(current) || IsHint(current) ? wanted : null;
}
