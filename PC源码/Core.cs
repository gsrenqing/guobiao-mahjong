using System;
using System.Collections.Generic;

namespace GuoBiaoMahjong
{
    // ===== 牌定义：0-8 万，9-17 筒，18-26 条，27-33 字(东南西北中发白) =====
    public static class T
    {
        public static readonly string[] NumName = { "一", "二", "三", "四", "五", "六", "七", "八", "九" };
        public static readonly string[] SuitName = { "萬", "筒", "條" };
        public static readonly string[] HonorName = { "東", "南", "西", "北", "中", "發", "白" };

        public static string Name(int t)
        {
            if (t < 0 || t > 33) return "?";
            int s = t / 9;
            return s < 3 ? NumName[t % 9] + SuitName[s] : HonorName[t - 27];
        }
        public static bool IsHonor(int t) { return t >= 27; }
        public static bool IsTerminal(int t) { return t < 27 && (t % 9 == 0 || t % 9 == 8); }
        public static bool IsYaojiu(int t) { return t >= 27 || (t < 27 && (t % 9 == 0 || t % 9 == 8)); }
        // 国标绿一色：二条19、三条20、四条21、六条23、八条25、发财32
        public static bool IsGreen(int t) { return t == 19 || t == 20 || t == 21 || t == 23 || t == 25 || t == 32; }
        public static int Suit(int t) { return t / 9; }
        public static int Num(int t) { return t % 9; }
    }

    // ===== 副露 =====
    public class Meld
    {
        public const int Chi = 0, Pong = 1, Gang = 2, Angang = 3, Jiagang = 4;
        public int Type;
        public int Tile;   // 吃=顺子首张，其余=刻/杠的牌
        public int From;
        public List<int> Tiles;

        public bool Concealed { get { return Type == Angang; } }
        public bool IsKong { get { return Type == Gang || Type == Angang || Type == Jiagang; } }
        public bool IsOpen { get { return !Concealed; } }

        public static Meld Make(int type, int tile, int from)
        {
            Meld m = new Meld(); m.Type = type; m.Tile = tile; m.From = from; m.Tiles = new List<int>();
            if (type == Chi) { m.Tiles.Add(tile); m.Tiles.Add(tile + 1); m.Tiles.Add(tile + 2); }
            else if (type == Pong) { m.Tiles.Add(tile); m.Tiles.Add(tile); m.Tiles.Add(tile); }
            else { for (int i = 0; i < 4; i++) m.Tiles.Add(tile); }
            return m;
        }
        public string Label()
        {
            switch (Type)
            {
                case Chi: return "吃";
                case Pong: return "碰";
                case Gang: return "明杠";
                case Angang: return "暗杠";
                default: return "补杠";
            }
        }
    }

    // ===== 胡型分解 =====
    public class Dec
    {
        public List<int> Sets;  // 刻=0-33，顺=100+首张
        public int Pair;
        public Dec(List<int> sets, int pair) { Sets = sets; Pair = pair; }
    }

    public static class Core
    {
        // 国标硬不变量：打牌后每人手牌 = 13 - 3*副露组数；摸牌后 +1
        public static int HandSize(int meldCount) { return 13 - 3 * meldCount; }

        // 向听数（标准算法）
        public static int Shanten(int[] cnt, int initMelds)
        {
            int[] c = new int[34]; Array.Copy(cnt, c, 34);
            int best = 8;
            Rec(c, initMelds, 0, 0, ref best);
            return best;
        }

        static void Upd(ref int best, int v) { if (v < best) best = v; }

        static void Rec(int[] c, int m, int p, int pr, ref int best)
        {
            if (m + p >= 4)
            {
                int v = 8 - 2 * m - p - (pr > 0 ? 1 : 0);
                // 面子/搭子已满但雀头尚未指定时，剩余牌中若有一对即可作将
                // （例：三副露 + 六萬暗刻 + 五條将，四面子已成，将牌留在剩余牌里）
                if (pr == 0)
                    for (int k = 0; k < 34; k++) if (c[k] >= 2) { v--; break; }
                Upd(ref best, v);
                return;
            }
            Upd(ref best, 8 - 2 * m - p - (pr > 0 ? 1 : 0));
            int i = 0; while (i < 34 && c[i] == 0) i++;
            if (i >= 34) return;
            if (c[i] >= 3) { c[i] -= 3; Rec(c, m + 1, p, pr, ref best); c[i] += 3; }
            if (i < 27 && i % 9 <= 6 && c[i + 1] > 0 && c[i + 2] > 0)
            {
                c[i]--; c[i + 1]--; c[i + 2]--;
                Rec(c, m + 1, p, pr, ref best);
                c[i]++; c[i + 1]++; c[i + 2]++;
            }
            if (c[i] >= 2 && pr == 0) { c[i] -= 2; Rec(c, m, p, 1, ref best); c[i] += 2; }
            if (c[i] >= 2) { c[i] -= 2; Rec(c, m, p + 1, pr, ref best); c[i] += 2; }
            if (i < 27 && i % 9 <= 7 && c[i + 1] > 0) { c[i]--; c[i + 1]--; Rec(c, m, p + 1, pr, ref best); c[i]++; c[i + 1]++; }
            if (i < 27 && i % 9 <= 6 && c[i + 2] > 0) { c[i]--; c[i + 2]--; Rec(c, m, p + 1, pr, ref best); c[i]++; c[i + 2]++; }
        }

