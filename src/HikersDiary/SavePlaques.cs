using System.Collections.Generic;
using System.Linq;
using HikersDiary.Core;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HikersDiary;

/// <summary>
/// The save plaques (#9, T5c): an explainer plaque and a grid of copies of the hint plaque, to the right of the hint
/// plaques. There is one plaque for each local save and each friend session of this gameplay. A player sits and looks at the front of a plaque. The
/// sleep timeout becomes short, and when the player sleeps, <see cref="SaveSwitch"/> goes to the session of the plaque.
/// The copies are local objects: only the players with the mod see them.
/// </summary>
// [impl->REQ-SAVE-PLAQUES]
internal static class SavePlaques
{
    internal static bool Enabled;
    internal static int TestPlaque = -1; // test aid: 10 s after the gameplay starts, sit in front of this plaque

    private const int Columns = 6; // ponytail: a fixed grid of 2 x 6, add pages when a player has more saves
    private const float Margin = 0.1f; // the margin between the two hint plaques
    private const float Explainer = 1.1f; // the first grid of plaques started 1.1 m to the right of the hint plaques
    private const float LookDistance = 4f;
    private const float Stamp = 50f; // the diameter of one paper circle, in mm
    private const float Inset = 0.03f; // the stamps start 3 cm from the right and bottom edges

    private static readonly Vector3 Right = Vector3.Cross(HintSigns.WallNormal, Vector3.up).normalized;
    private static readonly List<(GameObject Go, SavePlaque Plaque)> _shown = new();
    private static GameObject _explainer;
    private static readonly Dictionary<string, IReadOnlyList<int[]>> _hikers = new(); // by save uid, for one session
    private static readonly List<FriendSession> _seen = new(); // the friend sessions of this gameplay, in the order seen
    private static string _key = "";
    private static float _next;
    private static float _testAt = -1f;
    private static PlayerCharacter _testPlayer;
    private static bool _testStood;

    internal static void Step()
    {
        if (!Enabled) return;
        PlayerCharacter local = DiaryHost.LocalPlayer();
        if (local == null) { Clear(); _hikers.Clear(); _seen.Clear(); _testAt = -1f; return; }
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
        List<FriendSession> live = SaveSwitch.Friends();
        foreach (FriendSession f in live)
        {
            // A session keeps its place. A new session with the title of a seen session (a new code) takes its place.
            int i = _seen.FindIndex(x => string.Equals(x.Title.Trim(), f.Title.Trim(), System.StringComparison.OrdinalIgnoreCase));
            if (i >= 0) _seen[i] = f;
            else _seen.Add(f);
        }
        bool host = NetworkServer.active;
        string currentUid = host ? SaveManager.instance?.currentData?.filenameUid : null;
        string currentCode = host ? null : EOSPrivateLobbyManager.Instance?.CurrentLobbyCode;
        string currentTitle = host ? null : EOSPrivateLobbyManager.Instance?.GetJoinedLobbyInfo()?.worldName;
        List<SavePlaque> list = PlaqueList.Build(locals, _seen, live.ConvertAll(f => f.Code), SaveSwitch.HasPassword,
            currentUid, currentCode, currentTitle, 2 * Columns);
        // The plaque of the current session shows the hikers in it now (a joined session has no Diary file here).
        IReadOnlyList<int[]> now = LiveHikers();
        for (int i = 0; i < list.Count; i++) if (list[i].Current) list[i] = list[i] with { Hikers = now };
        string key = string.Join("|", list.ConvertAll(p => $"{p.Title}/{p.Uid}/{p.Code}/{p.LastPlayed}/{p.Hikers.Count}/{p.Current}/{p.HasPassword}/{p.Ended}"));
        if (HintSigns.GotoPlaque == null || (key == _key && _explainer != null)) return;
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
        MeshRenderer tb = template.Find("board")?.GetComponent<MeshRenderer>();
        Bounds b = tb != null ? tb.bounds : new Bounds(template.position, new Vector3(0.4f, 1f, 0.4f));
        float h = b.size.y;
        float w = Width(tb);
        Vector3 wall = HintSigns.GotoAt + HintSigns.WallNormal * 0.03f;
        Vector3 top = Vector3.up * (h + Margin); // the row of the upper hint plaque
        // The explainer plaque: one plaque width to the right of the place of the first plaque of the first grid.
        _explainer = HintSigns.Copy(template, wall + Right * (Explainer + w) + top, rot, "HikersDiary sessions wall plaque");
        _explainer.GetComponentInChildren<TMP_Text>().text = PlaqueList.Explainer;
        // The first column: its left edge is at the right edge of the second plaque of the first grid (2 x 1.1 m).
        // The first row is half a plaque lower than the upper hint plaque.
        Vector3 first = wall + Right * (2f * Explainer + w) + top - Vector3.up * (h / 2f);
        var paper = Paper();
        for (int i = 0; i < list.Count; i++)
        {
            // The first row fills first, from the left. The second row is above it.
            Vector3 at = first + Right * ((w + Margin) * (i % Columns)) + (i < Columns ? Vector3.zero : Vector3.up * (h + Margin));
            GameObject go = HintSigns.Copy(template, at, rot, $"HikersDiary save plaque {i}");
            if (go.GetComponentInChildren<Collider>() == null) AddCollider(go);
            go.GetComponentInChildren<TMP_Text>().text = PlaqueList.Text(list[i]);
            Stamps(go, list[i].Hikers, rot, paper);
            _shown.Add((go, list[i]));
        }
        string Describe(SavePlaque p) =>
            $"'{p.Title}'{(p.Code != null ? " live" : "")}{(p.Ended ? " ended" : "")}{(p.Current ? " here" : "")}{(p.CanSwitch ? "" : " no-switch")} " +
            $"{p.LastPlayed:yyyy-MM-dd} [{string.Join(" ", p.Hikers.Select(x => string.Join("/", x)))}]";
        Plugin.Logger.LogInfo($"Diary: {list.Count} save plaques ({w:F2} m x {h:F2} m, paper {(paper.Card != null ? paper.Colors.Length + " colors" : "not found")}): {string.Join(", ", list.ConvertAll(Describe))}.");
    }

