// The frost dragon and the ice wyrm (swooping over battles and freezing them, duelling in the sky, or flown by you);
// a look of their own for each cannon's shots (the mortar's burning snowball with a splash, the turret's freezing
// icicle spears, the blaster's spread); mixed Red and Blue teams of snowmen and penguins; and taking control of a
// snowman, a penguin or the Yeti with the keyboard.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NightfallMoonClock
{
    // ------------------------------------------------------------------ keys, only while you're controlling someone
    static class SnowKeys
    {
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
        [StructLayout(LayoutKind.Sequential)] struct KB { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }
        static Proc keep; static IntPtr hook;
        public static bool Active, EscPressed;               // Active: the manager says someone is being controlled
        public static readonly bool[] Down = new bool[256];
        public static readonly bool[] Pressed = new bool[256];   // went down since last read
        static readonly int[] Ours = { 0x41, 0x44, 0x57, 0x53, 0x52, 0x46, 0x20, 0x25, 0x26, 0x27, 0x28, 0x1B, 0x0D, 0x31, 0x32, 0x33, 0x34, 0x51, 0x09, 0x43 };   // A D W S R F Space arrows Esc Enter 1–4 Q Tab C
        public static void Install() { if (hook != IntPtr.Zero) return; keep = Callback; try { hook = SetWindowsHookEx(13, keep, GetModuleHandle(null), 0); } catch { hook = IntPtr.Zero; } }
        public static void Remove() { if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } Array.Clear(Down, 0, 256); Array.Clear(Pressed, 0, 256); Active = false; }
        public static bool Take(int vk) { bool p = Pressed[vk]; Pressed[vk] = false; return p; }
        static IntPtr Callback(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0 && Active)
                try
                {
                    KB k = (KB)Marshal.PtrToStructure(l, typeof(KB)); int vk = (int)k.Vk & 255, msg = w.ToInt32();
                    if (Array.IndexOf(Ours, vk) >= 0)
                    {
                        bool down = msg == 0x100 || msg == 0x104;
                        if (down && !Down[vk]) Pressed[vk] = true;
                        Down[vk] = down;
                        if (vk == 0x1B && down) EscPressed = true;
                        return new IntPtr(1);   // the key is Nightfall's while you're controlling someone
                    }
                }
                catch { }
            return CallNextHookEx(hook, code, w, l);
        }
    }

    partial class SnowWorld
    {
        // ================================================================ dragons
        public class Drake { public int Kind; public float X, Y, VX, VY, Flinch; public int Dir = 1, Hp = 30, Mode; public double Born, NextBreath, BreathUntil, LastHurt; public int Move; public double MoveT, NextMove; public double[] Cool = new double[10]; public bool UsedAtmos; public double NextUlt, NextDomain, NextCross, SwoopT0 = -1; public float SwX0, SwY0; public bool Swiped; public object Target; public Drake Foe; public bool Leaving; public float BreathAngle, BreathLen = 380; }
        readonly List<Drake> drakes = new List<Drake>();
        readonly List<float[]> frost = new List<float[]>();     // breath particles: x, y, vx, vy, age, life
        readonly List<float[]> puddles = new List<float[]>();   // melted characters: x, y, age
        float DrakeScale { get { return 0.42f * ui * (0.8f + 0.4f * CharSize); } }
        PointF Mouth(Drake d)   // the mouth, from the sprite's bottom centre (sprite 780 x 460)
        {
            float k = DrakeScale; float mx = (d.Kind == 0 ? 236 : 216) * k, my = -326 * k;
            return new PointF(d.X + mx * d.Dir, d.Y + my);
        }
        public void StartSwoop(double t, int kind)
        {
            if (!IsPrimary) return;
            Snd("b-roar"); Drake d = new Drake(); d.Kind = kind; d.Mode = 0; d.Dir = rng.NextDouble() < 0.5 ? 1 : -1; d.X = d.Dir > 0 ? -250 * ui : W + 250 * ui; d.Y = Ground - 200 * ui; d.Born = t; drakes.Add(d);
        }
        public void StartDuel(double t)
        {
            if (!IsPrimary) return;
            foreach (Drake old in drakes) old.Leaving = true;
            Drake a = new Drake(), b = new Drake(); a.Kind = 0; b.Kind = 1; a.Mode = b.Mode = 1; a.Born = b.Born = t;
            a.X = -250 * ui; b.X = W + 250 * ui; a.Y = H * 0.38f; b.Y = H * 0.32f; a.Dir = 1; b.Dir = -1; a.Foe = b; b.Foe = a;
            a.NextBreath = t + 2500; b.NextBreath = t + 3200; a.NextMove = t + 6000; b.NextMove = t + 7500; drakes.Add(a); drakes.Add(b); ResetAtmosTimer(t); a.NextUlt = t + 15000 + rng.NextDouble() * 8000; b.NextUlt = t + 18000 + rng.NextDouble() * 8000; a.NextDomain = t + 12000 + rng.NextDouble() * 8000; b.NextDomain = t + 15000 + rng.NextDouble() * 9000;
            banner = "The frost dragon and the ice wyrm fight!"; bannerUntil = t + 2500; Snd("b-roar");
        }
        void StepDrakes(double t, float dt)
        {
            for (int i = drakes.Count - 1; i >= 0; i--)
            {
                Drake d = drakes[i]; d.Flinch *= (float)Math.Pow(0.05, dt);
                bool mine = controlled == d;
                if (mine) { }   // flown by the player (StepControl2)
                else if (d.Leaving && FinHolds(d)) { d.VX = 0; d.VY = 0; }   // it stays put for the finisher
                else if (d.Leaving) { d.VY -= 200 * ui * dt; d.Y += d.VY * dt; d.X += d.Dir * 320 * ui * dt; }
                else if (d.Mode == 0)   // a swoop: dip low over the battle, freezing what's below
                {
                    d.X += d.Dir * 300 * ui * dt;
                    float k = d.Dir > 0 ? d.X / W : 1 - d.X / W;
                    d.Y = Ground - (420 - 260 * (float)Math.Sin(Math.Max(0, Math.Min(1, k)) * Math.PI)) * ui;
                    bool below = false; foreach (Soldier s in soldiers) if (Math.Abs(s.X - (d.X + d.Dir * 120 * ui)) < 200 * ui) below = true;
                    foreach (GroundFort f in groundForts) if (Math.Abs(f.X - (d.X + d.Dir * 120 * ui)) < 200 * ui) below = true;
                    if (below && t > d.NextBreath) { Snd("b-breath"); d.BreathLen = 380 * ui; d.BreathUntil = t + 900; d.NextBreath = t + 1800; d.BreathAngle = 55; }
                }
                else if (brawl && d.Foe == null && !d.Leaving && d.Mode == 1) StepBrawlHover(d, t, dt);   // in a brawl, once its own rival is out
                else if (d.Foe != null)   // a duel: keep a fighting distance, face the foe, breathe frost at it
                {
                    Drake f = d.Foe; d.Dir = f.X > d.X ? 1 : -1;
                    if (d.Move >= 20) { }   // an ultimate (or a brawl swoop) steers it
                    else if (d.Move == 1) { StepDrakeMoves(d, f, t, dt); d.X += d.VX * dt; d.Y += d.VY * dt; }   // diving or lunging at the foe
                    else
                    {
                        float wantX = f.X - d.Dir * 360 * ui, wantY = f.Y + (float)Math.Sin(t / 900 + d.Kind * 2) * 80 * ui;
                        wantX = Math.Max(120 * ui, Math.Min(W - 120 * ui, wantX)); wantY = Math.Max(H * 0.18f, Math.Min(Ground - 260 * ui, wantY));
                        d.VX += (wantX - d.X) * 1.6f * dt - d.VX * 1.4f * dt; d.VY += (wantY - d.Y) * 1.6f * dt - d.VY * 1.4f * dt;
                        d.X += d.VX * dt * (d.Flinch > 0.5f ? 0.4f : 1); d.Y += d.VY * dt;
                        StepDrakeMoves(d, f, t, dt);   // a special move now and then
                    }
                    if (d.Move == 0 && t > d.NextBreath && Math.Abs(f.X - d.X) < 600 * ui) { Snd("b-breath"); d.BreathLen = Math.Min(620 * ui, (float)Math.Sqrt((f.X - d.X) * (f.X - d.X) + (f.Y - d.Y) * (f.Y - d.Y))); d.BreathUntil = t + 1000; d.NextBreath = t + 2200 + rng.NextDouble() * 1600; d.BreathAngle = (float)(Math.Atan2(f.Y - 120 * ui - Mouth(d).Y, Math.Abs(f.X - Mouth(d).X)) * 180 / Math.PI); }
                    if (brawl) { if (f.Hp <= 0 && !f.Leaving) BrawlOut(f, t); }   // in a brawl the winner stays in the fight
                    else if (f.Hp <= 0 || t - d.Born > 60000) { d.Foe = null; f.Leaving = true; if (!(f.Hp <= 0 && StartFinisher(d, f, t))) d.Leaving = true;   // the winner flies off too (after its finisher)
                        if (f.Hp <= 0) { banner = d.Kind == 0 ? "The frost dragon wins the duel!" : "The ice wyrm wins the duel!"; bannerUntil = t + 3500; } }
                }
                if (t < d.BreathUntil)
                {
                    PointF m = Mouth(d); double a = d.BreathAngle * Math.PI / 180;
                    if (d.Kind == 0)   // the frost dragon: a roaring cone of blue fire
                        for (int k = 0; k < 9; k++)
                        {
                            double sp = (320 + rng.NextDouble() * 200) * ui, jit = (rng.NextDouble() - 0.5) * 0.26;
                            if (frost.Count < 260) frost.Add(new float[] { m.X, m.Y, (float)(Math.Cos(a + jit) * sp) * d.Dir, (float)(Math.Sin(a + jit) * sp), 0, 0.55f + (float)rng.NextDouble() * 0.25f, 0 });
                        }
                    else if (rng.NextDouble() < 0.35)   // the ice wyrm: snow lightning, striking along its path
                    {
                        float ex = m.X + (float)Math.Cos(a) * d.BreathLen * d.Dir, ey = m.Y + (float)Math.Sin(a) * d.BreathLen, dx = ex - m.X, dy = ey - m.Y, L2 = dx * dx + dy * dy + 1;
                        Func<float, float, bool> near = (px, py) => { float k2 = Math.Max(0, Math.Min(1, ((px - m.X) * dx + (py - m.Y) * dy) / L2)); float qx = m.X + dx * k2 - px, qy = m.Y + dy * k2 - py; return qx * qx + qy * qy < 36 * ui * 36 * ui; };
                        foreach (Soldier so in soldiers) if (so.State != 2 && near(so.X, so.Y - SoldierH * 0.5f)) so.FrozenUntil = nowT + 3500;
                        foreach (GroundFort f in groundForts) if (near(f.X, BankTop(f.X) - 20 * ui) && rng.NextDouble() < 0.2) f.Hp--;
                        foreach (Drake o in drakes) if (o != d && near(o.X, o.Y - 180 * DrakeScale / 0.42f) && nowT - o.LastHurt > 450) { o.Hp--; o.Flinch = 1; o.LastHurt = nowT; }
                    }
                }
                if (d.X < -500 * ui || d.X > W + 500 * ui || d.Y < -400 * ui) { if (controlled == d) controlled = null; drakes.RemoveAt(i); }
            }
            // the breath freezes soldiers and frosts forts and dragons it touches
            for (int i = frost.Count - 1; i >= 0; i--)
            {
                float[] p = frost[i]; p[4] += dt; p[0] += p[2] * dt; p[1] += p[3] * dt; p[2] *= 0.985f; p[3] *= 0.985f;
                if (p[4] > p[5] || p[1] > Ground) { frost.RemoveAt(i); continue; }
                if (p[6] != 0 || ((int)(p[4] * 20)) % 4 != 0) continue;   // blue fire: check hits a few times per particle, not every frame
                foreach (Soldier s in soldiers) if (s.State != 2 && Math.Abs(s.X - p[0]) < 24 * ui && Math.Abs(s.Y - SoldierH * 0.5f - p[1]) < SoldierH * 0.6f) s.FrozenUntil = nowT + 3500;
                foreach (GroundFort f in groundForts) if (Math.Abs(f.X - p[0]) < 30 * ui && Math.Abs(BankTop(f.X) - 20 * ui - p[1]) < 30 * ui && rng.NextDouble() < 0.05) { f.Hp--; Burst(f.X, BankTop(f.X) - 20 * ui, 5 * ui, 0); }
                foreach (Drake d in drakes) if (d.Kind == 1 && Math.Abs(d.X - p[0]) < 140 * DrakeScale / 0.42f && Math.Abs(d.Y - 180 * DrakeScale / 0.42f - p[1]) < 90 * DrakeScale / 0.42f && nowT - d.LastHurt > 450) { d.Hp--; d.Flinch = 1; d.LastHurt = nowT; }   // at most about twice a second, so a duel lasts
            }
            for (int i = puddles.Count - 1; i >= 0; i--) { puddles[i][2] += dt; if (puddles[i][2] > 8) puddles.RemoveAt(i); }
        }
        void DrawDrakes(Graphics g, double t)
        {
            foreach (float[] p in frost)
            {
                float f = p[4] / p[5];
                if (p[6] != 0) { GlowSprite.Draw(g, p[0], p[1], (5 + p[4] * 18) * ui, 214, 242, 255, 0.5f * (1 - f)); continue; }
                // blue fire: white-hot at the mouth, cyan, then deep blue as it spreads and fades, flickering
                float fl = 0.75f + 0.5f * (float)Math.Abs(Math.Sin(p[0] * 0.13 + t / 35)), r = (6 + f * 30) * ui * fl;
                int cr2 = f < 0.2f ? 235 : f < 0.5f ? 110 : 50, cg = f < 0.2f ? 252 : f < 0.5f ? 225 : 110, cb = 255;
                GlowSprite.Draw(g, p[0], p[1], r, cr2, cg, cb, 0.9f * (1 - f) + 0.1f);
                if (f < 0.55f) GlowSprite.Draw(g, p[0], p[1], r * 0.55f, 160, 240, 255, 0.9f * (1 - f / 0.55f));   // bright cyan inside
                if (f < 0.3f) GlowSprite.Draw(g, p[0], p[1], r * 0.35f, 255, 255, 255, 1f - f / 0.3f);   // white-hot at the mouth
            }
            foreach (Drake d in drakes)   // the ice wyrm's snow lightning: jagged, branching bolts that flicker every frame
            {
                if (d.Kind != 1 || t >= d.BreathUntil) continue;
                PointF m = Mouth(d); double a = d.BreathAngle * Math.PI / 180;
                float ex = m.X + (float)Math.Cos(a) * d.BreathLen * d.Dir, ey = m.Y + (float)Math.Sin(a) * d.BreathLen;
                Random jr = new Random((int)(t / 50) * 7 + d.Kind);
                Action<float, float, float, float, int, float> bolt = null;
                bolt = (x1, y1, x2, y2, segs, spread) =>
                {
                    PointF[] pts = new PointF[segs + 1]; float nx = -(y2 - y1), ny = x2 - x1, nl = (float)Math.Sqrt(nx * nx + ny * ny) + 1; nx /= nl; ny /= nl;
                    for (int i = 0; i <= segs; i++) { float k = i / (float)segs, off = (i == 0 || i == segs) ? 0 : (float)(jr.NextDouble() - 0.5) * spread; pts[i] = new PointF(x1 + (x2 - x1) * k + nx * off, y1 + (y2 - y1) * k + ny * off); }
                    using (Pen p1 = new Pen(Color.FromArgb(70, 120, 200, 255), 7 * ui)) g.DrawLines(p1, pts);
                    using (Pen p2 = new Pen(Color.FromArgb(200, 170, 230, 255), 2.6f * ui)) g.DrawLines(p2, pts);
                    using (Pen p3 = new Pen(Color.FromArgb(255, 255, 255, 255), 1.1f * ui)) g.DrawLines(p3, pts);
                };
                bolt(m.X, m.Y, ex, ey, 12, 40 * ui);
                for (int k = 0; k < 2; k++)   // branches forking off
                {
                    float f = 0.3f + (float)jr.NextDouble() * 0.5f, bx = m.X + (ex - m.X) * f, by = m.Y + (ey - m.Y) * f;
                    bolt(bx, by, bx + (ex - m.X) * 0.25f + (float)(jr.NextDouble() - 0.5) * 120 * ui, by + (ey - m.Y) * 0.25f + (float)(jr.NextDouble() - 0.5) * 120 * ui, 5, 24 * ui);
                }
                GlowSprite.Draw(g, m.X, m.Y, 22 * ui, 170, 230, 255, 0.7f); GlowSprite.Draw(g, ex, ey, 30 * ui, 190, 236, 255, 0.6f);   // flashes at the mouth and where it strikes
                for (int k = 0; k < 6; k++) GlowSprite.Draw(g, ex + (float)(jr.NextDouble() - 0.5) * 50 * ui, ey + (float)(jr.NextDouble() - 0.5) * 40 * ui, 3 * ui, 240, 248, 255, 0.9f);   // snow sparks
            }
            foreach (Drake d in drakes)
            {
                if (FinHides(d)) continue;   // burned or struck by a finisher
                bool flap = d.Kind == 0 ? (t / 220 + d.Born) % 2 < 1 : (t / 380 + d.Born) % 2 < 1;
                Bitmap sp = Fun(d.Kind == 0 ? (flap ? "dragon2-a" : "dragon2-b") : (flap ? "wyrm2-a" : "wyrm2-b"));
                float tilt = d.Leaving ? -12 * d.Dir : (float)Math.Max(-14, Math.Min(14, d.VY / (12 * ui))) * d.Dir;
                DrawSprite(g, sp, d.X, d.Y, DrakeScale, d.Dir < 0, tilt + (d.Flinch > 0.3f ? (float)Math.Sin(t / 30) * 6 : 0));
                if (controlled == d) DrawPointer(g, d.X, d.Y - 380 * DrakeScale, t);
            }
            foreach (float[] p in puddles)   // melted: a flattening puddle and rising steam
            {
                float a = Math.Max(0, 1 - p[2] / 8);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(170 * a), 214, 228, 248))) g.FillEllipse(b, p[0] - 16 * ui, p[1] - 3 * ui, 32 * ui, 6 * ui);
                if (p[2] < 3) GlowSprite.Draw(g, p[0], p[1] - 20 * ui - p[2] * 14 * ui, (8 + p[2] * 6) * ui, 230, 236, 246, 0.35f * (1 - p[2] / 3));
            }
        }

        // ================================================================ cannon shots: a look of their own, and what they do
        void DrawShot(Graphics g, Ball b, double t)
        {
            ShotGlow(g, b);   // at night, a soft glowing trail
            if (b.Style == 1)   // the mortar's burning snowball: a fiery trail and a white-hot core
            {
                float sp = (float)Math.Sqrt(b.VX * b.VX + b.VY * b.VY) + 1;
                for (int k = 1; k <= 6; k++) { float bx = b.X - b.VX / sp * k * 7 * ui, by = b.Y - b.VY / sp * k * 7 * ui; GlowSprite.Draw(g, bx, by, (b.R + 6 * ui) * (1 - k * 0.1f), 255, 150 + k * 12, 60, 0.42f - k * 0.05f); }
                GlowSprite.Draw(g, b.X, b.Y, b.R * 3.2f, 255, 170, 70, 0.7f);
                DrawBall(g, b.X, b.Y, b.R);
            }
            else if (b.Style == 2)   // the turret's icicle spear, pointing where it flies
            {
                double a = Math.Atan2(b.VY, b.VX); float L = 16 * ui, w = 3 * ui; float cx = (float)Math.Cos(a), sy = (float)Math.Sin(a);
                PointF tip = new PointF(b.X + cx * L * 0.6f, b.Y + sy * L * 0.6f), tail = new PointF(b.X - cx * L * 0.6f, b.Y - sy * L * 0.6f);
                PointF[] pts = { tip, new PointF(tail.X - sy * w, tail.Y + cx * w), new PointF(tail.X + sy * w, tail.Y - cx * w) };
                using (SolidBrush ice = new SolidBrush(Color.FromArgb(240, 214, 238, 255))) g.FillPolygon(ice, pts);
                using (Pen shine = new Pen(Color.FromArgb(255, 255, 255, 255), Math.Max(1f, 0.8f * ui))) g.DrawLine(shine, tail, tip);
            }
            else DrawThemeBall(g, b, b.Style == 3 ? b.R * 0.8f : b.R);   // sand balls, water balloons, paper balls, acorns or laser blasts
        }
        // the burning snowball lands: buildings and machines take damage; characters close by melt, others are knocked flying
        void FireSplash(float x, float y, int team, double t)
        {
            Snd("b-boom");
            float r = 64 * ui;
            for (int k = 0; k < 4; k++) Burst(x, y, (6 + k * 3) * ui, 0);
            for (int k = 0; k < 14; k++) { double a = rng.NextDouble() * Math.PI * 2; float sp = (float)(120 + rng.NextDouble() * 160) * ui; if (frost.Count < 260) frost.Add(new float[] { x, y, (float)Math.Cos(a) * sp, -(float)Math.Abs(Math.Sin(a)) * sp, 0, 0.5f, -1 }); }
            foreach (Soldier s in soldiers.ToArray())
            {
                if (s.Team == team) continue;
                float dx = s.X - x, dy = (s.Y - SoldierH * 0.5f) - y, dist = (float)Math.Sqrt(dx * dx + dy * dy);
                if (dist > r) continue;
                if (dist < r * 0.4f) { puddles.Add(new float[] { s.X, s.Y, 0 }); soldiers.Remove(s); if (controlled == s) controlled = null; continue; }   // melted
                s.Hp -= 2; if (s.Hp <= 0) { Burst(s.X, s.Y - SoldierH / 2, 9 * ui, 0); soldiers.Remove(s); if (controlled == s) controlled = null; continue; }
                s.State = 2; s.OnBlock = false; s.VX = Math.Sign(dx == 0 ? 1 : dx) * 260 * ui; s.VY = -320 * ui;   // knocked flying
            }
            foreach (GroundFort f in groundForts.ToArray()) if (Math.Abs(f.X - x) < r && Math.Abs(BankTop(f.X) - y) < r) { f.Hp -= 2; Burst(f.X, BankTop(f.X) - 16 * ui, 8 * ui, 0); if (f.Hp <= 0) groundForts.Remove(f); }
            foreach (Cannon c in new List<Cannon>(AllCannons())) if (c.Team != team && Math.Abs(c.X - x) < r && Math.Abs(CBase(c) - y) < r) CannonDamaged(c, 2);
            foreach (GroundCat c in groundCats.ToArray()) if (c.Team != team && Math.Abs(c.X - x) < r && Math.Abs(BankTop(c.X) - y) < r) CatDamaged(c, 2);
            // the buildings lose some blocks where it hits
            if (Math.Abs(x - HillX) < W * 0.09f && y > HillTop - r) { hillP = Math.Max(0, hillP - 0.05f); towerP = Math.Max(0, towerP - 0.04f); }
            if (x > W * 0.81f && y > CastleWall.Top - r) castleP = Math.Max(0, castleP - 0.04f);
            HurtOutposts(x, y, r);
        }
        void FreezeAround(float x, float y, float r, int team)
        {
            Snd("b-ice");
            foreach (Soldier s in soldiers) if (s.Team != team && Math.Abs(s.X - x) < r && Math.Abs(s.Y - SoldierH * 0.5f - y) < r * 1.4f) s.FrozenUntil = nowT + 3000;
        }

        // ================================================================ mixed teams: snowmen and penguins on both sides
        Bitmap SoldierSprite(Soldier s, bool throwing)
        {
            if (s.Hero) { Bitmap hb = Fun("hero" + HeroLevel(s.Team) + "-" + s.Team + (Theme != "winter" ? "-" + Theme : "")) ?? Fun("hero" + HeroLevel(s.Team) + "-" + s.Team); if (hb != null) return hb; }   // the team's knight, in the theme's own character
            if (Theme != "winter") { Bitmap tb = ThemeSprite(s.Kind, s.Team, s.Scheme); if (tb != null) return tb; }   // the scene's own army
            Tiny look = new Tiny();
            if (s.Kind == 1)   // a penguin: blue scarf on the Blue team, red on the Red team
            {
                if (s.Team == 1) { look.Team = 1; return TinySprite(throwing ? "tiny-throw" : "tiny-3", look); }
                return Fun(throwing ? "tpenred-throw" : "tpenred");
            }
            look.Team = 0;   // a snowman: red scarf on the Red team, blue on the Blue team
            return TinySprite((throwing ? "tiny-throw" : "tiny-3") + (s.Team == 1 ? "-blue" : ""), look);
        }

        // ================================================================ taking control of a snowman, a penguin, the Yeti or a dragon
        object yetiHolding;
        void TakeOver(object o, double t)
        {
            controlled = o; controlCool = t + 250; controlUsed = t; banner = ""; SnowKeys.EscPressed = false;
            Soldier s = o as Soldier; if (s != null) { perches.Remove(s); homes.Remove(s); s.OnBlock = s.OnBlock && s.State == 0; }
        }
        public bool ControllingSomeone { get { return controlled is Soldier || controlled is YetiState || controlled is Drake || controlled is Duelist; } }
        public bool ControllingSoldier { get { return controlled is Soldier; } }
        public void Shove(double t)   // a right-click while controlling a snowman or penguin
        {
            Soldier me = controlled as Soldier; if (me == null || me.State != 0) return;
            me.ThrowShow = t + 250; controlUsed = t;
            foreach (Soldier e in soldiers) if (e != me && e.Team != me.Team && e.State != 2 && Math.Abs(e.Y - me.Y) < SoldierH * 0.7f && (e.X - me.X) * me.Face > 0 && Math.Abs(e.X - me.X) < 48 * ui)
            { e.State = 2; e.OnBlock = false; e.VX = me.Face * 300 * ui; e.VY = -260 * ui; e.Hp--; Burst(e.X, e.Y - SoldierH / 2, 6 * ui, 0); }
        }
        void StepControl2(double t, float mx, float my, bool click)
        {
            HoverGrab = true;
            if (SnowKeys.EscPressed) { SnowKeys.EscPressed = false; LetGo(); return; }
            bool any = false; foreach (bool b in SnowKeys.Down) any |= b; if (any || click) controlUsed = t;
            if (t - controlUsed > 30000) { LetGo(); banner = "Let go of the controls"; bannerUntil = t + 1500; return; }
            bool left = SnowKeys.Down[0x41] || SnowKeys.Down[0x25], right = SnowKeys.Down[0x44] || SnowKeys.Down[0x27];
            bool jump = SnowKeys.Take(0x57) | SnowKeys.Take(0x20) | SnowKeys.Take(0x26), down = SnowKeys.Take(0x53) | SnowKeys.Take(0x28);
            float dt = 0.05f;
            if (StepDuelControl(t, mx, my, click, left, right, jump)) return;   // the duel fighters' keys and moves
            Soldier s = controlled as Soldier;
            if (s != null)
            {
                if (!soldiers.Contains(s)) { controlled = null; return; }
                if (s.State == 1) s.State = 0;   // no lying about while you're in charge
                if (StepRide(s, t, dt, left, right, click, mx, my)) return;   // E: hop on or off the sled or snowmobile
                if (s.State == 0)
                {
                    if (left || right) { s.Face = left ? -1 : 1; s.X = Math.Max(10 * ui, Math.Min(W - 10 * ui, s.X + s.Face * 130 * ui * dt * Spd(s))); if (!s.OnBlock) s.Y = BankTop(s.X); else if (s.X < s.Stand.Left || s.X > s.Stand.Right) { s.OnBlock = false; s.State = 2; s.VX = s.Face * 60 * ui; s.VY = 0; } }
                    if (jump) { s.State = 2; s.OnBlock = false; s.VY = -470 * ui; s.VX = (left ? -1 : right ? 1 : 0) * 150 * ui; }
                }
                if (click && t > controlCool && s.State != 2)   // throw a snowball where you clicked
                {
                    controlCool = t + 400; s.ThrowShow = t + 250; s.Face = mx < s.X ? -1 : 1;
                    float sx = s.X, sy = s.Y - SoldierH * 0.8f, dist = (float)Math.Sqrt((mx - sx) * (mx - sx) + (my - sy) * (my - sy));
                    Ball b = new Ball(); b.Kind = 7; b.Small = true; b.X = sx; b.Y = sy; b.TX = mx; b.TY = my; b.Source = s; b.T = Math.Max(0.25f, dist / (700 * ui)); b.R = 3 * ui;
                    float g = 520 * ui; b.VX = (mx - sx) / b.T; b.VY = (my - sy - 0.5f * g * b.T * b.T) / b.T; balls.Add(b); PowerShot(s, null, t);
                }
                return;
            }
            YetiState y = controlled as YetiState;
            if (y != null)
            {
                if (yeti != y) { controlled = null; return; }
                if (y.State != 2) return;   // still climbing up or roaring
                int wi; SnowWindow win = WinOf(y.H, out wi);
                if (left || right) { y.Dir = left ? -1 : 1; if (win != null) y.RX = Math.Max(0, Math.Min(win.Rect.Width, y.RX + y.Dir * 90 * ui * dt)); else y.X = Math.Max(40 * ui, Math.Min(W - 40 * ui, y.X + y.Dir * 90 * ui * dt)); }
                y.LastStomp = t;   // no automatic stomping while you're in charge
                if (SnowKeys.Take(0x52)) { y.State = 1; y.Roared = false; y.StateUntil = t + 1400; StunAround(YetiFeet(), 420 * ui, t); }   // R: roar
                if (SnowKeys.Take(0x46)) Stomp(t);   // F: stomp
                if (jump && win == null)   // W: climb onto a window nearby
                {
                    PointF f = YetiFeet(); SnowWindow best = null;
                    foreach (SnowWindow w in wins) if (f.X > w.Rect.Left && f.X < w.Rect.Right && w.Rect.Top < f.Y - 80 * ui && w.Rect.Top > 60 * ui && (best == null || w.Rect.Top > best.Rect.Top)) best = w;
                    if (best != null) { y.H = best.Hwnd; y.RX = f.X - best.Rect.Left; y.Y = f.Y; y.State = 0; }
                }
                if (down && win != null) { PointF f = YetiFeet(); y.H = IntPtr.Zero; y.X = f.X; y.Y = BankTop(f.X); }   // S: jump down to the snowbank
                if (click && t > controlCool)   // click: grab someone close by, click again to throw them
                {
                    controlCool = t + 400; PointF f = YetiFeet();
                    if (yetiHolding == null)
                    {
                        Soldier best = null; float bd = 160 * BigYetiScale / ui * ui;
                        foreach (Soldier e in soldiers) { float d = Math.Abs(e.X - f.X); if (e.State != 2 && d < bd) { bd = d; best = e; } }
                        if (best != null) { soldiers.Remove(best); yetiHolding = best; }
                        else   // nobody to grab: a big snowball toward the pointer
                        {
                            float sx = f.X + y.Dir * 30 * BigYetiScale, sy = f.Y - 150 * BigYetiScale, T = 0.8f, gr = 900 * ui;
                            yballs.Add(new float[] { sx, sy, (mx - sx) / T, (my - sy - 0.5f * gr * T * T) / T, 0, T + 0.05f }); Snd("b-throw");
                        }
                    }
                    else
                    {
                        Soldier e = (Soldier)yetiHolding; yetiHolding = null; float sx = f.X, sy = f.Y - 200 * BigYetiScale;
                        float dx = mx - sx, dy = my - sy, L = (float)Math.Sqrt(dx * dx + dy * dy) + 1;
                        e.X = sx; e.Y = sy; e.State = 2; e.OnBlock = false; e.VX = dx / L * 760 * ui; e.VY = dy / L * 760 * ui - 120 * ui; e.Thrown = true; soldiers.Add(e);
                    }
                }
                return;
            }
            Drake dr = controlled as Drake;
            if (dr != null)   // a dragon flies with W A S D (or the arrow keys); Enter or a click breathes
            {
                if (!drakes.Contains(dr) || dr.Hp <= 0) { controlled = null; return; }   // (beaten: you let go; it doesn't fly on with no health)
                dr.Leaving = false; dr.Mode = 1;
                bool flyUp = SnowKeys.Down[0x57] || SnowKeys.Down[0x26], flyDown = SnowKeys.Down[0x53] || SnowKeys.Down[0x28];
                float ax = (right ? 1 : 0) - (left ? 1 : 0), ay = (flyDown ? 1 : 0) - (flyUp ? 1 : 0), sp = 520 * ui;
                if (ax != 0 && ay != 0) { ax *= 0.72f; ay *= 0.72f; }
                dr.VX += (ax * sp - dr.VX) * Math.Min(1, dt * 4); dr.VY += (ay * sp * 0.85f - dr.VY) * Math.Min(1, dt * 4);   // glide toward the keys' direction
                dr.X += dr.VX * dt; dr.Y += dr.VY * dt + (ax == 0 && ay == 0 ? (float)Math.Sin(t / 450) * 14 * ui * dt : 0);   // a gentle hover when you let go
                dr.X = Math.Max(60 * ui, Math.Min(W - 60 * ui, dr.X)); dr.Y = Math.Max(H * 0.12f + 200 * DrakeScale, Math.Min(Ground - 120 * ui + 200 * DrakeScale, dr.Y));
                if (Math.Abs(dr.VX) > 30 * ui) dr.Dir = dr.VX > 0 ? 1 : -1;
                if (click && t > controlCool)
                {
                    controlCool = t + 300; Snd("b-breath"); dr.BreathUntil = t + 800; PointF m = Mouth(dr);
                    PointF aim = dr.Foe != null && drakes.Contains(dr.Foe) ? new PointF(dr.Foe.X, dr.Foe.Y - 150 * DrakeScale / 0.42f) : new PointF(m.X + dr.Dir * 500 * ui, m.Y + 120 * ui);   // at the rival, or straight ahead
                    if (dr.Foe != null) dr.Dir = aim.X > dr.X ? 1 : -1;
                    dr.BreathLen = Math.Min(620 * ui, (float)Math.Sqrt((aim.X - m.X) * (aim.X - m.X) + (aim.Y - m.Y) * (aim.Y - m.Y)));
                    dr.BreathAngle = (float)(Math.Atan2(aim.Y - m.Y, Math.Abs(aim.X - m.X) + 1) * 180 / Math.PI);
                }
                if (click && brawl && dr.Foe == null) { object tg = PickCross(dr); if (tg != null) { dr.Target = tg; BrawlAttack(dr, tg, t); } }   // in a brawl: at the others
            }
        }
        public void RightAction(double t) { if (controlled is Soldier) Shove(t); else if (controlled is YetiState && ((YetiState)controlled).State == 2) Stomp(t); }
        void StunAround(PointF at, float r, double t)   // the roar: everyone close by is knocked dizzy
        {
            Snd("b-roar");
            foreach (Soldier s in soldiers) if (s != controlled && s.State == 0 && Math.Abs(s.X - at.X) < r) { s.State = 1; s.Until = t + 2200; s.Wobble = 1; }
        }
        void Stomp(double t)   // a shockwave: everyone close by is knocked over, forts shake
        {
            Snd("b-stomp");
            PointF f = YetiFeet(); float r = 300 * ui;
            for (int k = 0; k < 8; k++) Burst(f.X + (k - 4) * 20 * ui, f.Y, 8 * ui, (k - 4) * 30 * ui);
            foreach (Soldier s in soldiers) if (Math.Abs(s.X - f.X) < r && s.State != 2) { s.State = 2; s.OnBlock = false; s.VX = Math.Sign(s.X - f.X) * 200 * ui; s.VY = -300 * ui; s.Hp--; }
            foreach (GroundFort g2 in groundForts) if (Math.Abs(g2.X - f.X) < r) g2.Hp--;
        }
        // a soldier the Yeti threw lands: whoever's close is knocked over
        void StepThrown()
        {
            foreach (Soldier s in soldiers.ToArray())
                if (s.Thrown && s.State != 2)
                {
                    s.Thrown = false; Burst(s.X, s.Y - 6 * ui, 10 * ui, 0);
                    foreach (Soldier e in soldiers) if (e != s && e.State != 2 && Math.Abs(e.X - s.X) < 60 * ui && Math.Abs(e.Y - s.Y) < 60 * ui) { e.State = 2; e.OnBlock = false; e.VX = Math.Sign(e.X - s.X + 0.1f) * 220 * ui; e.VY = -240 * ui; e.Hp--; }
                }
        }
        void DrawPointer(Graphics g, float x, float y, double t)   // a small bobbing arrow over whoever you control
        {
            float b = (float)Math.Sin(t / 160) * 3 * ui;
            using (SolidBrush br = new SolidBrush(Color.FromArgb(235, 255, 226, 150))) g.FillPolygon(br, new PointF[] { new PointF(x - 7 * ui, y - 12 * ui + b), new PointF(x + 7 * ui, y - 12 * ui + b), new PointF(x, y - 2 * ui + b) });
        }
        void DrawControlInfo(Graphics g, double t)
        {
            string hint = null;
            Soldier s = controlled as Soldier;
            if (s != null) { DrawPointer(g, s.X, s.Y - SoldierH - 4 * ui, t); hint = Riding(s) ? "A/D drive · click to throw or fire · E to hop off · Esc to let go" : "A/D walk · W or Space jump · click to throw · right-click to shove · E to ride · Esc to let go"; }
            if (controlled is YetiState) { PointF f = YetiFeet(); DrawPointer(g, f.X, f.Y - 240 * BigYetiScale, t); hint = "A/D walk · W climb a window · S jump down · R roar · F stomp · click or Enter to throw a snowball · Esc"; }
            if (controlled is Drake) hint = "W A S D (or the arrows) to fly · click or Enter to breathe · Esc to let go";
            if (yetiHolding != null && yeti != null) { PointF f = YetiFeet(); DrawSprite(g, SoldierSprite((Soldier)yetiHolding, false), f.X + yeti.Dir * 40 * BigYetiScale, f.Y - 150 * BigYetiScale, ArtScale("tiny", TinyScale), false, (float)Math.Sin(t / 90) * 20); }
            foreach (Soldier f2 in soldiers) if (f2.FrozenUntil > nowT && f2.State != 2) DrawIce(g, f2);   // frozen ones, always
            if (hint == null) return;
            using (Font fn = new Font("Segoe UI Semibold", 13 * ui, FontStyle.Regular, GraphicsUnit.Pixel)) using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 255, 236, 210)))
            { SizeF sz = g.MeasureString(hint, fn); g.DrawString(hint, fn, b, (W - sz.Width) / 2, Ground - 190 * ui); }
        }
        void DrawIce(Graphics g, Soldier s)   // frozen in a block of ice
        {
            RectangleF r = new RectangleF(s.X - SoldierH * 0.36f, s.Y - SoldierH * 1.02f, SoldierH * 0.72f, SoldierH * 1.04f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(110, 200, 230, 255))) g.FillRectangle(b, r);
            using (Pen p = new Pen(Color.FromArgb(220, 232, 246, 255), Math.Max(1f, 1.2f * ui))) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        }
    }
}
