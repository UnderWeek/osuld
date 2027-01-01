using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenTK.Graphics.OpenGL;
using Osuld;
using osum.Helpers;

namespace osum.GameModes.Play;

public partial class Player
{
    private CancellationTokenSource sceneLifetime;
    private Storyboard scene;

    private async Task LoadScene()
    {
        sceneLifetime = new CancellationTokenSource();
        var token = sceneLifetime.Token;
        var entry = Beatmap.Entry;
        var cues = HitObjectManager.ActiveStreamObjects.Select(note => new CinemaCue(note.StartTime, note.SoundType)).ToArray();
        try
        {
            var loaded = await Task.Run(() => Storyboard.Load(entry, cues, token), token);
            if (token.IsCancellationRequested) loaded.Dispose();
            else scene = loaded;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or OverflowException)
        {
            Console.Error.WriteLine($"Cinema kept the chart background ({ex.GetType().Name}).");
        }
    }

    private void DrawScene()
    {
        if (GL.Canvas is { } canvas)
            scene?.Draw(canvas, Clock.AudioTime, GameBase.NativeSize.Width, GameBase.NativeSize.Height);
    }

    private void StopScene()
    {
        sceneLifetime?.Cancel();
        sceneLifetime?.Dispose();
        scene?.Dispose();
        scene = null;
    }
}
