using System;
using System.Collections.Generic;

namespace GuoBiaoMahjong
{
    public class ReadyInfo
    {
        public bool Ready;
        public int Fan;                                  // 代表听牌张的牌面统计番数（不含自摸/平胡附加番）
        public List<string> Fans = new List<string>();   // 番种明细（自带分值，如「清一色 24分」）
        public List<int> Waits = new List<int>();        // 听牌张（听牌态 13-3*副露数 张时）
    }

    public partial class Game
    {
        ReadyInfo _readyCache;
        string _readySig = "\0";

        // ===== v2.2测试版：下叫状态检测与番数统计 =====
        // 「下叫」按玩家定义：这手牌再进一张正确牌即可胡，是持续状态、不看牌局阶段。
        //   暗牌 13-3m 张 → 直接找听牌张；
        //   暗牌 14-3m 张（摸牌待出 / 别人打出听牌张等待响应）→ 逐张试打，
        //     只要存在「打后仍听牌」的打法就仍算下叫；打出破坏下叫的牌则统计自然关闭。
        // 统计只按完型牌面的结构番，剔除自摸/平胡及胡牌张相关附加番。
        public ReadyInfo ReadyStat(Player p)
        {
            string sig = p.Seat + "|" + RoundWind + "|" + p.SeatWindInfo + "|" + string.Join(",", p.Hand);
            foreach (Meld m in p.Melds) sig += "|" + m.Type + ":" + m.Tile;
            if (_readyCache != null && _readySig == sig) return _readyCache;

            ReadyInfo r = new ReadyInfo();
            try
            {
                int[] cc = p.ConcealedCounts();
                int total = 0; for (int i = 0; i < 34; i++) total += cc[i];
                int melds = p.Melds.Count;
                int need = 14 - 3 * melds;        // 胡牌态暗牌数（与 Core.IsWin 同源不变量）
                int[] full13 = p.FullCounts();    // 全牌（手牌+副露），番种判定用
                if (total == need - 1)
                {
                    for (int t = 0; t < 34; t++)
                    {
                        if (cc[t] >= 4) continue;
                        cc[t]++; full13[t]++;
                        if (CanWin(cc, melds)) { r.Ready = true; r.Waits.Add(t); }
                        cc[t]--; full13[t]--;
                    }
                    if (r.Ready) PickBest(r, p, cc, melds, r.Waits, full13);
                }
                else if (total == need)
                {
                    List<int> tried = new List<int>();
                    foreach (int t in p.Hand)
                    {
                        if (tried.Contains(t)) continue;
                        tried.Add(t);
                        cc[t]--; full13[t]--;      // 试着打出这张，回到 13-3m 牌面
                        List<int> ws = new List<int>();
                        for (int u = 0; u < 34; u++)
                        {
                            if (cc[u] >= 4) continue;
                            cc[u]++;
                            if (CanWin(cc, melds)) ws.Add(u);
                            cc[u]--;
                        }
                        if (ws.Count > 0)
                        {
                            r.Ready = true;
                            foreach (int u in ws) if (!r.Waits.Contains(u)) r.Waits.Add(u);
                            PickBest(r, p, cc, melds, ws, full13);
                        }
                        cc[t]++; full13[t]++;
                    }
                }
            }
            catch { }
            _readyCache = r; _readySig = sig;
            return r;
        }

        bool CanWin(int[] cc, int melds)
        {
            return Core.WinDecomps(cc, melds).Count > 0 ||
                   (melds == 0 && (Core.IsSevenPairs(cc) || Core.IsThirteenOrphans(cc)));
        }

        // 与「后续自摸或平胡」相关的番种：统计时剔除，只留牌面结构番
        static bool IsMethodFan(string name)
        {
            switch (name)
            {
                case "自摸": case "不求人": case "门前清": case "全求人":
                case "单钓将": case "边张": case "坎张":
                case "杠上开花": case "抢杠胡": case "妙手回春": case "海底捞月":
                case "胡绝张": case "天胡":
                    return true;
                default: return false;
            }
        }

