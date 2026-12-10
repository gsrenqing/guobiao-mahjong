﻿using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GuoBiaoMahjong
{
    public partial class Game
    {
        static string SavePath()
        {
#if ANDROID
            // 安卓：存档写入应用内部存储（AndroidPaths.SaveDir 由 MainActivity 指向 FilesDir）
            return Path.Combine(GuoBiaoMahjong.Android.AndroidPaths.SaveDir, "三亚国标麻将.存档");
#else
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                string f = Path.Combine(dir, "三亚国标麻将.存档");
                if (File.Exists(f) || Directory.Exists(dir)) return f;
            }
            catch { }
            return Path.Combine(Application.LocalUserAppDataPath, "三亚国标麻将.存档");
#endif
        }

        // 兼容 v2.0 旧档名（更名前的「三亚湾麻将.存档」仍可继续游戏）
#if ANDROID
        static string LegacyPath() { return Path.Combine(GuoBiaoMahjong.Android.AndroidPaths.SaveDir, "三亚湾麻将.存档"); }
#else
        static string LegacyPath() { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "三亚湾麻将.存档"); }
#endif

        // v2.6：历史高分榜独立于对局存档持久化——新开游戏 / 更换昵称 / 打穿删档都不影响本榜单
#if ANDROID
        static string HighScorePath() { return Path.Combine(GuoBiaoMahjong.Android.AndroidPaths.SaveDir, "三亚国标麻将.高分榜"); }
#else
        static string HighScorePath()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            try { if (Directory.Exists(dir)) return Path.Combine(dir, "三亚国标麻将.高分榜"); } catch { }
            return Path.Combine(Application.LocalUserAppDataPath, "三亚国标麻将.高分榜");
        }
#endif

        // v2.7：偏好文件（与对局存档分离）：存放「忽略此版本」等全局设置，新开游戏/删档不清空
#if ANDROID
        static string PrefsPath() { return Path.Combine(GuoBiaoMahjong.Android.AndroidPaths.SaveDir, "三亚国标麻将.偏好"); }
#else
        static string PrefsPath()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            try { if (Directory.Exists(dir)) return Path.Combine(dir, "三亚国标麻将.偏好"); } catch { }
            return Path.Combine(Application.LocalUserAppDataPath, "三亚国标麻将.偏好");
        }
