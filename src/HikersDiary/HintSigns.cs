using HikersDiary.Core;
using Mirror;
using UnityEngine;

namespace HikersDiary;

/// <summary>
/// The hint signs (#15, T4). The host writes the <c>new:</c> hint on the center sign and the <c>goto:</c> hint
/// (with the title and the session ID) on the right sign of the notice board in the start area. These are the
/// writable signs of the game, thus all players see them. <see cref="SignHint.Next"/> keeps the notes of the players.
/// </summary>
// [impl->REQ-HINT-SIGNS]
internal static class HintSigns
{
    internal static bool Enabled;
    internal static bool LookAtSigns; // test aid: 10 s after the gameplay starts, stand in front of the board
    private const string Board = "NoticeBoardWhiteboards";
    private static float _next;
    private static float _lookAt = -1f;

    internal static void Step()
    {
        if (!Enabled || Time.time < _next) return;
        _next = Time.time + 2f;
        PlayerCharacter local = DiaryHost.LocalPlayer();
        if (local == null) { _lookAt = -1f; return; }
        if (!NetworkServer.active) return;
        GameObject board = GameObject.Find(Board);
        if (board == null) return;
        string title = SaveManager.instance?.currentData?.slotName ?? "";
        string code = EOSPrivateLobbyManager.Instance?.CurrentLobbyCode ?? "";
        foreach (var sign in board.GetComponentsInChildren<PeckEffectTextInput>())
        {
            string wanted = sign.name.EndsWith("center") ? SignHint.New() : sign.name.EndsWith("right") ? SignHint.Goto(title, code) : null;
            string text = wanted == null ? null : SignHint.Next(sign.networkedText, wanted);
            if (text == null) continue;
            sign.ServerSetText(text, "");
            Plugin.Logger.LogInfo($"Diary: hint sign '{sign.name}': {text.Replace('\n', '/')}");
        }
        Look(local, board);
    }

    private static void Look(PlayerCharacter p, GameObject board)
    {
        if (!LookAtSigns) return;
        if (_lookAt < 0f) { _lookAt = Time.time + 10f; return; }
        if (_lookAt == 0f || Time.time < _lookAt) return;
        _lookAt = 0f;
        Transform c = board.GetComponentInChildren<PeckEffectTextInput>().transform;
        Vector3 fw = c.forward; fw.y = 0f; fw.Normalize();
        p.grease.Teleport(board.transform.position + fw * 3f, Quaternion.LookRotation(-fw));
    }
}