        // 在听牌张里取牌面番数最高的一组作为代表；full13 为「打掉多余牌后的 13 张全牌」
        void PickBest(ReadyInfo r, Player p, int[] cc13, int melds, List<int> waits, int[] full13)
        {
            foreach (int t in waits)
            {
                cc13[t]++; full13[t]++;
                List<Dec> ds = Core.WinDecomps(cc13, melds);
                bool special = ds.Count == 0 && melds == 0 && (Core.IsSevenPairs(cc13) || Core.IsThirteenOrphans(cc13));
                if (ds.Count > 0 || special)
                {
                    WinInfo w = new WinInfo();
                    // Menqing 是牌面属性（九莲宝灯/连七对/七对判定依赖它），保留真实值；
                    // SelfDraw=true 仅用于避免 EvalOne 误加「全求人 6分」，方式番随后统一剔除
                    w.SelfDraw = true; w.Menqing = p.Menqing;
                    w.SeatWind = p.SeatWindInfo; w.RoundWind = RoundWind;
                    Score sc;
                    if (special)
                    {
                        sc = Fans.Eval(new List<Dec>(), p.Melds, full13, w, true);
                        if (Core.IsThirteenOrphans(cc13)) { sc.Total += 88; sc.Fans.Insert(0, "十三幺 88分"); }
                        else { sc.Total += 24; sc.Fans.Insert(0, "七对 24分"); }
                    }
                    else sc = Fans.Eval(ds, p.Melds, full13, w);
                    for (int k = sc.Fans.Count - 1; k >= 0; k--)
                    {
                        string item = sc.Fans[k];
                        int sp = item.LastIndexOf(' ');
                        if (sp <= 0) continue;
                        if (!IsMethodFan(item.Substring(0, sp))) continue;
                        int v = 0;
                        int.TryParse(item.Substring(sp + 1).Replace("分", ""), out v);
                        sc.Total -= v; sc.Fans.RemoveAt(k);
                    }
                    if (sc.Fans.Count == 0) { sc.Fans.Add("无番胡 8分"); sc.Total = Math.Max(sc.Total, 8); }
                    if (sc.Total > r.Fan) { r.Fan = sc.Total; r.Fans = sc.Fans; }
                }
                cc13[t]--; full13[t]--;
            }
        }

        // ===== 胡牌判定（严格：牌数不变量 + 精确特殊牌型 + 8 分起胡） =====
        // tile=-1 为自摸（第14张已在手中）；否则为点炮/抢杠牌
        Score EvalHu(Player p, int tile, bool selfDraw, bool tianhu, bool gangKai, bool finalTile)
        {
            int[] cc = p.ConcealedCounts();
            if (!selfDraw && tile >= 0) cc[tile]++;
            int total = 0;
            for (int i = 0; i < 34; i++) total += cc[i];
            // 硬不变量：14 - 3*副露组数。牌数不对绝不误判为胡牌
            if (total != 14 - 3 * p.Melds.Count) return null;

            bool special = p.Melds.Count == 0 && (Core.IsSevenPairs(cc) || Core.IsThirteenOrphans(cc));
            // 胡牌结构以精确分解 WinDecomps 为准；不再用向听数做前置否决
            // （向听数是近似剪枝，副露满面子时可能误判，曾导致碰碰胡无法胡牌）
            List<Dec> ds = Core.WinDecomps(cc, p.Melds.Count);
            if (ds.Count == 0 && !special) return null;
            // v2.6 防御性双检：结构分解与特殊牌型以 Core.IsWin 为准，任一通道都不得放过非法牌型
            if (!Core.IsWin(cc, p.Melds.Count)) return null;

            WinInfo w = BuildWin(p, tile, selfDraw);
            w.TianHu = tianhu;
            if (gangKai) w.GangKai = true;
            if (finalTile) w.LastTile = true;
            int vis = CountAllVisible(tile) + (!selfDraw && tile >= 0 ? 1 : 0);
            if (vis >= 4) w.JueZhang = true;

            int[] full = p.FullCounts();
            if (!selfDraw && tile >= 0) full[tile]++;

            Score sc;
            if (ds.Count == 0)
            {
                sc = Fans.Eval(new List<Dec>(), p.Melds, full, w, true);
                if (Core.IsThirteenOrphans(cc)) { sc.Total += 88; sc.Fans.Insert(0, "十三幺 88分"); }
                else
                {
                    sc.Total += 24; sc.Fans.Insert(0, "七对 24分");
                    for (int i = 0; i < 34; i++)
                        if (cc[i] == 4) { sc.Total += 2; sc.Fans.Insert(1, "四归一 2分"); }
                }
            }
            else sc = Fans.Eval(ds, p.Melds, full, w);

            return sc;
        }

