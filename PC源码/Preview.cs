using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace GuoBiaoMahjong
{
    // 临时自检：tiles=生成 34 张牌面预览 PNG；game=自动开局跑一段时间验证 UI
    public static class Preview
    {
        [System.Runtime.InteropServices.DllImport("winmm.dll", EntryPoint = "mciSendString", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        static extern int Mci(string cmd, StringBuilder ret, int len, IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }
        [STAThread]
        public static void Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0] : "tiles";
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string log = Path.Combine(dir, "preview_" + mode + ".txt");
            File.WriteAllText(log, "start " + mode + "\r\n");
            try
            {
                if (mode == "tiles")
                {
                    int tw = 76, th = 106, cols = 9, rows = 4;
                    using (Bitmap bmp = new Bitmap(cols * (tw + 12) + 12, rows * (th + 12) + 12))
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.FromArgb(20, 82, 55));
                        for (int i = 0; i < 34; i++)
                        {
                            int x = 12 + (i % cols) * (tw + 12), y = 12 + (i / cols) * (th + 12);
                            TileArt.Draw(g, new Rectangle(x, y, tw, th), i, false, false);
                        }
                        bmp.Save(Path.Combine(dir, "牌面预览.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "png ok\r\n");
                }
                else if (mode == "menu")
                {
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    f.ClientSize = new Size(880, 850);
                    f.ShowInTaskbar = false;
                    f.Show();
                    Application.DoEvents();
                    using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp.Save(Path.Combine(dir, "启动画面预览.png"), ImageFormat.Png);
                    }
                    f.Close();
                    File.AppendAllText(log, "menu png ok\r\n");
                }
                else if (mode == "banner")
                {
                    // 自检：直接装配字幕事件，截图验证红字庆祝+花雨、黑字踢出
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fp = tf.GetField("petals", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo msr = tf.GetMethod("ShowResult", BindingFlags.NonPublic | BindingFlags.Instance);
                    Game gg = new Game(); gg.AutoSave = false; gg.P[0].Name = "三亚玩家";
                    fg.SetValue(f, gg); mw.Invoke(f, null); fi.SetValue(f, false);
                    gg.StartNewGame();
                    HandResult hr = new HandResult(); hr.Draw = false; hr.Winner = 1; hr.Fan = 8;
                    hr.score = new Score(); hr.score.Total = 8; hr.score.Fans.Add("碰碰胡 6分");

                    Game.Announce a1 = new Game.Announce();
                    a1.Text = gg.P[1].Name + " 才高八斗威震牌桌"; a1.Celebrate = true; a1.Seat = 1;
                    gg.Banners.Clear(); gg.Banners.Add(a1);
                    msr.Invoke(f, new object[] { hr });
                    f.Show();
                    for (int i = 0; i < 18; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(35); }
                    using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp.Save(Path.Combine(dir, "庆祝字幕预览.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "celebrate png ok\r\n");

                    fp.SetValue(f, Array.CreateInstance(fp.FieldType.GetElementType(), 0));
                    Game.Announce a2 = new Game.Announce();
                    a2.Text = gg.P[1].Name + " 负债累累的离开了牌局"; a2.Celebrate = false; a2.Seat = 1;
                    gg.Banners.Clear(); gg.Banners.Add(a2);
                    msr.Invoke(f, new object[] { hr });
                    for (int i = 0; i < 6; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(35); }
                    using (Bitmap bmp2 = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp2, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp2.Save(Path.Combine(dir, "踢出字幕预览.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "kick png ok\r\n");
                    f.Close();
                }
                else if (mode == "about")
                {
                    // v2.2 自检：关于弹窗（最后两行居中）
                    try { SetProcessDPIAware(); } catch { }
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    MethodInfo ba = typeof(MainForm).GetMethod("BuildAboutForm", BindingFlags.Public | BindingFlags.Instance);
                    using (Form af = (Form)ba.Invoke(f, null))
                    {
                        af.StartPosition = FormStartPosition.Manual; af.Location = new Point(200, 200);
                        af.Show(); af.Activate();
                        for (int i = 0; i < 20; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
                        // RichTextBox 是原生控件，DrawToBitmap 抓不到内容；用 GetWindowRect 物理坐标截屏（避开 DPI 缩放）
                        RECT rc; GetWindowRect(af.Handle, out rc);
                        int rw = rc.Right - rc.Left, rh = rc.Bottom - rc.Top;
                        using (Bitmap bmp = new Bitmap(rw, rh))
                        {
                            using (Graphics gg = Graphics.FromImage(bmp))
                                gg.CopyFromScreen(rc.Left, rc.Top, 0, 0, new Size(rw, rh));
                            bmp.Save(Path.Combine(dir, "关于弹窗预览.png"), ImageFormat.Png);
                        }
                        // 直接断言日期/献辞两个 Label 的居中对齐
                        bool centered = true;
                        foreach (Control c in af.Controls)
                        {
                            Label lb = c as Label;
                            if (lb != null && (lb.Text.Contains("2026") || lb.Text.Contains("娘亲")))
                                if (lb.TextAlign != ContentAlignment.MiddleCenter) centered = false;
                        }
                        File.AppendAllText(log, "末两行居中=" + centered + "（应为 True）\r\n");
                        af.Close();
                    }
                    File.AppendAllText(log, "about png ok\r\n");
                }
                else if (mode == "settings")
                {
                    // v2.4 自检：游戏设置（无音乐音量选项、玩家性别默认女）
                    try { SetProcessDPIAware(); } catch { }
                    Application.EnableVisualStyles();
                    MainForm fs = new MainForm();
                    MethodInfo bs = typeof(MainForm).GetMethod("BuildSoundOptionsForm", BindingFlags.Public | BindingFlags.Instance);
                    using (Form sf = (Form)bs.Invoke(fs, null))
                    {
                        sf.StartPosition = FormStartPosition.Manual; sf.Location = new Point(200, 200);
                        sf.Show(); sf.Activate();
                        for (int i = 0; i < 20; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
                        RECT rc; GetWindowRect(sf.Handle, out rc);
                        int rw = rc.Right - rc.Left, rh = rc.Bottom - rc.Top;
                        using (Bitmap bmp = new Bitmap(rw, rh))
                        {
                            using (Graphics gg = Graphics.FromImage(bmp))
                                gg.CopyFromScreen(rc.Left, rc.Top, 0, 0, new Size(rw, rh));
                            bmp.Save(Path.Combine(dir, "游戏设置预览.png"), ImageFormat.Png);
                        }
                        bool noMusic = true, maleUnchecked = false, femaleChecked = false;
                        foreach (Control c in sf.Controls)
                        {
                            Label lb = c as Label;
                            if (lb != null && lb.Text.Contains("音乐音量")) noMusic = false;
                            CheckBox cb = c as CheckBox;
                            if (cb == null) continue;
                            if (cb.Text == "男" && !cb.Checked) maleUnchecked = true;
                            if (cb.Text == "女" && cb.Checked) femaleChecked = true;
                        }
                        File.AppendAllText(log, "无音乐音量=" + noMusic + " 男未勾=" + maleUnchecked + " 女已勾=" + femaleChecked + "\r\n");
                        sf.Close();
                    }
                    File.AppendAllText(log, "settings png ok\r\n");
                }
                else if (mode == "ready")
                {
                    // v2.2测试版自检：玩家下叫时右侧栏「下叫统计到的番数」展示（每行两个番种折行）
                    Application.EnableVisualStyles();
                    Settings.NoFanHu = true;
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    Game gg = new Game(); gg.AutoSave = false; gg.P[0].Name = "三亚玩家";
                    fg.SetValue(f, gg); mw.Invoke(f, null); fi.SetValue(f, false);
                    gg.StartNewGame();
                    f.Show();
                    for (int i = 0; i < 160; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }
                    // 复现用户截图：玩家 2 副露、暗牌 7 张（13-3*2），清一色下叫听 3/6
                    gg.P[0].Hand.Clear();
                    int[] hand = { 2, 2, 2, 4, 5, 8, 8 };
                    foreach (int t in hand) gg.P[0].Hand.Add(t);
                    gg.P[0].Melds.Clear();
                    gg.P[0].Melds.Add(Meld.Make(Meld.Pong, 0, 1));
                    gg.P[0].Melds.Add(Meld.Make(Meld.Chi, 6, 1));
                    gg.DrawnSeat = -1; gg.DrawnTile = -1;
                    gg.Turn = 0; gg.CurPhase = Phase.WaitDiscard; gg.WaitDiscard = true; gg.Offers = new List<Claim>();
                    gg.Status = "请点击一张牌打出";
                    f.Invalidate(); f.Update();
                    for (int i = 0; i < 12; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(35); }
                    GuoBiaoMahjong.ReadyInfo rd = gg.ReadyStat(gg.P[0]);
                    File.AppendAllText(log, "Ready=" + rd.Ready + " Fan=" + rd.Fan + " Fans=" + rd.Fans.Count
                        + " Waits=" + string.Join("/", rd.Waits.ToArray()) + "\r\n");
                    using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp.Save(Path.Combine(dir, "下叫统计预览.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "ready png ok\r\n");
                    // 追加自检：摸牌待出（14-3m=8 张）时「下叫」仍是持续状态，统计保持显示
                    gg.P[0].Hand.Add(27);
                    gg.DrawnSeat = 0; gg.DrawnTile = 27;
                    gg.Status = "请点击一张牌打出";
                    f.Invalidate(); f.Update();
                    for (int i = 0; i < 12; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(35); }
                    GuoBiaoMahjong.ReadyInfo rd2 = gg.ReadyStat(gg.P[0]);
                    File.AppendAllText(log, "摸牌待出 Ready=" + rd2.Ready + " Fan=" + rd2.Fan
                        + " Fans=" + rd2.Fans.Count + " Waits=" + string.Join("/", rd2.Waits.ToArray()) + "\r\n");
                    using (Bitmap bmp2 = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp2, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp2.Save(Path.Combine(dir, "下叫统计_摸牌待出.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "ready2 png ok\r\n");
                    f.Close();
                }
                else if (mode == "v23")
                {
                    // v2.3 综合自检：最小窗口 + 牌河折 3 行 + 左下副露 + 下叫 + 左上角时钟 + 「听牌番数n/番」
                    Application.EnableVisualStyles();
                    Settings.NoFanHu = false;
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    Game gg = new Game(); gg.AutoSave = false; gg.P[0].Name = "TNT";
                    fg.SetValue(f, gg); mw.Invoke(f, null); fi.SetValue(f, false);
                    gg.StartNewGame();
                    f.ClientSize = new Size(1010, 600);   // 接近参考图/用户截图的小窗口
                    f.Show();
                    for (int i = 0; i < 120; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(45); }
                    // 玩家牌河塞 22 张折到第 3 行（10 列/行，idx 20+），其余三家 14 张
                    int[] river = { 0, 3, 6, 9, 12, 15, 18, 21, 24, 27, 30, 1, 4, 7, 10, 13, 16, 19, 22, 25, 28, 31 };
                    for (int s = 0; s < 4; s++) { gg.P[s].Discards.Clear(); for (int k = 0; k < (s == 0 ? 22 : 14); k++) gg.P[s].Discards.Add(river[k]); }
                    // 玩家 2 副露 + 7 张暗牌（13-3*2），清一色下叫听 3/6
                    gg.P[0].Hand.Clear();
                    int[] hand = { 2, 2, 2, 4, 5, 8, 8 };
                    foreach (int t2 in hand) gg.P[0].Hand.Add(t2);
                    gg.P[0].Melds.Clear();
                    gg.P[0].Melds.Add(Meld.Make(Meld.Pong, 0, 1));
                    gg.P[0].Melds.Add(Meld.Make(Meld.Chi, 6, 1));
                    gg.DrawnSeat = -1; gg.DrawnTile = -1; gg.FocusSeat = -1; gg.FocusTile = -1;
                    gg.Turn = 0; gg.CurPhase = Phase.WaitDiscard; gg.WaitDiscard = true; gg.Offers = new List<Claim>();
                    gg.Status = "请点击一张牌打出";
                    gg.Log.Clear();
                    gg.Log.Add("港门村林冲 打出 四筒");
                    gg.Log.Add("海坡湾巧云 打出 六筒");
                    gg.Log.Add("崖州公孙胜 打出 六条");
                    f.Invalidate(); f.Update();
                    for (int i = 0; i < 14; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(35); }
                    GuoBiaoMahjong.ReadyInfo rd = gg.ReadyStat(gg.P[0]);
                    File.AppendAllText(log, "Ready=" + rd.Ready + " Fan=" + rd.Fan + " 明细="
                        + string.Join("", rd.Fans.ConvertAll(x => GuoBiaoMahjong.MainForm.FanText(x) + "；").ToArray()) + "\r\n");
                    File.AppendAllText(log, "时钟=" + GuoBiaoMahjong.MainForm.ClockText(DateTime.Now) + "\r\n");
                    using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp.Save(Path.Combine(dir, "v2.3效果验证.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "v23 png ok\r\n");
                    // 追加自检：NPC（右家 seat1）胡牌结算亮牌——牌面替换牌背、含胡牌张
                    MethodInfo msr = tf.GetMethod("ShowResult", BindingFlags.NonPublic | BindingFlags.Instance);
                    gg.P[1].Hand.Clear();
                    int[] winHand = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 27 };
                    foreach (int t2 in winHand) gg.P[1].Hand.Add(t2);
                    gg.P[1].Melds.Clear();
                    gg.ShowWinSeat = 1; gg.CurPhase = Phase.HandOver;
                    gg.DrawnSeat = -1; gg.DrawnTile = -1; gg.FocusSeat = -1; gg.FocusTile = -1;
                    HandResult hr2 = new HandResult(); hr2.Draw = false; hr2.Winner = 1; hr2.SelfDraw = false; hr2.WinTile = 27; hr2.Fan = 8; hr2.Base = 8;
                    hr2.score = new Score(); hr2.score.Total = 8; hr2.score.Fans.Add("平胡 2分");
                    gg.LastResult = hr2;
                    msr.Invoke(f, new object[] { hr2 });
                    for (int i = 0; i < 14; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(35); }
                    using (Bitmap bmp3 = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp3, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp3.Save(Path.Combine(dir, "v2.3胡牌亮牌预览.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "win png ok\r\n");
                    // 追加自检：玩家点炮胡——胡牌张补画在手牌末尾并放大，NPC 恢复牌背
                    gg.ShowWinSeat = 0;
                    HandResult hr3 = new HandResult(); hr3.Draw = false; hr3.Winner = 0; hr3.SelfDraw = false; hr3.WinTile = 3; hr3.Fan = 26; hr3.Base = 8;
                    hr3.score = new Score(); hr3.score.Total = 26; hr3.score.Fans.Add("清一色 24分");
                    gg.LastResult = hr3;
                    msr.Invoke(f, new object[] { hr3 });
                    for (int i = 0; i < 14; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(35); }
                    using (Bitmap bmp4 = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp4, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp4.Save(Path.Combine(dir, "v2.3玩家胡牌亮牌预览.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "player win png ok\r\n");
                    f.Close();
                }
                else if (mode == "note")
                {
                    // v2.2 自检：8 番规则开启时，右侧栏差番提示展示
                    Application.EnableVisualStyles();
                    Settings.NoFanHu = false;   // 开启 8 番胡牌规则
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    Game gg = new Game(); gg.AutoSave = false; gg.P[0].Name = "三亚玩家";
                    fg.SetValue(f, gg); mw.Invoke(f, null); fi.SetValue(f, false);
                    gg.StartNewGame();
                    f.Show();
                    for (int i = 0; i < 160; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }   // 等发牌动画结束
                    // 注入一个典型差番牌型注解（自摸后结构可胡但番分不足）
                    gg.HuNote = RulesInfo.HuNote(6, new List<string>(new string[] { "混一色 6", "门前清 2" }));
                    f.Invalidate(); f.Update();
                    for (int i = 0; i < 12; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(35); }
                    using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp.Save(Path.Combine(dir, "差番提示预览.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "NoFanHu=" + Settings.NoFanHu + " WaitDiscard=" + gg.WaitDiscard
                        + " HuNoteLen=" + gg.HuNote.Length + " png ok\r\n");
                    f.Close();
                }
                else if (mode == "nag")
                {
                    // 自检：复现「30 秒无操作 → 催促语音轮播触发」链路
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fl = tf.GetField("lastAction", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fn = tf.GetField("nagSeatIdx", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    Game gg = new Game(); gg.AutoSave = false;
                    fg.SetValue(f, gg); mw.Invoke(f, null); fi.SetValue(f, false);
                    gg.StartNewGame();
                    f.Show();
                    for (int i = 0; i < 140; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }   // 等发牌动画结束
                    File.AppendAllText(log, "phase=" + gg.CurPhase + " WaitDiscard=" + gg.WaitDiscard + " Paused=" + gg.Paused + "\r\n");
                    fl.SetValue(f, DateTime.Now.AddSeconds(-40));   // 模拟 40 秒无操作
                    DateTime t0 = DateTime.Now;
                    for (int i = 0; i < 100; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }   // 观察 5 秒
                    int nags = (int)fn.GetValue(f);
                    File.AppendAllText(log, "nagCount=" + nags + " (5秒内" + (nags > 0 ? "已触发" : "未触发") + ")\r\n");
                    // 直接调用 MCI 播放，确认真实出声
                    string mv = Sound.VoiceFor(true), fv = Sound.VoiceFor(false);
                    File.AppendAllText(log, "男声=" + (mv == null ? "null" : Path.GetFileName(mv)) + " 女声=" + (fv == null ? "null" : Path.GetFileName(fv)) + "\r\n");
                    if (mv != null)
                    {
                        // 语音已打包为嵌入资源：验证资源存在并能加载
                        File.AppendAllText(log, "男声资源=" + mv + " 存在=" + Sound.VoiceReady(mv)
                            + " 女声资源=" + (fv == null ? "null" : fv) + " 存在=" + (fv == null ? false : Sound.VoiceReady(fv)) + "\r\n");
                        Sound.PlayVoice(mv);
                        Sound.Sfx("coin"); Sound.Sfx("ding");   // v2.1：合成音效改 MCI（临时 wav 缓存）
                        System.Threading.Thread.Sleep(300);
                        string tp = Path.GetTempPath();
                        File.AppendAllText(log, "PlayVoice 已调用（嵌入资源流播放）\r\n"
                            + "coin wav=" + File.Exists(Path.Combine(tp, "swj_sfx_coin.wav"))
                            + " ding wav=" + File.Exists(Path.Combine(tp, "swj_sfx_ding.wav")) + "\r\n");
                    }
                    f.Close();
                }
                else if (mode == "run50")
                {
                    // 前台自动对打 50 局：平时加速；有人积分临近庆祝档（距下一档≤40分）或
                    // 临近踢出线（≤-160 分）时恢复正常对局速度；字幕/花雨/音乐/结算面板
                    // 全程按真实节奏播放，面板弹出后自动点「下一局」
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fb = tf.GetField("bNext", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo frp = tf.GetField("resultPanel", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fbi = tf.GetField("bannerIdx", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fpk = tf.GetField("playerKicked", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo msr = tf.GetMethod("ShowResult", BindingFlags.NonPublic | BindingFlags.Instance);

                    int done = 0, hu = 0, draw = 0, totalFan = 0, maxFan = 0, celebCount = 0, kickCount = 0, slowLeft = 2;
                    bool waiting = false;
                    Action finish = null, mount = null;

                    Action<bool> setSpeed = delegate(bool normal)
                    {
                        Game g = (Game)fg.GetValue(f);
                        if (g == null) return;
                        if (normal) { g.NpcDelay = 480; g.FocusDwell = 1500; g.DealInterval = 42; return; }
                        bool near = false;
                        for (int i = 0; i < 4; i++)
                        {
                            int pts = g.P[i].Points;
                            if (pts >= 200 + g.Milestone[i] * 100 - 30) near = true;   // 下一手就可能触发庆祝（100 分档）
                            if (pts <= -70) near = true;                               // 临近/已过踢出线 -100
                        }
                        if (near && slowLeft > 0) { g.NpcDelay = 480; g.FocusDwell = 1500; g.DealInterval = 42; slowLeft--; }  // 恢复完整正常速度
                        else { g.NpcDelay = 30; g.FocusDwell = 45; g.DealInterval = 10; }                                  // 其余加速
                        if (!near) slowLeft = 2;                                                                                // 离开临界区恢复减速额度
                    };

                    Action step = delegate()
                    {
                        done++;
                        if (done >= 80 || (celebCount >= 1 && kickCount >= 1)) { finish(); return; }
                        setSpeed(false);
                        ((Game)fg.GetValue(f)).NextHand();
                    };

                    Action<HandResult> handler = delegate(HandResult r)
                    {
                        f.BeginInvoke((MethodInvoker)delegate
                        {
                            if (r.Draw) draw++; else { hu++; totalFan += r.Fan; if (r.Fan > maxFan) maxFan = r.Fan; }
                            Game cur = (Game)fg.GetValue(f);
                            if (cur != null && cur.Banners.Count > 0)
                            {
                                File.AppendAllText(log, "—— 第 " + (done + 1) + " 局触发字幕（恢复真实速度播放）：\r\n");
                                foreach (Game.Announce a in cur.Banners)
                                {
                                    File.AppendAllText(log, "      [" + (a.Celebrate ? "庆祝" : "踢出") + "] " + a.Text + "\r\n");
                                    if (a.Celebrate) celebCount++; else kickCount++;
                                }
                                setSpeed(true);
                                waiting = true;
                                msr.Invoke(f, new object[] { r });   // 弹字幕/花雨/音乐（真实节奏）
                            }
                            else step();
                        });
                    };

                    mount = delegate()
                    {
                        Game ng = new Game(); ng.AutoSave = false;
                        foreach (Player pp in ng.P) pp.Human = false;
                        ng.NpcDelay = 30; ng.FocusDwell = 45; ng.DealInterval = 10;
                        fg.SetValue(f, ng);
                        mw.Invoke(f, null);              // WireGame 重新绑定渲染与回调
                        fi.SetValue(f, false);
                        fpk.SetValue(f, false);
                        ng.HandOver = handler;
                        ng.StartNewGame();
                    };

                    finish = delegate()
                    {
                        StringBuilder s2 = new StringBuilder();
                        s2.Append("run50 完成: 局数=" + done + " 胡牌=" + hu + " 流局=" + draw
                            + " 庆祝=" + celebCount + " 踢出=" + kickCount
                            + " 平均番分=" + (hu > 0 ? Math.Round((double)totalFan / hu, 1).ToString() : "0")
                            + " 最高=" + maxFan + "\r\n");
                        Game cur = (Game)fg.GetValue(f);
                        if (cur != null) for (int i = 0; i < 4; i++) s2.Append("  " + cur.P[i].Name + " = " + cur.P[i].Points + " 分\r\n");
                        File.AppendAllText(log, s2.ToString());
                        Timer bye = new Timer(); bye.Interval = 2500;
                        bye.Tick += delegate(object s3, EventArgs e3) { bye.Stop(); f.Close(); };
                        bye.Start();
                    };

                    // 轮询：字幕播完 → 自动「下一局」；玩家被踢回主菜单 → 自动重开继续测试
                    Timer adv = new Timer(); adv.Interval = 150;
                    adv.Tick += delegate(object s, EventArgs e)
                    {
                        if (!waiting) return;
                        bool kicked = (bool)fpk.GetValue(f);
                        bool menu = (bool)fi.GetValue(f);
                        if (kicked && menu)
                        {
                            waiting = false;
                            done++;
                            if (done >= 80 || (celebCount >= 1 && kickCount >= 1)) { finish(); return; }
                            File.AppendAllText(log, "—— 玩家被踢字幕播毕，自动重开牌局继续\r\n");
                            mount();
                            return;
                        }
                        Panel rp = (Panel)frp.GetValue(f);
                        int bi = (int)fbi.GetValue(f);
                        if (bi == -1 && rp != null && rp.Visible)
                        {
                            waiting = false;
                            ((Button)fb.GetValue(f)).PerformClick();   // 隐藏面板 + 下一局
                            setSpeed(false);
                        }
                    };
                    adv.Start();

                    mount();
                    Settings.SfxOn = true;                              // v2.4：背景音乐已取消
                    f.WindowState = FormWindowState.Maximized;          // 显示器 1 上最大化
                    Application.Run(f);
                }
                else if (mode == "seat")
                {
                    // 布局自检：左右 NPC 塞满副露（3 碰 + 1 杠）、13 张暗牌、8 张牌河，截图核对冲突
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    Game gg = new Game(); gg.AutoSave = false; gg.P[0].Name = "三亚玩家";
                    fg.SetValue(f, gg); mw.Invoke(f, null); fi.SetValue(f, false);
                    gg.StartNewGame();
                    foreach (int s in new int[] { 1, 3 })
                    {
                        Player p = gg.P[s];
                        p.Hand = new List<int>();
                        for (int i = 0; i < 13; i++) p.Hand.Add(s == 1 ? i : 21 + i);
                        p.Melds = new List<Meld>
                        {
                            Meld.Make(Meld.Pong, 17, 1), Meld.Make(Meld.Pong, 13, 1),
                            Meld.Make(Meld.Pong, 4, 1), Meld.Make(Meld.Angang, 27, 1)
                        };
                        p.Discards = new List<int> { 2, 10, 18, 26, 30, 5, 21, 33 };
                    }
                    f.WindowState = FormWindowState.Maximized;
                    f.Show();
                    for (int i = 0; i < 120; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }
                    using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                        bmp.Save(Path.Combine(dir, "布局自检.png"), ImageFormat.Png);
                    }
                    File.AppendAllText(log, "seat png ok\r\n");
                    f.Close();
                }
                else if (mode == "clear")
                {
                    // v2.1 打穿展示：伪造 14 个 NPC 全部被踢记录，真实触发通关流程，窗口保持前台供确认
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo fh = typeof(Game).GetMethod("FinishHand", BindingFlags.NonPublic | BindingFlags.Instance);
                    Game gg = new Game(); gg.AutoSave = false; gg.P[0].Name = "老菜鸟";
                    fg.SetValue(f, gg); mw.Invoke(f, null); fi.SetValue(f, false);
                    gg.StartNewGame();
                    int sIdx = 30;
                    foreach (string[] n in Game.NpcPool)
                    {
                        gg.EverPlayed.Add(n[0]);
                        gg.KickedEver.Add(n[0]);     // 全部被踢过 → 本局再踢即打穿
                        gg.KickOrder.Add(n[0]);
                        gg.PeakScore[n[0]] = sIdx; sIdx += 7;
                    }
                    gg.PeakScore["老菜鸟"] = 350;
                    gg.EverPlayed.Remove(gg.P[1].Name); gg.EverPlayed.Remove(gg.P[2].Name); gg.EverPlayed.Remove(gg.P[3].Name);
                    gg.P[1].Points = -120; gg.P[2].Points = 260; gg.P[3].Points = 180;
                    f.Show();
                    for (int i = 0; i < 140; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }
                    FieldInfo fcs = tf.GetField("clearStage", BindingFlags.NonPublic | BindingFlags.Instance);
                    string[] shotNames = { "打穿_提示.png", "打穿_排行榜.png" };
                    bool[] shotDone = new bool[3];
                    Timer cap = new Timer(); cap.Interval = 250;
                    cap.Tick += delegate(object s, EventArgs e)
                    {
                        int cs = (int)fcs.GetValue(f);
                        if (cs < 0 || cs > 2 || shotDone[cs]) return;
                        shotDone[cs] = true;
                        using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                            bmp.Save(Path.Combine(dir, shotNames[cs]), ImageFormat.Png);
                        }
                        File.AppendAllText(log, "png: " + shotNames[cs] + " (stage=" + cs + ")\r\n");
                    };
                    cap.Start();
                    Score sc = new Score(); sc.Total = 8; sc.Fans.Add("碰碰胡 6分");
                    fh.Invoke(gg, new object[] { 0, -1, -1, true, sc, false });   // 玩家自摸 → 踢出字幕 → 打穿
                    Application.Run(f);   // 窗口保留在前台，供确认（可点按钮重开/返回）
                }
                else if (mode == "pause")
                {
                    // 精确自检：先手动装配 game（绕过菜单/昵称框），再最小化、恢复验证 Paused
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    Type tf = typeof(MainForm);
                    FieldInfo fg = tf.GetField("game", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fi = tf.GetField("inMenu", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo mw = tf.GetMethod("WireGame", BindingFlags.NonPublic | BindingFlags.Instance);
                    Game gg = new Game(); gg.AutoSave = false; gg.P[0].Name = "自检玩家";
                    fg.SetValue(f, gg);
                    mw.Invoke(f, null);
                    fi.SetValue(f, false);
                    gg.StartNewGame();
                    f.Show(); Application.DoEvents();   // 先创建窗口句柄，WindowState 变化才会触发 OnResize
                    f.WindowState = FormWindowState.Minimized;
                    File.AppendAllText(log, "minimized paused=" + gg.Paused + "\r\n");
                    f.WindowState = FormWindowState.Normal;
                    File.AppendAllText(log, "normal paused=" + gg.Paused + "\r\n");
                    f.WindowState = FormWindowState.Maximized;
                    File.AppendAllText(log, "maximized paused=" + gg.Paused + "\r\n");
                    f.Close();
                }
                else if (mode == "game")
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
                    {
                        File.AppendAllText(log, "EX: " + e.Exception + "\r\n");
                    };
                    Sound.DisableMidi = true;
                    Application.EnableVisualStyles();
                    MainForm f = new MainForm();
                    FieldInfo fi = typeof(MainForm).GetField("bNew", BindingFlags.NonPublic | BindingFlags.Instance);
                    Button b = (Button)fi.GetValue(f);
                    f.Shown += delegate(object s, EventArgs e)
                    {
                        // 自检：自动填昵称并确认（昵称框是模态的，用 UI 线程 Timer 异步发送按键）
                        Timer auto = new Timer(); auto.Interval = 700;
                        auto.Tick += delegate(object s2, EventArgs e2)
                        {
                            auto.Stop();
                            SendKeys.Send("三亚玩家{ENTER}");
                        };
                        auto.Start();
                        b.PerformClick();
                        File.AppendAllText(log, "clicked new game\r\n");
                    };
                    Application.Run(f);
                    File.AppendAllText(log, "form closed\r\n");
                }
                File.AppendAllText(log, "OK\r\n");
            }
            catch (Exception e) { File.AppendAllText(log, "EX: " + e + "\r\n"); }
        }
    }
}
