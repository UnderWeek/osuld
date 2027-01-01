using Avalonia.Input;
using OpenTK;
using OpenTK.Graphics;
using Osuld;
using osum.Audio;
using osum.GameModes.Play;
using osum.Graphics.Sprites;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    // Mod selection lasts for this session. A started chart owns a snapshot
    // so that retry, historical scores and the next selection stay independent.
    internal static PlayMods SelectedMods { get; set; }
    internal bool ModsOpen { get; private set; }
    private ModPage modPage;
    private pText modButton;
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
        if (modButton == null) return;
        float width = GameBase.BaseSize.X - 428 - 84;
        modButton.Position = new Vector2(84 + width / 2, 22);
        string title = SongLibrary.T("Mods", "Моды");
        modButton.Text = SelectedMods == PlayMods.None
            ? title + (GameHost.Mobile ? "" : "   F1") : title + "   " + SelectedMods.Codes();
        modButton.Colour = SelectedMods == PlayMods.None ? Color4.White : Color4.GreenYellow;
        modButton.Fit(width - 28, 29);
    }

    private void BindMods()
    {
        if (modButton == null)
        {
            modButton = new pText("", 24, Vector2.Zero, .986f, true, Color4.White)
            {
                Field = FieldTypes.StandardSnapBottomLeft, Origin = OriginTypes.Centre, TextShadow = true
            };
            topmostSpriteManager.Add(modButton);
        }
        RefreshModButton();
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
        velocity = dragDistance = wheel = 0;
        SetPickerInput(true);
        ModsOpen = true;
        modPage ??= new ModPage(HideMods);
        modPage.Layout();
        modPage.InputSuspended = false;
        modPage.Refresh();
        AudioEngine.PlaySample(OsuSamples.MenuHit);
    }

    private void HideMods()
    {
        if (!ModsOpen) return;
        ModsOpen = false;
        modPage.InputSuspended = true;
        SetPickerInput(false);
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
