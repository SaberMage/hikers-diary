using System.Runtime.InteropServices;
using UnityEngine;

namespace HikersDiary;

/// <summary>
/// Test aid for T4 (#15): the operator walks in the start area and pushes F8. The mod logs the position of the hand,
/// the camera, and the point and the normal of the surface in the center of the view. 10 s after the gameplay
/// starts, it also logs the plaques of the teaching area, to find a plaque to copy.
/// </summary>
internal static class SignMarker
{
    internal static bool Enabled;
    private const int F8 = 0x77;
    private static bool _down;
    private static float _dumpAt = -1f;
    private static int _mark;

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    internal static void Step()
    {
        if (!Enabled) return;
        PlayerCharacter p = DiaryHost.LocalPlayer();
        if (p == null) { _dumpAt = -1f; return; }
        if (_dumpAt < 0f) _dumpAt = Time.time + 10f;
        else if (_dumpAt > 0f && Time.time >= _dumpAt) { _dumpAt = 0f; DumpTeaching(); }
        bool down = (GetAsyncKeyState(F8) & 0x8000) != 0;
        if (down && !_down) Mark(p);
        _down = down;
    }

    private static void Mark(PlayerCharacter p)
    {
        _mark++;
        Transform cam = p.cameraTransform;
        Transform hand = p.hands?.grasper;
        string hit = "none";
        if (cam != null && Physics.Raycast(cam.position, cam.forward, out RaycastHit h, 20f, ~0, QueryTriggerInteraction.Ignore))
            hit = $"{h.point} normal {h.normal} dist {h.distance:F2} on '{Path(h.collider.transform)}'";
        Plugin.Logger.LogInfo($"SignMarker {_mark}: hand {hand?.position} player {p.transform.position} camera {cam?.position} forward {cam?.forward} hit {hit}.");
    }

    private static void DumpTeaching()
    {
        foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>(true))
        {
            if (t.name == "TeachingLighting_rail") Dump(t, 0);
            if (t.name.StartsWith("Fineprint_"))
            {
                var tmp = t.GetComponentInChildren<TMPro.TMP_Text>(true);
                Plugin.Logger.LogInfo($"SignMarker: {t.name} size {tmp?.fontSize} auto {tmp?.enableAutoSizing} rect {tmp?.rectTransform.sizeDelta} board {t.Find("board")?.GetComponent<MeshRenderer>()?.bounds.size} text '{tmp?.text?.Replace('\n', '/')}'");
            }
        }
    }

    private static void Dump(Transform t, int depth)
    {
        if (depth > 8) return;
        string names = "";
        foreach (var c in t.GetComponents<Component>()) names += c.GetIl2CppType().Name + " ";
        Plugin.Logger.LogInfo($"SignMarker: {new string(' ', depth * 2)}{t.name} at {t.position} rot {t.eulerAngles} forward {t.forward} scale {t.lossyScale} active {t.gameObject.activeInHierarchy} [{names}]");
        Light l = t.GetComponent<Light>();
        if (l != null)
            Plugin.Logger.LogInfo($"SignMarker: {new string(' ', depth * 2)}  light {l.type} on {l.enabled} range {l.range} angle {l.spotAngle} intensity {l.intensity} color {l.color} shadows {l.shadows} mask {l.cullingMask}");
        for (int i = 0; i < t.childCount; i++) Dump(t.GetChild(i), depth + 1);
    }

    private static string Path(Transform t)
    {
        string s = t.name;
        for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }
}
