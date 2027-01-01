using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MedicalTextExpander {
    public enum FestivalTheme {
        NewYear = 0,
        ChineseNewYear = 1,
        Valentine = 2,
        Songkran = 3,
        Halloween = 4,
        LoyKrathong = 5,
        Christmas = 6,
        WardCheer = 7
    }

    // =========================================================================
    // Animated Seasonal Cartoon Login Banner (WinForms GDI+ Double-Buffered)
    // =========================================================================
    public class FestiveLoginBanner : Control {
        private struct Particle {
            public float X;
            public float Y;
            public float VX;
            public float VY;
            public float Size;
            public float Phase;
            public Color Color;
        }

        private struct Firework {
            public float X;
            public float Y;
            public float Age;
            public float Life;
            public float MaxRadius;
            public Color Color;
        }

        private readonly System.Windows.Forms.Timer animTimer;
        private readonly Random rng = new Random();
        private readonly List<Particle> particles = new List<Particle>();
        private readonly List<Firework> fireworks = new List<Firework>();

        private FestivalTheme currentTheme;
        private bool isPaused = false;
        private float elapsed = 0f;

        // Cached fonts (disposed cleanly on Dispose)
        private readonly Font fontAppTitle;
        private readonly Font fontGreeting;
        private readonly Font fontDigit;
        private readonly Font fontSmall;

        // Interactive corner hit-boxes (Pause/Play & Festival Preview Switcher)
        private Rectangle rectPauseBtn;
        private Rectangle rectThemeBtn;
        private bool hoverPause = false;
        private bool hoverTheme = false;
        private readonly ToolTip tip;

        public FestivalTheme CurrentTheme {
            get { return currentTheme; }
        }

        public FestiveLoginBanner() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            this.DoubleBuffered = true;
            this.Size = new Size(460, 130);
            this.Cursor = Cursors.Default;

            fontAppTitle = CreateSafeFont("Leelawadee UI", 11f, FontStyle.Bold);
            fontGreeting = CreateSafeFont("Leelawadee UI", 8.5f, FontStyle.Bold);
            fontDigit = CreateSafeFont("Segoe UI", 21f, FontStyle.Bold);
            fontSmall = CreateSafeFont("Segoe UI", 8.5f, FontStyle.Bold);

            tip = new ToolTip();
            tip.SetToolTip(this, "คลิก 🎨 มุมขวาเพื่อลองดูเทศกาลอื่น หรือ ⏸ เพื่อหยุด/เล่นแอนิเมชัน");

            currentTheme = DetectFestival(DateTime.Now);
            InitSceneEntities();

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 33; // ~30 FPS smooth animation
            animTimer.Tick += OnAnimTick;
            animTimer.Start();
        }

        private static Font CreateSafeFont(string family, float size, FontStyle style) {
            try { return new Font(family, size, style); } catch { return new Font("Segoe UI", size, style); }
        }

        public static FestivalTheme DetectFestival(DateTime now) {
            int m = now.Month;
            int d = now.Day;
            // New Year: Dec 27 - Jan 15
            if ((m == 12 && d >= 27) || (m == 1 && d <= 15)) return FestivalTheme.NewYear;
            // Chinese New Year window: Jan 16 - Feb 10
            if ((m == 1 && d >= 16) || (m == 2 && d <= 10)) return FestivalTheme.ChineseNewYear;
            // Valentine's Day: Feb 11 - Feb 18
            if (m == 2 && d >= 11 && d <= 18) return FestivalTheme.Valentine;
            // Songkran (Thai New Year): Apr 1 - Apr 20
            if (m == 4 && d >= 1 && d <= 20) return FestivalTheme.Songkran;
            // Halloween: Oct 20 - Nov 2
            if ((m == 10 && d >= 20) || (m == 11 && d <= 2)) return FestivalTheme.Halloween;
            // Loy Krathong: Nov 3 - Nov 30
            if (m == 11 && d >= 3) return FestivalTheme.LoyKrathong;
            // Christmas: Dec 1 - Dec 26
            if (m == 12 && d >= 1 && d <= 26) return FestivalTheme.Christmas;
            return FestivalTheme.WardCheer;
        }

        private static int GetNewYearDisplayYear(DateTime now) {
            return (now.Month == 12 && now.Day >= 27) ? (now.Year + 1) : now.Year;
        }

        private string GetFestivalGreeting() {
            DateTime now = DateTime.Now;
            int yearCE = GetNewYearDisplayYear(now);
            int yearBE = now.Year + 543;
            switch (currentTheme) {
                case FestivalTheme.NewYear:
                    return string.Format("🎉 สวัสดีปีใหม่ {0}! (Happy New Year {0})", yearCE);
                case FestivalTheme.ChineseNewYear:
                    return "🧧 ซินเจียยู่อี่ ซินนี้ฮวดไช้! (Happy Chinese New Year)";
                case FestivalTheme.Valentine:
                    return "💖 สุขสันต์วันวาเลนไทน์! ส่งต่อความห่วงใยให้ทุกเตียง";
                case FestivalTheme.Songkran:
                    return string.Format("💦 สุขสันต์วันสงกรานต์ {0}! ชุ่มฉ่ำใจปลอดภัยทั้งวอร์ด", yearBE);
                case FestivalTheme.Halloween:
                    return "🎃 Happy Halloween! วอร์ดนี้ไม่มีผี มีแต่พยาบาลใจดี";
                case FestivalTheme.LoyKrathong:
                    return "🏮 สุขสันต์วันลอยกระทง! ลอยความเหนื่อยล้าไปกับสายน้ำ";
                case FestivalTheme.Christmas:
                    return "🎄 Merry Christmas! ขอให้ทุกเวรราบรื่นและอบอุ่นใจ";
                default:
                    return "🏥 ระบบบันทึกผู้ป่วยรายเตียง — สู้ๆ นะครับทีมพยาบาล!";
            }
        }

        private void InitSceneEntities() {
            particles.Clear();
            fireworks.Clear();
            int w = Math.Max(460, this.Width);
            int h = Math.Max(130, this.Height);

            Color[] palette = GetParticlePalette();
            int count = (currentTheme == FestivalTheme.Christmas || currentTheme == FestivalTheme.Songkran) ? 26 : 18;
            for (int i = 0; i < count; i++) {
                Particle p = new Particle();
                p.X = (float)(rng.NextDouble() * w);
                p.Y = (float)(rng.NextDouble() * h);
                p.Size = 3f + (float)(rng.NextDouble() * 4.5f);
                p.Phase = (float)(rng.NextDouble() * Math.PI * 2);
                p.Color = palette[i % palette.Length];
                if (currentTheme == FestivalTheme.Valentine || currentTheme == FestivalTheme.LoyKrathong) {
                    p.VX = (float)((rng.NextDouble() - 0.5) * 14.0);
                    p.VY = -(14f + (float)(rng.NextDouble() * 18.0));
                } else {
                    p.VX = (float)((rng.NextDouble() - 0.5) * 18.0);
                    p.VY = 16f + (float)(rng.NextDouble() * 24.0);
                }
                particles.Add(p);
            }

            if (currentTheme == FestivalTheme.NewYear || currentTheme == FestivalTheme.ChineseNewYear) {
                for (int i = 0; i < 3; i++) {
                    fireworks.Add(CreateFirework(w, h, i * 0.75f));
                }
            }
        }

        private Firework CreateFirework(int w, int h, float initialAge) {
            Color[] fwColors = new Color[] {
                Color.FromArgb(253, 224, 71),
                Color.FromArgb(244, 114, 182),
                Color.FromArgb(56, 189, 248),
                Color.FromArgb(110, 231, 183),
                Color.FromArgb(251, 146, 60)
            };
            return new Firework {
                X = 65f + (float)(rng.NextDouble() * Math.Max(120, w - 140)),
                Y = 24f + (float)(rng.NextDouble() * Math.Max(30, h * 0.36f)),
                Age = initialAge,
                Life = 1.9f + (float)(rng.NextDouble() * 0.7f),
                MaxRadius = 20f + (float)(rng.NextDouble() * 14f),
                Color = fwColors[rng.Next(fwColors.Length)]
            };
        }

        private Color[] GetParticlePalette() {
            switch (currentTheme) {
                case FestivalTheme.NewYear:
                    return new Color[] { Color.FromArgb(253, 224, 71), Color.FromArgb(244, 114, 182), Color.FromArgb(56, 189, 248), Color.FromArgb(74, 222, 128), Color.FromArgb(251, 146, 60) };
                case FestivalTheme.ChineseNewYear:
                    return new Color[] { Color.FromArgb(253, 224, 71), Color.FromArgb(251, 191, 36), Color.FromArgb(254, 240, 138) };
                case FestivalTheme.Valentine:
                    return new Color[] { Color.FromArgb(251, 113, 133), Color.FromArgb(244, 114, 182), Color.FromArgb(253, 164, 175), Color.White };
                case FestivalTheme.Songkran:
                    return new Color[] { Color.FromArgb(186, 230, 253), Color.FromArgb(125, 211, 252), Color.White, Color.FromArgb(254, 240, 138) };
                case FestivalTheme.Halloween:
                    return new Color[] { Color.FromArgb(251, 146, 60), Color.FromArgb(253, 224, 71), Color.FromArgb(196, 181, 253) };
                case FestivalTheme.LoyKrathong:
                    return new Color[] { Color.FromArgb(253, 224, 71), Color.FromArgb(251, 146, 60), Color.FromArgb(254, 243, 199) };
                case FestivalTheme.Christmas:
                    return new Color[] { Color.White, Color.FromArgb(224, 242, 254), Color.FromArgb(254, 249, 195) };
                default:
                    return new Color[] { Color.FromArgb(153, 246, 228), Color.FromArgb(254, 240, 138), Color.White, Color.FromArgb(251, 207, 232) };
            }
        }

        private void OnAnimTick(object sender, EventArgs e) {
            if (!this.Visible || this.IsDisposed || isPaused) return;

            float dt = 0.033f;
            elapsed += dt;
            int w = Math.Max(100, this.Width);
            int h = Math.Max(80, this.Height);

            for (int i = 0; i < particles.Count; i++) {
                Particle p = particles[i];
                p.X += (p.VX + (float)Math.Sin(elapsed * 2.2f + p.Phase) * 10f) * dt;
                p.Y += p.VY * dt;
                if (p.VY > 0 && p.Y > h + 8) {
                    p.Y = -6f;
                    p.X = (float)(rng.NextDouble() * w);
                } else if (p.VY < 0 && p.Y < -10) {
                    p.Y = h + 6f;
                    p.X = (float)(rng.NextDouble() * w);
                }
                if (p.X < -10) p.X = w + 8;
                if (p.X > w + 10) p.X = -8;
                particles[i] = p;
            }

            for (int i = 0; i < fireworks.Count; i++) {
                Firework fw = fireworks[i];
                fw.Age += dt;
                if (fw.Age >= fw.Life) {
                    fw = CreateFirework(w, h, 0f);
                }
                fireworks[i] = fw;
            }

            this.Invalidate();
        }

        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            UpdateButtonRects();
        }

        private void UpdateButtonRects() {
            int w = this.Width;
            rectPauseBtn = new Rectangle(w - 32, 7, 24, 22);
            rectThemeBtn = new Rectangle(w - 60, 7, 24, 22);
        }

        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            UpdateButtonRects();
            bool hp = rectPauseBtn.Contains(e.Location);
            bool ht = rectThemeBtn.Contains(e.Location);
            if (hp != hoverPause || ht != hoverTheme) {
                hoverPause = hp;
                hoverTheme = ht;
                this.Cursor = (hp || ht) ? Cursors.Hand : Cursors.Default;
                this.Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e) {
            base.OnMouseLeave(e);
            if (hoverPause || hoverTheme) {
                hoverPause = false;
                hoverTheme = false;
                this.Cursor = Cursors.Default;
                this.Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e) {
            base.OnMouseClick(e);
            UpdateButtonRects();
            if (rectPauseBtn.Contains(e.Location)) {
                isPaused = !isPaused;
                this.Invalidate();
            } else if (rectThemeBtn.Contains(e.Location)) {
                int next = ((int)currentTheme + 1) % 8;
                currentTheme = (FestivalTheme)next;
                InitSceneEntities();
                this.Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int w = this.Width;
            int h = this.Height;
            if (w <= 0 || h <= 0) return;
            UpdateButtonRects();

            // 1. Seasonal Sky Background Gradient
            Color skyTop, skyBottom, groundColor;
            GetThemeColors(out skyTop, out skyBottom, out groundColor);
            using (var skyBrush = new LinearGradientBrush(new Rectangle(0, 0, w, h), skyTop, skyBottom, LinearGradientMode.Vertical)) {
                g.FillRectangle(skyBrush, 0, 0, w, h);
            }

            // 2. Ambient Sky Decor (Stars / Moon / Sun / Clouds / Lanterns)
            DrawSkyDecor(g, w, h);

            // 3. Soft Ground / River Strip at Bottom
            int groundY = h - 24;
            using (var hillPath = new GraphicsPath()) {
                hillPath.AddBezier(0, groundY + 4, w * 0.33f, groundY - 6, w * 0.67f, groundY + 8, w, groundY + 2);
                hillPath.AddLine(w, h, 0, h);
                hillPath.CloseFigure();
                using (var gBrush = new SolidBrush(groundColor)) {
                    g.FillPath(gBrush, hillPath);
                }
            }

            // 4. Fireworks (New Year / Chinese New Year)
            DrawFireworks(g);

            // 5. Festival Particles (Confetti / Snow / Hearts / Water / Sparkles)
            DrawParticles(g);

            // 6. Animated Cartoon Characters Running & Bouncing across the stage!
            DrawFestivalCharacters(g, w, groundY);

            // 7. Top App Title & Festive Greeting Ribbon
            DrawTopHeaderText(g, w);

            // 8. Corner Controls (Festival Preview Switcher & Pause/Play)
            DrawCornerButton(g, rectThemeBtn, "🎨", hoverTheme);
            DrawCornerButton(g, rectPauseBtn, isPaused ? "▶" : "⏸", hoverPause);
        }

        private void GetThemeColors(out Color top, out Color bottom, out Color ground) {
            switch (currentTheme) {
                case FestivalTheme.NewYear:
                    top = Color.FromArgb(15, 23, 62);
                    bottom = Color.FromArgb(15, 118, 110);
                    ground = Color.FromArgb(17, 94, 89);
                    break;
                case FestivalTheme.ChineseNewYear:
                    top = Color.FromArgb(127, 29, 29);
                    bottom = Color.FromArgb(185, 28, 28);
                    ground = Color.FromArgb(153, 27, 27);
                    break;
                case FestivalTheme.Valentine:
                    top = Color.FromArgb(190, 24, 93);
                    bottom = Color.FromArgb(244, 114, 182);
                    ground = Color.FromArgb(219, 39, 119);
                    break;
                case FestivalTheme.Songkran:
                    top = Color.FromArgb(2, 132, 199);
                    bottom = Color.FromArgb(20, 184, 166);
                    ground = Color.FromArgb(13, 148, 136);
                    break;
                case FestivalTheme.Halloween:
                    top = Color.FromArgb(46, 16, 101);
                    bottom = Color.FromArgb(109, 40, 217);
                    ground = Color.FromArgb(59, 7, 100);
                    break;
                case FestivalTheme.LoyKrathong:
                    top = Color.FromArgb(15, 23, 42);
                    bottom = Color.FromArgb(30, 58, 138);
                    ground = Color.FromArgb(14, 116, 144);
                    break;
                case FestivalTheme.Christmas:
                    top = Color.FromArgb(6, 78, 59);
                    bottom = Color.FromArgb(15, 118, 110);
                    ground = Color.FromArgb(241, 245, 249);
                    break;
                default:
                    top = Color.FromArgb(15, 118, 110);
                    bottom = Color.FromArgb(20, 184, 166);
                    ground = Color.FromArgb(13, 148, 136);
                    break;
            }
        }

        private void DrawSkyDecor(Graphics g, int w, int h) {
            if (currentTheme == FestivalTheme.NewYear || currentTheme == FestivalTheme.Halloween || currentTheme == FestivalTheme.LoyKrathong) {
                // Gentle twinkling stars
                for (int i = 0; i < 14; i++) {
                    float sx = (i * 37 + 19) % Math.Max(1, w - 20);
                    float sy = 14 + ((i * 23) % 48);
                    int alpha = 100 + (int)(120 * (0.5 + 0.5 * Math.Sin(elapsed * 2.1f + i * 1.3f)));
                    using (var sb = new SolidBrush(Color.FromArgb(alpha, 254, 249, 195))) {
                        g.FillEllipse(sb, sx, sy, 2.5f, 2.5f);
                    }
                }
                // Warm cartoon moon
                float mx = w - 98;
                float my = 18;
                using (var moonGlow = new SolidBrush(Color.FromArgb(45, 254, 240, 138))) {
                    g.FillEllipse(moonGlow, mx - 6, my - 6, 32, 32);
                }
                using (var moonBrush = new SolidBrush(Color.FromArgb(254, 240, 138))) {
                    g.FillEllipse(moonBrush, mx, my, 20, 20);
                }
            } else if (currentTheme == FestivalTheme.ChineseNewYear) {
                // Swinging red lanterns
                float[] lxs = new float[] { w * 0.68f, w * 0.80f };
                for (int i = 0; i < lxs.Length; i++) {
                    float sway = (float)Math.Sin(elapsed * 2.0f + i * 1.5f) * 4f;
                    float lx = lxs[i] + sway;
                    float ly = 32f + i * 5f;
                    using (var cordPen = new Pen(Color.FromArgb(253, 224, 71), 1.5f)) {
                        g.DrawLine(cordPen, lxs[i], 0, lx, ly);
                    }
                    using (var lb = new SolidBrush(Color.FromArgb(239, 68, 68)))
                    using (var lp = new Pen(Color.FromArgb(253, 224, 71), 1.5f)) {
                        g.FillEllipse(lb, lx - 10, ly, 20, 17);
                        g.DrawEllipse(lp, lx - 10, ly, 20, 17);
                        g.DrawLine(lp, lx, ly + 17, lx + sway * 0.5f, ly + 25);
                    }
                }
            } else {
                // Fluffy drifting daytime clouds
                for (int i = 0; i < 3; i++) {
                    float cx = ((i * 170f + elapsed * (10f + i * 3f)) % (w + 90)) - 45f;
                    float cy = 20f + (i % 2) * 18f;
                    using (var cb = new SolidBrush(Color.FromArgb(55, 255, 255, 255))) {
                        g.FillEllipse(cb, cx, cy, 34, 14);
                        g.FillEllipse(cb, cx + 12, cy - 6, 26, 16);
                        g.FillEllipse(cb, cx + 24, cy, 24, 13);
                    }
                }
            }
        }

        private void DrawFireworks(Graphics g) {
            foreach (Firework fw in fireworks) {
                float t = fw.Age / Math.Max(0.01f, fw.Life);
                if (t < 0 || t > 1f) continue;
                float r = fw.MaxRadius * (float)Math.Sin(t * Math.PI * 0.72);
                int alpha = Math.Max(0, Math.Min(230, (int)((1f - t) * 235)));
                int spokes = 10;
                using (var dotBrush = new SolidBrush(Color.FromArgb(alpha, fw.Color)))
                using (var linePen = new Pen(Color.FromArgb(alpha / 2, fw.Color), 1.3f)) {
                    for (int s = 0; s < spokes; s++) {
                        double ang = (Math.PI * 2.0 * s / spokes) + t * 0.25;
                        float dx = fw.X + (float)Math.Cos(ang) * r;
                        float dy = fw.Y + (float)Math.Sin(ang) * r + (t * t * 6f);
                        float ix = fw.X + (float)Math.Cos(ang) * (r * 0.45f);
                        float iy = fw.Y + (float)Math.Sin(ang) * (r * 0.45f);
                        g.DrawLine(linePen, ix, iy, dx, dy);
                        g.FillEllipse(dotBrush, dx - 2f, dy - 2f, 4f, 4f);
                    }
                }
            }
        }

        private void DrawParticles(Graphics g) {
            foreach (Particle p in particles) {
                using (var b = new SolidBrush(Color.FromArgb(200, p.Color))) {
                    if (currentTheme == FestivalTheme.Valentine) {
                        DrawMiniHeart(g, p.X, p.Y, p.Size * 1.15f, b);
                    } else if (currentTheme == FestivalTheme.NewYear) {
                        GraphicsState st = g.Save();
                        g.TranslateTransform(p.X, p.Y);
                        g.RotateTransform((elapsed * 95f + p.Phase * 57f) % 360f);
                        g.FillRectangle(b, -p.Size * 0.6f, -p.Size * 0.3f, p.Size * 1.2f, p.Size * 0.6f);
                        g.Restore(st);
                    } else if (currentTheme == FestivalTheme.LoyKrathong) {
                        // Soft floating sky lanterns
                        g.FillRectangle(b, p.X - 3.5f, p.Y - 4.5f, 7f, 9f);
                    } else {
                        g.FillEllipse(b, p.X, p.Y, p.Size, p.Size);
                    }
                }
            }
        }

        private void DrawFestivalCharacters(Graphics g, int w, int groundY) {
            // 1. Cute running & hopping Chibi Nurse mascot patrolling the festive track!
            float trackW = w + 120f;
            float nurseX = ((elapsed * 42f + 70f) % trackW) - 55f;
            float nurseBounce = Math.Abs((float)Math.Sin(elapsed * 7.2f)) * 9f;
            DrawChibiNurse(g, nurseX, groundY + 4f - nurseBounce, groundY + 4f, elapsed);

            // 2. Festival buddy / running cartoon year digits!
            if (currentTheme == FestivalTheme.NewYear || currentTheme == FestivalTheme.Songkran) {
                DateTime now = DateTime.Now;
                string yearText = (currentTheme == FestivalTheme.Songkran)
                    ? (now.Year + 543).ToString()
                    : GetNewYearDisplayYear(now).ToString(); // e.g., "2027", auto-rolls to "2028" from Dec 27 onward
                Color[] digitColors = (currentTheme == FestivalTheme.Songkran)
                    ? new Color[] { Color.FromArgb(253, 224, 71), Color.FromArgb(125, 211, 252), Color.FromArgb(251, 146, 60), Color.FromArgb(244, 114, 182) }
                    : new Color[] { Color.FromArgb(253, 224, 71), Color.FromArgb(56, 189, 248), Color.FromArgb(74, 222, 128), Color.FromArgb(244, 114, 182) };

                // Playful bouncing cartoon digits running right behind/ahead of the nurse!
                float paradeStart = ((elapsed * 42f + 165f) % trackW) - 70f;
                for (int i = 0; i < yearText.Length; i++) {
                    float dx = paradeStart + i * 31f;
                    // Wrap individual digit smoothly across banner edges
                    while (dx > w + 35f) dx -= trackW;
                    while (dx < -45f) dx += trackW;
                    float phase = elapsed * 8.0f - i * 0.75f;
                    float hop = Math.Abs((float)Math.Sin(phase)) * 11f;
                    float tilt = (float)Math.Sin(phase) * 8f;
                    DrawCartoonYearDigit(g, yearText[i].ToString(), dx, groundY + 2f - hop, groundY + 4f, digitColors[i % digitColors.Length], tilt, i == 0, phase);
                }
            } else if (currentTheme == FestivalTheme.Christmas) {
                float snowX = ((elapsed * 32f + 240f) % trackW) - 55f;
                float hop = Math.Abs((float)Math.Sin(elapsed * 5.8f)) * 7f;
                DrawCartoonSnowman(g, snowX, groundY + 4f - hop, groundY + 4f);
            } else if (currentTheme == FestivalTheme.Halloween) {
                float ghostX = ((elapsed * 38f + 230f) % trackW) - 55f;
                float floatY = (float)Math.Sin(elapsed * 4.5f) * 8f;
                DrawCuteGhost(g, ghostX, groundY - 8f + floatY);
            } else if (currentTheme == FestivalTheme.LoyKrathong) {
                for (int i = 0; i < 2; i++) {
                    float kx = ((elapsed * 22f + 160f + i * 180f) % trackW) - 40f;
                    float bob = (float)Math.Sin(elapsed * 3.5f + i * 2f) * 2.5f;
                    DrawKrathong(g, kx, groundY + 6f + bob);
                }
            } else if (currentTheme == FestivalTheme.Valentine) {
                float heartX = ((elapsed * 40f + 220f) % trackW) - 55f;
                float hop = Math.Abs((float)Math.Sin(elapsed * 6.5f)) * 10f;
                DrawCartoonHeartBuddy(g, heartX, groundY + 2f - hop, groundY + 4f);
            } else if (currentTheme == FestivalTheme.ChineseNewYear) {
                float envX = ((elapsed * 40f + 225f) % trackW) - 55f;
                float hop = Math.Abs((float)Math.Sin(elapsed * 6.8f)) * 10f;
                DrawRedEnvelopeBuddy(g, envX, groundY + 2f - hop, groundY + 4f);
            } else {
                // Normal ward day: cute smiling heart + floating medical sparkle buddy
                float buddyX = ((elapsed * 40f + 225f) % trackW) - 55f;
                float hop = Math.Abs((float)Math.Sin(elapsed * 6.5f)) * 9f;
                DrawCartoonHeartBuddy(g, buddyX, groundY + 2f - hop, groundY + 4f);
            }
        }

        private void DrawChibiNurse(Graphics g, float x, float y, float groundY, float t) {
            // Ground shadow
            float dist = Math.Max(0f, groundY - y);
            float shW = Math.Max(10f, 22f - dist * 0.6f);
            using (var shBrush = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) {
                g.FillEllipse(shBrush, x - shW * 0.5f, groundY - 2f, shW, 5f);
            }

            float legSwing = (float)Math.Sin(t * 14.4f) * 5f;
            // Cute running legs
            using (var legPen = new Pen(Color.FromArgb(51, 65, 85), 2.5f)) {
                legPen.StartCap = LineCap.Round;
                legPen.EndCap = LineCap.Round;
                g.DrawLine(legPen, x - 3.5f, y - 7f, x - 4.5f - legSwing, y);
                g.DrawLine(legPen, x + 3.5f, y - 7f, x + 4.5f + legSwing, y);
            }

            // White nurse dress body
            PointF[] dress = new PointF[] {
                new PointF(x - 6f, y - 19f),
                new PointF(x + 6f, y - 19f),
                new PointF(x + 10f, y - 6f),
                new PointF(x - 10f, y - 6f)
            };
            using (var dressBrush = new SolidBrush(Color.White))
            using (var outline = new Pen(Color.FromArgb(15, 118, 110), 1.4f)) {
                g.FillPolygon(dressBrush, dress);
                g.DrawPolygon(outline, dress);
            }

            // Cute waving arm holding festive prop
            float armWave = (float)Math.Sin(t * 10f) * 4f;
            using (var armPen = new Pen(Color.FromArgb(254, 215, 170), 2.8f)) {
                armPen.EndCap = LineCap.Round;
                g.DrawLine(armPen, x + 6f, y - 16f, x + 14f, y - 21f + armWave);
                g.DrawLine(armPen, x - 6f, y - 16f, x - 12f, y - 12f - armWave * 0.5f);
            }

            // Sparkler / star wand in hand
            float wandX = x + 16f;
            float wandY = y - 23f + armWave;
            using (var starBrush = new SolidBrush(Color.FromArgb(253, 224, 71))) {
                g.FillEllipse(starBrush, wandX - 3.5f, wandY - 3.5f, 7f, 7f);
            }

            // Head (chibi proportions)
            float headX = x;
            float headY = y - 28f;
            using (var hairBrush = new SolidBrush(Color.FromArgb(69, 39, 25))) {
                g.FillEllipse(hairBrush, headX - 11.5f, headY - 10.5f, 23f, 21f);
            }
            using (var faceBrush = new SolidBrush(Color.FromArgb(255, 228, 200)))
            using (var facePen = new Pen(Color.FromArgb(180, 120, 80), 1f)) {
                g.FillEllipse(faceBrush, headX - 9.5f, headY - 8.5f, 19f, 18f);
                g.DrawEllipse(facePen, headX - 9.5f, headY - 8.5f, 19f, 18f);
            }

            // Shiny cartoon eyes + rosy cheeks + smile
            using (var eyeBrush = new SolidBrush(Color.FromArgb(30, 41, 59)))
            using (var hiBrush = new SolidBrush(Color.White))
            using (var cheekBrush = new SolidBrush(Color.FromArgb(130, 244, 114, 182)))
            using (var smilePen = new Pen(Color.FromArgb(190, 24, 93), 1.3f)) {
                g.FillEllipse(eyeBrush, headX - 4.8f, headY - 1.5f, 3.2f, 3.6f);
                g.FillEllipse(eyeBrush, headX + 2.2f, headY - 1.5f, 3.2f, 3.6f);
                g.FillEllipse(hiBrush, headX - 4.0f, headY - 1.0f, 1.3f, 1.3f);
                g.FillEllipse(hiBrush, headX + 3.0f, headY - 1.0f, 1.3f, 1.3f);
                g.FillEllipse(cheekBrush, headX - 7.5f, headY + 2.2f, 3.8f, 2.2f);
                g.FillEllipse(cheekBrush, headX + 4.3f, headY + 2.2f, 3.8f, 2.2f);
                g.DrawArc(smilePen, headX - 2.6f, headY + 1.5f, 5.2f, 3.8f, 15, 150);
            }

            // Hat: Santa hat for Christmas, Nurse cap with red cross for all other festivals
            if (currentTheme == FestivalTheme.Christmas) {
                PointF[] hat = new PointF[] {
                    new PointF(headX - 9f, headY - 7f),
                    new PointF(headX + 9f, headY - 7f),
                    new PointF(headX + 2f, headY - 19f)
                };
                using (var redB = new SolidBrush(Color.FromArgb(220, 38, 38)))
                using (var whiteB = new SolidBrush(Color.White)) {
                    g.FillPolygon(redB, hat);
                    g.FillRectangle(whiteB, headX - 10f, headY - 9f, 20f, 4f);
                    g.FillEllipse(whiteB, headX, headY - 21f, 5.5f, 5.5f);
                }
            } else {
                PointF[] cap = new PointF[] {
                    new PointF(headX - 8.5f, headY - 7.5f),
                    new PointF(headX - 6f, headY - 15.5f),
                    new PointF(headX + 6f, headY - 15.5f),
                    new PointF(headX + 8.5f, headY - 7.5f)
                };
                using (var capB = new SolidBrush(Color.White))
                using (var capP = new Pen(Color.FromArgb(148, 163, 184), 1f))
                using (var crossP = new Pen(Color.FromArgb(220, 38, 38), 2f)) {
                    g.FillPolygon(capB, cap);
                    g.DrawPolygon(capP, cap);
                    g.DrawLine(crossP, headX, headY - 14f, headX, headY - 9f);
                    g.DrawLine(crossP, headX - 2.5f, headY - 11.5f, headX + 2.5f, headY - 11.5f);
                }
            }
        }

        private void DrawCartoonYearDigit(Graphics g, string digit, float x, float y, float groundY, Color fillColor, float tiltDeg, bool hasPartyHat, float phase) {
            // Ground shadow
            float dist = Math.Max(0f, groundY - y);
            float shW = Math.Max(10f, 22f - dist * 0.65f);
            using (var shBrush = new SolidBrush(Color.FromArgb(55, 0, 0, 0))) {
                g.FillEllipse(shBrush, x - shW * 0.5f, groundY - 2f, shW, 5f);
            }

            GraphicsState st = g.Save();
            g.TranslateTransform(x, y - 16f);
            g.RotateTransform(tiltDeg);

            // Little running cartoon feet below the digit
            float kick = (float)Math.Sin(phase * 1.6f) * 4.5f;
            using (var footPen = new Pen(Color.White, 2.3f)) {
                footPen.EndCap = LineCap.Round;
                g.DrawLine(footPen, -4f, 11f, -6f - kick, 17f);
                g.DrawLine(footPen, 4f, 11f, 6f + kick, 17f);
            }

            // Rounded pill badge behind digit with dark outline so it pops vividly like a sticker character
            using (var pillBrush = new SolidBrush(fillColor))
            using (var pillOutline = new Pen(Color.White, 2f)) {
                g.FillEllipse(pillBrush, -13.5f, -14.5f, 27f, 28f);
                g.DrawEllipse(pillOutline, -13.5f, -14.5f, 27f, 28f);
            }

            // Crisp bold digit centered inside
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var shadowB = new SolidBrush(Color.FromArgb(110, 15, 23, 42)))
            using (var textB = new SolidBrush(Color.FromArgb(15, 23, 42))) {
                g.DrawString(digit, fontDigit, shadowB, new PointF(1f, 1f), sf);
                g.DrawString(digit, fontDigit, textB, new PointF(0f, 0f), sf);
            }

            // Tiny cute cartoon eyes peeking on top of the digit badge
            using (var wB = new SolidBrush(Color.White))
            using (var pB = new SolidBrush(Color.FromArgb(15, 23, 42))) {
                g.FillEllipse(wB, -7f, -17.5f, 6f, 6f);
                g.FillEllipse(wB, 1f, -17.5f, 6f, 6f);
                g.FillEllipse(pB, -5f, -15.5f, 2.8f, 2.8f);
                g.FillEllipse(pB, 3f, -15.5f, 2.8f, 2.8f);
            }

            // Cute party hat on first digit
            if (hasPartyHat) {
                PointF[] hat = new PointF[] {
                    new PointF(-6f, -17f),
                    new PointF(6f, -17f),
                    new PointF(-1f, -29f)
                };
                using (var hatB = new SolidBrush(Color.FromArgb(239, 68, 68)))
                using (var pomB = new SolidBrush(Color.FromArgb(253, 224, 71))) {
                    g.FillPolygon(hatB, hat);
                    g.FillEllipse(pomB, -3.5f, -31.5f, 5f, 5f);
                }
            }

            g.Restore(st);
        }

        private void DrawCartoonSnowman(Graphics g, float x, float y, float groundY) {
            using (var sh = new SolidBrush(Color.FromArgb(45, 0, 0, 0))) g.FillEllipse(sh, x - 11f, groundY - 2f, 22f, 5f);
            using (var wB = new SolidBrush(Color.White))
            using (var oP = new Pen(Color.FromArgb(148, 163, 184), 1.2f))
            using (var scarfB = new SolidBrush(Color.FromArgb(220, 38, 38)))
            using (var eyeB = new SolidBrush(Color.FromArgb(15, 23, 42)))
            using (var noseB = new SolidBrush(Color.FromArgb(249, 115, 22))) {
                g.FillEllipse(wB, x - 10f, y - 18f, 20f, 18f);
                g.DrawEllipse(oP, x - 10f, y - 18f, 20f, 18f);
                g.FillEllipse(wB, x - 7.5f, y - 31f, 15f, 15f);
                g.DrawEllipse(oP, x - 7.5f, y - 31f, 15f, 15f);
                g.FillRectangle(scarfB, x - 7.5f, y - 19f, 15f, 3.5f);
                g.FillEllipse(eyeB, x - 3.5f, y - 26f, 2.5f, 2.5f);
                g.FillEllipse(eyeB, x + 1.5f, y - 26f, 2.5f, 2.5f);
                g.FillPolygon(noseB, new PointF[] { new PointF(x, y - 23f), new PointF(x + 6f, y - 22f), new PointF(x, y - 20.5f) });
            }
        }

        private void DrawCuteGhost(Graphics g, float x, float y) {
            using (var wB = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            using (var eB = new SolidBrush(Color.FromArgb(30, 41, 59)))
            using (var cB = new SolidBrush(Color.FromArgb(140, 244, 114, 182))) {
                g.FillEllipse(wB, x - 11f, y - 22f, 22f, 22f);
                g.FillRectangle(wB, x - 11f, y - 11f, 22f, 11f);
                g.FillEllipse(wB, x - 11f, y - 3f, 8f, 6f);
                g.FillEllipse(wB, x - 4f, y - 3f, 8f, 6f);
                g.FillEllipse(wB, x + 3f, y - 3f, 8f, 6f);
                g.FillEllipse(eB, x - 5f, y - 13f, 3f, 3.5f);
                g.FillEllipse(eB, x + 2f, y - 13f, 3f, 3.5f);
                g.FillEllipse(cB, x - 8f, y - 9f, 3.5f, 2f);
                g.FillEllipse(cB, x + 4.5f, y - 9f, 3.5f, 2f);
            }
        }

        private void DrawKrathong(Graphics g, float x, float y) {
            using (var leafB = new SolidBrush(Color.FromArgb(22, 163, 74)))
            using (var flowerB = new SolidBrush(Color.FromArgb(244, 114, 182)))
            using (var flameB = new SolidBrush(Color.FromArgb(253, 224, 71)))
            using (var glowB = new SolidBrush(Color.FromArgb(70, 253, 224, 71))) {
                g.FillEllipse(glowB, x - 10f, y - 22f, 20f, 16f);
                g.FillEllipse(leafB, x - 14f, y - 8f, 28f, 10f);
                g.FillEllipse(flowerB, x - 9f, y - 11f, 6f, 6f);
                g.FillEllipse(flowerB, x + 3f, y - 11f, 6f, 6f);
                g.FillEllipse(flameB, x - 2.5f, y - 18f, 5f, 8f);
            }
        }

        private void DrawCartoonHeartBuddy(Graphics g, float x, float y, float groundY) {
            using (var sh = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) g.FillEllipse(sh, x - 9f, groundY - 2f, 18f, 4.5f);
            using (var hB = new SolidBrush(Color.FromArgb(244, 63, 94)))
            using (var eB = new SolidBrush(Color.White)) {
                DrawMiniHeart(g, x, y - 15f, 14f, hB);
                g.FillEllipse(eB, x - 4.5f, y - 17f, 2.8f, 2.8f);
                g.FillEllipse(eB, x + 1.8f, y - 17f, 2.8f, 2.8f);
            }
        }

        private void DrawRedEnvelopeBuddy(Graphics g, float x, float y, float groundY) {
            using (var sh = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) g.FillEllipse(sh, x - 9f, groundY - 2f, 18f, 4.5f);
            using (var rB = new SolidBrush(Color.FromArgb(220, 38, 38)))
            using (var gP = new Pen(Color.FromArgb(253, 224, 71), 1.6f))
            using (var gB = new SolidBrush(Color.FromArgb(253, 224, 71))) {
                g.FillRectangle(rB, x - 9f, y - 24f, 18f, 22f);
                g.DrawRectangle(gP, x - 9f, y - 24f, 18f, 22f);
                g.FillEllipse(gB, x - 4f, y - 17f, 8f, 8f);
            }
        }

        private static void DrawMiniHeart(Graphics g, float cx, float cy, float size, Brush b) {
            float r = size * 0.5f;
            using (var path = new GraphicsPath()) {
                path.AddBezier(cx, cy + r * 0.8f, cx - r * 1.4f, cy - r * 0.1f, cx - r * 0.7f, cy - r * 1.15f, cx, cy - r * 0.35f);
                path.AddBezier(cx, cy - r * 0.35f, cx + r * 0.7f, cy - r * 1.15f, cx + r * 1.4f, cy - r * 0.1f, cx, cy + r * 0.8f);
                path.CloseFigure();
                g.FillPath(b, path);
            }
        }

        private void DrawTopHeaderText(Graphics g, int w) {
            string title = "🏥 Medical & Nursing Text Expander";
            string sub = GetFestivalGreeting();

            // Subtle dark scrim behind title for crisp legibility on every festival theme
            using (var scrim = new LinearGradientBrush(new Rectangle(0, 0, w, 54), Color.FromArgb(145, 15, 23, 42), Color.FromArgb(0, 15, 23, 42), LinearGradientMode.Vertical)) {
                g.FillRectangle(scrim, 0, 0, w, 54);
            }

            using (var shB = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
            using (var wB = new SolidBrush(Color.White))
            using (var subB = new SolidBrush(Color.FromArgb(254, 249, 195))) {
                g.DrawString(title, fontAppTitle, shB, 15f, 9f);
                g.DrawString(title, fontAppTitle, wB, 14f, 8f);
                g.DrawString(sub, fontGreeting, shB, 16f, 32f);
                g.DrawString(sub, fontGreeting, subB, 15f, 31f);
            }
        }

        private void DrawCornerButton(Graphics g, Rectangle rect, string label, bool hovered) {
            using (var bg = new SolidBrush(Color.FromArgb(hovered ? 175 : 105, 15, 23, 42)))
            using (var bd = new Pen(Color.FromArgb(160, 255, 255, 255), 1f))
            using (var fg = new SolidBrush(Color.White))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(bd, rect);
                g.DrawString(label, fontSmall, fg, rect, sf);
            }
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                try { animTimer.Stop(); animTimer.Dispose(); } catch {}
                try { tip.Dispose(); } catch {}
                try { fontAppTitle.Dispose(); } catch {}
                try { fontGreeting.Dispose(); } catch {}
                try { fontDigit.Dispose(); } catch {}
                try { fontSmall.Dispose(); } catch {}
            }
            base.Dispose(disposing);
        }
    }
}
