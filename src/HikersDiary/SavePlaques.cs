using System.Collections.Generic;
using System.Linq;
using HikersDiary.Core;
using Mirror;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HikersDiary;

/// <summary>
/// The save plaques (#9, T5c): a grid of copies of the hint plaque, to the right of the hint plaques. There is one
/// plaque for each local save and each live friend session. A player sits and looks at the front of a plaque. The
/// sleep timeout becomes short, and when the player sleeps, <see cref="SaveSwitch"/> goes to the session of the plaque.
/// The copies are local objects: only the players with the mod see them.
/// </summary>
// [impl->REQ-SAVE-PLAQUES]
internal static class SavePlaques
{
    internal static bool Enabled;
    internal static int TestPlaque = -1; // test aid: 10 s after the gameplay starts, sit in front of this plaque

    private const int Columns = 6; // ponytail: a fixed grid of 2 x 6, add pages when a player has more saves
    private const float Pitch = 1.1f; // the distance between the centers of two columns (the plaque is 1 m wide)
    private const float FirstColumn = 1.1f; // the first column is one pitch to the right of the hint plaques
    private const float LookDistance = 4f;

    private static readonly Vector3 Right = Vector3.Cross(HintSigns.WallNormal, Vector3.up).normalized;
    private static readonly List<(GameObject Go, SavePlaque Plaque)> _shown = new();
    private static readonly Dictionary<string, IReadOnlyList<int[]>> _hikers = new(); // by save uid, for one session
    private static string _key = "";
    private static float _next;
    private static float _testAt = -1f;
    private static PlayerCharacter _testPlayer;
    private static bool _testStood;

    internal static void Step()
    {
        if (!Enabled) return;
        PlayerCharacter local = DiaryHost.LocalPlayer();
        if (local == null) { Clear(); _hikers.Clear(); _testAt = -1f; return; }
        if (Time.time >= _next)
        {
            _next = Time.time + 5f;
            Refresh();
        }
        TestStep(local);
    }

    /// <summary>The plaque that the local player looks at: near, at its front, with no object between. Else null.</summary>
    internal static SavePlaque LookedAt(PlayerCharacter p)
    {
        Transform cam = p.cameraTransform;
        if (cam == null || _shown.Count == 0) return null;
        if (Vector3.Dot(cam.forward, HintSigns.WallNormal) >= 0f) return null; // the back of the plaques
        if (!Physics.Raycast(cam.position, cam.forward, out RaycastHit h, LookDistance, ~0, QueryTriggerInteraction.Ignore)) return null;
        foreach (var (go, plaque) in _shown)
            if (h.collider.transform.IsChildOf(go.transform) && Vector3.Dot(cam.position - go.transform.position, HintSigns.WallNormal) > 0f)
                return plaque;
        return null;
    }

    private static void Refresh()
    {
        var saves = SaveManager.GetAllSaveDatasInFolder();
        var locals = new List<LocalSave>();
        for (int i = 0; saves != null && i < saves.Count; i++)
            locals.Add(new LocalSave(saves[i].filenameUid, saves[i].slotName, LastPlayed(saves[i]), Hikers(saves[i].filenameUid)));
        string currentUid = NetworkServer.active ? SaveManager.instance?.currentData?.filenameUid : null;
        string currentCode = NetworkServer.active ? null : EOSPrivateLobbyManager.Instance?.CurrentLobbyCode;
        List<SavePlaque> list = PlaqueList.Build(locals, SaveSwitch.Friends(), currentUid, currentCode, 2 * Columns);
        string key = string.Join("|", list.ConvertAll(p => $"{p.Title}/{p.Uid}/{p.Code}/{p.LastPlayed}/{p.Hikers.Count}/{p.Current}"));
        if (HintSigns.GotoPlaque == null || (key == _key && (_shown.Count == 0 || _shown[0].Go != null))) return;
        Clear();
        _key = key;
        Build(list);
    }

    private static void Build(List<SavePlaque> list)
    {
        // The template is the goto: hint plaque, thus the save plaques have its size and its place on the wall.
        Transform template = HintSigns.GotoPlaque?.transform;
        if (template == null) return;
        Quaternion rot = Quaternion.LookRotation(-HintSigns.WallNormal);
        Vector3 bottom = HintSigns.GotoAt + HintSigns.WallNormal * 0.03f + Right * FirstColumn;
        Vector3 up = Vector3.up * (HintSigns.Height(template) + 0.1f);
        string[] hex = Palette();
        string Hex(int c) => c >= 0 && c < hex.Length ? hex[c] : null;
        for (int i = 0; i < list.Count; i++)
        {
            // The newest plaques are in the top row, from the left.
            Vector3 at = bottom + Right * (Pitch * (i % Columns)) + (i < Columns ? up : Vector3.zero);
            GameObject go = HintSigns.Copy(template, at, rot, $"HikersDiary save plaque {i}");
            if (go.GetComponentInChildren<Collider>() == null) AddCollider(go);
            TMP_Text text = go.GetComponentInChildren<TMP_Text>();
            text.text = PlaqueList.Text(list[i], Hex);
            _shown.Add((go, list[i]));
        }
        Plugin.Logger.LogInfo($"Diary: {list.Count} save plaques ({hex.Length} colors): {string.Join(", ", list.ConvertAll(p => $"'{p.Title}'{(p.Code != null ? " live" : "")}{(p.Current ? " here" : "")} {p.LastPlayed:yyyy-MM-dd} {p.Hikers.Count} hikers [{string.Join(" ", p.Hikers.Select(h => string.Join("/", h)))}]"))}.");
    }

