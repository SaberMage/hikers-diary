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
        Assert.Contains("goto: Title", h);
        Assert.Contains("<b>Lake</b>", h);
        Assert.Contains("ID: <b>AB12CD</b>", h);
        Assert.Contains("ID: <b>-</b>", SignHint.Goto("Lake", ""));
        Assert.Contains("new: Title", SignHint.New());
    }
}
