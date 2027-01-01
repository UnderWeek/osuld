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

    // Fixed artwork matching songselect_footer.psd (Myriad Pro Regular,
    // tracking -60). One filled outline in 1000 units/em, baseline at zero.
    internal static readonly SKPath ModsLabel = Path(
        "M55 0L102 -674H218L337 -348C366 -265 389 -191 407 -121H409 " +
        "C427 -189 451 -263 482 -348L607 -674H716L748 0H661L644 -296 " +
        "C639 -390 633 -503 634 -587H631C608 -508 580 -424 546 -332L427 -4H361L251 -326 " +
        "C219 -421 192 -508 173 -587H171C169 -503 164 -390 158 -289L140 0Z " +
        "M1027 -495C893 -495 786 -400 786 -238C786 -85 888 11 1019 11 " +
        "C1136 11 1261 -67 1261 -246C1261 -394 1167 -495 1027 -495Z " +
        "M1025 -429C1129 -429 1171 -325 1171 -243C1171 -134 1108 -55 1023 -55 " +
        "C937 -55 876 -135 876 -241C876 -333 921 -429 1025 -429Z " +
        "M1641 -710H1729V-125C1729 -82 1730 -33 1733 0H1654L1650 -84H1648 " +
        "C1621 -30 1562 11 1483 11C1366 11 1275 -88 1275 -235C1274 -396 1375 -495 1492 -495 " +
        "C1566 -495 1616 -460 1639 -421H1641Z " +
        "M1641 -287C1641 -298 1640 -313 1637 -324C1624 -380 1576 -426 1510 -426 " +
        "C1419 -426 1365 -346 1365 -239C1365 -141 1413 -60 1508 -60 " +
        "C1567 -60 1621 -99 1637 -165C1640 -177 1641 -189 1641 -203Z " +
        "M1779 -23L1801 -90C1827 -73 1873 -55 1917 -55C1981 -55 2011 -87 2011 -127 " +
        "C2011 -169 1986 -192 1921 -216C1834 -247 1793 -295 1793 -353 " +
        "C1793 -431 1856 -495 1960 -495C2009 -495 2052 -481 2079 -465L2057 -401 " +
        "C2038 -413 2003 -429 1958 -429C1906 -429 1877 -399 1877 -363 " +
        "C1877 -323 1906 -305 1969 -281C2053 -249 2096 -207 2096 -135 " +
        "C2096 -50 2030 11 1915 11C1862 11 1813 -3 1779 -23Z");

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