        public static int ChiitoiShanten(int[] c)
        {
            int pr = 0, kinds = 0;
            for (int i = 0; i < 34; i++) if (c[i] > 0) { kinds++; if (c[i] >= 2) pr++; }
            return 6 - pr + Math.Max(0, 7 - kinds);
        }

        // 十三幺向听（只统计幺九字牌种类）
        public static int ThirteenShanten(int[] c)
        {
            int kinds = 0, pr = 0;
            for (int i = 0; i < 34; i++)
                if (T.IsYaojiu(i) && c[i] > 0) { kinds++; if (c[i] >= 2) pr = 1; }
            return 13 - kinds - pr;
        }

        // 精确特殊牌型（14 张）
        public static bool IsSevenPairs(int[] c)
        {
            int total = 0, pairs = 0;
            for (int i = 0; i < 34; i++)
            {
                total += c[i];
                if (c[i] == 0) continue;
                if (c[i] == 2) pairs++;
                else if (c[i] == 4) pairs += 2;
                else return false;
            }
            return total == 14 && pairs == 7;
        }

        public static bool IsThirteenOrphans(int[] c)
        {
            int total = 0, kinds = 0, pair = 0;
            for (int i = 0; i < 34; i++)
            {
                if (c[i] == 0) continue;
                if (!T.IsYaojiu(i)) return false;
                total += c[i]; kinds++;
                if (c[i] == 2) pair++;
                else if (c[i] > 2) return false;
            }
            return total == 14 && kinds == 13 && pair == 1;
        }

        // ===== 面子手分解（隐藏部分 needMelds 个面子 + 将） =====
        public static List<Dec> Decompose(int[] cnt, int needMelds)
        {
            List<Dec> res = new List<Dec>();
            if (needMelds < 0) return res;
            for (int p = 0; p < 34; p++)
            {
                if (cnt[p] >= 2)
                {
                    int[] c = new int[34]; Array.Copy(cnt, c, 34); c[p] -= 2;
                    Rec2(c, needMelds, new List<int>(), res, p);
                }
            }
            return res;
        }

        static void Rec2(int[] c, int need, List<int> cur, List<Dec> res, int pair)
        {
            if (need == 0)
            {
                for (int k = 0; k < 34; k++) if (c[k] != 0) return;
                res.Add(new Dec(new List<int>(cur), pair));
                return;
            }
            int i = 0; while (i < 34 && c[i] == 0) i++;
            if (i >= 34) return;
            if (c[i] >= 3)
            {
                c[i] -= 3; cur.Add(i); Rec2(c, need - 1, cur, res, pair); cur.RemoveAt(cur.Count - 1); c[i] += 3;
            }
            if (i < 27 && i % 9 <= 6 && c[i + 1] > 0 && c[i + 2] > 0)
            {
                c[i]--; c[i + 1]--; c[i + 2]--;
                cur.Add(100 + i); Rec2(c, need - 1, cur, res, pair);
                cur.RemoveAt(cur.Count - 1); c[i]++; c[i + 1]++; c[i + 2]++;
            }
        }

        public static List<Dec> WinDecomps(int[] concealed, int meldCount)
        {
            if (meldCount > 4) return new List<Dec>();
            return Decompose(concealed, 4 - meldCount);
        }

        // 14 张是否胡牌（含特殊牌型，特殊牌型要求无副露）
        public static bool IsWin(int[] concealed, int meldCount)
        {
            int total = 0;
            for (int i = 0; i < 34; i++) total += concealed[i];
            if (total != 14 - 3 * meldCount) return false;
            if (meldCount == 0 && (IsSevenPairs(concealed) || IsThirteenOrphans(concealed))) return true;
            return WinDecomps(concealed, meldCount).Count > 0;
        }

        // 求听牌列表（13 张暗牌 + 副露数）
        public static List<int> Waits(int[] concealed, int meldCount)
        {
            List<int> w = new List<int>();
            int base_ = Shanten(concealed, meldCount);
            int base7 = meldCount == 0 ? ChiitoiShanten(concealed) : 99;
            int base13 = meldCount == 0 ? ThirteenShanten(concealed) : 99;
            for (int t = 0; t < 34; t++)
            {
                if (concealed[t] >= 4) continue;
                concealed[t]++;
                bool ok = Shanten(concealed, meldCount) < base_ ||
                          (meldCount == 0 && (ChiitoiShanten(concealed) < base7 || ThirteenShanten(concealed) < base13));
                concealed[t]--;
                if (ok) w.Add(t);
            }
            return w;
        }
    }
}
