using HikersDiary.Core;
using Xunit;

namespace HikersDiary.Tests;

public class PlaqueListTests
{
    private static readonly int[][] TwoHikers = { new[] { 1, 2, 3 }, new[] { 4, 5, 6 } };

    // [unit->REQ-SAVE-PLAQUES]
    [Fact]
    public void FriendsFirstThenNewestLocalSavesAndAMergedCopy()
    {
        var locals = new List<LocalSave>
        {
            new("a", "Old", new DateTime(2026, 1, 1), Array.Empty<int[]>()),
            new("b", "Lake", new DateTime(2026, 5, 1), TwoHikers),
            new("c", "New", new DateTime(2026, 9, 1), Array.Empty<int[]>()),
        };
        var friends = new List<FriendSession> { new("ab12cd", " lake ") };
        List<SavePlaque> list = PlaqueList.Build(locals, friends, "c", null, 16);
        Assert.Equal(new[] { " lake ", "New", "Old" }, list.Select(p => p.Title));
        Assert.Equal("AB12CD", list[0].Code);
        Assert.Equal("b", list[0].Uid); // the local copy of the live session
        Assert.Same(TwoHikers, list[0].Hikers);
        Assert.True(list[1].Current);
        Assert.False(list[2].Current);
        Assert.Equal(2, PlaqueList.Build(locals, friends, null, null, 2).Count);
    }

    // [unit->REQ-SAVE-PLAQUES]
    [Fact]
    public void TheCurrentLiveSessionIsMarkedByItsCode()
    {
        var friends = new List<FriendSession> { new("AB12CD", "Lake") };
        Assert.True(PlaqueList.Build(new List<LocalSave>(), friends, null, "ab12cd", 16)[0].Current);
    }

    // [unit->REQ-SAVE-PLAQUES]
    [Fact]
    public void TextHasTitleDateStampsAndAction()
    {
        var p = new SavePlaque("Lake", "b", null, new DateTime(2026, 5, 1), TwoHikers, false);
        string t = PlaqueList.Text(p, c => c == 1 ? "FF0000" : null);
        Assert.Contains("<u>Lake</u>", t);
        Assert.Contains("Played 2026-05-01", t);
        Assert.Contains("<mark=#FF0000FF><color=#FF0000>##</color></mark><mark=#808080FF>", t);
        Assert.Contains("Sit, look here", t);
        Assert.Contains("Live now", PlaqueList.Text(p with { Code = "AB12CD" }, _ => null));
        Assert.Contains("You are here", PlaqueList.Text(p with { Current = true }, _ => null));
    }
}
