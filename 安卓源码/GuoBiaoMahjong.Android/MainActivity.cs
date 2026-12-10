using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using GuoBiaoMahjong;
using System;
using System.Collections.Generic;
using System.Threading;

namespace GuoBiaoMahjong.Android
{
    /// <summary>v2.5 安卓主活动：强制横屏、SurfaceView 全屏自绘。</summary>
    [Activity(Label = "三亚国标麻将 v2.7", MainLauncher = true, Exported = true,
        ScreenOrientation = ScreenOrientation.Landscape,
        Theme = "@android:style/Theme.NoTitleBar.Fullscreen",
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
    [IntentFilter(new[] { "android.intent.action.MAIN" },
        Categories = new[] { "android.intent.category.LAUNCHER", "android.intent.category.LEANBACK_LAUNCHER" })]
    public class MainActivity : Activity
    {
        public Game game;
        public GameView view;
        public bool hasSave;
        bool resumePending;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            Window.AddFlags(WindowManagerFlags.KeepScreenOn);
            RequestedOrientation = ScreenOrientation.Landscape;
            AndroidPaths.SaveDir = FilesDir.AbsolutePath;
            DroidVoice.Init(this);

            view = new GameView(this);
            SetContentView(view);

            hasSave = Game.HasSave();
            view.DefaultMenuFocus();
            if (hasSave) { game = Game.Load(); resumePending = game != null; }
            if (game == null)
            {
                // 首次运行只建一个空局供菜单绘制，不写存档，等新开游戏时先输入昵称
                game = new Game();
                game.P[0].Name = "你";
            }
            game.P[0].Gender = Settings.PlayerGender;
            view.game = game;
            game.NpcDelay = 480;
            BindGame(game);

            // v2.7：启动后台检查一次更新，发现新版弹「软件更新」浮层
            System.Threading.Thread th = new System.Threading.Thread(new System.Threading.ThreadStart(delegate
            {
                string u;
                UpdateManifest m = UpdateCore.CheckRemote(out u);
                if (m == null) return;
                RunOnUiThread(delegate { view.ShowUpdate(m, u); });
            }));
            th.IsBackground = true;
            th.Start();
        }

        static int TextWidth(string s)
        {
            int w = 0;
            foreach (char c in s) w += c > 255 ? 2 : 1;
            return w;
        }

        public void AskNickname()
        {
            RunOnUiThread(delegate
            {
                var input = new EditText(this)
                {
                    Hint = "最多 6 个全角字符（=12 个半角字符），留空默认「你」"
                };
                input.InputType = global::Android.Text.InputTypes.ClassText;
                new AlertDialog.Builder(this)
                    .SetTitle("新开游戏")
                    .SetMessage("请填写您的昵称")
                    .SetView(input)
                    .SetPositiveButton("确定", (sender, args) =>
                    {
                        string nick = input.Text == null ? "" : input.Text.Trim();
                        if (TextWidth(nick) > 12)
                        {
                            Toast.MakeText(this, "昵称过长：最多 6 个全角字符（=12 个半角字符）。", ToastLength.Short).Show();
                            return;
                        }
                        if (view != null) view.StartNewWithNickname(nick == "" ? "你" : nick);
                    })
                    .SetNegativeButton("取消", (sender, args) =>
                    {
                        if (view != null) view.LeaveMenuForDialog();
                    })
                    .Show();
            });
        }

        public void ContinueGame()
        {
            Game g = Game.Load();
            if (g == null) { hasSave = false; return; }
            game = g;
            if (view != null) view.game = g;
            BindGame(g);
            g.P[0].Gender = Settings.PlayerGender;
            g.NpcDelay = 480;
            g.Resume();
            if (view != null) view.EnterGame();
        }

        public void BindGame(Game g)
        {
            int prevFocusTile = -1;
            g.Changed = delegate
            {
                // 与 Windows Ui.cs 一致：中央大牌刚出现时播报牌名
                if (prevFocusTile < 0 && g.FocusTile >= 0)
                {
                    int vs = g.FocusSeat;
                    bool vmale = vs == 0 ? Settings.PlayerGender == 1 : g.P[vs].Gender == 1;
                    DroidVoice.PlayTile(g.FocusTile, vmale);
                }
                prevFocusTile = g.FocusTile;
                if (view != null) { view.NoteAction(); view.Wake(); }
            };
            g.HandOver = delegate { if (view != null) view.Wake(); };
            g.Sfx = delegate(string name) { DroidVoice.PlaySfx(name); };
            g.Voice = delegate(int seat, string act)
            {
                bool male = seat == 0 ? Settings.PlayerGender == 1 : g.P[seat].Gender == 1;
                DroidVoice.PlayVoice(act, male);
            };
        }

        public override bool OnKeyDown(Keycode keyCode, KeyEvent e)
        {
            if (view != null && view.HandleKey(keyCode)) return true;
            return base.OnKeyDown(keyCode, e);
        }

        protected override void OnPause()
        {
            base.OnPause();
            if (hasSave && game != null) { game.Pause(); game.Save(); }
            DroidVoice.StopAll();
        }

        protected override void OnResume()
        {
            base.OnResume();
            if (resumePending && game != null) { resumePending = false; game.Resume(); }
        }

        protected override void OnDestroy()
        {
            DroidVoice.Shutdown();
            base.OnDestroy();
        }
    }

    /// <summary>牌桌自绘视图：坐标按 Windows UiPaint.cs 的比例公式与固定控件尺寸换算。</summary>
    public class GameView : SurfaceView, ISurfaceHolderCallback, Java.Lang.IRunnable
    {
        public Game game;
        readonly MainActivity act;
        Thread thread;
        volatile bool running;
        readonly object wakeLock = new object();

        int tvFocus = -1, tvClaim = -1;
        int tvMenu = 0, tvSet = 0;
        // v2.7：更新提示浮层状态
        bool updShown;
        UpdateManifest updManifest;
        string updUrl;
        bool updIgnore;
        int updFocus;
        RectF updOkRect, updSkipRect, updIgnoreRect;
        List<Btn> btns = new List<Btn>();
        List<Btn> setBtns = new List<Btn>();
        List<RectF> handRects = new List<RectF>();
        List<RectF> menuRects = new List<RectF>();
        bool inMenu = true, inSettings = false, inAbout = false;

        DateTime lastAction = DateTime.Now, lastNag = DateTime.Now;
        int nagSeatIdx;

        // v2.6 里程碑庆祝 / 踢人 / 通关花雨状态（对齐 PC Ui.cs）
        List<Game.Announce> bannerList = new List<Game.Announce>();
        int bannerIdx = -1;
        DateTime bannerUntil;
        bool bannersApplied;
        int clearStage = -1;
        DateTime clearUntil, clearSpawnNext;
        readonly List<Petal> petals = new List<Petal>();
        readonly Random petalRnd = new Random();
        class Petal { public float X, Y, Vx, Vy, Rot, Size; public int Color; }
        int viewW, viewH;
        static readonly int[] PetalColors = { 0xD8322E, 0xE8CA84, 0xF26D8B, 0x6CC08A, 0xF2B23D };

        readonly Dictionary<int, Bitmap> tileBmp = new Dictionary<int, Bitmap>();
        Bitmap backBmp;

        class Btn { public string Text; public RectF Rect; public int OfferIdx; public bool Pass; public int Action; }

        public GameView(Context c) : base(c)
        {
            act = (MainActivity)c;
            Holder.AddCallback(this);
            Focusable = true;
            FocusableInTouchMode = true;
            LoadTiles();
        }

        void LoadTiles()
        {
            try
            {
                for (int t = 0; t < 34; t++)
                    using (var s = Context.Assets.Open("tiles/t" + t.ToString("00") + ".png"))
                        tileBmp[t] = BitmapFactory.DecodeStream(s);
                using (var s = Context.Assets.Open("tiles/back.png"))
                    backBmp = BitmapFactory.DecodeStream(s);
            }
            catch (Exception) { }
        }

        public void Wake() { lock (wakeLock) Monitor.Pulse(wakeLock); }
        public void NoteAction() { lastAction = DateTime.Now; }

        public void SurfaceCreated(ISurfaceHolder h)
        {
            running = true;
            thread = new Thread(Run) { IsBackground = true };
            thread.Start();
        }

        public void SurfaceChanged(ISurfaceHolder h, Format f, int w, int hh) { Wake(); }
        public void SurfaceDestroyed(ISurfaceHolder h) { running = false; Wake(); }

        public void Run()
        {
            while (running)
            {
                Draw();
                CheckNag();
                AdvanceTimers();
                lock (wakeLock) Monitor.Wait(wakeLock, 120);
            }
        }

        void CheckNag()
        {
            if (inMenu || game == null || game.Paused || !(game.WaitDiscard || game.WaitClaim)) return;
            if ((DateTime.Now - lastAction).TotalSeconds <= 30) return;
            if ((DateTime.Now - lastNag).TotalSeconds < 10) return;
            int seat = 1 + nagSeatIdx % 3;
            bool male = game.P[seat] != null && game.P[seat].Gender == 1;
            DroidVoice.PlayNag(DroidVoice.VoiceFor(male));
            nagSeatIdx++;
            lastNag = DateTime.Now;
        }

        // ===== v2.6 里程碑庆祝 / 踢人 / 通关（对齐 PC Ui.cs 状态机） =====
        void AdvanceTimers()
        {
            if (bannerIdx >= 0 && DateTime.Now >= bannerUntil) NextBanner();
            if (clearStage >= 0)
            {
                if (DateTime.Now >= clearSpawnNext) { SpawnPetals(); clearSpawnNext = DateTime.Now.AddSeconds(4); }
                UpdatePetals();
                if (clearStage == 0 && DateTime.Now >= clearUntil)
                {
                    clearStage = 1;
                    clearUntil = DateTime.Now.AddSeconds(18);
                    SpawnPetals();
                }
            }
        }

        void NextBanner()
        {
            bannerIdx++;
            if (bannerIdx >= bannerList.Count) { bannerIdx = -1; EndBanners(); return; }
            Game.Announce a = bannerList[bannerIdx];
            double secs = a.Celebrate ? 11 : (a.Seat == 0 ? 10 : 6);   // 庆祝字幕/撒花跟随音乐长度（11s）
            bannerUntil = DateTime.Now.AddSeconds(secs);
            if (a.Celebrate) { SpawnPetals(); DroidVoice.PlayMusic(true); }
            else DroidVoice.PlayMusic(false);
        }

        void EndBanners()
        {
            petals.Clear();
            bool playerKick = game.Kicked[0];
            bool npcKick = game.ClearPending;
            for (int i = 1; i < 4; i++)
                if (game.Kicked[i] && !game.P[i].Human) npcKick = true;
            if (playerKick)
            {
                Game.DeleteSave();
                act.hasSave = false;
                ResetToMenu();
                return;
            }
            if (npcKick)
            {
                if (game.ClearPending)
                {
                    game.ClearPending = false;
                    StartClear();
                }
                else
                {
                    for (int i = 1; i < 4; i++)
                        if (game.Kicked[i] && !game.P[i].Human) game.ReplaceNpc(i);
                }
            }
        }

        void StartClear()
        {
            clearStage = 0;
            clearUntil = DateTime.Now.AddSeconds(16);
            clearSpawnNext = DateTime.Now.AddSeconds(5);
            game.AutoSave = false;
            Game.DeleteSave();
            act.hasSave = false;
            DroidVoice.PlayClearMusic();
            SpawnPetals();
        }

        void ResetClearState()
        {
            clearStage = -1;
            petals.Clear();
        }

        void ResetToMenu()
        {
            bannerList.Clear();
            bannerIdx = -1;
            bannersApplied = false;
            ResetClearState();
            DroidVoice.StopMusic();
            inMenu = true;
            inSettings = false;
            inAbout = false;
            tvFocus = -1; tvClaim = -1;
            DefaultMenuFocus();
            Wake();
        }

        // v2.7：菜单自动焦点——首次启动（无存档）落「新开游戏」；之后有存档落「继续游戏」
        public void DefaultMenuFocus()
        {
            tvMenu = act.hasSave ? 1 : 0;
        }

        // ===== v2.7：更新提示浮层 =====
        public void ShowUpdate(UpdateManifest m, string url)
        {
            updShown = true;
            updManifest = m;
            updUrl = url;
            updIgnore = false;
            updFocus = 0;
            Wake();
        }

        void OpenUpdateUrl()
        {
            try
            {
                var i = new Intent(Intent.ActionView, global::Android.Net.Uri.Parse(updUrl));
                i.SetFlags(ActivityFlags.NewTask);
                act.StartActivity(i);
            }
            catch { }
        }

        void CloseUpdate(bool accept)
        {
            if (updIgnore && updManifest != null) Game.SaveIgnoredVersion(updManifest.Code);
            if (accept) OpenUpdateUrl();
            updShown = false;
            Wake();
        }

        void DrawUpdateDialog(Canvas c, int W, int H)
        {
            float s = UiScale(W, H);
            c.DrawColor(Color.Argb(170, 0, 0, 0));
            float pw = Math.Min(W * 0.62f, 560 * s), ph = Math.Min(H * 0.62f, 360 * s);
            float px = (W - pw) / 2f, py = (H - ph) / 2f;
            var panel = new RectF(px, py, px + pw, py + ph);
            using (var p = new Paint(PaintFlags.AntiAlias) { Color = Color.Rgb(246, 242, 226) }) c.DrawRect(panel, p);
            using (var b = StrokePaint(Color.Rgb(120, 96, 60), 2 * s)) c.DrawRect(panel, b);

            using (var f = FontPaint(Math.Max(18, 24 * s), true, Color.Rgb(40, 40, 40)))
                Center(c, "发现新版本 " + (updManifest == null ? "" : updManifest.Version), f, W / 2f, py + 34 * s);

            string note = updManifest == null || string.IsNullOrEmpty(updManifest.Note) ? "有新版本可供更新。" : updManifest.Note;
            using (var f = FontPaint(Math.Max(13, 15 * s), false, Color.Rgb(60, 60, 60)))
                Center(c, note, f, W / 2f, py + 84 * s);

            float bw = 130 * s, bh = 40 * s, gap = 24 * s;
            float bx = W / 2f - bw - gap / 2f, by = py + ph - 104 * s;
            updOkRect = new RectF(bx, by, bx + bw, by + bh);
            updSkipRect = new RectF(bx + bw + gap, by, bx + bw + gap + bw, by + bh);
            DrawButton(c, updOkRect, "确定", updFocus == 0, Color.Rgb(250, 226, 150));
            DrawFocusFrame(c, updOkRect, updFocus == 0);
            DrawButton(c, updSkipRect, "跳过", updFocus == 1, Color.Rgb(226, 226, 220));
            DrawFocusFrame(c, updSkipRect, updFocus == 1);

            float ix = W / 2f - 90 * s, iy = py + ph - 48 * s;
            updIgnoreRect = new RectF(ix, iy, ix + 180 * s, iy + 30 * s);
            string mark = updIgnore ? "☑" : "☐";
            using (var f = FontPaint(Math.Max(13, 15 * s), false, Color.Rgb(40, 40, 40)))
                Center(c, mark + " 忽略此版本", f, W / 2f, iy + 18 * s);
            DrawFocusFrame(c, updIgnoreRect, updFocus == 2);
        }

        void StartNextHand()
        {
            bannersApplied = false;
            bannerList.Clear();
            bannerIdx = -1;
            petals.Clear();
            game.NextHand();
        }

        void RestartSameName()
        {
            string nick = game.P[0].Name;
            ResetClearState();
            DroidVoice.StopMusic();
            bannerList.Clear(); bannerIdx = -1; bannersApplied = false;
            StartNew(nick);
            inMenu = false;
        }

        void EndClearToMenu()
        {
            ResetClearState();
            ResetToMenu();
        }

        void SpawnPetals()
        {
            int n = 18;
            for (int i = 0; i < n; i++)
            {
                petals.Add(new Petal
                {
                    X = petalRnd.Next(0, Math.Max(1, viewW)),
                    Y = -petalRnd.Next(10, 120),
                    Vx = (float)(petalRnd.NextDouble() * 1.6 - 0.8),
                    Vy = (float)(1.2 + petalRnd.NextDouble() * 1.8),
                    Rot = (float)(petalRnd.NextDouble() * 6.28),
                    Size = (float)(6 + petalRnd.NextDouble() * 7),
                    Color = PetalColors[petalRnd.Next(PetalColors.Length)]
                });
            }
        }

        void UpdatePetals()
        {
            foreach (Petal p in petals) { p.X += p.Vx; p.Y += p.Vy; p.Rot += 0.05f; }
            petals.RemoveAll(delegate (Petal p) { return p.Y > viewH + 30; });
        }

        void DrawPetals(Canvas c)
        {
            using (var p = new Paint(PaintFlags.AntiAlias))
            {
                foreach (Petal pt in petals)
                {
                    p.Color = Color.Rgb((pt.Color >> 16) & 255, (pt.Color >> 8) & 255, pt.Color & 255);
                    c.Save();
                    c.Rotate(pt.Rot, pt.X, pt.Y);
                    c.DrawOval(pt.X - pt.Size / 2, pt.Y - pt.Size, pt.X + pt.Size / 2, pt.Y + pt.Size, p);
                    c.Restore();
                }
            }
        }

        void DrawBannerLayer(Canvas c, RectF t, int W, int H)
        {
            using (var dim = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(150, 0, 0, 0) })
                c.DrawRect(0, 0, W, H, dim);
            DrawPetals(c);
            if (bannerIdx < 0 || bannerIdx >= bannerList.Count) return;
            Game.Announce a = bannerList[bannerIdx];
            float s = UiScale(W, H);
            using (var f = FontPaint(Math.Max(20, 30 * s), true, a.Celebrate ? Color.Rgb(214, 32, 32) : Color.Rgb(10, 10, 10)))
            {
                float tw = f.MeasureText(a.Text);
                float x = t.Left + (t.Width() - tw) / 2f;
                float y = H * 0.30f;
                var bg = new RectF(x - 26 * s, y - 16 * s, x + tw + 26 * s, y + f.TextSize + 14 * s);
                using (var bgp = new Paint(PaintFlags.AntiAlias) { Color = a.Celebrate ? Color.Argb(215, 255, 244, 214) : Color.Argb(215, 246, 242, 226) })
                    c.DrawRect(bg, bgp);
                using (var bd = StrokePaint(a.Celebrate ? Color.Rgb(214, 32, 32) : Color.Rgb(10, 10, 10), 3))
                    c.DrawRect(bg, bd);
                Center(c, a.Text, f, t.Left + t.Width() / 2f, y);
            }
        }

        void DrawClearLayer(Canvas c, RectF t, int W, int H)
        {
            using (var shader = new LinearGradient(0, 0, W, H, Color.Rgb(14, 52, 36), Color.Rgb(30, 104, 70), Shader.TileMode.Clamp))
            using (var paint = new Paint(PaintFlags.AntiAlias))
            { paint.SetShader(shader); c.DrawRect(0, 0, W, H, paint); }
            DrawPetals(c);
            float s = UiScale(W, H);
            float tcx = W / 2f;   // 打穿通关页：整窗口水平居中（不再跟随牌桌区域）
            if (clearStage == 0)
            {
                using (var f = FontPaint(Math.Max(26, 40 * s), true, Color.Rgb(214, 32, 32)))
                    Center(c, "您已击败全部对手 打穿游戏", f, tcx, H * 0.45f);
            }
            else
            {
                using (var f = FontPaint(Math.Max(24f, 44.8f * s), true, Color.Rgb(232, 202, 132)))
                    Center(c, "最高分数排行榜", f, tcx, H * 0.30f);
                var rank = new List<KeyValuePair<string, int>>();
                foreach (KeyValuePair<string, int> kv in game.PeakScore) rank.Add(kv);
                rank.Sort(delegate (KeyValuePair<string, int> x, KeyValuePair<string, int> y) { return y.Value.CompareTo(x.Value); });
                int show = Math.Min(rank.Count, 6);   // v2.6：排行榜只取本机历史高分前六名
                float y0 = H * 0.37f;
                for (int i = 0; i < show; i++)
                {
                    string line = "第" + (i + 1) + "名  " + rank[i].Key + "  " + rank[i].Value + " 分";
                    using (var f = FontPaint(Math.Max(16, 24 * s), true, i == 0 ? Color.Rgb(232, 202, 132) : Color.Rgb(220, 232, 222)))
                        Center(c, line, f, tcx, y0 + i * 40 * s);
                }
            }
            float bw = 150 * s, bh = 38 * s, gap = 20 * s;
            float bx = tcx - bw - gap / 2f, by = H * 0.80f;
            var r1 = new RectF(bx, by, bx + bw, by + bh);
            var r2 = new RectF(bx + bw + gap, by, bx + bw + gap + bw, by + bh);
            DrawButton(c, r1, "重开一局", tvClaim == 0, Color.Rgb(240, 236, 220));
            DrawFocusFrame(c, r1, tvClaim == 0);
            DrawButton(c, r2, "返回主菜单", tvClaim == 1, Color.Rgb(240, 236, 220));
            DrawFocusFrame(c, r2, tvClaim == 1);
            btns.Add(new Btn { Text = "重开一局", Rect = r1, Action = 200 });
            btns.Add(new Btn { Text = "返回主菜单", Rect = r2, Action = 201 });
        }

        RectF TableRect(int W, int H)
        {
            // 同时参考宽和高：窄屏不给过宽侧栏，宽屏/电视把侧栏拉宽，避免固定 16:9 观感
            float side = Math.Min(W * 0.145f, Math.Max(120, H * 0.29f));
            float x = (int)(W * 0.045f);
            float y = (int)(H * 0.085f);
            return new RectF(x, y, W - side - x - (int)(W * 0.02f), y + (int)(H * 0.70f));
        }

        // 不再用 PC 的 34/58 像素硬上限：手机、平板、电视按实际宽度同比放大
        float SmallW(int W) { return Math.Max(22, W / 40f); }
        float SmallH(int W) { return SmallW(W) * 1.4f; }
        float HandW(int W) { return Math.Max(38, W / 24f); }
        float HandH(int W) { return HandW(W) * 1.42f; }
        float UiScale(int W, int H) { return Math.Max(0.75f, Math.Min(W / 1264f, H / 721f)); }

        static readonly Color FELT = Color.Rgb(26, 96, 66);
        static readonly Color FELT2 = Color.Rgb(20, 78, 54);
        static readonly Color GOLD = Color.Rgb(232, 202, 132);
        static readonly Color FELT_BG = Color.Rgb(12, 44, 30);

        void Draw()
        {
            if (!Holder.Surface.IsValid) return;
            Canvas c = Holder.LockCanvas();
            if (c == null) return;
            try
            {
                int W = Width, H = Height;
                viewW = W; viewH = H;
                if (game == null) { c.DrawColor(FELT_BG); return; }
                if (inMenu) PaintMenu(c, W, H);
                else if (inSettings) PaintSettings(c, W, H);
                else if (inAbout) PaintAbout(c, W, H);
                else PaintTable(c, W, H);
                if (updShown) DrawUpdateDialog(c, W, H);
            }
            catch (Exception) { }
            finally { try { Holder.UnlockCanvasAndPost(c); } catch { } }
        }

        void PaintMenu(Canvas c, int W, int H)
        {
            using (var shader = new LinearGradient(0, 0, W, H, Color.Rgb(14, 52, 36), Color.Rgb(30, 104, 70), Shader.TileMode.Clamp))
            using (var paint = new Paint(PaintFlags.AntiAlias))
            {
                paint.SetShader(shader);
                c.DrawRect(0, 0, W, H, paint);
            }

            using (var title = FontPaint(Math.Max(28, H * 0.086f), true, GOLD))
                Center(c, "三亚国标麻将", title, W / 2f, H * 0.16f);
            using (var sub = FontPaint(Math.Max(12, H * 0.024f), false, Color.Rgb(200, 224, 206)))
                Center(c, "v2.7", sub, W / 2f, H * 0.252f);

            menuRects.Clear();
            string[] items = { "新开游戏", "继续游戏", "游戏设置", "关于", "退出" };
            float bw = Math.Min(W * 0.24f, 280) * 1.8f, bh = Math.Max(32, H * 0.055f) * 1.8f;
            float x = (W - bw) / 2f, y = H * 0.36f;
            for (int i = 0; i < items.Length; i++)
            {
                var r = new RectF(x, y + i * (bh + 8), x + bw, y + i * (bh + 8) + bh);
                bool enabled = i != 1 || act.hasSave;
                bool focused = inMenu && i == tvMenu && enabled;
                DrawButton(c, r, items[i], focused, enabled ? Color.Rgb(240, 236, 220) : Color.Rgb(104, 104, 104), 1.8f);
                DrawFocusFrame(c, r, focused);
                menuRects.Add(r);
            }
            DrawClock(c, W, H);
        }

        void PaintSettings(Canvas c, int W, int H)
        {
            c.DrawColor(FELT_BG);
            float s = UiScale(W, H);
            using (var title = FontPaint(Math.Max(24, H * 0.055f), true, GOLD))
                Center(c, "游戏设置", title, W / 2f, H * 0.16f);

            menuRects.Clear();
            setBtns.Clear();
            float labelX = W * 0.20f, choiceX = W * 0.50f;
            float y = H * 0.30f, rowH = Math.Max(38, H * 0.075f);
            float fw = Math.Max(70, 92 * s), fh = Math.Max(30, 36 * s);

            using (var f = FontPaint(Math.Max(14, H * 0.028f), false, Color.Rgb(224, 236, 222)))
            {
                c.DrawString("音效/语音", labelX, y + (fh - f.TextSize) / 2, f);
                c.DrawString("音量", labelX, y + rowH + (fh - f.TextSize) / 2, f);
                c.DrawString("不计番起胡", labelX, y + rowH * 2 + (fh - f.TextSize) / 2, f);
                c.DrawString("玩家性别", labelX, y + rowH * 3 + (fh - f.TextSize) / 2, f);
            }

            AddChoice(c, choiceX, y, fw, fh, Settings.SfxOn ? "开" : "关",
                Settings.SfxOn ? Color.Rgb(244, 190, 96) : Color.Rgb(240, 236, 220), Settings.SfxOn ? 101 : 100);
            AddChoice(c, choiceX, y + rowH, fw * 0.62f, fh, "－", Color.Rgb(240, 236, 220), 102);
            AddChoice(c, choiceX + fw * 0.70f, y + rowH, fw * 0.62f, fh, Settings.SfxVol.ToString(), Color.Rgb(240, 236, 220), 103);
            AddChoice(c, choiceX + fw * 1.40f, y + rowH, fw * 0.62f, fh, "＋", Color.Rgb(240, 236, 220), 103);
            AddChoice(c, choiceX, y + rowH * 2, fw, fh, Settings.NoFanHu ? "开" : "关",
                Settings.NoFanHu ? Color.Rgb(244, 190, 96) : Color.Rgb(240, 236, 220), Settings.NoFanHu ? 105 : 104);
            using (var f2 = FontPaint(Math.Max(11, H * 0.018f), false, Color.Rgb(200, 224, 206)))
                c.DrawString("（解除国标 8 番起胡限制）", choiceX + fw + 12 * s,
                    y + rowH * 2 + (fh - f2.TextSize) / 2, f2);
            AddChoice(c, choiceX, y + rowH * 3, fw, fh, Settings.PlayerGender == 1 ? "男" : "女",
                Color.Rgb(240, 236, 220), Settings.PlayerGender == 1 ? 107 : 106);

            var back = new RectF(W * 0.40f, H * 0.79f, W * 0.60f, H * 0.87f);
            bool backFocused = inSettings && tvSet == setBtns.Count;
            DrawButton(c, back, "返回", backFocused, Color.Rgb(240, 236, 220));
            DrawFocusFrame(c, back, backFocused);
            setBtns.Add(new Btn { Text = "返回", Rect = back, Action = 108 });
        }

        void AddChoice(Canvas c, float x, float y, float w, float h, string text, Color bg, int action)
        {
            var r = new RectF(x, y, x + w, y + h);
            bool focused = inSettings && tvSet == setBtns.Count;
            DrawButton(c, r, text, focused, bg);
            DrawFocusFrame(c, r, focused);
            setBtns.Add(new Btn { Text = text, Rect = r, Action = action });
        }

        void PaintAbout(Canvas c, int W, int H)
        {
            c.DrawColor(FELT_BG);
            using (var title = FontPaint(Math.Max(24, H * 0.055f), true, GOLD))
                Center(c, "关于 三亚国标麻将", title, W / 2f, H * 0.12f);

            float s = UiScale(W, H);
            using (var f = FontPaint(Math.Max(13, 16 * s), false, Color.Rgb(224, 236, 222)))
            {
                string body = "本游戏由༺格桑仁青༻ & 老菜鸟Old Newbie & CodeBuddy编写，已在Gitee及GitHub免费开放源码，禁止一切售卖及商用。";
                float y = H * 0.26f;
                foreach (string line in WrapText(body, f, W * 0.80f))
                {
                    Center(c, line, f, W / 2f, y);
                    y += f.TextSize * 1.35f;
                }
                Center(c, "本游戏全部语音经由豆包生成", f, W / 2f, H * 0.42f);
                Center(c, "版本v2.7", f, W / 2f, H * 0.50f);
                Center(c, "2026年12月·海南·三亚", f, W / 2f, H * 0.58f);
                Center(c, "以此游戏献给我的娘亲——金达莱", f, W / 2f, H * 0.66f);
            }
            menuRects.Clear();
            var back = new RectF(W * 0.40f, H * 0.78f, W * 0.60f, H * 0.86f);
            DrawButton(c, back, "确定", inAbout, Color.Rgb(240, 236, 220));
            DrawFocusFrame(c, back, inAbout);
            menuRects.Add(back);
        }

        void PaintTable(Canvas c, int W, int H)
        {
            int sw = (int)SmallW(W), sh = (int)SmallH(W);
            int tw = (int)HandW(W), th = (int)HandH(W);
            RectF t = TableRect(W, H);
            float cx = (t.Left + t.Right) / 2f, cy = (t.Top + t.Bottom) / 2f;
            handRects.Clear(); btns.Clear();

            c.DrawColor(FELT_BG);
            using (var p = new Paint(PaintFlags.AntiAlias) { Color = FELT }) c.DrawRoundRect(t, 18, 18, p);
            using (var p = StrokePaint(FELT2, 6)) c.DrawRoundRect(t, 18, 18, p);
            var inner = new RectF(t.Left + 14, t.Top + 14, t.Right - 14, t.Bottom - 14);
            using (var p = StrokePaint(Color.Argb(190, 60, 210, 230), 1)) c.DrawRoundRect(inner, 12, 12, p);

            using (var f = FontPaint(Math.Max(16, H * 0.038f), true, Color.Argb(168, 70, 232, 214)))
                Center(c, "東 " + (game.RoundWind + 1) + " 圈 · 第 " + game.HandNo + " 局", f, cx, cy - 34);

            for (int seat = 0; seat < 4; seat++) DrawSeat(c, seat, t, cx, cy, sw, sh, W, H);

            if (game.FocusSeat >= 0 && game.FocusTile >= 0)
            {
                float fw = sw * 2f, fh = sh * 2f;
                var big = new RectF(cx - fw / 2, cy - fh / 2 - 16, cx + fw / 2, cy + fh / 2 - 16);
                DrawTile(c, big, game.FocusTile);
                using (var f = FontPaint(Math.Max(11, H * 0.018f), true, GOLD))
                    Center(c, game.P[game.FocusSeat].Name + " 打出", f, cx, big.Bottom + 6);
            }

            DrawPlayerHand(c, t, cx, cy, tw, th);
            DrawSideBar(c, t, W, H);
            DrawClaimButtons(c, cx, cy, sw, sh, W, H);

            if (game.CurPhase == Phase.HandOver && game.LastResult != null)
            {
                if (!bannersApplied)
                {
                    bannerList.Clear();
                    foreach (Game.Announce a in game.Banners) bannerList.Add(a);
                    bannersApplied = true;
                    bannerIdx = -1;
                    if (bannerList.Count > 0) NextBanner();
                    else EndBanners();
                }
                if (bannerIdx >= 0) DrawBannerLayer(c, t, W, H);
                else if (clearStage >= 0) DrawClearLayer(c, t, W, H);
                else DrawResult(c, t, W, H);
            }
            DrawClock(c, W, H);
        }

        RectF RiverSlot(int seat, int idx, RectF t, float cx, float cy, int sw, int sh, int W, int H)
        {
            int cols = (seat == 0 || seat == 2) ? 10 : 5;
            int col = idx % cols, row = idx / cols;
            if (row > 4) row = 4;
            float s = UiScale(W, H);
            float sideStart = 92 * s + 3 * sw;   // 随屏幕缩放，电视/平板不再挤在中央
            float ax = 0, ay = 0;
            switch (seat)
            {
                // 对家：紧贴暗牌下沿，避免第三行撞中央大牌；与 PC 的实际视觉位置一致
                case 0: ax = cx - 5 * sw; ay = cy + 58 * s; break;
                case 2: ax = cx - 5 * sw; ay = t.Top + 26 * s + sh + 4 * s; break;
                case 1: ax = cx + sideStart; ay = cy - 2 * sh; break;
                default: ax = cx - sideStart - cols * sw; ay = cy - 2 * sh; break;
            }
            return new RectF(ax + col * sw, ay + row * sh, ax + col * sw + sw - 2, ay + row * sh + sh - 2);
        }

        void DrawSeat(Canvas c, int seat, RectF t, float cx, float cy, int sw, int sh, int W, int H)
        {
            Player p = game.P[seat];
            bool dealing = game.CurPhase == Phase.DealAnim;
            int shown = dealing ? Math.Min(13, game.DealStep / 4) : p.Hand.Count;

            if (seat != 0 && !dealing && game.ShowWinSeat != seat)
            {
                float bx = 0, by = 0, dx = 0, dy = 0;
                switch (seat)
                {
                    case 2: bx = cx - shown * (sw + 1) / 2f; by = t.Top + 26; dx = sw + 1; dy = 0; break;
                    case 1: bx = t.Right - 40 - sw * 0.4f; by = cy - shown * 12; dx = 0; dy = 12; break;
                    default: bx = t.Left + 18; by = cy - shown * 12; dx = 0; dy = 12; break;
                }
                for (int i = 0; i < shown; i++) DrawBack(c, new RectF(bx + i * dx, by + i * dy, bx + i * dx + sw, by + i * dy + sh));
            }

            for (int i = 0; i < p.Discards.Count; i++) DrawTile(c, RiverSlot(seat, i, t, cx, cy, sw, sh, W, H), p.Discards[i]);

            if (seat != 0 && game.ShowWinSeat == seat && !dealing && p.Hand.Count > 0)
            {
                float bx = 0, by = 0, dx = 0, dy = 12;
                if (seat == 2) { bx = cx - p.Hand.Count * (sw + 1) / 2f; by = t.Top + 26; dx = sw + 1; dy = 0; }
                else if (seat == 1) { bx = t.Right - 40 - sw * 0.4f; by = cy - p.Hand.Count * 12; }
                else { bx = t.Left + 18; by = cy - p.Hand.Count * 12; }
                for (int i = 0; i < p.Hand.Count; i++) DrawTile(c, new RectF(bx + i * dx, by + i * dy, bx + i * dx + sw, by + i * dy + sh), p.Hand[i]);
            }

            // 名条最后绘制，确保对家文字不被牌背遮挡
            DrawSeatLabel(c, p, seat, t, cx, cy, sh, W, H);
            DrawMelds(c, p, seat, t, cx, cy, sw, sh, W, H);
        }

        void DrawSeatLabel(Canvas c, Player p, int seat, RectF t, float cx, float cy, int sh, int W, int H)
        {
            string name = p.Name + (seat == game.Dealer ? " [庄]" : "");
            float s = UiScale(W, H);
            using (var f = FontPaint(Math.Max(11, 11 * s) * 1.5f, true, seat == game.Turn ? GOLD : Color.Rgb(220, 232, 222)))
            {
                if (seat == 1)
                {
                    c.DrawString(name, t.Right - 122 * s, cy - 200 * s, f);
                    c.DrawString(p.Points + " 分", t.Right - 122 * s, cy - 176 * s, f);
                }
                else if (seat == 3)
                {
                    c.DrawString(name, t.Left + 16 * s, cy - 12 * s + sh + 6 * s, f);
                    c.DrawString(p.Points + " 分", t.Left + 16 * s, cy + 12 * s + sh + 6 * s, f);
                }
                else
                {
                    float labelY = seat == 0 ? t.Bottom - 26 * s : t.Top + 6 * s - f.TextSize * 0.4f;
                    Center(c, name + "  " + p.Points + " 分", f, cx, labelY);
                }
            }
        }

        void DrawMelds(Canvas c, Player p, int seat, RectF t, float cx, float cy, int sw, int sh, int W, int H)
        {
            var normal = new List<Meld>(); var kongs = new List<Meld>();
            foreach (var m in p.Melds) (m.IsKong ? kongs : normal).Add(m);
            float s = UiScale(W, H);
            float bx, by, step;
            switch (seat)
            {
                case 0: bx = t.Left + 20 * s; by = t.Bottom - 74 * s; step = 3 * sw + 6 * s; break;
                case 2: bx = t.Left + 20 * s; by = t.Top + 62 * s; step = 3 * sw + 6 * s; break;
                case 1: bx = t.Right - 3 * sw - 16 * s; by = cy + 20 * s; step = sh + 4 * s; break;
                default: bx = t.Left + 14 * s; by = cy - 140 * s; step = sh + 4 * s; break;
            }
            bool vertical = seat == 1 || seat == 3;
            float colW = 3 * sw * 0.86f + 14 * s;
            int slot = 0;
            foreach (var m in normal)
            {
                float mx, my; MeldSlotPos(seat, slot, bx, by, step, colW, out mx, out my);
                DrawMeld(c, m, mx, my, sw, sh, false); slot++;
            }
            if (kongs.Count > 0)
            {
                float lx, ly; MeldSlotPos(seat, slot, bx, by, step, colW, out lx, out ly);
                using (var f = FontPaint(Math.Max(9, Height * 0.016f), true, GOLD)) c.DrawString("杠区", lx, ly - 16 * s, f);
                foreach (var m in kongs)
                {
                    float mx, my; MeldSlotPos(seat, slot, bx, by, step, colW, out mx, out my);
                    DrawMeld(c, m, mx, my, sw, sh, true); slot++;
                }
            }
        }

        static void MeldSlotPos(int seat, int slot, float bx, float by, float step, float colW, out float x, out float y)
        {
            if (seat == 1 || seat == 3)
            {
                int col = slot / 3, row = slot % 3;
                x = seat == 1 ? bx - col * colW : bx + col * colW;
                y = by + row * step;
            }
            else { x = bx + slot * step; y = by; }
        }

        void DrawMeld(Canvas c, Meld m, float x, float y, int sw, int sh, bool kong)
        {
            float w = kong ? sw * 0.72f : sw * 0.86f, h = sh * 0.86f;
            for (int i = 0; i < m.Tiles.Count; i++)
                DrawTile(c, new RectF(x + i * (w + 1), y, x + i * (w + 1) + w, y + h), m.Tiles[i]);
            using (var f = FontPaint(Math.Max(8, Height * 0.015f), false, GOLD)) c.DrawString(m.Label(), x, y + h + 1, f);
        }

        void DrawPlayerHand(Canvas c, RectF t, float cx, float cy, int tw, int th)
        {
            Player p = game.P[0];
            bool dealing = game.CurPhase == Phase.DealAnim;
            int shown = dealing ? Math.Min(13, game.DealStep / 4) : p.Hand.Count;
            int extraTile = -1;
            if (!dealing && game.ShowWinSeat == 0 && game.LastResult != null && game.LastResult.WinTile >= 0 && !game.LastResult.SelfDraw)
                extraTile = game.LastResult.WinTile;
            int total = (p.Hand.Count + (extraTile >= 0 ? 1 : 0)) * (tw + 3);
            float x0 = cx - total / 2f;
            float y0 = Height - th - 24 - (int)(th * 0.4f) - (int)(th * 0.15f);

            int drawnIdx = -1;
            if (!dealing && game.DrawnSeat == 0 && game.DrawnTile >= 0)
                for (int i = p.Hand.Count - 1; i >= 0; i--) if (p.Hand[i] == game.DrawnTile) { drawnIdx = i; break; }
            if (!dealing && game.ShowWinSeat == 0 && game.LastResult != null && game.LastResult.SelfDraw && game.LastResult.WinTile >= 0)
                for (int i = p.Hand.Count - 1; i >= 0; i--) if (p.Hand[i] == game.LastResult.WinTile) { drawnIdx = i; break; }

            bool canDiscard = !dealing && game.CurPhase == Phase.WaitDiscard && game.Turn == 0 && game.WaitDiscard;
            bool hasOffer = game.Offers != null && game.Offers.Exists(delegate (Claim o) { return o.Seat == 0; });
            // v2.7：出牌环节自动焦点——摸牌后落在刚摸到的牌；吃/碰之后落在最右手牌；有叫牌提示时不抢焦点
            if (canDiscard && !hasOffer && tvFocus < 0)
                tvFocus = drawnIdx >= 0 ? drawnIdx : p.Hand.Count - 1;
            for (int i = 0; i < shown && i < p.Hand.Count; i++)
            {
                bool big = i == drawnIdx;
                var r = new RectF(x0 + i * (tw + 3), y0 - (big ? 14 : 0), x0 + i * (tw + 3) + tw + (big ? 4 : 0), y0 + th);
                if (dealing) DrawBack(c, r); else DrawTile(c, r, p.Hand[i]);
                if (canDiscard) DrawFocusFrame(c, r, i == tvFocus, 3f);
                handRects.Add(r);
            }
            if (extraTile >= 0)
            {
                var r = new RectF(x0 + shown * (tw + 3), y0 - 14, x0 + shown * (tw + 3) + tw + 4, y0 + th);
                DrawTile(c, r, extraTile);
                handRects.Add(new RectF(-100, -100, 1, 1));
            }
            for (int i = shown; i < p.Hand.Count; i++) handRects.Add(new RectF(-100, -100, 1, 1));
        }

        void DrawSideBar(Canvas c, RectF t, int W, int H)
        {
            float x = t.Right + 12, w = W - x - 12;
            if (w < 90) return;
            float fs = Math.Max(12, H * 0.021f), fbS = fs * 1.12f;
            float infoLift = fs * 1.15f;
            float lineScale = 2f;
            float top = t.Top + 30 - infoLift;
            using (var p = new Paint { Color = Color.Rgb(16, 56, 38) }) c.DrawRect(x - 6, top, x + w, H - 14, p);

            float y = t.Top + 48 - infoLift;
            float maxW = w - 10;
            using (var f = FontPaint(fbS, true, GOLD)) { c.DrawString("牌墙剩余 " + Math.Max(0, game.TailPtr - game.WallPtr + 1) + " 张", x, y, f); y += 28 * lineScale; }
            using (var f = FontPaint(fs, false, Color.Rgb(224, 236, 222)))
            {
                for (int i = 0; i < 4; i++)
                {
                    Player p = game.P[i];
                    c.DrawString(p.Name + (i == game.Dealer ? "[庄]" : "") + "：" + p.Points + " 分", x, y, f);
                    y += 25 * lineScale;
                }
                y += 14 * lineScale;
            }
            using (var f = FontPaint(fbS, true, GOLD)) { c.DrawString("状态", x, y, f); y += 28 * lineScale; }
            using (var f = FontPaint(fs, false, Color.Rgb(224, 236, 222)))
            {
                string st = game.Status ?? "";
                while (st.Length > 0 && y < H - 190)
                {
                    int take = Math.Min(11, st.Length);
                    c.DrawString(st.Substring(0, take), x, y, f); y += 24 * lineScale;
                    st = st.Substring(take);
                }
                y += 14 * lineScale;
            }
            using (var f = FontPaint(fbS, true, GOLD)) { c.DrawString("最近动作", x, y, f); y += 26 * lineScale; }
            using (var f = FontPaint(fs, false, Color.Rgb(224, 236, 222)))
            {
                for (int i = Math.Max(0, game.Log.Count - 3); i < game.Log.Count; i++)
                {
                    string s = game.Log[i];
                    if (s.Length > 12) s = s.Substring(0, 12);
                    c.DrawString(s, x, y, f); y += 24 * lineScale;
                    if (y > H - 130) break;
                }
            }
            if (game.P != null && game.P[0] != null)
            {
                ReadyInfo rd = game.ReadyStat(game.P[0]);
                if (rd.Ready && rd.Fans.Count > 0)
                {
                    using (var f = FontPaint(fbS, true, Color.Rgb(244, 190, 96))) { c.DrawString("听牌番数" + rd.Fan, x, y + 8 * lineScale, f); y += 32 * lineScale; }
                    using (var f = FontPaint(fs, false, Color.Rgb(244, 190, 96)))
                    {
                        string all = "";
                        foreach (string one in rd.Fans) all += FanText(one) + "；";
                        foreach (string line in WrapText(all, f, maxW))
                        {
                            if (y > H - 24) break;
                            c.DrawString(line, x, y, f); y += 23 * lineScale;
                        }
                    }
                }
            }
        }

        string FanText(string s)
        {
            s = s.Replace(" ", "");
            return s.EndsWith("分") ? s.Substring(0, s.Length - 1) + "番" : s;
        }

        List<string> WrapText(string s, Paint f, float maxW)
        {
            var lines = new List<string>();
            string cur = "";
            for (int i = 0; i < s.Length; i++)
            {
                string test = cur + s[i];
                if (f.MeasureText(test) > maxW && cur.Length > 0)
                {
                    lines.Add(cur);
                    cur = s[i].ToString();
                }
                else cur = test;
            }
            if (cur.Length > 0) lines.Add(cur);
            return lines;
        }

        static string ClaimCaption(Claim o)
        {
            if (!string.IsNullOrEmpty(o.Caption)) return o.Caption;
            switch (o.Type) { case Claim.Hu: return "胡牌"; case Claim.Gang: return "杠"; case Claim.Pong: return "碰"; case Claim.Chi: return "吃"; default: return "抢杠胡"; }
        }

        void DrawClaimButtons(Canvas c, float cx, float cy, int sw, int sh, int W, int H)
        {
            if (game.Offers == null) return;
            bool claimTurn = game.CurPhase == Phase.WaitClaim;
            bool selfTurn = game.CurPhase == Phase.WaitDiscard && game.Turn == 0 && game.WaitDiscard;
            if (!claimTurn && !selfTurn) return;
            List<Claim> mine = game.Offers.FindAll(delegate (Claim o) { return o.Seat == 0; });
            if (mine.Count == 0) return;

            // v2.7：叫牌（响应弃牌）与自己回合（自摸胡/暗杠/补杠）都提供「过」选项
            bool withPass = claimTurn || selfTurn;
            // v2.7：自动焦点落在第一个选项上（此前须先按键才出现焦点框）
            if (tvClaim < 0) { tvClaim = 0; tvFocus = -1; }

            float s = UiScale(W, H);
            float baseBw = 104 * s, bh = 36 * s, gap = 8 * s;
            float by = (int)(H * 0.10 + (H * 0.68) / 2 + 96 * s);
            using (var mf = FontPaint(Math.Max(11, 13 * s), true, Color.Rgb(40, 40, 40)))
            {
                var caps = new List<string>();
                var widths = new List<float>();
                for (int k = 0; k < mine.Count; k++)
                {
                    string cap = ClaimCaption(mine[k]);
                    caps.Add(cap);
                    widths.Add(Math.Max(baseBw, Math.Min(W * 0.18f, mf.MeasureText(cap) + 18 * s)));
                }
                if (withPass) widths.Add(baseBw);
                float total = 0;
                foreach (float w in widths) total += w;
                total += gap * widths.Count;
                float x = cx - total / 2f;
                for (int k = 0; k < caps.Count; k++)
                {
                    var r = new RectF(x, by, x + widths[k], by + bh);
                    DrawButton(c, r, caps[k], k == tvClaim, Color.Rgb(250, 226, 150));
                    DrawFocusFrame(c, r, k == tvClaim);
                    btns.Add(new Btn { Text = caps[k], Rect = r, OfferIdx = k });
                    x += widths[k] + gap;
                }
                if (withPass)
                {
                    var pr = new RectF(x, by, x + baseBw, by + bh);
                    DrawButton(c, pr, "过", mine.Count == tvClaim, Color.Rgb(226, 226, 220));
                    DrawFocusFrame(c, pr, mine.Count == tvClaim);
                    btns.Add(new Btn { Text = "过", Rect = pr, Pass = true });
                }
            }
        }

        void DrawResult(Canvas c, RectF t, int W, int H)
        {
            HandResult r = game.LastResult;
            float s = UiScale(W, H);
            float pw = Math.Min(W * 0.46f, 460 * s), ph = Math.Min(H * 0.56f, 360 * s);
            float cx = (t.Left + t.Right) / 2f;
            var panel = new RectF(cx - pw / 2, H / 2f - ph / 2, cx + pw / 2, H / 2f + ph / 2);
            using (var p = new Paint(PaintFlags.AntiAlias) { Color = Color.Rgb(246, 242, 226) }) c.DrawRect(panel, p);
            using (var border = StrokePaint(Color.Rgb(120, 96, 60), 2 * s)) c.DrawRect(panel, border);

            string title = r.Draw ? "荒庄流局" : game.P[r.Winner].Name + (r.SelfDraw ? " 自摸胡牌！" : " 胡牌！");
            using (var ft = FontPaint(Math.Max(15, 22 * s), true, Color.Rgb(40, 40, 40)))
                Center(c, title, ft, (panel.Left + panel.Right) / 2, panel.Top + 18 * s);

            var lines = new List<string>();
            using (var f = FontPaint(Math.Max(12, 12 * s), false, Color.Rgb(40, 40, 40)))
            {
                float maxW = pw - 40 * s;
                if (r.Draw)
                {
                    lines.Add("牌墙摸完，无人胡牌。本局不计分。");
                    lines.Add("");
                    lines.Add("当前比分：");
                    AddWrapped(lines, ScoreText(), f, maxW);
                }
                else
                {
                    lines.Add("番种分：" + r.Fan + " 分（底分 " + r.Base + "）");
                    string fans = r.score == null ? "" : string.Join("、", r.score.Fans.ToArray());
                    if (fans.Length > 0) AddWrapped(lines, fans, f, maxW);
                    lines.Add("");
                    lines.Add("本局得分变化：");
                    for (int i = 0; i < 4; i++)
                        lines.Add(game.P[i].Name + "  " + (r.Deltas[i] >= 0 ? "+" : "") + r.Deltas[i]);
                    lines.Add("");
                    lines.Add("累计：");
                    AddWrapped(lines, ScoreText(), f, maxW);
                }

                float y = panel.Top + 58 * s;
                float lh = Math.Max(16, 17 * s);
                for (int i = 0; i < lines.Count && y < panel.Bottom - 52 * s; i++)
                {
                    c.DrawString(lines[i], panel.Left + 20 * s, y, f);
                    y += lh;
                }
            }

            float bw = 140 * s, bh = 36 * s;
            var nr = new RectF((panel.Left + panel.Right - bw) / 2, panel.Bottom - 46 * s, (panel.Left + panel.Right + bw) / 2, panel.Bottom - 10 * s);
            DrawButton(c, nr, "下一局", true, Color.Rgb(240, 236, 220));
            DrawFocusFrame(c, nr, true);
            btns.Add(new Btn { Text = "下一局", Rect = nr, Action = 98 });
        }

        void AddWrapped(List<string> lines, string text, Paint f, float maxW)
        {
            foreach (string line in WrapText(text, f, maxW)) lines.Add(line);
        }

        string ScoreText()
        {
            string s = "";
            for (int i = 0; i < 4; i++) s += game.P[i].Name + "：" + game.P[i].Points + " 分   ";
            return s;
        }

        void DrawClock(Canvas c, int W, int H)
        {
            float x = Math.Max(16, 24 * UiScale(W, H));
            float top = Math.Max(10, 16 * UiScale(W, H));
            string hm = DateTime.Now.ToString("HH:mm");
            string[] wk = { "日", "一", "二", "三", "四", "五", "六" };
            string rest = DateTime.Now.Month + "月" + DateTime.Now.Day + "日  星期" + wk[(int)DateTime.Now.DayOfWeek] + "  " + DateTime.Now.Year + "年";
            using (var fb = FontPaint(Math.Max(14, 15 * UiScale(W, H)) * 1.5f, false, Color.Rgb(218, 218, 218)))
            using (var fs = FontPaint(Math.Max(11, 12 * UiScale(W, H)), false, Color.Rgb(218, 218, 218)))
            {
                var mb = fb.GetFontMetricsInt();
                var ms = fs.GetFontMetricsInt();
                float bigBaseline = top - mb.Ascent;
                float restBaseline = bigBaseline + mb.Descent - ms.Descent;
                c.DrawText(hm, x, bigBaseline, fb);
                float restX = x + fb.MeasureText(hm) + 8 * UiScale(W, H);
                c.DrawText("  " + rest, restX, restBaseline, fs);
            }
        }

        void DrawButton(Canvas c, RectF r, string text, bool focused, Color bg, float fontScale = 1f)
        {
            using (var p = new Paint(PaintFlags.AntiAlias) { Color = focused ? Color.Rgb(244, 190, 96) : bg })
                c.DrawRoundRect(r, 6, 6, p);
            using (var border = StrokePaint(Color.Rgb(120, 96, 60), 1.5f))
                c.DrawRoundRect(r, 6, 6, border);
            float fs = Math.Max(12, Math.Min(r.Height() * 0.44f, 22)) * fontScale;
            using (var f = FontPaint(fs, true, Color.Rgb(40, 40, 40)))
            {
                var fm = f.GetFontMetricsInt();
                float baseline = (r.Top + r.Bottom) / 2f - (fm.Ascent + fm.Descent) / 2f;
                c.DrawText(text, (r.Left + r.Right) / 2f - f.MeasureText(text) / 2f, baseline, f);
            }
        }

        void DrawTile(Canvas c, RectF r, int tile)
        {
            Bitmap bmp;
            if (tileBmp.TryGetValue(tile, out bmp) && bmp != null) c.DrawBitmap(bmp, null, r, null);
        }

        void DrawBack(Canvas c, RectF r)
        {
            if (backBmp != null) c.DrawBitmap(backBmp, null, r, null);
        }

        Paint StrokePaint(Color color, float width)
        {
            var p = new Paint(PaintFlags.AntiAlias);
            p.Color = color;
            p.StrokeWidth = width;
            p.SetStyle(Paint.Style.Stroke);
            return p;
        }

        void DrawFocusFrame(Canvas c, RectF r, bool on, float pad = 4f)
        {
            if (!on) return;
            var f = new RectF(r.Left - pad, r.Top - pad, r.Right + pad, r.Bottom + pad);
            using (var p = StrokePaint(Color.Rgb(255, 226, 120), 3f)) c.DrawRoundRect(f, 9, 9, p);
        }

        Paint FontPaint(float size, bool bold, Color color)
        {
            var p = new Paint(PaintFlags.AntiAlias);
            p.TextSize = size;
            p.FakeBoldText = bold;
            p.Color = color;
            return p;
        }

        void Center(Canvas c, string s, Paint f, float cx, float topY)
        {
            c.DrawString(s, cx - f.MeasureText(s) / 2, topY, f);
        }

        static bool In(RectF r, float x, float y) { return x >= r.Left && x <= r.Right && y >= r.Top && y <= r.Bottom; }

        public override bool OnTouchEvent(MotionEvent e)
        {
            if (e.Action != MotionEventActions.Up) return true;
            float x = e.GetX(), y = e.GetY();
            NoteAction();

            if (inSettings)
            {
                for (int i = 0; i < setBtns.Count; i++)
                    if (In(setBtns[i].Rect, x, y)) { tvSet = i; ApplySetting(setBtns[i].Action); Wake(); return true; }
                return true;
            }
            if (inMenu || inAbout)
            {
                for (int i = 0; i < menuRects.Count; i++)
                    if (In(menuRects[i], x, y)) { tvMenu = i; ActivateMenu(i); return true; }
                return true;
            }

            if (game == null) return true;
            if (game.CurPhase == Phase.HandOver)
            {
                foreach (var b in btns)
                {
                    if (!In(b.Rect, x, y)) continue;
                    DroidVoice.PlaySfx("click");
                    if (b.Action == 98) StartNextHand();
                    else if (b.Action == 200) RestartSameName();
                    else if (b.Action == 201) EndClearToMenu();
                    Wake(); return true;
                }
                return true;
            }

            foreach (var b in btns)
                if (In(b.Rect, x, y))
                {
                    DroidVoice.PlaySfx("click");
                    if (b.Pass) { game.PassClaim(); Wake(); return true; }
                    if (game.Offers != null)
                    {
                        var mine = game.Offers.FindAll(delegate (Claim o) { return o.Seat == 0; });
                        if (b.OfferIdx < mine.Count) game.DoClaim(mine[b.OfferIdx]);
                    }
                    Wake(); return true;
                }

            if (game.CurPhase == Phase.WaitDiscard && game.Turn == 0 && game.WaitDiscard)
                for (int i = 0; i < handRects.Count && i < game.P[0].Hand.Count; i++)
                    if (In(handRects[i], x, y))
                    {
                        DroidVoice.StopNag();
                        DroidVoice.PlaySfx("click");
                        game.DoDiscard(0, game.P[0].Hand[i]);
                        Wake(); return true;
                    }
            return true;
        }

        void ApplySetting(int action)
        {
            DroidVoice.PlaySfx("click");
            switch (action)
            {
                case 100: Settings.SfxOn = true; break;
                case 101: Settings.SfxOn = false; break;
                case 102:
                    Settings.SfxVol = Math.Max(0, Settings.SfxVol - 25);
                    Settings.SfxOn = Settings.SfxVol > 0;
                    break;
                case 103:
                    Settings.SfxVol = Math.Min(100, Settings.SfxVol + 25);
                    Settings.SfxOn = Settings.SfxVol > 0;
                    break;
                case 104: Settings.NoFanHu = true; break;
                case 105: Settings.NoFanHu = false; break;
                case 106: Settings.PlayerGender = 1; if (game != null) game.P[0].Gender = 1; break;
                case 107: Settings.PlayerGender = 0; if (game != null) game.P[0].Gender = 0; break;
                case 108: inSettings = false; inMenu = true; break;
            }
            if (act.hasSave && act.game != null) act.game.Save();
        }

        void StartNew(string nickname)
        {
            Game.DeleteSave();
            game = new Game();
            game.P[0].Name = string.IsNullOrEmpty(nickname) ? "你" : nickname;
            game.P[0].Gender = Settings.PlayerGender;
            game.NpcDelay = 480;
            act.game = game;
            act.view.game = game;
            act.hasSave = true;
            act.BindGame(game);
            game.StartNewGame();
            game.Save();
            lastAction = DateTime.Now; lastNag = DateTime.Now; nagSeatIdx = 0;
        }

        public void StartNewWithNickname(string nick)
        {
            StartNew(nick);
            inMenu = false;
            Wake();
        }

        public void LeaveMenuForDialog()
        {
            inMenu = true;
            Wake();
        }

        public void EnterGame()
        {
            inMenu = false;
            tvFocus = -1; tvClaim = -1;
            Wake();
        }

        void ActivateMenu(int i)
        {
            if (i < 0 || i >= menuRects.Count) return;
            if (i == 1 && !act.hasSave) return;
            if (inMenu)
            {
                if (i == 0) { act.AskNickname(); return; }
                else if (i == 1) act.ContinueGame();
                else if (i == 2) { inSettings = true; inMenu = false; tvSet = 0; }
                else if (i == 3) { inAbout = true; inMenu = false; }
                else if (i == 4) { act.Finish(); return; }
            }
            else if (inAbout)
            {
                inAbout = false; inMenu = true;
                tvMenu = Math.Max(0, Math.Min(tvMenu, menuRects.Count - 1));
            }
            Wake();
        }

        public bool HandleKey(Keycode k)
        {
            bool dpad = k == Keycode.DpadUp || k == Keycode.DpadDown || k == Keycode.DpadLeft || k == Keycode.DpadRight;
            bool ok = k == Keycode.DpadCenter || k == Keycode.Enter || k == Keycode.Space;
            int dir = (k == Keycode.DpadDown || k == Keycode.DpadRight) ? 1 : -1;
            NoteAction();
            DroidVoice.StopNag();

            // v2.7：更新浮层优先接收按键
            if (updShown)
            {
                if (k == Keycode.Back) { CloseUpdate(false); return true; }
                if (dpad) { updFocus = (updFocus + dir + 3) % 3; Wake(); return true; }
                if (ok)
                {
                    if (updFocus == 0) CloseUpdate(true);
                    else if (updFocus == 1) CloseUpdate(false);
                    else updIgnore = !updIgnore;
                    Wake(); return true;
                }
                return true;
            }

            if (inSettings || inAbout)
            {
                if (k == Keycode.Back) { inSettings = false; inAbout = false; inMenu = true; tvSet = 0; Wake(); return true; }
                if (inSettings)
                {
                    int cnt = setBtns.Count;
                    if (cnt == 0) return false;
                    if (dpad) { tvSet = (tvSet + dir + cnt) % cnt; Wake(); return true; }
                    if (ok) { ApplySetting(setBtns[Math.Max(0, Math.Min(tvSet, cnt - 1))].Action); Wake(); return true; }
                    return false;
                }
                if (ok) { inAbout = false; inMenu = true; Wake(); return true; }
                return false;
            }
            if (inMenu)
            {
                int cnt = menuRects.Count;
                if (cnt == 0) return false;
                if (dpad) { tvMenu = (tvMenu + dir + cnt) % cnt; Wake(); return true; }
                if (ok) { ActivateMenu(tvMenu); Wake(); return true; }
                if (k == Keycode.Back) { Wake(); return true; }
                return false;
            }
            if (game == null) return false;

            // Android 返回键/手势代替右上角按钮：回到主菜单并保存
            if (k == Keycode.Back)
            {
                game.Pause(); game.Save();
                inMenu = true; tvFocus = -1; tvClaim = -1; Wake(); return true;
            }

            bool waitClaim = game.CurPhase == Phase.WaitClaim && game.Offers != null && game.Offers.Exists(delegate (Claim o) { return o.Seat == 0; });
            bool waitDisc = game.CurPhase == Phase.WaitDiscard && game.Turn == 0 && game.WaitDiscard;
            bool selfTurn = waitDisc && game.Offers != null && game.Offers.Exists(delegate (Claim o) { return o.Seat == 0; });
            int n = game.P[0].Hand.Count;
            int btnN = btns.Count;

            if (game.CurPhase == Phase.HandOver)
            {
                if (clearStage >= 0)
                {
                    int cnt = btns.Count;
                    if (cnt > 0)
                    {
                        if (dpad) { tvClaim = (tvClaim < 0 ? 0 : (tvClaim + dir + cnt) % cnt); Wake(); return true; }
                        if (ok)
                        {
                            var b = btns[tvClaim < 0 ? 0 : tvClaim];
                            if (b.Action == 200) RestartSameName();
                            else if (b.Action == 201) EndClearToMenu();
                            Wake(); return true;
                        }
                    }
                    return true;
                }
                if (ok) { StartNextHand(); tvFocus = -1; tvClaim = -1; Wake(); return true; }
                if (dpad) { Wake(); return true; }
                return false;
            }
            if (dpad)
            {
                if ((waitClaim || selfTurn) && btnN > 0) { tvClaim = (tvClaim < 0 ? (dir > 0 ? 0 : btnN - 1) : (tvClaim + dir + btnN) % btnN); tvFocus = -1; }
                else if (waitDisc && n > 0) { tvFocus = (tvFocus < 0 ? (dir > 0 ? 0 : n - 1) : (tvFocus + dir + n) % n); tvClaim = -1; }
                Wake(); return true;
            }
            if (ok)
            {
                if (selfTurn && tvClaim < 0 && btnN > 0) tvClaim = 0;
                if ((waitClaim || selfTurn) && tvClaim >= 0 && tvClaim < btnN)
                {
                    var b = btns[tvClaim];
                    DroidVoice.PlaySfx("click");
                    if (b.Pass) game.PassClaim();
                    else if (game.Offers != null) { var mine = game.Offers.FindAll(delegate (Claim o) { return o.Seat == 0; }); if (b.OfferIdx < mine.Count) game.DoClaim(mine[b.OfferIdx]); }
                    tvClaim = -1; Wake(); return true;
                }
                if (waitDisc && tvFocus >= 0 && tvFocus < n)
                {
                    DroidVoice.StopNag();
                    DroidVoice.PlaySfx("click");
                    game.DoDiscard(0, game.P[0].Hand[tvFocus]); Wake(); return true;
                }
            }
            if (dpad || ok || k == Keycode.Back) { Wake(); return true; }
            return false;
        }
    }

    /// <summary>Canvas.DrawString 使用顶部坐标（与 Windows GDI+ DrawString 一致）。</summary>
    static class CanvasExt
    {
        public static void DrawString(this Canvas c, string s, float x, float y, Paint f)
        {
            var fm = f.GetFontMetricsInt();
            c.DrawText(s, x, y - fm.Ascent, f);
        }
    }
}
