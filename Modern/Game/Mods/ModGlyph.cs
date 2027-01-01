using System.Collections.Generic;
using SkiaSharp;
using static Osuld.PlayMods;

namespace Osuld;

// Original, resolution-independent marks on a 32-unit grid. Reuse the
// paths in the selector, the small active row and the footer.
internal static class ModGlyph
{
    internal static readonly SKPath Faders = Path(
        "M5 8H17 M23 8H27 M5 16H9 M15 16H27 M5 24H16 M22 24H27 " +
        "M23 8A3 3 0 1 1 17 8A3 3 0 1 1 23 8 M15 16A3 3 0 1 1 9 16A3 3 0 1 1 15 16 M22 24A3 3 0 1 1 16 24A3 3 0 1 1 22 24");
    internal static readonly SKPath Check = Path("M5 16L13 24L27 8");
    internal static readonly SKPath Undo = Path("M5 6V15H14 M6 14A10.5 10.5 0 1 1 9 24");

    // Static Myriad lettering, 1000 units/em. Public-domain Illustrator
    // specimens by Atanamir, re-spaced here to match the skin's "op" gap.
    // https://commons.wikimedia.org/wiki/File:Myriad_font.svg   (M, d)
    // https://commons.wikimedia.org/wiki/File:Myriad_sample.svg (o, s)
    internal static readonly SKPath ModsLabel = Path(
        "M586 -296C581 -390 575 -503 576 -587H573C550 -508 522 -423 488 -331L369 -4H303L194 -325 " +
        "C162 -420 135 -507 116 -587H114C112 -503 107 -390 101 -289L83 0H0L47 -674H158L273 -348 " +
        "C301 -265 324 -191 341 -121H344C361 -189 385 -263 415 -348L535 -674H646L688 0H603Z " +
        "M1204 -246C1204 -67 1080 11 963 11C832 11 731 -85 731 -238C731 -400 837 -495 971 -495 " +
        "C1110 -495 1204 -394 1204 -246Z M820 -241C820 -135 881 -55 967 -55C1051 -55 1114 -134 1114 -243 " +
        "C1114 -325 1073 -429 969 -429C865 -429 820 -333 820 -241Z " +
        "M1705 -710V-125C1705 -82 1706 -33 1709 0H1630L1626 -84H1624C1597 -30 1538 11 1459 11 " +
        "C1342 11 1252 -88 1252 -235C1251 -396 1351 -495 1469 -495C1543 -495 1593 -460 1615 -421H1617V-710Z " +
        "M1617 -287C1617 -298 1616 -313 1613 -324C1600 -380 1552 -426 1486 -426 " +
        "C1395 -426 1341 -346 1341 -239C1341 -141 1389 -60 1484 -60 " +
        "C1543 -60 1597 -99 1613 -165C1616 -177 1617 -189 1617 -203Z " +
        "M1779 -90C1805 -73 1851 -55 1895 -55C1959 -55 1989 -87 1989 -127C1989 -169 1964 -192 1899 -216 " +
        "C1812 -247 1771 -295 1771 -353C1771 -431 1834 -495 1938 -495C1987 -495 2030 -481 2057 -465L2035 -401 " +
        "C2016 -413 1981 -429 1936 -429C1884 -429 1855 -399 1855 -363C1855 -323 1884 -305 1947 -281 " +
        "C2031 -249 2074 -207 2074 -135C2074 -50 2008 11 1893 11C1840 11 1791 -3 1757 -23Z");