        // 国标 8 番起胡。v2.2测试版：NPC 永远严格 8 番；玩家受「胡牌不计番数」设置控制——
        // 勾选时结构成牌即可胡；取消勾选时番分不足不给胡牌/自摸选项（右侧仅显示下叫统计番数，无差番提示）
        Claim TryHu(Player p, int tile, bool selfDraw, bool tianhu, bool gangKai, bool finalTile)
        {
            Score sc = EvalHu(p, tile, selfDraw, tianhu, gangKai, finalTile);
            if (sc == null || (sc.Total < MIN_FAN && !tianhu && (!p.Human || !Settings.NoFanHu))) return null;
            Claim c = new Claim();
            c.Type = Claim.Hu; c.Seat = p.Seat; c.Tile = tile; c.score = sc; c.Caption = "胡牌";
            return c;
        }

        // 抢杠专用：牌不在手中，临时加入
        Score TryHuCounts(Player q, int tile, bool robKong)
        {
            int[] cc = q.ConcealedCounts(); cc[tile]++;
            int total = 0; for (int i = 0; i < 34; i++) total += cc[i];
            if (total != 14 - 3 * q.Melds.Count) return null;
            List<Dec> ds = Core.WinDecomps(cc, q.Melds.Count);
            bool special = q.Melds.Count == 0 && (Core.IsSevenPairs(cc) || Core.IsThirteenOrphans(cc));
            if (ds.Count == 0 && !special) return null;
            if (!Core.IsWin(cc, q.Melds.Count)) return null;
            WinInfo w = BuildWin(q, tile, false);
            w.QiangGang = robKong;
            int[] full = q.FullCounts(); full[tile]++;
            if (ds.Count == 0)
            {
                Score sc = Fans.Eval(new List<Dec>(), q.Melds, full, w, true);
                if (Core.IsThirteenOrphans(cc)) { sc.Total += 88; sc.Fans.Insert(0, "十三幺 88分"); }
                else
                {
                    sc.Total += 24; sc.Fans.Insert(0, "七对 24分");
                    for (int i = 0; i < 34; i++)
                        if (cc[i] == 4) { sc.Total += 2; sc.Fans.Insert(1, "四归一 2分"); }
                }
                return sc;
            }
            return Fans.Eval(ds, q.Melds, full, w);
        }

