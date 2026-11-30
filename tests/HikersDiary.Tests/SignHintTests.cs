using HikersDiary.Core;
using Xunit;

namespace HikersDiary.Tests;

public class SignHintTests
{
    // [unit->REQ-HINT-SIGNS]
    [Fact]
    public void HintsShowTheCommandsAndTheSession()
    {
        string h = SignHint.Goto("Lake", "AB12CD");
        Assert.Contains("goto: Title, password", h);
        Assert.Contains("goto: Join code, password", h);
        Assert.Contains("<b>Lake</b>", h);
        Assert.Contains("Join code: <b>AB12CD</b>", h);
        Assert.Contains("Join code: <b>-</b>", SignHint.Goto("Lake", ""));
        Assert.Contains("new: 2p: Title, password", SignHint.New());
        // The hint must be a command that the parser accepts.
        Assert.Equal(new ChatCommand(ChatCommandKind.New, "Title", "password", 2), ChatCommand.Parse("new: 2p: Title, password", new List<string>()));
        Assert.Equal(new ChatCommand(ChatCommandKind.Goto, "Title", "password", null), ChatCommand.Parse("goto: Title, password", new List<string>()));
    }
}
