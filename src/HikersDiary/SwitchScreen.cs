using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HikersDiary;

/// <summary>
/// The screen of a switch (#14, T3e). A black cover with two lines of text in the menu font. It is above all canvases
/// of the game, so the menus of the disconnection and of a join are not visible. While the cover becomes black, the
/// game sound decreases and the welcome music increases. The cover stays while the target loads. At the end, the
/// cover becomes transparent, the music decreases and the game sound increases.
/// </summary>
// [impl->REQ-SAVE-SWITCH]
internal static class SwitchScreen
{
    /// <summary>The time in seconds of the fade-in at the end of a switch.</summary>
    internal const float TailSeconds = 2.5f;

    private static GameObject _go;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _text;
    private static string _old = "";
    private static AudioSource _music;
    private static float _musicVolume;
    private static float _musicTime; // where the music stopped at the end of the last switch: the next switch goes on from it

    // A failed join: the old text fades out in 1 s, then the new text fades in in 1 s.
    private const float TextFadeSeconds = 1f;
    private static string _failLine = "";
    private static string _failText;
    private static float _failAt = -1f, _failInAt = -1f;
    // The text of a switch shows 0.5 s after the cover starts, and fades in in 2 s (operator, 2026-11-29).
    private const float TextDelaySeconds = 0.5f, TextInSeconds = 2f;
    private static float _shownAt;
    private static AudioSource _sfx;
    private static AudioClip _failClip;
    private static readonly List<(AudioBus bus, float volume)> _buses = new();

    internal static bool Shown => _go != null;

    internal static bool HasMusic => _music != null;

    /// <summary>
    /// While the menus are there: keep the title menu music (the loop of <c>MenuMusicPlayer</c>) for the switch. The
    /// game unloads its menus when a world loads.
    /// </summary>
    internal static void KeepMusic(MenuMusicPlayer player)
    {
        if (_music != null || player == null) return;
        SoundCue cue = player.Loopable?.TryGetCue();
        if (cue == null || cue.Clip == null) return; // not yet: try again later
        var go = new GameObject("DiarySwitchMusic");
        Object.DontDestroyOnLoad(go);
        _music = go.AddComponent<AudioSource>();
        _music.clip = cue.Clip;
        _music.outputAudioMixerGroup = cue.Bus?.MixerGroup;
        _music.loop = true;
        _music.playOnAwake = false;
        _music.spatialBlend = 0f;
        _music.volume = 0f;
        _sfx = go.AddComponent<AudioSource>();
        _sfx.playOnAwake = false;
        _sfx.spatialBlend = 0f;
        FindFailSound();
        float v = cue.Volume?.Value ?? 1f;
        _musicVolume = v is > 0f and <= 1f ? v : 1f;
        Plugin.Logger.LogInfo($"Diary: switch keeps the music '{cue.Clip.name}', cue volume {v:0.00}, bus {cue.Bus?.name ?? "none"}, group {_music.outputAudioMixerGroup?.name ?? "none"}.");
    }

    /// <summary>Make the cover (transparent) with the text, and start the music at zero.</summary>
    internal static void Show(string oldTitle, string newTitle)
    {
        Hide();
        _old = oldTitle ?? "";
        _go = new GameObject("DiarySwitchCover");
        Object.DontDestroyOnLoad(_go);
        var canvas = _go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32001; // above the first screen of the game start (32000)
        var scaler = _go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        _group = _go.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        var black = Child("Black");
        var img = black.AddComponent<Image>();
        img.color = Color.black;
        img.raycastTarget = false;

        var t = Child("Text");
        var rect = t.GetComponent<RectTransform>();
        rect.offsetMin = new Vector2(160f, 0f);
        rect.offsetMax = new Vector2(-160f, 0f);
        _text = t.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = MenuFont();
        if (font != null) _text.font = font;
        _text.fontSize = 44f;
        _text.color = Color.white;
        _text.alignment = TextAlignmentOptions.Center;
        _text.raycastTarget = false;
        _text.alpha = 0f;
        _shownAt = Time.time;
        SetTarget(newTitle);

        FindGameBuses();
        if (_sfx != null && _failClip == null) FindFailSound(); // the world is loaded now
        if (_music != null)
        {
            _music.volume = 0f;
            _music.time = _musicTime < _music.clip.length ? _musicTime : 0f;
            _music.Play();
            Plugin.Logger.LogInfo($"Diary: switch music starts at {_music.time:0.0} s of {_music.clip.length:0.0} s.");
        }
    }

    /// <summary>The second line: the save or the session that loads. After a failed join, the save of the fallback.</summary>
    internal static void SetTarget(string newTitle)
    {
        if (_text == null) return;
        if (_failAt >= 0f) _failText = $"{_failLine}\nReturning to \"{newTitle}\"...";
        else
        {
            _top = $"Farewell, \"{_old}\"~";
            _bottom = $"\"{newTitle}\" now loading...";
            Compose(Time.time);
        }
    }

