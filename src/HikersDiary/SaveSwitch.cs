using System.Collections.Generic;
using HarmonyLib;
using HikersDiary.Core;
using Mirror;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HikersDiary;

/// <summary>
/// The local save switch (#14, T3c). The player types a <c>new:</c> or <c>goto:</c> command in the chat and sits.
/// The sleep timeout becomes short. When the player sleeps, the view and the audio decrease to zero. Then the mod
/// disconnects, and the steps of the game start host the target save. <see cref="SwitchSequence"/> holds the order.
/// </summary>
// [impl->REQ-SAVE-SWITCH]
internal static class SaveSwitch
{
    internal static bool Enabled;

    /// <summary>True from the fade-out to the disconnection: the player input stops (T3e).</summary>
    internal static bool FadingOut => _seq?.Phase is SwitchPhase.FadeOut or SwitchPhase.Disconnect;
    // The sleep timeout while the player sits with a command: the drowsy view starts at once (T3e).
    private const float SleepSeconds = 0.1f;
    // The sleep timeout while the player sits and looks at a save plaque (#9, T5c).
    private const float PlaqueSleepSeconds = 3f;
    private static string _targetUid; // the save of a plaque switch: the target is the uid, not the title
    internal static string TestCommand = "";

    private static SwitchSequence _seq;
    private static float _initialTimeout = -1f;
    private static string _lastState = "";
    private static string _leftUid; // the save of the session that the player left, if the player was the host
    private static float _wakeCheckAt = -1f;

    /// <summary>One log line 1 s after the wake at the end of a switch: the player keeps the saved sit.</summary>
    internal static void CheckAfterWake() => _wakeCheckAt = Time.time + 1f;

    // One log line 1 s after a wake: with no target, the player must stand and must not sleep.
    private static void WakeCheck()
    {
        if (_wakeCheckAt < 0f || Time.time < _wakeCheckAt) return;
        _wakeCheckAt = -1f;
        PlayerCharacter p = DiaryHost.LocalPlayer();
        Plugin.Logger.LogInfo($"Diary: switch after the wake: sit {Seated(p)}, sleep {p?.sleeper?.combinedIsSleeping}, timeout {p?.sleeper?.timeTilSleep}.");
    }

    // A goto: command to a session (T3d): the target, and the result of the lobby check (null = no result yet).
    private const float LookupSeconds = 10f;
    private static SwitchTarget _join;
    private static bool? _found;
    private static float _lookupAt;
    private static int _lookup;
    private static PasswordBook _passwords = new();
    private static bool _plaqueJoin; // a join from a plaque: a failed join never loads the local copy (T5c)
    private static PlayerCharacter _plaquePlayer;
    private static bool _plaqueStood; // the local player stood one time in this gameplay
    private static float _standSince = -1f;
    private const float StandSeconds = 1.5f;

    /// <summary>True if the password book has a password for the title (a plaque join needs one, T5c).</summary>
    internal static bool HasPassword(string title) => _passwords.Get(title).Length > 0;
    private static string _passwordPath;

    internal static void OpenPasswords(string storeDir)
    {
        _passwordPath = System.IO.Path.Combine(storeDir, "passwords.json");
        _passwords = PasswordBook.Read(_passwordPath);
    }

    // [impl->REQ-FRIEND-JOIN]
    internal static void KeepPassword(string title, string password)
    {
        if (!_passwords.Set(title, password)) return;
        try { _passwords.Write(_passwordPath); }
        catch (System.Exception e) { Plugin.Logger.LogWarning($"Diary: cannot write the passwords: {e.Message}"); }
    }

    private static bool TargetReady => _join == null || _found != null || Time.time - _lookupAt >= LookupSeconds;

