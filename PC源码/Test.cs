using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace GuoBiaoMahjong
{
    // 自动化验证：规则单元用例 + 4 个 NPC 对打 200 局（牌数不变量/牌总数守恒/计分平衡）
    public static class TestMain
    {
        public static StringBuilder sb = new StringBuilder();
        public static Game game;
        public static int hands, hu, draws, maxFan, violations;
        public static double sumFan;
        public static DateTime start;

        public static int TargetHands = 200;

        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null && args.Length > 0) { int n; if (int.TryParse(args[0], out n) && n > 0) TargetHands = n; }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                sb.AppendLine("!! 未处理异常: " + e.Exception);
                Write();
                Environment.Exit(2);
            };
            RunUnits();
            start = DateTime.Now;
            Application.Run(new TestForm());
        }

        public static void Write()
        {
            sb.AppendLine("===== 结果 =====");
            sb.AppendLine("局数=" + hands + " 胡牌=" + hu + " 流局=" + draws
                + " 流局率=" + (hands == 0 ? 0 : draws * 100 / hands) + "%");
            sb.AppendLine("平均番分=" + (hu == 0 ? 0 : sumFan / hu).ToString("F1")
                + " 最高番分=" + maxFan);
            sb.AppendLine("不变量违规=" + violations);
            sb.AppendLine("耗时=" + (DateTime.Now - start).TotalSeconds.ToString("F1") + " 秒");
            try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test_result.txt"), sb.ToString()); }
            catch { }
        }

        static void Unit(string name, bool ok)
        {
            sb.AppendLine((ok ? "[OK] " : "[FAIL] ") + name);
            if (!ok) violations++;
        }

        static void RunUnits()
        {
            // 标准 14 张胡牌：111萬 234萬 567筒 789條 東東
            int[] a = new int[34];
            a[0] = 3; a[1] = 1; a[2] = 1; a[3] = 1;
            a[13] = 1; a[14] = 1; a[15] = 1;
            a[24] = 1; a[25] = 1; a[26] = 1;
            a[27] = 2;
            Unit("标准四面子一将可胡(14张)", Core.IsWin(a, 0));

            // 带 2 副露：暗牌 8 张 = 2 面子 + 将
            int[] b = new int[34];
            b[0] = 3; b[4] = 3; b[8] = 2;
            Unit("带副露的胡牌可胡(8张)", Core.IsWin(b, 2));
            Unit("牌数不符不误判胡牌", !Core.IsWin(b, 0));

            // 七对
            int[] c7 = new int[34];
            for (int i = 0; i < 7; i++) c7[i * 2] = 2;
            Unit("七对精确判定", Core.IsSevenPairs(c7) && Core.IsWin(c7, 0));
            Unit("七对不允许有副露", !Core.IsWin(c7, 1));

            // 十三幺
            int[] c13 = new int[34];
            int[] yao = { 0, 8, 9, 17, 18, 26, 27, 28, 29, 30, 31, 32, 33 };
            foreach (int t in yao) c13[t] = 1;
            c13[33] = 2;
            Unit("十三幺精确判定", Core.IsThirteenOrphans(c13) && Core.IsWin(c13, 0));
            Unit("普通13种牌不误判十三幺", !Core.IsThirteenOrphans(a));

            // 非胡牌
            int[] no = new int[34];
            no[0] = 1; no[1] = 1; no[2] = 1; no[4] = 1; no[8] = 1; no[9] = 1; no[13] = 1;
            no[18] = 1; no[22] = 1; no[27] = 1; no[28] = 1; no[29] = 1; no[30] = 1; no[31] = 1;
            Unit("杂牌不可胡", !Core.IsWin(no, 0));

            // 番种引擎（能给出合法分数并识别九莲宝灯）
            List<Dec> ds = Core.WinDecomps(a, 0);
            WinInfo wi = new WinInfo(); wi.Menqing = true; wi.SelfDraw = true; wi.SeatWind = 0; wi.RoundWind = 0;
            Score sc = Fans.Eval(ds, new List<Meld>(), a, wi);
            Unit("番种引擎可用(" + sc.Total + "分)", sc.Total >= 8);

            // 国标 8 番起胡：应存在「结构已胡、但只数出 1~7 分」的差番牌型（④ 的场景）
            int lowFan = 0; int[] low = null;
            Random rnd = new Random(20261128);
            for (int k = 0; k < 6000 && low == null; k++)
            {
                int[] c = new int[34];
                bool ok = true;
                for (int s = 0; s < 4 && ok; s++)
                {
                    int suit = rnd.Next(3) * 9, n = rnd.Next(7);
                    if (rnd.Next(2) == 0) { for (int d = 0; d < 3; d++) c[suit + n + d]++; }
                    else { c[rnd.Next(34)] += 3; }
                    for (int t = 0; t < 34; t++) if (c[t] > 4) ok = false;
                }
                if (!ok) continue;
                c[rnd.Next(34)] += 2;
                for (int t = 0; t < 34; t++) if (c[t] > 4) ok = false;
                if (!ok) continue;
                List<Dec> dd = Core.WinDecomps(c, 0);
                if (dd.Count == 0) continue;
                WinInfo w2 = new WinInfo(); w2.Menqing = true; w2.SelfDraw = false; w2.SeatWind = 0; w2.RoundWind = 0;
                Score s2 = Fans.Eval(dd, new List<Meld>(), c, w2);
                if (s2.Total >= 1 && s2.Total < 8) { low = c; lowFan = s2.Total; }
            }
            Unit("存在结构可胡但差番(<8分)的牌型 f=" + lowFan, low != null);
            if (low != null)
                Unit("差番注解正确提示", RulesInfo.HuNote(lowFan, new List<string>()).Contains("距离胡牌番数要求还差"));

            // 回归：碰 七萬/五萬/九筒 三副露，暗牌 六萬×3 + 五條×2，自摸六萬
            // （四面子一将的碰碰胡；曾因向听数误判导致无法胡牌）
            int[] kk = new int[34]; kk[5] = 3; kk[22] = 2;
            Unit("三副露碰碰胡结构可胡", Core.IsWin(kk, 3));
            Unit("三副露碰碰胡向听数为 -1", Core.Shanten(kk, 3) == -1);
            int[] k13 = new int[34]; k13[5] = 2; k13[22] = 2;
            List<int> kws = Core.Waits(k13, 3);
            Unit("听牌同时含六萬与五條", kws.Contains(5) && kws.Contains(22));

            // v2.6 回归：截图非法型——碰888万 + 吃567万，暗牌 33万 33筒 44筒 5筒 7筒（3对+2单张，结构不可胡）
            Game badg = new Game();
            Player badp = badg.P[0];
            badp.Melds = new List<Meld> { Meld.Make(Meld.Pong, 8, 1), Meld.Make(Meld.Chi, 5, 1) };
            badp.Hand = new List<int> { 2, 2, 11, 11, 12, 12, 13, 15 };
            badp.SeatWindInfo = 0; badg.RoundWind = 0;
            Unit("非法三对单张型 Core.IsWin 拒绝", !Core.IsWin(badp.ConcealedCounts(), badp.Melds.Count));
            MethodInfo badEval = typeof(Game).GetMethod("EvalHu", BindingFlags.NonPublic | BindingFlags.Instance);
            Score bsc = (Score)badEval.Invoke(badg, new object[] { badp, -1, true, false, false, false });
            Unit("非法三对单张型 EvalHu 拒绝", bsc == null);

            Game kg = new Game();
            Player kp = kg.P[0];
            kp.Hand = new List<int> { 5, 5, 5, 22, 22 };
            kp.Melds = new List<Meld> { Meld.Make(Meld.Pong, 6, 1), Meld.Make(Meld.Pong, 4, 1), Meld.Make(Meld.Pong, 17, 1) };
            kp.SeatWindInfo = 0; kg.RoundWind = 0; kg.DrawnSeat = 0; kg.DrawnTile = 5;
            MethodInfo eval = typeof(Game).GetMethod("EvalHu", BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo tryHu = typeof(Game).GetMethod("TryHu", BindingFlags.NonPublic | BindingFlags.Instance);
            object[] hargs = new object[] { kp, -1, true, false, false, false };
            Score ksc = (Score)eval.Invoke(kg, hargs);
            Unit("三副露碰碰胡自摸判为 8 分(" + (ksc == null ? 0 : ksc.Total) + "分)", ksc != null && ksc.Total == 8);
            Unit("自摸成刻不误加单钓将", ksc != null && !string.Join("、", ksc.Fans.ToArray()).Contains("单钓将"));
            Unit("国标 8 番模式给出胡牌按钮", tryHu.Invoke(kg, hargs) != null);
            Settings.NoFanHu = true;
            Unit("不计番数模式给出胡牌按钮", tryHu.Invoke(kg, hargs) != null);
            Settings.NoFanHu = false;   // 复原，避免影响随机的 200 局对打
            Unit("不计番数设置可复原", !Settings.NoFanHu);
        }
    }

    public class TestForm : Form
    {
        public TestForm()
        {
            Opacity = 0; ShowInTaskbar = false;
            Width = 120; Height = 80;
            Load += delegate(object s, EventArgs e)
            {
                try
                {
                    TestMain.game = new Game();
                    Game g = TestMain.game;
                    g.AutoSave = false;
                    g.NpcDelay = 1;
                    g.FocusDwell = 1;
                    g.DealInterval = 1;
                    foreach (Player p in g.P) p.Human = false;
                    g.Changed += Check;
                    g.HandOver += OnHandOver;
                    g.StartNewGame();
                }
                catch (Exception ex) { TestMain.sb.AppendLine("开局异常:" + ex); TestMain.Write(); Close(); }
            };
        }

        void OnHandOver(HandResult r)
        {
            TestMain.hands++;
            int sum = 0;
            for (int i = 0; i < 4; i++) sum += r.Deltas[i];
            if (sum != 0) { TestMain.violations++; TestMain.sb.AppendLine("!! 计分不平衡 第" + TestMain.hands + "局 sum=" + sum); }
            if (r.Draw) TestMain.draws++;
            else
            {
                TestMain.hu++;
                TestMain.sumFan += r.Fan;
                if (r.Fan > TestMain.maxFan) TestMain.maxFan = r.Fan;
                if (r.Fan < 8) { TestMain.violations++; TestMain.sb.AppendLine("!! 低于起胡分 " + r.Fan); }
            }
            if (TestMain.hands % 20 == 0)
            {
                TestMain.sb.AppendLine("进度 " + TestMain.hands + " 局，胡牌 " + TestMain.hu + "，流局 " + TestMain.draws);
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test_progress.txt"),
                        "第 " + TestMain.hands + " 局 | 胡牌 " + TestMain.hu + " | 流局 " + TestMain.draws
                        + " | 违规 " + TestMain.violations + " | " + DateTime.Now.ToString("HH:mm:ss"));
                }
                catch { }
            }
            if (TestMain.hands >= TestMain.TargetHands) { TestMain.Write(); Close(); }
            else BeginInvoke(new Action(TestMain.game.NextHand));
        }

        // 每一步校验：总牌数 136 守恒 + 每人手牌数不变量
        void Check()
        {
            Game g = TestMain.game;
            if (g.CurPhase == Phase.DealAnim) return;
            int total = 0;
            foreach (Player p in g.P)
            {
                total += p.Hand.Count + p.Discards.Count;
                foreach (Meld m in p.Melds) total += m.Tiles.Count;
                int k = p.Melds.Count;
                bool acting = p.Seat == g.Turn && (g.CurPhase == Phase.WaitDiscard || g.CurPhase == Phase.NpcWait);
                int expect = acting ? 14 - 3 * k : 13 - 3 * k;
                if (p.Hand.Count != expect && g.CurPhase != Phase.HandOver && TestMain.violations < 12)
                {
                    TestMain.violations++;
                    TestMain.sb.AppendLine("!! 手牌数违规 " + p.Name + " 实际=" + p.Hand.Count + " 期望=" + expect
                        + " 阶段=" + g.CurPhase + " 副露=" + k);
                }
            }
            total += Math.Max(0, g.TailPtr - g.WallPtr + 1);
            if (g.FocusSeat >= 0) total += 1;   // 停留中央的牌尚未归入牌河
            if (total != 136 && TestMain.violations < 12)
            {
                TestMain.violations++;
                TestMain.sb.AppendLine("!! 牌总数不守恒=" + total + " 阶段=" + g.CurPhase
                    + " wall=" + g.WallPtr + "/" + g.TailPtr + " focus=" + g.FocusSeat);
            }
        }
    }
}
