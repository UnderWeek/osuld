using System;
using System.Collections.Generic;
using System.Globalization;
using Osuld.Library;
using osum.GameplayElements.Beatmaps;
using static Osuld.PlayMods;

namespace Osuld;

// Use the legacy bit positions for interoperability. Variants are exclusive
// in memory. Add the parent flag only at the legacy calculator boundary.
[Flags]
internal enum PlayMods
{
    None = 0, NF = 1, EZ = 2, HD = 8, HR = 16, SD = 32, DT = 64, RX = 128,
    HT = 256, NC = 512, FL = 1024, AT = 2048, SO = 4096, AP = 8192, PF = 16384,
    CM = 1 << 22, TP = 1 << 23, V2 = 1 << 29
}

internal static class ModRules
{
    internal const PlayMods Watch = AT | CM;
    internal const PlayMods Assisted = RX | AP;
    internal const PlayMods Faster = DT | NC;
    internal const PlayMods Speed = Faster | HT;
    internal const PlayMods FailOnBreak = SD | PF;
    internal const PlayMods Practice = Watch | Assisted | TP | V2;
    internal const PlayMods Difficulty = EZ | HR | HD | FL | Speed;
    internal static readonly PlayMods[] Order = [EZ, NF, HT, HR, SD, PF, DT, NC, HD, FL, RX, AP, SO, AT, CM, V2, TP];

    internal static bool Has(this PlayMods mods, PlayMods any) => (mods & any) != 0;

    // Last selection wins, in either direction. TP builds its own chart.
    internal static PlayMods Toggle(this PlayMods mods, PlayMods mod)
    {
        if (mods.Has(mod)) return mods & ~mod;
        var remove = mod switch
        {
            EZ => HR, HR => EZ,
            DT or NC or HT => Speed,
            NF => FailOnBreak | Assisted,
            SD or PF => NF | FailOnBreak | Assisted | Watch,
            RX => AP | NF | FailOnBreak | Watch,
            AP => RX | SO | NF | FailOnBreak | Watch,
            SO => AP | Watch,
            AT or CM => Assisted | SO | FailOnBreak | Watch,
            TP => ~None,
            _ => None
        };
        return (mods & ~(remove | TP)) | mod;
    }

    internal static bool IsValid(this PlayMods mods)
    {
        var set = None;
        foreach (var mod in Order)
            if (mods.Has(mod)) set = set.Toggle(mod);
        return mods == set;
    }

    internal static double Rate(this PlayMods mods) => mods.Has(Faster) ? 1.5 : mods.Has(HT) ? .75 : 1;

    internal static double Multiplier(this PlayMods mods)
    {
        if (mods.Has(Assisted)) return 0;
        double factor = 1;
        if (mods.Has(EZ)) factor *= .5;
        if (mods.Has(NF)) factor *= .5;
        if (mods.Has(HT)) factor *= .3;
        if (mods.Has(HR)) factor *= 1.06;
        if (mods.Has(Faster)) factor *= 1.12;
        if (mods.Has(HD)) factor *= 1.06;
        if (mods.Has(FL)) factor *= 1.12;
        if (mods.Has(SO)) factor *= .9;
        return factor;
    }

    internal static string Codes(this PlayMods mods)
    {
        if (mods == None) return "NM";
        var codes = new List<string>();
        foreach (var mod in Order)
            if (mods.Has(mod)) codes.Add(mod.ToString());
        return string.Join(" ", codes);
    }

    internal static uint RatingMask(this PlayMods mods)
    {
        var mask = mods & Difficulty;
        if (mask.Has(NC)) mask |= DT;
        return (uint)mask;
    }

    // Times in the hit engine stay in map milliseconds. Speed is applied
    // once to the playback clock, and only inverted here for the UI.
    internal static StandardDifficulty Apply(this PlayMods mods, StandardDifficulty value)
    {
        if (mods.Has(EZ))
            return new(value.ApproachRate / 2, value.OverallDifficulty / 2, value.CircleSize / 2, value.DrainRate / 2);
        if (!mods.Has(HR)) return value;
        static float Raise(float v, float amount = 1.4f) => Math.Min(10, v * amount);
        return new(Raise(value.ApproachRate), Raise(value.OverallDifficulty), Raise(value.CircleSize, 1.3f), Raise(value.DrainRate));
    }

    internal static string Parameters(this PlayMods mods, MapEntry entry)
    {
        var value = mods.Apply(new StandardDifficulty((float)entry.ApproachRate, (float)entry.OverallDifficulty,
            (float)entry.CircleSize, (float)entry.DrainRate));
        double ar = value.ApproachRate, od = value.OverallDifficulty;
        if (mods.Has(Speed))
        {
            double preempt = value.Preempt / mods.Rate();
            ar = 5 + (1200 - preempt) / (preempt > 1200 ? 120 : 150);
            od = (80 - value.Great / mods.Rate()) / 6;
        }
        return string.Create(CultureInfo.InvariantCulture,
            $"AR {ar:0.##}    CS {value.CircleSize:0.##}    OD {od:0.##}    HP {value.DrainRate:0.##}");
    }
}