#endif

        /// <summary>读取被用户勾选「忽略此版本」的版本号；无记录返回 0。</summary>
        public static int LoadIgnoredVersion()
        {
            try
            {
                if (!File.Exists(PrefsPath())) return 0;
                foreach (string line in File.ReadAllLines(PrefsPath()))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && line.Substring(0, eq).Trim() == "IGNOREVER")
                    {
                        int v;
                        if (int.TryParse(line.Substring(eq + 1).Trim(), out v)) return v;
                    }
                }
            }
            catch { }
            return 0;
        }

        /// <summary>记录被忽略的版本号；传入 0 表示清除忽略记录。</summary>
        public static void SaveIgnoredVersion(int code)
        {
            try
            {
                var lines = new List<string>();
                if (File.Exists(PrefsPath()))
                    foreach (string line in File.ReadAllLines(PrefsPath()))
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0 && line.Substring(0, eq).Trim() == "IGNOREVER") continue;
                        lines.Add(line);
                    }
                lines.Add("IGNOREVER=" + code);
                File.WriteAllLines(PrefsPath(), lines, Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>把历史高分榜落盘到独立文件（与对局存档分离，删档不清空）。</summary>
        void SaveHighScores()
        {
            try
            {
                List<string> peak = new List<string>();
                foreach (KeyValuePair<string, int> kv in PeakScore) peak.Add(kv.Key + ":" + kv.Value);
                File.WriteAllText(HighScorePath(), string.Join("|", peak.ToArray()), Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>从独立高分榜文件回填历史最高积分（按昵称取较大值，不覆盖本局已有峰值）。</summary>
        void LoadHighScores()
        {
            try
            {
                if (!File.Exists(HighScorePath())) return;
                string all = File.ReadAllText(HighScorePath(), Encoding.UTF8);
                foreach (string x in all.Split('|'))
                {
                    if (x == "") continue;
                    string[] a = x.Split(':');
                    int v;
                    if (a.Length == 2 && int.TryParse(a[1], out v))
                    {
                        int old;
                        if (!PeakScore.TryGetValue(a[0], out old) || v > old) PeakScore[a[0]] = v;
                    }
                }
            }
            catch { }
        }

        public static bool HasSave()
        {
            try { return File.Exists(SavePath()) || File.Exists(LegacyPath()); }
            catch { return false; }
        }
        public static void DeleteSave()
        {
            try { File.Delete(SavePath()); } catch { }
            try { File.Delete(LegacyPath()); } catch { }
        }

        public void Save()
        {
            try
            {
                StringBuilder b = new StringBuilder();
                b.AppendLine("VER=4");
                b.AppendLine("HAND=" + HandNo);
                b.AppendLine("DEALER=" + Dealer);
                b.AppendLine("ROUND=" + RoundWind);
                b.AppendLine("WALLPTR=" + WallPtr);
                b.AppendLine("TAILPTR=" + TailPtr);
                b.AppendLine("WALL=" + Join(Wall));
                b.AppendLine("TURN=" + Turn);
                b.AppendLine("PHASE=" + (int)CurPhase);
                b.AppendLine("LASTTILE=" + LastTile);
                b.AppendLine("LASTFROM=" + LastFrom);
                b.AppendLine("GANGKAI=" + (GangKai ? 1 : 0));
                b.AppendLine("FINAL=" + (LastIsFinal ? 1 : 0));
                b.AppendLine("FIRST=" + (FirstDiscard ? 1 : 0));
                b.AppendLine("WAITD=" + (WaitDiscard ? 1 : 0));
                b.AppendLine("WAITC=" + (WaitClaim ? 1 : 0));
                b.AppendLine("DRAWNSEAT=" + DrawnSeat);
                b.AppendLine("DRAWNTILE=" + DrawnTile);
                b.AppendLine("FOCUSSEAT=" + FocusSeat);
                b.AppendLine("FOCUSTILE=" + FocusTile);
                b.AppendLine("SHOWWIN=" + ShowWinSeat);
                b.AppendLine("FOCUSRIVER=" + (focusInRiver ? 1 : 0));
                b.AppendLine("DEALSTEP=" + DealStep);
                b.AppendLine("STATUS=" + Status.Replace("\r", " ").Replace("\n", " "));
                b.AppendLine("HUNOTE=" + (HuNote ?? "").Replace("\r", " ").Replace("\n", " "));
                b.AppendLine("RESULT=" + EncResult(LastResult));
                b.AppendLine("PENDING=" + EncClaims(pendingClaims));
                b.AppendLine("OFFERS=" + EncClaims(Offers));
                b.AppendLine("PENDINGGANG=" + EncClaim(pendingGang));
                b.AppendLine("LOG=" + string.Join("~", Log.ToArray()).Replace("\r", " ").Replace("\n", " "));
                // 角色与离场记录
                List<string> left = new List<string>();
                foreach (KeyValuePair<string, int> kv in LeftAt) left.Add(kv.Key + ":" + kv.Value);
                b.AppendLine("LEFTAT=" + string.Join("|", left.ToArray()));
                // v2.1：出场/被踢记录与峰值积分（通关流程用）
                b.AppendLine("EVERPLAYED=" + string.Join("|", EverPlayed.ToArray()));
                b.AppendLine("KICKORDER=" + string.Join("|", KickOrder.ToArray()));
                b.AppendLine("KICKEDEVER=" + string.Join("|", KickedEver.ToArray()));
                List<string> peak = new List<string>();
                foreach (KeyValuePair<string, int> kv in PeakScore) peak.Add(kv.Key + ":" + kv.Value);
                b.AppendLine("PEAKSCORE=" + string.Join("|", peak.ToArray()));
                for (int i = 0; i < 4; i++)
                {
                    Player p = P[i];
                    b.AppendLine("P" + i + "NAME=" + p.Name);
                    b.AppendLine("P" + i + "HAND=" + Join(p.Hand.ToArray()));
                    b.AppendLine("P" + i + "DISC=" + Join(p.Discards.ToArray()));
                    b.AppendLine("P" + i + "MELDS=" + EncMelds(p.Melds));
                    b.AppendLine("P" + i + "PTS=" + p.Points);
                    b.AppendLine("P" + i + "HUMAN=" + (p.Human ? 1 : 0));
                    b.AppendLine("P" + i + "WIND=" + p.SeatWindInfo);
                    b.AppendLine("P" + i + "GENDER=" + p.Gender);
                    b.AppendLine("P" + i + "MILE=" + Milestone[i]);
                    b.AppendLine("P" + i + "KICK=" + (Kicked[i] ? 1 : 0));
                }
                b.AppendLine("SFX=" + (Settings.SfxOn ? 1 : 0));
                b.AppendLine("SFXVOL=" + Settings.SfxVol);
                b.AppendLine("GENDER=" + Settings.PlayerGender);   // v2.4：玩家性别 0=女 1=男
                b.AppendLine("NOFANHU=" + (Settings.NoFanHu ? 1 : 0));
                // v2.5：连胜/连败与自适应难度状态随存档继承
                b.AppendLine("LOSESTREAK=" + LoseStreak);
                b.AppendLine("WINSTREAK=" + WinStreak);
                b.AppendLine("EASYMODE=" + (EasyMode ? 1 : 0));
                b.AppendLine("NPCGUARD=" + NpcGuard);
                File.WriteAllText(SavePath(), b.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public static Game Load()
        {
            try
            {
                string path = SavePath();
                if (!File.Exists(path)) path = LegacyPath();
                if (!File.Exists(path)) return null;
                Dictionary<string, string> d = new Dictionary<string, string>();
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int k = line.IndexOf('=');
                    if (k > 0) d[line.Substring(0, k)] = line.Substring(k + 1);
                }
                if (!d.ContainsKey("VER") || (d["VER"] != "3" && d["VER"] != "4")) return null;
                Game g = new Game();
                if (d.ContainsKey("LEFTAT"))
                {
                    foreach (string x in d["LEFTAT"].Split('|'))
                    {
                        string[] a = x.Split(':');
                        if (a.Length == 2) { int h; if (int.TryParse(a[1], out h)) g.LeftAt[a[0]] = h; }
                    }
                }
                // v2.1：出场/被踢记录与峰值积分（旧 VER=3 档无此段，保持为空）
                if (d.ContainsKey("EVERPLAYED"))
                    foreach (string x in d["EVERPLAYED"].Split('|')) if (x != "") g.EverPlayed.Add(x);
                if (d.ContainsKey("KICKORDER"))
                    foreach (string x in d["KICKORDER"].Split('|')) if (x != "") g.KickOrder.Add(x);
                if (d.ContainsKey("KICKEDEVER"))
                    foreach (string x in d["KICKEDEVER"].Split('|')) if (x != "") g.KickedEver.Add(x);
                if (d.ContainsKey("PEAKSCORE"))
                {
                    foreach (string x in d["PEAKSCORE"].Split('|'))
                    {
                        string[] a = x.Split(':');
                        int v; if (a.Length == 2 && int.TryParse(a[1], out v))
                        {
                            int old; if (!g.PeakScore.TryGetValue(a[0], out old) || v > old) g.PeakScore[a[0]] = v;
                        }
                    }
                }
                g.HandNo = Int(d, "HAND", 1);
                g.Dealer = Int(d, "DEALER", 0);
                g.RoundWind = Int(d, "ROUND", 0);
                g.WallPtr = Int(d, "WALLPTR", 0);
                g.TailPtr = Int(d, "TAILPTR", 135);
                g.Wall = Nums(d, "WALL", 136);
                g.Turn = Int(d, "TURN", 0);
                g.CurPhase = (Phase)Int(d, "PHASE", 0);
                g.LastTile = Int(d, "LASTTILE", -1);
                g.LastFrom = Int(d, "LASTFROM", -1);
                g.GangKai = Int(d, "GANGKAI", 0) == 1;
                g.LastIsFinal = Int(d, "FINAL", 0) == 1;
                g.FirstDiscard = Int(d, "FIRST", 1) == 1;
                g.WaitDiscard = Int(d, "WAITD", 0) == 1;
                g.WaitClaim = Int(d, "WAITC", 0) == 1;
                g.DrawnSeat = Int(d, "DRAWNSEAT", -1);
                g.DrawnTile = Int(d, "DRAWNTILE", -1);
                g.FocusSeat = Int(d, "FOCUSSEAT", -1);
                g.FocusTile = Int(d, "FOCUSTILE", -1);
                g.ShowWinSeat = Int(d, "SHOWWIN", -1);
                g.focusInRiver = Int(d, "FOCUSRIVER", 0) == 1;
                g.DealStep = Int(d, "DEALSTEP", 52);
                g.Status = d.ContainsKey("STATUS") ? d["STATUS"] : "";
                g.HuNote = d.ContainsKey("HUNOTE") ? d["HUNOTE"] : "";
                g.LastResult = DecResult(d.ContainsKey("RESULT") ? d["RESULT"] : "");
                g.pendingClaims = DecClaims(d.ContainsKey("PENDING") ? d["PENDING"] : "");
                g.Offers = DecClaims(d.ContainsKey("OFFERS") ? d["OFFERS"] : "");
                g.pendingGang = DecClaim(d.ContainsKey("PENDINGGANG") ? d["PENDINGGANG"] : "");
                if (d.ContainsKey("LOG"))
                    foreach (string s in d["LOG"].Split('~')) if (s != "") g.Log.Add(s);
                for (int i = 0; i < 4; i++)
                {
                    Player p = g.P[i];
                    if (d.ContainsKey("P" + i + "NAME") && d["P" + i + "NAME"] != "") p.Name = d["P" + i + "NAME"];
                    p.Hand = new List<int>(Nums(d, "P" + i + "HAND", -1));
                    p.Discards = new List<int>(Nums(d, "P" + i + "DISC", -1));
                    p.Melds = DecMelds(d.ContainsKey("P" + i + "MELDS") ? d["P" + i + "MELDS"] : "");
                    p.Points = Int(d, "P" + i + "PTS", 0);
                    p.Human = Int(d, "P" + i + "HUMAN", i == 0 ? 1 : 0) == 1;
                    p.SeatWindInfo = Int(d, "P" + i + "WIND", i);
                    p.Gender = Int(d, "P" + i + "GENDER", 1);
                    g.Milestone[i] = Int(d, "P" + i + "MILE", 0);
                    g.Kicked[i] = Int(d, "P" + i + "KICK", 0) == 1;
                }
                Settings.SfxOn = Int(d, "SFX", 1) == 1;
                Settings.SfxVol = Int(d, "SFXVOL", 100);
                Settings.PlayerGender = Int(d, "GENDER", 0);   // v2.4：默认女
                Settings.NoFanHu = Int(d, "NOFANHU", 0) == 1;
                g.LoseStreak = Int(d, "LOSESTREAK", 0);
                g.WinStreak = Int(d, "WINSTREAK", 0);
                g.EasyMode = Int(d, "EASYMODE", 0) == 1;
                g.NpcGuard = Int(d, "NPCGUARD", 15);
                return g;
            }
            catch { return null; }
        }

        /// <summary>续局：按存档阶段恢复计时器与界面提示</summary>
        public void Resume()
        {
            if (LastResult != null && CurPhase == Phase.HandOver)
            {
                // v2.6b：离场/换人/打穿字幕未落盘，读档时按 Kicked 标记直接补做后续状态
                if (!Kicked[0])
                {
                    ClearPending = GameCleared;
                    if (!ClearPending)
                    {
                        for (int i = 1; i < 4; i++)
                            if (Kicked[i] && !P[i].Human) ReplaceNpc(i);
                    }
                }
                Notify();
                if (HandOver != null) HandOver(LastResult);
                return;
            }
            if (CurPhase == Phase.DealAnim) { FinishDeal(); return; }
            if (CurPhase == Phase.DiscardFocus)
            {
                tmrFocus.Stop(); tmrFocus.Interval = FocusDwell; tmrFocus.Start();
                Notify(); return;
            }
            if (CurPhase == Phase.WaitClaim)
            {
                if (ShowOffers != null && Offers != null) ShowOffers(Offers);
                Notify(); return;
            }
            if (CurPhase == Phase.WaitDiscard)
            {
                if (P[Turn].Human)
                {
                    if (ShowOffers != null && Offers != null && Offers.Count > 0) ShowOffers(Offers);
                    Notify(); return;
                }
                CurPhase = Phase.NpcWait;
                Schedule(); Notify(); return;
            }
            if (CurPhase == Phase.NpcWait) { Schedule(); Notify(); return; }
            Notify();
        }

        // ---------- 编解码工具 ----------
        static string Join(int[] a) { return string.Join(",", Array.ConvertAll(a, delegate(int x) { return x.ToString(); })); }
        static int Int(Dictionary<string, string> d, string k, int def) { return d.ContainsKey(k) ? int.Parse(d[k]) : def; }
        static int[] Nums(Dictionary<string, string> d, string k, int fixedLen)
        {
            if (!d.ContainsKey(k) || d[k] == "") return fixedLen > 0 ? new int[fixedLen] : new int[0];
            string[] ss = d[k].Split(',');
            List<int> l = new List<int>();
            foreach (string s in ss) if (s != "") l.Add(int.Parse(s));
            if (fixedLen == 136 && l.Count != 136) return new int[136];
            return l.ToArray();
        }

        static string EncMelds(List<Meld> ms)
        {
            if (ms == null) return "";
            List<string> l = new List<string>();
            foreach (Meld m in ms) l.Add(m.Type + "," + m.Tile + "," + m.From);
            return string.Join(";", l.ToArray());
        }
        static List<Meld> DecMelds(string s)
        {
            List<Meld> l = new List<Meld>();
            if (s == "") return l;
            foreach (string x in s.Split(';'))
            {
                string[] a = x.Split(',');
                if (a.Length < 3) continue;
                l.Add(Meld.Make(int.Parse(a[0]), int.Parse(a[1]), int.Parse(a[2])));
            }
            return l;
        }

        static string EncClaim(Claim c)
        {
            if (c == null) return "";
            string chi = c.ChiUse == null ? "" : string.Join(".", Array.ConvertAll(c.ChiUse.ToArray(), delegate(int x) { return x.ToString(); }));
            string fans = c.score == null ? "" : string.Join("~", c.score.Fans.ToArray());
            int total = c.score == null ? 0 : c.score.Total;
            return c.Type + "," + c.Seat + "," + c.Tile + "," + c.GangKind + "," + chi + "," + total + "," + fans + "," + (c.Caption ?? "");
        }
        static Claim DecClaim(string s)
        {
            if (s == "") return null;
            string[] a = s.Split(',');
            if (a.Length < 7) return null;
            Claim c = new Claim();
            c.Type = int.Parse(a[0]); c.Seat = int.Parse(a[1]); c.Tile = int.Parse(a[2]); c.GangKind = int.Parse(a[3]);
            if (a[4] != "") { c.ChiUse = new List<int>(); foreach (string x in a[4].Split('.')) c.ChiUse.Add(int.Parse(x)); }
            c.score = new Score(); c.score.Total = int.Parse(a[5]);
            if (a[6] != "") c.score.Fans = new List<string>(a[6].Split('~'));
            c.Caption = a.Length > 7 ? a[7] : "";
            return c;
        }
        static string EncClaims(List<Claim> l)
        {
            if (l == null) return "";
            List<string> a = new List<string>();
            foreach (Claim c in l) a.Add(EncClaim(c).Replace(";", "#"));
            return string.Join(";", a.ToArray());
        }
        static List<Claim> DecClaims(string s)
        {
            List<Claim> l = new List<Claim>();
            if (s == "") return l;
            foreach (string x in s.Split(';'))
            {
                Claim c = DecClaim(x.Replace("#", ";"));
                if (c != null) l.Add(c);
            }
            return l;
        }

        static string EncResult(HandResult r)
        {
            if (r == null) return "";
            string fans = r.score == null ? "" : string.Join("~", r.score.Fans.ToArray());
            return (r.Draw ? 1 : 0) + "," + r.Winner + "," + r.Loser + "," + (r.SelfDraw ? 1 : 0) + ","
                 + r.WinTile + "," + r.Fan + ","
                 + string.Join(".", Array.ConvertAll(r.Deltas, delegate(int x) { return x.ToString(); })) + "," + fans;
        }
        static HandResult DecResult(string s)
        {
            if (s == "") return null;
            string[] a = s.Split(',');
            if (a.Length < 7) return null;
            HandResult r = new HandResult();
            r.Draw = a[0] == "1"; r.Winner = int.Parse(a[1]); r.Loser = int.Parse(a[2]);
            r.SelfDraw = a[3] == "1"; r.WinTile = int.Parse(a[4]); r.Fan = int.Parse(a[5]);
            string[] ds = a[6].Split('.');
            for (int i = 0; i < 4 && i < ds.Length; i++) r.Deltas[i] = int.Parse(ds[i]);
            r.score = new Score(); r.score.Total = r.Fan;
            if (a.Length > 7 && a[7] != "") r.score.Fans = new List<string>(a[7].Split('~'));
            return r;
        }
    }
}