    internal static void Step()
    {
        if (!Enabled) return;
        SwitchJoin.Step();
        SwitchScreen.Step();
        WakeCheck();
        if (!SwitchScreen.HasMusic && !NetworkClient.active) SwitchScreen.KeepMusic(Object.FindObjectOfType<MenuMusicPlayer>());
        _seq ??= new SwitchSequence(GameStart.FadeSeconds);
        TestStep();
        PlayerCharacter local = DiaryHost.LocalPlayer();
        if (_seq.Phase == SwitchPhase.Idle) { PlaqueStep(local); return; }
        if (local == null || local.sleeper == null || local.sitter == null) return;

        float now = Time.time;
        bool sitting = Seated(local), sleeping = local.sleeper.combinedIsSleeping;
        string state = $"sit {sitting} sleep {sleeping}";
        if (state != _lastState) Plugin.Logger.LogInfo($"Diary: switch {_seq.Phase}: {_lastState = state} at {now:0.00} s.");

        SwitchPhase before = _seq.Phase;
        SwitchPhase after = _seq.Step(now, sitting, sleeping, TargetReady);
        SetTimeout(local.sleeper, _seq.ShortTimeout);
        if (after != before)
        {
            Plugin.Logger.LogInfo($"Diary: switch {before} -> {after} at {now:0.00} s.");
            if (after == SwitchPhase.FadeOut)
            {
                SwitchScreen.Show(OldTitle(), TargetTitle());
                GameStart.HoldSwitchInput(true);
            }
            else if (after == SwitchPhase.Idle)
            {
                SwitchScreen.Hide();
                Cursor.visible = true; // the fade-out hid it
                GameStart.HoldSwitchInput(false);
            }
            else if (after == SwitchPhase.Disconnect) Disconnect(local);
        }
        if (_seq.Phase is SwitchPhase.FadeOut or SwitchPhase.Disconnect)
        {
            SwitchScreen.Set(_seq.Cover(now));
            Cursor.visible = false;
        }
    }

    /// <summary>A command from the local chat. Returns false if the target is not valid. Then the switch does not start.</summary>
    internal static bool Arm(ChatCommand cmd)
    {
        SwitchTarget join = null;
        if (cmd.Kind == ChatCommandKind.Goto)
        {
            SwitchTarget t = ResolveGoto(cmd.Target);
            if (t.Kind is TargetKind.None or TargetKind.Ambiguous)
            {
                Plugin.Logger.LogWarning($"Diary: switch command not done: '{cmd.Target}' is {(t.Kind == TargetKind.None ? "not a save, a friend session or a session ID" : "the title of two or more saves or friend sessions")}.");
                return false;
            }
            if (t.Kind == TargetKind.Join && !NetworkServer.active && NetworkClient.isConnected &&
                string.Equals(EOSPrivateLobbyManager.Instance?.CurrentLobbyCode, t.Code, System.StringComparison.OrdinalIgnoreCase))
            {
                Plugin.Logger.LogWarning($"Diary: switch command not done: the player is in the session {t.Code} now.");
                return false;
            }
            if (t.Kind == TargetKind.Join) join = t;
        }
        else if (Resolve(cmd, false, out _, out _) == null) return false;
        _targetUid = null;
        _plaqueJoin = false;
        _seq ??= new SwitchSequence(GameStart.FadeSeconds);
        _seq.Arm(cmd);
        _join = join;
        _lookup++; // a new command makes the result of an old lobby check stale
        if (join != null) StartLookup(join);
        Plugin.Logger.LogInfo($"Diary: switch command {cmd.Kind} '{cmd.Target}' ({cmd.Players?.ToString() ?? "no"} player count). Sit and sleep to switch.");
        return true;
    }

    /// <summary>
    /// The player sits: on the ground (the sit key, <c>PlayerSitter.isSittingLocal</c>) or in a seat of the game (a
    /// <c>PlayerPose</c>: it sets <c>PlayerPoser.currentPose</c>, not <c>isSittingLocal</c>).
    /// </summary>
    // [impl->REQ-SAVE-SWITCH]
    internal static bool Seated(PlayerCharacter p) =>
        p != null && ((p.sitter != null && p.sitter.isSittingLocal) || p.poser?.currentPose != null);