        WinInfo BuildWin(Player p, int tile, bool selfDraw)
        {
            WinInfo w = new WinInfo();
            w.SelfDraw = selfDraw;
            w.Menqing = p.Menqing;
            w.SeatWind = p.SeatWindInfo;
            w.RoundWind = RoundWind;
            if (selfDraw)
            {
                // 优先用实际摸入的牌判断听牌型，避免遍历手牌把「成刻」误判成「单钓将」
                int drawn = (DrawnSeat == p.Seat && DrawnTile >= 0) ? DrawnTile : -1;
                if (drawn >= 0)
                {
                    int[] c13 = p.ConcealedCounts(); c13[drawn]--;
                    List<int> ws = Core.Waits(c13, p.Melds.Count);
                    if (ws.Count == 1 && ws[0] == drawn) SetWait(w, drawn, c13, p.Melds.Count);
                }
                else
                {
                    List<int> tried = new List<int>();
                    foreach (int t in p.Hand)
                    {
                        if (tried.Contains(t)) continue;
                        tried.Add(t);
                        int[] c13 = p.ConcealedCounts(); c13[t]--;
                        List<int> ws = Core.Waits(c13, p.Melds.Count);
                        if (ws.Count == 1 && ws[0] == t) { SetWait(w, t, c13, p.Melds.Count); break; }
                    }
                }
            }
            else
            {
                int[] c13 = p.ConcealedCounts();
                List<int> ws = Core.Waits(c13, p.Melds.Count);
                if (ws.Count == 1) SetWait(w, ws[0], c13, p.Melds.Count);
            }
            return w;
        }

        void SetWait(WinInfo w, int t, int[] c13, int meldCount)
        {
            foreach (Dec d in Core.WinDecomps(AddOne(c13, t), meldCount))
                if (d.Pair == t) { w.PairWait = true; return; }
            bool edgeL = t < 27 && t % 9 == 2 && c13[t - 1] > 0 && c13[t - 2] > 0;
            bool edgeR = t < 27 && t % 9 == 6 && c13[t + 1] > 0 && c13[t + 2] > 0;
            bool mid = t < 27 && t % 9 >= 1 && t % 9 <= 7 && c13[t - 1] > 0 && c13[t + 1] > 0;
            if (edgeL || edgeR) w.EdgeWait = true;
            else if (mid) w.MiddleWait = true;
        }

        int[] AddOne(int[] c, int t) { int[] r = new int[34]; Array.Copy(c, r, 34); r[t]++; return r; }

        int CountAllVisible(int t)
        {
            if (t < 0) return 0;
            int n = 0;
            foreach (Player p in P)
            {
                n += CountIn(p.Hand, t) + CountIn(p.Discards, t);
                foreach (Meld m in p.Melds) foreach (int x in m.Tiles) if (x == t) n++;
            }
            return n;
        }

        // ===== 杠候选（仅自己回合已摸牌时） =====
        List<Claim> GangOffers(Player p)
        {
            List<Claim> l = new List<Claim>();
            foreach (Meld m in p.Melds)
                if (m.Type == Meld.Pong && CountIn(p.Hand, m.Tile) >= 1)
                {
                    Claim c = new Claim(); c.Type = Claim.Gang; c.Seat = p.Seat; c.Tile = m.Tile; c.GangKind = 2;
                    l.Insert(0, c);
                }
            int[] cnt = p.ConcealedCounts();
            for (int t = 0; t < 34; t++)
                if (cnt[t] == 4)
                {
                    Claim g = new Claim(); g.Type = Claim.Gang; g.Seat = p.Seat; g.Tile = t; g.GangKind = 1;
                    l.Add(g);
                }
            return l;
        }

        // ===== 吃候选（仅下家，三张必须同花色且连续） =====
        List<Claim> ChiOffers(Player p, int tile)
        {
            List<Claim> l = new List<Claim>();
            if (tile < 0 || tile >= 27) return l;
            int s = tile / 9;
            int[][] combos = new int[3][];
            combos[0] = new int[] { tile - 2, tile - 1 };
            combos[1] = new int[] { tile - 1, tile + 1 };
            combos[2] = new int[] { tile + 1, tile + 2 };
            foreach (int[] cb in combos)
            {
                bool ok = true;
                foreach (int x in cb)
                {
                    if (x < s * 9 || x > s * 9 + 8 || CountIn(p.Hand, x) == 0) { ok = false; break; }
                }
                if (!ok) continue;
                Claim c = new Claim(); c.Type = Claim.Chi; c.Seat = p.Seat; c.Tile = tile;
                c.ChiUse = new List<int>(); c.ChiUse.Add(cb[0]); c.ChiUse.Add(cb[1]);
                l.Add(c);
            }
            return l;
        }

