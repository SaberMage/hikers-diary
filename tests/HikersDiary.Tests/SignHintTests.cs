using HikersDiary.Core;
using Xunit;

namespace HikersDiary.Tests;

public class SignHintTests
{
    // [unit->REQ-HINT-SIGNS]
    [Fact]
    public void GotoHintShowsTitleAndId()
    {
        string h = SignHint.Goto("Lake", "AB12CD");
        Assert.Contains("goto:", h);
        Assert.Contains("\"Lake\"", h);
        Assert.Contains("ID: AB12CD", h);
        Assert.Contains("ID: -", SignHint.Goto("Lake", ""));
        Assert.Contains("new:", SignHint.New());
    }

    // [unit->REQ-HINT-SIGNS]
    [Fact]
    public void WritesOnlyEmptySignsOrOldHints()
    {
        string want = SignHint.Goto("Lake", "AB12CD");
        Assert.Equal(want, SignHint.Next("", want));
        Assert.Equal(want, SignHint.Next(null, want));
        Assert.Equal(want, SignHint.Next(SignHint.Goto("Ridge", "ZZ99ZZ"), want)); // an old session
        Assert.Equal(SignHint.New(), SignHint.Next(want, SignHint.New())); // a hint moves between signs
        Assert.Null(SignHint.Next(want, want));
        Assert.Null(SignHint.Next("Meet at the lake!", want)); // a note of a player stays
        Assert.False(SignHint.IsHint("GO TO A SAVE")); // no hint body
    }
}
