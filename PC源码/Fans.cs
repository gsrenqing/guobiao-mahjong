using System;
using System.Collections.Generic;

namespace GuoBiaoMahjong
{
    public class WinInfo
    {
        public bool SelfDraw, Menqing, LastTile, GangKai, QiangGang, JueZhang, TianHu;
        public int SeatWind, RoundWind;
        public bool EdgeWait, MiddleWait, PairWait;
    }

    public class Score
    {
        public int Total;
        public List<string> Fans = new List<string>();
        public bool SuppressMufan;
    }

    // 国标番种判定（1.0：约55种常用番种；花龙/推不靠/组合龙等特殊牌型留待1.1补全81番）
    public static class Fans
    {
        public static Score Eval(List<Dec> decomps, List<Meld> melds, int[] fc, WinInfo w)
        {
            return Eval(decomps, melds, fc, w, false);
        }

        public static Score Eval(List<Dec> decomps, List<Meld> melds, int[] fc, WinInfo w, bool suppressMufan)
        {
            Score best = null;
            foreach (Dec d in decomps)
            {
                Score s = EvalOne(d, melds, fc, w);
                if (best == null || s.Total > best.Total) best = s;
            }
            if (best == null) best = new Score();
            best.SuppressMufan = suppressMufan;

            bool lianQiDui = w.Menqing && IsConn7(fc);
            if (w.TianHu) Add(best, 88, "天胡");
            if (w.SelfDraw) Add(best, 1, "自摸");   // 连七对自摸仍计自摸 1 分
            if (w.Menqing && w.SelfDraw) { if (!lianQiDui) Add(best, 6, "不求人"); }
            else if (w.Menqing && !w.SelfDraw) { if (!lianQiDui) Add(best, 2, "门前清"); }
            if (w.GangKai) Add(best, 8, "杠上开花");
            if (w.QiangGang) Add(best, 8, "抢杠胡");
            if (w.LastTile && w.SelfDraw) Add(best, 8, "妙手回春");
            if (w.LastTile && !w.SelfDraw) Add(best, 8, "海底捞月");
            if (w.JueZhang) Add(best, 6, "胡绝张");
            if (w.PairWait) Add(best, 1, "单钓将");
            else if (w.EdgeWait) Add(best, 1, "边张");
            else if (w.MiddleWait) Add(best, 1, "坎张");

            if (best.Total == 0 && !best.SuppressMufan) Add(best, 8, "无番胡");
            return best;
        }

        static void Add(Score s, int v, string name) { s.Total += v; s.Fans.Add(name + " " + v + "分"); }

