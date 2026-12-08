﻿using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace GuoBiaoMahjong
{
    // ===== 牌面绘制：全部代码绘制，无图片资源，任意缩放不失真 =====
    // 萬 = 上红数字 + 下黑"萬"，同字号正楷；筒 = 同心圆桶；条 = 竹节；字 = 正楷大字；白 = 红绿双框留白
    public static class TileArt
    {
        static FontFamily kai;
        static Dictionary<int, Brush> brushes = new Dictionary<int, Brush>();
        static Dictionary<string, Pen> pens = new Dictionary<string, Pen>();

        // 缓存 GDI+ 对象：牌桌每帧重绘上百张牌，绝不逐次 new 画刷/画笔
        public static Brush BrushOf(Color c)
        {
            int k = c.ToArgb();
            if (!brushes.ContainsKey(k)) brushes[k] = new SolidBrush(c);
            return brushes[k];
        }
        public static Pen PenOf(Color c) { return PenOf(c, 1f); }
        public static Pen PenOf(Color c, float w)
        {
            string k = c.ToArgb() + "_" + w.ToString("F2");
            if (!pens.ContainsKey(k)) pens[k] = new Pen(c, w);
            return pens[k];
        }

        public static FontFamily Kai
        {
            get
            {
                if (kai != null) return kai;
                string[] want = { "KaiTi", "楷体", "STKaiti", "KaiTi_GB2312", "楷体_GB2312", "SimSun", "宋体" };
                foreach (string w in want)
                {
                    foreach (FontFamily f in FontFamily.Families)
                        if (f.Name == w) { kai = f; return kai; }
                }
                kai = FontFamily.GenericSerif;
                return kai;
            }
        }

        static readonly Color RED = Color.FromArgb(190, 32, 40);
        static readonly Color BLACK = Color.FromArgb(28, 30, 34);
        static readonly Color BLUE = Color.FromArgb(32, 84, 158);
        static readonly Color GREEN = Color.FromArgb(24, 116, 62);
        static readonly Color HONOR_BLUE = Color.FromArgb(36, 78, 150);

        public static Color HonorColor(int t)
        {
            switch (t)
            {
                case 27: return HONOR_BLUE;   // 東 蓝
                case 28: return BLACK;       // 南 黑
                case 29: return HONOR_BLUE;   // 西 蓝
                case 30: return BLACK;       // 北 黑
                case 31: return RED;         // 中 红
                case 32: return GREEN;       // 發 绿
                default: return BLACK;       // 白（框色另绘）
            }
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, rad * 2, rad * 2, 180, 90);
            p.AddArc(r.Right - rad * 2, r.Y, rad * 2, rad * 2, 270, 90);
            p.AddArc(r.Right - rad * 2, r.Bottom - rad * 2, rad * 2, rad * 2, 0, 90);
            p.AddArc(r.X, r.Bottom - rad * 2, rad * 2, rad * 2, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>绘制一张牌。faceDown 为背面，glow 为高亮（新摸的牌）</summary>
        public static void Draw(Graphics g, Rectangle r, int tile, bool faceDown, bool glow)
        {
            SmoothingMode sm = g.SmoothingMode;
            TextRenderingHint th = g.TextRenderingHint;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            RectangleF rr = new RectangleF(r.X, r.Y, r.Width, r.Height);
            // 阴影
            using (GraphicsPath sh = Round(new RectangleF(rr.X + 2, rr.Y + 3, rr.Width, rr.Height), Math.Max(2, r.Width * 0.09f)))
                g.FillPath(BrushOf(Color.FromArgb(70, 0, 0, 0)), sh);
            using (GraphicsPath gp = Round(rr, Math.Max(2, r.Width * 0.09f)))
            {
                g.FillPath(BrushOf(glow ? Color.FromArgb(255, 250, 224) : Color.FromArgb(253, 251, 243)), gp);
                g.DrawPath(PenOf(glow ? Color.FromArgb(226, 158, 40) : Color.FromArgb(150, 120, 100), Math.Max(1, r.Width * 0.022f)), gp);
            }
            if (faceDown)
            {
                RectangleF inn = new RectangleF(rr.X + rr.Width * 0.12f, rr.Y + rr.Height * 0.08f, rr.Width * 0.76f, rr.Height * 0.84f);
                using (GraphicsPath bp = Round(inn, r.Width * 0.06f))
                {
                    g.FillPath(BrushOf(Color.FromArgb(38, 104, 68)), bp);
                    g.DrawPath(PenOf(Color.FromArgb(22, 70, 44), Math.Max(1, r.Width * 0.02f)), bp);
                }
                g.DrawRectangle(PenOf(Color.FromArgb(70, 140, 100), Math.Max(1, r.Width * 0.025f)),
                    inn.X + inn.Width * 0.22f, inn.Y + inn.Height * 0.25f, inn.Width * 0.56f, inn.Height * 0.5f);
            }
            else if (tile >= 27) DrawHonor(g, rr, tile);
            else if (tile < 9) DrawWan(g, rr, tile);
            else if (tile < 18) DrawTong(g, rr, tile - 9);
            else DrawTiao(g, rr, tile - 18);

            g.SmoothingMode = sm;
            g.TextRenderingHint = th;
        }

        static Font MakeFont(float px) { return new Font(Kai, Math.Max(6, px), FontStyle.Bold, GraphicsUnit.Pixel); }

        static void Center(Graphics g, string s, Font f, Brush b, RectangleF r, float dy)
        {
            SizeF sz = g.MeasureString(s, f, 1000, StringFormat.GenericTypographic);
            g.DrawString(s, f, b, r.X + (r.Width - sz.Width) / 2, r.Y + dy * r.Height - sz.Height / 2 - sz.Height * 0.06f, StringFormat.GenericTypographic);
        }

        // 萬：红色数字 + 黑色萬，两字同尺寸
        static void DrawWan(Graphics g, RectangleF r, int n)
        {
            float fs = r.Height * 0.40f;
            using (Font f = MakeFont(fs))
            {
                Center(g, T.NumName[n], f, BrushOf(RED), r, 0.29f);
                Center(g, "萬", f, BrushOf(BLACK), r, 0.72f);
            }
        }

        // 字牌：正楷大字；白板为红绿双框留白
        static void DrawHonor(Graphics g, RectangleF r, int t)
        {
            if (t == 33)
            {
                float m = r.Width * 0.16f;
                RectangleF o = new RectangleF(r.X + m, r.Y + r.Height * 0.14f, r.Width - 2 * m, r.Height - r.Height * 0.28f);
                g.DrawRectangle(PenOf(RED, Math.Max(1.5f, r.Width * 0.075f)), o.X, o.Y, o.Width, o.Height);
                float m2 = r.Width * 0.29f;
                RectangleF i2 = new RectangleF(r.X + m2, r.Y + r.Height * 0.26f, r.Width - 2 * m2, r.Height - r.Height * 0.52f);
                g.DrawRectangle(PenOf(GREEN, Math.Max(1.2f, r.Width * 0.05f)), i2.X, i2.Y, i2.Width, i2.Height);
                return;
            }
            using (Font f = MakeFont(r.Height * 0.64f))
                Center(g, T.HonorName[t - 27], f, BrushOf(HonorColor(t)), r, 0.5f);
        }

        static readonly Color PAPER = Color.FromArgb(253, 251, 243);
        static readonly Color GREEN_DARK = Color.FromArgb(16, 92, 48);
        static readonly Color BLUE_DARK = Color.FromArgb(22, 62, 122);

        static PointF Pt(float x, float y) { return new PointF(x, y); }

        // ===== 筒子：传统同心圆「桶」，红/绿/蓝三色按截图 3 排布 =====
        static PointF[] TongLayout(int n)
        {
            switch (n)
            {
                case 0: return new PointF[] { Pt(0.50f, 0.50f) };                       // 一筒（特殊大圆）
                case 1: return new PointF[] { Pt(0.42f, 0.30f), Pt(0.58f, 0.70f) };     // 二筒（近竖对角）
                case 2: return new PointF[] { Pt(0.28f, 0.22f), Pt(0.50f, 0.50f), Pt(0.72f, 0.78f) };
                case 3: return new PointF[] { Pt(0.30f, 0.33f), Pt(0.70f, 0.33f), Pt(0.30f, 0.67f), Pt(0.70f, 0.67f) };
                case 4: return new PointF[] { Pt(0.30f, 0.24f), Pt(0.70f, 0.24f), Pt(0.50f, 0.50f), Pt(0.30f, 0.76f), Pt(0.70f, 0.76f) };
                case 5: return new PointF[] { Pt(0.32f, 0.20f), Pt(0.68f, 0.20f), Pt(0.32f, 0.50f), Pt(0.68f, 0.50f), Pt(0.32f, 0.80f), Pt(0.68f, 0.80f) };
                // 七筒：水平翻转，上排三枚横排 + 下排四枚向左下斜排，构成"7"字形
                case 6: return new PointF[] { Pt(0.26f, 0.20f), Pt(0.50f, 0.20f), Pt(0.74f, 0.20f), Pt(0.74f, 0.44f), Pt(0.58f, 0.57f), Pt(0.42f, 0.70f), Pt(0.26f, 0.83f) };
                // 八筒：延续六筒风格，两列四行
                case 7: return new PointF[] { Pt(0.34f, 0.17f), Pt(0.66f, 0.17f), Pt(0.34f, 0.39f), Pt(0.66f, 0.39f), Pt(0.34f, 0.61f), Pt(0.66f, 0.61f), Pt(0.34f, 0.83f), Pt(0.66f, 0.83f) };
                default: return new PointF[] { Pt(0.22f, 0.20f), Pt(0.50f, 0.20f), Pt(0.78f, 0.20f), Pt(0.22f, 0.50f), Pt(0.50f, 0.50f), Pt(0.78f, 0.50f), Pt(0.22f, 0.80f), Pt(0.50f, 0.80f), Pt(0.78f, 0.80f) };
            }
        }

        static Color[] TongColors(int n)
        {
            switch (n)
            {
                case 1: return new Color[] { BLUE, GREEN };
                case 2: return new Color[] { BLUE, RED, GREEN };
                case 3: return new Color[] { GREEN, GREEN, BLUE, BLUE };
                case 4: return new Color[] { GREEN, GREEN, RED, BLUE, BLUE };
                case 5: return new Color[] { GREEN, GREEN, RED, RED, BLUE, BLUE };
                case 6: return new Color[] { GREEN, GREEN, GREEN, RED, RED, RED, RED };
                case 7: return new Color[] { BLUE, BLUE, BLUE, BLUE, BLUE, BLUE, BLUE, BLUE };
                default: return new Color[] { RED, RED, RED, BLUE, BLUE, BLUE, GREEN, GREEN, GREEN };
            }
        }

        static void DrawCoin(Graphics g, float cx, float cy, float R, Color col)
        {
            if (R < 1f) return;
            g.FillEllipse(BrushOf(PAPER), cx - R, cy - R, R * 2, R * 2);
            g.DrawEllipse(PenOf(col, Math.Max(1.2f, R * 0.30f)), cx - R * 0.85f, cy - R * 0.85f, R * 1.70f, R * 1.70f);
            g.DrawEllipse(PenOf(col, Math.Max(1f, R * 0.16f)), cx - R * 0.52f, cy - R * 0.52f, R * 1.04f, R * 1.04f);
            g.FillEllipse(BrushOf(col), cx - R * 0.14f, cy - R * 0.14f, R * 0.28f, R * 0.28f);
        }

        // 一筒：一颗几乎占满牌面的大圆（蓝色齿纹外环 + 红环 + 绿心 + 红十字）
        static void DrawBigCoin(Graphics g, RectangleF r)
        {
            float s = Math.Min(r.Width, r.Height);
            float R = s * 0.37f;
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            float lw = Math.Max(1f, s * 0.022f);
            for (int k = 0; k < 24; k++)
            {
                double a = k * Math.PI / 12;
                float c = (float)Math.Cos(a), si = (float)Math.Sin(a);
                g.DrawLine(PenOf(BLUE, lw), cx + c * R * 1.02f, cy + si * R * 1.02f, cx + c * R * 1.13f, cy + si * R * 1.13f);
            }
            g.DrawEllipse(PenOf(BLUE, Math.Max(1.5f, s * 0.075f)), cx - R, cy - R, R * 2, R * 2);
            g.DrawEllipse(PenOf(RED, Math.Max(1.2f, s * 0.055f)), cx - R * 0.70f, cy - R * 0.70f, R * 1.40f, R * 1.40f);
            g.DrawEllipse(PenOf(GREEN, Math.Max(1.2f, s * 0.045f)), cx - R * 0.44f, cy - R * 0.44f, R * 0.88f, R * 0.88f);
            g.DrawLine(PenOf(RED, Math.Max(1.2f, s * 0.045f)), cx - R * 0.30f, cy, cx + R * 0.30f, cy);
            g.DrawLine(PenOf(RED, Math.Max(1.2f, s * 0.045f)), cx, cy - R * 0.30f, cx, cy + R * 0.30f);
            g.FillEllipse(BrushOf(RED), cx - R * 0.10f, cy - R * 0.10f, R * 0.20f, R * 0.20f);
            for (int k = 0; k < 4; k++)
            {
                double a = Math.PI / 4 + k * Math.PI / 2;
                float px = cx + (float)Math.Cos(a) * R * 0.57f, py = cy + (float)Math.Sin(a) * R * 0.57f;
                g.FillEllipse(BrushOf(RED), px - R * 0.09f, py - R * 0.09f, R * 0.18f, R * 0.18f);
            }
        }

        static void DrawTong(Graphics g, RectangleF r, int n)
        {
            if (n == 0) { DrawBigCoin(g, r); return; }
            PointF[] ps = TongLayout(n);
            Color[] cs = TongColors(n);
            // 二、三、四筒圆更大（直径约 0.38 倍牌宽、近乎相切），其余保持上一版大小
            float R = (n >= 1 && n <= 3)
                ? Math.Min(r.Width * 0.19f, r.Height * 0.135f)
                : Math.Min(r.Width * 0.145f, r.Height * 0.105f);
            for (int i = 0; i < ps.Length; i++)
                DrawCoin(g, r.X + ps[i].X * r.Width, r.Y + ps[i].Y * r.Height, R, cs[i]);
        }

        // ===== 条子：竹节图形；一条为幺鸡（彩鸟），八条为上下对称 W/M =====
        static void DrawBamboo(Graphics g, float cx, float cy, float w, float h, Color col, float angle)
        {
            if (w < 1f) return;
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            if (angle != 0) g.RotateTransform(angle);
            g.FillRectangle(BrushOf(col), -w / 2, -h / 2, w, h);
            g.FillEllipse(BrushOf(col), -w / 2, -h / 2 - w / 2, w, w);
            g.FillEllipse(BrushOf(col), -w / 2, h / 2 - w / 2, w, w);
            float band = Math.Max(1f, h * 0.075f);
            g.FillRectangle(BrushOf(PAPER), -w / 2 - 0.5f, -h * 0.18f, w + 1, band);
            g.FillRectangle(BrushOf(PAPER), -w / 2 - 0.5f, h * 0.10f, w + 1, band);
            g.Restore(st);
        }

        static PointF[] TiaoLayout(int n)
        {
            switch (n)
            {
                case 1: return new PointF[] { Pt(0.50f, 0.30f), Pt(0.50f, 0.70f) };                        // 二条
                case 2: return new PointF[] { Pt(0.50f, 0.26f), Pt(0.32f, 0.72f), Pt(0.68f, 0.72f) };     // 三条
                case 3: return new PointF[] { Pt(0.32f, 0.30f), Pt(0.68f, 0.30f), Pt(0.32f, 0.70f), Pt(0.68f, 0.70f) };
                case 4: return new PointF[] { Pt(0.32f, 0.24f), Pt(0.68f, 0.24f), Pt(0.50f, 0.50f), Pt(0.32f, 0.76f), Pt(0.68f, 0.76f) };
                case 5: return new PointF[] { Pt(0.34f, 0.22f), Pt(0.66f, 0.22f), Pt(0.34f, 0.50f), Pt(0.66f, 0.50f), Pt(0.34f, 0.78f), Pt(0.66f, 0.78f) };
                // 七条：上一根红竹节，下 3×2 共六根绿竹节（维持原样）
                case 6: return new PointF[] { Pt(0.50f, 0.18f), Pt(0.24f, 0.52f), Pt(0.50f, 0.52f), Pt(0.76f, 0.52f), Pt(0.24f, 0.80f), Pt(0.50f, 0.80f), Pt(0.76f, 0.80f) };
                // 八条：上半倒 M（两竖 + 中间"^"），下半正 M（两竖 + 中间"V"）；整体向中轴收拢、纵向拉开
                case 7: return new PointF[] { Pt(0.26f, 0.27f), Pt(0.39f, 0.27f), Pt(0.61f, 0.27f), Pt(0.74f, 0.27f),
                                              Pt(0.26f, 0.73f), Pt(0.39f, 0.73f), Pt(0.61f, 0.73f), Pt(0.74f, 0.73f) };
                // 九条：3×3，中列红蓝相间
                default: return new PointF[] { Pt(0.24f, 0.22f), Pt(0.50f, 0.22f), Pt(0.76f, 0.22f),
                                              Pt(0.24f, 0.50f), Pt(0.50f, 0.50f), Pt(0.76f, 0.50f),
                                              Pt(0.24f, 0.78f), Pt(0.50f, 0.78f), Pt(0.76f, 0.78f) };
            }
        }

        static Color[] TiaoColors(int n)
        {
            switch (n)
            {
                case 4: return new Color[] { GREEN, GREEN, RED, GREEN, GREEN };
                case 6: return new Color[] { RED, GREEN, GREEN, GREEN, GREEN, GREEN, GREEN };
                case 8: return new Color[] { GREEN, RED, GREEN, GREEN, BLUE, GREEN, GREEN, RED, GREEN };
                default:
                    Color[] a = new Color[n == 7 ? 8 : (n == 5 ? 6 : (n == 3 ? 4 : 3))];
                    for (int i = 0; i < a.Length; i++) a[i] = GREEN;
                    return a;
            }
        }

        static float[] TiaoAngles(int n)
        {
            // 八条：[0][3][4][7] 左右四根竖直；[1][2] 组成尖朝上的 ^，[5][6] 组成尖朝下的 V（上下对调）
            if (n == 7) return new float[] { 0, 45, -45, 0, 0, -45, 45, 0 };
            float[] z = new float[n == 7 ? 8 : (n == 5 || n == 6 ? 7 : (n == 3 || n == 4 ? 5 : 3))];
            return z;
        }

        static void DrawTiao(Graphics g, RectangleF r, int n)
        {
            if (n == 0) { DrawSparrow(g, r); return; }
            PointF[] ps = TiaoLayout(n);
            Color[] cs = TiaoColors(n);
            float[] ang = TiaoAngles(n);
            // 八条用更细长的竹节，倾斜后首尾相接成连续 M 折线，整体纵向拉长
            bool slant = n == 7;
            float w = r.Width * (slant ? 0.11f : 0.13f), h = r.Height * (slant ? 0.30f : 0.155f);
            for (int i = 0; i < ps.Length; i++)
                DrawBamboo(g, r.X + ps[i].X * r.Width, r.Y + ps[i].Y * r.Height, w, h,
                    cs[i], i < ang.Length ? ang[i] : 0f);
        }

        // 幺鸡：较大的彩色小鸟（红冠、蓝身、绿翅、红长尾）
        static void DrawSparrow(Graphics g, RectangleF r)
        {
            float s = Math.Min(r.Width, r.Height);
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            float tail = Math.Max(1.2f, s * 0.032f);
            for (int i = 0; i < 3; i++)
            {
                float o = i * 0.055f;
                g.DrawBezier(PenOf(RED, tail),
                    new PointF(-0.06f * s, 0.10f * s), new PointF(-0.26f * s, (0.18f + o) * s),
                    new PointF(-0.42f * s, (0.30f + o) * s), new PointF(-0.30f * s, (0.44f + o) * s));
            }
            using (GraphicsPath body = new GraphicsPath())
            {
                body.AddEllipse(-0.18f * s, -0.10f * s, 0.44f * s, 0.34f * s);
                g.FillPath(BrushOf(BLUE), body);
                g.DrawPath(PenOf(BLUE_DARK, Math.Max(1f, s * 0.018f)), body);
            }
            using (GraphicsPath wing = new GraphicsPath())
            {
                wing.AddBezier(new PointF(-0.02f * s, -0.02f * s), new PointF(-0.16f * s, -0.26f * s),
                    new PointF(-0.34f * s, -0.20f * s), new PointF(-0.30f * s, 0.02f * s));
                wing.AddBezier(new PointF(-0.30f * s, 0.02f * s), new PointF(-0.26f * s, 0.16f * s),
                    new PointF(-0.10f * s, 0.14f * s), new PointF(-0.02f * s, -0.02f * s));
                g.FillPath(BrushOf(GREEN), wing);
                g.DrawPath(PenOf(GREEN_DARK, Math.Max(1f, s * 0.016f)), wing);
            }
            g.DrawBezier(PenOf(BLUE, Math.Max(1f, s * 0.020f)),
                new PointF(-0.08f * s, -0.04f * s), new PointF(-0.18f * s, -0.14f * s),
                new PointF(-0.26f * s, -0.12f * s), new PointF(-0.28f * s, 0.00f * s));
            g.FillEllipse(BrushOf(BLUE), 0.08f * s, -0.28f * s, 0.22f * s, 0.22f * s);
            g.DrawEllipse(PenOf(BLUE_DARK, Math.Max(1f, s * 0.016f)), 0.08f * s, -0.28f * s, 0.22f * s, 0.22f * s);
            g.FillPolygon(BrushOf(RED), new PointF[] {
                new PointF(0.10f * s, -0.28f * s), new PointF(0.18f * s, -0.46f * s), new PointF(0.27f * s, -0.28f * s) });
            g.FillPolygon(BrushOf(RED), new PointF[] {
                new PointF(0.28f * s, -0.19f * s), new PointF(0.41f * s, -0.14f * s), new PointF(0.28f * s, -0.10f * s) });
            g.FillEllipse(BrushOf(Color.White), 0.19f * s, -0.22f * s, 0.075f * s, 0.075f * s);
            g.FillEllipse(BrushOf(BLACK), 0.215f * s, -0.205f * s, 0.034f * s, 0.034f * s);
            g.DrawLine(PenOf(GREEN_DARK, Math.Max(1f, s * 0.022f)),
                new PointF(0.10f * s, 0.20f * s), new PointF(0.06f * s, 0.36f * s));
            g.DrawLine(PenOf(GREEN_DARK, Math.Max(1f, s * 0.022f)),
                new PointF(-0.12f * s, 0.40f * s), new PointF(0.30f * s, 0.40f * s));
            g.Restore(st);
        }

        /// <summary>缩小版牌面（牌河/副露用）：直接复用同一绘制器</summary>
        public static void DrawSmall(Graphics g, Rectangle r, int tile) { Draw(g, r, tile, false, false); }

        public static void DrawBack(Graphics g, Rectangle r) { Draw(g, r, 0, true, false); }
    }
}
