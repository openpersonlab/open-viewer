using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenViewer
{
    public sealed class ThemePalette
    {
        // 열린사람 랩 브랜드 토큰 (열린캡처·열린변환 통일)
        public static readonly Color BrandNavy = Color.FromArgb(11, 30, 56);      // #0B1E38
        public static readonly Color BrandBlue = Color.FromArgb(0, 119, 182);     // #0077B6
        public static readonly Color BrandSky = Color.FromArgb(41, 182, 246);     // #29B6F6
        public static readonly Color BrandIce = Color.FromArgb(220, 229, 239);    // #DCE5EF

        public bool IsDark { get; private set; }
        public Color WindowBack { get; private set; }
        public Color ChromeBack { get; private set; }
        public Color SurfaceBack { get; private set; }
        public Color CardBack { get; private set; }
        public Color CanvasBack { get; private set; }
        public Color InputBack { get; private set; }
        public Color Border { get; private set; }
        public Color TextPrimary { get; private set; }
        public Color TextMuted { get; private set; }
        public Color ButtonBack { get; private set; }
        public Color ButtonHover { get; private set; }
        public Color ButtonActive { get; private set; }
        public Color Accent { get; private set; }
        public Color AccentSoftBack { get; private set; }
        public Color AccentText { get; private set; }
        public Color DangerText { get; private set; }
        public Color StatusBack { get; private set; }

        public static readonly ThemePalette Light = new ThemePalette
        {
            IsDark = false,
            WindowBack = Color.FromArgb(244, 247, 250),   // #F4F7FA
            ChromeBack = Color.FromArgb(255, 255, 255),   // #FFFFFF
            SurfaceBack = Color.FromArgb(244, 247, 250),  // #F4F7FA
            CardBack = Color.FromArgb(255, 255, 255),     // #FFFFFF
            CanvasBack = Color.FromArgb(238, 242, 247),   // 사진에 집중되는 차분한 밝은 캔버스
            InputBack = Color.FromArgb(255, 255, 255),
            Border = Color.FromArgb(220, 229, 239),       // #DCE5EF
            TextPrimary = Color.FromArgb(11, 30, 56),     // #0B1E38
            TextMuted = Color.FromArgb(92, 108, 128),
            ButtonBack = Color.FromArgb(255, 255, 255),
            ButtonHover = Color.FromArgb(235, 243, 250),
            ButtonActive = Color.FromArgb(0, 119, 182),
            Accent = Color.FromArgb(0, 119, 182),         // #0077B6
            AccentSoftBack = Color.FromArgb(232, 244, 252),
            AccentText = Color.White,
            DangerText = Color.FromArgb(198, 48, 48),
            StatusBack = Color.FromArgb(255, 255, 255)
        };

        public static readonly ThemePalette Dark = new ThemePalette
        {
            IsDark = true,
            WindowBack = Color.FromArgb(18, 22, 29),
            ChromeBack = Color.FromArgb(24, 30, 40),
            SurfaceBack = Color.FromArgb(30, 38, 50),
            CardBack = Color.FromArgb(26, 33, 44),
            CanvasBack = Color.FromArgb(15, 18, 24),
            InputBack = Color.FromArgb(22, 28, 38),
            Border = Color.FromArgb(50, 62, 80),
            TextPrimary = Color.FromArgb(238, 243, 249),
            TextMuted = Color.FromArgb(152, 166, 186),
            ButtonBack = Color.FromArgb(33, 42, 56),
            ButtonHover = Color.FromArgb(45, 57, 76),
            ButtonActive = Color.FromArgb(0, 119, 182),
            Accent = Color.FromArgb(41, 182, 246),        // #29B6F6
            AccentSoftBack = Color.FromArgb(22, 48, 70),
            AccentText = Color.White,
            DangerText = Color.FromArgb(255, 134, 134),
            StatusBack = Color.FromArgb(21, 26, 35)
        };

        public static ThemePalette ForSettings(AppSettings settings)
        {
            if (settings == null) return Light;
            return settings.ResolveIsDark() ? Dark : Light;
        }

        public static Panel CreateBrandBar()
        {
            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 3;
            bar.TabStop = false;
            bar.Paint += delegate(object sender, PaintEventArgs e)
            {
                Rectangle r = bar.ClientRectangle;
                int half = r.Width / 2;
                using (SolidBrush bLeft = new SolidBrush(BrandBlue))
                using (SolidBrush bRight = new SolidBrush(BrandSky))
                {
                    e.Graphics.FillRectangle(bLeft, 0, 0, half, r.Height);
                    e.Graphics.FillRectangle(bRight, half, 0, r.Width - half, r.Height);
                }
            };
            bar.Resize += delegate { bar.Invalidate(); };
            return bar;
        }

        public static void StyleButton(Button btn, ThemePalette p, bool primary)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.UseVisualStyleBackColor = false;
            btn.Cursor = Cursors.Hand;
            if (primary)
            {
                btn.BackColor = BrandBlue;
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderColor = p.IsDark ? BrandSky : BrandBlue;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(0, 136, 206);
                btn.FlatAppearance.MouseDownBackColor = BrandNavy;
            }
            else
            {
                btn.BackColor = p.ButtonBack;
                btn.ForeColor = p.TextPrimary;
                btn.FlatAppearance.BorderColor = p.Border;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.MouseOverBackColor = p.ButtonHover;
                btn.FlatAppearance.MouseDownBackColor = p.Border;
            }
        }

        public static void StyleToolButton(Button btn, ThemePalette p, bool active)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.UseVisualStyleBackColor = false;
            btn.Cursor = Cursors.Hand;
            if (active)
            {
                btn.BackColor = p.AccentSoftBack;
                btn.ForeColor = p.Accent;
                btn.FlatAppearance.BorderColor = p.Accent;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.MouseOverBackColor = p.AccentSoftBack;
                btn.FlatAppearance.MouseDownBackColor = p.Border;
            }
            else
            {
                btn.BackColor = Color.Transparent;
                btn.ForeColor = p.TextPrimary;
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.BorderColor = p.ChromeBack;
                btn.FlatAppearance.MouseOverBackColor = p.ButtonHover;
                btn.FlatAppearance.MouseDownBackColor = p.Border;
            }
        }

        /// <summary>
        /// 열린뷰어 라이트 브랜드 엠블럼을 지정 사각형에 선명하게 그립니다.
        /// </summary>
        public static void DrawAppLogo(Graphics g, Rectangle rect)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int sz = rect.Width;
            int r = System.Math.Max(3, sz / 5);
            using (GraphicsPath gp = CreateRoundedRect(rect, r))
            using (SolidBrush bg = new SolidBrush(Color.White))
            using (SolidBrush innerBg = new SolidBrush(Color.FromArgb(244, 247, 250)))
            using (SolidBrush bLeft = new SolidBrush(BrandBlue))
            using (SolidBrush bRight = new SolidBrush(BrandSky))
            using (SolidBrush sunBrush = new SolidBrush(BrandSky))
            using (Pen outerPen = new Pen(Color.FromArgb(196, 213, 229), System.Math.Max(1f, sz * 0.035f)))
            using (Pen framePen = new Pen(BrandNavy, System.Math.Max(1.1f, sz * 0.055f)))
            {
                g.FillPath(bg, gp);

                GraphicsState st = g.Save();
                g.SetClip(gp);
                int barH = System.Math.Max(2, (int)(sz * 0.11f));
                int half = sz / 2;
                g.FillRectangle(bLeft, rect.X, rect.Y, half, barH);
                g.FillRectangle(bRight, rect.X + half, rect.Y, sz - half, barH);
                g.Restore(st);

                g.DrawPath(outerPen, gp);

                float fx = rect.X + sz * 0.20f;
                float fy = rect.Y + sz * 0.27f;
                float fw = sz * 0.60f;
                float fh = sz * 0.53f;
                g.FillRectangle(innerBg, fx, fy, fw, fh);
                g.DrawRectangle(framePen, fx, fy, fw, fh);

                PointF[] m1 = new PointF[]
                {
                    new PointF(fx + fw * 0.06f, fy + fh * 0.92f),
                    new PointF(fx + fw * 0.37f, fy + fh * 0.42f),
                    new PointF(fx + fw * 0.64f, fy + fh * 0.92f)
                };
                PointF[] m2 = new PointF[]
                {
                    new PointF(fx + fw * 0.44f, fy + fh * 0.92f),
                    new PointF(fx + fw * 0.70f, fy + fh * 0.52f),
                    new PointF(fx + fw * 0.94f, fy + fh * 0.92f)
                };
                g.FillPolygon(bLeft, m1);
                g.FillPolygon(bRight, m2);

                float sunR = System.Math.Max(1.2f, sz * 0.072f);
                g.FillEllipse(sunBrush, fx + fw * 0.72f - sunR, fy + fh * 0.25f - sunR, sunR * 2f, sunR * 2f);
            }
        }

        public static GraphicsPath CreateRoundedRect(Rectangle rect, int radius)
        {
            GraphicsPath gp = new GraphicsPath();
            int d = radius * 2;
            gp.AddArc(rect.X, rect.Y, d, d, 180, 90);
            gp.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            gp.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            gp.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }
    }

    public enum GlyphKind
    {
        Open,
        Crop,
        Rotate,
        Resize,
        Undo,
        Save,
        Batch,
        Settings,
        Moon,
        Sun,
        Filmstrip,
        Info,
        Trash,
        Fit,
        Link,
        Check
    }

    /// <summary>
    /// 외부 이미지 리소스 없이 DPI에 맞춰 선명하게 그려지는 경량 16px 벡터 아이콘 생성기.
    /// </summary>
    public static class IconGlyphs
    {
        public static Bitmap CreateGlyph(GlyphKind kind, Color color, int size)
        {
            int sz = System.Math.Max(14, size);
            Bitmap bmp = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float s = sz / 16.0f;
                using (Pen pen = new Pen(color, System.Math.Max(1.4f, 1.55f * s)))
                using (SolidBrush brush = new SolidBrush(color))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;

                    switch (kind)
                    {
                        case GlyphKind.Open:
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(2f * s, 4.5f * s),
                                new PointF(6.2f * s, 4.5f * s),
                                new PointF(7.6f * s, 6.2f * s),
                                new PointF(14f * s, 6.2f * s),
                                new PointF(14f * s, 12.5f * s),
                                new PointF(2f * s, 12.5f * s),
                                new PointF(2f * s, 4.5f * s)
                            });
                            break;

                        case GlyphKind.Crop:
                            g.DrawLine(pen, 5f * s, 2.2f * s, 5f * s, 11f * s);
                            g.DrawLine(pen, 5f * s, 11f * s, 13.8f * s, 11f * s);
                            g.DrawLine(pen, 2.2f * s, 5f * s, 11f * s, 5f * s);
                            g.DrawLine(pen, 11f * s, 5f * s, 11f * s, 13.8f * s);
                            break;

                        case GlyphKind.Rotate:
                            g.DrawArc(pen, 3f * s, 3f * s, 10f * s, 10f * s, -65f, 290f);
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(10.5f * s, 2.2f * s),
                                new PointF(12.2f * s, 4.8f * s),
                                new PointF(9.2f * s, 5.4f * s)
                            });
                            break;

                        case GlyphKind.Resize:
                            g.DrawRectangle(pen, 2.5f * s, 3.5f * s, 11f * s, 9f * s);
                            g.DrawLine(pen, 6f * s, 10f * s, 10.5f * s, 5.8f * s);
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(8f * s, 5.8f * s),
                                new PointF(10.5f * s, 5.8f * s),
                                new PointF(10.5f * s, 8.2f * s)
                            });
                            break;

                        case GlyphKind.Undo:
                            g.DrawArc(pen, 4.5f * s, 5.5f * s, 8.5f * s, 7.5f * s, -90f, 180f);
                            g.DrawLine(pen, 8.8f * s, 5.5f * s, 3.2f * s, 5.5f * s);
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(5.5f * s, 3.2f * s),
                                new PointF(3.0f * s, 5.5f * s),
                                new PointF(5.5f * s, 7.8f * s)
                            });
                            break;

                        case GlyphKind.Save:
                            g.DrawRectangle(pen, 2.6f * s, 2.6f * s, 10.8f * s, 10.8f * s);
                            g.DrawRectangle(pen, 5f * s, 2.6f * s, 6f * s, 3.8f * s);
                            g.DrawRectangle(pen, 4.6f * s, 8.6f * s, 6.8f * s, 4.8f * s);
                            break;

                        case GlyphKind.Batch:
                            g.DrawRectangle(pen, 2.2f * s, 4.5f * s, 8.8f * s, 8.8f * s);
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(5f * s, 4.5f * s),
                                new PointF(5f * s, 2.4f * s),
                                new PointF(13.6f * s, 2.4f * s),
                                new PointF(13.6f * s, 10.8f * s),
                                new PointF(11f * s, 10.8f * s)
                            });
                            break;

                        case GlyphKind.Settings:
                            g.DrawEllipse(pen, 5.2f * s, 5.2f * s, 5.6f * s, 5.6f * s);
                            for (int i = 0; i < 6; i++)
                            {
                                double ang = i * System.Math.PI / 3.0;
                                float x1 = (float)(8.0 + System.Math.Cos(ang) * 4.2) * s;
                                float y1 = (float)(8.0 + System.Math.Sin(ang) * 4.2) * s;
                                float x2 = (float)(8.0 + System.Math.Cos(ang) * 6.0) * s;
                                float y2 = (float)(8.0 + System.Math.Sin(ang) * 6.0) * s;
                                g.DrawLine(pen, x1, y1, x2, y2);
                            }
                            break;

                        case GlyphKind.Moon:
                            g.DrawArc(pen, 3f * s, 2.8f * s, 10f * s, 10.4f * s, 45f, 240f);
                            g.DrawArc(pen, 6.2f * s, 2.8f * s, 7.6f * s, 8.8f * s, 105f, -155f);
                            break;

                        case GlyphKind.Sun:
                            g.DrawEllipse(pen, 5.2f * s, 5.2f * s, 5.6f * s, 5.6f * s);
                            for (int i = 0; i < 8; i++)
                            {
                                double ang = i * System.Math.PI / 4.0;
                                float x1 = (float)(8.0 + System.Math.Cos(ang) * 4.5) * s;
                                float y1 = (float)(8.0 + System.Math.Sin(ang) * 4.5) * s;
                                float x2 = (float)(8.0 + System.Math.Cos(ang) * 6.2) * s;
                                float y2 = (float)(8.0 + System.Math.Sin(ang) * 6.2) * s;
                                g.DrawLine(pen, x1, y1, x2, y2);
                            }
                            break;

                        case GlyphKind.Filmstrip:
                            g.DrawRectangle(pen, 2f * s, 3.5f * s, 12f * s, 9f * s);
                            g.DrawLine(pen, 6f * s, 3.5f * s, 6f * s, 12.5f * s);
                            g.DrawLine(pen, 10f * s, 3.5f * s, 10f * s, 12.5f * s);
                            break;

                        case GlyphKind.Info:
                            g.DrawEllipse(pen, 2.4f * s, 2.4f * s, 11.2f * s, 11.2f * s);
                            g.FillEllipse(brush, 7.1f * s, 4.7f * s, 1.8f * s, 1.8f * s);
                            g.DrawLine(pen, 8f * s, 7.6f * s, 8f * s, 11.4f * s);
                            break;

                        case GlyphKind.Trash:
                            g.DrawLine(pen, 2.8f * s, 4.5f * s, 13.2f * s, 4.5f * s);
                            g.DrawLine(pen, 6f * s, 2.8f * s, 10f * s, 2.8f * s);
                            g.DrawRectangle(pen, 4.2f * s, 4.5f * s, 7.6f * s, 8.8f * s);
                            g.DrawLine(pen, 6.8f * s, 7f * s, 6.8f * s, 11f * s);
                            g.DrawLine(pen, 9.2f * s, 7f * s, 9.2f * s, 11f * s);
                            break;

                        case GlyphKind.Fit:
                            g.DrawLines(pen, new PointF[] { new PointF(2.4f * s, 5.5f * s), new PointF(2.4f * s, 2.4f * s), new PointF(5.5f * s, 2.4f * s) });
                            g.DrawLines(pen, new PointF[] { new PointF(10.5f * s, 2.4f * s), new PointF(13.6f * s, 2.4f * s), new PointF(13.6f * s, 5.5f * s) });
                            g.DrawLines(pen, new PointF[] { new PointF(13.6f * s, 10.5f * s), new PointF(13.6f * s, 13.6f * s), new PointF(10.5f * s, 13.6f * s) });
                            g.DrawLines(pen, new PointF[] { new PointF(5.5f * s, 13.6f * s), new PointF(2.4f * s, 13.6f * s), new PointF(2.4f * s, 10.5f * s) });
                            break;

                        case GlyphKind.Link:
                            g.DrawArc(pen, 2.5f * s, 5f * s, 6.5f * s, 6f * s, 90f, 180f);
                            g.DrawArc(pen, 7f * s, 5f * s, 6.5f * s, 6f * s, -90f, 180f);
                            g.DrawLine(pen, 5.8f * s, 8f * s, 10.2f * s, 8f * s);
                            break;

                        case GlyphKind.Check:
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(3f * s, 8.2f * s),
                                new PointF(6.5f * s, 11.6f * s),
                                new PointF(13f * s, 4.6f * s)
                            });
                            break;
                    }
                }
            }
            return bmp;
        }
    }
}