    // The ray of the look must hit the plaque. The board mesh of the copy gets a box if the template has no collider.
    private static void AddCollider(GameObject go)
    {
        MeshRenderer board = go.transform.Find("board")?.GetComponent<MeshRenderer>();
        if (board == null) return;
        board.gameObject.AddComponent<BoxCollider>();
    }

    private static void Clear()
    {
        foreach (var (go, _) in _shown) if (go != null) Object.Destroy(go);
        _shown.Clear();
        _key = "";
    }

    // The time of the last play in the save. The value is DateTime ticks (measured 2026-11-29: 639307782460273187 = 2026-11-20).
    private static System.DateTime? LastPlayed(SaveData s)
    {
        long v = s.lastPlayedTimeAsLong;
        if (v == 0) return null;
        try { return System.DateTime.FromBinary(v).ToLocalTime(); }
        catch { return null; }
    }

    // The hikers of a save: the players and the bodies of its Diary file, with their head, torso and legs colors.
    private static IReadOnlyList<int[]> Hikers(string uid)
    {
        if (string.IsNullOrEmpty(uid)) return System.Array.Empty<int[]>();
        if (_hikers.TryGetValue(uid, out var known)) return known;
        var list = new List<int[]>();
        var seen = new HashSet<string>();
        try
        {
            DiarySave save = DiaryStore.Read(DiaryStore.PathFor(DiaryHost.StoreDir, uid));
            ColorBook book = ColorPatches.Book;
            foreach (PlayerRecord p in save?.Players ?? new List<PlayerRecord>())
                if (seen.Add(p.Identifier)) list.Add(new[] { book?.Get(p.Identifier, 0) ?? -1, book?.Get(p.Identifier, 1) ?? -1, book?.Get(p.Identifier, 2) ?? -1 });
            foreach (BodyRecord b in save?.Bodies ?? new List<BodyRecord>())
                if (seen.Add(b.Identifier)) list.Add(new[] { b.HeadColor, b.TorsoColor, b.LegsColor });
        }
        catch (System.Exception e) { Plugin.Logger.LogWarning($"Diary: no hikers for the save {uid}: {e.Message}"); }
        return _hikers[uid] = list;
    }

    // The colors of the hikers (PlayerLookSet.colors), as RGB hex by color index.
    private static string[] Palette()
    {
        var sets = Resources.FindObjectsOfTypeAll<PlayerLookSet>();
        if (sets.Length == 0) return System.Array.Empty<string>();
        var colors = sets[0].colors;
        var hex = new string[colors.Length];
        for (int i = 0; i < colors.Length; i++) hex[i] = ColorUtility.ToHtmlStringRGB(colors[i].color);
        return hex;
    }

    // Test aid (Spike.TestPlaque): 10 s after the gameplay starts, stand 1.5 m in front of the plaque. Sit 4 s later.
    private static void TestStep(PlayerCharacter p)
    {
        if (TestPlaque < 0 || p == _testPlayer || TestPlaque >= _shown.Count || p.sitter == null) return;
        if (_testAt < 0f) { _testAt = Time.time + 10f; return; }
        if (Time.time < _testAt) return;
        Transform go = _shown[TestPlaque].Go.transform;
        if (!_testStood)
        {
            _testStood = true;
            _testAt = Time.time + 4f;
            Vector3 at = go.position + HintSigns.WallNormal * 1.5f;
            // The floor under the point: the first hit down from 0.5 m above the plaque center.
            if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out RaycastHit floor, 5f, ~0, QueryTriggerInteraction.Ignore)) at.y = floor.point.y;
            p.grease.Teleport(at, Quaternion.LookRotation(-HintSigns.WallNormal));
            Aim(p, go.position);
            Plugin.Logger.LogInfo($"Diary: test aid stands in front of the save plaque {TestPlaque} '{_shown[TestPlaque].Plaque.Title}'.");
            return;
        }
        Aim(p, go.position);
        _testPlayer = p;
        _testStood = false;
        _testAt = -1f;
        p.sitter.SetSittingLocal(true);
        Transform cam = p.cameraTransform;
        string hit = cam != null && Physics.Raycast(cam.position, cam.forward, out RaycastHit h, 10f, ~0, QueryTriggerInteraction.Ignore) ? $"'{h.collider.name}' at {h.distance:F2} m" : "none";
        Plugin.Logger.LogInfo($"Diary: test aid sits in front of the save plaque {TestPlaque} at {go.position}; camera {cam?.position} forward {cam?.forward}, hit {hit}, it looks at '{LookedAt(p)?.Title}'.");
    }

    // Test aid: turn the head of the player up or down to the point (headState x = yaw, y = pitch in degrees).
    private static void Aim(PlayerCharacter p, Vector3 target)
    {
        Transform cam = p.cameraTransform;
        if (cam == null) return;
        Vector3 d = target - cam.position;
        float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        p.head.headState = new Vector2(0f, pitch);
        p.playerNetworking.NetworkheadState = p.head.headState;
    }
}
