// More signature moves:
//   golem (magma):     7 eruption (lava geysers under the queen), 8 meteor shower, 9 volcano (a finisher at low health)
//   queen (dark magic): 10 shadow ravens, 11 obsidian prison, 12 skull beam
//   dragon (cobalt fire): 3 fire rain, 4 ring of fire
//   wyrm (storm):        3 chain lightning, 4 ball lightning
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        readonly List<float[]> geysers = new List<float[]>();   // x, age, delay, hit
        readonly List<float[]> ravens = new List<float[]>();    // x, y, vx, vy, age, phase
        readonly List<float[]> prisons = new List<float[]>();   // x, age, life
        readonly List<float[]> fireballs = new List<float[]>(); // x, y, vx, vy, age, delay
        readonly List<float[]> orbs = new List<float[]>();      // x, y, age
        float beamA = -1, beamFromX, beamFromY, beamToX, beamToY; double beamTick;
        float volcanoR = -1, volcanoX; Drake fireRingOn; double fireRingUntil, fireRingTick;
        readonly List<float[]> chains = new List<float[]>();    // from x, y, to x, y, age, delay

        // ---------------- the bosses' new moves (called from the duel's move switch)
        void StepNewBossMove(Duelist d, Duelist f, double t, float dt, double mt, float dist)
        {
            float h = DuelH(d.Kind);
            switch (d.Move)
            {
                case 30: case 31: StepBossCombo(d, f, t, dt, mt); break;   // the combos
                case 13: case 14: case 15: case 16:   // the atmosphere moves: the sky is theirs for a while
                    if (!IsAtmosPerformer(d)) { if (mt > 100 || !StartAtmos(d.Move - 12, d, t)) EndMove(d, t, 1500); }
                    else if (mt > AtmosLen) EndMove(d, t, 2500);
                    break;
                case 7:   // eruption: the golem punches the ground; three lava geysers burst up under the queen, one after another
                    if (mt > 500 && mt - dt * 1000 <= 500)
                    {
                        Snd("b-stomp"); FxBurst(0, d.X + d.Dir * 40 * ui, Ground - 6 * ui, 14, 200 * ui, 0.7f, 5 * ui);
                        for (int k = 0; k < 3; k++) geysers.Add(new float[] { f.X + (k - 1) * 70 * ui * d.Dir + (float)(rng.NextDouble() - 0.5) * 30 * ui, 0, 0.5f + k * 0.4f, 0 });
                    }
                    if (mt > 2200) EndMove(d, t, 4200);
                    break;
                case 8:   // meteor shower: rocks thrown up into the sky rain down across her side
                    if (mt > 400 && mt < 1000 && rng.NextDouble() < 0.4) Fx(1, d.X, d.Y - h * 0.9f, d.Dir * 120 * ui, -900 * ui, 1.2f, 7 * ui);   // up they go
                    if (mt > 400 && mt - dt * 1000 <= 400)
                    {
                        Snd("b-throw");
                        for (int k = 0; k < 6; k++)
                        {
                            float tx = f.X + (float)(rng.NextDouble() - 0.5) * 420 * ui;
                            duelShots.Add(new float[] { tx - 160 * ui * d.Dir, -60 * ui, 160 * ui * d.Dir, 720 * ui, 2, 0, -(1.1f + k * 0.22f) });
                        }
                    }
                    if (mt > 2600) EndMove(d, t, 5000);
                    break;
                case 9:   // volcano: the core overloads, then a huge molten blast
                    if (mt < 1300 && rng.NextDouble() < 0.6) Fx(0, d.X + (float)(rng.NextDouble() - 0.5) * 60 * ui, d.Y - h * (float)rng.NextDouble(), (float)(rng.NextDouble() - 0.5) * 120 * ui, -160 * ui, 0.6f, 5 * ui);
                    if (mt > 1300 && mt - dt * 1000 <= 1300)
                    {
                        Snd("b-boom"); volcanoR = 0; volcanoX = d.X;
                        FxBurst(0, d.X, d.Y - h * 0.5f, 60, 520 * ui, 1.2f, 6 * ui); FxBurst(1, d.X, d.Y - h * 0.4f, 16, 480 * ui, 1.4f, 7 * ui);
                        fissures.Add(new float[] { d.X - 520 * ui, d.X + 520 * ui, 0 });
                        if (dist < 620 * ui) HurtDuelist(f, 9, d.Dir * 600 * ui, t);
                        banner = "The ice golem erupts!"; bannerUntil = t + 2500;
                    }
                    if (mt > 2200) EndMove(d, t, 4000);
                    break;
                case 10:   // shadow ravens burst from her cloak and swarm the golem
                    if (mt > 300 && mt - dt * 1000 <= 300)
                    {
                        Snd("b-spell"); FxBurst(2, d.X, d.Y - h * 0.5f, 8, 100 * ui, 0.8f, 20 * ui);
                        for (int k = 0; k < 6; k++) ravens.Add(new float[] { d.X, d.Y - h * (0.3f + k * 0.08f), d.Dir * (220 + k * 30) * ui, -(160 + k * 40) * ui, 0, (float)rng.NextDouble() * 6 });
                    }
                    if (mt > 1500) EndMove(d, t, 4200);
                    break;
                case 11:   // obsidian prison: black crystals grow up around the golem and hold it, until it smashes free
                    if (mt > 400 && mt - dt * 1000 <= 400) { Snd("b-ice"); prisons.Add(new float[] { f.X, 0, 2.8f }); f.FrozenUntil = t + 2800; f.Move = 0; FxBurst(5, f.X, f.Y - DuelH(f.Kind) * 0.5f, 6, 90 * ui, 1f, 12 * ui); }
                    if (mt > 1200) EndMove(d, t, 5200);
                    break;
                case 12:   // skull beam: a sweeping violet beam from the ice skull on her staff
                    {
                        float sx = d.X + d.Dir * 34 * ui, sy = d.Y - h * 0.82f;
                        if (mt > 400 && mt < 1700)
                        {
                            float sweep = (float)((mt - 400) / 1300.0);
                            beamA = 1; beamFromX = sx; beamFromY = sy; beamToX = f.X + d.Dir * (1 - sweep) * 60 * ui; beamToY = f.Y - DuelH(f.Kind) * (0.85f - sweep * 0.7f);
                            if (t > beamTick) { beamTick = t + 300; HurtDuelist(f, 1, d.Dir * 40 * ui, t); FxBurst(5, beamToX, beamToY, 2, 80 * ui, 0.6f, 10 * ui); }
                        }
                        else if (mt >= 1700) { beamA = -1; EndMove(d, t, 4800); }
                        if (mt > 300 && mt - dt * 1000 <= 300) Snd("b-spell");
                    }
                    break;
            }
        }
        // ---------------- the dragons' new moves
        void StepNewDrakeMove(Drake d, Drake f, double t, float dt, double mt)
        {
            if (d.Move == 7) { StepDrakeCombo(d, f, t, dt, mt); return; }   // a combo
            if (d.Move == 5 || d.Move == 6)   // the atmosphere moves
            {
                int kind = d.Kind == 0 ? d.Move : d.Move + 2;
                if (!IsAtmosPerformer(d)) { if (mt > 100 || !StartAtmos(kind, d, t)) EndDrakeMove(d, t); }
                else if (mt > AtmosLen) EndDrakeMove(d, t);
                return;
            }
            PointF fb = new PointF(f.X, f.Y - 150 * DrakeScale / 0.42f);
            if (d.Kind == 0 && d.Move == 3)   // fire rain: blue fireballs falling across the wyrm
            {
                if (mt >= 0 && mt - dt * 1000 < 0.5) { Snd("b-roar"); for (int k = 0; k < 9; k++) fireballs.Add(new float[] { fb.X + (float)(rng.NextDouble() - 0.5) * 360 * ui - 120 * ui * d.Dir, Math.Max(-40 * ui, fb.Y - 420 * ui), 120 * ui * d.Dir, 560 * ui, 0, k * 0.15f }); }
                if (mt > 2200) EndDrakeMove(d, t);
            }
            else if (d.Kind == 0)   // ring of fire: the wyrm is trapped in a ring of blue flame
            {
                if (mt >= 0 && mt - dt * 1000 < 0.5) { Snd("b-breath"); fireRingOn = f; fireRingUntil = t + 2600; }
                if (mt > 2600) EndDrakeMove(d, t);
            }
            else if (d.Move == 3)   // chain lightning: a bolt that jumps from the wyrm to the dragon, to the snow below, and back
            {
                if (mt >= 0 && mt - dt * 1000 < 0.5)
                {
                    Snd("b-boom"); PointF m = Mouth(d);
                    chains.Add(new float[] { m.X, m.Y, fb.X, fb.Y, 0, 0 });
                    chains.Add(new float[] { fb.X, fb.Y, fb.X + 60 * ui, Ground - 4 * ui, 0, 0.18f });
                    chains.Add(new float[] { fb.X + 60 * ui, Ground - 4 * ui, fb.X - 20 * ui, fb.Y + 20 * ui, 0, 0.36f });
                }
                if (mt > 900) EndDrakeMove(d, t);
            }
            else   // ball lightning: a slow, crackling orb drifting at the dragon
            {
                if (mt >= 0 && mt - dt * 1000 < 0.5) { Snd("b-spell"); PointF m = Mouth(d); orbs.Add(new float[] { m.X, m.Y, 0 }); }
                if (mt > 1200) EndDrakeMove(d, t);
            }
        }

        void StepNewMoveFx(float dt)
        {
            double t = nowT;
            bool beaming = false; foreach (Duelist d in duelists) if (d.Kind == 1 && d.Move == 12 && !d.Leaving) beaming = true; if (!beaming) beamA = -1;   // (never a beam left hanging)
            for (int i = geysers.Count - 1; i >= 0; i--)
            {
                float[] gy = geysers[i]; gy[1] += dt;
                if (gy[1] > gy[2] && gy[3] == 0)   // it bursts
                {
                    gy[3] = 1; Snd("b-mortar"); FxBurst(0, gy[0], Ground - 10 * ui, 16, 380 * ui, 1f, 5 * ui);
                    foreach (Duelist d in duelists) if (d.Kind == 1 && !d.Leaving && Math.Abs(d.X - gy[0]) < 60 * ui) HurtDuelist(d, 4, 0, t);
                }
                if (gy[1] > gy[2] + 0.9f) geysers.RemoveAt(i);
            }
            for (int i = ravens.Count - 1; i >= 0; i--)
            {
                float[] r = ravens[i]; r[4] += dt; Duelist g = null; foreach (Duelist d in duelists) if (d.Kind == 0 && !d.Leaving) g = d;
                if (g == null) { ravens.RemoveAt(i); continue; }
                float tx = g.X + (float)Math.Sin(r[5] + r[4] * 3) * 30 * ui, ty = g.Y - DuelH(0) * 0.6f, dx = tx - r[0], dy = ty - r[1], L = (float)Math.Sqrt(dx * dx + dy * dy) + 1;
                r[2] += dx / L * 1100 * ui * dt; r[3] += dy / L * 1100 * ui * dt; r[2] *= 0.97f; r[3] *= 0.97f; r[0] += r[2] * dt; r[1] += r[3] * dt;
                if (L < 40 * ui || r[4] > 3) { if (L < 40 * ui) { HurtDuelist(g, 1, Math.Sign(r[2]) * 30 * ui, t); FxBurst(2, r[0], r[1], 3, 90 * ui, 0.6f, 14 * ui); } ravens.RemoveAt(i); }
            }
            for (int i = prisons.Count - 1; i >= 0; i--)
            {
                prisons[i][1] += dt;
                if (prisons[i][1] > prisons[i][2])   // the golem smashes free
                {
                    Snd("b-thunk"); for (int k = 0; k < 10; k++) Fx(1, prisons[i][0] + (float)(rng.NextDouble() - 0.5) * 140 * ui, Ground - 40 * ui * (float)rng.NextDouble(), (float)(rng.NextDouble() - 0.5) * 500 * ui, -(200 + (float)rng.NextDouble() * 300) * ui, 1f, 7 * ui);
                    foreach (Duelist d in duelists) if (d.Kind == 0 && Math.Abs(d.X - prisons[i][0]) < 100 * ui) HurtDuelist(d, 2, 0, t);
                    prisons.RemoveAt(i);
                }
            }
            if (volcanoR >= 0) { volcanoR += dt; if (volcanoR > 1.2f) volcanoR = -1; }
            // the dragons'
            for (int i = fireballs.Count - 1; i >= 0; i--)
            {
                float[] b = fireballs[i]; b[4] += dt; if (b[4] < b[5]) continue;
                b[0] += b[2] * dt; b[1] += b[3] * dt; if (rng.NextDouble() < 0.7) Fx(3, b[0], b[1], -b[2] * 0.1f, -b[3] * 0.1f, 0.4f, 12 * ui);
                bool hit = false;
                foreach (Drake d in drakes) if (d.Kind == 1 && Math.Abs(d.X - b[0]) < 140 * DrakeScale / 0.42f && Math.Abs(d.Y - 150 * DrakeScale / 0.42f - b[1]) < 70 * DrakeScale / 0.42f && nowT - d.LastHurt > 200) { d.Hp -= 1; d.Flinch = 1; d.LastHurt = nowT; hit = true; }
                if (hit || b[1] > Ground) { FxBurst(3, b[0], Math.Min(b[1], Ground - 4 * ui), 8, 200 * ui, 0.5f, 14 * ui); fireballs.RemoveAt(i); }
            }
            if (fireRingOn != null)
            {
                if (t > fireRingUntil || !drakes.Contains(fireRingOn)) fireRingOn = null;
                else if (t > fireRingTick) { fireRingTick = t + 500; if (nowT - fireRingOn.LastHurt > 300) { fireRingOn.Hp -= 1; fireRingOn.Flinch = 0.7f; fireRingOn.LastHurt = nowT; } }
            }
            for (int i = chains.Count - 1; i >= 0; i--)
            {
                float[] c = chains[i]; float before = c[4]; c[4] += dt;
                if (before <= c[5] && c[4] > c[5])
                {
                    FxBurst(4, c[2], c[3], 10, 420 * ui, 0.3f, 14 * ui);
                    foreach (Drake d in drakes) if (d.Kind == 0 && Math.Abs(d.X - c[2]) < 160 * ui && Math.Abs(d.Y - 150 * DrakeScale / 0.42f - c[3]) < 120 * ui && nowT - d.LastHurt > 150) { d.Hp -= 1; d.Flinch = 1; d.LastHurt = nowT; }
                }
                if (c[4] > c[5] + 0.3f) chains.RemoveAt(i);
            }
            for (int i = orbs.Count - 1; i >= 0; i--)
            {
                float[] o = orbs[i]; o[2] += dt; Drake target = null; foreach (Drake d in drakes) if (d.Kind == 0 && !d.Leaving) target = d;
                if (target == null || o[2] > 4.5f) { FxBurst(4, o[0], o[1], 10, 300 * ui, 0.3f, 12 * ui); orbs.RemoveAt(i); continue; }
                float tx = target.X, ty = target.Y - 150 * DrakeScale / 0.42f, dx = tx - o[0], dy = ty - o[1], L = (float)Math.Sqrt(dx * dx + dy * dy) + 1;
                o[0] += dx / L * 230 * ui * dt; o[1] += dy / L * 230 * ui * dt;
                if (rng.NextDouble() < 0.3) Fx(4, o[0], o[1], (float)(rng.NextDouble() - 0.5) * 400 * ui, (float)(rng.NextDouble() - 0.5) * 400 * ui, 0.2f, 12 * ui);
                if (L < 90 * ui) { Snd("b-boom"); FxBurst(4, o[0], o[1], 26, 560 * ui, 0.4f, 16 * ui); if (nowT - target.LastHurt > 150) { target.Hp -= 3; target.Flinch = 1; target.LastHurt = nowT; } orbs.RemoveAt(i); }
            }
        }

        // ---------------- how they look
        void DrawNewMoveFx(Graphics g, double t)
        {
            foreach (float[] gy in geysers)
            {
                if (gy[1] < gy[2]) { float w = (float)(0.5 + 0.5 * Math.Sin(t / 60)); GlowSprite.Draw(g, gy[0], Ground - 4 * ui, 40 * ui, 255, 120, 30, 0.4f + 0.3f * w); continue; }   // the ground bubbling first
                float k = (gy[1] - gy[2]) / 0.9f, hgt = (k < 0.4f ? k / 0.4f : 1 - (k - 0.4f) / 0.6f) * 380 * ui, a = Math.Max(0, 1 - k * 0.6f);
                GlowSprite.Draw(g, gy[0], Ground - hgt * 0.5f, hgt * 0.5f + 20 * ui, 255, 110, 20, 0.6f * a);
                using (LinearGradientBrush b = new LinearGradientBrush(new PointF(gy[0], Ground), new PointF(gy[0], Ground - hgt - 1), Color.FromArgb((int)(255 * a), 255, 220, 120), Color.FromArgb((int)(200 * a), 255, 90, 20)))
                    g.FillPolygon(b, new PointF[] { new PointF(gy[0] - 30 * ui, Ground), new PointF(gy[0] - 16 * ui, Ground - hgt), new PointF(gy[0] + 16 * ui, Ground - hgt), new PointF(gy[0] + 30 * ui, Ground) });
            }
            if (volcanoR >= 0)   // a ring of molten fire racing out along the ground
            {
                float k = volcanoR / 1.2f, r = 560 * ui * k, a = 1 - k;
                GlowSprite.Draw(g, volcanoX, Ground - 60 * ui, 200 * ui * (1 - k * 0.5f), 255, 140, 40, 0.7f * a);
                using (Pen p = new Pen(Color.FromArgb((int)(240 * a), 255, 170, 60), 10 * ui * a + 2)) g.DrawEllipse(p, volcanoX - r, Ground - 30 * ui - r * 0.12f, r * 2, r * 0.24f);
            }
            foreach (float[] r in ravens)   // a violet-black raven, wings flapping
            {
                float flap = (float)Math.Sin(r[4] * 22 + r[5]) * 16 * ui, dir = r[2] >= 0 ? 1 : -1;
                GlowSprite.Draw(g, r[0], r[1], 30 * ui, 120, 60, 200, 0.35f);   // a violet haze around it
                using (SolidBrush b = new SolidBrush(Color.FromArgb(245, 22, 12, 32)))
                {
                    g.FillPolygon(b, new PointF[] { new PointF(r[0] - 32 * ui, r[1] - flap), new PointF(r[0] - 12 * ui, r[1] - flap * 0.3f - 4 * ui), new PointF(r[0], r[1] + 5 * ui), new PointF(r[0] + 12 * ui, r[1] - flap * 0.3f - 4 * ui), new PointF(r[0] + 32 * ui, r[1] - flap), new PointF(r[0], r[1] - 5 * ui) });   // the wings
                    g.FillEllipse(b, r[0] - 11 * ui, r[1] - 6 * ui, 22 * ui, 12 * ui);   // the body
                    g.FillEllipse(b, r[0] + dir * 8 * ui, r[1] - 9 * ui, 10 * ui, 9 * ui);   // the head
                    g.FillPolygon(b, new PointF[] { new PointF(r[0] + dir * 16 * ui, r[1] - 6 * ui), new PointF(r[0] + dir * 24 * ui, r[1] - 3 * ui), new PointF(r[0] + dir * 16 * ui, r[1] - 2 * ui) });   // the beak
                    g.FillPolygon(b, new PointF[] { new PointF(r[0] - dir * 9 * ui, r[1] - 3 * ui), new PointF(r[0] - dir * 22 * ui, r[1] + 2 * ui), new PointF(r[0] - dir * 20 * ui, r[1] + 7 * ui), new PointF(r[0] - dir * 8 * ui, r[1] + 3 * ui) });   // the tail
                }
                GlowSprite.Draw(g, r[0] + dir * 14 * ui, r[1] - 5 * ui, 6 * ui, 210, 130, 255, 1f);   // a violet eye
            }
            foreach (float[] p in prisons)   // black crystals grown up around the golem
            {
                float grow = Math.Min(1, p[1] / 0.4f), crack = Math.Max(0, (p[1] - (p[2] - 0.5f)) / 0.5f);
                GlowSprite.Draw(g, p[0], Ground - 60 * ui, 110 * ui, 140, 80, 230, 0.35f);
                for (int j = 0; j < 7; j++)
                {
                    float off = (j - 3) * 26 * ui, hgt = (150 + (j % 3) * 50 - Math.Abs(j - 3) * 16) * ui * grow, lean = (j - 3) * 3 * ui;
                    PointF[] cr = { new PointF(p[0] + off - 15 * ui, Ground), new PointF(p[0] + off + lean, Ground - hgt), new PointF(p[0] + off + 15 * ui, Ground) };
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 30, 16, 44))) g.FillPolygon(b, cr);
                    using (Pen e = new Pen(Color.FromArgb(255, 190, 140, 255), 1.6f * ui)) g.DrawPolygon(e, cr);
                    if (crack > 0) using (Pen c = new Pen(Color.FromArgb((int)(255 * crack), 255, 170, 60), 1.4f * ui)) g.DrawLine(c, p[0] + off, Ground - hgt * 0.2f, p[0] + off + lean * 0.5f, Ground - hgt * 0.7f);   // the golem's heat cracking it
                }
            }
            if (beamA > 0)   // the skull beam
            {
                using (Pen p0 = new Pen(Color.FromArgb(90, 150, 80, 240), 26 * ui)) { p0.StartCap = LineCap.Round; p0.EndCap = LineCap.Round; g.DrawLine(p0, beamFromX, beamFromY, beamToX, beamToY); }
                using (Pen p1 = new Pen(Color.FromArgb(220, 190, 140, 255), 10 * ui)) { p1.StartCap = LineCap.Round; p1.EndCap = LineCap.Round; g.DrawLine(p1, beamFromX, beamFromY, beamToX, beamToY); }
                using (Pen p2 = new Pen(Color.FromArgb(255, 250, 240, 255), 3 * ui)) g.DrawLine(p2, beamFromX, beamFromY, beamToX, beamToY);
                GlowSprite.Draw(g, beamFromX, beamFromY, 30 * ui, 200, 160, 255, 0.9f); GlowSprite.Draw(g, beamToX, beamToY, 34 * ui, 200, 150, 255, 0.8f);
            }
            foreach (float[] b in fireballs) if (b[4] >= b[5]) { GlowSprite.Draw(g, b[0], b[1], 26 * ui, 70, 140, 255, 0.9f); GlowSprite.Draw(g, b[0], b[1], 10 * ui, 230, 248, 255, 1f); }
            if (fireRingOn != null)   // flames dancing on an ellipse around the wyrm
            {
                float cx = fireRingOn.X, cy = fireRingOn.Y - 150 * DrakeScale / 0.42f, rx = 200 * DrakeScale / 0.42f, ry = 110 * DrakeScale / 0.42f, left = (float)((fireRingUntil - nowT) / 2600.0), a = Math.Min(1, left * 4);
                for (int j = 0; j < 28; j++)
                {
                    double an = j * Math.PI * 2 / 28 + t / 500; float fx2 = cx + (float)Math.Cos(an) * rx, fy2 = cy + (float)Math.Sin(an) * ry, fl = (float)(0.7 + 0.3 * Math.Sin(t / 70 + j * 1.7));
                    GlowSprite.Draw(g, fx2, fy2 - 8 * ui * fl, 18 * ui * fl, 80, 150, 255, 0.9f * a); GlowSprite.Draw(g, fx2, fy2, 6 * ui, 230, 248, 255, a);
                }
            }
            foreach (float[] c in chains)
            {
                if (c[4] < c[5]) continue; float a = Math.Max(0, 1 - (c[4] - c[5]) / 0.3f); Random jr = new Random((int)(c[0] + c[1]) + (int)(t / 50));
                PointF[] pts = new PointF[9]; float nx = -(c[3] - c[1]), ny = c[2] - c[0], nl = (float)Math.Sqrt(nx * nx + ny * ny) + 1; nx /= nl; ny /= nl;
                for (int j = 0; j < 9; j++) { float k = j / 8f, off = (j == 0 || j == 8) ? 0 : (float)(jr.NextDouble() - 0.5) * 40 * ui; pts[j] = new PointF(c[0] + (c[2] - c[0]) * k + nx * off, c[1] + (c[3] - c[1]) * k + ny * off); }
                using (Pen p1 = new Pen(Color.FromArgb((int)(110 * a), 120, 200, 255), 9 * ui)) g.DrawLines(p1, pts);
                using (Pen p2 = new Pen(Color.FromArgb((int)(255 * a), 240, 252, 255), 2.6f * ui)) g.DrawLines(p2, pts);
                GlowSprite.Draw(g, c[2], c[3], 40 * ui, 180, 230, 255, 0.7f * a);
            }
            foreach (float[] o in orbs) { GlowSprite.Draw(g, o[0], o[1], 46 * ui, 120, 200, 255, 0.6f); GlowSprite.Draw(g, o[0], o[1], 18 * ui, 230, 250, 255, 1f); DrawArcs(g, o[0], o[1], 40 * ui, t); }
        }
    }
}