        Claim BestChi(Player p, List<Claim> chis)
        {
            Claim best = chis[0]; int bestU = -1;
            foreach (Claim c in chis)
            {
                int[] cc = p.ConcealedCounts();
                int sh = Core.Shanten(cc, p.Melds.Count);
                foreach (int t in c.ChiUse) cc[t]--;
                int u = 0;
                for (int x = 0; x < 34; x++)
                {
                    if (cc[x] >= 4) continue;
                    cc[x]++;
                    if (Core.Shanten(cc, p.Melds.Count + 1) < sh) u += 4 - cc[x];
                    cc[x]--;
                }
                if (u > bestU) { bestU = u; best = c; }
            }
            return best;
        }

        bool WouldChiImprove(Player p, Claim c)
        {
            int[] cc = p.ConcealedCounts();
            int before = Core.Shanten(cc, p.Melds.Count);
            foreach (int t in c.ChiUse) cc[t]--;
            return Core.Shanten(cc, p.Melds.Count + 1) < before;
        }

        // ===== NPC 出牌：两遍式（先向听数，再对最优候选算进张与安全度） =====
        int ChooseDiscard(Player p)
        {
            if (p.Hand.Count == 0) return -1;
            int melds = p.Melds.Count;
            int[] c = p.ConcealedCounts();
            int wallLeft = TailPtr - WallPtr;
            List<int> seen = new List<int>(), cands = new List<int>(), shList = new List<int>();
            int bestSh = 99;
            foreach (int t in p.Hand)
            {
                if (seen.Contains(t)) continue;
                seen.Add(t);
                c[t]--;
                int sh = Core.Shanten(c, melds);
                c[t]++;
                cands.Add(t); shList.Add(sh);
                if (sh < bestSh) bestSh = sh;
            }
            double bestV = -1e18; int bestT = p.Hand[0];
            double[] vals = new double[cands.Count];
            for (int idx = 0; idx < cands.Count; idx++)
            {
                int t = cands[idx];
                if (shList[idx] > bestSh) continue;
                c[t]--;
                double v = (10 - shList[idx]) * 1000;
                int uke = 0;
                for (int x = 0; x < 34; x++)
                {
                    if (c[x] >= 4) continue;
                    c[x]++;
                    if (Core.Shanten(c, melds) < shList[idx]) uke += 4 - c[x];
                    c[x]--;
                }
                v += uke * 30;
                int vis = 0;
                foreach (Player q in P)
                {
                    if (q.Seat == p.Seat) continue;
                    vis += CountIn(q.Discards, t);
                    foreach (Meld m in q.Melds) foreach (int x in m.Tiles) if (x == t) vis++;
                }
                // v2.2：玩家席固定标准防守 15（真人手动出牌不走此逻辑，AI 代打/统计口径保持玩家强度）；NPC 随难度 NpcGuard
                int guard = p.Seat == 0 && !Kicked[0] ? 15 : NpcGuard;
                v += Math.Min(vis, 4) * (wallLeft < 40 ? guard : 4);
                if (vis >= 3) v += 60;
                if (t >= 27 && c[t] == 0) v += 30;
                c[t]++;
                vals[idx] = v;
                if (v > bestV) { bestV = v; bestT = t; }
            }
            // v2.2：NPC 弃牌在接近最优的候选里随机挑一张（阈值 NoiseTh=0.55），不再像教科书；
            // 玩家席固定最优（真人手动出牌不走此逻辑，AI 代打/统计口径保持玩家强度）
            double th = p.Seat == 0 && !Kicked[0] ? -1.0 : NoiseTh;
            if (th >= 0)
            {
                List<int> pool = new List<int>();
                for (int idx = 0; idx < cands.Count; idx++)
                    if (shList[idx] <= bestSh && vals[idx] >= bestV * th) pool.Add(cands[idx]);
                if (pool.Count > 1) return pool[rng.Next(pool.Count)];
            }
            return bestT;
        }
    }
}
