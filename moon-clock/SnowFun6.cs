// Reliable clicking through a mouse hook; desktop icons as solid blocks (stand on them, jump between them, hide
// behind them); builders who carry snow blocks to raise the buildings; scaffolding around cannons being built;
// and soldiers who walk in from the edges instead of appearing out of thin air.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace NightfallMoonClock
{
    // ------------------------------------------------------------------ clicking: a low-level mouse hook
    // The snow layer always lets clicks through. This hook looks at each click as it happens: if it lands on a
    // snowman, a cannon, the snowbank while placing, and so on, Nightfall takes it and the app underneath never
    // sees it; otherwise it passes straight on.
    static class SnowHook
    {
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
        [StructLayout(LayoutKind.Sequential)] struct MSLL { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
        static Proc keep; static IntPtr hook;
        public static Func<Point, int, bool> Decide;        // (where, 1 left or 2 right) → take it?
        public static bool Down, UpPending, Fresh; public static Point At;
        static bool takingLeft, takingRight;
        public static void Install() { if (hook != IntPtr.Zero) return; keep = Callback; try { hook = SetWindowsHookEx(14, keep, GetModuleHandle(null), 0); } catch { hook = IntPtr.Zero; } }
        public static void Remove() { if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } Down = UpPending = Fresh = takingLeft = takingRight = false; }
        static IntPtr Callback(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
                try
                {
                    MSLL m = (MSLL)Marshal.PtrToStructure(l, typeof(MSLL)); int msg = w.ToInt32(); Point p = new Point(m.X, m.Y);
                    // (clicks Windows marks as injected count too: touchpad taps, pens and mouse software send them that way)
                    if (msg == 0x201 && Decide != null && Decide(p, 1)) { takingLeft = true; Down = true; Fresh = true; At = p; return new IntPtr(1); }
                    if (msg == 0x202 && takingLeft) { takingLeft = false; UpPending = true; return new IntPtr(1); }
                    if (msg == 0x204 && Decide != null && Decide(p, 2)) { takingRight = true; return new IntPtr(1); }
                    if (msg == 0x205 && takingRight) { takingRight = false; return new IntPtr(1); }
                }
                catch { }
            return CallNextHookEx(hook, code, w, l);
        }
    }

    // ------------------------------------------------------------------ where the desktop icons are (asked in the background)
    static class IconMap
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        static List<Rectangle> rects = new List<Rectangle>(); static readonly object gate = new object(); static bool busy; static DateTime last = DateTime.MinValue;
        public static List<Rectangle> Get() { lock (gate) return new List<Rectangle>(rects); }
        static IntPtr ListView()
        {
            IntPtr progman = FindWindow("Progman", null), view = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            for (IntPtr w = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "WorkerW", null); view == IntPtr.Zero && w != IntPtr.Zero; w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null))
                view = FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
            return view == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
        }
        public static void Refresh()   // at most every 4 seconds, off the main thread so nothing stutters
        {
            if (busy || (DateTime.Now - last).TotalSeconds < 4) return;
            busy = true; last = DateTime.Now;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Rectangle> found = new List<Rectangle>();
                try
                {
                    IntPtr lv = ListView();
                    if (lv != IntPtr.Zero)
                        foreach (AutomationElement e in AutomationElement.FromHandle(lv).FindAll(TreeScope.Children, Condition.TrueCondition))
                        {
                            System.Windows.Rect r = e.Current.BoundingRectangle; if (r.IsEmpty || r.Width < 8) continue;
                            int side = (int)Math.Min(r.Width, r.Height);   // the icon square on top; the label underneath isn't solid
                            found.Add(new Rectangle((int)r.Left, (int)r.Top, (int)r.Width, side));
                        }
                }
                catch { }
                lock (gate) rects = found; busy = false;
            });
        }
    }

    partial class SnowWorld
    {
        // ---------------- clicking (asked by the hook)
        public bool Wants(float x, float y)
        {
            if (TourStep >= 0 && bubble.Contains(x, y)) return true;
            if (y >= Ground) return false;   // never the taskbar
            if (controlled != null || Aiming) return true;
            if (SetupItem != "" || Placing) return CaptureArea.Contains(x, y);
            if (AdventDay > 0 && Math.Abs(x - AdventAt.X) < 22 * ui && y > AdventAt.Y - 46 * ui && y < AdventAt.Y + 4 * ui) return true;
            object h = FindGrab(x, y); if (h != null) { pendingGrab = h; pendingAt = nowT; }   // remembered: it may have moved a little by the time the click is handled
            return h != null;
        }
        object pendingGrab; double pendingAt;

        // ---------------- desktop icons as solid blocks
        public List<Rectangle> Icons = new List<Rectangle>();   // in this screen's coordinates, set by the manager
        List<Rectangle> Blocks()   // icons you can see right now (not behind a window)
        {
            List<Rectangle> l = new List<Rectangle>();
            foreach (Rectangle r in Icons) if (r.Bottom < Ground && !Covered(r.X + r.Width / 2, r.Y + r.Height / 2, wins.Count)) l.Add(r);
            return l;
        }
        bool HitsIcon(Ball b)   // a snowball splats against an icon
        {
            foreach (Rectangle r in Blocks()) if (r.Contains((int)b.X, (int)b.Y)) { Burst(b.X, b.Y, 5 * ui, -b.VX * 0.1f); return true; }
            return false;
        }
        // soldiers jump up onto icons, hop between them, and sometimes back down
        void SoldierBlocks(Soldier s, double t, float dt)
        {
            List<Rectangle> blocks = Platforms();   // desktop icons and the tops of your windows
            if (s.OnBlock)
            {
                Rectangle found = Rectangle.Empty;
                foreach (Rectangle r in blocks) if (Math.Abs(r.X - s.Stand.X) < 12 && Math.Abs(r.Y - s.Stand.Y) < 12) found = r;
                if (found.IsEmpty) { s.OnBlock = false; s.State = 2; s.VX = 0; s.VY = 0; return; }   // the icon moved or got covered: down it goes
                s.Stand = found; s.Y = found.Top; s.X = Math.Max(found.Left + 4 * ui, Math.Min(found.Right - 4 * ui, s.X));
            }
            if (s.State != 0 || Perched(s) || NightCamp || rng.NextDouble() > dt * (battleOn ? 0.25 : 0.12)) return;   // during fights, and now and then while idle
            // pick an icon on our side within jumping reach (or, now and then, jump back down)
            List<Rectangle> reach = new List<Rectangle>();
            foreach (Rectangle r in blocks)
            {
                bool ours = s.Team == 0 ? r.X + r.Width / 2 < W * 0.55f : r.X + r.Width / 2 > W * 0.45f;
                float dx = Math.Abs(r.X + r.Width / 2 - s.X), up = s.Y - r.Top;
                if (ours && dx < 320 * ui && up < 420 * ui && up > -500 * ui && !(s.OnBlock && r == s.Stand)) reach.Add(r);   // a good leap up, or a hop across or down
            }
            float tx, ty;
            if (reach.Count > 0 && rng.NextDouble() < 0.85) { Rectangle r = reach[rng.Next(reach.Count)]; tx = r.X + r.Width / 2; ty = r.Top; }
            else if (s.OnBlock) { tx = s.X + (rng.NextDouble() < 0.5 ? -1 : 1) * 80 * ui; ty = BankTop(tx); }
            else return;
            float g = 900 * ui, T = Math.Max(0.6f, Math.Min(1.0f, (float)Math.Sqrt(Math.Abs(s.Y - ty) / (500 * ui)) + 0.45f));
            ty -= 40 * ui;   // aim a little above the top: the game moves in small steps and loses a bit of height, so this makes sure they come down onto it
            s.VX = (tx - s.X) / T; s.VY = (ty - s.Y - 0.5f * g * T * T) / T; s.State = 2; s.OnBlock = false;
        }
        bool LandOnBlock(Soldier s, float prevY)
        {
            if (s.VY <= 0) return false;
            foreach (Rectangle r in Platforms())
                if (s.X > r.Left && s.X < r.Right && prevY <= r.Top && s.Y >= r.Top) { s.Y = r.Top; s.State = 0; s.Angle = 0; s.VX = 0; s.VY = 0; s.OnBlock = true; s.Stand = r; return true; }
            return false;
        }
        // a soldier standing behind an icon is drawn behind it (the icon's area is left out)
        Region BehindIcons(Soldier s)
        {
            if (s.OnBlock) return null;
            RectangleF body = new RectangleF(s.X - SoldierH * 0.35f, s.Y - SoldierH, SoldierH * 0.7f, SoldierH);
            Region reg = null;
            foreach (Rectangle r in Blocks()) if (body.IntersectsWith(r)) { if (reg == null) reg = new Region(new RectangleF(0, 0, W, H)); reg.Exclude(r); }
            return reg;
        }

        // ---------------- builders: dig a block from the snowbank, carry it over, toss it up onto the building
        class Builder { public int Team, Phase, Site; public float X, TargetX; public double Until; }
        readonly List<Builder> builders = new List<Builder>();
        readonly List<float[]> blocksFlying = new List<float[]>();   // x, y, vx, vy, age, T, team, site
        bool WorkLeft(int team) { return team == 0 ? (hillP < 1 || towerP < 1 || OutpostWork(0)) : (castleP < 1 || OutpostWork(1)); }
        // where the next block goes: 0 hill, 1 tower, 2 castle, 3 a platform
        int NextSite(int team) { if (team == 0) return hillP < 1 ? 0 : towerP < 1 ? 1 : 4; return castleP < 1 ? 2 : 4; }   // 4: an outpost out on the desktop
        PointF SiteTop(int site, int team)
        {
            if (site == 4) { Outpost o = NextOutpost(team); return o != null ? OutpostTop(o) : new PointF(W / 2, Ground); }
            if (site == 0) return new PointF(HillX, HillTop);
            if (site == 1) { RectangleF r = TowerRect; return new PointF(r.X + r.Width / 2, r.Height > 1 ? r.Top : HillTop); }
            if (site == 2) { RectangleF w = CastleWall; return new PointF(w.X + w.Width / 2, w.Height > 1 ? w.Top : Ground); }
            int i = Math.Min(3, team == 0 ? (int)platsP % 2 : 2 + (int)Math.Max(0, platsP - 2) % 2); RectangleF p = Plat(i); return new PointF(p.X + p.Width / 2, p.Top);
        }
        void StepBuilders(double t, float dt)
        {
            if (!SnowEnabled || !Castles || NightCamp || !IsPrimary) { builders.Clear(); return; }
            for (int team = 0; team < 2; team++)
            {
                int have = 0; foreach (Builder b in builders) if (b.Team == team) have++;
                if (WorkLeft(team) && have < 2)
                { Builder nb = new Builder(); nb.Team = team; nb.X = team == 0 ? -20 * ui : W + 20 * ui; nb.Phase = 0; nb.TargetX = DigSpot(team); builders.Add(nb); }   // walks in from the edge
            }
            foreach (Builder b in builders.ToArray())
            {
                if (!WorkLeft(b.Team) && b.Phase == 0) { b.TargetX = b.Team == 0 ? -40 * ui : W + 40 * ui; if (Math.Abs(b.X - b.TargetX) < 4 * ui) { builders.Remove(b); continue; } }
                if (b.Phase == 0 || b.Phase == 2)   // walking
                {
                    float d = b.TargetX - b.X; b.X += Math.Sign(d) * Math.Min(Math.Abs(d), 55 * ui * dt);
                    if (Math.Abs(d) < 3 * ui && WorkLeft(b.Team)) { b.Phase++; b.Until = t + (b.Phase == 1 ? 900 : 450); }
                }
                else if (b.Phase == 1)   // digging a block out of the snowbank
                {
                    if (rng.NextDouble() < dt * 8) Burst(b.X, BankTop(b.X) - 4 * ui, 3 * ui, 0);
                    if (t > b.Until) { b.Site = NextSite(b.Team); PointF top = SiteTop(b.Site, b.Team); b.TargetX = Math.Max(20 * ui, Math.Min(W - 20 * ui, top.X + (b.Team == 0 ? 60 : -60) * ui)); b.Phase = 2; }
                }
                else if (b.Phase == 3)   // tossing it up onto the building
                {
                    if (t > b.Until)
                    {
                        PointF top = SiteTop(b.Site, b.Team); float sx = b.X, sy = BankTop(b.X) - SoldierH * 0.9f, T = 0.7f, g = 700 * ui;
                        blocksFlying.Add(new float[] { sx, sy, (top.X - sx) / T, (top.Y - sy - 0.5f * g * T * T) / T, 0, T, b.Team, b.Site });
                        b.Phase = 4; b.Until = t + (CastlePace == "slow" ? 20000 + rng.NextDouble() * 40000 : 3000 + rng.NextDouble() * 6000);   // a rest before the next trip
                    }
                }
                else if (b.Phase == 4 && t > b.Until) { b.Phase = 0; b.TargetX = DigSpot(b.Team); }
            }
            for (int i = blocksFlying.Count - 1; i >= 0; i--)
            {
                float[] k = blocksFlying[i]; k[4] += dt; k[3] += 700 * ui * dt; k[0] += k[2] * dt; k[1] += k[3] * dt;
                if (k[4] < k[5]) continue;
                int site = (int)k[7]; float step = site == 0 ? 0.1f : site == 1 ? 0.05f : site == 2 ? 0.04f : 0.25f;   // one block's worth
                if (site == 0) hillP = Math.Min(1, hillP + step); else if (site == 1) towerP = Math.Min(1, towerP + step); else if (site == 2) castleP = Math.Min(1, castleP + step); else if (site == 4) AdvanceOutpost((int)k[6]); else platsP = Math.Min(4, platsP + step);
                Burst(k[0], k[1], 5 * ui, 0); blocksFlying.RemoveAt(i);
            }
        }
        float DigSpot(int team) { return W * (team == 0 ? 0.19f : 0.80f) + (float)(rng.NextDouble() - 0.5) * 60 * ui; }
        void DrawBuilders(Graphics g, double t)
        {
            if (!IsPrimary || NightCamp) return;
            foreach (Builder b in builders)
            {
                float y = BankTop(b.X); if (Covered(b.X, y - SoldierH / 2, wins.Count)) continue;
                Tiny look = new Tiny(); look.Team = b.Team; bool walking = b.Phase == 0 || b.Phase == 2;
                float hop = walking ? Math.Abs((float)Math.Sin(t / 110 + b.X)) * 1.6f * ui : 0;
                DrawSprite(g, Theme != "winter" ? ThemeSprite(b.Team, b.Team, 0) : TinySprite(b.Phase == 1 || b.Phase == 3 ? "tiny-throw" : "tiny-3", look), b.X, y - hop, ArtScale("tiny", TinyScale), b.TargetX < b.X, 0);
                if (b.Phase == 2) { if (b.Site == 4 && BuildingScaffold(b.Team)) DrawPlank(g, b.X, y - SoldierH - 4 * ui - hop); else DrawIceBlock(g, b.X, y - SoldierH - 4 * ui - hop, 9 * ui, 0); }   // a plank or a block on its head
            }
            foreach (float[] k in blocksFlying) DrawIceBlock(g, k[0], k[1], 9 * ui, k[4] * 360);
        }
        void DrawIceBlock(Graphics g, float x, float y, float s, float angle)
        {
            GraphicsState st = g.Save(); g.TranslateTransform(x, y); g.RotateTransform(angle);
            using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(0, -s), new PointF(0, s), Color.FromArgb(255, 250, 251, 255), Color.FromArgb(255, 206, 214, 238))) g.FillRectangle(lb, -s, -s * 0.7f, s * 2, s * 1.4f);
            using (Pen p = new Pen(Color.FromArgb(200, 190, 200, 228), Math.Max(1f, 0.8f * ui))) g.DrawRectangle(p, -s, -s * 0.7f, s * 2, s * 1.4f);
            g.Restore(st);
        }

        // ---------------- scaffolding around a cannon being built: it rises from the bottom, piece by piece
        void DrawScaffold(Graphics g, Cannon c, float baseY, float k)
        {
            float w = 70 * k, h = 70 * k, x0 = c.X - w / 2;
            using (Pen pole = new Pen(Color.FromArgb(255, 150, 108, 70), Math.Max(2f, 4 * k))) using (Pen plank = new Pen(Color.FromArgb(255, 176, 128, 84), Math.Max(2f, 5 * k)))
            {
                g.DrawLine(pole, x0, baseY, x0, baseY - h); g.DrawLine(pole, x0 + w, baseY, x0 + w, baseY - h);
                for (int i = 1; i <= 3; i++) { float yy = baseY - h * i / 3.2f; g.DrawLine(plank, x0 - 3 * k, yy, x0 + w + 3 * k, yy); }
                using (Pen brace = new Pen(Color.FromArgb(200, 150, 108, 70), Math.Max(1.5f, 2.5f * k))) g.DrawLine(brace, x0, baseY, x0 + w, baseY - h * 0.6f);
            }
        }
    }
}
