using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using osum.GameModes.Play;
using osum.GameModes.Options;
using osum.Graphics.Sprites;
using osum.UI;
using osum.GameModes.Play.Components;
using osum.GameModes.SongSelect;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects;
using osum.GameplayElements.HitObjects.Osu;
using osum.Graphics.Renderers;

namespace Osuld;

// Compile the hot paths before the first track loads. No game objects are
// constructed here, so input, textures and the audio clock stay on the UI thread.
internal static class DesktopWarmup
{
    internal static void Start()
    {
        if (RuntimeFeature.IsDynamicCodeCompiled) _ = Task.Run(Prepare);
    }

    private static void Prepare()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static;
        Type[] targets =
        [
            typeof(SongSelectMode), typeof(BeatmapPanel), typeof(DifficultyCircles), typeof(DifficultyColours),
            typeof(Options), typeof(SliderControl), typeof(pButton), typeof(pText), typeof(NativeTextRendererDesktop),
            typeof(Player), typeof(HitObjectManager),
            typeof(HitFactoryOsu), typeof(StandardBeatmap), typeof(HitObject), typeof(HitCircle),
            typeof(Slider), typeof(Spinner), typeof(SliderTrackRenderer), typeof(ProgressDisplay),
            typeof(ComboCounter), typeof(HealthBar), typeof(ScoreDisplay), typeof(GuideFinger),
            typeof(PauseMenu), typeof(CountdownDisplay)
        ];
        foreach (Type type in targets)
        {
            foreach (var constructor in type.GetConstructors(flags))
                if (!constructor.IsStatic) RuntimeHelpers.PrepareMethod(constructor.MethodHandle);
            foreach (var method in type.GetMethods(flags))
                if (!method.IsAbstract && !method.IsSpecialName && !method.ContainsGenericParameters)
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
    }
}
