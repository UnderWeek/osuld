using Avalonia.Input;
using Avalonia.Threading;
using OpenTK.Graphics.OpenGL;
using osum;
using osum.GameModes.SongSelect;
using osum.Helpers;
using SkiaSharp;

internal static class ModAnimation
{
    internal static void Verify()
    {
        int now = Clock.ModeTime;
        using var page = new ModPage(() => { });
        try
        {
            page.Animate(true);
            if (!page.Visible || !page.InputSuspended || page.CoversPicker) throw new Exception("entry starts off-screen");
            Clock.ModeTime = now + 90;
            page.Update();
            float first = page.Position.Y;
            if (first < 1 || first >= GameBase.BaseSize.Y) throw new Exception("entry is animated");
            Clock.ModeTime = now + 480;
            page.Update();
            if (!page.CoversPicker || page.InputSuspended) throw new Exception("buttons ready after entry");
            page.Animate(false);
            Clock.ModeTime = now + 610;
            page.Update();
            float reversal = page.Position.Y;
            page.Animate(true);
            if (reversal <= 0 || !page.Visible || Math.Abs(page.Position.Y - reversal) > .01)
                throw new Exception("F1 reverses the exit without a position jump");
            Clock.ModeTime = now + 1100;
            page.Update();
            page.Animate(false);
            Clock.ModeTime = now + 1400;
            page.Update();
            if (page.Visible || !page.InputSuspended) throw new Exception("hidden mods do not intercept clicks");
        }
        finally { Clock.ModeTime = now; }
    }

    // Step the actual picker, including its sprite manager, at fixed times
    // so entry and exit can be inspected independently of host render speed.
    internal static void Record(SongSelectMode picker, string directory)
    {
        const int width = 1136, height = 640, fps = 60;
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var output = File.Create(Path.Join(directory, "mods.bgra"));
        int origin = Clock.ModeTime, gameTime = Clock.Time;
        double elapsed = Clock.ElapsedMilliseconds;
        var previous = GL.Canvas;
        canvas.Scale((float)width / GameBase.NativeSize.Width, (float)height / GameBase.NativeSize.Height);
        try
        {
            for (int frame = 0; frame < 270; frame++)
            {
                Dispatcher.UIThread.RunJobs();
                int ms = (int)Math.Round(frame * 1000d / fps);
                Clock.ModeTime = origin + ms;
                Clock.Time = gameTime + ms;
                Clock.ElapsedMilliseconds = 1000d / fps;
                var key = frame switch
                {
                    30 => PhysicalKey.F1, 80 => PhysicalKey.A, 104 => PhysicalKey.D,
                    128 => PhysicalKey.F, 152 => PhysicalKey.G, 194 => PhysicalKey.Enter,
                    _ => PhysicalKey.None
                };
                if (key != PhysicalKey.None) picker.HandleModKey(key, false, false);
                picker.Update();
                GL.Canvas = canvas;
                GameBase.Instance.Draw();
                canvas.Flush();
                output.Write(bitmap.GetPixelSpan());
            }
        }
        finally
        {
            GL.Canvas = previous;
            Clock.ModeTime = origin;
            Clock.Time = gameTime;
            Clock.ElapsedMilliseconds = elapsed;
        }
    }
}
