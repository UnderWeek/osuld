using Avalonia.Input;
using Osuld;
using osum.Audio;
using osum.GameModes.Play;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    // Mod selection lasts for this session. A started chart owns a snapshot
    // so that retry, historical scores and the next selection stay independent.
    internal static PlayMods SelectedMods { get; set; }
    internal bool ModsOpen { get; private set; }
    private ModPage modPage;
    private ModRibbon modButton;
    private ActiveMods activeMods;
    private PlayMods watchAfterPreview;
    private PlayMods watchOverride;

    private void SetPickerInput(bool suspended)
    {
        spriteManager.InputSuspended = topmostSpriteManager.InputSuspended =
            spriteManagerDifficultySelect.InputSuspended = libraryPanels.InputSuspended = suspended;
        if (rankingSpriteManager != null) rankingSpriteManager.InputSuspended = suspended;
    }

    private void RefreshModButton()
    {
        if (activeMods == null) return;
        bool standard = SelectedTrack?.IsStandard == true;
        modButton.UseMods(standard);
        activeMods.Bind(standard ? SelectedMods : PlayMods.None, circles.Pitch);
    }

    private void BindMods()
    {
        if (modButton == null)
        {
            spriteManager.Add(modButton = new ModRibbon(ModRibbon.Action.Mods, s_Footer));
            spriteManagerDifficultySelect.Add(activeMods = new ActiveMods(ShowMods));
        }
        RefreshModButton();
    }

    private void UpdateMods()
    {
        if (modPage?.Visible == true)
        {
            modPage.Update();
            if (!modPage.Visible) SetPickerInput(false);
        }
        if (modButton != null)
        {
            modButton.Bypass = SelectedTrack?.IsStandard != true || s_Footer.Alpha <= 0;
            modButton.Alpha = s_Footer.Alpha;
        }
    }

    private void ShowMods()
    {
        if (ModsOpen || State != SelectState.DifficultySelect && !Browsing) return;
        if (State == SelectState.DifficultySelect && SelectedTrack?.IsStandard != true)
        {
            GameBase.Notify(SongLibrary.T("Mods are available on osu!standard charts.", "Моды доступны на картах osu!standard."));
            return;
        }
        if (Browsing) cancelHoverPreview();
        if (modButton != null) modButton.Pointed = false;
        velocity = dragDistance = wheel = 0;
        SetPickerInput(true);
        ModsOpen = true;
        modPage ??= new ModPage(HideMods);
        modPage.Layout();
        modPage.Refresh();
        modPage.Animate(true);
        AudioEngine.PlaySample(OsuSamples.MenuWhoosh);
    }

    private void HideMods()
    {
        if (!ModsOpen) return;
        ModsOpen = false;
        modPage.Animate(false);
        if (!modPage.Visible) SetPickerInput(false);
        if (State == SelectState.DifficultySelect) circles.Bind(SelectedTrack);
        RefreshModButton();
        AudioEngine.PlaySample(OsuSamples.MenuBack);
    }

    internal bool HandleModKey(PhysicalKey key, bool shift, bool repeat)
    {
        if (ModsOpen)
        {
            if (!repeat) modPage.KeyPress(key, shift);
            return true;
        }
        if (key != PhysicalKey.F1) return false;
        if (!repeat) ShowMods();
        return true;
    }

    internal void Watch(bool cinema)
    {
        if (ModsOpen) return;
        if (Browsing) StartSelected();
        var choice = cinema ? PlayMods.CM : PlayMods.AT;
        if (State == SelectState.LoadingPreview)
        {
            watchAfterPreview = choice;
            startAfterPreview = true;
            return;
        }
        if (State != SelectState.DifficultySelect) return;
        if (cinema && SelectedTrack?.IsStandard != true) return;
        Player.Autoplay = true;
        watchOverride = choice;
        onStartButtonPressed(null, null);
        watchOverride = PlayMods.None;
    }

    private void CaptureMods()
    {
        var mods = SelectedMods;
        if (watchOverride != PlayMods.None && !mods.Has(watchOverride)) mods = mods.Toggle(watchOverride);
        else if (Player.Autoplay && !mods.Has(ModRules.Watch)) mods = mods.Toggle(PlayMods.AT);
        Player.Beatmap.Mods = mods;
        Player.Autoplay = mods.Has(ModRules.Watch);
        SelectedMods &= ~ModRules.Watch;
    }
}