        static Score EvalOne(Dec d, List<Meld> melds, int[] fc, WinInfo w)
        {
            Score s = new Score();
            List<int> trips = new List<int>(), conTrips = new List<int>(), runs = new List<int>();
            int kongs = 0, openKongs = 0, conKongs = 0;
            foreach (Meld m in melds)
            {
                if (m.Type == Meld.Chi) runs.Add(m.Tile);
                else
                {
                    trips.Add(m.Tile);
                    if (m.IsKong) { kongs++; if (m.Concealed) conKongs++; else openKongs++; }
                }
            }
            foreach (int set in d.Sets)
            {
                if (set >= 100) runs.Add(set - 100);
                else { trips.Add(set); conTrips.Add(set); }
            }
            for (int i = 0; i < conKongs; i++) conTrips.Add(0);
            int conCnt = conTrips.Count;
            int pair = d.Pair;

            bool conn7 = w.Menqing && IsConn7(fc);
            bool lvYiSe = All(fc, delegate(int t) { return T.IsGreen(t); });
            bool ziYiSe = All(fc, delegate(int t) { return T.IsHonor(t); });
            bool qingYaoJiu = All(fc, delegate(int t) { return T.IsTerminal(t); });
            bool hunYaoJiu = !qingYaoJiu && All(fc, delegate(int t) { return T.IsYaojiu(t); });
            bool daSiXi = Cnt(trips, delegate(int t) { return t >= 27 && t <= 30; }) == 4;
            bool xiaoSiXi = Cnt(trips, delegate(int t) { return t >= 27 && t <= 30; }) == 3 && pair >= 27 && pair <= 30;
            bool sanFengKe = Cnt(trips, delegate(int t) { return t >= 27 && t <= 30; }) == 3;
            bool daSanYuan = Cnt(trips, delegate(int t) { return t >= 31 && t <= 33; }) == 3;
            bool xiaoSanYuan = Cnt(trips, delegate(int t) { return t >= 31 && t <= 33; }) == 2 && pair >= 31 && pair <= 33;
            if (daSiXi) Add(s, 88, "大四喜");
            if (daSanYuan) Add(s, 88, "大三元");
            if (lvYiSe) Add(s, 88, "绿一色");
            if (w.Menqing && IsNineLantern(fc)) Add(s, 88, "九莲宝灯");
            if (kongs == 4) Add(s, 88, "四杠");
            if (conn7) Add(s, 88, "连七对");
            if (qingYaoJiu) Add(s, 88, "清幺九");

            if (xiaoSiXi) Add(s, 64, "小四喜");
            if (xiaoSanYuan) Add(s, 64, "小三元");
            if (ziYiSe) Add(s, 64, "字一色");
            if (conCnt >= 4) Add(s, 64, "四暗刻");
            if (IsDoubleDragon1(fc)) Add(s, 64, "一色双龙会");

            int suit = SameSuit(runs, trips);
            List<int> r = FilterSuit(runs, suit), tr = FilterSuit(trips, suit);
            if (tr.Count >= 4 && Consec(tr, 4)) Add(s, 48, "一色四节高");
            if (r.Count == 4 && SameStart(r, 4)) Add(s, 48, "一色四同顺");
            if (r.Count >= 4 && (UnifStep(r, 4, 1) || UnifStep(r, 4, 2))) Add(s, 32, "一色四步高");
            if (kongs == 3) Add(s, 32, "三杠");
            if (hunYaoJiu) Add(s, 32, "混幺九");

            if (w.Menqing && melds.Count == 0 && Is7Pairs(fc) && !conn7) Add(s, 24, "七对");
            if (OnlySuit(fc) >= 0 && !conn7) Add(s, 24, "清一色");
            if (tr.Count >= 3 && Consec(tr, 3)) Add(s, 24, "一色三节高");
            if (r.Count >= 3 && SameStart(r, 3)) Add(s, 24, "一色三同顺");
            if (InNum(fc, 6, 8)) Add(s, 24, "全大");
            if (InNum(fc, 3, 5)) Add(s, 24, "全中");
            if (InNum(fc, 0, 2)) Add(s, 24, "全小");

            if (HasDragon(runs)) Add(s, 16, "清龙");
            if (IsTwoSuitDragon(fc)) Add(s, 16, "三色双龙会");
            if (r.Count >= 3 && (UnifStep(r, 3, 1) || UnifStep(r, 3, 2))) Add(s, 16, "一色三步高");
            if (EverySetNum(trips, runs, pair, 4)) Add(s, 16, "全带五");
            bool sanTongKe = SameNumTrips(trips, 3);
            if (sanTongKe) Add(s, 16, "三同刻");
            bool siAnKe = conCnt >= 4;
            if (!siAnKe && conCnt >= 3) Add(s, 16, "三暗刻");

            if (InNum(fc, 5, 8)) Add(s, 12, "大于五");
            if (InNum(fc, 0, 3)) Add(s, 12, "小于五");
            if (sanFengKe && !xiaoSiXi) Add(s, 12, "三风刻");

            if (Is3Suit3Jie(trips)) Add(s, 8, "三色三节高");
            if (Is3Suit3Bu(runs)) Add(s, 8, "三色三步高");

            if (runs.Count == 0 && !ziYiSe && !qingYaoJiu && !hunYaoJiu) Add(s, 6, "碰碰胡");
            if (runs.Count == 4 && pair < 27 && pair % 9 != 0 && pair % 9 != 8) Add(s, 2, "平胡");
            if (MixedSuit(fc) && !lvYiSe) Add(s, 6, "混一色");
            if (Is3Suit3Tong(runs)) Add(s, 6, "三色三同顺");
            if (EveryYao(trips, runs, pair) && !ziYiSe && !qingYaoJiu && !hunYaoJiu) Add(s, 6, "全带幺");
            if (!w.SelfDraw && melds.Count >= 4 && CntExp(melds) == 4) Add(s, 6, "全求人");
            if (kongs <= 2 && openKongs >= 2) Add(s, 6, "双明杠");

            if (kongs <= 2)
            {
                if (conKongs >= 2) Add(s, 4, "双暗杠");
                else if (conKongs >= 1) Add(s, 2, "暗杠");
                if (!sanTongKe && !qingYaoJiu && SameNumTrips(trips, 2)) Add(s, 4, "双同刻");
                if (conCnt < 4 && conCnt - conKongs >= 2) Add(s, 4, "双暗刻");
            }
            if (QuadNotKong(fc, melds)) Add(s, 4, "四归一");
            if (NoYao(fc)) Add(s, 2, "断幺");
            if (MissingSuit(fc) && !ziYiSe) Add(s, 1, "缺一门");

            if (!daSanYuan && !xiaoSanYuan)
            {
                if (trips.Contains(31)) Add(s, 2, "箭刻");
                if (trips.Contains(32)) Add(s, 2, "箭刻");
                if (trips.Contains(33)) Add(s, 2, "箭刻");
            }
            if (!daSiXi)
            {
                if (trips.Contains(27 + w.RoundWind)) Add(s, 2, "圈风刻");
                if (trips.Contains(27 + w.SeatWind)) Add(s, 2, "门风刻");
            }

            if (Identical(runs) >= 2 && runs.Count >= 2) Add(s, 1, "一般高");
            if (XiangFeng(runs)) Add(s, 1, "喜相逢");
            if (LaoShao(runs)) Add(s, 1, "老少副");
            // 国标：大/小四喜、三风刻、大/小三元、双箭刻、字一色、清/混幺九的主番刻子不计幺九刻
            bool[] skipYao = new bool[34];
            if (ziYiSe || qingYaoJiu || hunYaoJiu)
            {
                for (int i = 0; i < 34; i++) skipYao[i] = true;
            }
            else
            {
                if (daSiXi || xiaoSiXi || sanFengKe)
                    for (int i = 27; i <= 30; i++) skipYao[i] = true;
                if (daSanYuan || xiaoSanYuan || Cnt(trips, delegate(int t) { return t >= 31 && t <= 33; }) >= 2)
                    for (int i = 31; i <= 33; i++) skipYao[i] = true;
            }
            foreach (int t in trips) if (T.IsYaojiu(t) && !skipYao[t]) Add(s, 1, "幺九刻");
            if (kongs <= 1 && openKongs >= 1) Add(s, 1, "明杠");

            return s;
        }

