using System;
using System.Collections.Generic;
using System.IO;
using OpenTK;
using OpenTK.Graphics;
using osum.Audio;
using osum.GameModes.Play;
using osum.GameplayElements.Scoring;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.Libraries.NetLib;
using osum.Localisation;

namespace osum.GameModes.SongSelect
{
    public partial class SongSelectMode : GameMode
    {
        private SpriteManagerDraggable rankingSpriteManager;

        private List<Score> rankingScores;
#if MODERN
        private static bool returnToRanking;
#else
        private StringNetRequest rankingNetRequest;
#endif

        private void Ranking_Show()
        {
            State = SelectState.RankingDisplay;

            spriteManagerDifficultySelect?.FadeOut(200);

            if (rankingSpriteManager != null)
            {
                rankingSpriteManager.Clear();
                rankingSpriteManager.FadeIn(0);
                rankingSpriteManager.ScrollTo(0);
            }
            else
            {
                rankingSpriteManager = new SpriteManagerDraggable { StartBufferZone = BeatmapPanel.PANEL_HEIGHT + 5 };
            }

            footerHide();

#if MODERN
            s_SongInfo?.FadeOut(100);
            rankingScores = Osuld.LocalScores.Load(Player.Beatmap, Player.Difficulty);
            var caption = rankingScores.Count == 0
                ? Osuld.SongLibrary.T("No plays recorded yet.", "Пока нет результатов.")
                : Osuld.SongLibrary.T("Local ranking", "Личные результаты");
            var text = new pText(caption, 14, new Vector2(0, 25), Vector2.Zero, 1, true, Color4.White, true)
            {
                Origin = OriginTypes.Centre,
                Field = FieldTypes.StandardSnapTopCentre
            };
            rankingSpriteManager.Add(text);
            int index = 0;
            foreach (Score score in rankingScores)
            {
                var panel = new ScorePanel(score, onScoreClicked);
                panel.s_Text.Text = score.date == default
                    ? LocalisationManager.GetString(OsuString.HighScore).TrimEnd(':')
                    : score.date.ToString("g", Osuld.GameHost.Language);
                if (score.Mods != Osuld.PlayMods.None)
                    panel.s_Text.Text = Osuld.ModRules.Codes(score.Mods) + "   " + panel.s_Text.Text;
                panel.s_Text.TextBounds.X = 235;
                panel.s_Text.TextAlignment = Graphics.Renderers.TextAlignment.LeftFixed;
                panel.Sprites.ForEach(s => s.Position = new Vector2(0, 50 + (ScorePanel.PANEL_HEIGHT + 3) * index));
                rankingSpriteManager.Add(panel);
                index++;
            }
            rankingSpriteManager.FitContent(50 + (ScorePanel.PANEL_HEIGHT + 3) * index);
            rankingSpriteManager.FadeInFromZero(300);
#else
            GameBase.ShowLoadingOverlay = true;

            s_SongInfo?.FadeOut(100);

            int period = 0;

            rankingNetRequest = new StringNetRequest(@"https://osustream.com/score/retrieve.php", "POST",
                "udid=" + GameBase.Instance.DeviceIdentifier +
                "&filename=" + NetRequest.UrlEncode(Path.GetFileName(Player.Beatmap.ContainerFilename)) +
                "&period=" + period +
                "&difficulty=" + (int)Player.Difficulty);

            rankingNetRequest.onFinish += rankingReceived;

            NetManager.AddRequest(rankingNetRequest);
        }

        private void rankingReceived(string _result, Exception e)
        {
            rankingNetRequest = null;

            if (e != null || _result == null)
            {
                //error occurred
                GameBase.Notify(LocalisationManager.GetString(OsuString.InternetFailed), delegate { Ranking_Hide(); });
                return;
            }

            try
            {
                rankingScores = new List<Score>();

                foreach (string s in _result.Split('\n'))
                {
                    if (s.Length == 0) continue;

                    string[] split = s.Split('|');

                    int i = 0;

                    Score score = new Score
                    {
                        Id = int.Parse(split[i++], GameBase.nfi),
                        OnlineRank = int.Parse(split[i++], GameBase.nfi),
                        Username = split[i++],
                        hitScore = int.Parse(split[i++], GameBase.nfi),
                        comboBonusScore = int.Parse(split[i++], GameBase.nfi),
                        spinnerBonusScore = int.Parse(split[i++], GameBase.nfi),
                        count300 = ushort.Parse(split[i++], GameBase.nfi),
                        count100 = ushort.Parse(split[i++], GameBase.nfi),
                        count50 = ushort.Parse(split[i++], GameBase.nfi),
                        countMiss = ushort.Parse(split[i++], GameBase.nfi),
                        maxCombo = ushort.Parse(split[i++], GameBase.nfi),
                        date = UnixTimestamp.Parse(int.Parse(split[i++], GameBase.nfi)),
                        guest = split[i++] == "1"
                    };

                    rankingScores.Add(score);
                }

                var text = new pText("Leaderboards have been frozen. Thanks for participating!", 14, new Vector2(0, 25), Vector2.Zero, 1, true, Color4.White, true);
                text.Origin = OriginTypes.Centre;
                text.Field = FieldTypes.StandardSnapTopCentre;

                rankingSpriteManager.Add(text);

                int index = 0;
                foreach (Score score in rankingScores)
                {
                    ScorePanel sp = new ScorePanel(score, onScoreClicked);
                    sp.Sprites.ForEach(s => s.Position = new Vector2(0, 50 + (ScorePanel.PANEL_HEIGHT + 3) * index));

                    rankingSpriteManager.Add(sp);

                    index++;
                }

                GameBase.ShowLoadingOverlay = false;

                rankingSpriteManager.FadeInFromZero(300);
            }
            catch
            {
                GameBase.Notify(LocalisationManager.GetString(OsuString.InternetFailed), delegate { Ranking_Hide(); });
            }
#endif
        }

        private void onScoreClicked(object sender, EventArgs args)
        {
            if (!(((pDrawable)sender).Tag is ScorePanel panel)) return;

            Results.Results.RankableScore = panel.Score;
#if MODERN
            if (State != SelectState.RankingDisplay) return;
            returnToRanking = true;
            Director.ChangeMode(OsuMode.Results);
#else
            Director.ChangeMode(OsuMode.Results, true);
#endif

            AudioEngine.PlaySample(OsuSamples.MenuHit);
        }

        private void Ranking_Hide()
        {
#if !MODERN
            if (rankingNetRequest != null)
            {
                rankingNetRequest.Abort();
                rankingNetRequest = null;
            }

#endif
            spriteManagerDifficultySelect.FadeIn(200);
            rankingSpriteManager.FadeOut(200);

            GameBase.ShowLoadingOverlay = false;

            showDifficultySelection2();

            rankingScores = null;
        }
    }
}