    // The two lines of a switch (operator, 2026-11-29): the top line fades in after 0.5 s. The bottom line fades in 3 s
    // after the top line starts. The top line starts to fade out 3 s after that. Each fade is 2 s.
    private static string _top = "", _bottom = "";
    private const float BottomDelaySeconds = 3f, TopHoldSeconds = 3f;

    private static void Compose(float now)
    {
        float t = now - _shownAt - TextDelaySeconds;
        float top = Mathf.Clamp01(t / TextInSeconds) * (1f - Mathf.Clamp01((t - BottomDelaySeconds - TopHoldSeconds) / TextInSeconds));
        float bottom = Mathf.Clamp01((t - BottomDelaySeconds) / TextInSeconds);
        _text.text = $"<alpha=#{(int)(top * 255):X2}>{_top}\n<alpha=#{(int)(bottom * 255):X2}>{_bottom}";
    }

    /// <summary>A join failed: play the disconnection sound, and change the text (see <see cref="Step"/>).</summary>
    internal static void Fail(string targetTitle, string reason)
    {
        if (_text == null || _failAt >= 0f) return;
        _failLine = $"\"{targetTitle}\": {reason}.";
        _failText = null;
        _failAt = Time.time;
        _failInAt = -1f;
        if (_sfx != null && _failClip == null) FindFailSound();
        if (_sfx != null && _failClip != null) _sfx.PlayOneShot(_failClip);
    }

    /// <summary>Call it in each frame: after a failed join, the old text fades out, then the new text fades in.</summary>
    internal static void Step()
    {
        if (_text == null) return;
        float now = Time.time;
        if (_failAt < 0f)
        {
            _text.alpha = 1f;
            Compose(now);
            return;
        }
        if (now - _failAt < TextFadeSeconds || _failText == null)
        {
            _text.alpha = Mathf.Clamp01(1f - (now - _failAt) / TextFadeSeconds);
            return;
        }
        if (_failInAt < 0f)
        {
            _failInAt = now;
            _text.text = _failText;
        }
        _text.alpha = Mathf.Clamp01((now - _failInAt) / TextFadeSeconds);
    }

    /// <summary>0 = no cover, full game sound, no music. 1 = black, no game sound, full music.</summary>
    internal static void Set(float cover)
    {
        if (_group != null) _group.alpha = cover;
        foreach (var (bus, volume) in _buses) if (bus != null) bus.BusVolume.Value = volume * (1f - cover);
        if (_music != null) _music.volume = _musicVolume * cover;
    }

    internal static void Hide()
    {
        foreach (var (bus, volume) in _buses) if (bus != null) bus.BusVolume.Value = volume;
        _buses.Clear();
        if (_music != null && _music.isPlaying)
        {
            _musicTime = _music.time;
            _music.Stop();
        }
        _failAt = _failInAt = -1f;
        if (_go != null) Object.Destroy(_go);
        _go = null;
        _group = null;
        _text = null;
    }

    private static GameObject Child(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_go.transform, false);
        var rect = go.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return go;
    }

    // The sound of a failed join (the operator chose it, 2026-11-29). Its clip is possibly loaded only with a world.
    private const string FailClipName = "sfx_progress_bar_fail";

    private static void FindFailSound()
    {
        foreach (var c in Resources.FindObjectsOfTypeAll<SoundCue>())
        {
            if (c == null || c.Clip == null || c.Clip.name != FailClipName) continue;
            _failClip = c.Clip;
            _sfx.clip = c.Clip; // a reference keeps the clip loaded after the world unloads
            _sfx.outputAudioMixerGroup = c.Bus?.MixerGroup;
            _sfx.volume = c.Volume?.Value is float v and > 0f and <= 1f ? v : 1f;
            Plugin.Logger.LogInfo($"Diary: switch fail sound {c.name}, volume {_sfx.volume:0.00}.");
            return;
        }
    }

    // The font of the menu text (the light cut of "Cooper Medium SDF", the font of the welcome screen).
    private static TMP_FontAsset MenuFont()
    {
        foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (f != null && f.name == "Cooper Light SDF") return f;
        Plugin.Logger.LogWarning("Diary: switch found no menu font.");
        return null;
    }

    // The game sound: the Environment and SFX buses (the same buses as the game start).
    private static void FindGameBuses()
    {
        _buses.Clear();
        foreach (var b in Resources.FindObjectsOfTypeAll<AudioBus>())
        {
            if (b == null || b.BusVolume == null || b.name is "ui" or "music 2D menu") continue;
            if (b.AudioSettingsGroup.ToString() is "Environment" or "SFX") _buses.Add((b, b.BusVolume.Value));
        }
    }
}
