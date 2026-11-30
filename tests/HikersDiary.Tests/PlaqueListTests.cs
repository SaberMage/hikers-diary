using HikersDiary.Core;
using Xunit;

namespace HikersDiary.Tests;

public class PlaqueListTests
{
    private static readonly int[][] TwoHikers = { new[] { 1, 2, 3 }, new[] { 4, 5, 6 } };
    private static readonly List<LocalSave> Locals = new()
    {
        new("a", "Old", new DateTime(2026, 1, 1), Array.Empty<int[]>()),
        new("b", "Lake", new DateTime(2026, 5, 1), TwoHikers),
        new("c", "New", new DateTime(2026, 9, 1), Array.Empty<int[]>()),
    };

    private static List<SavePlaque> Build(List<FriendSession> seen, string[] live, string? uid = null, string? code = null, string? title = null, int max = 16) =>
        PlaqueList.Build(Locals, seen, live, t => t.Trim() == "lake", uid, code, title, max);

    // [unit->REQ-SAVE-PLAQUES]
    [Fact]
    public void FriendsFirstThenNewestLocalSavesAndAMergedCopy()
    {
        List<SavePlaque> list = Build(new() { new("ab12cd", " lake ") }, new[] { "AB12CD" }, uid: "c");
        Assert.Equal(new[] { " lake ", "New", "Old" }, list.Select(p => p.Title));
        Assert.Equal("AB12CD", list[0].Code);
        Assert.Equal("b", list[0].Uid); // the local copy of the live session
        Assert.Same(TwoHikers, list[0].Hikers);
        Assert.True(list[0].CanSwitch);
        Assert.True(list[1].Current);
        Assert.False(list[1].CanSwitch);
        Assert.Equal(2, Build(new() { new("ab12cd", "Lake") }, new[] { "AB12CD" }, max: 2).Count);
    }

    // [unit->REQ-SAVE-PLAQUES]
    [Fact]
    public void TheCurrentLiveSessionIsMarkedByItsCodeOrByTheJoinedTitle()
    {
        var seen = new List<FriendSession> { new("XY12CD", "Hill") };
        Assert.True(Build(seen, new[] { "XY12CD" }, code: "xy12cd")[0].Current);
        Assert.True(Build(seen, new[] { "XY12CD" }, title: " hill")[0].Current);
        Assert.False(Build(seen, new[] { "XY12CD" })[0].Current);
    }

    // [unit->REQ-SAVE-PLAQUES]
    [Fact]
    public void ALiveSessionWithNoPasswordCannotSwitch()
    {
        SavePlaque p = Build(new() { new("XY12CD", "Hill") }, new[] { "XY12CD" })[0];
        Assert.False(p.HasPassword);
        Assert.False(p.CanSwitch);
        Assert.Contains("Missing password. Use the '<b>goto: Title, password</b>' command.", PlaqueList.Text(p));
    }

    // [unit->REQ-SAVE-PLAQUES]
    [Fact]
    public void ASessionThatEndsKeepsItsPlaque()
    {
        var seen = new List<FriendSession> { new("XY12CD", "Hill"), new("AB12CD", "Lake") };
        List<SavePlaque> list = Build(seen, Array.Empty<string>());
        Assert.Equal(new[] { "Hill", "Lake", "New", "Old" }, list.Select(p => p.Title));
        Assert.True(list[0].Ended);
        Assert.False(list[0].CanSwitch);
        Assert.Contains("SESSION ENDED", PlaqueList.Text(list[0]));
        Assert.Null(list[1].Code); // the local copy
        Assert.Equal("b", list[1].Uid);
        Assert.Contains("Played 2026-05-01", PlaqueList.Text(list[1]));
    }

    // [unit->REQ-SAVE-PLAQUES]
    [Fact]
    public void TextHasTitleStateAndAction()
    {
        var p = new SavePlaque("Lake", "b", null, new DateTime(2026, 5, 1), TwoHikers, false);
        string t = PlaqueList.Text(p);
        Assert.Contains("<u>Lake</u>", t);
        Assert.Contains("Played 2026-05-01", t);
        Assert.DoesNotContain("Sit, look here", t); // the explainer plaque says it (operator, 2026-11-29)
        Assert.Contains("LIVE NOW", PlaqueList.Text(p with { Code = "AB12CD" }));
        Assert.Contains("LIVE NOW\nWITH: Ann, Bo", PlaqueList.Text(p with { Code = "AB12CD", Players = "Ann, Bo" }));
        Assert.DoesNotContain("WITH:", PlaqueList.Text(p with { Players = "Ann" })); // only a live session
        Assert.Contains("You are here", PlaqueList.Text(p with { Current = true }));
        Assert.StartsWith("<b><u>GAME WALL</u></b>", PlaqueList.Explainer);
    }
}
