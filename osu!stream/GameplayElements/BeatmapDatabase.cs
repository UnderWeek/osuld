using System;
using System.Collections.Generic;
using System.IO;
using osum.GameModes.SongSelect;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.Scoring;
using osum.Helpers;

#if iOS
using osum.Support.iPhone;
#endif

namespace osum.GameplayElements
{
    internal static class BeatmapDatabase
    {
#if MODERN
        internal const int DATABASE_VERSION = 14;
#else
        internal const int DATABASE_VERSION = 12;
#endif
        private const string FILENAME = "osu!.db";

        private static string databasePath => GameBase.Instance.PathConfig + FILENAME;

        internal static int Version = -1;

        public static pList<BeatmapInfo> BeatmapInfo;

#if MODERN
        private static readonly Dictionary<string, BeatmapInfo> byFilename = new(StringComparer.Ordinal);

        // Browsing, scrolling and search should never insert empty score records.
        internal static BeatmapInfo FindExisting(Beatmap beatmap)
        {
            Initialize();
            byFilename.TryGetValue(Path.GetFileName(beatmap.ContainerFilename), out var info);
            return info;
        }
#endif

        internal static void Initialize()
        {
            if (BeatmapInfo != null)
                return;

            BeatmapInfo = new pList<BeatmapInfo>();

            if (File.Exists(databasePath))
            {
                try
                {
                    using (FileStream fs = File.OpenRead(databasePath))
                    using (SerializationReader reader = new SerializationReader(fs))
                    {
                        Version = reader.ReadInt32();
                        if (Version > 3)
                            BeatmapInfo = reader.ReadBList<BeatmapInfo>();
#if MODERN
                        if (Version >= 14 && BeatmapInfo != null)
                            foreach (var score in SavedBests())
                            {
                                var mods = (Osuld.PlayMods)reader.ReadInt32();
                                if (Osuld.ModRules.IsValid(mods) && (mods & Osuld.ModRules.Practice) == 0)
                                    score.Mods = mods;
                            }
#endif
                    }
                }
                catch (Exception e)
                {
#if DEBUG
                    Console.WriteLine("Error while reading database! " + e);
#endif
                }
            }

#if iOS && DIST
            //move beatmaps from Documents to Library/Cache/ as per new storage guidelines (see https://www.marco.org/2011/10/13/ios5-caches-cleaning)
            if (Version < 8)
            {
                string newLocation = SongSelectMode.BeatmapPath;
                foreach (string file in Directory.GetFiles(Environment.GetFolderPath(Environment.SpecialFolder.Personal),"*.os*"))
                {
                    string newFile = newLocation + "/" + Path.GetFileName(file);
                    File.Delete(newFile);
                    File.Move(file, newFile);
                }
            }
            else if (Version < 9)
            {
                if (HardwareDetection.RunningiOS5OrHigher)
                    foreach (string file in Directory.GetFiles(SongSelectMode.BeatmapPath, "*.os*"))
                        Foundation.NSFileManager.SetSkipBackupAttribute(file,true);
            }
#endif

#if MODERN
            byFilename.Clear();
            BeatmapInfo ??= new pList<BeatmapInfo>();
            foreach (var item in BeatmapInfo)
                if (item?.Filename != null) byFilename.TryAdd(item.Filename, item);
#endif
#if DEBUG
            Console.WriteLine("Read beatmap database: " + BeatmapInfo.Count);
#endif
        }

#if MODERN
        // Keep the entire legacy score list readable by older clients.
        // Only the trailing sequence of masks is new, in the same order as
        // BeatmapInfo.WriteToStream. No extension for empty score slots.
        private static IEnumerable<Score> SavedBests()
        {
            foreach (var map in BeatmapInfo)
            {
                if (map.DifficultyScores[Difficulty.Easy].HighScore is { } easy) yield return easy;
                if (map.DifficultyScores[Difficulty.Normal].HighScore is { } normal) yield return normal;
                if (map.DifficultyScores[Difficulty.Expert].HighScore is { } expert) yield return expert;
            }
        }
#endif

        internal static void Write()
        {
            Initialize();

#if MODERN
            // The first write with mod-aware personal bests keeps a copy
            // of the previous profile for anyone running an older build.
            if (Version >= 4 && Version < DATABASE_VERSION && File.Exists(databasePath) && !File.Exists(databasePath + ".pre-mods"))
                File.Copy(databasePath, databasePath + ".pre-mods");
#endif
            Version = DATABASE_VERSION;

            string filename = databasePath;
            string tempFilename = databasePath + "_";

            //write to a new file and then move, just in case something bad was to happen when writing.
            using (FileStream fs = File.Create(tempFilename))
            using (SerializationWriter writer = new SerializationWriter(fs))
            {
                writer.Write(Version);
                writer.Write(BeatmapInfo);
#if MODERN
                foreach (var best in SavedBests()) writer.Write((int)best.Mods);
#endif
            }

#if MODERN
            File.Move(tempFilename, filename, true);
#else
            File.Delete(filename);
            File.Move(tempFilename, filename);
#endif

#if DEBUG
            Console.WriteLine("Wrote beatmap database to " + filename + " with count " + BeatmapInfo.Count);
#endif
        }