    // A player who sits and looks at a save plaque gets a short sleep timeout. At the start of the sleep, the switch
    // to the session of the plaque starts.
    // [impl->REQ-SAVE-PLAQUES]
    private static void PlaqueStep(PlayerCharacter local)
    {
        if (!SavePlaques.Enabled || local?.sleeper == null || local.sitter == null) return;
        // A save can resume with the player on a seat in front of a plaque. Thus a plaque starts a switch only after the
        // player stood one time in this gameplay (operator, 2026-11-29).
        // The restore of the save sits the player during the game start, after a short time of standing (measured
        // 2026-11-29: WaitView at 204.4 s, the seat at 205 s). Thus only a stand after the game start counts.
        // A stand must also last 1.5 s: the restore can come with no game start (AutoHost), after 0.6 s of standing.
        if (local != _plaquePlayer || GameStart.Active) { _plaquePlayer = local; _plaqueStood = false; _standSince = -1f; }
        else if (Seated(local)) _standSince = -1f;
        else if (_standSince < 0f) _standSince = Time.time;
        else if (Time.time - _standSince >= StandSeconds) _plaqueStood = true;
        SavePlaque plaque = Seated(local) && _plaqueStood ? SavePlaques.LookedAt(local) : null;
        if (plaque?.CanSwitch != true) plaque = null;
        SetTimeout(local.sleeper, plaque != null, PlaqueSleepSeconds);
        if (plaque == null || !local.sleeper.combinedIsSleeping) return;
        if (plaque.Code != null)
        {
            if (!Arm(new ChatCommand(ChatCommandKind.Goto, plaque.Code, "", null))) return;
            _plaqueJoin = true;
        }
        else
        {
            _seq.Arm(new ChatCommand(ChatCommandKind.Goto, plaque.Title, "", null));
            _join = null;
            _lookup++;
            _targetUid = plaque.Uid;
        }
        Plugin.Logger.LogInfo($"Diary: switch from the save plaque '{plaque.Title}' ({plaque.Code ?? plaque.Uid}).");
    }

    // While the player sits with a command, the game uses the short sleep timeout. Then the initial value again.
    private static void SetTimeout(PlayerSleeper s, bool shortTimeout, float seconds = SleepSeconds)
    {
        if (shortTimeout)
        {
            if (_initialTimeout < 0f) _initialTimeout = s.timeTilSleep;
            s.timeTilSleep = seconds;
        }
        else if (_initialTimeout >= 0f)
        {
            s.timeTilSleep = _initialTimeout;
            _initialTimeout = -1f;
        }
    }

    // [impl->REQ-FRIEND-JOIN]
    private static SwitchTarget ResolveGoto(string target) =>
        SwitchTarget.Resolve(target, Titles(SaveManager.GetAllSaveDatasInFolder()), Friends(), IsCode);

    private static bool IsCode(string code) => EOSPrivateLobbyManager.IsValidCode(code, 6);

    /// <summary>The friend sessions of the game (rich presence). The list is also there during the gameplay (T3d-1).</summary>
    internal static List<FriendSession> Friends()
    {
        var list = new List<FriendSession>();
        try
        {
            var lobbies = FriendGamePresenceManager.Presence?.CurrentLobbies?.TryCast<Il2CppSystem.Collections.Generic.List<BigWalkLobbyData>>();
            // One entry for each friend in a session: one session for each code, with the names of its friends (T5c).
            for (int i = 0; lobbies != null && i < lobbies.Count; i++)
            {
                BigWalkLobbyData l = lobbies[i];
                if (string.IsNullOrEmpty(l.lobbyCode) || string.IsNullOrEmpty(l.roomName)) continue;
                string name = l.userName ?? "";
                int at = list.FindIndex(s => string.Equals(s.Code, l.lobbyCode, System.StringComparison.OrdinalIgnoreCase));
                if (at < 0) list.Add(new FriendSession(l.lobbyCode, l.roomName, name));
                else if (name.Length > 0) list[at] = list[at] with { Players = list[at].Players.Length > 0 ? $"{list[at].Players}, {name}" : name };
            }
        }
        catch (System.Exception e) { Plugin.Logger.LogWarning($"Diary: no friend sessions: {e.Message}"); }
        return list;
    }

    // The lobby check of a join: does the session exist, and what is its title? A new command makes an old result stale.
    // [impl->REQ-FRIEND-JOIN]
    private static void StartLookup(SwitchTarget t)
    {
        int id = ++_lookup;
        _found = null;
        _lookupAt = Time.time;
        bool started = EosLobby.FindById(t.Code, (found, title) =>
        {
            if (id != _lookup) return;
            _found = found;
            if (title.Length > 0) _join = new SwitchTarget(_join.Kind, _join.Index, _join.Code, title); // no "with": Nullable is off here
        });
        if (!started) _found = false;
    }