        // ---------- 工具 ----------
        static int Cnt(List<int> l, Predicate<int> p) { int n = 0; foreach (int x in l) if (p(x)) n++; return n; }

        static bool All(int[] fc, Func<int, bool> p)
        {
            for (int i = 0; i < 34; i++) if (fc[i] > 0 && !p(i)) return false;
            return true;
        }

        static bool InNum(int[] fc, int lo, int hi)
        {
            for (int i = 0; i < 34; i++)
                if (fc[i] > 0 && (i >= 27 || i % 9 < lo || i % 9 > hi)) return false;
            return true;
        }

        static bool NoYao(int[] fc)
        {
            for (int i = 0; i < 34; i++) if (fc[i] > 0 && T.IsYaojiu(i)) return false;
            return true;
        }

        // 缺一门：三种数牌花色中缺一种（可有字牌）
        static bool MissingSuit(int[] fc)
        {
            bool[] has = new bool[3];
            for (int i = 0; i < 27; i++) if (fc[i] > 0) has[i / 9] = true;
            int suits = (has[0] ? 1 : 0) + (has[1] ? 1 : 0) + (has[2] ? 1 : 0);
            return suits == 2;   // 国标：和牌中包含两种花色的序数牌
        }

        static int OnlySuit(int[] fc)
        {
            int suit = -2;
            for (int i = 0; i < 34; i++)
                if (fc[i] > 0)
                {
                    if (i >= 27) return -1;
                    if (suit == -2) suit = i / 9; else if (suit != i / 9) return -1;
                }
            return suit;
        }

        static bool MixedSuit(int[] fc)
        {
            int suit = -2; bool honor = false;
            for (int i = 0; i < 34; i++)
                if (fc[i] > 0)
                {
                    if (i >= 27) honor = true;
                    else if (suit == -2) suit = i / 9;
                    else if (suit != i / 9) return false;
                }
            return honor && suit >= 0;
        }

        static int SameSuit(List<int> runs, List<int> trips)
        {
            int suit = -2;
            foreach (int r in runs) { if (suit == -2) suit = r / 9; else if (suit != r / 9) return -1; }
            foreach (int t in trips) { if (suit == -2) suit = t / 9; else if (suit != t / 9) return -1; }
            return suit >= 0 ? suit : -1;
        }

        static List<int> FilterSuit(List<int> l, int suit)
        {
            List<int> r = new List<int>();
            if (suit < 0) return r;
            foreach (int x in l) if (x / 9 == suit) r.Add(x);
            return r;
        }

