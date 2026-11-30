namespace HikersDiary.Core;

/// <summary>
/// The text of the two hint plaques in the start area (#15, T4). The operator wrote the text (2026-11-29). The format
/// copies the fineprint plaques of the game.
/// </summary>
// [impl->REQ-HINT-SIGNS]
public static class SignHint
{
    private const string Dot = "•<indent=10%>";
    private const string End = "</indent>\n";

    public static string New() =>
        "<b><u>START OR EDIT A SAVE</u></b>\n" +
        $"{Dot}Sit down{End}" +
        $"{Dot}Open text chat and enter:\n<b>new: 2p: Title, password</b>\n\"2p\" represents player count.\n\"4p\" is the maximum.{End}" +
        $"{Dot}Stay still to load the new save.{End}";

    /// <summary>The <c>goto:</c> hint with the title and the join code of the current session.</summary>
    public static string Goto(string title, string code) =>
        "<b><u>FOR EXISTING GAMES</u></b>\n" +
        $"{Dot}Sit down{End}" +
        $"{Dot}Open text chat and enter:\n<b>goto: Title, password</b> or\n<b>goto: Join code, password</b>\nPasswords only need typed the first time.{End}" +
        $"{Dot}Stay still to load or join the existing game.{End}" +
        "\n" +
        $"This save: <b>{title}</b>\nJoin code: <b>{(string.IsNullOrEmpty(code) ? "-" : code)}</b>";
}