    // The title of the session that the player leaves: the save of the host, or the world of the joined session.
    private static string OldTitle() =>
        NetworkServer.active ? SaveManager.instance?.currentData?.slotName ?? "" :
        EOSPrivateLobbyManager.Instance?.GetJoinedLobbyInfo()?.worldName ?? "";

    private static string TargetTitle()
    {
        if (_join != null) return _join.Title.Length > 0 ? _join.Title : _join.Code;
        ChatCommand cmd = _seq.Command;
        string title = cmd == null ? "" : Resolve(cmd, false, out _, out _)?.slotName;
        return string.IsNullOrEmpty(title) ? cmd?.Target ?? "" : title;
    }

    private static void Disconnect(PlayerCharacter local)
    {
        ChatCommand cmd = _seq.Command;
        _leftUid = NetworkServer.active ? SaveManager.instance?.currentData?.filenameUid : null;
        System.Action host = () => HostTarget(cmd);
        // [impl->REQ-FRIEND-JOIN]
        if (_join != null)
        {
            SwitchTarget join = _join;
            bool typed = cmd.Password.Length > 0;
            // A typed password or a plaque join: a failed join goes back to the save that the player left (the bad
            // password flow), never to the local copy.
            bool strict = typed || _plaqueJoin;
            if (_found == true)
            {
                string pw = typed ? cmd.Password : _passwords.Get(join.Title);
                SwitchScreen.SetTarget(TargetTitle()); // the lobby check possibly gave the title
                host = () => SwitchJoin.Start(join, pw, () => { if (strict || !HostCopy(join.Title)) HostLeftOrLatest(); });
            }
            else if (!strict && HasCopy(join.Title))
            {
                Plugin.Logger.LogInfo($"Diary: switch found no lobby {join.Code}. Host the local copy '{join.Title}'.");
                host = () => { if (!HostCopy(join.Title)) HostLeftOrLatest(); };
            }
            else
            {
                Plugin.Logger.LogWarning($"Diary: switch found no lobby {join.Code} ({(_found == null ? "no result" : "no lobby")}), and {(typed ? "the command has a password" : _plaqueJoin ? "it is a plaque join" : "there is no local copy")}. The player wakes.");
                WakeAndStand(local);
                return;
            }
        }
        _seq.Cancel();
        _initialTimeout = -1f; // the player of this session goes away with its timeout
        var menus = Resources.FindObjectsOfTypeAll<DisconnectConfirmMenu>();
        if (menus.Length == 0)
        {
            Plugin.Logger.LogWarning("Diary: switch found no DisconnectConfirmMenu. The switch stops.");
            SwitchScreen.Hide();
            GameStart.HoldSwitchInput(false);
            return;
        }
        GameStart.BeginSwitch(host);
        Plugin.Logger.LogInfo("Diary: switch disconnects.");
        menus[0].ActionDisconnect();
    }

    // After the disconnection, the first screen shows again. Host the target. If it is not valid now, host the latest save.
    private static void HostTarget(ChatCommand cmd)
    {
        SaveData save = Resolve(cmd, true, out int players, out string why);
        if (save != null) DiaryHost.HostSave(save, players);
        else
        {
            Plugin.Logger.LogWarning($"Diary: switch target not valid after the disconnection ({why}). Host the save that the player left, or the latest save.");
            HostLeftOrLatest();
        }
    }

    // No session for the switch: the cover goes away, and the player wakes and stands.
    // [impl->REQ-FRIEND-JOIN]
    private static void WakeAndStand(PlayerCharacter local)
    {
        _seq.Cancel();
        SwitchScreen.Hide();
        Cursor.visible = true;
        GameStart.HoldSwitchInput(false);
        SetTimeout(local.sleeper, false);
        local.sleeper.RecordAction();
        if (local.poser?.currentPose != null) local.poser.ExitPose();
        else local.sitter.SetSittingLocal(false);
        _wakeCheckAt = Time.time + 1f;
    }

    private static int CopyIndex(Il2CppSystem.Collections.Generic.List<SaveData> saves, string title) =>
        string.IsNullOrEmpty(title) ? -1 : ChatCommand.MatchIndex(title, Titles(saves));

