using System;
using System.IO;
using Osuld.Library;

namespace Osuld;

internal static class DesktopRatings
{
    // Called on a worker, and only for the selected song. No music, network
    // access or path to the host's data directory is required by the calculator.
    internal static double? Calculate(MapEntry entry) => Calculate(entry, 0);

    internal static double? Calculate(MapEntry entry, uint mask)
    {
        try
        {
            using var input = entry.OpenMap();
            byte[] data = GC.AllocateUninitializedArray<byte>(checked((int)input.Length));
            input.ReadExactly(data);
            using var map = Pppp.Beatmap.FromBytes(data);
            double stars = new Pppp.Difficulty { Mods = (Pppp.LegacyMods)mask }.Calculate(map).StarRating;
            return double.IsFinite(stars) && stars >= 0 ? stars : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException
            or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            // A missing star rating must never stop the chart from loading.
            return null;
        }
    }
}