    private readonly record struct Mark(SKPath Lines, SKPath Solid);
    private static readonly Dictionary<PlayMods, Mark> marks = new()
    {
        [EZ] = Lines("M6 27L21 11 M11 22C4 19 5 12 12 9C19 6 23 8 27 4C28 19 22 28 11 22Z M15 18L22 17"),
        [NF] = Lines("M16 3C20 6 24 7 27 7V14Q27 24 16 29Q5 24 5 14V7Q10 7 16 3Z M10 15L14 19L22 11"),
        [HT] = Fill("M3 16L15 6V26Z M15 16L27 6V26Z"),
        [HR] = Lines("M2 25L12 8L17 16L21 10L30 25Z M8 16L12 19L16 15 M19 15L22 18L24 16 M19 4H23 M21 2V6"),
        [SD] = Fill("M10 24Q4 22 4 15C4 1 28 1 28 15Q28 22 22 24V28H19V24H17V28H15V24H13V28H10Z " +
            "M8 13Q8 21 14 17V15Z M24 13Q24 21 18 17V15Z M16 18L14 22H18Z"),
        [PF] = Lines("M2 12L9 5H23L30 12L16 28Z M3 12H29 M16 5L10 12L16 28L22 12Z"),
        [DT] = Fill("M5 6L17 16L5 26Z M17 6L29 16L17 26Z"),
        [NC] = Fill("M19 3A13 13 0 1 0 29 20A11 11 0 0 1 19 3Z M23 4L24.7 9.3L30 11L24.7 12.7L23 18L21.3 12.7L16 11L21.3 9.3Z"),
        [HD] = Lines("M4 5L28 27 M8 10Q5 12 2 16Q12 28 22 22 M12 8Q22 5 30 16L26 20 M12 14A5 5 0 0 0 19 20 M16 11Q21 11 21 16"),
        [FL] = Fill("M4 23L13 14L18 19L9 28Q5 28 4 23Z M13 11L14 6L26 18L21 19Z M18 6L26 2L30 6L26 14Z"),
        [RX] = Lines("M6 18V11Q6 8 9 10L10 17V6Q11 3 14 6V15V4Q16 1 18 4V15L19 6Q21 4 23 7V18L26 15Q30 14 29 18L24 26Q22 29 15 29Q7 29 6 18Z"),
        [AP] = Fill("M16 2Q18 2 18 9V12L29 19V22L18 19V25L22 28V30L16 28L10 30V28L14 25V19L3 22V19L14 12V9Q14 2 16 2Z"),
        [SO] = Lines("M27 13A11.5 11.5 0 1 0 27 20 M27 6V13L20 12 M22 16A6 6 0 1 1 16 10Q21 10 22 16Z"),
        [AT] = new(Path("M16 3V9 M3 15V20 M29 15V20 M12 23H20"),
            Path("M21 7Q27 7 27 14V20Q27 26 21 26H11Q5 26 5 20V14Q5 7 11 7Z " +
                "M9 14V18H13V14Z M19 14V18H23V14Z M12 21H20V23H12Z M13 4A3 3 0 1 1 19 4A3 3 0 1 1 13 4")),
        [CM] = Fill("M3 9Q3 6 6 6H18Q21 6 21 9V23Q21 26 18 26H6Q3 26 3 23Z M23 13L30 8V24L23 19Z M10 11L17 16L10 21Z"),
        [V2] = Lines("M3 8L9 24L15 8 M18 12C19 5 29 6 28 13C28 16 21 19 18 24H29"),
        [TP] = Lines("M27 16A11 11 0 1 1 5 16A11 11 0 1 1 27 16 M16 2V9 M16 23V30 M2 16H9 M23 16H30 M19 16A3 3 0 1 1 13 16A3 3 0 1 1 19 16")
    };

    private static Mark Lines(string data) => new(Path(data), null);
    private static Mark Fill(string data) => new(null, Path(data));
    private static SKPath Path(string data)
    {
        var path = SKPath.ParseSvgPathData(data);
        path.FillType = SKPathFillType.EvenOdd;
        return path;
    }

    internal static void Icon(SKCanvas canvas, SKPaint paint, PlayMods mod, SKColor colour)
    {
        var mark = marks[mod];
        paint.Color = colour;
        if (mark.Solid != null)
        {
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawPath(mark.Solid, paint);
        }
        if (mark.Lines != null)
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = mod == V2 ? 3.4f : 2.45f;
            canvas.DrawPath(mark.Lines, paint);
        }
    }

    internal static SKPaint Ink() => new()
    {
        IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
    };
}
