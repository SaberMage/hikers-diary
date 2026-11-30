using System.Runtime.InteropServices;
using Mirror;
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
        // T5c (#9): the texts of the friend cards of the JOIN GAME screen (the label of the player names).
        foreach (JoinFriendCard card in Resources.FindObjectsOfTypeAll<JoinFriendCard>())
        {
            foreach (var t in card.GetComponentsInChildren<TMPro.TMP_Text>(true))
            {
                LocalizedText lt = t.GetComponent<LocalizedText>();
                Plugin.Logger.LogInfo($"SignMarker: JOINCARD '{card.name}' text '{t.name}' = '{t.text}' key '{lt?.key}' raw '{lt?.rawValue}'");
            }
            break;
        }

        // T5b (#9): is a peg tile a scene object or a prefab, and how do the pegboard homes get their tickets.
        static string Ref(SeaShell.ShellReference r) => $"(netId {r.netId} ticket {r.ticket} index {r.index})";
        Prop tile = null;
        int tiles = 0, sceneTiles = 0;
        foreach (Prop p in UnityEngine.Object.FindObjectsOfType<Prop>(true))
        {
            if (p.GetComponent<PegTileRenderer>() == null) continue;
            tiles++;
            NetworkIdentity id = p.networkIdentity;
            if (id != null && id.sceneId != 0) sceneTiles++;
            if (tile != null) continue;
            tile = p;
            Plugin.Logger.LogInfo($"SignMarker: TILE '{Path(p.transform)}' sceneId {id?.sceneId} assetId {id?.assetId} netId {id?.netId} startHome '{(p.startHome != null ? Path(p.startHome.transform) : "none")}' home {Ref(p.propHomeShellReference)} saveType {p.propSaveType} saveName {p.saveablePropName}");
        }
        Plugin.Logger.LogInfo($"SignMarker: TILE count {tiles}, with sceneId {sceneTiles}.");

        int prefabs = 0;
        GameObject tilePrefab = null;
        foreach (var kv in NetworkClient.prefabs)
        {
            prefabs++;
            GameObject go = kv.Value;
            bool isTile = go.GetComponentInChildren<PegTileRenderer>(true) != null;
            bool isProp = go.GetComponent<Prop>() != null;
            if (isTile && tilePrefab == null) tilePrefab = go;
            if (isTile || isProp || go.name.ToLowerInvariant().Contains("peg"))
                Plugin.Logger.LogInfo($"SignMarker: PREFAB {kv.Key:X} '{go.name}' prop {isProp} tile {isTile} shell {go.GetComponentInChildren<SeaShell>(true) != null}");
        }
        Plugin.Logger.LogInfo($"SignMarker: PREFAB count {prefabs}.");

        PropHomeBlock board = null;
        foreach (PropHomeBlock b in UnityEngine.Object.FindObjectsOfType<PropHomeBlock>(true))
            if (b.name.StartsWith("PegBoard5Slot")) { board = b; break; }
        if (board != null)
        {
            SeaShell shell = board.GetComponentInParent<SeaShell>(true);
            Plugin.Logger.LogInfo($"SignMarker: BOARD '{Path(board.transform)}' shell '{(shell != null ? Path(shell.transform) : "none")}' netId {shell?.networkIdentity?.netId} sceneId {shell?.networkIdentity?.sceneId} homes in shell {shell?.propHomes?.Count}");
            foreach (PropHome h in board.homes)
                Plugin.Logger.LogInfo($"SignMarker: BOARD home '{h.name}' ticket {h.ticket} ref {Ref(h.shellReference)} pinned '{h.pinnedProp?.name}' group {h.pinGroup}");
        }
        // T5b also tried to spawn a tile copy and a pegboard copy; M2-PLAN T5b records the result.
    }

    private static void Dump(Transform t, int depth, int max = 8)
    {
        if (depth > max) return;
        string names = "";
        foreach (var c in t.GetComponents<Component>()) names += c.GetIl2CppType().Name + " ";
        Plugin.Logger.LogInfo($"SignMarker: {new string(' ', depth * 2)}{t.name} at {t.position} rot {t.eulerAngles} forward {t.forward} scale {t.lossyScale} active {t.gameObject.activeInHierarchy} [{names}]");
        Light l = t.GetComponent<Light>();
        if (l != null)
            Plugin.Logger.LogInfo($"SignMarker: {new string(' ', depth * 2)}  light {l.type} on {l.enabled} range {l.range} angle {l.spotAngle} intensity {l.intensity} color {l.color} shadows {l.shadows} mask {l.cullingMask}");
        for (int i = 0; i < t.childCount; i++) Dump(t.GetChild(i), depth + 1, max);
    }

    private static string Path(Transform t)
    {
        string s = t.name;
        for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }
}
