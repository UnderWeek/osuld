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
        byte[] bytes = GC.AllocateUninitializedArray<byte>(checked((int)input.Length));
        input.ReadExactly(bytes);
        return bytes;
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
    private static CultureInfo systemLanguage;
    internal static CultureInfo Language { get; private set; } = CultureInfo.CurrentUICulture;
    internal static DesktopSettings Controls { get; private set; }
    internal readonly Controls Input = new();

    public GameHost()
    {
        IsHandheld = Mobile;
        Controls = new DesktopSettings(Config);
        systemLanguage = Language = CultureInfo.CurrentUICulture;
        string language = Config.GetValue("language", "");
        if (!Mobile && !string.IsNullOrWhiteSpace(language))
        {
            try { Language = CultureInfo.GetCultureInfo(language); }
            catch (CultureNotFoundException) { /* Fall back to the system language. */ }
        }
        Mapper = Config.GetValue("MapperMode", false);
    }
    public override void Run() => Initialize();

    internal static void ChangeLanguage(string language)
    {
        Language = language == "" ? systemLanguage : CultureInfo.GetCultureInfo(language);
        Config.SetValue("language", language);
        Config.SaveConfig();
        osum.Localisation.LocalisationManager.Reload();
    }

    // Keep sprites at the original design density between the 1024x768 and
    // 1136x640 layouts. Only windows beyond this range need black borders.
    private const float desktopScale = 1920f / 1136;
    internal static Size Viewport(double width, double height)
    {
        if (Mobile) return new Size(1152, 648);
        double aspect = width <= 0 || height <= 0 ? 16d / 9 : Math.Clamp(width / height, 4d / 3, 16d / 9);
        int pixels = (int)Math.Round(Math.Min(1136, 768 * aspect) * desktopScale);
        return new Size(pixels, (int)Math.Round(pixels / aspect));
    }

    public override void UpdateSpriteResolution()
    {
        if (Mobile) { base.UpdateSpriteResolution(); return; }
        IsSuperWide = false;
        SpriteResolution = MathF.Round(NativeSize.Width / desktopScale);
    }

    internal void Resize(double width, double height)
    {
        if (Mobile) return;
        var size = Viewport(width, height);
        if (size == NativeSize) return;
        float oldWidth = BaseSize.X;
        NativeSize = size;
        SetupScreen();
        if (Director.CurrentMode is osum.GameModes.Options.Options options) options.Resize(oldWidth);
        if (Director.CurrentMode is osum.GameModes.Store.StoreMode store) store.Resize();
        if (Director.CurrentMode is osum.GameModes.SongSelect.SongSelectMode picker) picker.Resize();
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
    public bool IsHeld(int key) => held.ContainsKey(key);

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