        static bool Consec(List<int> l, int n)
        {
            if (l.Count < n) return false;
            List<int> s = new List<int>(l); s.Sort();
            for (int i = 0; i + n - 1 < s.Count; i++)
            {
                bool ok = s[i] / 9 == s[i + n - 1] / 9;
                for (int j = 1; j < n && ok; j++) if (s[i + j] != s[i] + j) ok = false;
                if (ok) return true;
            }
            return false;
        }

        static bool SameStart(List<int> l, int n)
        {
            if (l.Count < n) return false;
            Dictionary<int, int> d = new Dictionary<int, int>();
            foreach (int x in l) { if (!d.ContainsKey(x)) d[x] = 0; d[x]++; if (d[x] >= n) return true; }
            return false;
        }

        static int Identical(List<int> l)
        {
            int mx = 0; Dictionary<int, int> d = new Dictionary<int, int>();
            foreach (int x in l) { if (!d.ContainsKey(x)) d[x] = 0; d[x]++; if (d[x] > mx) mx = d[x]; }
            return mx;
        }

        static bool UnifStep(List<int> l, int n, int step)
        {
            if (l.Count < n) return false;
            List<int> s = new List<int>(l); s.Sort();
            for (int i = 0; i + n - 1 < s.Count; i++)
            {
                bool ok = true;
                for (int j = 1; j < n; j++)
                    if (s[i + j] / 9 != s[i] / 9 || s[i + j] - s[i] != j * step) { ok = false; break; }
                if (ok) return true;
            }
            return false;
        }

        static bool SameNumTrips(List<int> trips, int n)
        {
            Dictionary<int, int> d = new Dictionary<int, int>();
            foreach (int t in trips)
            {
                if (t >= 27) continue;
                int k = t % 9;
                if (!d.ContainsKey(k)) d[k] = 0;
                d[k]++;
                if (d[k] >= n) return true;
            }
            return false;
        }

        static bool HasDragon(List<int> runs)
        {
            for (int s = 0; s < 3; s++)
            {
                bool a = false, b = false, c = false;
                foreach (int r in runs)
                {
                    if (r / 9 != s) continue;
                    int n = r % 9;
                    if (n == 0) a = true; if (n == 3) b = true; if (n == 6) c = true;
                }
                if (a && b && c) return true;
            }
            return false;
        }

        static bool XiangFeng(List<int> runs)
        {
            Dictionary<int, int> d = new Dictionary<int, int>();
            foreach (int r in runs)
            {
                if (r >= 27) continue;
                int k = r % 9;
                if (!d.ContainsKey(k)) d[k] = 0;
                d[k]++;
                if (d[k] >= 2) return true;
            }
            return false;
        }

        static bool LaoShao(List<int> runs)
        {
            bool[] head = new bool[3], tail = new bool[3];
            foreach (int r in runs)
            {
                if (r >= 27) continue;
                if (r % 9 == 0) head[r / 9] = true;
                if (r % 9 == 6) tail[r / 9] = true;
            }
            for (int s = 0; s < 3; s++) if (head[s] && tail[s]) return true;
            return false;
        }

        static bool Is3Suit3Jie(List<int> trips)
        {
            // 三种花色各一刻子，点数依次递增 1
            for (int n = 0; n <= 6; n++)
                for (int s0 = 0; s0 < 3; s0++)
                    for (int s1 = 0; s1 < 3; s1++)
                    {
                        if (s1 == s0) continue;
                        for (int s2 = 0; s2 < 3; s2++)
                        {
                            if (s2 == s0 || s2 == s1) continue;
                            if (trips.Contains(s0 * 9 + n) && trips.Contains(s1 * 9 + n + 1) && trips.Contains(s2 * 9 + n + 2)) return true;
                        }
                    }
            return false;
        }

        static bool Is3Suit3Bu(List<int> runs)
        {
            // 三种花色各一顺子，首张点数依次递增 1 或 2
            for (int step = 1; step <= 2; step++)
                for (int n = 0; n + 2 * step <= 6; n++)
                    for (int s0 = 0; s0 < 3; s0++)
                        for (int s1 = 0; s1 < 3; s1++)
                        {
                            if (s1 == s0) continue;
                            for (int s2 = 0; s2 < 3; s2++)
                            {
                                if (s2 == s0 || s2 == s1) continue;
                                if (runs.Contains(s0 * 9 + n) && runs.Contains(s1 * 9 + n + step) && runs.Contains(s2 * 9 + n + 2 * step)) return true;
                            }
                        }
            return false;
        }

