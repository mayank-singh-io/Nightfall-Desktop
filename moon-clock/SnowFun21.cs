// Ultimate moves: a few seconds of spectacle that fill the screen. One at a time; each fighter uses one as often as
// its cooldown allows (about every 25–35 s), and R fires it when you're in control.
//   golem:  1 titan, 2 mountain fall, 3 black hole meteor     queen: 4 glacier, 5 spectral dragon
//   dragon: 6 supernova, 7 comet dive                          wyrm:  8 lightning cage, 9 maelstrom
// The black hole pulls in glowing echoes of your desktop icons; your real icons are never touched.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        class Ult { public int Kind; public double T0; public object By, Foe; public float X, Y, TX, TY, Mass; public bool Hit, Mid; public List<float[]> Bits = new List<float[]>(); }
        Ult ult; float shakeAmp; double shakeUntil; float flashA; Color flashC = Color.White;
        static readonly double[] UltLen = { 0, 7000, 3600, 6400, 4200, 3200, 3600, 3400, 3200, 4500 };
        static readonly string[] UltNames = { "", "The ice golem becomes a TITAN!", "The ice golem brings down a MOUNTAIN!", "The ice golem hurls a GRAVITY ORB!", "The snow queen raises a GLACIER!", "The snow queen summons a SPECTRAL DRAGON!", "The frost dragon goes SUPERNOVA!", "The frost dragon becomes a COMET!", "The ice wyrm forges a LIGHTNING CAGE!", "The ice wyrm opens a MAELSTROM!" };
        int PickUlt(object by)
        {
            Duelist d = by as Duelist; Drake k = by as Drake;
            if (d != null) return d.Kind == 0 ? 1 + rng.Next(3) : 4 + rng.Next(2);
            return k.Kind == 0 ? 6 + rng.Next(2) : 8 + rng.Next(2);
        }
        bool StartUlt(object by, object foe, double t)
        {
            if (ult != null || foe == null || fin != null) return false;   // (not during a finisher)
            ult = new Ult(); ult.Kind = PickUlt(by); ult.T0 = t; ult.By = by; ult.Foe = foe;
            banner = UltNames[ult.Kind]; bannerUntil = t + 3000; Snd(ult.Kind == 8 || ult.Kind == 9 ? "b-boom" : ult.Kind == 4 || ult.Kind == 5 || ult.Kind == 3 ? "b-spell" : "b-roar");
            PointF fp = FoePoint(foe);
            if (ult.Kind == 3) { Duelist gb = (Duelist)by; ult.X = Math.Max(320 * ui, Math.Min(W - 320 * ui, (gb.X + fp.X) / 2)); ult.Y = Math.Max(H * 0.27f, 300 * ui); SpawnEchoes(); }   // between the two of them, with room to grow
            if (ult.Kind == 2) { ult.X = fp.X; ult.Y = -200 * ui; }
            if (ult.Kind == 4) { Duelist q = by as Duelist; ult.X = q.X; ult.TX = fp.X > q.X ? 1 : -1; }
            if (ult.Kind == 5) { Duelist q = by as Duelist; ult.TX = fp.X > q.X ? 1 : -1; ult.X = ult.TX > 0 ? -700 * ui : W + 700 * ui; ult.Y = Ground - 420 * ui; }
            if (ult.Kind == 6) { Drake k = (Drake)by; ult.X = k.X; ult.Y = k.Y; }
            if (ult.Kind == 7) { Drake k = (Drake)by; ult.X = k.X; ult.Y = k.Y; }
            return true;
        }
        PointF FoePoint(object o)
        {
            Duelist d = o as Duelist; if (d != null) return new PointF(d.X, d.Y - DuelH(d.Kind) * 0.5f);
            Drake k = o as Drake; if (k != null) return new PointF(k.X, k.Y - 150 * DrakeScale / 0.42f);
            return new PointF(W / 2, Ground);
        }
        void UltDamage(object foe, int dmg, float push)
        {
            Duelist d = foe as Duelist; if (d != null) { HurtDuelist(d, dmg, push, nowT); return; }
            Drake k = foe as Drake; if (k != null && drakes.Contains(k)) { k.Hp -= dmg; k.Flinch = 1; k.LastHurt = nowT; k.VX += push; }
        }
        void Shake(float amp, double ms) { shakeAmp = Math.Max(shakeAmp, amp); shakeUntil = Math.Max(shakeUntil, nowT + ms); }
        void Flash(Color c, float a) { flashC = c; flashA = Math.Max(flashA, a); }
        void Explode(float x, float y, float size, bool fire)   // a huge blast: rocks and embers (or blue fire), a ring, fissures, a shake
        {
            if (fire) { FxBurst(0, x, y, 50, 620 * ui * size, 1.3f, 7 * ui); FxBurst(1, x, y, 22, 560 * ui * size, 1.5f, 9 * ui); fissures.Add(new float[] { x - 700 * ui * size, x + 700 * ui * size, 0 }); Flash(Color.FromArgb(255, 220, 160), 0.75f); }
            else { FxBurst(3, x, y, 28, 640 * ui * size, 0.9f, 30 * ui); FxBurst(4, x, y, 14, 700 * ui * size, 0.4f, 20 * ui); Flash(Color.FromArgb(210, 235, 255), 0.85f); }   // (fewer, bigger flames: just as bright, much lighter)
            ult.Bits.Add(new float[] { x, y, (float)(nowT - ult.T0), size, fire ? 1 : 0, -1 });   // the blast ring (marked by -1)
            Shake(26 * ui * size, 1300); Snd("b-boom");
        }
        // glowing echoes of your desktop icons, which the black hole pulls in (your real icons stay put)
        void SpawnEchoes()
        {
            foreach (Rectangle r in Blocks()) if (ult.Bits.Count < 80) ult.Bits.Add(new float[] { r.X + r.Width / 2f, r.Y + r.Height / 2f, 700 + (float)(rng.NextDouble() * 1400), r.Width, r.Height, 1 });   // x, y, delay, w, h, kind 1 = icon echo
            foreach (KeyValuePair<IntPtr, Cap> kv in caps)
            {
                Cap c = kv.Value; if (c.H == null) continue;
                for (int i = 0; i < c.H.Length; i += 40) if (c.H[i] > 2 && ult.Bits.Count < 160) { ult.Bits.Add(new float[] { c.Rect.Left + i, c.Rect.Top - c.H[i], 700 + (float)(rng.NextDouble() * 1800), 10, 10, 2 }); c.H[i] = 0; }   // kind 2 = window snow
            }
        }

        void StepUlt(double t, float dt)
        {
            flashA = Math.Max(0, flashA - dt * 1.4f);
            if (ult == null) return;
            double k = t - ult.T0; Ult u = ult;
            bool byGone = (u.By is Duelist && (!duelists.Contains((Duelist)u.By) || ((Duelist)u.By).Leaving)) || (u.By is Drake && !drakes.Contains((Drake)u.By));
            bool foeGone = (u.Foe is Duelist && (!duelists.Contains((Duelist)u.Foe) || ((Duelist)u.Foe).Leaving)) || (u.Foe is Drake && !drakes.Contains((Drake)u.Foe));
            if (k > UltLen[u.Kind] || byGone) { EndUlt(t); return; }
            PointF fp = FoePoint(u.Foe);
            switch (u.Kind)
            {
                case 1:   // titan: he grows, rocks fly up to armour him, every stomp thrusts stone pillars out of the ground
                    {
                        Duelist g = (Duelist)u.By; double len = UltLen[1];
                        g.Scale = k < 900 ? 1 + (float)(k / 900) * 0.6f : k > len - 800 ? 1 + (float)((len - k) / 800) * 0.6f : 1.6f;
                        if (k < 900 && rng.NextDouble() < 0.7) u.Bits.Add(new float[] { g.X + (float)(rng.NextDouble() - 0.5) * 700 * ui, Ground - 4 * ui, (float)k, (20 + (float)rng.NextDouble() * 30) * ui, 1 + rng.Next(3), 5, 600 + (float)rng.NextDouble() * 300, (float)rng.NextDouble() * 360, 1 });   // armour, flying to him
                        if (k > 1000 && k < len - 800 && (int)((k - 1000) / 900) != (int)((k - dt * 1000 - 1000) / 900))
                        {
                            Shake(16 * ui, 450); Snd("b-stomp"); fissures.Add(new float[] { g.X - 560 * ui, g.X + 560 * ui, 0 });
                            for (int side = -1; side <= 1; side += 2) for (int j = 1; j <= 3; j++) u.Bits.Add(new float[] { g.X + side * (j * 150 + 40 + (float)rng.NextDouble() * 30) * ui, (170 + 70 * (3 - j) + (float)rng.NextDouble() * 60) * ui, (float)k + j * 90, (64 + (float)rng.NextDouble() * 26) * ui, side, 6 });   // stone pillars
                            FxBurst(1, g.X, Ground - 6 * ui, 10, 400 * ui, 1.1f, 9 * ui); FxBurst(0, g.X, Ground - 6 * ui, 16, 340 * ui, 0.9f, 5 * ui);
                            if (!foeGone && Math.Abs(fp.X - g.X) < 620 * ui) UltDamage(u.Foe, 2, Math.Sign(fp.X - g.X) * 300 * ui);
                        }
                        break;
                    }
                case 2:   // mountain fall: a colossal burning boulder plunges onto the queen
                    if (!u.Hit)
                    {
                        float p = (float)Math.Min(1, k / 2000.0); u.Y = -240 * ui + (Ground - 150 * ui + 240 * ui) * p * p; u.X += (fp.X - u.X) * Math.Min(1, dt * 1.5f);
                        for (int j = 0; j < 2; j++) Fx(0, u.X + (float)(rng.NextDouble() - 0.5) * 220 * ui, u.Y - 150 * ui, 0, -260 * ui, 0.9f, 8 * ui);
                        if (rng.NextDouble() < 0.7) Fx(15, u.X + (float)(rng.NextDouble() - 0.5) * 160 * ui, u.Y - 200 * ui, 0, -120 * ui, 2.2f, 50 * ui);   // smoke
                        if (p >= 1) { u.Hit = true; Explode(u.X, Ground - 40 * ui, 1.35f, true); if (!foeGone && Math.Abs(fp.X - u.X) < 380 * ui) UltDamage(u.Foe, 10, Math.Sign(fp.X - u.X) * 500 * ui); }
                    }
                    break;
                case 3:   // the gravity orb: up into the sky, ripping rock out of the ground into a colossal sphere, then down
                    {
                        if (k >= 700 && k < 3600)
                        {
                            if (rng.NextDouble() < 0.85)   // a chunk of ground torn up
                            {
                                float sx = rng.NextDouble() < 0.6 ? u.X + (float)(rng.NextDouble() - 0.5) * 1200 * ui : (float)rng.NextDouble() * W;
                                u.Bits.Add(new float[] { sx, Ground - 4 * ui, (float)k, (22 + (float)rng.NextDouble() * 48) * ui, 1 + rng.Next(3), 5, 900 + (float)rng.NextDouble() * 700, (float)rng.NextDouble() * 360, 0 });
                                FxBurst(15, sx, Ground - 8 * ui, 2, 80 * ui, 1.2f, 26 * ui); if (rng.NextDouble() < 0.4) FxBurst(1, sx, Ground - 6 * ui, 2, 200 * ui, 0.9f, 5 * ui);
                            }
                            for (int i = 0; i < fx.Length; i++) { float dx = u.X - fx[i], dy = u.Y - fy[i], d = (float)Math.Sqrt(dx * dx + dy * dy) + 1; if (d < 900 * ui) { fx[i] += dx / d * 260 * ui * dt + dy / d * 180 * ui * dt; fy[i] += dy / d * 260 * ui * dt - dx / d * 180 * ui * dt; if (d < UltR(u)) { fy[i] = -10 * ui; fx[i] = (float)rng.NextDouble() * W; } } }
                            if (rng.NextDouble() < 0.05) Shake(5 * ui, 200);
                        }
                        foreach (float[] c in u.Bits) if (c[5] == 5 && c[8] == 0 && c[2] >= 0 && k - c[2] >= c[6]) { u.Mass += c[3] / ui; c[2] = -1; }   // stuck to the sphere
                        if (k >= 3600 && k < 4200 && rng.NextDouble() < 0.3) Shake(6 * ui, 250);   // the ground rumbles as it heats
                        if (k >= 4200 && !u.Hit)
                        {
                            if (!u.Mid) { u.Mid = true; u.TX = fp.X; u.TY = Ground - UltR(u) * 0.55f; Snd("b-throw"); }
                            float p = (float)Math.Min(1, (k - 4200) / 1500.0); float mx = u.X + (u.TX - u.X) * p, my = u.Y + (u.TY - u.Y) * p * p;
                            u.Bits.Add(new float[] { mx, my, (float)k, 0, 0, 3 });
                            for (int j = 0; j < 3; j++) Fx(0, mx + (float)(rng.NextDouble() - 0.5) * UltR(u), my - UltR(u) * 0.8f, 0, -300 * ui, 1f, 9 * ui);
                            if (rng.NextDouble() < 0.8) Fx(15, mx + (float)(rng.NextDouble() - 0.5) * UltR(u), my - UltR(u), 0, -140 * ui, 2.4f, 60 * ui);
                            if (p >= 1) { u.Hit = true; Explode(u.TX, Ground - 50 * ui, 1.7f, true); if (!foeGone && Math.Abs(fp.X - u.TX) < 460 * ui) UltDamage(u.Foe, 13, Math.Sign(fp.X - u.TX) * 650 * ui); }
                        }
                        if (u.Bits.Count > 400) u.Bits.RemoveAll(c => c[5] == 3 && c != u.Bits[u.Bits.Count - 1]);
                        break;
                    }
                case 4:   // glacier: giant ice spires burst out of the ground in a wave across the screen, trapping the golem
                    {
                        float front = u.X + u.TX * (float)(k / 1800.0) * W * 1.15f;
                        while (u.Bits.Count < 40 && (u.Bits.Count == 0 || Math.Abs(front - u.Bits[u.Bits.Count - 1][0]) > 70 * ui) && k < 2000)
                        { float last = u.Bits.Count == 0 ? u.X : u.Bits[u.Bits.Count - 1][0]; u.Bits.Add(new float[] { last + u.TX * 70 * ui, (180 + (float)rng.NextDouble() * 260) * ui, (float)k, (float)(rng.NextDouble() - 0.5) * 14, 0, 4 }); if (u.Bits.Count % 3 == 0) { Snd("b-ice"); Shake(6 * ui, 200); } }
                        if (!u.Hit && !foeGone && (front - fp.X) * u.TX > 0) { u.Hit = true; UltDamage(u.Foe, 6, 0); Duelist g = u.Foe as Duelist; if (g != null) { g.FrozenUntil = t + 2500; g.Move = 0; } }
                        if (k > UltLen[4] - 600 && !u.Mid) { u.Mid = true; foreach (float[] b in u.Bits) FxBurst(5, b[0], Ground - b[1] * 0.5f, 2, 160 * ui, 0.8f, 10 * ui); Snd("b-ice"); }
                        break;
                    }
                case 5:   // spectral dragon: an enormous ghostly ice dragon sweeps across the screen
                    {
                        float p = (float)(k / UltLen[5]); u.X = u.TX > 0 ? -700 * ui + (W + 1400 * ui) * p : W + 700 * ui - (W + 1400 * ui) * p;
                        if (rng.NextDouble() < 0.8) Fx(2, u.X - u.TX * 300 * ui, u.Y + (float)(rng.NextDouble() - 0.5) * 200 * ui, -u.TX * 80 * ui, 0, 1.2f, 40 * ui);
                        if (!u.Hit && !foeGone && Math.Abs(u.X - fp.X) < 120 * ui) { u.Hit = true; UltDamage(u.Foe, 7, u.TX * 700 * ui); Shake(12 * ui, 500); Snd("b-boom"); }
                        break;
                    }
                case 6:   // supernova: up to the centre, charging, then a screen-filling burst of blue fire
                    {
                        Drake d = (Drake)u.By; float ty = H * 0.32f;
                        if (k < 1200) { d.X += (W / 2 - d.X) * Math.Min(1, dt * 3); d.Y += (ty + 150 * DrakeScale / 0.42f - d.Y) * Math.Min(1, dt * 3); }
                        else if (k < 2400) { PointF c = FoePoint(d); for (int j = 0; j < 3; j++) { double a = rng.NextDouble() * Math.PI * 2; float r = (250 + (float)rng.NextDouble() * 200) * ui; Fx(14, c.X + (float)Math.Cos(a) * r, c.Y + (float)Math.Sin(a) * r, -(float)Math.Cos(a) * r * 1.4f, -(float)Math.Sin(a) * r * 1.4f, 0.7f, 5 * ui); } }
                        else if (!u.Hit) { u.Hit = true; PointF c = FoePoint(d); Explode(c.X, c.Y, 1.6f, false); if (!foeGone) UltDamage(u.Foe, 9, Math.Sign(fp.X - c.X) * 700 * ui); }
                        break;
                    }
                case 7:   // comet dive: out of sight, then down like a blue comet
                    {
                        Drake d = (Drake)u.By;
                        if (k < 700) { d.Y -= 900 * ui * dt; }
                        else if (k < 1700)
                        {
                            if (!u.Mid) { u.Mid = true; u.X = fp.X - Math.Sign(fp.X - W / 2 + 1) * 900 * ui; u.Y = -250 * ui; u.TX = fp.X; u.TY = fp.Y; }
                            float p = (float)((k - 700) / 1000.0); float cx = u.X + (u.TX - u.X) * p, cy = u.Y + (u.TY - u.Y) * p;
                            d.X = cx; d.Y = cy + 150 * DrakeScale / 0.42f;
                            for (int j = 0; j < 3; j++) Fx(3, cx + (float)(rng.NextDouble() - 0.5) * 60 * ui, cy + (float)(rng.NextDouble() - 0.5) * 60 * ui, -(u.TX - u.X) * 0.3f, -(u.TY - u.Y) * 0.3f, 0.6f, 24 * ui);
                        }
                        else if (!u.Hit) { u.Hit = true; Explode(u.TX, u.TY, 1.2f, false); if (!foeGone) UltDamage(u.Foe, 9, Math.Sign(u.TX - u.X) * 600 * ui); }
                        else { d.Y -= 120 * ui * dt; }
                        break;
                    }
                case 8:   // lightning cage: bolts close in around the dragon, then one great strike
                    {
                        Drake f = u.Foe as Drake; if (f != null) { f.VX = 0; f.VY = 0; }
                        if (!u.Hit && k > 2600) { u.Hit = true; Flash(Color.FromArgb(220, 240, 255), 0.9f); Shake(20 * ui, 800); Snd("b-boom"); FxBurst(4, fp.X, fp.Y, 30, 600 * ui, 0.5f, 18 * ui); if (!foeGone) UltDamage(u.Foe, 8, 0); }
                        else if ((int)(k / 150) != (int)((k - dt * 1000) / 150) && k < 2600) { Snd("b-boom"); Flash(Color.FromArgb(200, 225, 255), 0.25f); }
                        break;
                    }
                case 9:   // maelstrom: a storm vortex in the sky spirals the falling snow and drags the dragon in
                    {
                        float cx = W / 2f, cy = H * 0.28f;
                        for (int i = 0; i < fx.Length; i++) { float dx = cx - fx[i], dy = cy - fy[i], d = (float)Math.Sqrt(dx * dx + dy * dy) + 1; if (d < 1000 * ui) { fx[i] += (dx / d * 120 + dy / d * 420) * ui * dt; fy[i] += (dy / d * 120 - dx / d * 420) * ui * dt; } }
                        Drake f = u.Foe as Drake; if (f != null) { f.X += (cx - f.X) * Math.Min(1, dt * 0.8f); f.Y += (cy + 150 * DrakeScale / 0.42f - f.Y) * Math.Min(1, dt * 0.8f); }
                        if ((int)(k / 900) != (int)((k - dt * 1000) / 900) && k > 600 && !foeGone) { UltDamage(u.Foe, 1, 0); Flash(Color.FromArgb(190, 215, 255), 0.18f); }
                        break;
                    }
            }
        }
        float UltR(Ult u) { return (24 + (float)Math.Sqrt(u.Mass) * 4.4f) * ui; }   // the gravity orb's sphere grows as rock sticks to it
        void EndUlt(double t)
        {
            if (ult == null) return;
            Duelist d = ult.By as Duelist; if (d != null) { d.Scale = 1; if (d.Move == 20) d.Move = 0; d.NextUlt = t + 25000 + rng.NextDouble() * 10000; }
            Drake k = ult.By as Drake; if (k != null) { if (k.Move == 20) k.Move = 0; k.NextUlt = t + 25000 + rng.NextDouble() * 10000; }
            ult = null;
        }

        // the duel layer shakes during the big impacts
        void BeginShake(Graphics g, double t) { if (t < shakeUntil) { float a = shakeAmp * (float)Math.Min(1, (shakeUntil - t) / 300); g.TranslateTransform((float)(rng.NextDouble() - 0.5) * 2 * a, (float)(rng.NextDouble() - 0.5) * 2 * a); } else shakeAmp = 0; }

        Region OpenClip(Graphics g) { Region keep = g.Clip; Region rg = new Region(new RectangleF(0, 0, W, H)); foreach (SnowWindow w in wins) rg.Exclude(w.Rect); g.Clip = rg; rg.Dispose(); return keep; }

        void DrawUltBack(Graphics g, double t)
        {
            if (ult == null) return; Ult u = ult; double k = t - u.T0;
            Region keep = OpenClip(g);
            if (u.Kind == 1)   // the titan's blazing core, and the stone pillars thrust up by his stomps
            {
                Duelist gd = (Duelist)u.By; float hh = DuelH(0) * gd.Scale, pulse = 0.75f + 0.25f * (float)Math.Sin(t / 120);
                GlowSprite.Draw(g, gd.X, gd.Y - hh * 0.5f, hh * 0.9f * pulse, 255, 110, 20, 0.45f);
                foreach (float[] p in u.Bits)
                {
                    if (p[5] != 6) continue; double lk = k - p[2]; if (lk < 0 || lk > 2000) continue;
                    float rise = lk < 180 ? (float)(lk / 180) : lk > 1600 ? (float)Math.Max(0, (2000 - lk) / 400) : 1, hgt = p[1] * rise, w = p[3];   // up fast, standing a while, sinking back
                    PointF[] pl = { new PointF(p[0] - w / 2, Ground), new PointF(p[0] - w * 0.38f, Ground - hgt * 0.7f), new PointF(p[0] - w * 0.05f + p[4] * w * 0.2f, Ground - hgt), new PointF(p[0] + w * 0.36f, Ground - hgt * 0.62f), new PointF(p[0] + w / 2, Ground) };
                    using (LinearGradientBrush br = new LinearGradientBrush(new PointF(p[0] - w, 0), new PointF(p[0] + w, 0), Color.FromArgb(255, 108, 96, 90), Color.FromArgb(255, 34, 30, 30))) g.FillPolygon(br, pl);
                    using (Pen e = new Pen(Color.FromArgb(200, 160, 150, 140), 2 * ui)) g.DrawLines(e, new[] { pl[0], pl[1], pl[2] });   // the lit edge
                    PointF[] crack = { new PointF(p[0] - w * 0.04f, Ground - 4 * ui), new PointF(p[0] + w * 0.08f, Ground - hgt * 0.3f), new PointF(p[0] - w * 0.06f, Ground - hgt * 0.55f), new PointF(p[0] + w * 0.03f, Ground - hgt * 0.8f) };
                    using (Pen c0 = new Pen(Color.FromArgb((int)(150 * rise), 255, 110, 20), 9 * ui)) g.DrawLines(c0, crack);
                    using (Pen c1 = new Pen(Color.FromArgb((int)(255 * rise), 255, 220, 140), 2.5f * ui)) g.DrawLines(c1, crack);   // a glowing magma crack
                    GlowSprite.Draw(g, p[0], Ground - 6 * ui, w * 1.4f, 255, 120, 30, 0.5f * rise);
                }
            }
            if (u.Kind == 9)   // the maelstrom
            {
                float cx = W / 2f, cy = H * 0.28f, a = (float)Math.Min(1, Math.Min(k / 600, (UltLen[9] - k) / 600));
                for (int j = 0; j < 5; j++)
                {
                    float rr = (120 + j * 75) * ui; double ang = -t / (180 + j * 40) * 57;
                    using (Pen p = new Pen(Color.FromArgb((int)((160 - j * 20) * a), 40 + j * 20, 60 + j * 25, 110 + j * 20), (26 - j * 3) * ui)) g.DrawArc(p, cx - rr, cy - rr * 0.55f, rr * 2, rr * 1.1f, (float)(ang % 360), 210);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(230 * a), 8, 10, 22))) g.FillEllipse(b, cx - 70 * ui, cy - 40 * ui, 140 * ui, 80 * ui);   // the eye
                if ((int)(t / 120) % 4 == 0) GlowSprite.Draw(g, cx + (float)Math.Sin(t) * 200 * ui, cy, 120 * ui, 170, 210, 255, 0.4f * a);   // lightning inside
            }
            if (u.Kind == 4)   // the glacier's spires
                foreach (float[] b in u.Bits)
                {
                    float grow = (float)Math.Min(1, (k - b[2]) / 250), fade = k > UltLen[4] - 600 ? (float)Math.Max(0, (UltLen[4] - k) / 600) : 1;
                    float hgt = b[1] * grow, x = b[0];
                    PointF[] sp = { new PointF(x - 34 * ui, Ground), new PointF(x + b[3] * ui, Ground - hgt), new PointF(x + 34 * ui, Ground) };
                    using (LinearGradientBrush br = new LinearGradientBrush(new PointF(0, Ground), new PointF(0, Ground - hgt - 1), Color.FromArgb((int)(230 * fade), 120, 130, 210), Color.FromArgb((int)(240 * fade), 230, 240, 255))) g.FillPolygon(br, sp);
                    using (Pen e = new Pen(Color.FromArgb((int)(255 * fade), 245, 250, 255), 2 * ui)) g.DrawLine(e, sp[0], sp[1]);
                }
            if (u.Kind == 5)   // the spectral dragon, enormous and ghostly
            {
                Bitmap ghost = GhostDragon(u.TX < 0); if (ghost != null) g.DrawImageUnscaled(ghost, (int)(u.X - ghost.Width / 2), (int)(u.Y - ghost.Height / 2));   // tinted and flipped once, then simply copied
            }
            g.Clip = keep; keep.Dispose();
        }
        void DrawUltFront(Graphics g, double t)
        {
            Region keep = OpenClip(g);
            if (ult != null)
            {
                Ult u = ult; double k = t - u.T0;
                if (u.Kind == 1 || u.Kind == 3)   // rock chunks in flight: to the orb's sphere, or onto the titan as armour
                {
                    Duelist gd = (Duelist)u.By; PointF target = u.Kind == 1 ? new PointF(gd.X, gd.Y - DuelH(0) * gd.Scale * 0.5f) : new PointF(u.X, u.Y);
                    foreach (float[] c in u.Bits)
                    {
                        if (c[5] != 5 || c[2] < 0) continue; double lk = k - c[2]; if (lk < 0 || lk > c[6]) continue;
                        float p = (float)(lk / c[6]), q = 1 - p, cx = c[0] + (target.X - c[0]) * 0.5f, cy = Math.Min(c[1], target.Y) - 220 * ui;
                        float x = q * q * c[0] + 2 * q * p * cx + p * p * target.X, y = q * q * c[1] + 2 * q * p * cy + p * p * target.Y;   // an arc up from the ground
                        DrawRot(g, Fun("rockchunk" + (int)c[4]), x, y, c[3] * 2, c[7] + p * 540);
                    }
                }
                if (u.Kind == 3)
                {
                    foreach (float[] b in u.Bits)   // the echoes of your icons and your windows' snow, spiralling in
                    {
                        if (b[5] != 1 && b[5] != 2) continue; double lk = k - b[2]; if (lk < 0 || k > 3600) continue;
                        float p = (float)Math.Min(1, lk / 1500.0), sw = (1 - p) * (1 - p);
                        double ang = Math.Atan2(b[1] - u.Y, b[0] - u.X) + p * 5; float dist0 = (float)Math.Sqrt((b[0] - u.X) * (b[0] - u.X) + (b[1] - u.Y) * (b[1] - u.Y)), d = dist0 * sw;
                        float x = u.X + (float)Math.Cos(ang) * d, y = u.Y + (float)Math.Sin(ang) * d, sc = Math.Max(0.1f, sw);
                        if (p >= 1) continue;
                        if (b[5] == 1) { float wd = b[3] * sc, ht = b[4] * sc; using (Pen pe = new Pen(Color.FromArgb((int)(220 * sc), 200, 230, 255), 2 * ui)) g.DrawRectangle(pe, x - wd / 2, y - ht / 2, wd, ht); GlowSprite.Draw(g, x, y, Math.Max(wd, ht) * 0.7f, 150, 200, 255, 0.5f * sc); }
                        else GlowSprite.Draw(g, x, y, 12 * ui * sc + 3, 240, 246, 255, 0.9f * sc);
                    }
                    Duelist gol = (Duelist)u.By;
                    if (k < 700)   // the orb flung up from his hands
                    {
                        float p = (float)(k / 700.0), e = 1 - (1 - p) * (1 - p); float sx = gol.X, sy = gol.Y - DuelH(0) * 0.9f, ox = sx + (u.X - sx) * e, oy = sy + (u.Y - sy) * e;
                        DrawOrb(g, ox, oy, 20 * ui, t);
                    }
                    else if (!u.Mid) { float r = UltR(u), heat = k < 3600 ? 0.25f : (float)Math.Min(1, 0.25 + (k - 3600) / 600.0 * 0.75); if (r < 60 * ui) DrawOrb(g, u.X, u.Y, 20 * ui + r * 0.2f, t); DrawRockSphere(g, u.X, u.Y, r, t, heat, PointF.Empty); }
                    else if (!u.Hit) { float[] last = null; foreach (float[] b in u.Bits) if (b[5] == 3) last = b; if (last != null) DrawRockSphere(g, last[0], last[1], UltR(u), t, 1, new PointF(u.TX - u.X, u.TY - u.Y)); }
                }
                if (u.Kind == 2 && !u.Hit) DrawRockSphere(g, u.X, u.Y, 170 * ui, t, 1, new PointF(0, 1));
                if (u.Kind == 7 && u.Mid && !u.Hit)   // the comet
                {
                    float p = (float)Math.Min(1, (k - 700) / 1000.0); float cx = u.X + (u.TX - u.X) * p, cy = u.Y + (u.TY - u.Y) * p;
                    using (Pen tr = new Pen(Color.FromArgb(120, 80, 150, 255), 60 * ui)) { tr.StartCap = LineCap.Round; tr.EndCap = LineCap.Round; g.DrawLine(tr, cx - (u.TX - u.X) * 0.4f, cy - (u.TY - u.Y) * 0.4f, cx, cy); }
                    using (Pen tr = new Pen(Color.FromArgb(220, 220, 240, 255), 14 * ui)) { tr.StartCap = LineCap.Round; tr.EndCap = LineCap.Round; g.DrawLine(tr, cx - (u.TX - u.X) * 0.25f, cy - (u.TY - u.Y) * 0.25f, cx, cy); }
                    GlowSprite.Draw(g, cx, cy, 140 * ui, 90, 160, 255, 0.9f); GlowSprite.Draw(g, cx, cy, 50 * ui, 240, 250, 255, 1f);
                }
                if (u.Kind == 6 && k >= 1200 && k < 2400)   // the supernova charging
                {
                    PointF c = FoePoint(u.By); float r = 40 * ui + 110 * ui * (float)((k - 1200) / 1200);
                    GlowSprite.Draw(g, c.X, c.Y, r * 2.2f, 80, 150, 255, 0.8f); GlowSprite.Draw(g, c.X, c.Y, r * 0.8f, 240, 250, 255, 1f);
                }
                if (u.Kind == 8 && !u.Hit)   // the lightning cage
                {
                    PointF c = FoePoint(u.Foe); int n = Math.Min(16, (int)(k / 150) + 1); Random jr = new Random((int)(t / 60));
                    PointF[] ring = new PointF[n];
                    for (int j = 0; j < n; j++)
                    {
                        double a = j * Math.PI * 2 / 16; float px = c.X + (float)Math.Cos(a) * 240 * ui, py = c.Y + (float)Math.Sin(a) * 150 * ui; ring[j] = new PointF(px, py);
                        List<PointF> bolt = new List<PointF>(); float x = px + (float)(jr.NextDouble() - 0.5) * 80 * ui;
                        for (float y = 0; y < py; y += 45 * ui) { bolt.Add(new PointF(x, y)); x += (px - x) * 0.25f + (float)(jr.NextDouble() - 0.5) * 40 * ui; }
                        bolt.Add(new PointF(px, py));
                        if (bolt.Count > 1) { using (Pen p1 = new Pen(Color.FromArgb(90, 130, 200, 255), 9 * ui)) g.DrawLines(p1, bolt.ToArray()); using (Pen p2 = new Pen(Color.FromArgb(240, 240, 250, 255), 2 * ui)) g.DrawLines(p2, bolt.ToArray()); }
                    }
                    if (n > 1) using (Pen cage = new Pen(Color.FromArgb(220, 200, 235, 255), 3 * ui)) g.DrawLines(cage, ring);
                }
                foreach (float[] b in u.Bits)   // blast rings
                {
                    if (b[5] != -1) continue; float lk = (float)((k - b[2]) / 900.0); if (lk > 1) continue;
                    float rr = Math.Max(W, H) * 0.7f * lk * b[3], a = 1 - lk;
                    using (Pen p = new Pen(b[4] > 0 ? Color.FromArgb((int)(220 * a), 255, 160, 60) : Color.FromArgb((int)(220 * a), 140, 200, 255), 30 * ui * a + 2)) g.DrawEllipse(p, b[0] - rr, b[1] - rr * 0.5f, rr * 2, rr);
                }
            }
            if (flashA > 0.01f) using (SolidBrush f = new SolidBrush(Color.FromArgb((int)(200 * flashA), flashC))) g.FillRectangle(f, 0, 0, W, H);   // the flash
            g.Clip = keep; keep.Dispose();
        }
        Bitmap ghostDragon, ghostDragonL; float ghostUi;
        Bitmap GhostDragon(bool left)   // the spectral dragon, sized and tinted ghostly violet once (and a flipped copy)
        {
            if (ghostDragon != null && ghostUi == ui) return left ? ghostDragonL : ghostDragon;
            Bitmap sp = Fun("dragon2-a"); if (sp == null) return null;
            int wdt = (int)(1100 * ui), hgt = (int)(wdt * (float)sp.Height / sp.Width);
            Bitmap b = new Bitmap(wdt, hgt, PixelFormat.Format32bppPArgb);
            using (Graphics gg = Graphics.FromImage(b)) using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix m = new ColorMatrix(); m.Matrix00 = 0.8f; m.Matrix11 = 0.65f; m.Matrix22 = 1.15f; m.Matrix33 = 0.5f; m.Matrix40 = 0.08f; m.Matrix42 = 0.12f; ia.SetColorMatrix(m);
                gg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gg.DrawImage(sp, new Rectangle(0, 0, wdt, hgt), 0, 0, sp.Width, sp.Height, GraphicsUnit.Pixel, ia);
            }
            if (ghostDragon != null) { ghostDragon.Dispose(); ghostDragonL.Dispose(); }
            ghostDragon = b; ghostDragonL = (Bitmap)b.Clone(); ghostDragonL.RotateFlip(RotateFlipType.RotateNoneFlipX); ghostUi = ui;
            return left ? ghostDragonL : ghostDragon;
        }
        void DrawRot(Graphics g, Bitmap b, float x, float y, float size, float angDeg)
        {
            if (b == null || size < 1) return; GraphicsState st = g.Save(); g.InterpolationMode = InterpolationMode.Bilinear; g.TranslateTransform(x, y); g.RotateTransform(angDeg); g.DrawImage(b, -size / 2, -size / 2, size, size); g.Restore(st);   // (small and moving: quick smoothing is plenty)
        }
        void DrawOrb(Graphics g, float x, float y, float r, double t)   // the small dark gravity orb
        {
            GlowSprite.Draw(g, x, y, r * 3.2f, 150, 80, 220, 0.55f); GlowSprite.Draw(g, x, y, r * 2f, 255, 140, 60, 0.4f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 4, 2, 8))) g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
            using (Pen p = new Pen(Color.FromArgb(230, 255, 200, 140), 2 * ui)) g.DrawArc(p, x - r, y - r, r * 2, r * 2, (float)(t / 3 % 360), 220);
        }
        void DrawRockSphere(Graphics g, float x, float y, float r, double t, float heat, PointF vel)   // the colossal rock, glowing at its seams, burning as it falls
        {
            float vl = (float)Math.Sqrt(vel.X * vel.X + vel.Y * vel.Y);
            if (vl > 0)   // a long trail of fire behind it
            {
                float ux = vel.X / vl, uy = vel.Y / vl;
                for (int j = 6; j >= 1; j--) { float d = j * r * 0.5f, s = r * (1.3f - j * 0.12f); GlowSprite.Draw(g, x - ux * d, y - uy * d, s, 255, j < 3 ? 170 : 110, j < 3 ? 60 : 30, 0.45f - j * 0.05f); }
                GlowSprite.Draw(g, x + ux * r * 0.5f, y + uy * r * 0.5f, r * 1.4f, 255, 200, 120, 0.55f * heat);   // the leading edge, white-hot
            }
            GlowSprite.Draw(g, x, y, r * 1.9f, 255, 110, 20, 0.2f + 0.4f * heat);
            Bitmap rs = Fun("rocksphere"); if (rs != null) { float size = (float)Math.Round(r * 2.15f / (8 * ui)) * 8 * ui; DrawSprite(g, rs, x, y + size / 2, size / rs.Height, false, 0); }   // from a cached copy at this size (grows in small steps)
            if (heat > 0.5f) GlowSprite.Draw(g, x, y, r * 0.9f, 255, 150, 50, 0.25f * heat * (0.8f + 0.2f * (float)Math.Sin(t / 90)));   // the seams pulsing hot
        }
    }
}
