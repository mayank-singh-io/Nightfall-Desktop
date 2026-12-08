// Each big fighter has its own signature look, so their moves never blur together:
//   the ice golem:   magma and stone (lava fissures, molten boulders, embers, rock chunks)
//   the snow queen:  dark arcane magic in violet and silver (runes, magic circles, violet smoke)
//   the frost dragon: cobalt fire (blue flame trails, a tornado of blue fire)
//   the ice wyrm:    storm and electricity (thunderclouds, crackling arcs, sparks)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        // ---------------- one small effects system for all of them
        // x, y, vx, vy, age, life, kind, size, seed
        // kinds: 0 ember, 1 rock chunk, 2 violet smoke, 3 blue flame, 4 electric spark, 5 rune
        readonly List<float[]> sfx = new List<float[]>();
        readonly List<float[]> fissures = new List<float[]>();   // x0, x1, age (a glowing crack along the ground)
        readonly List<float[]> clouds = new List<float[]>();     // x, y, age, life
        void Fx(int kind, float x, float y, float vx, float vy, float life, float size)
        {
            if (sfx.Count >= 320) return;
            sfx.Add(new float[] { x, y, vx, vy, 0, life, kind, size, (float)rng.NextDouble() * 1000 });
        }
        void FxBurst(int kind, float x, float y, int n, float speed, float life, float size)
        {
            for (int i = 0; i < n; i++)
            {
                double a = rng.NextDouble() * Math.PI * 2; float sp = speed * (0.4f + (float)rng.NextDouble() * 0.8f);
                Fx(kind, x, y, (float)Math.Cos(a) * sp, (float)Math.Sin(a) * sp - (kind == 1 || kind == 0 ? speed * 0.6f : 0), life * (0.7f + (float)rng.NextDouble() * 0.6f), size * (0.6f + (float)rng.NextDouble() * 0.8f));
            }
        }
        void StepSfx(float dt)
        {
            for (int i = sfx.Count - 1; i >= 0; i--)
            {
                float[] p = sfx[i]; p[4] += dt;
                int k = (int)p[6];
                if (k == 0 || k == 1) p[3] += (k == 1 ? 900 : 420) * ui * dt;   // embers and rocks fall
                else if (k == 2) { p[2] *= 0.96f; p[3] -= 30 * ui * dt; }      // smoke drifts up and slows
                else if (k == 3) { p[2] *= 0.94f; p[3] -= 60 * ui * dt; }      // flames rise
                else if (k == 4) { p[2] *= 0.9f; p[3] *= 0.9f; }
                else if (k == 5) { p[3] -= 20 * ui * dt; }
                else if (k == 6) { p[2] *= 0.95f; p[3] += 300 * ui * dt; }   // powder snow, settling
                else if (k == 15) { p[2] *= 0.97f; p[3] *= 0.97f; }   // smoke, slowing
                else if (k == 10) { p[2] = (float)Math.Sin(p[4] * 1.2 + p[8]) * 22 * ui + 15 * ui; }   // ash, drifting
                else if (k == 11) { p[3] += 600 * ui * dt; }   // a drip falling
                else if (k == 9) { p[2] = (float)Math.Sin(p[4] * 1.4 + p[8]) * 28 * ui; }   // violet flakes, swaying
                p[0] += p[2] * dt; p[1] += p[3] * dt;
                if (k == 1 && p[1] > Ground) { p[1] = Ground; p[3] *= -0.3f; p[2] *= 0.6f; }
                if (p[4] > p[5]) sfx.RemoveAt(i);
            }
            for (int i = fissures.Count - 1; i >= 0; i--) { fissures[i][2] += dt; if (fissures[i][2] > 2.2f) fissures.RemoveAt(i); }
            for (int i = clouds.Count - 1; i >= 0; i--) { clouds[i][2] += dt; if (clouds[i][2] > clouds[i][3]) clouds.RemoveAt(i); }
        }
        // a rune: a few strokes, the same shape every time for the same seed
        void DrawRune(Graphics g, Pen p, float x, float y, float s, int seed)
        {
            Random r = new Random(seed);
            for (int k = 0; k < 3; k++)
            {
                float x1 = x + (float)(r.NextDouble() - 0.5) * s, y1 = y + (float)(r.NextDouble() - 0.5) * s * 1.4f;
                float x2 = x + (float)(r.NextDouble() - 0.5) * s, y2 = y + (float)(r.NextDouble() - 0.5) * s * 1.4f;
                g.DrawLine(p, x1, y1, x2, y2);
            }
        }
        void DrawSfx(Graphics g, double t)
        {
            if (sfx.Count == 0 && fissures.Count == 0 && clouds.Count == 0) return;
            Region keepClip = OpenClip(g);   // effects stay off your open windows
            try { DrawSfxInner(g, t); } finally { g.Clip = keepClip; keepClip.Dispose(); }
        }
        void DrawSfxInner(Graphics g, double t)
        {
            foreach (float[] f in fissures)   // the golem's lava fissure: a jagged glowing crack that cools
            {
                float a = Math.Max(0, 1 - f[2] / 2.2f); if (a <= 0) continue;
                float x0 = Math.Min(f[0], f[1]), x1 = Math.Max(f[0], f[1]); List<PointF> pts = new List<PointF>(); Random r = new Random((int)x0);
                for (float x = x0; x < x1; x += 12 * ui) pts.Add(new PointF(x, Ground - 2 * ui - (float)r.NextDouble() * 5 * ui));
                if (pts.Count < 2) continue;
                PointF[] arr = pts.ToArray();
                using (Pen p0 = new Pen(Color.FromArgb((int)(70 * a), 255, 110, 20), 26 * ui)) g.DrawLines(p0, arr);
                using (Pen p1 = new Pen(Color.FromArgb((int)(170 * a), 255, 120, 30), 12 * ui)) g.DrawLines(p1, arr);
                using (Pen p2 = new Pen(Color.FromArgb((int)(255 * a), 255, 220, 120), 4.5f * ui)) g.DrawLines(p2, arr);
                using (Pen p3 = new Pen(Color.FromArgb((int)(200 * (1 - a)), 40, 30, 30), 2 * ui)) g.DrawLines(p3, arr);   // cooled to black
            }
            foreach (float[] c in clouds)   // the wyrm's thundercloud, gathering and flickering
            {
                float k = c[2] / c[3], a = k < 0.2f ? k / 0.2f : k > 0.8f ? (1 - k) / 0.2f : 1;
                for (int j = 0; j < 6; j++)
                {
                    float cx = c[0] + (j - 2.5f) * 34 * ui, cy = c[1] + (float)Math.Sin(j * 1.7) * 10 * ui, r2 = (34 + (j % 3) * 10) * ui;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(210 * a), 34, 38, 58))) g.FillEllipse(b, cx - r2, cy - r2 * 0.7f, r2 * 2, r2 * 1.4f);
                }
                if ((int)(t / 90 + c[0]) % 5 == 0) GlowSprite.Draw(g, c[0], c[1], 110 * ui, 150, 210, 255, 0.35f * a);   // flickers inside
            }
            foreach (float[] p in sfx)
            {
                float k = p[4] / p[5], a = Math.Max(0, 1 - k), s = p[7];
                switch ((int)p[6])
                {
                    case 0: GlowSprite.Draw(g, p[0], p[1], s * 3.2f, 255, 140 + (int)(80 * a), 40, 1f * a); GlowSprite.Draw(g, p[0], p[1], s, 255, 240, 200, a); break;   // ember
                    case 1:   // rock chunk, still glowing at the edge
                        {
                            float r = s; Random rr = new Random((int)p[8]);
                            PointF[] poly = new PointF[5]; for (int j = 0; j < 5; j++) { double an = j * Math.PI * 2 / 5 + p[4] * 6; float rad = r * (0.7f + (float)rr.NextDouble() * 0.5f); poly[j] = new PointF(p[0] + (float)Math.Cos(an) * rad, p[1] + (float)Math.Sin(an) * rad); }
                            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * Math.Min(1, a * 2)), 52, 44, 44))) g.FillPolygon(b, poly);
                            using (Pen e = new Pen(Color.FromArgb((int)(200 * a), 255, 130, 40), Math.Max(1, ui))) g.DrawPolygon(e, poly);
                            break;
                        }
                    case 2: GlowSprite.Draw(g, p[0], p[1], s * (1 + k * 1.5f), 120, 60, 190, 0.55f * a); GlowSprite.Draw(g, p[0], p[1], s * 0.5f, 40, 10, 60, 0.5f * a); break;   // violet smoke
                    case 3: GlowSprite.Draw(g, p[0], p[1], s * (2f - k * 0.8f), k < 0.3f ? 220 : 70, k < 0.3f ? 245 : 140, 255, a); if (k < 0.4f) GlowSprite.Draw(g, p[0], p[1], s * 0.6f, 240, 250, 255, 1 - k / 0.4f); break;   // blue flame
                    case 4:   // electric spark: a short zigzag
                        using (Pen e = new Pen(Color.FromArgb((int)(255 * a), 230, 250, 255), Math.Max(1, 2.5f * ui)))
                        { float sp = (float)Math.Sqrt(p[2] * p[2] + p[3] * p[3]) + 1, ux = p[2] / sp * s, uy = p[3] / sp * s; g.DrawLines(e, new PointF[] { new PointF(p[0], p[1]), new PointF(p[0] - ux * 0.5f + uy * 0.4f, p[1] - uy * 0.5f - ux * 0.4f), new PointF(p[0] - ux, p[1] - uy) }); }
                        break;
                    case 6: GlowSprite.Draw(g, p[0], p[1], s * (1 + k), 240, 246, 255, 0.75f * a); break;   // powder snow
                    case 7: { float fl = 0.6f + 0.4f * (float)Math.Sin(t / 70 + p[8]); GlowSprite.Draw(g, p[0], p[1], s * 2.4f * fl, 255, 150, 50, 0.85f * Math.Min(1, a * 2)); break; }   // an ember rising
                    case 8: GlowSprite.Draw(g, p[0], p[1], s * 2f, 110, 170, 255, 0.8f * Math.Min(1, a * 3) * duelWx); GlowSprite.Draw(g, p[0], p[1], s * 0.6f, 230, 245, 255, Math.Min(1, a * 3) * duelWx); break;   // a blue spark
                    case 9: using (SolidBrush b9 = new SolidBrush(Color.FromArgb((int)(220 * Math.Min(1, a * 3) * duelWx), 220, 200, 255))) g.FillEllipse(b9, p[0] - s, p[1] - s, s * 2, s * 2); GlowSprite.Draw(g, p[0], p[1], s * 2.2f, 170, 120, 255, 0.35f * Math.Min(1, a * 3) * duelWx); break;   // violet-tinged snow
                    case 15: GlowSprite.Draw(g, p[0], p[1], s * (1 + k * 1.4f), 70, 62, 60, 0.45f * a); break;   // dark smoke
                    case 10: using (SolidBrush ab = new SolidBrush(Color.FromArgb((int)(210 * Math.Min(1, a * 2)), 70, 64, 66))) g.FillEllipse(ab, p[0] - s, p[1] - s * 0.7f, s * 2, s * 1.4f); break;   // ash
                    case 11: using (Pen dp = new Pen(Color.FromArgb((int)(220 * a), 190, 225, 255), Math.Max(1, 2 * ui))) g.DrawLine(dp, p[0], p[1], p[0], p[1] - 9 * ui); break;   // meltwater
                    case 14: GlowSprite.Draw(g, p[0], p[1], s * 2.6f, 110, 170, 255, 0.95f * Math.Min(1, a * 2)); break;   // inferno ember
                    case 5:   // a rune, fading
                        using (Pen e = new Pen(Color.FromArgb((int)(230 * a), 200, 160, 255), Math.Max(1, 1.6f * ui))) { e.StartCap = LineCap.Round; e.EndCap = LineCap.Round; DrawRune(g, e, p[0], p[1], s, (int)p[8]); }
                        GlowSprite.Draw(g, p[0], p[1], s, 150, 90, 230, 0.35f * a);
                        break;
                }
            }
        }

        // ---------------- the queen's magic circle (her frost nova, now a rune circle that binds)
        void DrawRuneCircle(Graphics g, float x, float y, float r, float a, double t)
        {
            GlowSprite.Draw(g, x, y, r * 0.9f, 130, 70, 220, 0.6f * a);
            using (Pen p0 = new Pen(Color.FromArgb((int)(90 * a), 150, 90, 240), 14 * ui)) g.DrawEllipse(p0, x - r, y - r * 0.35f, r * 2, r * 0.7f);
            using (Pen p = new Pen(Color.FromArgb((int)(255 * a), 210, 170, 255), 5 * ui)) g.DrawEllipse(p, x - r, y - r * 0.35f, r * 2, r * 0.7f);
            using (Pen p = new Pen(Color.FromArgb((int)(200 * a), 230, 220, 255), 2 * ui)) g.DrawEllipse(p, x - r * 0.78f, y - r * 0.27f, r * 1.56f, r * 0.54f);
            using (Pen p = new Pen(Color.FromArgb((int)(170 * a), 190, 140, 255), 1.5f * ui))   // a star inside
            {
                PointF[] st = new PointF[6]; for (int j = 0; j < 5; j++) { double an = t / 900 + j * Math.PI * 4 / 5; st[j] = new PointF(x + (float)Math.Cos(an) * r * 0.75f, y + (float)Math.Sin(an) * r * 0.26f); } st[5] = st[0];
                g.DrawLines(p, st);
            }
            using (Pen p = new Pen(Color.FromArgb((int)(255 * a), 245, 230, 255), 2.4f * ui))   // runes riding the ring
                for (int j = 0; j < 12; j++) { double an = -t / 700 + j * Math.PI / 6; DrawRune(g, p, x + (float)Math.Cos(an) * r * 0.89f, y + (float)Math.Sin(an) * r * 0.31f, 15 * ui, j * 31 + 7); }
        }
        // the golem bound by her magic: rune rings around it
        void DrawBind(Graphics g, float x, float y, float h, double t)
        {
            for (int j = 0; j < 3; j++)
            {
                float yy = y - h * (0.25f + j * 0.25f), rr = h * 0.42f;
                using (Pen p = new Pen(Color.FromArgb(220, 180, 130, 255), 3 * ui)) g.DrawEllipse(p, x - rr, yy - rr * 0.18f, rr * 2, rr * 0.36f);
                using (Pen p = new Pen(Color.FromArgb(255, 235, 215, 255), 1.4f * ui)) for (int k = 0; k < 4; k++) { double an = t / 500 * (j % 2 == 0 ? 1 : -1) + k * Math.PI / 2; DrawRune(g, p, x + (float)Math.Cos(an) * rr, yy + (float)Math.Sin(an) * rr * 0.18f, 7 * ui, j * 10 + k); }
            }
            GlowSprite.Draw(g, x, y - h * 0.5f, h * 0.55f, 140, 80, 230, 0.3f);
        }

        // ---------------- the wyrm's crackling aura while it lunges
        void DrawArcs(Graphics g, float x, float y, float r, double t)
        {
            Random jr = new Random((int)(t / 50));
            for (int k = 0; k < 7; k++)
            {
                double a0 = jr.NextDouble() * Math.PI * 2; PointF[] pts = new PointF[5];
                for (int j = 0; j < 5; j++) { double a = a0 + j * 0.35; float rad = r * (0.7f + (float)jr.NextDouble() * 0.5f); pts[j] = new PointF(x + (float)Math.Cos(a) * rad, y + (float)Math.Sin(a) * rad * 0.6f); }
                using (Pen p1 = new Pen(Color.FromArgb(130, 120, 210, 255), 9 * ui)) g.DrawLines(p1, pts);
                using (Pen p2 = new Pen(Color.FromArgb(255, 240, 252, 255), 2.6f * ui)) g.DrawLines(p2, pts);
            }
            GlowSprite.Draw(g, x, y, r * 1.1f, 120, 210, 255, 0.45f);
        }

        // ---------------- the dragon's tornado of blue fire (its wing gust)
        void DrawFireTornado(Graphics g, float x, float y, float a, double t)
        {
            GlowSprite.Draw(g, x, y - 30 * ui, 120 * ui, 60, 120, 255, 0.45f * a);
            for (int j = 0; j < 44; j++)
            {
                float h = j / 43f, rad = (18 + h * 70) * ui, an = (float)(t / 80 + j * 0.75);
                float px = x + (float)Math.Cos(an) * rad, py = y + 90 * ui - h * 230 * ui;
                GlowSprite.Draw(g, px, py, (14 + h * 12) * ui, h < 0.3f ? 230 : 90, h < 0.3f ? 248 : 160, 255, 0.9f * a);
                if (j % 3 == 0) GlowSprite.Draw(g, px, py, 5 * ui, 245, 252, 255, a);
            }
        }
    }
}
