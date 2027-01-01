using Osuld;
using osum.Audio;
using osum.GameplayElements.Scoring;

namespace osum.GameModes.Play;

public partial class Player
{
    internal PlayMods Mods => HitObjectManager?.Mods ?? PlayMods.None;
    private ScoreV2 v2;

    private static bool PrepareAudio()
    {
        var music = AudioEngine.Music;
        if (music.LastLoaded == Beatmap.PlayAudioId) return music.Prepare();
        var bytes = Beatmap.GetFileBytes(Beatmap.AudioFilename);
        if (!Beatmap.Mods.Has(ModRules.Speed))
            return music.Load(bytes, false, Beatmap.PackageIdentifier);
        // Retrying directly from results bypasses the picker transition.
        using var prepared = ((ModernMusic)music).PrepareTrack(bytes, Beatmap.PlayAudioId, Beatmap.Mods);
        if (prepared == null) return false;
        prepared.Activate();
        return music.Prepare();
    }
}