    private static bool HasCopy(string title) => CopyIndex(SaveManager.GetAllSaveDatasInFolder(), title) >= 0;

    /// <summary>Host the local copy of a session: the only local save with its title. Returns false if there is none.</summary>
    private static bool HostCopy(string title)
    {
        var saves = SaveManager.GetAllSaveDatasInFolder();
        int i = CopyIndex(saves, title);
        if (i < 0) return false;
        DiaryHost.HostSave(saves[i], DiaryHost.SavedPlayers(saves[i].filenameUid));
        return true;
    }

    // After a failed join: host the save that the player left (T3e), else the latest save, else the menus.
    private static void HostLeftOrLatest()
    {
        var saves = SaveManager.GetAllSaveDatasInFolder();
        for (int i = 0; _leftUid != null && saves != null && i < saves.Count; i++)
            if (saves[i].filenameUid == _leftUid)
            {
                DiaryHost.HostSave(saves[i], DiaryHost.SavedPlayers(_leftUid));
                return;
            }
        if (DiaryHost.HostLatestSave()) return;
        Plugin.Logger.LogWarning("Diary: switch has no save to host. The menus of the game come back.");
        GameStart.Stop();
    }

    /// <summary>
    /// The save of the command, or null if the command has no valid target. With <paramref name="apply"/>, a
    /// <c>new:</c> command changes the save: a new save, or the player count and the password of the save.
    /// </summary>
    private static SaveData Resolve(ChatCommand cmd, bool apply, out int players, out string why)
    {
        players = 2;
        var saves = SaveManager.GetAllSaveDatasInFolder();
        // [impl->REQ-SAVE-PLAQUES] A plaque switch goes to the save with the uid of the plaque.
        if (_targetUid != null)
        {
            why = $"no local save has the uid {_targetUid}";
            for (int i = 0; saves != null && i < saves.Count; i++)
                if (saves[i].filenameUid == _targetUid)
                {
                    players = DiaryHost.SavedPlayers(_targetUid);
                    return saves[i];
                }
            return null;
        }
        List<string> titles = SaveSwitch.Titles(saves);
        int index = ChatCommand.MatchIndex(cmd.Target, titles);
        why = index == -2 ? $"two or more saves have the title '{cmd.Target}'" : $"no local save has the title '{cmd.Target}'";
        if (index == -2 || (index == -1 && cmd.Kind == ChatCommandKind.Goto))
        {
            if (!apply) Plugin.Logger.LogWarning($"Diary: switch command not done: {why}.");
            return null;
        }
        SaveData save;
        if (index >= 0)
        {
            save = saves[index];
            players = cmd.Players ?? DiaryHost.SavedPlayers(save.filenameUid);
            if (apply && cmd.Kind == ChatCommandKind.New && cmd.Password.Length > 0) save.password = cmd.Password;
            return save;
        }
        // A new save, with the steps of HostMenuConfirm.ActionStart.
        players = cmd.Players ?? 2;
        if (!apply) return new SaveData();
        save = new SaveData
        {
            entries = new Il2CppSystem.Collections.Generic.List<SaveEntry>(),
            stringEntries = new Il2CppSystem.Collections.Generic.List<SaveEntryString>(),
            inventory = new Il2CppSystem.Collections.Generic.List<string>(),
            filenameUid = System.Guid.NewGuid().ToString("N").Substring(0, 16),
            slotName = cmd.Target,
            password = cmd.Password,
        };
        Plugin.Logger.LogInfo($"Diary: switch makes the new save '{save.slotName}' ({save.filenameUid}).");
        return save;
    }

    internal static List<string> Titles(Il2CppSystem.Collections.Generic.List<SaveData> saves)
    {
        var titles = new List<string>();
        for (int i = 0; saves != null && i < saves.Count; i++) titles.Add(saves[i].slotName);
        return titles;
    }

    // Test aid (Spike.SwitchCommand): 10 s after the gameplay starts, send the command through the chat and sit.
    private static float _playAt = -1f;
    private static PlayerCharacter _testPlayer;
    private static int _testSent; // the count of commands sent: the test command can have more commands, with " | " between them

