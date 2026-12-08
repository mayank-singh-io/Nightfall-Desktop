// Atmosphere moves: each big fighter can take over the whole sky for about seven seconds.
//   golem:  1 ash storm, 2 heat wave (the snow on your windows melts and drips)
//   queen:  3 eclipse, 4 frozen time (every snowflake stops in mid-air)
//   dragon: 5 blue inferno, 6 aurora of fire
//   wyrm:   7 tempest, 8 whiteout
// It's painted around your open windows, never over them, so whatever you're working on stays readable.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        const double AtmosLen = 7000;
        int atmosKind; double atmosT0, nextAtmos = 1e18, atmosTick, nextBolt; object atmosBy;
        public bool TimeFrozen { get { return atmosKind == 4 && AtmosA > 0.25f; } }
        float AtmosA   // how strong it is right now: sweeps in, holds, clears
        {
            get
            {
                if (atmosKind == 0) return 0; double k = nowT - atmosT0;
                if (k < 800) return (float)(k / 800); if (k > AtmosLen - 1400) return (float)Math.Max(0, (AtmosLen - k) / 1400); return 1;
            }
        }
        static readonly string[] AtmosNames = { "", "The ice golem calls an ash storm!", "The ice golem brings a heat wave!", "The snow queen darkens the sky: an eclipse!", "The snow queen freezes time!", "The frost dragon sets the sky ablaze!", "The frost dragon weaves an aurora of fire!", "The ice wyrm calls a tempest!", "The ice wyrm brings a whiteout!" };
        bool StartAtmos(int kind, object by, double t)
        {
            if (atmosKind != 0 || dom != null || fin != null) return false;   // (not while a domain holds the sky)
            atmosKind = kind; atmosT0 = t; atmosBy = by; atmosTick = t + 1500; nextBolt = t + 900;
            banner = AtmosNames[kind]; bannerUntil = t + 3000; Snd(kind == 7 ? "b-boom" : kind == 3 || kind == 4 ? "b-spell" : "b-roar");
            return true;
        }
        void ResetAtmosTimer(double t) { nextAtmos = t + 9000 + rng.NextDouble() * 5000; }

        void StepAtmos(double t, float dt)
        {
            if (atmosKind == 0) return;
            bool performerGone = (atmosBy is Duelist && (!duelists.Contains((Duelist)atmosBy) || ((Duelist)atmosBy).Leaving)) || (atmosBy is Drake && !drakes.Contains((Drake)atmosBy));
            if (t - atmosT0 > AtmosLen || (performerGone && t - atmosT0 < AtmosLen - 1400)) { if (performerGone && t - atmosT0 < AtmosLen - 1400) atmosT0 = t - (AtmosLen - 1400); else { atmosKind = 0; atmosBy = null; ResetAtmosTimer(t); return; } }
            float a = AtmosA;
            // the performer keeps hurting its rival while the sky is theirs
            if (t > atmosTick && a > 0.8f)
            {
                atmosTick = t + 1500;
                Duelist bd = atmosBy as Duelist; if (bd != null) { Duelist f = Foe(bd); if (f != null) HurtDuelist(f, 1, 0, t); }
                Drake dr = atmosBy as Drake; if (dr != null) foreach (Drake o in drakes) if (o != dr && nowT - o.LastHurt > 200) { o.Hp -= 1; o.Flinch = 0.6f; o.LastHurt = nowT; }
            }
            switch (atmosKind)
            {
                case 1:   // ash storm: ash everywhere, embers rising
                    for (int k = 0; k < 4; k++) if (rng.NextDouble() < a) Fx(10, (float)rng.NextDouble() * W, -10 * ui, (float)(rng.NextDouble() - 0.3) * 60 * ui, (50 + (float)rng.NextDouble() * 60) * ui, 12, (2 + (float)rng.NextDouble() * 3) * ui);
                    if (rng.NextDouble() < a * 0.6) Fx(7, (float)rng.NextDouble() * W, Ground - 4 * ui, (float)(rng.NextDouble() - 0.5) * 40 * ui, -(60 + (float)rng.NextDouble() * 90) * ui, 4, 3 * ui);
                    break;
                case 2:   // heat wave: the window snow melts and drips
                    foreach (KeyValuePair<IntPtr, Cap> kv in caps)
                    {
                        Cap c = kv.Value; if (c.H == null) continue;
                        for (int i = 0; i < c.H.Length; i++) c.H[i] = Math.Max(0, c.H[i] - dt * 6 * ui * a);
                        if (c.H.Length > 0 && rng.NextDouble() < dt * 10 * a) { int i = rng.Next(c.H.Length); if (!Covered(c.Rect.Left + i, c.Rect.Top + 2, wins.Count)) Fx(11, c.Rect.Left + i, c.Rect.Top + 2, 0, 60 * ui, 1.4f, 3 * ui); }
                    }
                    break;
                case 4:   // frozen time: the golem can't move while it lasts
                    foreach (Duelist d in duelists) if (d != atmosBy && a > 0.25f) { d.FrozenUntil = Math.Max(d.FrozenUntil, t + 300); d.Move = 0; }
                    break;
                case 5:   // blue inferno: blue embers raining down
                    if (rng.NextDouble() < a) Fx(14, (float)rng.NextDouble() * W, -10 * ui, (float)(rng.NextDouble() - 0.5) * 50 * ui, (160 + (float)rng.NextDouble() * 160) * ui, 6, (3.5f + (float)rng.NextDouble() * 3) * ui);   // (fewer, faster embers)
                    break;
                case 7:   // tempest: lightning now and then, lighting up everything
                    if (t > nextBolt && a > 0.6f) { nextBolt = t + 700 + rng.NextDouble() * 1300; flashes.Add(new float[] { (float)rng.NextDouble() * W, 0, 1 }); Snd("b-boom"); }
                    break;
            }
        }

        // drawn behind the fighters: the sky's new colour and shapes, painted around your windows
        void DrawAtmosBack(Graphics g, double t)
        {
            if (atmosKind == 0) return; float a = AtmosA; if (a <= 0.01f) return;
            Region keep = g.Clip; Region rg = new Region(new RectangleF(0, 0, W, H));   // (Clip already hands back a copy; cloning it again leaked one)
            foreach (SnowWindow w in wins) rg.Exclude(w.Rect);
            g.Clip = rg;
            switch (atmosKind)
            {
                case 1:   // ash storm: a deep ember-red sky, the ground glowing like lava
                    Wash(g, Color.FromArgb((int)(170 * a), 40, 6, 6), Color.FromArgb((int)(140 * a), 150, 50, 10));
                    using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, Ground - 160 * ui), new PointF(0, Ground), Color.FromArgb(0, 255, 110, 20), Color.FromArgb((int)(170 * a), 255, 120, 30))) g.FillRectangle(b, 0, Ground - 160 * ui, W, 160 * ui);
                    break;
                case 2:   // heat wave: an orange haze, the air shimmering upward
                    Wash(g, Color.FromArgb((int)(90 * a), 255, 150, 50), Color.FromArgb((int)(130 * a), 255, 120, 30));
                    for (int j = 0; j < 9; j++)
                    {
                        float y0 = (float)((Ground - ((t / 6 + j * 120 * ui) % (Ground + 60 * ui)))); PointF[] wave = new PointF[24];
                        for (int k = 0; k < 24; k++) { float x = k * W / 23f; wave[k] = new PointF(x, y0 + (float)Math.Sin(x / (60 * ui) + t / 300 + j) * 8 * ui); }
                        using (Pen p = new Pen(Color.FromArgb((int)(45 * a), 255, 230, 200), 10 * ui)) g.DrawCurve(p, wave);
                    }
                    break;
                case 3:   // eclipse: everything darkens, a black moon with a violet corona, violet auroras
                    {
                        Wash(g, Color.FromArgb((int)(200 * a), 6, 4, 16), Color.FromArgb((int)(170 * a), 10, 6, 24));
                        for (int j = 0; j < 3; j++)
                        {
                            PointF[] rib = new PointF[30]; for (int k = 0; k < 30; k++) { float x = k * W / 29f; rib[k] = new PointF(x, H * (0.14f + j * 0.07f) + (float)Math.Sin(x / (180 * ui) + t / (900 + j * 200) + j * 2) * 45 * ui); }
                            using (Pen p0 = new Pen(Color.FromArgb((int)(60 * a), j == 1 ? 80 : 160, j == 1 ? 220 : 90, 255), 46 * ui)) g.DrawCurve(p0, rib);
                            using (Pen p1 = new Pen(Color.FromArgb((int)(110 * a), j == 1 ? 140 : 200, j == 1 ? 240 : 150, 255), 10 * ui)) g.DrawCurve(p1, rib);
                        }
                        float mx = W * 0.82f, my = H * 0.2f, r = 70 * ui;
                        GlowSprite.Draw(g, mx, my, r * 2.6f, 170, 110, 255, 0.7f * a);   // the corona
                        using (Pen ring = new Pen(Color.FromArgb((int)(255 * a), 230, 210, 255), 3 * ui)) g.DrawEllipse(ring, mx - r, my - r, r * 2, r * 2);
                        using (SolidBrush moon = new SolidBrush(Color.FromArgb((int)(255 * a), 4, 2, 10))) g.FillEllipse(moon, mx - r + 1, my - r + 1, r * 2 - 2, r * 2 - 2);
                        break;
                    }
                case 4:   // frozen time: colours drain to cold violet, frost creeps in from the corners
                    Wash(g, Color.FromArgb((int)(140 * a), 70, 60, 120), Color.FromArgb((int)(140 * a), 90, 80, 140));
                    foreach (PointF c in new[] { new PointF(0, 0), new PointF(W, 0), new PointF(0, Ground), new PointF(W, Ground) }) GlowSprite.Draw(g, c.X, c.Y, 260 * ui, 220, 210, 255, 0.55f * a);
                    break;
                case 5:   // blue inferno: the whole sky blazes cobalt
                    Wash(g, Color.FromArgb((int)(190 * a), 14, 30, 120), Color.FromArgb((int)(120 * a), 50, 110, 255));
                    using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, Ground - 220 * ui), new PointF(0, Ground), Color.FromArgb(0, 80, 140, 255), Color.FromArgb((int)(150 * a), 120, 180, 255))) g.FillRectangle(b, 0, Ground - 220 * ui, W, 220 * ui);
                    break;
                case 6:   // aurora of fire: ribbons of blue flame across a darkened sky
                    Wash(g, Color.FromArgb((int)(150 * a), 4, 8, 26), Color.FromArgb((int)(110 * a), 8, 14, 40));
                    for (int j = 0; j < 4; j++)   // smooth ribbons of flame (cheap strokes), with flickering flames at intervals
                    {
                        PointF[] rib = new PointF[24];
                        for (int k = 0; k < 24; k++) { float x = k * W / 23f; rib[k] = new PointF(x, H * (0.1f + j * 0.08f) + (float)Math.Sin(x / (200 * ui) + t / (700 + j * 150) + j * 1.7) * 50 * ui); }
                        int cr = j % 2 == 0 ? 80 : 130, cg = j % 2 == 0 ? 150 : 210;
                        using (Pen p0 = new Pen(Color.FromArgb((int)(70 * a), cr, cg, 255), 54 * ui)) g.DrawCurve(p0, rib);
                        using (Pen p1 = new Pen(Color.FromArgb((int)(120 * a), cr, cg, 255), 20 * ui)) g.DrawCurve(p1, rib);
                        using (Pen p2 = new Pen(Color.FromArgb((int)(220 * a), 225, 242, 255), 4 * ui)) g.DrawCurve(p2, rib);
                        for (int k = 1; k < 23; k += 3) { float fl = 0.7f + 0.3f * (float)Math.Sin(t / 90 + k * 1.3 + j); GlowSprite.Draw(g, rib[k].X, rib[k].Y - 6 * ui * fl, 22 * ui * fl, cr, cg, 255, 0.6f * a); }
                    }
                    break;
                case 7:   // tempest: a storm-dark sky, clouds rolling in along the top
                    Wash(g, Color.FromArgb((int)(170 * a), 12, 14, 24), Color.FromArgb((int)(120 * a), 30, 34, 48));
                    for (int j = 0; j < 14; j++)
                    {
                        float x = (float)(((j * 220 * ui + t / 5) % (W + 400 * ui)) - 200 * ui), y = (20 + (j % 3) * 30) * ui, r = (90 + (j % 4) * 30) * ui;
                        using (SolidBrush c = new SolidBrush(Color.FromArgb((int)(220 * a), 26, 28, 40))) g.FillEllipse(c, x - r, y - r * 0.55f, r * 2, r * 1.1f);
                    }
                    break;
                case 8:   // whiteout: a light haze behind the wall of snow
                    Wash(g, Color.FromArgb((int)(60 * a), 235, 240, 250), Color.FromArgb((int)(60 * a), 235, 240, 250));
                    break;
            }
            g.Clip = keep; rg.Dispose(); keep.Dispose();
        }
        // drawn in front: the things that fly past (sleet, the wall of snow, lightning)
        void DrawAtmosFront(Graphics g, double t)
        {
            if (atmosKind == 0) return; float a = AtmosA; if (a <= 0.01f) return;
            Region keep = g.Clip; Region rg = new Region(new RectangleF(0, 0, W, H));   // (Clip already hands back a copy; cloning it again leaked one)
            foreach (SnowWindow w in wins) rg.Exclude(w.Rect);
            g.Clip = rg;
            if (atmosKind == 7)   // sideways sleet, and lightning lighting everything up
            {
                Random jr = new Random((int)(t / 40));
                using (Pen p = new Pen(Color.FromArgb((int)(170 * a), 200, 215, 240), 1.6f * ui))
                    for (int k = 0; k < 70; k++) { float x = (float)jr.NextDouble() * W, y = (float)jr.NextDouble() * Ground; g.DrawLine(p, x, y, x - 44 * ui, y + 15 * ui); }   // (fewer, longer streaks: just as stormy, far lighter)
                foreach (float[] f in flashes) if (f.Length > 2 && f[1] < 0.25f)
                {
                    float fa = (1 - f[1] / 0.25f) * a;
                    using (SolidBrush w = new SolidBrush(Color.FromArgb((int)(110 * fa), 230, 240, 255))) g.FillRectangle(w, 0, 0, W, H);
                    Random br = new Random((int)f[0]); List<PointF> bolt = new List<PointF>(); float x = f[0];
                    for (float y = 0; y < Ground * 0.8f; y += 40 * ui) { bolt.Add(new PointF(x, y)); x += (float)(br.NextDouble() - 0.5) * 70 * ui; }
                    if (bolt.Count > 1) { using (Pen p1 = new Pen(Color.FromArgb((int)(120 * fa), 150, 200, 255), 12 * ui)) g.DrawLines(p1, bolt.ToArray()); using (Pen p2 = new Pen(Color.FromArgb((int)(255 * fa), 250, 252, 255), 3 * ui)) g.DrawLines(p2, bolt.ToArray()); }
                }
            }
            if (atmosKind == 8)   // a wall of snow sweeping across the whole desktop
            {
                float p = (float)Math.Min(1, (nowT - atmosT0) / AtmosLen), cx = W * (-0.35f + 1.7f * p), half = W * 0.32f;
                using (LinearGradientBrush b = new LinearGradientBrush(new PointF(cx - half, 0), new PointF(cx + half, 0), Color.FromArgb(0, 245, 248, 255), Color.FromArgb(0, 245, 248, 255)))
                {
                    ColorBlend cb = new ColorBlend(3); cb.Colors = new[] { Color.FromArgb(0, 245, 248, 255), Color.FromArgb((int)(235 * a), 245, 248, 255), Color.FromArgb(0, 245, 248, 255) }; cb.Positions = new[] { 0f, 0.5f, 1f }; b.InterpolationColors = cb;
                    g.FillRectangle(b, cx - half, 0, half * 2, H);
                }
                Random jr = new Random((int)(t / 50));
                using (SolidBrush s = new SolidBrush(Color.FromArgb((int)(230 * a), 255, 255, 255)))
                    for (int k = 0; k < 220; k++) { float x = cx + (float)(jr.NextDouble() - 0.5) * half * 2.4f, y = (float)jr.NextDouble() * H, r = (1.5f + (float)jr.NextDouble() * 3) * ui; g.FillEllipse(s, x - r, y - r, r * 2, r * 2); }
            }
            g.Clip = keep; rg.Dispose(); keep.Dispose();
        }
        void Wash(Graphics g, Color top, Color bottom)   // a full-sky gradient
        {
            using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, -1), new PointF(0, H + 1), top, bottom)) g.FillRectangle(b, 0, 0, W, H);
        }
        bool IsAtmosPerformer(object o) { return atmosKind != 0 && atmosBy == o; }
    }
}
