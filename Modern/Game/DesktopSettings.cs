using System;
using Avalonia.Input;
using osum.Helpers;
using static Osuld.SongLibrary;

namespace Osuld;

internal enum PlayAction { Hit1, Hit2, Anchor, Retry, Pause }
internal enum CounterPosition { Automatic, BottomRight, BottomLeft, TopLeft, TopRight }

internal sealed class DesktopSettings
{
    private static readonly PhysicalKey[] defaults =
        [PhysicalKey.Z, PhysicalKey.X, PhysicalKey.Space, PhysicalKey.Backquote, PhysicalKey.P];
    private readonly PhysicalKey[] keys = (PhysicalKey[])defaults.Clone();
    private readonly pConfigManager config;

    internal PhysicalKey this[PlayAction action] => keys[(int)action];
    internal bool MouseButtons { get; private set; }
    internal bool GameCursor { get; private set; }
    internal int CursorSize { get; private set; }
    internal bool PauseOnFocusLoss { get; private set; }
    internal bool WheelVolume { get; private set; }
    internal int MasterVolume { get; private set; }
    internal int VolumeStep { get; private set; }
    internal int BackgroundVolume { get; private set; }
    internal bool ShowVolume { get; private set; }
    internal int ScrollSpeed { get; private set; }
    internal int RetryDelay { get; private set; }
    internal bool ShowFps { get; private set; }
    internal bool ShowFrameTime { get; private set; }
    internal int CounterSize { get; private set; }
    internal CounterPosition CounterCorner { get; private set; }
    private bool inactive;
    private int restoreVolume;
    internal int EffectiveVolume => inactive ? (MasterVolume * BackgroundVolume + 50) / 100 : MasterVolume;
    internal bool Fullscreen { get; private set; }
    internal bool ShowHud { get; private set; }
    internal bool BackgroundPulse { get; private set; }
    internal int BackgroundDim { get; private set; }
    internal float Brightness => 1 - BackgroundDim / 100f;
    internal const int OffsetRange = 500;

    internal DesktopSettings(pConfigManager config)
    {
        this.config = config;
        foreach (var action in Enum.GetValues<PlayAction>())
        {
            string value = config.GetOptional("Key" + action, "");
            if (Enum.TryParse<PhysicalKey>(value, true, out var key) && Enum.IsDefined(key) && Allowed(key))
                Assign(action, key);
        }
        MouseButtons = config.GetOptional("MouseButtons", true);
        GameCursor = config.GetOptional("GameCursor", false);
        CursorSize = Math.Clamp(config.GetOptional("CursorSize", 100), 50, 200);
        PauseOnFocusLoss = config.GetOptional("PauseOnFocusLoss", true);
        WheelVolume = config.GetOptional("WheelVolume", false);
        MasterVolume = Math.Clamp(config.GetOptional("MasterVolume", 100), 0, 100);
        restoreVolume = Math.Clamp(config.GetOptional("RestoreVolume", 50), 1, 100);
        VolumeStep = Math.Clamp(config.GetOptional("VolumeStep", 2), 1, 10);
        BackgroundVolume = Math.Clamp(config.GetOptional("BackgroundVolume", 100), 0, 100);
        ShowVolume = config.GetOptional("ShowVolume", true);
        ScrollSpeed = Math.Clamp(config.GetOptional("ScrollSpeed", 100), 50, 200);
        RetryDelay = Math.Clamp(config.GetOptional("RetryDelay", 500), 100, 1500);
        ShowFps = config.GetOptional("ShowFps", true);
        ShowFrameTime = config.GetOptional("ShowFrameTime", false);
        CounterSize = Math.Clamp(config.GetOptional("CounterSize", 100), 75, 150);
        CounterCorner = (CounterPosition)Math.Clamp(config.GetOptional("CounterCorner", 0), 0, (int)CounterPosition.TopRight);
        Fullscreen = config.GetOptional("Fullscreen", false);
        ShowHud = config.GetOptional("ShowHud", true);
        BackgroundPulse = config.GetOptional("BackgroundPulse", true);
        BackgroundDim = Math.Clamp(config.GetOptional("BackgroundDim", 0), 0, 100);
        Clock.USER_OFFSET = Math.Clamp(Clock.USER_OFFSET, -OffsetRange, OffsetRange);
    }

    // Global shortcuts, OS modifiers and keys that can't deliver a reliable
    // release event are unavailable for gameplay. Escape always remains Back.
    private static bool Allowed(PhysicalKey key) => key switch
    {
        PhysicalKey.MetaLeft or PhysicalKey.MetaRight or PhysicalKey.ControlLeft or PhysicalKey.ControlRight
            or PhysicalKey.CapsLock or PhysicalKey.ContextMenu or PhysicalKey.Tab or PhysicalKey.Enter
            or PhysicalKey.AltLeft or PhysicalKey.AltRight or PhysicalKey.NumLock
            or PhysicalKey.F10 or PhysicalKey.F11 => false,
        >= PhysicalKey.Backquote and <= PhysicalKey.Space or
        >= PhysicalKey.Delete and <= PhysicalKey.NumPadSubtract or
        >= PhysicalKey.F1 and <= PhysicalKey.F12 => true,
        _ => false
    };

    private void Assign(PlayAction action, PhysicalKey key)
    {
        // Swapping rather than unbinding keeps both hit keys usable.
        int other = Array.IndexOf(keys, key);
        if (other >= 0) keys[other] = this[action];
        keys[(int)action] = key;
    }

