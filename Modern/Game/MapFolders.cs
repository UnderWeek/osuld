using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using osum;
using Osuld.Library;
using static Osuld.SongLibrary;

namespace Osuld;

// Setup and Options share the system chooser. A path is only a candidate
// until SongLibrary.Select has successfully scanned that directory.
internal static class MapFolders
{
    internal static IStorageProvider StorageOverride { get; set; }
    private static IStorageProvider Storage => StorageOverride ?? GameApp.Storage;

    internal static async Task<string> Choose(MapSource kind, CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var provider = Storage;
            if (provider?.CanPickFolder != true)
            {
                GameBase.Notify(T("The system folder picker is unavailable.", "Системный выбор папки недоступен."));
                return null;
            }

            using var initial = await StartFolder(provider, kind);
            token.ThrowIfCancellationRequested();
            using var folder = (await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                AllowMultiple = false,
                SuggestedStartLocation = initial,
                Title = kind switch
                {
                    MapSource.Lazer => T("osu!lazer data folder (client.realm and files)",
                                         "Папка данных osu!lazer (client.realm и files)"),
                    MapSource.Stable => T("osu!stable or its Songs folder", "Папка osu!stable или Songs"),
                    _ => T("Local beatmap folder", "Папка локальных карт")
                }
            })).FirstOrDefault();
            token.ThrowIfCancellationRequested();
            if (folder == null) return null;
            // Document providers use temporary grants and content:// URLs.
            // Copy while the grant is alive; desktop folders stay in place.
            if (GameHost.Mobile)
                return await MobileFolders.Copy(folder, kind, Cache, token);

            var root = folder.TryGetLocalPath();
            if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root) || root.IndexOfAny(['\n', '\r']) >= 0)
                throw new IOException();
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        }
        catch (OperationCanceledException) { return null; }
        catch (InvalidDataException) when (kind == MapSource.Lazer)
        {
            if (!token.IsCancellationRequested)
                GameBase.Notify(T("Choose the osu!lazer folder containing client.realm and files.",
                                  "Выберите папку osu!lazer с client.realm и files."));
            return null;
        }
        catch (Exception ex) when (PickerFailure(ex))
        {
            if (!token.IsCancellationRequested)
                GameBase.Notify(T("Couldn't open this folder. Check access or choose another folder.",
                                  "Не удалось открыть папку. Проверьте права доступа или выберите другую."));
            return null;
        }
    }

    private static async Task<IStorageFolder> StartFolder(IStorageProvider provider, MapSource kind)
    {
        if (GameHost.Mobile) return null;
        string path = PathFor(kind);
        if (string.IsNullOrWhiteSpace(path))
            path = kind switch
            {
                MapSource.Lazer when OperatingSystem.IsMacOS() =>
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "osu"),
                MapSource.Lazer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osu"),
                _ => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "osu!")
            };
        // A missing drive or denied bookmark must not prevent picking a replacement.
        try { return await provider.TryGetFolderFromPathAsync(path); }
        catch (Exception ex) when (PickerFailure(ex)) { return null; }
    }

    internal static async Task<bool> Import(CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var provider = Storage;
            if (provider?.CanOpen != true)
            {
                GameBase.Notify(T("The system file picker is unavailable.", "Системный выбор файлов недоступен."));
                return false;
            }
            var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = true,
                Title = T("Import .osz to local songs", "Импорт .osz в локальные карты"),
                FileTypeFilter = [new FilePickerFileType(T("osu! beatmaps", "Карты osu!"))
                {
                    Patterns = ["*.osz"], AppleUniformTypeIdentifiers = ["public.data"]
                }]
            });

            int imported = 0;
            try
            {
                foreach (var file in files)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        await using var stream = await file.OpenReadAsync();
                        await SongLibrary.Import(stream, file.Name, token);
                        imported++;
                    }
                    catch (Exception ex) when (PickerFailure(ex)) { /* Keep processing the remaining files. */ }
                }
            }
            finally
            {
                foreach (var file in files) file.Dispose();
            }
            token.ThrowIfCancellationRequested();
            if (imported < files.Count)
                GameBase.Notify(T($"Skipped {files.Count - imported} files. Choose readable .osz archives with osu!standard maps and audio.",
                                  $"Пропущено файлов — {files.Count - imported}. Нужны доступные архивы .osz с картами osu!standard и звуком."));
            // Import never writes to the selected external installation.
            return imported > 0 && await Select(MapSource.Local, Local, token);
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception ex) when (PickerFailure(ex))
        {
            if (!token.IsCancellationRequested)
                GameBase.Notify(T("Couldn't open the selected files.", "Не удалось открыть выбранные файлы."));
            return false;
        }
    }

    private static bool PickerFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException
            or ArgumentException or InvalidOperationException or System.Security.SecurityException
            or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException
        // Native content providers may surface permission errors directly.
        || GameHost.Mobile && ex.GetType().Namespace is "Java.Lang" or "Java.IO" or "Foundation";
}
