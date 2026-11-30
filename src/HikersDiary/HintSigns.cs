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
    internal static readonly Vector3 GotoAt = new(-213.97f, 33.57f, -525.11f); // the center of the goto: plaque, on the wall
    internal static readonly Vector3 WallNormal = new(-0.75f, 0f, 0.66f);
    private static readonly Vector3 LampAt = new(-221.88f, 43.54f, -526.74f); // under the red rail (second mark)
    // The flood light points at the plaques and at the place of the pegboards (1 m to the right of the plaques).
    private static readonly Vector3 LightTarget = new(-214.63f, 33.4f, -525.86f);
    internal const string Template = "Fineprint_Objects"; // 0.55 m x 1 m
    private const string LampRail = "TeachingLighting_rail";
    private const string LampName = "Light_DownLight"; // a flood light on the rail: Lamp_Spotlight (hinge, head, light)

    private static GameObject _new, _goto, _lamp;
    internal static GameObject GotoPlaque => _goto;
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
        Transform plaque = null, lamp = null, rail = null;
        foreach (var t in Object.FindObjectsOfType<Transform>(true))
        {
            if (t.name == Template) plaque = t;
            else if (t.name == LampRail) rail = t;
            // A flood light that hangs from the rail. The copy is only its lamp, not its peck switch.
            else if (lamp == null && t.name == LampName && t.gameObject.activeInHierarchy && Under(t, LampRail)) lamp = t.Find("Lamp_Spotlight");
        }
        if (plaque == null) return;
        Quaternion rot = Quaternion.LookRotation(-WallNormal);
        Vector3 at = GotoAt + WallNormal * 0.03f;
        _goto = Copy(plaque, at, rot, "HikersDiary goto plaque");
        _gotoText = _goto.GetComponentInChildren<TMP_Text>();
        _shown = null;
        float up = Height(plaque) + 0.1f;
        _new = Copy(plaque, at + Vector3.up * up, rot, "HikersDiary new plaque");
        _new.GetComponentInChildren<TMP_Text>().text = SignHint.New();
        if (lamp != null && _lamp == null)
        {
            // The top of the hinge touches the bottom of the rail tube (the point that the operator marked). The parent of
            // the lamp turns, thus the copy is under the rail root.
            float railHere = Up(new Vector3(LampAt.x, LampAt.y - 3f, LampAt.z), out float r) ? r : LampAt.y;
            _lamp = Object.Instantiate(lamp.gameObject, new Vector3(LampAt.x, railHere - 1f, LampAt.z), lamp.rotation, rail);
            Aim(_lamp.transform);
            MeshRenderer hinge = _lamp.transform.Find("Spotlight_Hinge")?.GetComponent<MeshRenderer>();
            if (hinge != null) _lamp.transform.position += Vector3.up * (railHere + 0.02f - hinge.bounds.max.y);
            Aim(_lamp.transform);
            Plugin.Logger.LogInfo($"Diary: flood light rail {railHere:F2}, hinge top {(hinge == null ? -1f : hinge.bounds.max.y):F2}, light at {_lamp.transform.position}.");
            _lamp.name = "HikersDiary lamp";
        }
        Plugin.Logger.LogInfo($"Diary: hint plaques at {_goto.transform.position} and {_new.transform.position}, flood light {(_lamp == null ? "not found" : _lamp.transform.position.ToString())}.");
    }

    // Turn the lamp about the vertical axis to the target, then turn the head (with the light) down to it.
    private static void Aim(Transform lamp)
    {
        Light light = lamp.GetComponentInChildren<Light>();
        Transform head = lamp.Find("Spotlight_Lamp");
        if (light == null || head == null) return;
        Vector3 to = LightTarget - light.transform.position;
        Vector3 f = light.transform.forward;
        lamp.rotation = Quaternion.FromToRotation(new Vector3(f.x, 0f, f.z), new Vector3(to.x, 0f, to.z)) * lamp.rotation;
        head.rotation = Quaternion.FromToRotation(light.transform.forward, to.normalized) * head.rotation;
        Plugin.Logger.LogInfo($"Diary: flood light at {light.transform.position} points {light.transform.forward} ({light.type}, range {light.range}, angle {light.spotAngle}).");
    }

    // The height of the rail above a point (the first hit on the rail mesh, up to 20 m).
    private static bool Up(Vector3 from, out float y)
    {
        y = 0f;
        foreach (var h in Physics.RaycastAll(from + Vector3.up * 0.5f, Vector3.up, 20f, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.name == "Spawn_LightRig_rail" && (y == 0f || h.point.y < y)) y = h.point.y;
        return y != 0f;
    }

    internal static float Height(Transform plaque) => plaque.Find("board")?.GetComponent<MeshRenderer>()?.bounds.size.y ?? 0.5f;

    internal static GameObject Copy(Transform template, Vector3 at, Quaternion rot, string name)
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