        static bool Is3Suit3Tong(List<int> runs)
        {
            Dictionary<int, List<int>> d = new Dictionary<int, List<int>>();
            foreach (int r in runs)
            {
                if (r >= 27) continue;
                int k = r % 9, s = r / 9;
                if (!d.ContainsKey(k)) d[k] = new List<int>();
                if (!d[k].Contains(s)) d[k].Add(s);
                if (d[k].Count >= 3) return true;
            }
            return false;
        }

        static bool EverySetNum(List<int> trips, List<int> runs, int pair, int num)
        {
            if (pair >= 27 || pair % 9 != num) return false;
            foreach (int t in trips) if (t >= 27 || t % 9 != num) return false;
            foreach (int r in runs) if (r >= 27 || !(r % 9 <= num && num <= r % 9 + 2)) return false;
            return true;
        }

        static bool EveryYao(List<int> trips, List<int> runs, int pair)
        {
            foreach (int t in trips) if (!T.IsYaojiu(t)) return false;
            foreach (int r in runs) if (!(r % 9 == 0 || r % 9 == 6)) return false;
            return pair >= 27 || pair % 9 == 0 || pair % 9 == 8;
        }

        static bool QuadNotKong(int[] fc, List<Meld> melds)
        {
            for (int i = 0; i < 34; i++)
                if (fc[i] == 4)
                {
                    bool kong = false;
                    foreach (Meld m in melds) if (m.IsKong && m.Tile == i) kong = true;
                    if (!kong) return true;
                }
            return false;
        }

        static bool Is7Pairs(int[] fc)
        {
            int pairs = 0, total = 0;
            for (int i = 0; i < 34; i++)
            {
                if (fc[i] == 4) pairs += 2;
                else if (fc[i] == 2) pairs++;
                else if (fc[i] == 1 || fc[i] == 3) return false;
                total += fc[i];
            }
            return pairs == 7 && total == 14;
        }

        static bool IsNineLantern(int[] fc)
        {
            // 九莲宝灯：1112345678999 听同花色任意一张，故胡牌 14 张中恰有一种牌多 1 张
            int s = OnlySuit(fc);
            if (s < 0) return false;
            int b = s * 9;
            int[] want = { 3, 1, 1, 1, 1, 1, 1, 1, 3 };
            int extra = 0;
            for (int i = 0; i < 9; i++)
            {
                int d = fc[b + i] - want[i];
                if (d < 0 || d > 1) return false;
                extra += d;
            }
            return extra == 1;
        }

        static bool IsConn7(int[] fc)
        {
            int s = OnlySuit(fc);
            if (s < 0) return false;
            int b = s * 9;
            for (int start = 0; start <= 2; start++)
            {
                bool ok = true;
                for (int i = 0; i < 9; i++)
                {
                    int want = (i >= start && i < start + 7) ? 2 : 0;
                    if (fc[b + i] != want) { ok = false; break; }
                }
                if (ok) return true;
            }
            return false;
        }

        static bool IsDoubleDragon1(int[] fc)
        {
            int s = OnlySuit(fc);
            if (s < 0) return false;
            int b = s * 9;
            for (int i = 0; i < 9; i++)
                if (fc[b + i] != ((i <= 2 || i >= 6 || i == 4) ? 2 : 0)) return false;
            return true;
        }

        static bool IsTwoSuitDragon(int[] fc)
        {
            int ps = -1;
            for (int s = 0; s < 3; s++)
            {
                int b = s * 9;
                if (fc[b + 4] != 2) continue;
                bool other = false;
                for (int i = 0; i < 9; i++) if (i != 4 && fc[b + i] > 0) other = true;
                if (!other) ps = s;
            }
            if (ps < 0) return false;
            int suits = 0;
            for (int s = 0; s < 3; s++)
            {
                if (s == ps) continue;
                int b = s * 9;
                bool a1 = fc[b] >= 1 && fc[b + 1] >= 1 && fc[b + 2] >= 1;
                bool a2 = fc[b + 6] >= 1 && fc[b + 7] >= 1 && fc[b + 8] >= 1;
                bool other = false;
                for (int i = 0; i < 9; i++)
                {
                    int c = fc[b + i] - ((i < 3 || i >= 6) ? 1 : 0);
                    if (c > 0) other = true;
                }
                if (a1 && a2 && !other) suits++;
            }
            return suits == 2;
        }

        static int CntExp(List<Meld> melds)
        {
            int n = 0;
            foreach (Meld m in melds) if (!m.Concealed) n++;
            return n;
        }
    }
}
