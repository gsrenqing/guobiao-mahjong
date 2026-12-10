﻿using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GuoBiaoMahjong
{
    public partial class MainForm : Form
    {
        Game game;
        bool inMenu = true;
        bool playerKicked;                       // 玩家被踢出牌局：继续游戏置灰
        // 字幕/花雨播放状态机（结算面板之前依次播完）
        List<Game.Announce> bannerList = new List<Game.Announce>();
        int bannerIdx = -1;
        DateTime bannerUntil;
        // 花雨粒子
        struct Petal { public double X, Y, Vx, Vy, Rot, Vr; public int Color; public int Size; }
        Petal[] petals = new Petal[0];
        static readonly int[] PetalColors = { 0xFF6C7A, 0xFFB6C1, 0xFFE08A, 0xFFD54F, 0xF8A5C2, 0xFF9AA2 };
        Button bNew, bContinue, bSound, bAbout, bExit, bBack, bNext;
        Button bAgain, bClearMenu;               // v2.1：通关面板按钮
        int clearStage = -1;                     // v2.1：-1 未打穿；0 通关字幕16s；1 排行榜18s；2 致谢+按钮
        DateTime clearUntil, clearSpawnNext;
        Panel resultPanel;
        Label rTitle, rBody;
        List<Button> offerBtns = new List<Button>();
        public List<Rectangle> handRects = new List<Rectangle>();
        Timer uiTimer;
        DateTime lastAction, lastNag;
        int nagSeatIdx;                // 催促轮播座位序（0=下家右手，1=对家上方，2=上家左侧）
        int tickN;
        int lastClockMinute = -1;     // v2.3：左上角时钟跨分钟刷新用

        // 弃牌归位动画
        public int flyTile = -1, flySeat = -1;
        public DateTime flyStart;
        public bool flying;

        // v2.7：全键盘焦点导航（方向键 + 回车；与安卓一致，不影响鼠标直接操作）
        int menuFocus = 0;      // 菜单序号 0新开 1继续 2设置 3关于 4退出
        int handFocus = -1;      // 手牌焦点序号
        int offerFocus = -1;     // 叫牌按钮焦点序号
        int clearFocus = 0;     // 通关页 0重开一局 1返回主菜单
        int prevFocusTile = -1, prevFocusSeat = -1;
        int[] prevDisc = new int[4];

        public MainForm()
        {
            Text = "三亚国标麻将 v2.7";   // v2.7 正式版标识
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            BackColor = Color.FromArgb(18, 58, 40);
            DoubleBuffered = true;
            // 关键：父窗体全屏自绘，禁止系统先擦背景再画子控件（这是提示框闪烁的根因）
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            MinimumSize = new Size(960, 620);
            // v2.5：继承上次退出时的位置、大小与最大化状态；无记录或位置无效时首次启动默认最大化
            int savedState;
            Rectangle saved = LoadWindowRect(out savedState);
            if (saved.Width > 0)
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = saved;
                if (savedState == 1) WindowState = FormWindowState.Maximized;
            }
            else
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = Screen.PrimaryScreen.WorkingArea;
                WindowState = FormWindowState.Maximized;
            }
            Sound.Init();
            KeyPreview = true;   // v2.7：主窗口先截获方向键/回车，走自绘焦点导航

            bNew = MenuButton("新开游戏", 0);
            bContinue = MenuButton("继续游戏", 1);
            bSound = MenuButton("游戏设置", 2);
            bAbout = MenuButton("关于", 3);
            bExit = MenuButton("退出", 4);
            bNew.Click += delegate { menuFocus = 0; StartGame(false); };
            bContinue.Click += delegate { menuFocus = 1; StartGame(true); };
            bSound.Click += delegate { menuFocus = 2; ShowSoundOptions(); };
            bAbout.Click += delegate { menuFocus = 3; ShowAbout(); };
            bExit.Click += delegate { menuFocus = 4; Application.Exit(); };

            // v2.1：通关面板两个选项按钮（绘制层见 UiPaint.DrawClearLayer）
            bAgain = MenuButton("重开一局", -1);
            bClearMenu = MenuButton("返回主菜单", -1);
            bAgain.Visible = false; bClearMenu.Visible = false;
            bAgain.Font = new Font("楷体", 14, FontStyle.Bold);
            bClearMenu.Font = new Font("楷体", 14, FontStyle.Bold);
            bAgain.Click += delegate { RestartSameName(); };
            bClearMenu.Click += delegate { EndClearToMenu(); };

            bBack = SmallButton("返回主菜单");
            bBack.Click += delegate { BackToMenu(); };   // v2.4：背景音乐取消，牌桌音乐开关一并移除

            resultPanel = new Panel();
            resultPanel.Size = new Size(460, 300);
            resultPanel.BackColor = Color.FromArgb(246, 242, 226);   // 必须不透明，半透明控件会随重绘闪烁
            resultPanel.BorderStyle = BorderStyle.FixedSingle;
            rTitle = new Label(); rTitle.Font = new Font("楷体", 22, FontStyle.Bold); rTitle.AutoSize = false;
            rTitle.Size = new Size(420, 44); rTitle.Location = new Point(20, 18); rTitle.TextAlign = ContentAlignment.MiddleCenter;
            rBody = new Label(); rBody.Font = new Font("Microsoft YaHei UI", 11); rBody.AutoSize = false;
            rBody.Size = new Size(420, 180); rBody.Location = new Point(20, 66);
            bNext = new Button(); bNext.Text = "下一局"; bNext.Size = new Size(140, 40);
            bNext.TabStop = false;
            bNext.Location = new Point(160, 250); bNext.Font = new Font("Microsoft YaHei UI", 12, FontStyle.Bold);
            bNext.Click += delegate { Sound.StopVoice(); resultPanel.Visible = false; if (game != null) game.NextHand(); };
            resultPanel.Controls.Add(rTitle); resultPanel.Controls.Add(rBody); resultPanel.Controls.Add(bNext);
            bNext.BringToFront();   // 防止正文标签盖住按钮上沿
            Controls.Add(resultPanel);
            resultPanel.Visible = false;

            // v2.2：差番提示改绘于右侧栏（DrawSideBar），不再使用独立标签控件

            uiTimer = new Timer(); uiTimer.Interval = 50;
            uiTimer.Tick += UiTick;
            uiTimer.Start();
            LayoutControls();
            ResetMenuFocus();   // v2.7：首屏焦点按有无存档落「继续/新开」
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // v2.7：启动后台检查一次更新，发现新版弹「软件更新」框
            UpdateChecker.StartAsync(this);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // OnPaint 已铺满整个客户区；禁止系统擦背景，避免子控件每帧闪烁
        }

        Button MenuButton(string text, int row)
        {
            Button b = new Button();
            b.Text = text; b.Size = new Size(260, 50);
            b.Font = new Font("楷体", 17, FontStyle.Bold);
            b.BackColor = Color.FromArgb(240, 236, 220);
            b.FlatStyle = FlatStyle.Flat;
            b.Tag = row;
            b.TabStop = false;   // v2.7：焦点自绘管理，关闭原生 Tab 停靠
            Controls.Add(b);
            return b;
        }

        Button SmallButton(string text)
        {
            Button b = new Button();
            b.Text = text; b.Size = new Size(118, 32);
            b.Font = new Font("Microsoft YaHei UI", 10);
            b.BackColor = Color.FromArgb(238, 232, 214);
            b.FlatStyle = FlatStyle.Flat;
            b.TabStop = false;
            Controls.Add(b);
            return b;
        }

        // v2.4：音乐开关与 UpdateMusicButton 已取消
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // ① 最小化自动暂停，恢复常规/最大化自动继续
            if (game != null)
            {
                if (WindowState == FormWindowState.Minimized) game.Paused = true;
                else { game.Paused = false; lastAction = DateTime.Now; lastNag = DateTime.Now; }
            }
            LayoutControls();
            Invalidate();
        }

        void LayoutControls()
        {
            if (bNew == null) return;   // 构造期间 MinimumSize 会提前触发 OnResize
            int W = ClientSize.Width, H = ClientSize.Height;
            int cx = W / 2 - 130, y0 = H / 2 - 80;
            bNew.Location = new Point(cx, y0);
            bContinue.Location = new Point(cx, y0 + 64);
            bSound.Location = new Point(cx, y0 + 128);
            bAbout.Location = new Point(cx, y0 + 192);
            bExit.Location = new Point(cx, y0 + 256);
            bool m = inMenu;
            bNew.Visible = m; bContinue.Visible = m; bSound.Visible = m; bAbout.Visible = m; bExit.Visible = m;
            // 通关两选项：v2.6 按整个窗口水平居中，按钮间留出明显间距（宽 260，间隙 60）
            int clearCx = W / 2;
            bAgain.Location = new Point(clearCx - 290, (int)(H * 0.80));
            bClearMenu.Location = new Point(clearCx + 30, (int)(H * 0.80));
            bContinue.Enabled = !playerKicked && Game.HasSave();
            bBack.Visible = !m;
            bBack.Location = new Point(W - 132, 12);   // v2.4b：靠右，占据 v2.2 版音乐开关的按钮位置
            Rectangle tb2 = TableRect();
            int tcx = tb2.X + tb2.Width / 2;
            resultPanel.Location = new Point(tcx - 230, H / 2 - 150);   // 结算面板同样按牌桌取中

            // 响应按钮：位于中央大牌正下方（仅在位置变化时赋值，避免子控件反复重绘）
            if (offerBtns.Count > 0)
            {
                int n = offerBtns.Count;
                int bw = 104, gap = 8;
                int total = n * bw + (n - 1) * gap;
                int x0 = tcx - total / 2;   // 吃/碰/杠/胡按钮组以牌桌取中
                int by = (int)(H * 0.10 + (H * 0.68) / 2 + 96);
                for (int i = 0; i < n; i++)
                {
                    Point want = new Point(x0 + i * (bw + gap), by);
                    if (offerBtns[i].Location != want) offerBtns[i].Location = want;
                }
            }
            // 通关页只保留两个结尾选项，隐藏右上角常驻小按钮
            if (clearStage >= 0) bBack.Visible = false;
        }

        void StartGame(bool resume)
        {
            if (resume && playerKicked) { Sound.Sfx("notify"); return; }
            if (!resume) playerKicked = false;
            Game g = resume ? Game.Load() : null;
            if (resume && g == null) { MessageBox.Show("没有找到有效存档，请新开游戏。"); return; }
            string nickname = "你";
            if (!resume)
            {
                nickname = AskNickname();
                if (nickname == null) return;   // 输入框点叉关闭：不开局
            }
            if (game != null) game.Pause();
            game = g != null ? g : new Game();
            if (!resume) game.P[0].Name = nickname;
            game.P[0].Gender = Settings.PlayerGender;   // v2.4：玩家性别（游戏设置勾选，默认女）
            WireGame();
            inMenu = false;
            resultPanel.Visible = false;
            handFocus = -1; offerFocus = -1; clearFocus = 0;   // v2.7：进入对局重置键盘焦点
            prevFocusTile = -1; prevFocusSeat = -1; flying = false; flyTile = -1;
            for (int i = 0; i < 4; i++) prevDisc[i] = game.P[i].Discards.Count;
            lastAction = DateTime.Now; lastNag = DateTime.Now;
            nagSeatIdx = 0;
            LayoutControls();
            if (resume) game.Resume();
            else game.StartNewGame();
            Invalidate();
        }

        // ===== 昵称输入：最多 6 个全角 = 12 个半角字符（中文/全角算 2） =====
        static int TextWidth(string s) { int w = 0; foreach (char c in s) w += c > 255 ? 2 : 1; return w; }

        string AskNickname()
        {
            using (Form f = new Form())
            {
                f.Text = "新开游戏"; f.Size = new Size(400, 190);
                f.StartPosition = FormStartPosition.CenterParent;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = false; f.MinimizeBox = false;
                f.BackColor = Color.FromArgb(240, 236, 220);
                Label lb = new Label(); lb.Text = "请填写您的昵称"; lb.Location = new Point(40, 20); lb.Size = new Size(300, 26);
                lb.Font = new Font("Microsoft YaHei UI", 11, FontStyle.Bold);
                TextBox tb = new TextBox(); tb.Location = new Point(40, 54); tb.Size = new Size(300, 30);
                tb.Font = new Font("Microsoft YaHei UI", 12);
                tb.MaxLength = 24;
                Label hint = new Label(); hint.Text = "最多 6 个全角字符（=12 个半角字符），留空默认「你」";
                hint.Location = new Point(40, 88); hint.Size = new Size(300, 22); hint.ForeColor = Color.Gray;
                hint.Font = new Font("Microsoft YaHei UI", 9);
                Button ok = new Button(); ok.Text = "确定"; ok.Location = new Point(90, 120); ok.Size = new Size(90, 34);
                ok.Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold);
                Button cancel = new Button(); cancel.Text = "取消"; cancel.Location = new Point(210, 120); cancel.Size = new Size(90, 34);
                cancel.Font = new Font("Microsoft YaHei UI", 10);
                string result = null;
                ok.Click += delegate
                {
                    if (TextWidth(tb.Text.Trim()) > 12)
                    { MessageBox.Show(f, "昵称过长：最多 6 个全角字符（=12 个半角字符）。", "提示"); return; }
                    result = tb.Text.Trim() == "" ? "你" : tb.Text.Trim();
                    f.Close();
                };
                cancel.Click += delegate { result = null; f.Close(); };
                foreach (Control c in new Control[] { lb, tb, hint, ok, cancel }) f.Controls.Add(c);
                f.ShowDialog(this);
                if (result == null) return null;
                return result == "" ? "你" : result;
            }
        }

        void WireGame()
        {
            game.Changed = delegate
            {
                // v2.4b：任何一方打出牌（中央大牌刚出现）→ 播报牌名语音，性别按发声者定（玩家=设置勾选）
                if (prevFocusTile < 0 && game.FocusTile >= 0)
                {
                    int vs = game.FocusSeat;
                    bool vmale = vs == 0 ? Settings.PlayerGender == 1 : game.P[vs].Gender == 1;
                    Sound.PlayTileVoice(game.FocusTile, vmale);
                }
                if (prevFocusTile >= 0 && game.FocusTile < 0)
                {
                    int s = prevFocusSeat;
                    if (s >= 0 && game.P[s].Discards.Count > prevDisc[s])
                    {
                        flyTile = prevFocusTile; flySeat = s;
                        flyStart = DateTime.Now; flying = true;
                    }
                }
                prevFocusTile = game.FocusTile;
                prevFocusSeat = game.FocusSeat;
                for (int i = 0; i < 4; i++) prevDisc[i] = game.P[i].Discards.Count;
                lastAction = DateTime.Now;
                LayoutControls();
                Invalidate();
            };
            game.ShowOffers = ShowOffers;
            game.HideOffers = HideOffers;
            game.HandOver = ShowResult;
            game.Sfx = delegate(string n) { Sound.Sfx(n); };
            // v2.4b：吃/碰/杠/胡了/自摸动作语音——按发声者（NPC 或玩家）性别选男女声，走语音队列
            game.Voice = delegate(int seat, string act)
            {
                bool male = seat == 0 ? Settings.PlayerGender == 1 : game.P[seat].Gender == 1;
                Sound.PlayActionVoice(act, male);
            };
            game.NpcDelay = 480;
        }

        void BackToMenu(bool skipSave = false)
        {
            if (game != null) { game.Pause(); if (!playerKicked && !skipSave) game.Save(); }
            Sound.StopMusic();
            HideOffers();
            bannerList.Clear(); bannerIdx = -1;
            resultPanel.Visible = false;
            inMenu = true;
            LayoutControls();
            ResetMenuFocus();   // v2.7：回菜单按有无存档落「继续/新开」
            Invalidate();
        }

        void ShowOffers(List<Claim> offers)
        {
            HideOffers();
            offerFocus = 0; handFocus = -1;   // v2.7：叫牌出现时焦点落第一个选项
            int max = Math.Min(offers.Count, 6);
            for (int i = 0; i < max; i++)
            {
                Claim c = offers[i];
                Button b = new Button();
                b.Text = c.Caption; b.Size = new Size(104, 36);
                b.Font = new Font("楷体", 13, FontStyle.Bold);
                b.BackColor = Color.FromArgb(250, 226, 150);
                b.FlatStyle = FlatStyle.Flat;
                b.TabStop = false;
                b.Tag = c;
                int idx = offerBtns.Count;
                b.Click += delegate(object s, EventArgs e)
                {
                    offerFocus = offerBtns.IndexOf((Button)s);
                    Claim cc = (Claim)((Button)s).Tag;
                    Sound.Sfx("click");
                    lastAction = DateTime.Now;
                    if (game != null) game.DoClaim(cc);
                };
                Controls.Add(b); offerBtns.Add(b);
            }
            Button pass = new Button();
            pass.Text = "过"; pass.Size = new Size(104, 36);
            pass.Font = new Font("楷体", 13, FontStyle.Bold);
            pass.BackColor = Color.FromArgb(226, 226, 220);
            pass.FlatStyle = FlatStyle.Flat;
            pass.TabStop = false;
            pass.Click += delegate
            {
                offerFocus = offerBtns.Count - 1;
                Sound.Sfx("click");
                lastAction = DateTime.Now;
                if (game != null) game.PassClaim();
            };
            Controls.Add(pass); offerBtns.Add(pass);
            ApplyOfferFocus();
            LayoutControls();
        }

        void HideOffers()
        {
            foreach (Button b in offerBtns) Controls.Remove(b);
            offerBtns.Clear();
            offerFocus = -1;   // v2.7：叫牌关闭后清空焦点
        }

        void ShowResult(HandResult r)
        {
            if (inMenu || game == null) return;
            // v2.6b：读档补做的打穿通关，直接进入通关流程
            if (game.ClearPending) { game.ClearPending = false; ShowClear(); return; }
            // ⑦ 本局有庆祝/踢出字幕：先依次播放，播完再出结算面板
            if (game.Banners.Count > 0)
            {
                bannerList = new List<Game.Announce>(game.Banners.ToArray());
                bannerIdx = -1;
                NextBanner();
                return;
            }
            ShowResultPanel(r);
        }

        void NextBanner()
        {
            bannerIdx++;
            if (bannerIdx >= bannerList.Count) { EndBanners(); return; }
            Game.Announce a = bannerList[bannerIdx];
            int secs = a.Celebrate ? 11 : 6;              // 庆祝字幕/撒花跟随庆祝音乐长度（11s）
            if (a.Seat == 0 && !a.Celebrate) secs = 10;   // 玩家被踢：字幕延长至 10 秒
            bannerUntil = DateTime.Now.AddSeconds(secs);
            if (a.Celebrate)
            {
                Sound.PlayMusic(true);
                SpawnPetals();
            }
            else Sound.PlayMusic(false);
            Invalidate();
        }

        void EndBanners()
        {
            bannerIdx = -1;
            petals = new Petal[0];
            bool kickedNpc = game.ClearPending;
            Game.Announce playerKick = null;
            if (game.Kicked[0]) playerKick = new Game.Announce();
            else for (int i = 1; i < 4; i++)
                if (game.Kicked[i] && !game.P[i].Human) kickedNpc = true;
            bannerList.Clear();
            if (playerKick != null)
            {
                // 玩家被踢出牌局：回主菜单，继续游戏置灰（存档删除）
                playerKicked = true;
                Game.DeleteSave();
                BackToMenu();
                bContinue.Enabled = false;
                return;
            }
            if (kickedNpc)
            {
                if (game.ClearPending) { game.ClearPending = false; ShowClear(); return; }   // v2.1：全部 NPC 被踢 → 通关流程
                for (int i = 0; i < 4; i++)
                    if (game.Kicked[i] && !game.P[i].Human) game.ReplaceNpc(i);
            }
            ShowResultPanel(game.LastResult);
        }

        // ===== v2.1 通关流程：字幕16秒 → 排行榜18秒 → 致谢 + 重开一局/返回主菜单 =====
        void ShowClear()
        {
            clearStage = 0;
            clearUntil = DateTime.Now.AddSeconds(16);
            clearSpawnNext = DateTime.Now.AddSeconds(5);
            SpawnPetals();
            Sound.PlayClearMusic();          // 打穿通关音乐：天涯海角旋律 ≥28s
            game.AutoSave = false;           // 通关流程期间不再写档
            Game.DeleteSave();               // 打穿后删除存档
            resultPanel.Visible = false;
            bannerList.Clear();
            bAgain.Visible = true; bClearMenu.Visible = true;   // 两选项按钮直接出现在打穿提示页
            clearFocus = 0; ApplyClearFocus();   // v2.7：通关页焦点默认「重开一局」
            LayoutControls();
            Invalidate();
        }

        void EndClearToMenu()
        {
            clearStage = -1;
            petals = new Petal[0];
            bAgain.Visible = false; bClearMenu.Visible = false;
            Sound.Sfx("click");
            BackToMenu(true);                // 打穿后不再写档
            Game.DeleteSave();
            bContinue.Enabled = false;       // 存档已删，继续游戏置灰
        }

        void RestartSameName()
        {
            string name = (game != null && game.P[0].Name != "") ? game.P[0].Name : "你";
            clearStage = -1;
            petals = new Petal[0];
            bAgain.Visible = false; bClearMenu.Visible = false;
            Sound.Sfx("click");
            Sound.StopMusic();
            Game g = new Game();             // 积分恢复 100，NPC 出场/被踢记录清零，沿用旧昵称
            g.P[0].Name = name;
            game = g;
            WireGame();
            inMenu = false;
            resultPanel.Visible = false;
            handFocus = -1; offerFocus = -1; clearFocus = 0;   // v2.7：进入对局重置键盘焦点
            prevFocusTile = -1; prevFocusSeat = -1; flying = false; flyTile = -1;
            for (int i = 0; i < 4; i++) prevDisc[i] = game.P[i].Discards.Count;
            lastAction = DateTime.Now; lastNag = DateTime.Now;
            nagSeatIdx = 0;
            LayoutControls();
            game.StartNewGame();
            Invalidate();
        }

        void ShowAbout()
        {
            Sound.Sfx("click");
            using (Form f = BuildAboutForm())
            {
                f.ShowDialog(this);
            }
        }

        // v2.2：弹窗构建独立成方法（自检预览用）；最后两行日期/地点/献辞居中
        public Form BuildAboutForm()
        {
            Form f = new Form();
            f.Text = "关于 三亚国标麻将"; f.Size = new Size(560, 370);
            f.StartPosition = FormStartPosition.CenterParent;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false; f.MinimizeBox = false;
            f.BackColor = Color.FromArgb(240, 236, 220);
            RichTextBox rtb = new RichTextBox();
            rtb.ReadOnly = true; rtb.BorderStyle = BorderStyle.None;
            rtb.BackColor = f.BackColor; rtb.WordWrap = true;
            rtb.ScrollBars = RichTextBoxScrollBars.None;   // 正文已完整显示，无需滚动条
            rtb.Location = new Point(22, 18); rtb.Size = new Size(510, 130);
            Font fMain = new Font("Microsoft YaHei UI", 11);
            Font fBody = new Font("Microsoft YaHei UI", 10);  // v2.4：版权正文缩一号，保证 3 行完整不越界
            Font fTib = new Font("Microsoft Himalaya", 11);   // 藏文标点 ༺ ༻ 专用字体
            string[] body = { "本游戏由", "༺", "格桑仁青", "༻",
                " & 老菜鸟Old Newbie & CodeBuddy编写，已在Gitee及GitHub免费开放源码，禁止一切售卖及商用。" };
            foreach (string p in body)
            {
                rtb.SelectionFont = (p == "༺" || p == "༻") ? fTib : fBody;
                rtb.AppendText(p);
            }
            rtb.SelectionStart = 0; rtb.ScrollToCaret();   // 打开时从顶部显示，避免自动滚到末尾
            // v2.4：版权行下依次为「语音由豆包生成」「版本 v2.4」「日期地点」「献辞」，逐行居中
            Label d0a = new Label(); d0a.Text = "本游戏全部语音经由豆包生成";
            d0a.Font = fMain; d0a.BackColor = Color.Transparent;
            d0a.TextAlign = ContentAlignment.MiddleCenter; d0a.Size = new Size(510, 28); d0a.Location = new Point(22, 150);
            Label d0b = new Label(); d0b.Text = "版本v2.7";
            d0b.Font = fMain; d0b.BackColor = Color.Transparent;
            d0b.TextAlign = ContentAlignment.MiddleCenter; d0b.Size = new Size(510, 28); d0b.Location = new Point(22, 180);
            // 日期、地点、献礼两行独立居中（不受文本框滚动影响）
            Label d1 = new Label(); d1.Text = "2026年12月·海南·三亚";
            d1.Font = fMain; d1.BackColor = Color.Transparent;
            d1.TextAlign = ContentAlignment.MiddleCenter; d1.Size = new Size(510, 28); d1.Location = new Point(22, 210);
            Label d2 = new Label(); d2.Text = "以此游戏献给我的娘亲——金达莱";
            d2.Font = fMain; d2.BackColor = Color.Transparent;
            d2.TextAlign = ContentAlignment.MiddleCenter; d2.Size = new Size(510, 28); d2.Location = new Point(22, 240);
            Button ok = new Button(); ok.Text = "确定"; ok.Size = new Size(100, 32);
            ok.Location = new Point(220, 290); ok.Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold);
            ok.Click += delegate { f.Close(); };
            f.Controls.Add(rtb); f.Controls.Add(d0a); f.Controls.Add(d0b); f.Controls.Add(d1); f.Controls.Add(d2); f.Controls.Add(ok);
            return f;
        }

        // 花雨粒子
        void SpawnPetals()
        {
            Random r = new Random();
            int W = ClientSize.Width;
            petals = new Petal[140];
            for (int i = 0; i < petals.Length; i++)
            {
                petals[i].X = r.NextDouble() * W;
                petals[i].Y = r.NextDouble() * ClientSize.Height - ClientSize.Height * 0.35;  // 一开始就有花瓣铺满画面
                petals[i].Vx = (r.NextDouble() - 0.5) * 2.4;
                petals[i].Vy = 1.6 + r.NextDouble() * 2.6;
                petals[i].Rot = r.NextDouble() * Math.PI * 2;
                petals[i].Vr = (r.NextDouble() - 0.5) * 0.22;
                petals[i].Color = PetalColors[r.Next(PetalColors.Length)];
                petals[i].Size = 6 + r.Next(9);
            }
        }

        void UpdatePetals()
        {
            if (petals.Length == 0) return;
            if (clearStage < 0 && DateTime.Now >= bannerUntil && bannerIdx < 0) { petals = new Petal[0]; return; }
            int H = ClientSize.Height;
            bool alive = false;
            for (int i = 0; i < petals.Length; i++)
            {
                petals[i].Y += petals[i].Vy;
                petals[i].X += petals[i].Vx + Math.Sin(petals[i].Rot) * 0.6;
                petals[i].Rot += petals[i].Vr;
                if (petals[i].Y < H + 20) alive = true; else petals[i].Y = -20;
            }
            if (!alive) petals = new Petal[0];
        }

        void ShowResultPanel(HandResult r)
        {
            resultPanel.Visible = true;
            if (r == null) r = new HandResult { Draw = true };
            if (r.Draw)
            {
                rTitle.Text = "荒庄流局";
                rBody.Text = "牌墙摸完，无人胡牌。本局不计分。\r\n\r\n当前比分：\r\n" + ScoreText();
            }
            else
            {
                rTitle.Text = game.P[r.Winner].Name + (r.SelfDraw ? " 自摸胡牌！" : " 胡牌！");
                string fans = r.score == null ? "" : string.Join("、", r.score.Fans.ToArray());
                rBody.Text = "番种分：" + r.Fan + " 分（底分 " + r.Base + "）\r\n"
                    + fans + "\r\n\r\n本局得分变化：\r\n" + DeltaText(r) + "\r\n\r\n累计：\r\n" + ScoreText();
            }
            Sound.Sfx("shuffle");
            LayoutControls();
            Invalidate();
        }

        string DeltaText(HandResult r)
        {
            string s = "";
            for (int i = 0; i < 4; i++)
                s += game.P[i].Name + "  " + (r.Deltas[i] >= 0 ? "+" : "") + r.Deltas[i] + "\r\n";
            return s;
        }

        string ScoreText()
        {
            string s = "";
            for (int i = 0; i < 4; i++) s += game.P[i].Name + "：" + game.P[i].Points + " 分   ";
            return s;
        }

        void ShowSoundOptions()
        {
            using (Form f = BuildSoundOptionsForm())
            {
                f.ShowDialog(this);
                if (game != null) game.Save();
            }
        }

        // v2.4：设置面板独立成方法（自检预览可截图验证）
        public Form BuildSoundOptionsForm()
        {
            Form f = new Form();
            f.Text = "游戏设置"; f.Size = new Size(560, 320);
                f.StartPosition = FormStartPosition.CenterParent;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = false; f.MinimizeBox = false;
                f.BackColor = Color.FromArgb(236, 232, 216);

                // v2.4：背景音乐已取消（音乐音量选项移除），仅保留音效音量
                Label l2 = new Label(); l2.Text = "音效音量 " + Settings.SfxVol; l2.Location = new Point(30, 28); l2.Size = new Size(190, 24);
                TrackBar t2 = new TrackBar(); t2.Minimum = 0; t2.Maximum = 100; t2.Value = Settings.SfxVol;
                t2.Location = new Point(230, 20); t2.Size = new Size(300, 44);   // 右移，避免盖住「音效音量 100」尾字
                t2.ValueChanged += delegate { Sound.SetSfxVolume(t2.Value); l2.Text = "音效音量 " + t2.Value; };

                // v2.4：玩家性别勾选项（互斥勾选，默认女）
                Label lg = new Label(); lg.Text = "玩家性别"; lg.Location = new Point(30, 90); lg.Size = new Size(110, 26);
                CheckBox cM = new CheckBox(); cM.Text = "男"; cM.Location = new Point(140, 88); cM.Size = new Size(70, 26);
                CheckBox cF = new CheckBox(); cF.Text = "女"; cF.Location = new Point(215, 88); cF.Size = new Size(70, 26);
                cM.Checked = Settings.PlayerGender == 1;
                cF.Checked = Settings.PlayerGender == 0;
                cM.CheckedChanged += delegate { if (cM.Checked) { cF.Checked = false; Settings.PlayerGender = 1; } };
                cF.CheckedChanged += delegate { if (cF.Checked) { cM.Checked = false; Settings.PlayerGender = 0; } };

                CheckBox cn = new CheckBox(); cn.Text = "胡牌不计番数（解除国标 8 番起胡限制）"; cn.Location = new Point(30, 152); cn.Size = new Size(510, 26);
                cn.Checked = Settings.NoFanHu;
                cn.CheckedChanged += delegate { Settings.NoFanHu = cn.Checked; if (game != null) game.Save(); };

                Button test = new Button(); test.Text = "试听音效"; test.Location = new Point(70, 204); test.Size = new Size(120, 34);
                // v2.4b：依次试听 吃→碰→杠→胡了→自摸 新语音（男女声随玩家性别设置）
                test.Click += delegate { Sound.PlaySample(Settings.PlayerGender == 1); };
                Button rules = new Button(); rules.Text = "规则速查"; rules.Location = new Point(220, 204); rules.Size = new Size(120, 34);
                rules.Click += delegate
                {
                    using (Form rf = new Form())
                    {
                        rf.Text = "三亚国标麻将 · 规则速查"; rf.Size = new Size(640, 520);
                        rf.StartPosition = FormStartPosition.CenterParent;
                        TextBox tb = new TextBox();
                        tb.Multiline = true; tb.ReadOnly = true; tb.ScrollBars = ScrollBars.Vertical;
                        tb.Dock = DockStyle.Fill; tb.WordWrap = true;
                        tb.Font = new Font("Microsoft YaHei UI", 11);
                        tb.Text = RulesInfo.Brief();
                        rf.Controls.Add(tb);
                        rf.ShowDialog(f);
                    }
                };
                Button ok = new Button(); ok.Text = "确定"; ok.Location = new Point(370, 204); ok.Size = new Size(120, 34);
                ok.Click += delegate { f.Close(); };
                foreach (Control c in new Control[] { l2, t2, lg, cM, cF, cn, test, rules, ok })
                { c.Font = new Font("Microsoft YaHei UI", 10); f.Controls.Add(c); }
                return f;
        }

        void UiTick(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized) return;   // 最小化：不催促、不重绘
            int min = DateTime.Now.Hour * 60 + DateTime.Now.Minute;  // v2.3：跨分钟强制重绘，菜单/结算界面时钟也走字
            if (min != lastClockMinute) { lastClockMinute = min; Invalidate(); }
            if (flying && (DateTime.Now - flyStart).TotalMilliseconds > 105) { flying = false; flyTile = -1; }   // v2.4：再加快一倍

            // ② 30 秒无操作：按右手(下家)→上方(对家)→左侧(上家)顺序轮播催促人声（性别匹配）
            if (!inMenu && game != null && !game.Paused && (game.WaitDiscard || game.WaitClaim))
            {
                double idle = (DateTime.Now - lastAction).TotalSeconds;
                if (idle > 30 && (DateTime.Now - lastNag).TotalSeconds >= 10)
                {
                    Sound.QueueVoice(Sound.VoiceFor(game.P[1 + nagSeatIdx % 3].Gender == 1), Sound.ActVoiceVol, true);   // v2.4b：催促走队列（可被玩家操作丢弃）
                    nagSeatIdx++;
                    lastNag = DateTime.Now;
                }
            }

            // ⑦ 字幕/花雨播放状态机：结算面板之前依次播完
            if (bannerIdx >= 0 && DateTime.Now >= bannerUntil) NextBanner();

            // v2.1 通关流程状态机：16 秒字幕 → 18 秒排行榜（撒花循环） → 致谢 + 按钮
            if (clearStage >= 0)
            {
                if (clearStage <= 1 && DateTime.Now >= clearSpawnNext) { SpawnPetals(); clearSpawnNext = DateTime.Now.AddSeconds(5); }
                if (clearStage == 0 && DateTime.Now >= clearUntil)
                {
                    clearStage = 1;
                    clearUntil = DateTime.Now.AddSeconds(18);
                    SpawnPetals();
                    Sound.Sfx("notify");
                }
                // 排行榜循环展示、撒花持续，按钮自通关起一直显示，不再有致谢页
                Invalidate();
            }

            UpdatePetals();

            if (inMenu) return;
            if (flying || bannerIdx >= 0 || petals.Length > 0 || clearStage >= 0) { Invalidate(); return; }   // 动画期保持重绘
            if (resultPanel.Visible) return;              // 结算面板显示时停止重绘，彻底消除闪烁
            if ((++tickN % 2) == 0) Invalidate();         // 常态 10Hz 重绘
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (inMenu || game == null || !game.WaitDiscard || game.Turn != 0) return;
            for (int i = 0; i < handRects.Count && i < game.P[0].Hand.Count; i++)
            {
                if (handRects[i].Contains(e.Location))
                {
                    handFocus = i;   // v2.7：鼠标点牌同步键盘焦点
                    Sound.StopVoice();   // v2.2：出牌立即打断催促语音
                    Sound.Sfx("click");
                    lastAction = DateTime.Now;
                    game.DoDiscard(0, game.P[0].Hand[i]);
                    return;
                }
            }
        }

        // ================= v2.7 全键盘焦点导航（方向键 + 回车；不影响鼠标） =================

        Button[] MenuButtons() { return new Button[] { bNew, bContinue, bSound, bAbout, bExit }; }

        void ResetMenuFocus()
        {
            // 有存档默认「继续游戏」，否则「新开游戏」；继续置灰时退回新开
            bool canContinue = bContinue.Enabled && Game.HasSave();
            menuFocus = canContinue ? 1 : 0;
            ApplyMenuFocus();
        }

        void ApplyMenuFocus()
        {
            Button[] bs = MenuButtons();
            Color normal = Color.FromArgb(240, 236, 220);
            Color hot = Color.FromArgb(255, 240, 178);
            for (int i = 0; i < bs.Length; i++)
                bs[i].BackColor = (i == menuFocus) ? hot : normal;
        }

        void ActivateMenu(int i)
        {
            switch (i)
            {
                case 0: StartGame(false); break;
                case 1: StartGame(true); break;
                case 2: ShowSoundOptions(); break;
                case 3: ShowAbout(); break;
                case 4: Application.Exit(); break;
            }
        }

        void ApplyOfferFocus()
        {
            Color normalClaim = Color.FromArgb(250, 226, 150);
            Color normalPass = Color.FromArgb(226, 226, 220);
            Color hot = Color.FromArgb(255, 240, 178);
            for (int i = 0; i < offerBtns.Count; i++)
            {
                bool isPass = i == offerBtns.Count - 1;
                offerBtns[i].BackColor = (i == offerFocus) ? hot : (isPass ? normalPass : normalClaim);
            }
        }

        void ApplyClearFocus()
        {
            Color normal = Color.FromArgb(240, 236, 220);
            Color hot = Color.FromArgb(255, 240, 178);
            bAgain.BackColor = (clearFocus == 0) ? hot : normal;
            bClearMenu.BackColor = (clearFocus == 1) ? hot : normal;
        }

        int DefaultHandFocus()
        {
            int n = game.P[0].Hand.Count;
            if (n <= 0) return -1;
            // 刚摸到的牌优先（与安卓一致）
            if (game.DrawnSeat == 0 && game.DrawnTile >= 0)
                for (int i = n - 1; i >= 0; i--) if (game.P[0].Hand[i] == game.DrawnTile) return i;
            return n - 1;   // 否则落最右手牌
        }

        void DiscardFocusedHand()
        {
            int n = game.P[0].Hand.Count;
            if (handFocus < 0 || handFocus >= n) handFocus = DefaultHandFocus();
            if (handFocus < 0) return;
            Sound.StopVoice();
            Sound.Sfx("click");
            lastAction = DateTime.Now;
            int tile = game.P[0].Hand[handFocus];
            handFocus = -1;   // 出牌后清空焦点，下轮重新落摸到的牌/最右
            game.DoDiscard(0, tile);
        }

        // v2.7：统一按键路由（方向键移动自绘焦点，回车/空格触发当前项）
        void RouteKey(Keys k)
        {
            bool dir = k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right;
            bool enter = k == Keys.Enter || k == Keys.Space;
            int d = (k == Keys.Down || k == Keys.Right) ? 1 : -1;

            if (inMenu)
            {
                Button[] bs = MenuButtons();
                int n = bs.Length;
                if (dir) { menuFocus = ((menuFocus + d) % n + n) % n; ApplyMenuFocus(); }
                if (enter) ActivateMenu(menuFocus);
                return;
            }

            if (clearStage >= 0)
            {
                if (dir) clearFocus = ((clearFocus + d) % 2 + 2) % 2;
                ApplyClearFocus();
                if (enter) { if (clearFocus == 0) bAgain.PerformClick(); else bClearMenu.PerformClick(); }
                return;
            }

            if (game == null) return;

            if (offerBtns.Count > 0)
            {
                int n = offerBtns.Count;
                if (offerFocus < 0) offerFocus = 0;
                if (dir) offerFocus = ((offerFocus + d) % n + n) % n;
                ApplyOfferFocus();
                if (enter) offerBtns[offerFocus].PerformClick();
                return;
            }

            if (resultPanel.Visible)
            {
                if (enter) bNext.PerformClick();
                return;
            }

            if (game.WaitDiscard && game.Turn == 0)
            {
                int n = game.P[0].Hand.Count;
                if (handFocus < 0) handFocus = DefaultHandFocus();
                if (dir && n > 0) handFocus = ((handFocus + d) % n + n) % n;
                if (enter) DiscardFocusedHand();
                Invalidate();
            }
        }

        // v2.7：框架层拦截方向键/回车（子按钮的原生对话导航会绕过 OnKeyDown，故在此兜底）
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (msg.Msg == 0x100)   // WM_KEYDOWN
            {
                RouteKey(keyData & Keys.KeyCode);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            RouteKey(keyData & Keys.KeyCode);
            return true;
        }

        // ===== v2.5 窗口位置/大小/最大化状态记忆（exe 目录下「窗口位置.cfg」） =====
        string WinRectFile() { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "窗口位置.cfg"); }

        Rectangle LoadWindowRect(out int state)
        {
            state = 0;
            try
            {
                string[] t = File.ReadAllText(WinRectFile()).Trim().Split(',');
                if (t.Length < 4) return Rectangle.Empty;
                int x = int.Parse(t[0]), y = int.Parse(t[1]), w = int.Parse(t[2]), h = int.Parse(t[3]);
                if (t.Length >= 5) state = int.Parse(t[4]);
                if (state != 0 && state != 1) state = 0;
                if (w < 400 || h < 300) return Rectangle.Empty;
                foreach (Screen sc in Screen.AllScreens)   // 位置有效性：主窗口至少落在某个屏幕内
                    if (sc.Bounds.Contains(x + 40, y + 40)) return new Rectangle(x, y, w, h);
                return Rectangle.Empty;
            }
            catch { state = 0; return Rectangle.Empty; }
        }

        void SaveWindowRect()
        {
            try
            {
                // 最大化时存 RestoreBounds，保证下次还原时仍是上次的窗口大小
                Rectangle r = (WindowState == FormWindowState.Normal) ? Bounds : RestoreBounds;
                // 最小化退出按普通状态恢复，避免下次启动即最小化
                int state = (WindowState == FormWindowState.Maximized) ? 1 : 0;
                if (r.Width < 400 || r.Height < 300) return;
                File.WriteAllText(WinRectFile(),
                    r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + state);
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveWindowRect();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (game != null) game.Save();
            Sound.Shutdown();
            base.OnFormClosed(e);
        }
    }
}