    private void SaveKeys()
    {
        foreach (var action in Enum.GetValues<PlayAction>())
            config.SetValue("Key" + action, this[action].ToString());
        config.SaveConfig();
    }

    internal bool Bind(PlayAction action, PhysicalKey key)
    {
        if (!Allowed(key)) return false;
        Assign(action, key);
        SaveKeys();
        return true;
    }

    internal void ResetKeys()
    {
        defaults.CopyTo(keys, 0);
        SaveKeys();
    }

    internal void ToggleMouse()
    {
        config.SetValue("MouseButtons", MouseButtons = !MouseButtons);
        config.SaveConfig();
    }

    internal void ToggleFocusPause()
    {
        config.SetValue("PauseOnFocusLoss", PauseOnFocusLoss = !PauseOnFocusLoss);
        config.SaveConfig();
    }

    internal void ToggleWheel() => config.SetValue("WheelVolume", WheelVolume = !WheelVolume);

    internal void ToggleCursor() => config.SetValue("GameCursor", GameCursor = !GameCursor);

    internal void SetCursorSize(int percent) =>
        config.SetValue("CursorSize", CursorSize = Math.Clamp(percent, 50, 200));

    internal void ToggleHud() => config.SetValue("ShowHud", ShowHud = !ShowHud);

    internal void TogglePulse() => config.SetValue("BackgroundPulse", BackgroundPulse = !BackgroundPulse);

    internal void SetBackgroundDim(int percent) =>
        config.SetValue("BackgroundDim", BackgroundDim = Math.Clamp(percent, 0, 100));

    internal void SetFullscreen(bool fullscreen)
    {
        if (Fullscreen != fullscreen) config.SetValue("Fullscreen", Fullscreen = fullscreen);
    }

    internal void SetMasterVolume(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (percent == MasterVolume) return;
        if (percent == 0) config.SetValue("RestoreVolume", restoreVolume = MasterVolume);
        MasterVolume = percent;
        osum.Audio.ModernAudio.SetMasterVolume(EffectiveVolume);
        config.SetValue("MasterVolume", MasterVolume);
    }

    internal void ToggleMute() => SetMasterVolume(MasterVolume == 0 ? restoreVolume : 0);

    internal void SetInactive(bool value)
    {
        if (inactive == value) return;
        inactive = value;
        osum.Audio.ModernAudio.SetMasterVolume(EffectiveVolume);
    }

    internal void SetBackgroundVolume(int percent)
    {
        config.SetValue("BackgroundVolume", BackgroundVolume = Math.Clamp(percent, 0, 100));
        if (inactive) osum.Audio.ModernAudio.SetMasterVolume(EffectiveVolume);
    }

    internal void SetVolumeStep(int percent) =>
        config.SetValue("VolumeStep", VolumeStep = Math.Clamp(percent, 1, 10));

    internal void ToggleVolumeDisplay() => config.SetValue("ShowVolume", ShowVolume = !ShowVolume);

    internal void SetScrollSpeed(int percent) =>
        config.SetValue("ScrollSpeed", ScrollSpeed = Math.Clamp(percent, 50, 200));

    internal void SetRetryDelay(int milliseconds) =>
        config.SetValue("RetryDelay", RetryDelay = Math.Clamp(milliseconds, 100, 1500));

    internal void ToggleFps() => config.SetValue("ShowFps", ShowFps = !ShowFps);

    internal void ToggleFrameTime() => config.SetValue("ShowFrameTime", ShowFrameTime = !ShowFrameTime);

    internal void SetCounterSize(int percent) =>
        config.SetValue("CounterSize", CounterSize = Math.Clamp(percent, 75, 150));

    internal void CycleCorner()
    {
        CounterCorner = CounterCorner == CounterPosition.TopRight ? CounterPosition.Automatic : CounterCorner + 1;
        config.SetValue("CounterCorner", (int)CounterCorner);
    }

    internal string Label(PlayAction action) => this[action] switch
    {
        PhysicalKey.Space => T("Space", "Пробел"),
        PhysicalKey.Backquote => T("Backquote", "Ё / `"),
        PhysicalKey.ShiftLeft => T("Left Shift", "Левый Shift"),
        PhysicalKey.ShiftRight => T("Right Shift", "Правый Shift"),
        PhysicalKey.ArrowLeft => "←", PhysicalKey.ArrowRight => "→",
        PhysicalKey.ArrowDown => "↓", PhysicalKey.ArrowUp => "↑",
        PhysicalKey.Minus => "-", PhysicalKey.Equal => "=", PhysicalKey.Comma => ",",
        PhysicalKey.Period => ".", PhysicalKey.Slash => "/", PhysicalKey.Semicolon => ";",
        PhysicalKey.BracketLeft => "[", PhysicalKey.BracketRight => "]",
        PhysicalKey.Backslash => "\\", PhysicalKey.Quote => "'",
        >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 => this[action].ToString()[5..],
        _ => this[action].ToString()
    };

    internal string FormatGuide(string text) => text
        .Replace("<K1>", Label(PlayAction.Hit1))
        .Replace("<K2>", Label(PlayAction.Hit2))
        .Replace("<PIN>", Label(PlayAction.Anchor))
        .Replace("<MOUSE>", MouseButtons ? T(" You can also use either mouse button.", " Можно играть и кнопками мыши.") : "");
}
