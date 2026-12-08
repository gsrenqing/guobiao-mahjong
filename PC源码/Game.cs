﻿using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace GuoBiaoMahjong
{
    public enum Phase { DealAnim, WaitDiscard, DiscardFocus, WaitClaim, NpcWait, HandOver }

    public class Player
    {
        public int Seat;
        public string Name;
        public bool Human;
        public int Gender;             // 0=女 1=男（催促语音性别匹配用）
        public List<int> Hand = new List<int>();
        public List<Meld> Melds = new List<Meld>();
        public List<int> Discards = new List<int>();
        public int Points;
        public int SeatWindInfo;

        public bool Menqing
        {
            get { foreach (Meld m in Melds) if (!m.Concealed) return false; return true; }
        }
        public int[] ConcealedCounts()
        {
            int[] c = new int[34];
            foreach (int t in Hand) c[t]++;
            return c;
        }
        public int[] FullCounts()
        {
            int[] c = ConcealedCounts();
            foreach (Meld m in Melds) foreach (int t in m.Tiles) c[t]++;
            return c;
        }
        public void SortHand() { Hand.Sort(); }
    }

    public class Claim
    {
        public const int Hu = 0, Gang = 1, Pong = 2, Chi = 3, Rob = 4;
        public int Type;
        public int Seat;
        public int Tile;
        public int GangKind;   // 0=明杠(弃牌) 1=暗杠 2=补杠
        public List<int> ChiUse;
        public Score score;
        public string Caption;
    }

    public class HandResult
    {
        public bool Draw;
        public int Winner = -1, Loser = -1;
        public bool SelfDraw;
        public int WinTile = -1;
        public int Fan;                // 番种分（>=8）
        public int Base = 8;           // 国标底分
        public Score score;
        public int[] Deltas = new int[4];
    }

    public partial class Game
    {
        public const int BASE = 8;     // 国标底分
        public const int MIN_FAN = 8;  // 国标起胡分

        public Player[] P = new Player[4];
        public int[] Wall = new int[136];
        public int WallPtr, TailPtr = 135;
        public int Dealer, Turn, HandNo = 1, RoundWind;
        public string Status = "";
        public string HuNote = "";     // 「结构可胡但番分不足」的国标注解
        // v2.2 难度自适应：玩家连输 3 局自动进「轻松」，连赢 5 局回「标准」
        public int LoseStreak = 0, WinStreak = 0;
        public bool EasyMode = false;
        public int NpcGuard = 15;      // NPC 残局安全牌权重（标准 15 / 轻松 6；玩家席固定 15）
        public double NoiseTh = 0.55;  // NPC 弃牌噪声阈值（0~1，越小随机越强；玩家席不启用）
        public List<string> Log = new List<string>();
        public int NpcDelay = 480;
        public int FocusDwell = 350;   // v2.5：中央弃牌停留 0.35 秒（+50ms 对齐 2× 变速语音）
        public int DealInterval = 42;   // 发牌动画步进毫秒

        public int LastTile = -1, LastFrom = -1;
        public bool GangKai, LastIsFinal, FirstDiscard;
        public bool WaitDiscard, WaitClaim;
        public List<Claim> Offers;
        public Phase CurPhase = Phase.DealAnim;

        // 界面表现状态
        public int DrawnSeat = -1, DrawnTile = -1;    // 刚摸入、需放大显示
        public int FocusSeat = -1, FocusTile = -1;    // 停留于桌面中央的弃牌
        public int ShowWinSeat = -1;                  // v2.3：胡牌结算时亮手牌的胡家（-1 不亮）
        public int DealStep;                          // 发牌动画进度
        public HandResult LastResult;
        public List<int> HumanWaits = new List<int>(); // 玩家听牌提示
        public int HumanWaitsTile = -1;                // 听牌时建议打出的牌（-1=未听牌不显示）

        // ===== 角色 / 积分 / 踢出局（v2.0） =====
        public class Announce { public string Text; public bool Celebrate; public int Seat = -1; }
        public List<Announce> Banners = new List<Announce>();   // 本局待播放的字幕事件（结算前依次播）
        public bool[] Kicked = new bool[4];                     // 本局已触发踢出事件的座位
        public int[] Milestone = new int[4];                    // 已庆祝的 300 分段数
        public Dictionary<string, int> LeftAt = new Dictionary<string, int>();  // NPC 离场时的局数（离场不足 3 局不重回）
        public List<string> EverPlayed = new List<string>();     // v2.1：已出场过的 NPC（每个 NPC 随机出场一次）
        public List<string> KickOrder = new List<string>();      // v2.1：NPC 被踢的先后顺序（出场池耗尽后按此 FIFO 重复）
        public List<string> KickedEver = new List<string>();     // v2.1：被踢过的 NPC 去重名单（全部踢满 = 打穿）
        public Dictionary<string, int> PeakScore = new Dictionary<string, int>();  // v2.1：历史最高积分（通关排行榜）
        public bool ClearPending = false;                        // v2.1：本局结算触发打穿（字幕播完进入通关流程）

        /// <summary>NPC 角色池：名字 + 性别（出厂随机顺序，离场不足 3 局不重回）</summary>
        public static readonly string[][] NpcPool = {
            new string[] { "海棠潘金莲", "女" },
            new string[] { "吉阳鲁智深", "男" },
            new string[] { "天涯孙二娘", "女" },
            new string[] { "崖州公孙胜", "男" },
            new string[] { "月川桥武松", "男" },
            new string[] { "林旺扈三娘", "女" },
            new string[] { "港门村林冲", "男" },
            new string[] { "海坡潘巧云", "女" },
            new string[] { "新风街宋江",   "男" },
            new string[] { "田独李师师",   "女" },
            new string[] { "金鸡岭关胜",   "男" },
            new string[] { "凤凰岛柴进",   "男" },
            new string[] { "三亚湾李逵",   "男" },
            new string[] { "亚龙湾杨志",   "男" },
            new string[] { "西岛李瓶儿",   "女" },
            new string[] { "鹿回头吴用",   "男" }
        };

        /// <summary>给一个空位换上新 NPC：优先从未出场者随机选；全部出场过后按被踢顺序 FIFO 重复出场</summary>
        public string PickNpc(Player seat)
        {
            List<string[]> fresh = new List<string[]>(), free = new List<string[]>(), backup = new List<string[]>();
            foreach (string[] n in NpcPool)
            {
                if (P[0].Name == n[0] || P[1].Name == n[0] || P[2].Name == n[0] || P[3].Name == n[0]) continue;
                int left;
                bool recent = LeftAt.TryGetValue(n[0], out left) && HandNo - left < 3;
                if (!EverPlayed.Contains(n[0])) fresh.Add(n);          // 从未出场的新面孔随机出场一次
                else if (!recent) free.Add(n);
                else backup.Add(n);
            }
            if (fresh.Count > 0) return fresh[rng.Next(fresh.Count)][0];
            // 出场池耗尽：按被踢顺序 FIFO 重复出场（最早被踢者最先回来）
            foreach (string name in KickOrder)
            {
                if (P[0].Name == name || P[1].Name == name || P[2].Name == name || P[3].Name == name) continue;
                int left;
                if (LeftAt.TryGetValue(name, out left) && HandNo - left < 3) continue;
                return name;
            }
            List<string[]> pool = free.Count > 0 ? free : backup;
            int idx = (pool.Count > 0) ? rng.Next(pool.Count) : 0;
            return pool.Count > 0 ? pool[idx][0] : NpcPool[0][0];
        }

        /// <summary>把某 NPC 座位换上新角色（积分 100 分重新起算）</summary>
        public void ReplaceNpc(int seat)
        {
            Player p = P[seat];
            LeftAt[p.Name] = HandNo;
            string newName = PickNpc(p);
            foreach (string[] n in NpcPool) if (n[0] == newName) p.Gender = n[1] == "男" ? 1 : 0;
            p.Name = newName;
            if (!EverPlayed.Contains(newName)) EverPlayed.Add(newName);
            p.Points = 100;
            Milestone[seat] = 0;
            Kicked[seat] = false;
            LogAdd("—— " + newName + " 上桌补位");
            Status = newName + " 上桌补位";
        }

        /// <summary>v2.1：全部 NPC 均被踢过至少一次 = 打穿</summary>
        public bool GameCleared { get { return KickedEver.Count >= NpcPool.Length; } }

        // 待处理的响应（弃牌停留期间计算一次，玩家与 NPC 共用）
        List<Claim> pendingClaims = new List<Claim>();
        Claim pendingGang;         // 抢杠未决时暂存的补杠
        bool focusInRiver;         // 停留的牌是否已归入牌河

        public Action Changed;                 // 状态变化：重绘 + 自动存盘
        public Action<List<Claim>> ShowOffers;
        public Action HideOffers;
        public Action<HandResult> HandOver;
        public Action<string> Sfx;             // 音效名
        public Action<int, string> Voice;      // v2.4b：动作语音（座位 + 吃/碰/杠/胡了/自摸），性别按发声者定

        Timer tmrNpc, tmrDeal, tmrFocus;
        Random rng = new Random();
        int turnsThisHand;

        public Game()
        {
            tmrNpc = new Timer(); tmrNpc.Tick += delegate(object s, EventArgs e) { if (Paused) return; tmrNpc.Stop(); NpcTurn(); };
            tmrDeal = new Timer(); tmrDeal.Tick += delegate(object s, EventArgs e) { if (Paused) return; DealTick(s, e); };
            tmrFocus = new Timer(); tmrFocus.Tick += delegate(object s, EventArgs e) { if (Paused) return; tmrFocus.Stop(); ContinueAfterFocus(); };
            for (int i = 0; i < 4; i++)
            {
                P[i] = new Player();
                P[i].Seat = i;
                P[i].Human = i == 0;
            }
            P[0].Name = "你"; P[1].Name = "下家"; P[2].Name = "对家"; P[3].Name = "上家";
            LoadHighScores();   // v2.6：载入独立持久化的历史高分榜（新开游戏 / 改昵称不清空）
        }

        public bool AllNpc { get { return !P[0].Human; } }
        public bool AutoSave = true;
        public bool Paused;              // 最小化时自动暂停（计时器回调直接空转）

        public void Notify()
        {
            if (AutoSave) Save();   // 每一步操作自动存盘
            if (Changed != null) Changed();
        }

        void LogAdd(string s) { Log.Add(s); if (Log.Count > 40) Log.RemoveAt(0); }

        public void StartNewGame()
        {
            foreach (Player p in P) { p.Points = 100; p.Gender = 1; }
            Milestone = new int[4];
            Kicked = new bool[4];
            Banners.Clear();
            LeftAt.Clear();
            // NPC 随机入座
            List<int> pool = new List<int>();
            for (int i = 0; i < NpcPool.Length; i++) pool.Add(i);
            for (int i = pool.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = pool[i]; pool[i] = pool[j]; pool[j] = t; }
            for (int s = 1; s <= 3; s++)
            {
                string[] n = NpcPool[pool[s - 1]];
                P[s].Name = n[0];
                P[s].Gender = n[1] == "男" ? 1 : 0;
                if (!EverPlayed.Contains(n[0])) EverPlayed.Add(n[0]);   // 开局三名也计为已出场
            }
            HandNo = 1; Dealer = 0; RoundWind = 0;
            LastResult = null;
            NewHand();
        }

        // ===== 开新局：洗牌 + 发牌动画 =====
        public void NewHand()
        {
            tmrNpc.Stop(); tmrFocus.Stop();
            WallPtr = 0; TailPtr = 135;
            int[] all = new int[136];
            int k = 0;
            for (int i = 0; i < 34; i++) for (int j = 0; j < 4; j++) all[k++] = i;
            for (int i = all.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                int t = all[i]; all[i] = all[j]; all[j] = t;
            }
            Wall = all;
            foreach (Player p in P) { p.Hand.Clear(); p.Melds.Clear(); p.Discards.Clear(); }
            for (int i = 0; i < 4; i++) P[i].SeatWindInfo = (i + 4 - Dealer) % 4;

            // 逻辑上一次性发完，动画只控制显示张数
            for (int r = 0; r < 13; r++)
                for (int i = 0; i < 4; i++)
                    P[(Dealer + i) % 4].Hand.Add(Wall[WallPtr++]);
            foreach (Player p in P) p.SortHand();
            P[Dealer].Hand.Add(Wall[WallPtr++]);  // 庄家第 14 张
            WallPtr--;                            // 该张由 BeginTurn 补摸，保证动画一致

            LastTile = -1; LastFrom = -1;
            GangKai = false; LastIsFinal = false; FirstDiscard = true;
            WaitDiscard = false; WaitClaim = false; Offers = null;
            pendingClaims.Clear(); pendingGang = null;
            DrawnSeat = -1; DrawnTile = -1; FocusSeat = -1; FocusTile = -1;
            focusInRiver = false; LastResult = null; ShowWinSeat = -1;
            turnsThisHand = 0;
            Turn = Dealer;
            DealStep = 0;
            CurPhase = Phase.DealAnim;
            HumanWaits.Clear();

            LogAdd("—— 第 " + HandNo + " 局开始，庄家：" + P[Dealer].Name);
            Status = "洗牌、发牌…";
            if (Sfx != null) Sfx("shuffle");
            tmrDeal.Interval = DealInterval;
            tmrDeal.Start();
            Notify();
        }

        void DealTick(object sender, EventArgs e)
        {
            DealStep += 4;
            if ((DealStep / 4) % 3 == 0 && Sfx != null) Sfx("deal");
            if (DealStep < 52) { Notify(); return; }
            tmrDeal.Stop();
            FinishDeal();
        }

        public void FinishDeal()
        {
            if (CurPhase != Phase.DealAnim) return;
            DealStep = 52;
            P[Dealer].Hand.RemoveAt(P[Dealer].Hand.Count - 1);
            BeginTurn();
        }

        // ===== 摸牌 / 回合开始 =====
        public void BeginTurn()
        {
            if (WallPtr > TailPtr) { FinishHand(-1, -1, -1, false, null, false); return; }
            int t = Wall[WallPtr++];
            P[Turn].Hand.Add(t);
            P[Turn].SortHand();
            DrawnSeat = Turn; DrawnTile = t;
            LastIsFinal = (WallPtr > TailPtr);
            bool gk = GangKai;
            GangKai = false;

            Claim zt = TryHu(P[Turn], -1, true, FirstDiscard && Turn == Dealer, gk, LastIsFinal);
            if (zt != null)
            {
                if (P[Turn].Human)
                {
                    CurPhase = Phase.WaitDiscard; WaitDiscard = true;
                    Offers = SelfTurnOffers(P[Turn], zt);
                    Status = "可自摸胡牌！请点击「胡牌」或选择一张牌打出";
                    if (ShowOffers != null) ShowOffers(Offers);
                    Notify(); return;
                }
                if (Voice != null) Voice(Turn, "自摸");   // v2.4b：自摸播「自摸」语音
                FinishHand(Turn, -1, t, true, zt.score, false); return;
            }

            // 自摸：结构已胡但番分不足 → 给出国标注解（勾选「胡牌不计番数」时不提示）
            HuNote = "";
            if (P[Turn].Human && !Settings.NoFanHu)
            {
                Score sc = EvalHu(P[Turn], -1, true, FirstDiscard && Turn == Dealer, gk, LastIsFinal);
                if (sc != null && sc.Total < MIN_FAN) HuNote = RulesInfo.HuNote(sc.Total, sc.Fans);
            }

            if (P[Turn].Human)
            {
                CurPhase = Phase.WaitDiscard; WaitDiscard = true;
                Offers = SelfTurnOffers(P[Turn], null);
                UpdateHumanWaits();
                if (Offers.Count > 0 && ShowOffers != null) ShowOffers(Offers);
                Status = "请点击一张牌打出";   // v2.2测试版：不再引导「差番提示」，右栏只显示下叫统计
                Notify();
            }
            else
            {
                CurPhase = Phase.NpcWait;
                Notify();
                Schedule();
            }
        }

        void Schedule()
        {
            tmrNpc.Stop();
            tmrNpc.Interval = NpcDelay;
            tmrNpc.Start();
        }

        /// <summary>返回主菜单时暂停所有内部计时器（状态已自动存盘）</summary>
        public void Pause()
        {
            tmrNpc.Stop(); tmrDeal.Stop(); tmrFocus.Stop();
        }

        void NpcTurn()
        {
            turnsThisHand++;
            if (turnsThisHand > 400) { FinishHand(-1, -1, -1, false, null, false); return; }
            if (CurPhase != Phase.NpcWait || P[Turn].Human) return;
            Player p = P[Turn];
            List<Claim> gangs = GangOffers(p);
            if (gangs.Count > 0 && WallPtr <= TailPtr) { DoGang(gangs[0]); return; }
            DoDiscard(Turn, ChooseDiscard(p));
        }

        // ===== 出牌：先停留在桌面中央 =====
        public void DoDiscard(int seat, int tile)
        {
            if (tile < 0 || !P[seat].Hand.Contains(tile)) return;
            Player p = P[seat];
            p.Hand.Remove(tile);
            p.SortHand();
            LastTile = tile; LastFrom = seat;
            FirstDiscard = false;
            WaitDiscard = false; WaitClaim = false;
            DrawnSeat = -1; DrawnTile = -1;
            Offers = null;
            if (HideOffers != null) HideOffers();

            FocusSeat = seat; FocusTile = tile;
            focusInRiver = false;
            pendingClaims = CollectClaims(seat, tile);
            CurPhase = Phase.DiscardFocus;
            LogAdd(p.Name + " 打出 " + T.Name(tile));
            Status = p.Name + " 打出 " + T.Name(tile);
            if (seat == 0) UpdateHumanWaits();   // 出牌后立即刷新听牌提示，不再等下次摸牌
            if (Sfx != null) Sfx("discard");

            // 有玩家可操作 → 中央保持大牌并弹出按钮；否则停留 1.5 秒后自动归位
            List<Claim> human = new List<Claim>();
            foreach (Claim c in pendingClaims) if (P[c.Seat].Human) human.Add(c);
            if (human.Count > 0)
            {
                Offers = human;
                CurPhase = Phase.WaitClaim; WaitClaim = true;
                Status = p.Name + " 打出 " + T.Name(tile) + "，是否响应？";
                if (ShowOffers != null) ShowOffers(Offers);
                Notify(); return;
            }
            tmrFocus.Stop(); tmrFocus.Interval = FocusDwell; tmrFocus.Start();
            Notify();
        }

        /// <summary>中央大牌停留结束（UI 或计时器调用）</summary>
        public void ContinueAfterFocus()
        {
            tmrFocus.Stop();
            if (CurPhase != Phase.DiscardFocus && CurPhase != Phase.WaitClaim) return;
            Claim act = PickNpcClaim();
            if (act != null) { DoClaim(act); return; }
            ClearFocus(true);   // 无人响应：大牌缩放归入该家牌河
            NextTurn();
        }

        public void NextTurn()
        {
            Turn = (LastFrom + 1) % 4;
            LastTile = -1; LastFrom = -1;
            BeginTurn();
        }

        public void PassClaim()
        {
            if (CurPhase == Phase.WaitClaim)
            {
                WaitClaim = false;
                Offers = null;
                if (HideOffers != null) HideOffers();
                if (pendingGang != null) { ResumePendingGang(); return; }
                CurPhase = Phase.DiscardFocus;
                ContinueAfterFocus();
                return;
            }
            // 自己回合的胡/杠提示：关闭提示，继续出牌
            Offers = null;
            if (HideOffers != null) HideOffers();
            Notify();
        }

        string WaitsText()
        {
            string s = "";
            for (int i = 0; i < HumanWaits.Count && i < 8; i++) s += (s == "" ? "" : "、") + T.Name(HumanWaits[i]);
            if (HumanWaits.Count > 8) s += "…";
            return s;
        }

        // 听牌计算：摸牌后（14 张）与出牌后（13 张）统一按「打出 t 后听 ws」遍历，
        // 取进张最多的一组；未听牌时 HumanWaitsTile = -1（不显示提示）
        void UpdateHumanWaits()
        {
            HumanWaits.Clear(); HumanWaitsTile = -1;
            Player p = P[0];
            int need = Core.HandSize(p.Melds.Count);
            if (p.Hand.Count != need && p.Hand.Count != need + 1) return;
            int[] c = p.ConcealedCounts();
            int best = 0;
            List<int> tried = new List<int>();
            foreach (int t in p.Hand)
            {
                if (tried.Contains(t)) continue;
                tried.Add(t);
                int[] c13 = new int[34]; Array.Copy(c, c13, 34);
                c13[t]--;
                List<int> ws = Core.Waits(c13, p.Melds.Count);
                if (ws.Count > best) { best = ws.Count; HumanWaitsTile = t; HumanWaits = ws; }
            }
        }

        public static int CountIn(List<int> l, int t) { int n = 0; foreach (int x in l) if (x == t) n++; return n; }
    }
}
