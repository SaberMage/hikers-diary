namespace HikersDiary.Core;

/// <summary>A local save for the plaques: its hikers are the head, torso and legs color indexes of each hiker.</summary>
public sealed record LocalSave(string Uid, string Title, DateTime? LastPlayed, IReadOnlyList<int[]> Hikers);

/// <summary>
/// One save plaque (#9, T5c). <see cref="Code"/> is not null for a live friend session: the switch joins it, and
/// <see cref="Uid"/> is the local copy with the same title, if there is one. Else the switch loads the save <see cref="Uid"/>.
/// </summary>
public sealed record SavePlaque(string Title, string? Uid, string? Code, DateTime? LastPlayed, IReadOnlyList<int[]> Hikers, bool Current);

/// <summary>The plaques of the save picker (#9, T5c): which plaques, in which order, and their text.</summary>
// [impl->REQ-SAVE-PLAQUES]
public static class PlaqueList
{
    /// <summary>
    /// The live friend sessions first, then the local saves from the newest to the oldest. A local save with the
    /// title of a friend session goes into the plaque of that session. A maximum of <paramref name="max"/> plaques.
    /// </summary>
    public static List<SavePlaque> Build(IList<LocalSave> locals, IList<FriendSession> friends, string? currentUid, string? currentCode, int max)
    {
        var list = new List<SavePlaque>();
        var merged = new HashSet<LocalSave>();
        foreach (FriendSession f in friends)
        {
            LocalSave? copy = locals.FirstOrDefault(l => Same(l.Title, f.Title));
            if (copy != null) merged.Add(copy);
            bool current = string.Equals(f.Code, currentCode, StringComparison.OrdinalIgnoreCase) || (copy != null && copy.Uid == currentUid);
            list.Add(new SavePlaque(f.Title, copy?.Uid, f.Code.ToUpperInvariant(), copy?.LastPlayed, copy?.Hikers ?? Array.Empty<int[]>(), current));
        }
        foreach (LocalSave l in locals.Where(l => !merged.Contains(l)).OrderByDescending(l => l.LastPlayed ?? DateTime.MinValue))
            list.Add(new SavePlaque(l.Title, l.Uid, null, l.LastPlayed, l.Hikers, l.Uid == currentUid));
        return list.Take(max).ToList();
    }

    /// <summary>
    /// The text of a plaque, in the format of the hint plaques. <paramref name="hex"/> gives the RGB hex of a color
    /// index, or null. The font has no block glyph, thus a stamp is a mark (a filled box) on two characters.
    /// </summary>
    public static string Text(SavePlaque p, Func<int, string?> hex)
    {
        string when = p.Code != null ? "Live now" : p.LastPlayed is DateTime d ? $"Played {d:yyyy-MM-dd}" : "Not played";
        string Part(int c) => hex(c) is string x ? $"<mark=#{x}FF><color=#{x}>##</color></mark>" : "<mark=#808080FF><color=#808080>##</color></mark>";
        string stamps = string.Join("  ", p.Hikers.Select(h => string.Concat(h.Select(Part))));
        string act = p.Current ? "<b>You are here</b>" : "Sit, look here and stay still to go to this game.";
        return $"<b><u>{p.Title}</u></b>\n{when}\n{(stamps.Length > 0 ? stamps + "\n" : "")}\n{act}";
    }

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
