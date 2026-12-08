// Domains: for about eight seconds a fighter turns the desktop into its own realm (painted around your windows),
// which attacks its rival relentlessly. If the rival opens one too, the domains clash: the screen splits between
// them, and after three seconds the stronger fighter's realm overwhelms the other.
//   1 Molten Forge (golem)   2 Frozen Abyss (queen)   3 Hall of Mirrors (queen)   4 Inferno Sky (dragon)   5 Eye of the Storm (wyrm)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        class Domain { public int Kind; public double T0, Len = 8000, NextHit; public object By, Foe; public Bitmap Layer; public TextureBrush Brush; public Bitmap[] Flames; public float OX, OY; public List<float[]> Bits = new List<float[]>(); }
        Domain dom, dom2; double clashT0 = -1;
        static readonly string[] DomainNames = { "", "MOLTEN FORGE", "FROZEN ABYSS", "HALL OF MIRRORS", "INFERNO SKY", "EYE OF THE STORM" };
        static readonly string[] DomainOwners = { "", "The ice golem", "The snow queen", "The snow queen", "The frost dragon", "The ice wyrm" };

        int DomainKindFor(object by)
        {
            Duelist d = by as Duelist; if (d != null) return d.Kind == 0 ? 1 : 2 + rng.Next(2);
            Drake k = (Drake)by; return k.Kind == 0 ? 4 : 5;
        }
        float HpFrac(object o) { Duelist d = o as Duelist; if (d != null) return d.Hp / (float)d.MaxHp; Drake k = o as Drake; return k != null ? k.Hp / (brawl ? 60f : 30f) : 0; }
        bool InDomain(object o) { return (dom != null && dom.By == o) || (dom2 != null && dom2.By == o); }

        bool StartDomain(object by, object foe, double t)
        {
            if (foe == null || InDomain(by) || fin != null) return false;   // (not during a finisher)
            if (dom != null && dom2 != null) return false;
            Domain d = new Domain(); d.Kind = DomainKindFor(by); d.T0 = t; d.By = by; d.Foe = foe; d.NextHit = t + 900;
            PointF o = FoePoint(by); d.OX = o.X; d.OY = o.Y;
            BuildDomainLayer(d);
            if (dom == null) { dom = d; banner = DomainOwners[d.Kind] + " opens a domain: " + DomainNames[d.Kind] + "!"; }
            else { dom2 = d; clashT0 = t; dom.Len = Math.Max(dom.Len, t - dom.T0 + 3000 + 600); d.Len = 3000 + 600; banner = "DOMAINS CLASH: " + DomainNames[dom.Kind] + " against " + DomainNames[d.Kind] + "!"; }
            bannerUntil = t + 3000; Snd("b-spell"); Shake(10 * ui, 500);
            return true;
        }
        void EndDomain(Domain d)
        {
            if (d == null) return;
            if (d.Brush != null) d.Brush.Dispose(); if (d.Layer != null) d.Layer.Dispose(); if (d.Flames != null) foreach (Bitmap b in d.Flames) b.Dispose();
            if (dom == d) { dom = dom2; dom2 = null; } else if (dom2 == d) dom2 = null;
            clashT0 = -1;
        }

        void StepDomains(double t, float dt)
        {
            if (dom != null && dom2 != null && t - clashT0 > 3000)   // the clash is decided: the stronger fighter's realm overwhelms the other
            {
                Domain win = HpFrac(dom.By) >= HpFrac(dom2.By) ? dom : dom2, lose = win == dom ? dom2 : dom;
                UltDamage(lose.By, 6, 0); Flash(Color.White, 0.6f); Shake(18 * ui, 700); Snd("b-boom");
                banner = DomainOwners[win.Kind] + "'s " + DomainNames[win.Kind] + " overwhelms " + DomainNames[lose.Kind] + "!"; bannerUntil = t + 3000;
                win.Len = t - win.T0 + 4000; EndDomain(lose); if (dom != win) { dom = win; }
            }
            foreach (Domain d in new[] { dom, dom2 })
            {
                if (d == null) continue;
                bool gone = (d.By is Duelist && (!duelists.Contains((Duelist)d.By) || ((Duelist)d.By).Leaving)) || (d.By is Drake && !drakes.Contains((Drake)d.By));
                bool foeGone = (d.Foe is Duelist && (!duelists.Contains((Duelist)d.Foe) || ((Duelist)d.Foe).Leaving)) || (d.Foe is Drake && !drakes.Contains((Drake)d.Foe));
                if (foeGone && brawl && !gone) { foreach (object x in Fighters()) if (x != d.By) { d.Foe = x; foeGone = false; break; } }   // in a brawl it turns on someone else
                if (t - d.T0 > d.Len || gone || foeGone) { EndDomain(d); continue; }
                double k = t - d.T0; if (k < 700) continue;   // still opening
                PointF fp = FoePoint(d.Foe);
                switch (d.Kind)
                {
                    case 1:   // Molten Forge: vents erupt under the rival, molten hammers slam down
                        if (t > d.NextHit)
                        {
                            d.NextHit = t + 1900;
                            if (rng.NextDouble() < 0.5) geysers.Add(new float[] { fp.X, 0, 0.3f, 0 });   // one vent at a time (each already hits hard)
                            else d.Bits.Add(new float[] { fp.X + (float)(rng.NextDouble() - 0.5) * 60 * ui, (float)k, 0, 0, 1 });   // a hammer (kind 1)
                        }
                        foreach (float[] b in d.Bits) if (b[4] == 1 && b[3] == 0 && k - b[1] > 420) { b[3] = 1; Shake(14 * ui, 400); Snd("b-stomp"); FxBurst(0, b[0], Ground - 20 * ui, 24, 360 * ui, 0.9f, 5 * ui); fissures.Add(new float[] { b[0] - 200 * ui, b[0] + 200 * ui, 0 }); if (Math.Abs(fp.X - b[0]) < 160 * ui) DomainHit(d, 3, 0); }
                        if (rng.NextDouble() < 0.5) Fx(0, (float)rng.NextDouble() * W, Ground - 4 * ui, 0, -(80 + (float)rng.NextDouble() * 100) * ui, 3, 3 * ui);
                        break;
                    case 2:   // Frozen Abyss: the chains hold the rival; the dark crushes it
                        { Duelist fd = d.Foe as Duelist; if (fd != null) { fd.FrozenUntil = Math.Max(fd.FrozenUntil, t + 200); fd.Move = 0; } Drake fk = d.Foe as Drake; if (fk != null) { fk.VX *= 0.5f; fk.VY *= 0.5f; } }
                        if (t > d.NextHit) { d.NextHit = t + 1100; DomainHit(d, 1, 0); FxBurst(5, fp.X, fp.Y, 3, 120 * ui, 0.8f, 12 * ui); }
                        break;
                    case 3:   // Hall of Mirrors: every reflection fires at once
                        if (t > d.NextHit)
                        {
                            d.NextHit = t + 1800;
                            foreach (float mx in MirrorXs())
                            {
                                if (rng.NextDouble() > 0.6) continue;
                                float sx = mx, sy = Ground - 330 * ui, dx2 = fp.X - sx, dy2 = fp.Y - sy, L = (float)Math.Sqrt(dx2 * dx2 + dy2 * dy2) + 1, sp = 760 * ui;
                                duelShots.Add(new float[] { sx, sy, dx2 / L * sp, dy2 / L * sp, 1, 1, 0 });
                            }
                            Snd("b-ice");
                        }
                        break;
                    case 4:   // Inferno Sky: flaming wyverns dive at the rival
                        if (t > d.NextHit) { d.NextHit = t + 1700; d.Bits.Add(new float[] { (float)rng.NextDouble() * W, -120 * ui, (float)k, 0, 2 }); Snd("b-roar"); }   // a wyvern (kind 2)
                        foreach (float[] b in d.Bits) if (b[4] == 2 && b[3] == 0 && k - b[2] > 1100) { b[3] = 1; FxBurst(3, fp.X, fp.Y, 20, 320 * ui, 0.6f, 18 * ui); DomainHit(d, 2, 0); Shake(8 * ui, 300); }
                        break;
                    case 5:   // Eye of the Storm: lightning from every side
                        if (t > d.NextHit)
                        {
                            d.NextHit = t + 320; float ang = (float)(rng.NextDouble() * Math.PI * 2);
                            d.Bits.Add(new float[] { W / 2 + (float)Math.Cos(ang) * W, H / 2 + (float)Math.Sin(ang) * H, (float)k, 0, 3 });   // a bolt (kind 3)
                            Flash(Color.FromArgb(200, 225, 255), 0.15f);
                            if (rng.NextDouble() < 0.45) { DomainHit(d, 1, 0); Snd("b-boom"); }
                        }
                        break;
                }
                d.Bits.RemoveAll(b => (b[4] == 1 && k - b[1] > 1300) || (b[4] == 2 && k - b[2] > 1500) || (b[4] == 3 && k - b[2] > 260));
            }
        }

        void DomainHit(Domain d, int n, float push) { UltDamage(d.Foe, n, push); if (brawl) foreach (object o in Fighters()) if (o != d.By && o != d.Foe) { UltDamage(o, Math.Max(1, n - 1), 0); PointF p = FoePoint(o); FxBurst(4, p.X, p.Y, 3, 120 * ui, 0.4f, 10 * ui); } }   // in a brawl the realm strikes all three rivals
        float[] MirrorXs() { return new[] { W * 0.06f, W * 0.24f, W * 0.42f, W * 0.6f, W * 0.86f }; }

        // ---------------- each realm's backdrop, painted once when it opens
        void BuildDomainLayer(Domain d)
        {
            Bitmap b = new Bitmap(W, H, PixelFormat.Format32bppPArgb); Random r = new Random(d.Kind * 31 + 7);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                switch (d.Kind)
                {
                    case 1:   // Molten Forge: an ash-dark sky, a field of lava cracks
                        Grad(g, Color.FromArgb(235, 22, 6, 4), Color.FromArgb(200, 90, 26, 8));
                        using (SolidBrush lf = new SolidBrush(Color.FromArgb(235, 56, 14, 6))) g.FillRectangle(lf, 0, Ground - 230 * ui, W, 230 * ui);
                        for (int k = 0; k < 30; k++)
                        {
                            float x = (float)r.NextDouble() * W, y = Ground - (float)r.NextDouble() * 220 * ui; PointF[] pts = new PointF[6];
                            for (int j = 0; j < 6; j++) { pts[j] = new PointF(x, y); x += (float)(r.NextDouble() - 0.5) * 180 * ui; y += (float)(r.NextDouble() - 0.5) * 50 * ui; }
                            using (Pen p0 = new Pen(Color.FromArgb(120, 255, 100, 20), 14 * ui)) g.DrawLines(p0, pts);
                            using (Pen p1 = new Pen(Color.FromArgb(255, 255, 170, 60), 4 * ui)) g.DrawLines(p1, pts);
                        }
                        GlowSprite.Draw(g, W / 2, Ground, W * 0.6f, 255, 110, 20, 0.3f);
                        break;
                    case 2:   // Frozen Abyss: a dark void, violet mist, a moon like an eye
                        Grad(g, Color.FromArgb(250, 4, 2, 10), Color.FromArgb(245, 10, 4, 20));
                        for (int k = 0; k < 30; k++) GlowSprite.Draw(g, (float)r.NextDouble() * W, H * (0.55f + 0.45f * (float)r.NextDouble()), (120 + (float)r.NextDouble() * 220) * ui, 90, 50, 140, 0.25f);
                        { float ex = W * 0.47f, ey = H * 0.28f, er = 170 * ui; GlowSprite.Draw(g, ex, ey, er * 2.2f, 150, 80, 230, 0.6f);
                          using (SolidBrush s1 = new SolidBrush(Color.FromArgb(235, 170, 120, 230))) g.FillEllipse(s1, ex - er, ey - er, er * 2, er * 2);
                          using (SolidBrush s2 = new SolidBrush(Color.FromArgb(255, 110, 50, 180))) g.FillEllipse(s2, ex - er * 0.7f, ey - er * 0.7f, er * 1.4f, er * 1.4f);
                          using (Pen sp = new Pen(Color.FromArgb(120, 200, 160, 255), 3 * ui)) for (int j = 0; j < 18; j++) { double a = j * Math.PI / 9; g.DrawLine(sp, ex + (float)Math.Cos(a) * er * 0.24f, ey + (float)Math.Sin(a) * er * 0.24f, ex + (float)Math.Cos(a) * er * 0.68f, ey + (float)Math.Sin(a) * er * 0.68f); } }
                        for (int k = 0; k < 26; k++) d.Bits.Add(new float[] { (float)r.NextDouble() * W, (60 + (float)r.NextDouble() * (H - 200)) * 1f, (18 + (float)r.NextDouble() * 52) * ui, (float)r.NextDouble() * 6.28f, 9 });   // drifting shards (kind 9)
                        break;
                    case 3:   // Hall of Mirrors: arched black-ice mirrors, each holding the queen's reflection
                        {
                            Grad(g, Color.FromArgb(230, 10, 6, 22), Color.FromArgb(215, 24, 14, 40));
                            Bitmap q = Fun("boss-queen"); float mw = 230 * ui, mh = 620 * ui;
                            foreach (float cx in MirrorXs())
                            {
                                float x = cx - mw / 2, top = Ground - mh - 30 * ui;
                                using (GraphicsPath gp = new GraphicsPath())
                                {
                                    gp.AddArc(x, top, mw, 160 * ui, 180, 180); gp.AddLine(x + mw, top + 80 * ui, x + mw, Ground - 30 * ui); gp.AddLine(x + mw, Ground - 30 * ui, x, Ground - 30 * ui); gp.CloseFigure();
                                    using (SolidBrush glass = new SolidBrush(Color.FromArgb(255, 30, 26, 48))) g.FillPath(glass, gp);
                                    if (q != null)
                                    {
                                        GraphicsState st = g.Save(); g.SetClip(gp); float qh = 440 * ui, qw = qh * q.Width / q.Height;
                                        using (ImageAttributes ia = new ImageAttributes()) { ColorMatrix m = new ColorMatrix(); m.Matrix33 = 0.7f; m.Matrix00 = 0.75f; m.Matrix11 = 0.7f; ia.SetColorMatrix(m); g.DrawImage(q, new Rectangle((int)(cx - qw / 2), (int)(Ground - 60 * ui - qh), (int)qw, (int)qh), 0, 0, q.Width, q.Height, GraphicsUnit.Pixel, ia); }
                                        using (SolidBrush sheen = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) g.FillPolygon(sheen, new[] { new PointF(x + 30 * ui, top + 120 * ui), new PointF(x + 70 * ui, top + 120 * ui), new PointF(x + mw - 60 * ui, Ground - 60 * ui), new PointF(x + mw - 100 * ui, Ground - 60 * ui) });
                                        g.Restore(st);
                                    }
                                    using (Pen fr = new Pen(Color.FromArgb(255, 190, 140, 255), 7 * ui)) g.DrawPath(fr, gp);
                                }
                                GlowSprite.Draw(g, cx, top + 60 * ui, 120 * ui, 170, 110, 255, 0.35f);
                            }
                            break;
                        }
                    case 4:   // Inferno Sky: a cobalt sky; the flames are three painted frames that flicker in turn
                        Grad(g, Color.FromArgb(235, 14, 30, 120), Color.FromArgb(205, 30, 70, 190));
                        GlowSprite.Draw(g, W / 2, Ground, W * 0.7f, 80, 150, 255, 0.3f);
                        d.Flames = new Bitmap[3];
                        for (int f = 0; f < 3; f++)
                        {
                            Bitmap fb = new Bitmap(W, (int)(620 * ui), PixelFormat.Format32bppPArgb); Random fr = new Random(f * 13 + 1);
                            using (Graphics fg = Graphics.FromImage(fb))
                            {
                                fg.SmoothingMode = SmoothingMode.AntiAlias;
                                GlowSprite.Draw(fg, W / 2, fb.Height, W * 0.8f, 60, 120, 255, 0.35f);
                                for (int k = 0; k < 40; k++)   // tongues of flame: tapered, white-hot at the root, blue at the tips
                                {
                                    float x = (float)fr.NextDouble() * W, h = (200 + (float)fr.NextDouble() * 380) * ui, w = (60 + (float)fr.NextDouble() * 80) * ui, by = fb.Height, sway = (float)(fr.NextDouble() - 0.5) * w * 0.8f;
                                    for (int layer = 0; layer < 3; layer++)
                                    {
                                        float sh = new[] { 1f, 0.7f, 0.4f }[layer], ww = w * sh, hh = h * sh;
                                        using (GraphicsPath fp2 = new GraphicsPath())
                                        {
                                            fp2.AddBezier(x - ww / 2, by, x - ww * 0.55f, by - hh * 0.45f, x + sway * 0.6f - ww * 0.1f, by - hh * 0.7f, x + sway, by - hh);
                                            fp2.AddBezier(x + sway, by - hh, x + sway * 0.4f + ww * 0.25f, by - hh * 0.6f, x + ww * 0.55f, by - hh * 0.4f, x + ww / 2, by);
                                            fp2.CloseFigure();
                                            Color c0 = new[] { Color.FromArgb(150, 50, 100, 240), Color.FromArgb(190, 110, 180, 255), Color.FromArgb(230, 230, 245, 255) }[layer];
                                            using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(0, by + 1), new PointF(0, by - hh - 1), c0, Color.FromArgb(0, c0))) fg.FillPath(lb, fp2);
                                        }
                                    }
                                }
                            }
                            d.Flames[f] = fb;
                        }
                        break;
                    case 5:   // Eye of the Storm: a storm-dark sky walled in by cloud
                        Grad(g, Color.FromArgb(235, 12, 14, 26), Color.FromArgb(215, 22, 26, 40));
                        for (int k = 0; k < 200; k++)
                        {
                            double a = r.NextDouble() * Math.PI * 2; float rad = 0.62f + 0.33f * (float)r.NextDouble(), x = W / 2 + (float)Math.Cos(a) * W * 0.55f * rad, y = H / 2 + (float)Math.Sin(a) * H * 0.62f * rad;
                            GlowSprite.Draw(g, x, y, (70 + (float)r.NextDouble() * 110) * ui, 30, 34, 50, 0.6f);
                        }
                        break;
                }
            }
            d.Layer = b;
        }
        void Grad(Graphics g, Color top, Color bottom) { using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, -1), new PointF(0, H + 1), top, bottom)) g.FillRectangle(b, 0, 0, W, H); }

        // ---------------- drawing: the realm grows out of the fighter, around your windows; in a clash, split down a crackling border
        void DrawDomains(Graphics g, double t)
        {
            if (dom == null) return;
            Region keep = OpenClip(g);
            float border = -1;
            if (dom2 != null)
            {
                PointF a = FoePoint(dom.By), b = FoePoint(dom2.By); float fa = HpFrac(dom.By), fb = HpFrac(dom2.By), mid = (a.X + b.X) / 2;
                border = mid + (a.X < b.X ? 1 : -1) * (fa - fb) * W * 0.35f + (float)Math.Sin(t / 120) * 20 * ui;   // pushed toward whoever is losing
                border = Math.Max(80 * ui, Math.Min(W - 80 * ui, border));
            }
            foreach (Domain d in new[] { dom, dom2 })
            {
                if (d == null) continue;
                double k = t - d.T0, len = d.Len; float maxR = (float)Math.Sqrt(W * W + H * H);
                float rad = k < 700 ? maxR * (float)(k / 700) : k > len - 600 ? maxR * (float)Math.Max(0, (len - k) / 600) : maxR;
                GraphicsState st = g.Save();
                if (border >= 0)
                {
                    Domain other = d == dom ? dom2 : dom; bool left = FoePoint(d.By).X < FoePoint(other.By).X;   // each realm holds the side facing away from its rival
                    g.SetClip(left ? new RectangleF(0, 0, border, H) : new RectangleF(border, 0, W - border, H), CombineMode.Intersect);
                }
                if (d.Brush == null) d.Brush = new TextureBrush(d.Layer);   // (built once)
                g.FillEllipse(d.Brush, d.OX - rad, d.OY - rad, rad * 2, rad * 2);   // the realm, painted into its growing circle
                if (k >= 700) DrawDomainLive(g, d, t, k);
                g.Restore(st);
                if (k < 700) using (Pen ring = new Pen(Color.FromArgb((int)(200 * (1 - k / 700)), 255, 240, 220), 6 * ui)) g.DrawEllipse(ring, d.OX - rad, d.OY - rad, rad * 2, rad * 2);   // the realm's edge sweeping out
            }
            if (border >= 0)   // the crackling border
            {
                Random jr = new Random((int)(t / 60)); List<PointF> pts = new List<PointF>(); for (float y = 0; y <= H; y += 40 * ui) pts.Add(new PointF(border + (float)(jr.NextDouble() - 0.5) * 40 * ui, y));
                using (Pen p0 = new Pen(Color.FromArgb(120, 255, 230, 200), 18 * ui)) g.DrawLines(p0, pts.ToArray());
                using (Pen p1 = new Pen(Color.FromArgb(255, 255, 252, 240), 4 * ui)) g.DrawLines(p1, pts.ToArray());
            }
            g.Clip = keep; keep.Dispose();
        }
        void DrawDomainLive(Graphics g, Domain d, double t, double k)   // the moving parts of each realm
        {
            PointF fp = FoePoint(d.Foe);
            switch (d.Kind)
            {
                case 1: foreach (float[] b in d.Bits) if (b[4] == 1) DrawHammer(g, b[0], (float)(k - b[1])); break;
                case 2:
                    foreach (float[] s in d.Bits) if (s[4] == 9)   // drifting obsidian shards
                    {
                        float x = s[0] + (float)Math.Sin(t / 1800 + s[3]) * 30 * ui, y = s[1] + (float)Math.Cos(t / 2200 + s[3]) * 20 * ui, z = s[2]; double a = s[3] + t / 4000;
                        PointF[] pts = { new PointF(x + (float)Math.Cos(a) * z, y + (float)Math.Sin(a) * z), new PointF(x + (float)Math.Cos(a + 1.6) * z * 0.35f, y + (float)Math.Sin(a + 1.6) * z * 0.35f), new PointF(x - (float)Math.Cos(a) * z * 0.8f, y - (float)Math.Sin(a) * z * 0.8f), new PointF(x + (float)Math.Cos(a - 1.6) * z * 0.35f, y + (float)Math.Sin(a - 1.6) * z * 0.35f) };
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(250, 22, 12, 34))) g.FillPolygon(sb, pts); using (Pen sp = new Pen(Color.FromArgb(230, 190, 140, 255), 1.6f * ui)) g.DrawPolygon(sp, pts);
                    }
                    { float ex = W * 0.47f, ey = H * 0.28f, er = 170 * ui; double a = Math.Atan2(fp.Y - ey, fp.X - ex); float px = ex + (float)Math.Cos(a) * er * 0.25f, py = ey + (float)Math.Sin(a) * er * 0.25f;   // the pupil follows its prey
                      using (SolidBrush pb = new SolidBrush(Color.FromArgb(255, 8, 2, 14))) g.FillEllipse(pb, px - er * 0.13f, py - er * 0.6f, er * 0.26f, er * 1.2f); }
                    if (k > 700)   // chains of ice from every edge to the rival
                        foreach (PointF a0 in new[] { new PointF(0, H * 0.55f), new PointF(W, H * 0.45f), new PointF(W * 0.3f, H), new PointF(W * 0.7f, 0), new PointF(W, H * 0.9f) })
                        {
                            float reach = (float)Math.Min(1, (k - 700) / 500); int n = 16; double ang = Math.Atan2(fp.Y - a0.Y, fp.X - a0.X); float L = (float)Math.Sqrt((fp.X - a0.X) * (fp.X - a0.X) + (fp.Y - a0.Y) * (fp.Y - a0.Y)) * reach / n;
                            using (Pen cp = new Pen(Color.FromArgb(240, 200, 230, 255), 4 * ui))
                                for (int j = 0; j < n; j++)
                                {
                                    float x = a0.X + (float)Math.Cos(ang) * L * (j + 0.5f), y = a0.Y + (float)Math.Sin(ang) * L * (j + 0.5f); bool flat = j % 2 == 0; float hw = flat ? L * 0.62f : L * 0.45f, hh = flat ? 11 * ui : 17 * ui;
                                    GraphicsState st = g.Save(); g.TranslateTransform(x, y); g.RotateTransform((float)(ang * 180 / Math.PI)); g.DrawEllipse(cp, -hw / 2, -hh / 2, hw, hh); g.Restore(st);
                                }
                        }
                    break;
                case 4:
                    if (d.Flames != null) { Bitmap fb = d.Flames[(int)(t / 110) % 3]; g.DrawImageUnscaled(fb, 0, (int)(Ground - fb.Height + 20 * ui)); }   // the rising flames, flickering
                    foreach (float[] b in d.Bits) if (b[4] == 2 && b[3] == 0)   // a wyvern of blue fire, diving
                    {
                        float p = (float)Math.Min(1, (k - b[2]) / 1100), x = b[0] + (fp.X - b[0]) * p, y = b[1] + (fp.Y - b[1]) * p * p;
                        for (int j = 1; j <= 6; j++) GlowSprite.Draw(g, x - (fp.X - b[0]) * 0.05f * j, y - (fp.Y - b[1]) * 0.06f * j, (40 - j * 4) * ui, 110, 170, 255, 0.3f);
                        Bitmap fw = FireWyvern(); if (fw != null) { GraphicsState st = g.Save(); g.TranslateTransform(x, y); if (fp.X < b[0]) g.ScaleTransform(-1, 1); g.RotateTransform(25); g.DrawImageUnscaled(fw, -fw.Width / 2, -fw.Height / 2); g.Restore(st); }
                        GlowSprite.Draw(g, x, y, 70 * ui, 150, 200, 255, 0.5f);
                    }
                    break;
                case 5:
                    {
                        Random jr = new Random((int)(t / 40)); using (Pen sl = new Pen(Color.FromArgb(160, 190, 205, 235), 1.6f * ui)) for (int j = 0; j < 70; j++) { float x = (float)jr.NextDouble() * W, y = (float)jr.NextDouble() * Ground; g.DrawLine(sl, x, y, x - 40 * ui, y + 14 * ui); }
                        foreach (float[] b in d.Bits) if (b[4] == 3)   // bolts from every side
                        {
                            Random br = new Random((int)(b[0] + b[1])); List<PointF> pts = new List<PointF>(); float x = b[0], y = b[1];
                            for (int j = 0; j < 11; j++) { pts.Add(new PointF(x, y)); x += (fp.X - x) * 0.2f + (float)(br.NextDouble() - 0.5) * 50 * ui; y += (fp.Y - y) * 0.2f + (float)(br.NextDouble() - 0.5) * 50 * ui; }
                            pts.Add(fp);
                            using (Pen p0 = new Pen(Color.FromArgb(130, 140, 200, 255), 12 * ui)) g.DrawLines(p0, pts.ToArray()); using (Pen p1 = new Pen(Color.FromArgb(255, 245, 250, 255), 3 * ui)) g.DrawLines(p1, pts.ToArray());
                        }
                        GlowSprite.Draw(g, fp.X, fp.Y, 130 * ui, 170, 220, 255, 0.4f);
                        break;
                    }
            }
        }
        void DrawHammer(Graphics g, float x, float age)   // a molten hammer, rising up then slamming down
        {
            if (age > 1300) return; float drop = age < 420 ? (float)(age / 420) : 1, y = Ground - 30 * ui - (1 - drop * drop) * 520 * ui, fade = age > 1000 ? (1300 - age) / 300f : 1;
            GlowSprite.Draw(g, x, y - 60 * ui, 170 * ui, 255, 120, 30, 0.45f * fade);
            using (SolidBrush h = new SolidBrush(Color.FromArgb((int)(255 * fade), 70, 50, 44))) g.FillRectangle(h, x - 16 * ui, y - 360 * ui, 32 * ui, 300 * ui);
            using (SolidBrush hd = new SolidBrush(Color.FromArgb((int)(255 * fade), 84, 62, 56))) g.FillRectangle(hd, x - 110 * ui, y - 100 * ui, 220 * ui, 110 * ui);
            using (Pen e = new Pen(Color.FromArgb((int)(255 * fade), 255, 150, 50), 6 * ui)) g.DrawRectangle(e, x - 110 * ui, y - 100 * ui, 220 * ui, 110 * ui);
            using (Pen c = new Pen(Color.FromArgb((int)(230 * fade), 255, 210, 120), 3 * ui)) { g.DrawLine(c, x - 80 * ui, y - 70 * ui, x - 20 * ui, y - 40 * ui); g.DrawLine(c, x - 20 * ui, y - 40 * ui, x + 40 * ui, y - 75 * ui); }   // glowing seams
        }
        Bitmap fireWyvern; float fireWyvernUi;
        Bitmap FireWyvern()   // the frost dragon's shape, made of blue fire (painted once)
        {
            if (fireWyvern != null && fireWyvernUi == ui) return fireWyvern;
            Bitmap sp = Fun("dragon2-a"); if (sp == null) return null;
            int w = (int)(300 * ui), h = (int)(w * (float)sp.Height / sp.Width); Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b)) using (ImageAttributes ia = new ImageAttributes())
            { ColorMatrix m = new ColorMatrix(new float[][] { new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0.85f, 0 }, new float[] { 0.62f, 0.82f, 1, 0, 1 } }); ia.SetColorMatrix(m); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(sp, new Rectangle(0, 0, w, h), 0, 0, sp.Width, sp.Height, GraphicsUnit.Pixel, ia); }
            if (fireWyvern != null) fireWyvern.Dispose(); fireWyvern = b; fireWyvernUi = ui; return b;
        }
    }
}
