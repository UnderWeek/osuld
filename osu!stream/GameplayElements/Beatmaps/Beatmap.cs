//  Beatmap.cs
//  Author: Dean Herbert <pe@ppy.sh>
//  Copyright (c) 2010 2010 Dean Herbert

using System;
using System.Collections.Generic;
using System.IO;
using osum.Helpers;

namespace osum.GameplayElements.Beatmaps
{
    public partial class Beatmap : IDisposable, IComparable<Beatmap>
    {
        public string ContainerFilename;
#if MODERN
        public Osuld.Library.MapEntry Entry { get; }
        public bool IsStandard => Entry != null;
        internal StandardBeatmap PreparedChart;
        internal Osuld.PlayMods Mods;
        internal string PlayAudioId => (Mods & Osuld.ModRules.Speed) == 0 ? PackageIdentifier :
            PackageIdentifier + "|" + (Mods & Osuld.ModRules.Speed);

        internal StandardBeatmap ReadChart()
        {
            using var reader = new StreamReader(Entry.OpenMap());
            return StandardBeatmap.Read(reader);
        }

        public Beatmap(Osuld.Library.MapEntry entry)
        {
            Entry = entry;
            ContainerFilename = entry.Id + ".osu";
        }
#endif

        public byte DifficultyOverall;
        public byte DifficultyCircleSize;
        public byte DifficultyHpDrainRate;
        public float StackLeniency = 1;
        public int CountdownOffset = 0;

        public string BeatmapFilename
        {
            get
            {
#if MODERN
                if (IsStandard) return Entry.Filename;
#endif
                MapPackage package = Package;

                return package?.MapFiles[0];
            }
        }

        public string StoryboardFilename => "";

        public Dictionary<Difficulty, BeatmapDifficultyInfo> DifficultyInfo = new Dictionary<Difficulty, BeatmapDifficultyInfo>();

        private MapPackage package;

        public MapPackage Package
        {
            get
            {
#if MODERN
                if (IsStandard) return null;
#endif
                try
                {
                    if (package == null)
                    {
                        if (ContainerFilename == null) return null;
#if iOS && DIST
                        if (ContainerFilename.EndsWith("osf2") || ContainerFilename.EndsWith ("osz2"))
                            package = new MapPackage(ContainerFilename);
                        else
                            package = new MapPackage(ContainerFilename, hash, false, false);
#else
                        package = new MapPackage(ContainerFilename);
#endif
                    }
                }
                catch
                {
                    return null;
                }

                return package;
            }

            set { package = value; }
        }

#if MODERN
        public string AudioFilename => Entry?.AudioFilename ?? "audio.m4a";
#elif DIST || M4A
        public string AudioFilename = "audio.m4a";
#else
        public string AudioFilename => "audio.m4a";
#endif

#if MODERN
        internal string AudioIdentifier { get; set; }
        public string PackageIdentifier => AudioIdentifier ?? Entry?.Id ?? Artist + Title;
#else
        public string PackageIdentifier => Artist + Title;
#endif

        public List<int> StreamSwitchPoints;

        public Beatmap()
        {
        }

        ~Beatmap()
        {
            Dispose();
        }

        private byte[] hash
        {
            get
            {
                string deviceId = GameBase.Instance.DeviceIdentifier;
                string str = (char)0x6f + Path.GetFileName(ContainerFilename) + (char)0x73 + deviceId.Substring(0, 2) + (char)0x75 + deviceId.Substring(2) + (char)0x6d;
#if DEBUG
                Console.WriteLine("key: " + str);
#endif
                return CryptoHelper.GetMd5ByteArrayString(str);
            }
        }

        public Beatmap(string containerFilename)
        {
            ContainerFilename = containerFilename;
        }

        public Stream GetFileStream(string filename)
        {
#if MODERN
            if (IsStandard)
            {
                if (filename == BeatmapFilename) return Entry.OpenMap();
                return Entry.OpenFile(filename);
            }
#endif
            MapPackage p = Package;

            return p?.GetFile(filename);
        }

        internal byte[] GetFileBytes(string filename)
        {
#if MODERN
            try
            {
                using Stream source = GetFileStream(filename);
                if (source == null) return null;
                byte[] result = GC.AllocateUninitializedArray<byte>(checked((int)source.Length));
                source.ReadExactly(result);
                return result;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return null;
            }
#else
            byte[] data = null;

            Stream stream = GetFileStream(filename);
            {
                if (stream != null)
                {
                    data = new byte[stream.Length];
                    stream.Read(data, 0, data.Length);
                    //stream.Close();
                }
            }

            return data;
#endif
        }

        #region IDisposable Members

        public void Dispose()
        {
            if (package != null)
            {
                package.Dispose();
                package = null;
            }
        }

        #endregion

        private BeatmapInfo beatmapInfo;

        public BeatmapInfo BeatmapInfo
        {
            get
            {
                if (beatmapInfo == null)
                    beatmapInfo = BeatmapDatabase.PopulateBeatmap(this);
                return beatmapInfo;
            }
            set => beatmapInfo = value;
        }

        public string Artist
        {
            get
            {
#if MODERN
                if (IsStandard) return Entry.Artist;
#endif
                try
                {
                    return Package.GetMetadata(MapMetaType.Artist);
                }
                catch
                {
                    return "error";
                }
            }
        }

        public string PackId
        {
            get
            {
#if MODERN
                if (IsStandard) return "standard";
#endif
                try
                {
                    return Package.GetMetadata(MapMetaType.PackId);
                }
                catch
                {
                    return "error";
                }
            }
        }

#if MODERN
        public string Creator => Entry?.Creator ?? Package.GetMetadata(MapMetaType.Creator);
#else
        public string Creator => Package.GetMetadata(MapMetaType.Creator);
#endif

        public string Title
        {
            get
            {
#if MODERN
                if (IsStandard) return Entry.Title;
#endif
                try
                {
                    return Package.GetMetadata(MapMetaType.Title);
                }
                catch
                {
                    return "error";
                }
            }
        }

        public double HpStreamAdjustmentMultiplier = 1;

        private int difficultyStars = -1;

        public int DifficultyStars
        {
            get
            {
#if MODERN
                if (IsStandard) return 0;
#endif
                try
                {
                    if (difficultyStars == -1)
                        int.TryParse(Package.GetMetadata(MapMetaType.Difficulty), out difficultyStars);
                }
                catch
                {
                    difficultyStars = 0;
                }

                return difficultyStars;
            }
        }

        private int previewPoint = -1;

        public int PreviewPoint
        {
            get
            {
#if MODERN
                if (IsStandard) return Math.Max(0, Entry.PreviewTime);
#endif
                if (previewPoint == -1)
                    int.TryParse(Package.GetMetadata(MapMetaType.PreviewTime), out previewPoint);

                if (previewPoint < 10000)
                    previewPoint = 30000;

                return previewPoint;
            }
        }


        #region IComparable<Beatmap> Members

        public int CompareTo(Beatmap other)
        {
            int comp = DifficultyStars.CompareTo(other.DifficultyStars);
            if (comp == 0)
                return ContainerFilename.CompareTo(other.ContainerFilename);

            return comp;
        }

        #endregion
    }

    internal class BeatmapPackComparer : IComparer<Beatmap>
    {
        public int Compare(Beatmap a, Beatmap b)
        {
            string aId = a.PackId;
            string bId = b.PackId;

            if (!(aId == null && bId == null))
            {
                if (aId == null)
                    return 1;
                if (bId == null)
                    return -1;

                int compare = aId.CompareTo(bId);
                if (compare != 0) return compare;
            }

            return a.CompareTo(b);
        }
    }
}