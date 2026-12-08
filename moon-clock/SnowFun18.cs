// Three touches:
//   duels change the weather: violet-tinged snow on the queen's side and rising embers on the golem's during the
//     boss duel; blue sparks drifting down and distant lightning during the dragon duel; it fades in and out
//   the Yeti's signature moves (powder snow and brute force): a belly slide along the window top, a snowball
//     barrage at the camps, and a mighty roar that shakes the snow off every window
//   draw a rune to summon: hold Ctrl+Shift and draw a circle (golem and queen), a zigzag (the dragons) or a peak (the Yeti)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        // ================================================================ duel weather
        float duelWx; double nextFlash;
        readonly List<float[]> flashes = new List<float[]>();   // x, age
        void StepDuelWeather(double t, float dt)
        {
            Duelist golem = null, queen = null;
            foreach (Duelist d in duelists) if (!d.Leaving) { if (d.Kind == 0) golem = d; else queen = d; }
            bool boss = golem != null && queen != null, drag = false;
            foreach (Drake d in drakes) if (d.Foe != null) drag = true;
            duelWx += ((boss || drag ? 1 : 0) - duelWx) * Math.Min(1, dt * 0.7f);
            for (int i = flashes.Count - 1; i >= 0; i--) { flashes[i][1] += dt; if (flashes[i][1] > 0.5f) flashes.RemoveAt(i); }
            if (duelWx < 0.05f) return;
            if (boss)
            {
                if (rng.NextDouble() < dt * 16 * duelWx) Fx(9, queen.X + (float)(rng.NextDouble() - 0.5) * 900 * ui, -10 * ui, (float)(rng.NextDouble() - 0.5) * 40 * ui, (50 + (float)rng.NextDouble() * 40) * ui, 14, (2.5f + (float)rng.NextDouble() * 2) * ui);   // violet-tinged snow
                if (rng.NextDouble() < dt * 10 * duelWx) Fx(7, golem.X + (float)(rng.NextDouble() - 0.5) * 700 * ui, Ground - 4 * ui, (float)(rng.NextDouble() - 0.5) * 30 * ui, -(40 + (float)rng.NextDouble() * 60) * ui, 5, (2 + (float)rng.NextDouble() * 2) * ui);   // embers rising
            }
            if (drag)
            {
                if (rng.NextDouble() < dt * 12 * duelWx) Fx(8, (float)rng.NextDouble() * W, -10 * ui, (float)(rng.NextDouble() - 0.5) * 30 * ui, (40 + (float)rng.NextDouble() * 40) * ui, 14, (2 + (float)rng.NextDouble() * 2) * ui);   // blue sparks
                if (t > nextFlash) { nextFlash = t + 2500 + rng.NextDouble() * 4500; flashes.Add(new float[] { (float)rng.NextDouble() * W, 0 }); }   // distant lightning
            }
        }
        void DrawDuelWeather(Graphics g, double t)
        {
            foreach (float[] f in flashes)
            {
                float a = Math.Max(0, 1 - f[1] / 0.5f) * duelWx;
                using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, 0), new PointF(0, H * 0.45f), Color.FromArgb((int)(55 * a), 180, 210, 255), Color.FromArgb(0, 180, 210, 255)))
                    g.FillRectangle(b, 0, 0, W, H * 0.45f);   // the sky lights up faintly
                Random jr = new Random((int)f[0]); PointF[] pts = new PointF[7]; float x = f[0];
                for (int j = 0; j < 7; j++) { pts[j] = new PointF(x, j * H * 0.045f); x += (float)(jr.NextDouble() - 0.5) * 30 * ui; }
                using (Pen p = new Pen(Color.FromArgb((int)(150 * a), 220, 240, 255), 1.4f * ui)) g.DrawLines(p, pts);   // a thin bolt, far away
            }
        }

        // ================================================================ the Yeti's signature moves
        readonly List<float[]> yballs = new List<float[]>();   // x, y, vx, vy, age, life
        readonly List<float[]> roarRings = new List<float[]>(); // x, y, age
        bool StepYetiMove(YetiState y, SnowWindow win, double t, float dt)
        {
            if (y.Move == 0)
            {
                if (y.NextMove == 0) y.NextMove = t + 2500 + rng.NextDouble() * 2000;
                if (t < y.NextMove || win == null) return false;
                y.Move = 1 + rng.Next(3); y.MoveT = t; Snd(y.Move == 3 ? "b-roar" : "b-throw");
            }
            double mt = t - y.MoveT; PointF f = YetiFeet();
            if (y.Move == 1)   // belly slide along the window top, spraying powder, knocking the little snowmen off
            {
                if (mt > 350)
                {
                    y.RX += y.Dir * 380 * ui * dt;
                    for (int k = 0; k < 3; k++) Fx(6, f.X - y.Dir * 30 * BigYetiScale, f.Y - 6 * ui, -y.Dir * (80 + (float)rng.NextDouble() * 220) * ui, -(60 + (float)rng.NextDouble() * 180) * ui, 0.8f, (6 + (float)rng.NextDouble() * 5) * ui);
                    foreach (Tiny m in tinies.ToArray()) if (m.H == y.H && Math.Abs(m.RX - y.RX) < 50 * ui && m.State != 0) PoofTiny(m);
                    if ((int)(mt / 100) != (int)((mt - dt * 1000) / 100)) CrushAt(y.H, y.RX, t);
                }
                if (mt > 1700 || y.RX < 0 || y.RX > win.Rect.Width) EndYetiMove(y, t);
            }
            else if (y.Move == 2)   // a snowball barrage at the camps (or anywhere on the windows)
            {
                for (int k = 0; k < 5; k++)
                {
                    double at = 300 + k * 260;
                    if (mt > at && mt - dt * 1000 <= at)
                    {
                        PointF tgt = PointF.Empty; List<Tiny> targets = new List<Tiny>(); foreach (Tiny m in tinies) if (m.State != 0 && m.H != y.H) targets.Add(m);
                        if (targets.Count > 0) { Tiny m = targets[rng.Next(targets.Count)]; int wi; SnowWindow mw = WinOf(m.H, out wi); if (mw != null) tgt = TinyFeet(m, mw); }
                        if (tgt.IsEmpty) tgt = new PointF((float)rng.NextDouble() * W, Ground - 10 * ui);
                        float sx = f.X + y.Dir * 30 * BigYetiScale, sy = f.Y - 150 * BigYetiScale, T = 0.9f, gr = 900 * ui;
                        yballs.Add(new float[] { sx, sy, (tgt.X - sx) / T, (tgt.Y - 10 * ui - sy - 0.5f * gr * T * T) / T, 0, T + 0.05f });
                        Snd("b-throw");
                    }
                }
                if (mt > 1900) EndYetiMove(y, t);
            }
            else   // the mighty roar: snow shaken off every window
            {
                if (mt > 250 && mt - dt * 1000 <= 250)
                {
                    roarRings.Add(new float[] { f.X, f.Y - 120 * BigYetiScale, 0 });
                    foreach (KeyValuePair<IntPtr, Cap> kv in caps)
                    {
                        Cap c = kv.Value; if (c.H == null) continue;
                        for (int i = 0; i < c.H.Length; i += 6)
                            if (c.H[i] > 1.5f && chunks.Count < 400) { Chunk ch = new Chunk(); ch.X = c.Rect.Left + i; ch.Y = c.Rect.Top - c.H[i]; ch.VX = (float)(rng.NextDouble() - 0.5) * 80 * ui; ch.VY = -(20 + (float)rng.NextDouble() * 80) * ui; ch.S = (2 + (float)rng.NextDouble() * 3) * ui; ch.Life = 2.5f; chunks.Add(ch); }
                        for (int i = 0; i < c.H.Length; i++) c.H[i] = 0;
                    }
                    foreach (SnowWindow w2 in wins) RoarHwnds.Add(w2.Hwnd);   // (they shake only if "Really shakes nearby windows" is chosen)
                }
                if (mt > 1600) EndYetiMove(y, t);
            }
            return true;
        }
        void EndYetiMove(YetiState y, double t) { y.Move = 0; y.NextMove = t + 4000 + rng.NextDouble() * 4000; }
        float YetiPose(YetiState y, double t)   // the angle he's drawn at during a move
        {
            if (y.Move == 0) return 0; double mt = t - y.MoveT;
            if (y.Move == 1) return y.Dir * (float)Math.Min(78, mt / 350 * 78);   // down onto his belly
            if (y.Move == 2) { double ph = ((mt - 300) % 260) / 260; return mt < 300 ? 0 : y.Dir * (ph < 0.4 ? -12 * (float)(ph / 0.4) : -12 + 24 * (float)((ph - 0.4) / 0.6)); }   // wind up, throw
            return -10 * y.Dir + (float)Math.Sin(t / 25) * 3;   // rearing back to roar
        }
        void StepYetiFx(float dt)
        {
            for (int i = yballs.Count - 1; i >= 0; i--)
            {
                float[] b = yballs[i]; b[4] += dt; b[3] += 900 * ui * dt; b[0] += b[2] * dt; b[1] += b[3] * dt;
                if (b[4] > b[5] || b[1] > Ground)
                {
                    Burst(b[0], Math.Min(b[1], Ground - 4 * ui), 12 * ui, 0); Snd("b-splat");
                    foreach (Tiny m in tinies.ToArray()) { int wi; SnowWindow mw = WinOf(m.H, out wi); if (mw != null && m.State != 0) { PointF tf = TinyFeet(m, mw); if (Math.Abs(tf.X - b[0]) < 30 * ui && Math.Abs(tf.Y - b[1]) < 40 * ui) PoofTiny(m); } }
                    yballs.RemoveAt(i);
                }
            }
            for (int i = roarRings.Count - 1; i >= 0; i--) { roarRings[i][2] += dt; if (roarRings[i][2] > 1.1f) roarRings.RemoveAt(i); }
        }
        void DrawYetiFx(Graphics g)
        {
            foreach (float[] r in roarRings)   // a ring of powder snow bursting out from his roar
            {
                float k = r[2] / 1.1f, rad = 700 * ui * k, a = 1 - k;
                using (Pen p = new Pen(Color.FromArgb((int)(170 * a), 240, 246, 255), 16 * ui * a + 2)) g.DrawEllipse(p, r[0] - rad, r[1] - rad * 0.6f, rad * 2, rad * 1.2f);
                GlowSprite.Draw(g, r[0], r[1], 90 * ui * (1 - k * 0.5f), 235, 244, 255, 0.5f * a);
            }
            foreach (float[] b in yballs)
            {
                GlowSprite.Draw(g, b[0] - b[2] * 0.03f, b[1] - b[3] * 0.03f, 16 * ui, 230, 240, 255, 0.4f);
                using (SolidBrush w = new SolidBrush(Color.FromArgb(255, 248, 250, 255))) g.FillEllipse(w, b[0] - 11 * ui, b[1] - 11 * ui, 22 * ui, 22 * ui);
                using (SolidBrush s = new SolidBrush(Color.FromArgb(120, 170, 186, 215))) g.FillEllipse(s, b[0] - 3 * ui, b[1] + 1 * ui, 13 * ui, 9 * ui);
            }
        }

        // ================================================================ runes
        public List<PointF> RuneTrail;
        List<PointF> runeFlash; string runeKind; double runeFlashT;
        public void RuneDone(string kind, List<PointF> pts, double t)
        {
            t = nowT;   // (the world's own clock, which its drawing uses)
            RuneTrail = null; runeFlash = pts; runeKind = kind; runeFlashT = t;
            if (kind == "square") { Command("brawl", t); banner = "A square: the four-way brawl!"; }
            else if (kind == "circle") { Command("boss", t); banner = "A circle: the golem and the queen!"; }
            else if (kind == "zigzag") { Command("duel", t); banner = "A zigzag: the dragons!"; }
            else if (kind == "peak") { Command("yeti", t); banner = "A peak: the Yeti!"; }
            if (kind != null) { bannerUntil = t + 2200; Snd("b-spell"); }
        }
        void DrawRunes(Graphics g, double t)
        {
            if (RuneTrail != null && RuneTrail.Count > 1)
            {
                PointF[] arr = RuneTrail.ToArray();
                using (Pen p0 = new Pen(Color.FromArgb(70, 170, 210, 255), 12 * ui)) { p0.LineJoin = LineJoin.Round; p0.StartCap = LineCap.Round; p0.EndCap = LineCap.Round; g.DrawLines(p0, arr); }
                using (Pen p1 = new Pen(Color.FromArgb(240, 235, 246, 255), 3 * ui)) { p1.LineJoin = LineJoin.Round; g.DrawLines(p1, arr); }
                GlowSprite.Draw(g, arr[arr.Length - 1].X, arr[arr.Length - 1].Y, 16 * ui, 200, 230, 255, 0.9f);
            }
            if (runeFlash != null && runeFlash.Count > 1)
            {
                float k = (float)((t - runeFlashT) / 1100.0); if (k > 1) { runeFlash = null; return; }
                float a = 1 - k; Color c = runeKind == "circle" ? Color.FromArgb(190, 140, 255) : runeKind == "zigzag" ? Color.FromArgb(150, 220, 255) : runeKind == "peak" ? Color.FromArgb(225, 240, 255) : Color.FromArgb(150, 150, 165);
                PointF[] arr = runeFlash.ToArray(); float wid = runeKind != null ? 1 + k * 1.5f : 1;
                using (Pen p0 = new Pen(Color.FromArgb((int)(110 * a), c), 18 * ui * wid)) { p0.LineJoin = LineJoin.Round; g.DrawLines(p0, arr); }
                using (Pen p1 = new Pen(Color.FromArgb((int)(255 * a), 255, 255, 255), 3 * ui)) { p1.LineJoin = LineJoin.Round; g.DrawLines(p1, arr); }
                if (runeKind != null) foreach (PointF p in arr) if (rng.NextDouble() < 0.06) GlowSprite.Draw(g, p.X, p.Y, 10 * ui, c.R, c.G, c.B, a);
            }
        }
    }

    // reads the rune you draw while holding Ctrl+Shift, and recognises it when you let go
    static class RuneInput
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        static bool Held(int vk) { try { return (GetAsyncKeyState(vk) & 0x8000) != 0; } catch { return false; } }
        static readonly List<Point> pts = new List<Point>(); static bool drawing; static float moved;
        public static void Update(SnowWorld w, Point mouse, double t, bool enabled)
        {
            bool held = enabled && Held(0x11) && Held(0x10);   // Ctrl and Shift
            if (held)
            {
                if (!drawing) { drawing = true; pts.Clear(); moved = 0; }
                if (pts.Count == 0 || Math.Abs(pts[pts.Count - 1].X - mouse.X) + Math.Abs(pts[pts.Count - 1].Y - mouse.Y) > 4)
                {
                    if (pts.Count > 0) moved += Math.Abs(pts[pts.Count - 1].X - mouse.X) + Math.Abs(pts[pts.Count - 1].Y - mouse.Y);
                    if (pts.Count < 600) pts.Add(mouse);
                }
                w.RuneTrail = moved > 40 ? Local(w) : null;   // only once you're clearly drawing (Ctrl+Shift shortcuts leave no trail)
            }
            else if (drawing)
            {
                drawing = false;
                if (moved > 40) w.RuneDone(Recognize(pts), Local(w), t); else w.RuneTrail = null;
                pts.Clear();
            }
        }
        static List<PointF> Local(SnowWorld w) { List<PointF> l = new List<PointF>(); foreach (Point p in pts) l.Add(new PointF(p.X - w.Screen.X, p.Y - w.Screen.Y)); return l; }

        // a circle, a zigzag or a peak (or nothing)
        public static string Recognize(List<Point> raw)
        {
            if (raw.Count < 8) return null;
            List<PointF> p = new List<PointF>(); p.Add(raw[0]);   // evenly spaced, about 10 px apart
            for (int i = 1; i < raw.Count; i++) { PointF a = p[p.Count - 1]; float dx = raw[i].X - a.X, dy = raw[i].Y - a.Y; if (dx * dx + dy * dy >= 100) p.Add(raw[i]); }
            if (p.Count < 8) return null;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue; int top = 0;
            for (int i = 0; i < p.Count; i++) { minX = Math.Min(minX, p[i].X); maxX = Math.Max(maxX, p[i].X); maxY = Math.Max(maxY, p[i].Y); if (p[i].Y < minY) { minY = p[i].Y; top = i; } }
            float w = maxX - minX, h = maxY - minY, size = Math.Max(w, h); if (size < 60) return null;
            PointF s = p[0], e = p[p.Count - 1]; float close = (float)Math.Sqrt((s.X - e.X) * (s.X - e.X) + (s.Y - e.Y) * (s.Y - e.Y));
            double turn = 0; for (int i = 2; i < p.Count; i++) { double a1 = Math.Atan2(p[i - 1].Y - p[i - 2].Y, p[i - 1].X - p[i - 2].X), a2 = Math.Atan2(p[i].Y - p[i - 1].Y, p[i].X - p[i - 1].X), d = a2 - a1; while (d > Math.PI) d -= 2 * Math.PI; while (d < -Math.PI) d += 2 * Math.PI; turn += d; }
            if (close < 0.35f * size && Math.Abs(turn) > 4.4 && w > 0.4f * size && h > 0.4f * size)
            {
                int corners = 0, last = -10;   // a square turns at sharp corners; a circle turns smoothly
                for (int i = 3; i < p.Count - 3; i++)
                {
                    double a1 = Math.Atan2(p[i].Y - p[i - 3].Y, p[i].X - p[i - 3].X), a2 = Math.Atan2(p[i + 3].Y - p[i].Y, p[i + 3].X - p[i].X), dd = a2 - a1;
                    while (dd > Math.PI) dd -= 2 * Math.PI; while (dd < -Math.PI) dd += 2 * Math.PI;
                    if (Math.Abs(dd) > 1.2 && i - last > 4) { corners++; last = i; }
                }
                return corners >= 3 && corners <= 5 ? "square" : "circle";
            }
            int rev = 0, sign = 0; float acc = 0;   // how many times it turns between going up and going down
            for (int i = 1; i < p.Count; i++)
            {
                acc += p[i].Y - p[i - 1].Y;
                if (Math.Abs(acc) > Math.Max(8, h * 0.15f)) { int sg = Math.Sign(acc); if (sign != 0 && sg != sign) rev++; sign = sg; acc = 0; }
            }
            float net = 0, path = 0; for (int i = 1; i < p.Count; i++) { net += p[i].X - p[i - 1].X; path += Math.Abs(p[i].X - p[i - 1].X); }   // a zigzag travels steadily one way across; a scribble wanders back and forth
            if (rev >= 3 && Math.Abs(e.X - s.X) > 0.5f * w && Math.Abs(net) > 0.6f * path) return "zigzag";
            float rel = top / (float)(p.Count - 1);
            if (rev >= 1 && rev <= 2 && rel > 0.2f && rel < 0.8f && s.Y - minY > 0.4f * h && e.Y - minY > 0.4f * h && w > 0.4f * h) return "peak";
            return null;
        }
    }
}
