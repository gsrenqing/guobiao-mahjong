using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GuoBiaoMahjong
{
    public partial class MainForm
    {
        static readonly Color FELT = Color.FromArgb(26, 96, 66);
        static readonly Color FELT2 = Color.FromArgb(20, 78, 54);
        static readonly Color GOLD = Color.FromArgb(232, 202, 132);

        Rectangle TableRect()
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            int side = Math.Min(210, (int)(W * 0.145));
            int x = (int)(W * 0.045);
            int y = (int)(H * 0.085);
            return new Rectangle(x, y, W - side - x - (int)(W * 0.02), (int)(H * 0.70));
        }

        int SmallW() { int W = ClientSize.Width; return Math.Max(22, Math.Min(34, W / 40)); }
        int SmallH() { return (int)(SmallW() * 1.4); }
        int HandW() { int W = ClientSize.Width; return Math.Max(38, Math.Min(58, W / 24)); }
        int HandH() { return (int)(HandW() * 1.42); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (inMenu) { PaintMenu(g); DrawClock(g); return; }
            if (game == null) return;
            PaintTable(g);
            DrawClock(g);   // v2.3：左上角系统时间画在最上层，不被桌面底色覆盖
        }

        // ===== v2.3：左上角系统时间（24 小时制；空两格依次为日期、星期、年份；色 218,218,218） =====
        // 时分用大字，日期/星期/年份小一号（参考 v2.3效果.jpg），基线对齐
        public static string ClockText(DateTime t) { return t.ToString("HH:mm") + "  " + ClockRest(t); }

        public static string ClockRest(DateTime t)
        {
            string[] wk = { "日", "一", "二", "三", "四", "五", "六" };
            return t.Month + "月" + t.Day + "日" + "  " + "星期" + wk[(int)t.DayOfWeek] + "  " + t.Year + "年";
        }

        void DrawClock(Graphics g)
        {
            string hm = DateTime.Now.ToString("HH:mm");
            using (Font fB = new Font("Microsoft YaHei UI", 14))
            using (Font fS = new Font("Microsoft YaHei UI", 12))
            using (SolidBrush br = new SolidBrush(Color.FromArgb(218, 218, 218)))
            {
                g.DrawString(hm, fB, br, 24, 16);
                float dy = fB.GetHeight(g) - fS.GetHeight(g) - 1;   // 小字下移对齐基线
                float xw = 24 + g.MeasureString(hm, fB).Width;
                g.DrawString("  " + ClockRest(DateTime.Now), fS, br, xw, 16 + dy);
            }
        }

        // 番种明细「名称 N分」→「名称N番」：v2.3 不再用「分」计番
        public static string FanText(string s)
        {
            s = s.Replace(" ", "");
            if (s.EndsWith("分")) s = s.Substring(0, s.Length - 1) + "番";
            return s;
        }

        void PaintMenu(Graphics g)
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, W, H),
                Color.FromArgb(14, 52, 36), Color.FromArgb(30, 104, 70), LinearGradientMode.ForwardDiagonal))
                g.FillRectangle(b, 0, 0, W, H);
            using (Font f = new Font(TileArt.Kai, 62, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush br = new SolidBrush(GOLD))
            {
                SizeF s = g.MeasureString("三亚国标麻将", f);
                g.DrawString("三亚国标麻将", f, br, (W - s.Width) / 2, H * 0.16f);
            }
        }

        void PaintTable(Graphics g)
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            Rectangle t = TableRect();
            int cx = t.X + t.Width / 2, cy = t.Y + t.Height / 2;
            handRects.Clear();

            // 桌面（随窗口比例扩展中央区域）
            g.FillRectangle(TileArt.BrushOf(Color.FromArgb(12, 44, 30)), 0, 0, W, H);
            using (GraphicsPath gp = RoundRect(t, 18))
            {
                g.FillPath(TileArt.BrushOf(FELT), gp);
                g.DrawPath(TileArt.PenOf(FELT2, 6), gp);
            }
            Rectangle inner = new Rectangle(t.X + 14, t.Y + 14, t.Width - 28, t.Height - 28);
            using (GraphicsPath gp2 = RoundRect(inner, 12)) g.DrawPath(TileArt.PenOf(Color.FromArgb(60, 210, 230, 190), 1), gp2);

            // 中央方位字
            using (Font fw = new Font(TileArt.Kai, 26, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush fb = new SolidBrush(Color.FromArgb(70, 232, 214, 168)))
            {
                string s = "東 " + (game.RoundWind + 1) + " 圈 · 第 " + game.HandNo + " 局";
                SizeF sz = g.MeasureString(s, fw);
                g.DrawString(s, fw, fb, cx - sz.Width / 2, cy - 14);
            }

            // 四家：牌背、副露（含独立杠区）、牌河
            for (int seat = 0; seat < 4; seat++) DrawSeat(g, seat, t, cx, cy);

            // 中央停留的大牌
            int fw2 = (int)(SmallW() * 2.0), fh2 = (int)(SmallH() * 2.0);
            Rectangle big = new Rectangle(cx - fw2 / 2, cy - fh2 / 2 - 16, fw2, fh2);
            if (game.FocusSeat >= 0 && game.FocusTile >= 0)
            {
                TileArt.Draw(g, big, game.FocusTile, false, true);
                using (Font f = new Font("Microsoft YaHei UI", 11, FontStyle.Bold))
                using (SolidBrush br = new SolidBrush(GOLD))
                {
                    string s = game.P[game.FocusSeat].Name + " 打出";
                    SizeF sz = g.MeasureString(s, f);
                    g.DrawString(s, f, br, cx - sz.Width / 2, big.Bottom + 6);
                }
            }
            else if (flying && flyTile >= 0)
            {
                double k = Math.Min(1, (DateTime.Now - flyStart).TotalMilliseconds / 105.0);   // v2.4：动画再加快一倍
                Rectangle dest = RiverSlot(flySeat, game.P[flySeat].Discards.Count - 1, cx, cy);
                Rectangle cur = Lerp(big, dest, k);
                TileArt.DrawSmall(g, cur, flyTile);
            }

            DrawPlayerHand(g, t, cx, cy);
            // v2.7：键盘焦点手牌高亮框（仅玩家轮到出牌时）
            if (handFocus >= 0 && game.WaitDiscard && game.Turn == 0 && handFocus < handRects.Count)
            {
                Rectangle hr = handRects[handFocus];
                if (hr.Width > 2)
                {
                    using (Pen pen = new Pen(Color.FromArgb(255, 224, 120), 3))
                        g.DrawRectangle(pen, hr.X - 2, hr.Y - 2, hr.Width + 4, hr.Height + 4);
                }
            }
            DrawSideBar(g, t);
            DrawBannerLayer(g);
            if (clearStage >= 0) DrawClearLayer(g);
        }

        // ===== v2.1 通关展示：打穿提示 16 秒 → 最高分排行榜（撒花循环，可随时点按钮） =====
        void DrawClearLayer(Graphics g)
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            float tcx = W / 2f;   // v2.6：通关页文字/排行榜按整个游戏窗口水平居中（不再跟随牌桌区域）
            // 不透明遮罩盖住牌局残留文字（被踢/状态/最近动作等），通关画面只显示指定内容
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, W, H),
                Color.FromArgb(14, 52, 36), Color.FromArgb(30, 104, 70), LinearGradientMode.ForwardDiagonal))
                g.FillRectangle(b, 0, 0, W, H);
            DrawPetals(g);
            using (Font fBig = new Font(TileArt.Kai, 44, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font fMid = new Font(TileArt.Kai, 30, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font fList = new Font("Microsoft YaHei UI", 13, FontStyle.Bold))
            {
                if (clearStage == 0)
                {
                    string txt = "您已击败全部对手 打穿游戏";
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(214, 32, 32)))
                    {
                        SizeF sz = g.MeasureString(txt, fBig);
                        g.DrawString(txt, fBig, br, tcx - sz.Width / 2, H * 0.45f);
                    }
                }
                else
                {
                    string title = "最高分数排行榜";
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(232, 202, 132)))
                    {
                        SizeF sz = g.MeasureString(title, fMid);
                        g.DrawString(title, fMid, br, tcx - sz.Width / 2, H * 0.30f);
                    }
                    // 按峰值积分降序
                    List<KeyValuePair<string, int>> rank = new List<KeyValuePair<string, int>>();
                    foreach (KeyValuePair<string, int> kv in game.PeakScore) rank.Add(kv);
                    rank.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
                    int show = Math.Min(rank.Count, 6);   // v2.6：排行榜只取本机历史高分前六名
                    float y0 = H * 0.37f;
                    for (int i = 0; i < show; i++)
                    {
                        string line = "第" + (i + 1) + "名  " + rank[i].Key + "  " + rank[i].Value + " 分";
                        using (SolidBrush br = new SolidBrush(i == 0 ? Color.FromArgb(232, 202, 132) : Color.FromArgb(220, 232, 222)))
                        {
                            SizeF sz = g.MeasureString(line, fList);
                            g.DrawString(line, fList, br, tcx - sz.Width / 2, y0 + i * 25);
                        }
                    }
                }
            }
        }

        // ===== ⑦ 字幕大字 + 花雨（结算面板之前播放） =====
        void DrawBannerLayer(Graphics g)
        {
            int H = ClientSize.Height;
            DrawPetals(g);

            // 红色大字庆祝 / 黑色字幕踢出（以牌桌区域取中，不按整个窗口）
            if (bannerIdx >= 0 && bannerIdx < bannerList.Count)
            {
                Game.Announce a = bannerList[bannerIdx];
                using (Font f = new Font(TileArt.Kai, 40, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    Color c = a.Celebrate ? Color.FromArgb(214, 32, 32) : Color.FromArgb(10, 10, 10);
                    using (SolidBrush br = new SolidBrush(c))
                    {
                        SizeF sz = g.MeasureString(a.Text, f);
                        Rectangle tb = TableRect();
                        float x = tb.X + tb.Width / 2f - sz.Width / 2, y = H * 0.30f;
                        RectangleF bg = new RectangleF(x - 26, y - 16, sz.Width + 52, sz.Height + 30);
                        g.FillRectangle(a.Celebrate
                            ? TileArt.BrushOf(Color.FromArgb(215, 255, 244, 214))
                            : TileArt.BrushOf(Color.FromArgb(215, 246, 242, 226)), bg);
                        g.DrawRectangle(TileArt.PenOf(c, 3), bg.X, bg.Y, bg.Width, bg.Height);
                        g.DrawString(a.Text, f, br, x, y);
                    }
                }
            }
        }

        // 花雨粒子（庆祝时；通关遮罩层内也会复用）
        void DrawPetals(Graphics g)
        {
            if (petals.Length > 0)
                for (int i = 0; i < petals.Length; i++)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(215, Color.FromArgb(petals[i].Color))))
                    {
                        GraphicsState st = g.Save();
                        g.TranslateTransform((float)petals[i].X, (float)petals[i].Y);
                        g.RotateTransform((float)(petals[i].Rot * 180 / Math.PI));
                        g.FillEllipse(b, -petals[i].Size / 2, -petals[i].Size, petals[i].Size, petals[i].Size * 2);
                        g.Restore(st);
                    }
                }
        }

        static GraphicsPath RoundRect(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, rad * 2, rad * 2, 180, 90);
            p.AddArc(r.Right - rad * 2, r.Y, rad * 2, rad * 2, 270, 90);
            p.AddArc(r.Right - rad * 2, r.Bottom - rad * 2, rad * 2, rad * 2, 0, 90);
            p.AddArc(r.X, r.Bottom - rad * 2, rad * 2, rad * 2, 90, 90);
            p.CloseFigure();
            return p;
        }

        static Rectangle Lerp(Rectangle a, Rectangle b, double k)
        {
            return new Rectangle((int)(a.X + (b.X - a.X) * k), (int)(a.Y + (b.Y - a.Y) * k),
                (int)(a.Width + (b.Width - a.Width) * k), (int)(a.Height + (b.Height - a.Height) * k));
        }

        // ===== 牌河布局 =====
        // v2.3：玩家/对家每行 10 张；左右两家每行 5 张——左家起点公式含 cols 自动向左挪一张小牌宽，右家起点不变、行尾向右扩一张
        int RiverCols(int seat) { return seat == 0 || seat == 2 ? 10 : 5; }

        Rectangle RiverSlot(int seat, int idx, int cx, int cy)
        {
            int sw = SmallW(), sh = SmallH();
            int cols = RiverCols(seat);
            int col = idx % cols, row = idx / cols;
            if (row > 4) row = 4;
            int ax = 0, ay = 0;
            switch (seat)
            {
                // v2.3：玩家/对家牌河高度回退 v2.2 起点，每行 10 张（10*sw 居中 → 起点 cx-5*sw）
                case 0: ax = cx - 5 * sw; ay = cy + 58; break;
                case 2: ax = cx - 5 * sw; ay = cy - 58 - 3 * sh; break;
                // 左右两家牌河各外移三列，避免第 4 列与上下家牌河叠加
                case 1: ax = cx + 92 + 3 * sw; ay = cy - 2 * sh; break;
                default: ax = cx - 92 - cols * sw - 3 * sw; ay = cy - 2 * sh; break;
            }
            return new Rectangle(ax + col * sw, ay + row * sh, sw - 2, sh - 2);
        }

        // ===== 各家（NPC 手牌背 + 副露 + 杠区 + 牌河） =====
        void DrawSeat(Graphics g, int seat, Rectangle t, int cx, int cy)
        {
            Player p = game.P[seat];
            int sw = SmallW(), sh = SmallH();
            bool dealing = game.CurPhase == Phase.DealAnim;
            int shown = dealing ? Math.Min(13, game.DealStep / 4) : p.Hand.Count;

            // 名称与分数：左右两家昵称/积分折行，上下两家保持同行（不压牌背）
            using (Font f = new Font("Microsoft YaHei UI", 11, FontStyle.Bold))
            using (SolidBrush br = new SolidBrush(seat == game.Turn ? GOLD : Color.FromArgb(220, 232, 222)))
            {
                Point lp = SeatLabelPos(seat, t, cx, cy);
                string name = p.Name + (seat == game.Dealer ? " [庄]" : "");
                if (seat == 1 || seat == 3)
                {
                    g.DrawString(name, f, br, lp.X, lp.Y);
                    g.DrawString(p.Points + " 分", f, br, lp.X, lp.Y + 24);
                }
                else g.DrawString(name + "  " + p.Points + " 分", f, br, lp.X, lp.Y);
            }

            if (seat != 0)
            {
                // 牌背（胡家亮牌改在牌河之后绘制：手牌层级在最上，交叉处盖住河牌）
                if (!dealing && game.ShowWinSeat != seat)
                {
                    int bx = 0, by = 0, dx = 0, dy = 0;
                    switch (seat)
                    {
                        case 2: bx = cx - shown * (sw + 1) / 2; by = t.Y + 26; dx = sw + 1; dy = 0; break;
                        case 1: bx = t.Right - 40 - (int)(sw * 0.4f); by = cy - shown * 12; dx = 0; dy = 12; break;
                        default: bx = t.X + 18; by = cy - shown * 12; dx = 0; dy = 12; break;
                    }
                    for (int i = 0; i < shown; i++)
                        TileArt.DrawBack(g, new Rectangle(bx + i * dx, by + i * dy, sw, sh));
                }
            }

            // 牌河
            for (int i = 0; i < p.Discards.Count; i++)
            {
                if (flying && flySeat == seat && i == p.Discards.Count - 1) continue;
                TileArt.DrawSmall(g, RiverSlot(seat, i, cx, cy), p.Discards[i]);
            }

            if (seat != 0 && game.ShowWinSeat == seat && !dealing)
            {
                // v2.3：胡家亮出手牌牌面（含胡牌张）——画在牌河之后，交叉覆盖时手牌盖河牌
                // 点炮/抢杠胡：胡牌张仍由结算持有（中央大牌），亮牌时在手牌末尾补画放大（v2.3）
                int extraTile = -1;
                if (game.LastResult != null && !game.LastResult.SelfDraw && game.LastResult.WinTile >= 0)
                    extraTile = game.LastResult.WinTile;
                int showN = shown + (extraTile >= 0 ? 1 : 0);
                int bx = 0, by = 0, dx = 0, dy = 0;
                switch (seat)
                {
                    case 2: bx = cx - showN * (sw + 1) / 2; by = t.Y + 26; dx = sw + 1; dy = 0; break;
                    case 1: bx = t.Right - 40 - (int)(sw * 0.4f); by = cy - shown * 12; dx = 0; dy = 12; break;
                    default: bx = t.X + 18; by = cy - shown * 12; dx = 0; dy = 12; break;
                }
                if (seat == 1 || seat == 3)
                {
                    // 竖排亮牌：间距拉开至近不重叠并纵向居中，保证牌面可辨
                    dy = Math.Max(12, (t.Height - 50) / Math.Max(1, showN));
                    by = cy - (showN - 1) * dy / 2;
                }
                for (int i = 0; i < shown; i++)
                {
                    Rectangle r = new Rectangle(bx + i * dx, by + i * dy, sw, sh);
                    TileArt.DrawSmall(g, r, p.Hand[i]);
                }
                if (extraTile >= 0)
                    TileArt.Draw(g, new Rectangle(bx + shown * dx, by + shown * dy, sw + 2, sh + 6), extraTile, false, true);
                if (seat == 1 || seat == 3)
                {
                    // 亮牌列纵向变长，重绘名条避免被牌面盖住
                    using (Font f = new Font("Microsoft YaHei UI", 11, FontStyle.Bold))
                    using (SolidBrush br = new SolidBrush(seat == game.Turn ? GOLD : Color.FromArgb(220, 232, 222)))
                    {
                        Point lp = SeatLabelPos(seat, t, cx, cy);
                        g.DrawString(p.Name + (seat == game.Dealer ? " [庄]" : ""), f, br, lp.X, lp.Y);
                        g.DrawString(p.Points + " 分", f, br, lp.X, lp.Y + 24);
                    }
                }
            }

            // 副露 + 杠区（保持最上，胡家副露牌型始终可见）
            DrawMelds(g, p, seat, t, cx, cy);
        }

        Point SeatLabelPos(int seat, Rectangle t, int cx, int cy)
        {
            switch (seat)
            {
                case 0: return new Point(cx - 60, t.Bottom - 26);
                case 2: return new Point(cx - 60, t.Y + 6);
                case 1: return new Point(t.Right - 122, cy - 200);                  // 右侧：暗牌上方两行
                default: return new Point(t.X + 16, cy - 12 + SmallH() + 6);        // 左侧：暗牌最下方
            }
        }

        void DrawMelds(Graphics g, Player p, int seat, Rectangle t, int cx, int cy)
        {
            int sw = SmallW(), sh = SmallH();
            List<Meld> normal = new List<Meld>(), kongs = new List<Meld>();
            foreach (Meld m in p.Melds) (m.IsKong ? kongs : normal).Add(m);
            int bx, by, step;
            switch (seat)
            {
                case 0: bx = t.X + 20; by = t.Bottom - 74; step = 3 * sw + 6; break;
                case 2: bx = t.X + 20; by = t.Y + 62; step = 3 * sw + 6; break;
                case 1: bx = t.Right - 3 * sw - 16; by = cy + 20; step = sh + 4; break;   // 右侧：暗牌下方，列满折向左
                default: bx = t.X + 14; by = cy - 140; step = sh + 4; break;              // 左侧：位置不变，列满折向右
            }
            bool vertical = seat == 1 || seat == 3;
            int colW = 3 * (int)(sw * 0.86) + 14;
            int idx = 0, col = 0, row = 0;
            foreach (Meld m in normal)
            {
                if (vertical)
                {
                    int mx = seat == 1 ? bx - col * colW : bx + col * colW;
                    DrawOneMeld(g, m, mx, by + row * step, sw, sh, false);
                    row++;
                    if (row >= 3) { row = 0; col++; }   // 每列 3 组，避免与昵称/积分冲突
                }
                else { DrawOneMeld(g, m, bx + idx * step, by, sw, sh, false); }
                idx++;
            }
            if (kongs.Count > 0)
            {
                int kx, ky;
                if (vertical)
                {
                    kx = seat == 1 ? bx - col * colW : bx + col * colW;
                    ky = by + row * step;
                }
                else { kx = bx + idx * step + 12; ky = by; }
                using (Font f = new Font("Microsoft YaHei UI", 9, FontStyle.Bold))
                using (SolidBrush br = new SolidBrush(GOLD))
                    g.DrawString("杠区", f, br, kx, ky - 16);
                foreach (Meld m in kongs) { DrawOneMeld(g, m, kx, ky, sw, sh, true); kx += 4 * sw + 4; }
            }
        }

        void DrawOneMeld(Graphics g, Meld m, int x, int y, int sw, int sh, bool isKong)
        {
            int n = m.Tiles.Count;
            int w = isKong ? (int)(sw * 0.72) : (int)(sw * 0.86);
            int h = (int)(sh * 0.86);
            for (int i = 0; i < n; i++)
            {
                Rectangle r = new Rectangle(x + i * (w + 1), y, w, h);
                if (isKong) g.FillRectangle(TileArt.BrushOf(Color.FromArgb(190, 158, 84)), new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2));
                TileArt.DrawSmall(g, r, m.Tiles[i]);
            }
            using (Font f = new Font("Microsoft YaHei UI", 8))
            using (SolidBrush br = new SolidBrush(GOLD))
                g.DrawString(m.Label(), f, br, x, y + h + 1);
        }

        // ===== 玩家手牌（新摸的牌放大高亮） =====
        void DrawPlayerHand(Graphics g, Rectangle t, int cx, int cy)
        {
            Player p = game.P[0];
            int tw = HandW(), th = HandH();
            bool dealing = game.CurPhase == Phase.DealAnim;
            int shown = dealing ? Math.Min(13, game.DealStep / 4) : p.Hand.Count;
            // v2.3：胡牌结算——胡牌张列入手牌展示（自摸胡高亮手内那张，点炮胡在末尾补画放大）
            int extraTile = -1;
            if (!dealing && game.ShowWinSeat == 0 && game.LastResult != null && game.LastResult.WinTile >= 0)
            {
                if (!game.LastResult.SelfDraw) extraTile = game.LastResult.WinTile;
            }
            int total = (p.Hand.Count + (extraTile >= 0 ? 1 : 0)) * (tw + 3);
            int x0 = cx - total / 2;
            int y0 = ClientSize.Height - th - 24 - (int)(th * 0.4);   // v2.3：整体上移一张大牌高度的 40%，不贴窗口底边

            int drawnIdx = -1;
            if (!dealing && game.DrawnSeat == 0 && game.DrawnTile >= 0)
                for (int i = p.Hand.Count - 1; i >= 0; i--) if (p.Hand[i] == game.DrawnTile) { drawnIdx = i; break; }
            // 结算态：自摸胡的胡牌张高亮
            if (!dealing && game.ShowWinSeat == 0 && game.LastResult != null && game.LastResult.SelfDraw && game.LastResult.WinTile >= 0)
                for (int i = p.Hand.Count - 1; i >= 0; i--) if (p.Hand[i] == game.LastResult.WinTile) { drawnIdx = i; break; }

            for (int i = 0; i < shown && i < p.Hand.Count; i++)
            {
                bool big = i == drawnIdx;
                Rectangle r = new Rectangle(x0 + i * (tw + 3), y0 - (big ? 14 : 0), tw + (big ? 4 : 0), th + (big ? 14 : 0));
                TileArt.Draw(g, r, p.Hand[i], dealing, big);
                handRects.Add(r);
            }
            // 点炮胡：胡牌张补画在手牌末尾并放大
            if (extraTile >= 0)
            {
                Rectangle r = new Rectangle(x0 + shown * (tw + 3), y0 - 14, tw + 4, th + 14);
                TileArt.Draw(g, r, extraTile, false, true);
                handRects.Add(new Rectangle(-100, -100, 1, 1));
            }
            // 发牌阶段补齐占位热区
            for (int i = shown; i < p.Hand.Count; i++) handRects.Add(new Rectangle(-100, -100, 1, 1));
        }

        // ===== 右侧信息栏 =====
        void DrawSideBar(Graphics g, Rectangle t)
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            int x = t.Right + 12, w = W - x - 12;
            if (w < 90) return;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(16, 56, 38)))
                g.FillRectangle(bg, x - 6, 56, w + 6, H - 70);
            using (Font f = new Font("Microsoft YaHei UI", 10))
            using (Font fb = new Font("Microsoft YaHei UI", 11, FontStyle.Bold))
            using (SolidBrush br = new SolidBrush(Color.FromArgb(224, 236, 222)))
            using (SolidBrush gold = new SolidBrush(GOLD))
            {
                int y = 66;
                g.DrawString("牌墙剩余 " + Math.Max(0, game.TailPtr - game.WallPtr + 1) + " 张", fb, gold, x, y); y += 26;
                for (int i = 0; i < 4; i++)
                {
                    Player p = game.P[i];
                    g.DrawString(p.Name + (i == game.Dealer ? "[庄]" : "") + "：" + p.Points + " 分", f, br, x, y);
                    y += 22;
                }
                y += 12;
                g.DrawString("状态", fb, gold, x, y); y += 24;
                string st = game.Status;
                while (st.Length > 0)
                {
                    int take = Math.Min(11, st.Length);
                    g.DrawString(st.Substring(0, take), f, br, x, y); y += 20;
                    st = st.Substring(take);
                    if (y > H - 190) break;
                }
                y += 10;
                // v2.1：听牌提示已取消显示
                y += 6;
                g.DrawString("最近动作", fb, gold, x, y); y += 22;
                for (int i = Math.Max(0, game.Log.Count - 3); i < game.Log.Count; i++)
                {
                    string s = game.Log[i];
                    if (s.Length > 12) s = s.Substring(0, 12);
                    g.DrawString(s, f, br, x, y); y += 20;
                    if (y > H - 130) break;
                }
                // v2.3：玩家下叫时显示听牌番数（行首仅「听牌番数n」，明细以「番」计，按宽度自动折行防超框）
                if (game.P != null && game.P[0] != null)
                {
                    ReadyInfo rd = game.ReadyStat(game.P[0]);
                    if (rd.Ready && rd.Fans.Count > 0)
                    {
                        using (SolidBrush warn = new SolidBrush(Color.FromArgb(244, 190, 96)))
                        {
                            y += 8;
                            int maxWidth = w - 10;   // 栏内可用宽度，防止文字超出窗口外框
                            g.DrawString("听牌番数" + rd.Fan, fb, warn, x, y); y += 22;
                            int i = 0;
                            while (i < rd.Fans.Count && y <= H - 24)
                            {
                                string one = FanText(rd.Fans[i]); i++;
                                while (g.MeasureString(one + "；", f).Width > maxWidth && one.Length > 1)
                                    one = one.Substring(0, one.Length - 1);   // 单个长番种也不超框
                                string line = one + "；";
                                while (i < rd.Fans.Count)   // 放得下才并排，窄窗口自动折成每行一个
                                {
                                    string two = line + FanText(rd.Fans[i]) + "；";
                                    if (g.MeasureString(two, f).Width <= maxWidth) { line = two; i++; }
                                    else break;
                                }
                                g.DrawString(line, f, warn, x, y); y += 19;
                            }
                        }
                    }
                }
            }
        }
    }
}