    private static void TestStep()
    {
        string[] cmds = (TestCommand ?? "").Split(" | ");
        if (string.IsNullOrEmpty(TestCommand) || (_testSent >= cmds.Length && _sitAt < 0f)) return;
        PlayerCharacter local = DiaryHost.LocalPlayer();
        if (local == null || GameStart.Active) { _playAt = -1f; return; }
        if (_playAt < 0f) { _playAt = Time.time; return; }
        if (Time.time - _playAt < 10f || TextChatInput.instance == null || local.texter == null || local.sitter == null) return;
        if (local == _testPlayer) return; // one command for each gameplay: wait for the player of the next session
        // #20: first the sit (TestSit "ground": the sit key, "seat": the nearest seat of the game), then the command 1.5 s
        // later. "stand": the command while the player stands, then the sit 3 s later (the switch must not start).
        if (_sendAt < 0f)
        {
            _sendAt = Time.time + (TestSit == "stand" ? 0f : 1.5f);
            if (TestSit != "stand") TestSitDown(local);
            return;
        }
        if (Time.time < _sendAt) return;
        if (_sitAt > 0f)
        {
            if (Time.time < _sitAt) return;
            _sitAt = -1f;
            TestSitDown(local);
            _testPlayer = local;
            _sendAt = -1f;
            return;
        }
        string cmd = cmds[_testSent++];
        TextChatInput.instance.OpenInput();
        local.texter.isPlayerTextChatting = true;
        TextChatInput.instance.inputField.text = cmd;
        Plugin.Logger.LogInfo($"Diary: test aid sends '{cmd}' ({TestSit}, seated {Seated(local)}).");
        local.texter.TrySendTextChat();
        if (TestSit == "stand") { _sitAt = Time.time + 3f; return; }
        _testPlayer = local;
        _sendAt = -1f;
    }

    internal static string TestSit = "ground";
    private static float _sendAt = -1f, _sitAt = -1f;

    private static void TestSitDown(PlayerCharacter local)
    {
        if (TestSit == "seat")
        {
            PlayerPose best = null;
            float d = float.MaxValue;
            foreach (PlayerPose pose in Object.FindObjectsOfType<PlayerPose>())
            {
                float x = (pose.transform.position - local.transform.position).sqrMagnitude;
                if (x < d && local.poser.PoseIsSafe(pose)) { d = x; best = pose; }
            }
            if (best != null) local.poser.EnterPose(best);
            Plugin.Logger.LogInfo($"Diary: test aid enters the seat '{(best != null ? best.name : "none")}' at {Mathf.Sqrt(d):F1} m: seated {Seated(local)}, pose {local.poser.currentPose?.name}.");
            return;
        }
        if (!local.sitter.isSittingLocal) local.sitter.SetSittingLocal(true); // a sit of a sitting player is an action: it ends the sleep
        Plugin.Logger.LogInfo($"Diary: test aid sits on the ground.");
    }
}

/// <summary>A command from the local chat does not go to the chat. It starts the switch.</summary>
// [impl->REQ-SAVE-SWITCH]
[HarmonyPatch]
internal static class SaveSwitchPatches
{
    [HarmonyPrefix, HarmonyPatch(typeof(PlayerTexter), nameof(PlayerTexter.TrySendTextChat))]
    private static bool Send(PlayerTexter __instance)
    {
        string text = TextChatInput.instance != null ? TextChatInput.instance.GetString() : null;
        var saves = SaveManager.GetAllSaveDatasInFolder();
        List<string> titles = SwitchTarget.ChatTitles(SaveSwitch.Titles(saves), SaveSwitch.Friends());
        ChatCommand cmd = ChatCommand.Parse(text, titles);
        if (cmd == null) return true;
        // The cancel of the game closes the input. The game does not send the message (T3b): the text can have a password.
        __instance.TextChatCancel();
        TextChatInput.instance.inputField.text = "";
        // A command from a player who stands has no effect. It does not wait for the next sit.
        if (!SaveSwitch.Seated(DiaryHost.LocalPlayer()))
        {
            Plugin.Logger.LogWarning($"Diary: switch command not done: the player stands. Sit first.");
            return false;
        }
        SaveSwitch.Arm(cmd);
        return false;
    }
}
