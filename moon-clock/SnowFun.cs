// More life on the snowy desktop: two rival camps with catapults, a big Yeti who climbs up from behind the taskbar,
// gingerbread paratroopers, a frost dragon, a campfire truce at night, snowballs you throw while holding a key
// (the snowmen build forts and duck), and a giant snowball rolled along the taskbar.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        // ---------------- options (set from Settings)
        public string ArtStyle = "cute", RoarMode = "real";
        public bool Camps = true, Ginger = true, Campfire = true, Forts = true, RollBall = true;
        public bool Aiming, NightTime, IsPrimary = true;
        public double NudgeUntil = -1;                       // windows are being shaken by a roar: small moves don't knock their snow off
        public readonly List<IntPtr> RoarHwnds = new List<IntPtr>();
        public double DragonT0 = -1, DragonDur = 8000; public PointF DragonFrom, DragonTo;   // the dragon's path, in desktop coordinates
        public double TruceOffUntil = -1; double nowT; bool forcedYeti;
        bool NightCamp { get { return Campfire && NightTime && nowT > TruceOffUntil; } }   // a summon wakes everyone for 10 minutes

        // ---------------- art
        readonly Dictionary<string, Bitmap> funArt = new Dictionary<string, Bitmap>();
        Bitmap Fun(string name)
        {
            string style = ArtStyle == "pixel" ? "pixel" : VehicleStyle == "silhouette" ? "soft" : "cute", key = "fun-" + name + "-" + style;
            Bitmap b;
            if (!funArt.TryGetValue(key, out b))
            {
                string file = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "snow"), key + ".png");
                if (!File.Exists(file)) file = Path.Combine("snow", key + ".png");
                try { using (Image src = Image.FromFile(file)) b = new Bitmap(src); } catch { b = null; }
                funArt[key] = b;
            }
            return b;
        }
        Bitmap TinySprite(string frame, Tiny m)
        {
            if (m.Team == 1) return Fun(frame == "tiny-throw" ? "tpen-throw" : "tpen");   // the rival camp is penguins
            bool blue = m.Team == 2 && (frame == "tiny-3" || frame == "tiny-throw" || ArtStyle == "pixel");   // marchers wear blue scarves
            if (ArtStyle == "pixel") return Fun(frame + (blue ? "-blue" : ""));
            return Art(frame + (blue ? "-blue" : ""));
        }
        // sprites are scaled once and the scaled copy reused, instead of resampling the big source image every frame
        readonly Dictionary<long, Bitmap> scaledCache = new Dictionary<long, Bitmap>();
        readonly Dictionary<Bitmap, int> spriteIds = new Dictionary<Bitmap, int>();
        Bitmap Scaled(Bitmap sp, float scale, bool flip)
        {
            int id; if (!spriteIds.TryGetValue(sp, out id)) { id = spriteIds.Count + 1; spriteIds[sp] = id; }
            int w = Math.Max(1, (int)Math.Round(sp.Width * scale)), h = Math.Max(1, (int)Math.Round(sp.Height * scale));
            long key = ((long)id << 40) | ((long)w << 20) | ((long)h << 1) | (flip ? 1L : 0L);
            Bitmap b;
            if (!scaledCache.TryGetValue(key, out b))
            {
                if (scaledCache.Count > 300) { foreach (Bitmap old in scaledCache.Values) old.Dispose(); scaledCache.Clear(); }
                b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics sg = Graphics.FromImage(b))
                {
                    sg.InterpolationMode = ArtStyle == "pixel" ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                    sg.PixelOffsetMode = PixelOffsetMode.Half;
                    if (flip) { sg.TranslateTransform(w, 0); sg.ScaleTransform(-1, 1); }
                    sg.DrawImage(sp, new Rectangle(0, 0, w, h));
                }
                scaledCache[key] = b;
            }
            return b;
        }
        void DrawSprite(Graphics g, Bitmap sp, float x, float feetY, float scale, bool flip, float angle)
        {
            if (sp == null) return;
            Bitmap b = Scaled(sp, scale, flip);
            if (Math.Abs(angle) < 0.5f) { g.DrawImageUnscaled(b, (int)Math.Round(x - b.Width / 2f), (int)Math.Round(feetY - b.Height)); return; }
            GraphicsState st = g.Save();
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.TranslateTransform(x, feetY); g.RotateTransform(angle);
            g.DrawImage(b, -b.Width / 2f, -b.Height, b.Width, b.Height);
            g.Restore(st);
        }
        // pixel art is stored at different sizes; these keep each thing about the same size on screen in both styles
        float ArtScale(string name, float cuteScale)
        {
            if (ArtStyle != "pixel") return cuteScale;
            return cuteScale * (name == "bigyeti" ? 200f / 228f : name.StartsWith("tiny") ? 140f / 80f : 1.6f);
        }

        // ---------------- state
        class Catapult { public IntPtr H; public float RX; public int Team; public double Born, NextFire, FireStart = -1e9; }
        readonly List<Catapult> catapults = new List<Catapult>();
        class GingerMan { public IntPtr H; public float X, Y, RX, Dir = 1, Wobble; public int State, Hp = 3; public double Born, NextThrow; }
        readonly List<GingerMan> gingers = new List<GingerMan>(); double nextGinger = -1;
        readonly List<float[]> mists = new List<float[]>();     // x, y, size, age
        readonly List<float[]> sparks2 = new List<float[]>();   // campfire sparks: x, y, vy, age
        float[] toast = new float[8]; double[] toastWait = new double[8];
        class Roller { public float X, R, Dir, GrowTo; public int Phase; public bool BuildIt; public double PhaseAt; public Built Made; }
        Roller roller; double nextRoll = -1;
        double aimSeen = -1e9; bool wasAimDown;
        IntPtr[] campWins = new IntPtr[0];

        float CatScale { get { return TinyScale * 1.1f; } }
        float BigYetiScale { get { return (0.65f + 0.7f * CharSize) * ui; } }
        static PointF Lerp(PointF a, PointF b, float k) { return new PointF(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k); }

        // ---------------- every step
        void StepFun(double t, float dt, float mx, float my, bool inside, bool down)
        {
            bool click = down && !wasAimDown && inside; wasAimDown = down;
            if (Aiming) aimSeen = t;
            // you, throwing: hold the key and click
            if (Aiming && click)
            {
                Ball b = new Ball(); b.Kind = 3; b.X = mx; b.Y = H + 40 * ui; b.TX = mx; b.TY = my; b.T = 0.55f; b.R = 12 * ui; balls.Add(b);
                if (Sounds != null) Sounds.Crunch();
            }
            StepCamps(t, dt);
            StepGingers(t, dt);
            StepDragon(t, dt);
            StepRoller(t, dt);
            for (int i = mists.Count - 1; i >= 0; i--) { mists[i][3] += dt; mists[i][2] += 6 * ui * dt; if (mists[i][3] > 3) mists.RemoveAt(i); }
            if (NightCamp)
            {
                for (int i = 0; i < toast.Length; i++)   // marshmallows go golden, get eaten, and a new one goes on the stick
                {
                    if (t < toastWait[i]) continue;
                    toast[i] += dt / (18 + i * 2.5f);
                    if (toast[i] >= 1) { toast[i] = 0; toastWait[i] = t + 1500 + rng.NextDouble() * 3000; }
                }
                if (rng.NextDouble() < dt * 6) sparks2.Add(new float[] { (float)(rng.NextDouble() - 0.5) * 10 * ui, 0, -(30 + (float)rng.NextDouble() * 40) * ui, 0 });
            }
            for (int i = sparks2.Count - 1; i >= 0; i--) { sparks2[i][3] += dt; sparks2[i][1] += sparks2[i][2] * dt; sparks2[i][0] += (float)Math.Sin(sparks2[i][3] * 6 + i) * 6 * ui * dt; if (sparks2[i][3] > 1.6f) sparks2.RemoveAt(i); }
        }

        // a tiny snowman's own choices that the newer goings-on override; true = it's busy and the usual stroll is skipped
        bool FunOverride(Tiny m, SnowWindow w, double t, float dt)
        {
            if (NightCamp) return true;   // everyone's at the campfire
            // forts: when you start taking aim, they build one, and duck behind it
            bool recentAim = Forts && t - aimSeen < 60000;
            if (recentAim && m.Fort < 1) { m.Fort = Math.Min(1, m.Fort + dt / 2); if (m.FortHp <= 0) m.FortHp = 3; }
            if (!recentAim && m.Fort > 0) m.Fort = Math.Max(0, m.Fort - dt / 10);
            if (Forts && m.Fort > 0.6f && Aiming)
            {
                PointF f = TinyFeet(m, w); float hgt = 140 * TinyScale;
                bool near = false;
                if (lastMx >= 0 && Math.Abs(lastMx - f.X) < 100 * ui && Math.Abs(lastMouseY - (f.Y - hgt / 2)) < 100 * ui) near = rng.NextDouble() < 0.6;
                foreach (Ball b in balls) if (b.Kind == 3 && b.Age > b.T - 0.35f && Math.Abs(b.TX - f.X) < 60 * ui && Math.Abs(b.TY - f.Y) < 80 * ui) near = true;
                if (near && t > m.DuckUntil) m.DuckUntil = t + 1200;
            }
            if (t < m.DuckUntil) return true;
            // the Yeti is on the rampage: everyone pelts him
            if (yeti != null && yeti.State == 2 && t > m.NextAct)
            {
                m.State = 2; m.Target = yeti; m.ThrowAt = t + 350; m.NextAct = t + 900 + rng.NextDouble() * 900;
                PointF yp = YetiFeet(); m.Dir = yp.X < w.Rect.Left + m.RX ? -1 : 1; return true;
            }
            // a gingerbread man nearby: duel him
            foreach (GingerMan gm in gingers)
                if (gm.State == 1 && gm.H == m.H && Math.Abs(gm.RX - m.RX) < 130 * ui && t > m.NextAct)
                { m.State = 2; m.Target = gm; m.ThrowAt = t + 400; m.NextAct = t + 1400 + rng.NextDouble() * 900; m.Dir = gm.RX < m.RX ? -1 : 1; return true; }
            return false;
        }

        // aim a snowball from a tiny snowman at anything: another snowman, the Yeti, or a gingerbread man
        PointF TargetPoint(object target, out bool ok)
        {
            ok = false;
            PointF sp0; if (FunPoint(target, out sp0)) { ok = true; return sp0; }
            Tiny tm = target as Tiny;
            if (tm != null) { if (!tinies.Contains(tm)) return PointF.Empty; int ti; SnowWindow tw = WinOf(tm.H, out ti); if (tw == null) return PointF.Empty; PointF f = TinyFeet(tm, tw); ok = true; return new PointF(f.X, f.Y - 140 * TinyScale * 0.45f); }
            YetiState ys = target as YetiState;
            if (ys != null && ys == yeti) { PointF f = YetiFeet(); ok = true; return new PointF(f.X, f.Y - 120 * BigYetiScale); }
            GingerMan gm = target as GingerMan;
            if (gm != null && gingers.Contains(gm)) { PointF f = GingerFeet(gm); ok = true; return new PointF(f.X, f.Y - 30 * TinyScale * 2); }
            return PointF.Empty;
        }
        void Snd(string n) { if (Sounds != null) Sounds.Battle(n); }   // a battle sound (if they're switched on)
        void LaunchFrom(float sx, float sy, object target, object source, float r, float speedDiv)
        {
            Snd(source is GroundCat ? "b-thunk" : "b-throw");
            bool ok; PointF tp = TargetPoint(target, out ok); if (!ok) return;
            float g = 520 * ui, T = Math.Max(0.6f, Math.Min(1.6f, (float)Math.Sqrt((tp.X - sx) * (tp.X - sx) + (tp.Y - sy) * (tp.Y - sy)) / (speedDiv * ui)));
            Ball ball = new Ball(); ball.X = sx; ball.Y = sy; ball.R = r; ball.VX = (tp.X - sx) / T; ball.VY = (tp.Y - sy - 0.5f * g * T * T) / T; ball.Small = true; ball.Target = target; ball.Source = source; balls.Add(ball);
        }

        // true = the ball has done its job and should be removed
        bool StepFunBall(Ball b, float dt)
        {
            if (b.Kind != 3 && b.Kind != 5 && b.Kind != 7 && HitsIcon(b)) return true;   // desktop icons are solid: snowballs splat against them
            if (b.Kind == 4) { b.Age += dt; return CannonBallHit(b); }
            if (b.Kind == 5) { b.Age += dt; return MortarLanded(b); }
            if (b.Kind == 7) { b.Age += dt; return AimedLanded(b); }
            b.Age += dt;
            if (b.Kind == 3)   // your snowball: it flies "into" the screen and lands where you clicked
            {
                float k = Math.Min(1, b.Age / b.T);
                b.X = b.TX; b.Y = (H + 40 * ui) + (b.TY - (H + 40 * ui)) * k - (float)Math.Sin(Math.PI * k) * 140 * ui; b.R = (12 - 8 * k) * ui;
                if (k < 1) return false;
                PlayerImpact(b.TX, b.TY); return true;
            }
            if (!b.Small) return false;
            // a hit on whatever it was thrown at
            Tiny tm = b.Target as Tiny; GingerMan gm = b.Target as GingerMan; YetiState ys = b.Target as YetiState;
            bool ok; PointF tp = TargetPoint(b.Target, out ok); if (!ok) return false;
            float reach = ys != null ? 60 * BigYetiScale : tm != null || b.Target is Soldier ? 140 * TinyScale * 0.3f : 22 * ui;
            if (Math.Abs(b.X - tp.X) < reach && Math.Abs(b.Y - tp.Y) < reach * 1.6f)
            {
                Burst(b.X, b.Y, 4 * ui, b.VX * 0.1f);
                if (tm != null)
                {
                    if (Forts && t_now < tm.DuckUntil && tm.Fort > 0.6f) { tm.FortHp--; if (tm.FortHp <= 0) tm.Fort = 0; return true; }   // it hit the fort
                    tm.Wobble = 1;
                    if (b.Source is GingerMan || b.Source is Catapult) { tm.Hp--; if (tm.Hp <= 0) PoofTiny(tm); }
                }
                else if (gm != null) { gm.Wobble = 1; gm.Hp--; if (gm.Hp <= 0) Crumble(gm); }
                else if (ys != null) { ys.Hits++; ys.Flinch = 1; }
                else if (b.Target is Soldier) SoldierHit((Soldier)b.Target, b);
                else if (b.Target is Cannon) CannonDamaged((Cannon)b.Target, 1);
                else if (b.Target is GroundCat) CatDamaged((GroundCat)b.Target, 1);
                else if (b.Target is Boss) BossHit(1);
                return true;
            }
            return false;
        }
        double t_now;

        void PoofTiny(Tiny m)
        {
            int i; SnowWindow w = WinOf(m.H, out i);
            if (w != null) { PointF f = TinyFeet(m, w); Burst(f.X, f.Y - 12 * ui, 9 * ui, 0); Burst(f.X, f.Y - 5 * ui, 7 * ui, 0); }
            tinies.Remove(m);
        }
        void Crumble(GingerMan gm)
        {
            PointF f = GingerFeet(gm);
            for (int k = 0; k < 14; k++) { Chunk ch = new Chunk(); ch.X = f.X; ch.Y = f.Y - 10 * ui; double a = rng.NextDouble() * 6.28; ch.VX = (float)Math.Cos(a) * 90 * ui; ch.VY = (float)Math.Sin(a) * 90 * ui - 60 * ui; ch.S = 2 * ui; ch.Life = 1; ch.Brown = true; chunks.Add(ch); }
            gingers.Remove(gm);
        }
        void PlayerImpact(float x, float y)
        {
            Burst(x, y, 7 * ui, 0);
            foreach (Tiny m in tinies.ToArray())
            {
                int i; SnowWindow w = WinOf(m.H, out i); if (w == null || m.State == 0) continue;
                PointF f = TinyFeet(m, w); float hgt = 140 * TinyScale;
                if (Math.Abs(x - f.X) > hgt * 0.45f || y < f.Y - hgt * 1.1f || y > f.Y + 6 * ui) continue;
                if (Forts && t_now < m.DuckUntil && m.Fort > 0.6f) { m.FortHp--; if (m.FortHp <= 0) m.Fort = 0; return; }
                PoofTiny(m); return;
            }
            foreach (GingerMan gm in gingers.ToArray()) { PointF f = GingerFeet(gm); if (Math.Abs(x - f.X) < 18 * ui && y > f.Y - 50 * ui && y < f.Y + 6 * ui) { gm.Hp -= 2; gm.Wobble = 1; if (gm.Hp <= 0) Crumble(gm); return; } }
            if (yeti != null && yeti.State == 2) { PointF f = YetiFeet(); if (Math.Abs(x - f.X) < 70 * BigYetiScale && y > f.Y - 200 * BigYetiScale && y < f.Y) { yeti.Hits += 2; yeti.Flinch = 1; return; } }
            for (int k = 0; k < wins.Count; k++)
            {
                Rectangle r = wins[k].Rect;
                if (x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom) { Splat sp = new Splat(); sp.H = wins[k].Hwnd; sp.RX = x - r.Left; sp.RY = y - r.Top; sp.R = 7 * ui; sp.Seed = rng.Next(); splats.Add(sp); return; }
            }
        }

        // ---------------- two rival camps, with catapults
        void StepCamps(double t, float dt)
        {
            // the two windows with the most snowmen become the camps: red scarves and blue scarves
            Dictionary<IntPtr, int> count = new Dictionary<IntPtr, int>();
            foreach (Tiny m in tinies) if (m.State != 0) { int c; count.TryGetValue(m.H, out c); count[m.H] = c + 1; }
            List<IntPtr> ws = new List<IntPtr>(count.Keys); ws.Sort(delegate (IntPtr a, IntPtr b) { return count[b].CompareTo(count[a]); });
            campWins = ws.Count >= 2 ? new IntPtr[] { ws[0], ws[1] } : new IntPtr[0];
            foreach (Tiny m in tinies) m.Team = campWins.Length == 2 && m.H == campWins[1] ? 1 : 0;
            catapults.RemoveAll(delegate (Catapult c) { return !Camps || Array.IndexOf(campWins, c.H) < 0 || !caps.ContainsKey(c.H); });
            if (!Camps || NightCamp || campWins.Length < 2) return;
            for (int team = 0; team < 2; team++)
            {
                IntPtr h = campWins[team];
                Catapult cat = catapults.Find(delegate (Catapult c) { return c.H == h; });
                if (cat == null)
                {
                    int idx; SnowWindow w = WinOf(h, out idx); if (w == null) continue;
                    float rx = w.Rect.Width * (team == 0 ? 0.8f : 0.2f);   // on the side facing the other camp, roughly
                    cat = new Catapult(); cat.H = h; cat.RX = rx; cat.Team = team; cat.Born = t; cat.NextFire = t + 3000 + rng.NextDouble() * 3000; catapults.Add(cat);
                }
                if (t > cat.NextFire && t - cat.Born > 2000)
                {
                    cat.FireStart = t; cat.NextFire = t + 5000 + rng.NextDouble() * 4000;
                    List<Tiny> enemies = tinies.FindAll(delegate (Tiny m) { return m.H == campWins[1 - team] && m.State != 0; });
                    if (enemies.Count > 0)
                    {
                        int idx; SnowWindow w = WinOf(h, out idx);
                        if (w != null) { float k = 30 * Unit / 95f, x = w.Rect.Left + cat.RX + (CatapultFacesLeft(cat) ? -1 : 1) * 30 * k, y = w.Rect.Top - CapAt(h, cat.RX) - 120 * k; LaunchFrom(x, y, enemies[rng.Next(enemies.Count)], cat, 4 * ui, 260); }
                    }
                }
            }
        }

        bool CatapultFacesLeft(Catapult cat)
        {
            IntPtr other = campWins.Length == 2 ? campWins[1 - cat.Team] : IntPtr.Zero; int a, b2;
            SnowWindow me = WinOf(cat.H, out a), them = other == IntPtr.Zero ? null : WinOf(other, out b2);
            if (me == null || them == null) return cat.Team == 1;
            return them.Rect.Left + them.Rect.Width / 2 < me.Rect.Left + cat.RX;
        }

        // ---------------- the big Yeti: climbs up from behind the taskbar, roars, stomps across your active window
        PointF YetiFeet()
        {
            YetiState y = yeti; if (y == null) return PointF.Empty;
            if (y.State == 0 || y.State == 3) return new PointF(y.X, y.Y);
            if (y.H == IntPtr.Zero) return new PointF(y.X, BankTop(y.X));   // on the snowbank
            int i; SnowWindow w = WinOf(y.H, out i); if (w == null) return new PointF(y.X, y.Y);
            return new PointF(w.Rect.Left + y.RX, w.Rect.Top - CapAt(y.H, Math.Max(0, Math.Min(w.Rect.Width - 1, y.RX))) + 2 * ui);
        }
        void StepBigYeti(double t, float dt)
        {
            if (!SnowEnabled || !Yeti || NightCamp || !IsPrimary) { yeti = null; return; }
            if (nextYeti < 0) nextYeti = t + 120000 + rng.NextDouble() * 60000;
            if (yeti == null && t > nextYeti)
            {
                nextYeti = t + (YetiWhen == "rare" ? (10 + rng.NextDouble() * 10) * 60000 : YetiWhen == "often" ? (60 + rng.NextDouble() * 60) * 1000 : (3 + rng.NextDouble() * 3) * 60000);
                SnowWindow target = null; int ti;
                SnowWindow fg = WinOf(Foreground, out ti);
                if (fg != null && fg.Rect.Width > 300 * ui && fg.Rect.Top > 140 * ui) target = fg;
                else foreach (SnowWindow w in wins) if (w.Rect.Width > 300 * ui && w.Rect.Top > 140 * ui && (target == null || w.Rect.Width > target.Rect.Width)) target = w;
                if (target == null && (soldiers.Count > 0 || DesktopShown || forcedYeti))   // no window to climb: he comes up onto the snowbank instead
                {
                    yeti = new YetiState(); yeti.H = IntPtr.Zero; yeti.Dir = rng.NextDouble() < 0.5 ? 1 : -1; yeti.X = yeti.Dir > 0 ? W * 0.15f : W * 0.85f;
                    yeti.Y = Ground + 230 * BigYetiScale; yeti.State = 0; yeti.Born = t;
                }
                forcedYeti = false;
                if (target != null)
                {
                    yeti = new YetiState(); yeti.H = target.Hwnd; yeti.Dir = rng.NextDouble() < 0.5 ? 1 : -1;
                    yeti.RX = yeti.Dir > 0 ? target.Rect.Width * 0.1f : target.Rect.Width * 0.9f;
                    yeti.X = target.Rect.Left + yeti.RX; yeti.Y = Ground + 230 * BigYetiScale; yeti.State = 0; yeti.Born = t;
                }
            }
            YetiState y = yeti; if (y == null) return;
            y.Flinch *= (float)Math.Pow(0.05, dt);
            int wi; SnowWindow win = WinOf(y.H, out wi);
            if (win == null && y.State != 3 && y.H != IntPtr.Zero) { y.State = 3; y.VY = -100 * ui; }
            if (y.State == 0)   // climbing up from behind the taskbar to the window's top edge
            {
                float topY;
                if (win != null) { topY = win.Rect.Top - CapAt(y.H, Math.Max(0, Math.Min(win.Rect.Width - 1, y.RX))); y.X = win.Rect.Left + y.RX; } else topY = BankTop(y.X);
                y.Y -= 240 * ui * dt;
                if (y.Y <= topY) { y.Y = topY; y.State = 1; y.StateUntil = t + 1400; y.Roared = false; }
            }
            else if (y.State == 1)   // ROAR: nearby windows shake
            {
                if (!y.Roared)
                {
                    y.Roared = true; PointF f = YetiFeet();
                    foreach (SnowWindow w in wins)
                    {
                        Rectangle r = w.Rect; float dx = Math.Max(r.Left - f.X, Math.Max(0, f.X - r.Right)), dy = Math.Max(r.Top - f.Y, Math.Max(0, f.Y - r.Bottom));
                        if (dx * dx + dy * dy < 500 * ui * 500 * ui) RoarHwnds.Add(w.Hwnd);
                    }
                    for (int k = 0; k < 3; k++) Burst(f.X, f.Y - 60 * BigYetiScale, 10 * ui, 0);
                }
                if (t > y.StateUntil) { y.State = 2; y.LastStomp = t; }
            }
            else if (y.State == 2)   // stomping across; snowmen in his path go poof, and everyone pelts him
            {
                if (controlled != y && StepYetiMove(y, win, t, dt)) return;   // now and then: a belly slide, a snowball barrage or a mighty roar
                if (controlled != y) { if (win != null) y.RX += y.Dir * 50 * ui * dt * (y.Flinch > 0.5f ? 0.3f : 1); else y.X += y.Dir * 50 * ui * dt * (y.Flinch > 0.5f ? 0.3f : 1); }   // (you walk him when you're in charge)
                if (t - y.LastStomp > 600)
                {
                    y.LastStomp = t; PointF f = YetiFeet();
                    for (int k = 0; k < 5; k++) { Chunk ch = new Chunk(); ch.X = f.X + (float)(rng.NextDouble() - 0.5) * 50 * ui; ch.Y = f.Y; ch.VX = (float)(rng.NextDouble() - 0.5) * 90 * ui; ch.VY = -(50 + (float)rng.NextDouble() * 70) * ui; ch.S = (1.5f + (float)rng.NextDouble() * 2.5f) * ui; ch.Life = 0.7f; chunks.Add(ch); }
                    foreach (Tiny m in tinies.ToArray()) if (m.H == y.H && Math.Abs(m.RX - y.RX) < 34 * ui && m.State != 0) PoofTiny(m);
                    CrushAt(y.H, y.RX, t);
                    if (win == null) SquashSoldiers(f.X);
                }
                if (y.Hits >= YetiHp || (win != null ? (y.RX < -20 * ui || y.RX > win.Rect.Width + 20 * ui) : (y.X < -60 * ui || y.X > W + 60 * ui)))   // beaten back, or off the end: he jumps down and goes
                { PointF f = YetiFeet(); y.X = f.X; y.Y = f.Y; y.State = 3; y.VY = -260 * ui; y.Dir = y.Hits >= YetiHp ? -y.Dir : y.Dir; }
            }
            else if (y.State == 3)
            {
                y.VY += 900 * ui * dt; y.Y += y.VY * dt; y.X += y.Dir * 80 * ui * dt;
                if (y.Y > Ground + 260 * BigYetiScale) yeti = null;   // back down behind the taskbar
            }
        }
        void DrawBigYeti(Graphics g, double t)
        {
            YetiState y = yeti; if (y == null) return;
            Bitmap sp = Fun("bigyeti"); if (sp == null) return;
            PointF f = YetiFeet(); float sc = ArtScale("bigyeti", BigYetiScale);
            GraphicsState st = g.Save();
            if (y.State == 0 || y.State == 3) g.SetClip(new RectangleF(0, 0, W, Ground));   // hidden behind the taskbar until he climbs out
            float lean = y.State == 2 ? (float)Math.Sin(t / 300) * 4 : 0, shake = y.State == 1 ? (float)Math.Sin(t / 25) * 2 * ui : 0;
            float squash = y.State == 2 && t - y.LastStomp < 160 ? 1 - 0.07f * (float)Math.Sin((t - y.LastStomp) / 160 * Math.PI) : 1;
            DrawSprite(g, sp, f.X + shake, f.Y, sc * squash, y.Dir < 0, lean + YetiPose(y, t) + y.Flinch * (float)Math.Sin(t / 30) * 10);
            g.Restore(st);
            if (y.State == 1)   // the roar
            {
                float k = (float)Math.Max(0, Math.Min(1, 1 - (y.StateUntil - t) / 1400.0));
                using (Font fo = new Font(ArtStyle == "pixel" ? "Consolas" : "Segoe UI Black", 20 * ui, FontStyle.Bold, GraphicsUnit.Pixel)) using (SolidBrush tb = new SolidBrush(Color.FromArgb(Alpha.Clamp(255 * (1 - k * 0.6f)), 255, 255, 255)))
                    g.DrawString("ROAR!", fo, tb, f.X - 34 * ui, f.Y - 230 * BigYetiScale - 30 * ui);
                if (RoarMode != "real")
                    using (Pen p = new Pen(Color.FromArgb(Alpha.Clamp(150 * (1 - k)), 220, 230, 255), 2 * ui))
                        for (int r = 0; r < 3; r++) { float rr = (k * 300 + r * 60) * ui; g.DrawEllipse(p, f.X - rr, f.Y - 100 * BigYetiScale - rr * 0.7f, rr * 2, rr * 1.4f); }
            }
        }

        // ---------------- gingerbread paratroopers, landing on your browser
        PointF GingerFeet(GingerMan gm)
        {
            if (gm.State == 0) return new PointF(gm.X, gm.Y);
            if (gm.H == IntPtr.Zero) return new PointF(gm.X, BankTop(gm.X));
            int i; SnowWindow w = WinOf(gm.H, out i); if (w == null) return new PointF(gm.X, gm.Y);
            return new PointF(w.Rect.Left + gm.RX, w.Rect.Top - CapAt(gm.H, gm.RX) + 1 * ui);
        }
        void StepGingers(double t, float dt)
        {
            if (!Ginger || NightCamp) { gingers.Clear(); return; }
            if (nextGinger < 0) nextGinger = t + 90000 + rng.NextDouble() * 60000;
            if (t > nextGinger && gingers.Count < 2)
            {
                nextGinger = t + CritterGap();
                SnowWindow host = null;
                foreach (SnowWindow w in wins) if ((w.Class == "Chrome_WidgetWin_1" || w.Class == "MozillaWindowClass") && w.Rect.Width > 300 * ui && w.Rect.Top > 60 * ui) { host = w; break; }   // a browser, if one is open
                if (host == null) foreach (Tiny m in tinies) { int i; SnowWindow w = WinOf(m.H, out i); if (w != null) { host = w; break; } }
                if (host == null && (soldiers.Count > 0 || forceGinger || DesktopShown))   // nowhere to land: onto the snowbank
                    for (int k = 0; k < 1 + rng.Next(2); k++) { GingerMan gm = new GingerMan(); gm.H = IntPtr.Zero; gm.X = W * (0.3f + 0.4f * (float)rng.NextDouble()); gm.Y = -60 * ui - k * 90 * ui; gm.Born = t; gingers.Add(gm); }
                forceGinger = false;
                if (host != null)
                    for (int k = 0; k < 1 + rng.Next(2); k++)
                    { GingerMan gm = new GingerMan(); gm.H = host.Hwnd; gm.X = host.Rect.Left + host.Rect.Width * (0.2f + 0.6f * (float)rng.NextDouble()); gm.Y = -60 * ui - k * 90 * ui; gm.Born = t; gingers.Add(gm); }
            }
            foreach (GingerMan gm in gingers.ToArray())
            {
                gm.Wobble *= (float)Math.Pow(0.05, dt);
                int wi; SnowWindow w = WinOf(gm.H, out wi);
                if (gm.H == IntPtr.Zero)   // on the snowbank
                {
                    if (gm.State == 0) { gm.Y += 45 * ui * dt; gm.X += (float)Math.Sin(t / 600 + gm.Born) * 14 * ui * dt; if (gm.Y >= BankTop(gm.X)) gm.State = 1; }
                    else GingerOnGround(gm, t, dt);
                    continue;
                }
                if (w == null) { gingers.Remove(gm); continue; }
                if (gm.State == 0)   // drifting down under the candy-cane parachute
                {
                    gm.Y += 45 * ui * dt; gm.X += (float)Math.Sin(t / 600 + gm.Born) * 14 * ui * dt;
                    float landY = w.Rect.Top - CapAt(gm.H, gm.X - w.Rect.Left);
                    if (gm.X > w.Rect.Left && gm.X < w.Rect.Right && gm.Y >= landY) { gm.State = 1; gm.RX = gm.X - w.Rect.Left; }
                    else if (gm.Y > H) gingers.Remove(gm);
                    continue;
                }
                // looking for a snowman to duel
                Tiny best = null; float bd = 1e9f;
                foreach (Tiny m in tinies) if (m.H == gm.H && m.State != 0) { float d = Math.Abs(m.RX - gm.RX); if (d < bd) { bd = d; best = m; } }
                if (best == null) { gm.RX += gm.Dir * 14 * ui * dt; if (gm.RX < 10 * ui || gm.RX > w.Rect.Width - 10 * ui) gm.Dir = -gm.Dir; if (t - gm.Born > 45000) gingers.Remove(gm); continue; }
                gm.Dir = best.RX < gm.RX ? -1 : 1;
                if (bd > 110 * ui) gm.RX += gm.Dir * 16 * ui * dt;
                else if (t > gm.NextThrow) { PointF f = GingerFeet(gm); LaunchFrom(f.X + gm.Dir * 6 * ui, f.Y - 30 * ui, best, gm, 2.6f * ui, 300); gm.NextThrow = t + 1300 + rng.NextDouble() * 900; }
            }
        }

        // ---------------- the frost dragon: across every screen, icing the window borders it passes
        void StepDragon(double t, float dt)
        {
            if (DragonT0 < 0 || t < DragonT0 || t > DragonT0 + DragonDur || NightCamp) return;
            float k = (float)((t - DragonT0) / DragonDur);
            PointF p = Lerp(DragonFrom, DragonTo, k); p.X -= Screen.X; p.Y -= Screen.Y; p.Y += (float)Math.Sin(k * Math.PI * 3) * 30 * ui;
            if (p.X < -200 * ui || p.X > W + 200 * ui || p.Y < -200 * ui || p.Y > H + 200 * ui) return;
            float back = DragonTo.X > DragonFrom.X ? -1 : 1;
            for (int i = 0; i < 2; i++) mists.Add(new float[] { p.X + back * 30 * ui + (float)(rng.NextDouble() - 0.5) * 16 * ui, p.Y + (float)(rng.NextDouble() - 0.5) * 16 * ui, 8 * ui, 0 });
            foreach (SnowWindow w in wins)
            {
                Rectangle r = w.Rect; r.Inflate((int)(70 * ui), (int)(70 * ui));
                Pane pn; if (r.Contains((int)p.X, (int)p.Y) && panes.TryGetValue(w.Hwnd, out pn)) pn.IceUntil = t + 25000;
            }
        }

        // ---------------- a giant snowball rolled along the taskbar
        void StepRoller(double t, float dt)
        {
            if (!RollBall || NightCamp || !Pile || !IsPrimary) { roller = null; return; }
            if (nextRoll < 0) nextRoll = t + 150000 + rng.NextDouble() * 90000;
            if (roller == null && t > nextRoll)
            {
                nextRoll = t + CritterGap() * 1.5;
                roller = new Roller(); roller.X = W * (0.3f + 0.4f * (float)rng.NextDouble()); roller.R = 4 * ui; roller.Dir = rng.NextDouble() < 0.5 ? -1 : 1;
                roller.GrowTo = (28 + (float)rng.NextDouble() * 12) * ui; roller.BuildIt = rng.NextDouble() < 0.5; roller.PhaseAt = t;
            }
            Roller r = roller; if (r == null) return;
            int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(r.X / Col)));
            if (r.Phase == 0)   // back and forth, growing as it picks up snow
            {
                r.X += r.Dir * 38 * ui * dt;
                if (r.X < W * 0.15f || r.X > W * 0.85f) r.Dir = -r.Dir;
                float grow = 1.1f * ui * dt; r.R += grow * (bank[c] > 2 * ui ? 1 : 0.4f);
                for (int k = Math.Max(0, c - 2); k <= Math.Min(bank.Length - 1, c + 2); k++) bank[k] = Math.Max(0, bank[k] - grow * 1.5f);
                if (r.R >= r.GrowTo) { r.Phase = r.BuildIt ? 2 : 1; r.PhaseAt = t; if (!r.BuildIt) r.Dir = r.X < W / 2 ? -1 : 1; }
            }
            else if (r.Phase == 1)   // pushed off the edge of the screen
            {
                r.X += r.Dir * 70 * ui * dt;
                if (r.X < -r.R * 1.5f || r.X > W + r.R * 1.5f) { r.Phase = 3; r.PhaseAt = t; }
            }
            else if (r.Phase == 2)   // or built into a giant snowman
            {
                if (r.Made == null) { r.Made = new Built(); r.Made.X = r.X; r.Made.R.Add(r.R); built.Add(r.Made); if (built.Count > 6) built.RemoveAt(0); }
                if (t - r.PhaseAt > 1200 && r.Made.R.Count == 1) r.Made.R.Add(r.R * 0.72f);
                if (t - r.PhaseAt > 2400 && r.Made.R.Count == 2) { r.Made.R.Add(r.R * 0.5f); r.Phase = 3; r.PhaseAt = t; }
            }
            else if (t - r.PhaseAt > 6000) roller = null;   // the helpers wander off
        }

        // ---------------- drawing
        void DrawFun(Graphics g, double t)
        {
            t_now = t;
            // ice on window borders the dragon passed
            for (int k = wins.Count - 1; k >= 0; k--)
            {
                Pane pn; if (!panes.TryGetValue(wins[k].Hwnd, out pn) || pn.IceUntil <= t) continue;
                float a = (float)Math.Min(1, (pn.IceUntil - t) / 5000.0); Rectangle r = wins[k].Rect;
                using (Pen ice = new Pen(Color.FromArgb(Alpha.Clamp(170 * a), 196, 224, 255), 5 * ui)) using (Pen shine = new Pen(Color.FromArgb(Alpha.Clamp(130 * a), 255, 255, 255), 1.5f * ui))
                {
                    if (!Covered(r.Left + r.Width / 2, r.Top + 1, k)) { g.DrawLine(ice, r.Left, r.Top, r.Right, r.Top); g.DrawLine(shine, r.Left + 4 * ui, r.Top + 1 * ui, r.Right - 4 * ui, r.Top + 1 * ui); }
                    if (!Covered(r.Left + r.Width / 2, r.Bottom - 1, k)) g.DrawLine(ice, r.Left, r.Bottom, r.Right, r.Bottom);
                    if (!Covered(r.Left + 1, r.Top + r.Height / 2, k)) g.DrawLine(ice, r.Left, r.Top, r.Left, r.Bottom);
                    if (!Covered(r.Right - 1, r.Top + r.Height / 2, k)) g.DrawLine(ice, r.Right, r.Top, r.Right, r.Bottom);
                }
                for (int c = 0; c < 4; c++) DrawFrostCorner(g, c % 2 == 0 ? r.Left : r.Right, c < 2 ? r.Top : r.Bottom, c, 0.5f * a);
            }
            // freezing mist and the dragon
            foreach (float[] m in mists) GlowSprite.Draw(g, m[0], m[1], m[2], 210, 232, 255, 0.35f * (1 - m[3] / 3));
            if (DragonT0 >= 0 && t >= DragonT0 && t <= DragonT0 + DragonDur && !NightCamp)
            {
                float k = (float)((t - DragonT0) / DragonDur);
                PointF p = Lerp(DragonFrom, DragonTo, k); p.X -= Screen.X; p.Y -= Screen.Y; p.Y += (float)Math.Sin(k * Math.PI * 3) * 30 * ui;
                Bitmap sp = Fun((t / 220) % 2 < 1 ? "dragon2-a" : "dragon2-b");
                float tilt = (float)(Math.Atan2(DragonTo.Y - DragonFrom.Y, Math.Abs(DragonTo.X - DragonFrom.X)) * 180 / Math.PI) * (DragonTo.X > DragonFrom.X ? 1 : -1);
                DrawSprite(g, sp, p.X, p.Y + 30 * ui, 0.36f * ui, DragonTo.X < DragonFrom.X, tilt);   // (the new frost dragon on its flight across your screens)
            }
            // catapults: a wooden frame and an arm that swings over the top towards the other camp
            foreach (Catapult cat in catapults)
            {
                int i; SnowWindow w = WinOf(cat.H, out i); if (w == null || NightCamp) continue;
                float x = w.Rect.Left + cat.RX, y = w.Rect.Top - CapAt(cat.H, cat.RX) + 1 * ui; if (Covered(x, w.Rect.Top - 2, i)) continue;
                Bitmap bs = FunT("catapult2-base"), arm = FunT("catapult2-arm"); if (bs == null || arm == null) continue;
                float grow = (float)Math.Min(1, (t - cat.Born) / 1500.0), k = 30 * Unit / 95f * grow;   // design units to pixels
                bool towardsLeft = CatapultFacesLeft(cat);
                float since = (float)(t - cat.FireStart);
                float ang = since < 350 ? 20 - 170 * since / 350f : since < 1600 ? -150 + 170 * (since - 350) / 1250f : 20;   // rest with the bucket low and back; fire up and over
                GraphicsState st = g.Save();
                g.InterpolationMode = ArtStyle == "pixel" ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
                g.TranslateTransform(x, y); if (!towardsLeft) g.ScaleTransform(-1, 1);
                GraphicsState sa = g.Save(); g.TranslateTransform((98 - 100) * k, (18 - 95) * k); g.RotateTransform(ang);
                g.DrawImage(arm, new RectangleF(-56 * k, -15 * k, 140 * k, 30 * k));
                if (since > 1600 && grow >= 1) { g.Restore(sa); sa = g.Save(); g.TranslateTransform((98 - 100) * k, (18 - 95) * k); g.RotateTransform(ang); DrawBall(g, 70 * k, -8 * k, 5 * k); }   // loaded
                g.Restore(sa);
                g.DrawImage(bs, new RectangleF(-100 * k, -95 * k, 200 * k, 100 * k));
                g.Restore(st);
            }
            // gingerbread men
            foreach (GingerMan gm in gingers)
            {
                PointF f = GingerFeet(gm); int i; SnowWindow w = WinOf(gm.H, out i);
                if (gm.State != 0 && w != null && Covered(f.X, w.Rect.Top - 2, i)) continue;
                float sc = ArtStyle == "pixel" ? 0.55f * ui : TinyScale * 1.1f;
                if (gm.State == 0) DrawSprite(g, Fun("chute"), f.X, f.Y - 52 * ui, ArtStyle == "pixel" ? 0.6f * ui : TinyScale * 1.0f, false, (float)Math.Sin(t / 600) * 6);
                DrawSprite(g, Fun("ginger"), f.X, f.Y - (gm.State == 0 ? 0 : Math.Abs((float)Math.Sin(t / 120)) * 1.2f * ui), sc, gm.Dir < 0, gm.Wobble * (float)Math.Sin(t / 30) * 14);
            }
            // the snowball rolled along the taskbar, and its helpers
            if (roller != null)
            {
                Roller r = roller; int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(r.X / Col))); float gy = Ground - (Pile ? bank[c] : 0) + 2 * ui;
                if (r.Phase <= 1) DrawBall(g, r.X, gy - r.R, r.R);
                int helpers = 3;
                for (int h = 0; h < helpers; h++)
                {
                    float off = r.Phase == 3 ? (float)(t - r.PhaseAt) / 1000f * 40 * ui * (h % 2 == 0 ? -1 : 1) : 0;
                    float hx = r.Phase == 2 || r.Phase == 3 ? r.X + (h - 1) * (r.R + 18 * ui) + off : r.X - r.Dir * (r.R + 9 * ui + h * 13 * ui);
                    int hc = Math.Max(0, Math.Min(bank.Length - 1, (int)(hx / Col)));
                    Tiny dummy = new Tiny(); dummy.Team = h == 1 ? 1 : 0;
                    Bitmap sp = SideSprite(r.Phase == 2 ? "tiny-throw" : "tiny-3", dummy, dummy.Team);
                    DrawSprite(g, sp, hx, Ground - (Pile ? bank[hc] : 0) + 2 * ui - Math.Abs((float)Math.Sin(t / 110 + h)) * 1.5f * ui, ArtScale("tiny", TinyScale), r.Phase == 3 ? off < 0 : r.Dir < 0, 0);
                }
            }
            // the campfire truce at night
            if (NightCamp && IsPrimary) DrawCampfire(g, t);
            // aiming: a little target under the pointer, and your snowballs in flight
            if (Aiming && lastMx >= 0)
                using (Pen p = new Pen(Color.FromArgb(220, 255, 255, 255), 1.6f * ui))
                { float x = lastMx, y = lastMouseY, r = 11 * ui; g.DrawEllipse(p, x - r, y - r, r * 2, r * 2); g.DrawLine(p, x - r * 1.5f, y, x - r * 0.5f, y); g.DrawLine(p, x + r * 0.5f, y, x + r * 1.5f, y); g.DrawLine(p, x, y - r * 1.5f, x, y - r * 0.5f); g.DrawLine(p, x, y + r * 0.5f, x, y + r * 1.5f); }
            foreach (Ball b in balls) if (b.Kind == 3) DrawBall(g, b.X, b.Y, b.R);
        }

        void DrawCampfire(Graphics g, double t)
        {
            float fx = W * 0.5f; int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(fx / Col))); float gy = Ground - (Pile ? bank[c] : 0) + 2 * ui;
            float flick = 0.88f + 0.12f * (float)Math.Sin(t / 90) * (float)Math.Sin(t / 37 + 1);
            GlowSprite.Draw(g, fx, gy - 14 * ui, 110 * ui, 255, 150, 60, 0.28f * flick);
            float fs = ArtStyle == "pixel" ? 0.6f * ui : 0.45f * ui;
            DrawSprite(g, Fun("logs"), fx, gy, fs, false, 0);
            DrawSprite(g, Fun("flame"), fx, gy - 6 * ui, fs * flick, false, (float)Math.Sin(t / 160) * 4);
            DrawSprite(g, Fun("flame"), fx + 5 * ui, gy - 6 * ui, fs * 0.7f * (2 - flick), true, (float)Math.Sin(t / 130 + 2) * 5);
            foreach (float[] s in sparks2) GlowSprite.Draw(g, fx + s[0], gy - 20 * ui + s[1], 3 * ui, 255, 200, 90, 1 - s[3] / 1.6f);
            // the snowmen (and any gingerbread men) sit round it, toasting marshmallows
            int n = Math.Max(2, Math.Min(6, Math.Max(tinies.Count, WinSnowmenMax)));
            float[] seats = { -64, 64, -96, 96, -128, 128 };
            for (int i = 0; i < n; i++)
            {
                float sx = fx + seats[i] * ui; bool left = seats[i] < 0; int sc2 = Math.Max(0, Math.Min(bank.Length - 1, (int)(sx / Col)));
                float sy = Ground - (Pile ? bank[sc2] : 0) + 2 * ui;
                Tiny dummy = new Tiny(); dummy.Team = i % 2;
                DrawSprite(g, SideSprite("tiny-3", dummy, dummy.Team), sx, sy, ArtScale("tiny", TinyScale), !left, 0);
                // a stick reaching towards the fire, with a marshmallow going golden
                float hx = sx + (left ? 10 : -10) * ui, hy = sy - 140 * TinyScale * 0.55f, tx = fx + (left ? -14 : 14) * ui, ty = gy - 22 * ui - (i / 2) * 4 * ui;
                using (Pen stick = new Pen(Color.FromArgb(255, 140, 100, 64), 1.4f * ui)) g.DrawLine(stick, hx, hy, tx, ty);
                if (t >= toastWait[i])
                {
                    float k = toast[i]; Color col = k < 0.6f ? Color.FromArgb(255, 252 - (int)(30 * k / 0.6f), 248 - (int)(60 * k / 0.6f), 236 - (int)(120 * k / 0.6f)) : Color.FromArgb(255, 222 - (int)(80 * (k - 0.6f) / 0.4f), 188 - (int)(90 * (k - 0.6f) / 0.4f), 116 - (int)(60 * (k - 0.6f) / 0.4f));
                    using (SolidBrush mb = new SolidBrush(col)) g.FillEllipse(mb, tx - 3 * ui, ty - 2.5f * ui, 6 * ui, 5 * ui);
                }
            }
            for (int i = 0; i < gingers.Count && i < 2; i++) DrawSprite(g, Fun("ginger"), fx + (i == 0 ? -40 : 40) * ui, gy, ArtStyle == "pixel" ? 0.55f * ui : TinyScale * 1.1f, i == 1, 0);
        }

        // forts in front of snowmen, drawn after them; ducking snowmen sink behind
        void DrawFort(Graphics g, Tiny m, float x, float feetY)
        {
            if (m.Fort <= 0.02f || NightCamp) return;
            Bitmap sp = Fun("fort"); if (sp == null) return;
            float sc = (ArtStyle == "pixel" ? 0.45f : 0.42f) * ui * m.Fort * (m.FortHp >= 2 ? 1 : 0.75f);
            DrawSprite(g, sp, x, feetY, sc, false, 0);
        }
    }

    // ------------------------------------------------------------------ the Yeti's roar, for real: nearby windows jolt a few pixels and go straight back
    static class Nudger
    {
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out SnowWindows.RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        static Timer timer; static int frame; static readonly List<IntPtr> hs = new List<IntPtr>(); static readonly List<Point> home = new List<Point>();
        public static void Shake(List<IntPtr> windows)
        {
            if (timer != null) return;   // one roar at a time
            if ((GetAsyncKeyState(0x01) & 0x8000) != 0) return;   // never while you're dragging something
            hs.Clear(); home.Clear();
            foreach (IntPtr h in windows)
            {
                SnowWindows.RECT r; if (SnowWindows.Ours.Contains(h) || IsZoomed(h) || !GetWindowRect(h, out r)) continue;
                Rectangle rr = Rectangle.FromLTRB(r.L, r.T, r.R, r.B); bool full = false;
                foreach (Screen s in Screen.AllScreens) if (rr.Contains(s.Bounds)) full = true;
                if (full) continue;   // full-screen windows stay put
                hs.Add(h); home.Add(new Point(r.L, r.T));
            }
            if (hs.Count == 0) return;
            frame = 0; timer = new Timer(); timer.Interval = 35;
            timer.Tick += delegate
            {
                frame++;
                for (int i = 0; i < hs.Count; i++)
                {
                    int dx = frame >= 14 ? 0 : (int)(6 * Math.Sin(frame * 2.3) * (1 - frame / 14.0)), dy = frame >= 14 ? 0 : (int)(3 * Math.Cos(frame * 3.1) * (1 - frame / 14.0));
                    SetWindowPos(hs[i], IntPtr.Zero, home[i].X + dx, home[i].Y + dy, 0, 0, 0x0001 | 0x0004 | 0x0010 | 0x4000);
                }
                if (frame >= 14) { timer.Stop(); timer.Dispose(); timer = null; }   // the last frame puts every window back exactly where it was
            };
            timer.Start();
        }
    }
}
