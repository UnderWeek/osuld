using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using osum;
using osum.AssetManager;
using osum.Audio;
using osum.Input;
using osum.Input.Sources;

namespace Osuld;

internal sealed class Assets : NativeAssetManager
{
    private static readonly System.Reflection.Assembly assembly = typeof(Assets).Assembly;
    private static readonly Dictionary<string,string> names = assembly.GetManifestResourceNames()
        .ToDictionary(s => s, StringComparer.OrdinalIgnoreCase);
    internal override bool FileExists(string filename) => names.ContainsKey(filename);
    internal override Stream GetFileStream(string filename) =>
        names.TryGetValue(filename, out var key) ? assembly.GetManifestResourceStream(key) : throw new FileNotFoundException(filename);
    internal override byte[] GetFileBytes(string filename)
    {
        using var input = GetFileStream(filename);
        using var memory = new MemoryStream();
        input.CopyTo(memory);
        return memory.ToArray();
    }

    internal static string[] BundledMaps()
    {
        var dir = Directory.CreateDirectory(Path.Combine(GameHost.Root, "cache", "bundled")).FullName;
        return names.Keys.Where(s => s.StartsWith("Beatmaps/")).Select(name =>
        {
            string path = Path.Combine(dir, Path.GetFileName(name));
            using var source = assembly.GetManifestResourceStream(name);
            if (!File.Exists(path) || new FileInfo(path).Length != source.Length)
            {
                using (var file = File.Create(path + ".tmp")) source.CopyTo(file);
                File.Move(path + ".tmp", path, true);
            }
            return path;
        }).ToArray();
    }
}

internal sealed class GameHost : GameBase
{
    internal static bool Mobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
    internal static readonly string Root = Directory.CreateDirectory(
        (!Mobile ? Environment.GetEnvironmentVariable("OSULD_HOME") : null) ?? Path.Combine(
        Environment.GetFolderPath(Mobile ? Environment.SpecialFolder.LocalApplicationData : Environment.SpecialFolder.UserProfile),
        Mobile ? "osuld" : ".osuld")).FullName;
    public override string PathConfig => Root + Path.DirectorySeparatorChar;
    internal readonly Controls Input = new();

    public GameHost()
    {
        IsHandheld = Mobile;
        string language = Config.GetValue("language", "");
        if (!Mobile && !string.IsNullOrWhiteSpace(language))
        {
            try { CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language); }
            catch (CultureNotFoundException) { /* Fall back to the system language. */ }
        }
        Mapper = Config.GetValue("MapperMode", false);
    }
    public override void Run() => Initialize();

    public override void UpdateSpriteResolution()
    {
        base.UpdateSpriteResolution();
        // 16:9 desktop is the standard 1136x640 design, not a notched phone.
        if (!Mobile && (float)NativeSize.Width / NativeSize.Height <= 16f / 9f)
        {
            IsSuperWide = false;
            SpriteResolution = 1136;
        }
    }
    protected override NativeAssetManager InitializeAssetManager() => new Assets();
    protected override BackgroundAudioPlayer InitializeBackgroundAudio() => new ModernMusic();
    protected override void InitializeInput() => InputManager.AddSource(Input);
    public override void OpenUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https")
            GameApp.OpenLink(uri);
    }
}

internal sealed class Controls : InputSource
{
    private readonly Dictionary<int, TrackingPoint> held = new();
    public void Down(int key, PointF p)
    {
        if (held.ContainsKey(key)) return;
        var point = new TrackingPoint(p, key);
        held.Add(key, point);
        TriggerOnDown(point);
    }
    public void Move(int key, PointF p)
    {
        if (!held.TryGetValue(key, out var point) || point.Location == p) return;
        point.Location = p;
        TriggerOnMove(point);
    }
    public void Up(int key)
    {
        if (held.Remove(key, out var point)) TriggerOnUp(point);
    }
    public void ReleaseAll()
    {
        foreach (var key in held.Keys.ToArray()) Up(key);
    }
}
