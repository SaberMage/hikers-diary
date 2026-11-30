using HikersDiary.Core;
using Mirror;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HikersDiary;

/// <summary>
/// The hint plaques (#15, T4). The mod copies a fineprint plaque of the teaching area two times and puts the copies on
/// the wall of the spawn building, in the part of the start area that a new player can walk to. The upper plaque gives
/// the <c>new:</c> hint, the lower plaque the <c>goto:</c> hint with the title and the session ID. It also copies a
/// pendant lamp of the rail above. The copies are local objects: only the players with the mod see them.
/// </summary>
// [impl->REQ-HINT-SIGNS]
internal static class HintSigns
{
    internal static bool Enabled;
    internal static bool LookAtSigns; // test aid: 10 s after the gameplay starts, stand in front of the plaques

    // The operator marked these points on 2026-11-29 (test aid Spike.SignMarker).
    private static readonly Vector3 GotoAt = new(-213.97f, 33.57f, -525.11f); // the center of the goto: plaque, on the wall
    private static readonly Vector3 WallNormal = new(-0.75f, 0f, 0.66f);
    private static readonly Vector3 LampAt = new(-217.44f, 44.10f, -527.46f); // under the red rail
    private const string NewTemplate = "Fineprint_Controls"; // 0.55 m x 0.5 m
    private const string GotoTemplate = "Fineprint_Objects"; // 0.55 m x 1 m
    private const string LampRail = "TeachingLighting_rail";
    private const string LampName = "Light_PendantLamp (1)";

    private static GameObject _new, _goto, _lamp;
    private static TMP_Text _gotoText;
    private static string _shown;
    private static float _next;
    private static float _lookAt = -1f;
    private static int _lookCount;

    internal static void Step()
    {
        if (!Enabled || Time.time < _next) return;
        _next = Time.time + 2f;
        PlayerCharacter local = DiaryHost.LocalPlayer();
        if (local == null) { _lookAt = -1f; return; }
        if (_goto == null) Build();
        if (_goto == null) return;
        string text = SignHint.Goto(Title(), EOSPrivateLobbyManager.Instance?.CurrentLobbyCode ?? "");
        if (text != _shown) { _gotoText.text = text; _shown = text; }
        Look(local);
    }

    // The save of the host, or the world of the joined session (the same rule as the switch screen).
    private static string Title() =>
        NetworkServer.active ? SaveManager.instance?.currentData?.slotName ?? "" :
        EOSPrivateLobbyManager.Instance?.GetJoinedLobbyInfo()?.worldName ?? "";

    private static void Build()
    {
        Transform newT = null, gotoT = null, lamp = null, rail = null;
        foreach (var t in Object.FindObjectsOfType<Transform>(true))
        {
            if (t.name == NewTemplate) newT = t;
            else if (t.name == GotoTemplate) gotoT = t;
            else if (t.name == LampRail) rail = t;
            // The lamp that hangs in the start area. The other copies on the rail are not active.
            else if (t.name == LampName && t.gameObject.activeInHierarchy && Under(t, LampRail)) lamp = t;
        }
        if (newT == null || gotoT == null) return;
        Quaternion rot = Quaternion.LookRotation(-WallNormal);
        Vector3 at = GotoAt + WallNormal * 0.03f;
        _goto = Copy(gotoT, at, rot, "HikersDiary goto plaque");
        _gotoText = _goto.GetComponentInChildren<TMP_Text>();
        _shown = null;
        float up = Height(gotoT) / 2f + Height(newT) / 2f + 0.1f;
        _new = Copy(newT, at + Vector3.up * up, rot, "HikersDiary new plaque");
        _new.GetComponentInChildren<TMP_Text>().text = SignHint.New();
        if (lamp != null && _lamp == null)
        {
            // The lamp keeps its height (the cable goes up to the rail). Its parent turns, thus the copy is under the rail root.
            _lamp = Object.Instantiate(lamp.gameObject, new Vector3(LampAt.x, lamp.position.y, LampAt.z), lamp.rotation, rail);
            _lamp.name = "HikersDiary lamp";
        }
        Plugin.Logger.LogInfo($"Diary: hint plaques at {_goto.transform.position} and {_new.transform.position}, lamp {(_lamp == null ? "not found" : _lamp.transform.position.ToString())}.");
    }

    private static float Height(Transform plaque) => plaque.Find("board")?.GetComponent<MeshRenderer>()?.bounds.size.y ?? 0.5f;

    private static GameObject Copy(Transform template, Vector3 at, Quaternion rot, string name)
    {
        GameObject go = Object.Instantiate(template.gameObject, at, rot, template.parent);
        go.name = name;
        go.SetActive(true);
        foreach (var l in go.GetComponentsInChildren<LocalizedText>(true)) Object.Destroy(l); // else the game puts its text back
        return go;
    }

    private static bool Under(Transform t, string name)
    {
        for (; t != null; t = t.parent) if (t.name == name) return true;
        return false;
    }

    private static void Look(PlayerCharacter p)
    {
        if (!LookAtSigns) return;
        if (_lookAt < 0f) { _lookAt = Time.time + 10f; return; }
        if (_lookAt == 0f || Time.time < _lookAt) return;
        // First 3 m in front of the plaques, then 12 m (the lamp is in view), then stop.
        bool near = _lookAt < 1e6f && _lookCount++ == 0;
        _lookAt = near ? Time.time + 15f : 0f;
        p.grease.Teleport(new Vector3(GotoAt.x, 32.3f, GotoAt.z) + WallNormal * (near ? 3f : 12f), Quaternion.LookRotation(-WallNormal));
        Plugin.Logger.LogInfo($"Diary: look at the hint plaques from {(near ? 3 : 12)} m.");
    }
}