        internal static DifficultyScoreInfo GetDifficultyInfo(Beatmap b, Difficulty d)
        {
            if (b == null) return null;

            return PopulateBeatmap(b).DifficultyScores[d];
        }

        internal static BeatmapInfo PopulateBeatmap(Beatmap beatmap)
        {
            if (beatmap == null) return null;

            Initialize();

            string filename = Path.GetFileName(beatmap.ContainerFilename);

#if MODERN
            byFilename.TryGetValue(filename, out var i);
#else
            BeatmapInfo i = BeatmapInfo.Find(bmi => bmi.Filename == filename);
#endif

            if (i == null)
            {
                i = new BeatmapInfo(filename);
#if MODERN
                // Sorting by re-opening each .osf2 is unnecessary for a score lookup.
                BeatmapInfo.Add(i);
                byFilename.Add(filename, i);
#else
                BeatmapInfo.AddInPlace(i);
#endif
            }

            return i;
        }

        internal static void Erase(Beatmap b)
        {
            Initialize();

            string filename = Path.GetFileName(b.ContainerFilename);

#if MODERN
            byFilename.Remove(filename, out var i);
#else
            BeatmapInfo i = BeatmapInfo.Find(bmi => bmi.Filename == filename);
#endif

            if (i != null)
                BeatmapInfo.Remove(i);
        }
    }

    public class DifficultyScoreInfo : bSerializable
    {
        public Difficulty difficulty;
        public Score HighScore;
        public ushort Playcount;

        public void ReadFromStream(SerializationReader sr)
        {
            if (BeatmapDatabase.Version < 5)
                sr.ReadByte();

            if (sr.ReadBoolean()) //has score
            {
                HighScore = new Score();
                HighScore.ReadFromStream(sr);
#if MODERN
                if (BeatmapDatabase.Version == 13) // interim format with flags inline
                {
                    var mods = (Osuld.PlayMods)sr.ReadInt32();
                    if (Osuld.ModRules.IsValid(mods) && (mods & Osuld.ModRules.Practice) == 0)
                        HighScore.Mods = mods;
                }
#endif
            }

            Playcount = sr.ReadUInt16();
        }

        public void WriteToStream(SerializationWriter sw)
        {
            sw.Write(HighScore != null);

            HighScore?.WriteToStream(sw);

            sw.Write(Playcount);
        }
    }

    public class BeatmapInfo : bSerializable, IComparable<BeatmapInfo>
    {
        public string Filename;

        public Dictionary<Difficulty, DifficultyScoreInfo> DifficultyScores = new Dictionary<Difficulty, DifficultyScoreInfo>();

        public BeatmapInfo(string filename)
            : this()
        {
            Filename = Path.GetFileName(filename);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="osum.GameplayElements.BeatmapInfo"/> class.
        /// Do NOT use this for anything other than serialisation; it does not properly initialise scores.
        /// </summary>
        public BeatmapInfo()
        {
            DifficultyScores[Difficulty.Easy] = new DifficultyScoreInfo { difficulty = Difficulty.Easy };
            DifficultyScores[Difficulty.Normal] = new DifficultyScoreInfo { difficulty = Difficulty.Normal };
            DifficultyScores[Difficulty.Expert] = new DifficultyScoreInfo { difficulty = Difficulty.Expert };
        }

        #region bSerializable Members

        public void ReadFromStream(SerializationReader sr)
        {
            //the GetFileName call is not necessary after old (pre-v1.11) databases are updated.
            Filename = Path.GetFileName(sr.ReadString());

            DifficultyScores[Difficulty.Easy].ReadFromStream(sr);
            DifficultyScores[Difficulty.Normal].ReadFromStream(sr);
            DifficultyScores[Difficulty.Expert].ReadFromStream(sr);
        }

        public void WriteToStream(SerializationWriter sw)
        {
            sw.Write(Filename);

            DifficultyScores[Difficulty.Easy].WriteToStream(sw);
            DifficultyScores[Difficulty.Normal].WriteToStream(sw);
            DifficultyScores[Difficulty.Expert].WriteToStream(sw);
        }

        public Beatmap GetBeatmap()
        {
            if (Filename == null) return null;

            string path = SongSelectMode.BeatmapPath + "/" + Filename;
            if (Filename.EndsWith(".osf2") && !File.Exists(path))
                path = "Beatmaps/" + Filename;

            return new Beatmap(path) { BeatmapInfo = this };
        }

        #endregion

        #region IComparable<BeatmapInfo> Members

        public int CompareTo(BeatmapInfo other)
        {
            using (Beatmap beatmapThis = GetBeatmap())
            using (Beatmap beatmapOther = other.GetBeatmap())
            {
                if (beatmapThis == null) return 1;
                if (beatmapOther == null) return -1;

                return beatmapThis.CompareTo(beatmapOther);
            }
        }

        #endregion
    }
}