    // The width of the board: the middle size of its mesh box (the smallest is the thickness, the largest the height).
    private static float Width(MeshRenderer board)
    {
        Mesh mesh = board?.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh == null) return 0.55f;
        Vector3 s = Vector3.Scale(mesh.bounds.size, board.transform.lossyScale);
        float[] d = { Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z) };
        System.Array.Sort(d);
        return d[1];
    }

    // The paper circles of the moderation menu of the game (ModerationPlayerCard head, torso, legs), and its colors.
    private static (ModerationPlayerCard Card, Color[] Colors) Paper()
    {
        ModerationPlayerCard card = null;
        foreach (var c in Resources.FindObjectsOfTypeAll<ModerationPlayerCard>())
            if (c.head != null && c.head.sprite != null) { card = c; break; }
        // The look set of the players (PlayerCharacter.looks.lookSet). PlayerLookSet.GetColor gives the color of an index: the
        // struct array PlayerLookSet.colors reads as zeros through the interop (measured 2026-11-29).
        PlayerLookSet set = null;
        foreach (var pc in Object.FindObjectsOfType<PlayerCharacter>()) if (pc.looks?.lookSet != null) { set = pc.looks.lookSet; break; }
        _lookSet = set;
        if (card == null || set == null) return (null, System.Array.Empty<Color>());
        int n = set.colors?.Length ?? 0;
        var colors = new Color[n];
        for (int i = 0; i < n; i++) colors[i] = card.ToMenuColor(new PlayerLookSet.LookColor { color = set.GetColor(i) });
        Plugin.Logger.LogInfo($"Diary: paper look set '{set.name}', {n} colors, color 5 {set.GetColor(System.Math.Min(5, n - 1))} menu {(n > 5 ? colors[5] : Color.clear)}, card head {card.head.rectTransform.rect.size} torso {card.torso.rectTransform.rect.size} legs {card.legs.rectTransform.rect.size}.");
        return (card, colors);
    }

    // One column of 3 paper circles (head, torso, legs, from the top) for each hiker, in the bottom right corner of the
    // plaque. The first hiker is at the right. The circles are flat discs with a copy of the board material, thus the
    // world light falls on them as on the board.
    private static void Stamps(GameObject plaque, IReadOnlyList<int[]> hikers, Quaternion rot, (ModerationPlayerCard Card, Color[] Colors) paper)
    {
        if (hikers.Count == 0 || paper.Card == null) return;
        MeshRenderer board = plaque.transform.Find("board")?.GetComponent<MeshRenderer>();
        if (board == null) return;
        Bounds b = board.bounds;
        Vector3 corner = b.center + Right * (Width(board) / 2f - Inset) - Vector3.up * (b.size.y / 2f - Inset);
        // The front of the board: the first hit from 0.5 m in front of the wall.
        corner = Physics.Raycast(corner + HintSigns.WallNormal * 0.5f, -HintSigns.WallNormal, out RaycastHit hit, 1f, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point + HintSigns.WallNormal * 0.002f : corner + HintSigns.WallNormal * 0.02f;
        var root = new GameObject("HikersDiary stamps");
        root.transform.SetPositionAndRotation(corner, rot);
        root.transform.SetParent(plaque.transform, true);
        Image[] parts = { paper.Card.head, paper.Card.torso, paper.Card.legs };
        var (size, rise) = Layout(parts);
        float column = size[0] / 1000f; // m
        for (int k = 0; k < hikers.Count; k++)
            for (int j = 0; j < 3; j++)
            {
                var go = new GameObject($"stamp {k} {j}");
                go.transform.SetParent(root.transform, false);
                // The legs touch the bottom edge, the head is at the top, as in the moderation menu. In the local space
                // of the plaque rotation, +x is the right of the player, thus the next hiker is at -x.
                go.transform.localPosition = new Vector3(-(column / 2f + k * (column + 0.008f)), (size[2] / 2f + rise[j]) / 1000f, 0f);
                go.transform.localScale = Vector3.one * (size[j] / 1000f);
                go.AddComponent<MeshFilter>().sharedMesh = Disc();
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = PaperMaterial(hikers[k][j]);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
    }

    // The diameter of each circle (head, torso, legs) and the height of its center above the center of the legs, in mm.
    // The sizes come from the moderation card (measured: head 2.1, torso 1.6, legs 2.1). In the menu the circles touch
    // (the operator's screenshot), thus each center is half of its diameter and half of the diameter below it higher.
    private static (float[] Size, float[] Rise) Layout(Image[] parts)
    {
        float head = parts[0].rectTransform.rect.height;
        float Part(int j) => head > 0f ? Stamp * parts[j].rectTransform.rect.height / head : (j == 1 ? 0.76f * Stamp : Stamp);
        float[] size = { Part(0), Part(1), Part(2) };
        float torso = (size[2] + size[1]) / 2f;
        return (size, new[] { torso + (size[1] + size[0]) / 2f, torso, 0f });
    }

    // A disc of diameter 1 in the XY plane. Its front is -z: the side that a player in front of the plaque sees.
    private static Mesh _disc;
    private static Mesh Disc()
    {
        if (_disc != null) return _disc;
        const int n = 32;
        var v = new Vector3[n + 1];
        var nm = new Vector3[n + 1];
        var uv = new Vector2[n + 1];
        var t = new int[n * 3];
        nm[0] = Vector3.back;
        uv[0] = new Vector2(0.5f, 0.5f);
        for (int i = 0; i < n; i++)
        {
            float a = 2f * Mathf.PI * i / n;
            v[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.5f;
            nm[i + 1] = Vector3.back;
            uv[i + 1] = new Vector2(0.5f + v[i + 1].x, 0.5f + v[i + 1].y);
            // Clockwise as seen from -z: the center, then the next angle, then this angle.
            t[i * 3] = 0;
            t[i * 3 + 1] = (i + 1) % n + 1;
            t[i * 3 + 2] = i + 1;
        }
        _disc = new Mesh { name = "HikersDiary disc" };
        _disc.vertices = v;
        _disc.normals = nm;
        _disc.uv = uv;
        _disc.triangles = t;
        return _disc;
    }

    // One material for each color: the lit body material of the game for the player color (PlayerLookSet.GetMaterial).
    // The board shader ('Better Lit/Lit') did not take a color or an albedo texture (measured 2026-11-29).
    private static readonly Dictionary<int, Material> _paper = new();
    private static PlayerLookSet _lookSet;
    private static Material PaperMaterial(int index)
    {
        if (_paper.TryGetValue(index, out Material m) && m != null) return m;
        int n = _lookSet?.colors?.Length ?? 0;
        m = index >= 0 && index < n ? _lookSet.GetMaterial(_lookSet.GetColor(index)) : null;
        if (m == null && n > 0) m = _lookSet.GetMaterial(Color.gray);
        return _paper[index] = m;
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
        if (_explainer != null) Object.Destroy(_explainer);
        _explainer = null;
        _shown.Clear();
        _key = "";
    }

    // The players and the bodies of the current session, with their head, torso and legs colors.
    private static IReadOnlyList<int[]> LiveHikers()
    {
        var list = new List<int[]>();
        foreach (var pc in Object.FindObjectsOfType<PlayerCharacter>())
        {
            PlayerNetworking n = pc.playerNetworking;
            if (n != null) list.Add(new[] { n.NetworklookIdHead, n.NetworklookIdTorso, n.NetworklookIdLegs });
        }
        foreach (var c in Object.FindObjectsOfType<Corpse>())
            list.Add(new[] { c.NetworkheadColorIndex, c.NetworktorsoColorIndex, c.NetworklegsColorIndex });
        return list;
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
            if (p.sitter.isSittingLocal) p.sitter.SetSittingLocal(false); // a resumed seat: stand up first, as a player does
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
