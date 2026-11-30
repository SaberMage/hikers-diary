namespace HikersDiary.Core;

/// <summary>A local save for the plaques: its hikers are the head, torso and legs color indexes of each hiker.</summary>
public sealed record LocalSave(string Uid, string Title, DateTime? LastPlayed, IReadOnlyList<int[]> Hikers);

/// <summary>
/// One save plaque (#9, T5c). <see cref="Code"/> is not null for a live friend session: the switch joins it, and
/// <see cref="Uid"/> is the local copy with the same title, if there is one. Else the switch loads the save <see cref="Uid"/>.
/// <see cref="Ended"/> is a friend session that went offline, with no local copy.
/// </summary>
public sealed record SavePlaque(string Title, string? Uid, string? Code, DateTime? LastPlayed, IReadOnlyList<int[]> Hikers,
    bool Current, bool HasPassword = true, bool Ended = false, string Players = "")
{
    /// <summary>A player can switch to this plaque: not the current session, not ended, and a join needs a password.</summary>
    public bool CanSwitch => !Current && !Ended && (Code == null || HasPassword);
}

/// <summary>The plaques of the save picker (#9, T5c): which plaques, in which order, and their text.</summary>
// [impl->REQ-SAVE-PLAQUES]
public static class PlaqueList
{
    /// <summary>The text of the explainer plaque at the left of the grid (the operator wrote it, 2026-11-29).</summary>
    public const string Explainer =
        "<b><u>GAME WALL</u></b>\nEach plaque to the right is one existing game.\n\nTo join one, sit down and look at it for 3 seconds.";

    /// <summary>
    /// The friend sessions first, in the order that the player first saw them (<paramref name="seen"/>), then the
    /// local saves from the newest to the oldest. A friend session that is not in <paramref name="liveCodes"/> stays:
    /// it becomes its local copy, or an ended session. A local save with the title of a friend session goes into the
    /// plaque of that session. A maximum of <paramref name="max"/> plaques.
    /// <paramref name="currentTitle"/> is the world of the joined session (a client), else null.
    /// </summary>
    public static List<SavePlaque> Build(IList<LocalSave> locals, IList<FriendSession> seen, ICollection<string> liveCodes,
        Func<string, bool> hasPassword, string? currentUid, string? currentCode, string? currentTitle, int max)
    {
        var list = new List<SavePlaque>();
        var merged = new HashSet<LocalSave>();
        foreach (FriendSession f in seen)
        {
            LocalSave? copy = locals.FirstOrDefault(l => Same(l.Title, f.Title));
            if (copy != null) merged.Add(copy);
            bool copyCurrent = copy != null && copy.Uid == currentUid;
            if (liveCodes.Any(c => string.Equals(c, f.Code, StringComparison.OrdinalIgnoreCase)))
            {
                bool current = copyCurrent || string.Equals(f.Code, currentCode, StringComparison.OrdinalIgnoreCase) ||
                    (currentTitle != null && Same(f.Title, currentTitle));
                list.Add(new SavePlaque(f.Title, copy?.Uid, f.Code.ToUpperInvariant(), copy?.LastPlayed, copy?.Hikers ?? Array.Empty<int[]>(),
                    current, hasPassword(f.Title), Players: f.Players));
            }
            else if (copy != null) list.Add(new SavePlaque(copy.Title, copy.Uid, null, copy.LastPlayed, copy.Hikers, copyCurrent));
            else list.Add(new SavePlaque(f.Title, null, null, null, Array.Empty<int[]>(), false, Ended: true));
        }
        foreach (LocalSave l in locals.Where(l => !merged.Contains(l)).OrderByDescending(l => l.LastPlayed ?? DateTime.MinValue))
            list.Add(new SavePlaque(l.Title, l.Uid, null, l.LastPlayed, l.Hikers, l.Uid == currentUid));
        return list.Take(max).ToList();
    }

    /// <summary>The text of a plaque, in the format of the hint plaques. The hiker stamps are not text (the game layer draws them).</summary>
    public static string Text(SavePlaque p)
    {
        string when = p.Ended ? "SESSION ENDED" : p.Code != null ? "LIVE NOW" : p.LastPlayed is DateTime d ? $"Played {d:yyyy-MM-dd}" : "Not played";
        // The friend names, with the label of the JOIN GAME cards of the game ("WITH:", key MENUJOIN_HOSTEDBY).
        if (p.Code != null && p.Players.Length > 0) when += $"\nWITH: {p.Players}";
        string act = p.Current ? "<b>You are here</b>" :
            p.Ended ? "" :
            p.Code != null && !p.HasPassword ? "Missing password. Use the '<b>goto: Title, password</b>' command." : "";
        return $"<b><u>{p.Title}</u></b>\n{when}\n\n{act}";
    }

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
