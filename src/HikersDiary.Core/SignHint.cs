namespace HikersDiary.Core;

/// <summary>
/// The text of the two hint plaques in the start area (#15, T4). The format copies the fineprint plaques of the game.
/// </summary>
// [impl->REQ-HINT-SIGNS]
public static class SignHint
{
    public static string New() =>
        "<b><u>NEW SAVE</u></b>\n" +
        "•<indent=10%>Sit. Type in the chat:\n<b>new: Title</b></indent>\n" +
        "•<indent=10%>Sleep. The new save loads.</indent>";

    /// <summary>The <c>goto:</c> hint with the title and the session ID of the current session.</summary>
    public static string Goto(string title, string code) =>
        "<b><u>GO TO A SAVE</u></b>\n" +
        "•<indent=10%>Sit. Type in the chat:\n<b>goto: Title</b> or <b>goto: ID</b></indent>\n" +
        "•<indent=10%>Sleep. That save loads.</indent>\n" +
        $"This save: <b>{title}</b>\nID: <b>{(string.IsNullOrEmpty(code) ? "-" : code)}</b>";
}
