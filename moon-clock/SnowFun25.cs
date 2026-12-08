// Combos: quick chains of hits, now and then (C fires one when you're in control).
//   golem: Rockfall Rush (punch, punch, an uppercut that launches, a slam as the rival lands)   [boss move 30]
//   queen: Shard Waltz (three blinks leave a ring of shards, which detonate together)          [boss move 31]
//   dragon: Claw, Tail, Blaze (a swooping claw, a tail whip, point-blank blue fire)             [drake move 7]
//   wyrm: Thunder Coil (it coils around its rival, three shocks, then flings it away)           [drake move 7]
// Finishers: when a fighter is beaten, black bars slide in and the winner ends it (about 3 s).
//   golem: Entombed   queen: Frozen Requiem   dragon: Blue Pyre   wyrm: Judgment Bolt
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        readonly List<float[]> comboFx = new List<float[]>();   // kind, x, y, born, a, b (1 punch star, 2 claw marks, 3 tail arc, 4 coil, 5 shock, 6 afterimage, 7 hanging shard)
        float ComboAge(float[] c) { return (float)(nowT - c[3]); }

        // ---------------- the golem and the queen
        void StepBossCombo(Duelist d, Duelist f, double t, float dt, double mt)
        {
            if (f == null || f.Leaving) { AbortCombo(d, t); return; }
            f.FrozenUntil = Math.Max(f.FrozenUntil, t + 150);   // caught in it
            if (d.Move == 30)   // Rockfall Rush
            {
                float stand = f.X - d.Dir * 130 * ui;
                if (mt < 300) d.X += (stand - d.X) * Math.Min(1, dt * 10);
                PointF fb = new PointF(f.X, f.Y - DuelH(f.Kind) * 0.55f);
                if (Crossed(mt, dt, 350) || Crossed(mt, dt, 650)) { HurtDuelist(f, 1, d.Dir * 60 * ui, t); comboFx.Add(new float[] { 1, fb.X - d.Dir * 30 * ui, fb.Y, (float)t, 0, 0 }); Snd("b-thunk"); Shake(5 * ui, 150); }
                if (Crossed(mt, dt, 950)) { HurtDuelist(f, 2, 0, t); f.AirV = 1050 * ui; comboFx.Add(new float[] { 1, fb.X, fb.Y - 40 * ui, (float)t, 1, 0 }); Snd("b-stomp"); Shake(9 * ui, 250); }
                if (mt > 1300 && f.Air <= 0 && d.BlinkTo == 0) { d.BlinkTo = 1; HurtDuelist(f, 2, d.Dir * 200 * ui, t); Shake(14 * ui, 450); Snd("b-stomp"); fissures.Add(new float[] { f.X - 260 * ui, f.X + 260 * ui, 0 }); FxBurst(0, f.X, Ground - 10 * ui, 22, 340 * ui, 0.9f, 5 * ui); FxBurst(1, f.X, Ground - 10 * ui, 8, 300 * ui, 1f, 8 * ui); }
                if (mt > 2200) { d.BlinkTo = 0; EndMove(d, t, 2600); }
            }
            else   // Shard Waltz
            {
                if (d.LeapX0 == 0) d.LeapX0 = d.X;
                for (int j = 0; j < 3; j++)
                    if (Crossed(mt, dt, 50 + j * 350))
                    {
                        comboFx.Add(new float[] { 6, d.X, d.Y, (float)t, d.Dir, 0 });   // an afterimage where she was
                        float[] spots = { -260, 260, -190 }; d.X = Math.Max(80 * ui, Math.Min(W - 80 * ui, f.X + spots[j] * ui)); d.Dir = f.X > d.X ? 1 : -1; Snd("b-spell");
                        for (int s = 0; s < 5; s++) { double a = (j * 5 + s) * Math.PI * 2 / 15; comboFx.Add(new float[] { 7, f.X + (float)Math.Cos(a) * 110 * ui, f.Y - DuelH(f.Kind) * 0.55f + (float)Math.Sin(a) * 90 * ui, (float)t, (float)a, 0 }); }
                    }
                if (Crossed(mt, dt, 1500))   // they detonate together
                {
                    comboFx.RemoveAll(c => c[0] == 7); PointF fb = new PointF(f.X, f.Y - DuelH(f.Kind) * 0.55f);
                    HurtDuelist(f, 4, 0, t); FxBurst(5, fb.X, fb.Y, 30, 420 * ui, 0.7f, 12 * ui); FxBurst(2, fb.X, fb.Y, 10, 200 * ui, 1f, 40 * ui); Flash(Color.FromArgb(200, 160, 255), 0.35f); Shake(10 * ui, 350); Snd("b-ice");
                }
                if (mt > 1900 && d.LeapX0 != 0) { comboFx.Add(new float[] { 6, d.X, d.Y, (float)t, d.Dir, 0 }); d.X = d.LeapX0; d.LeapX0 = 0; }   // back to her place
                if (mt > 2400) EndMove(d, t, 2600);
            }
        }
        void AbortCombo(Duelist d, double t) { d.BlinkTo = 0; if (d.LeapX0 != 0) { comboFx.Add(new float[] { 6, d.X, d.Y, (float)t, d.Dir, 0 }); d.X = d.LeapX0; d.LeapX0 = 0; } comboFx.RemoveAll(c => c[0] == 7); EndMove(d, t, 1500); }   // an interrupted combo tidies up: back home, the hanging shards gone
        static bool Crossed(double mt, float dt, double at) { return mt >= at && mt - dt * 1000 < at; }

        // ---------------- the dragons
        void StepDrakeCombo(Drake d, Drake f, double t, float dt, double mt)
        {
            if (f == null || !drakes.Contains(f) || f.Leaving) { d.Move = 0; d.NextMove = t + 2000; return; }
            float off = 150 * DrakeScale / 0.42f; PointF fb = new PointF(f.X, f.Y - off);
            if (d.Kind == 0)   // Claw, Tail, Blaze
            {
                if (mt < 450) { d.X += (f.X - d.Dir * 90 * ui - d.X) * Math.Min(1, dt * 8); d.Y += (f.Y - 30 * ui - d.Y) * Math.Min(1, dt * 8); d.Dir = f.X > d.X ? 1 : -1; }
                if (Crossed(mt, dt, 450)) { DrakeHit(f, 2, d.Dir * 200 * ui); comboFx.Add(new float[] { 2, fb.X, fb.Y, (float)t, d.Dir, 0 }); Snd("b-thunk"); }
                if (mt > 450 && mt < 900) { d.X += d.Dir * 300 * ui * dt; }
                if (Crossed(mt, dt, 900)) { d.Dir = f.X > d.X ? 1 : -1; DrakeHit(f, 2, d.Dir * 300 * ui); comboFx.Add(new float[] { 3, fb.X, fb.Y, (float)t, d.Dir, 0 }); Snd("b-thunk"); Shake(6 * ui, 200); }
                if (mt > 900 && mt < 1400) { d.X += (f.X - d.Dir * 170 * ui - d.X) * Math.Min(1, dt * 6); d.Y += (f.Y - d.Y) * Math.Min(1, dt * 6); }
                if (Crossed(mt, dt, 1400)) { d.Dir = f.X > d.X ? 1 : -1; Snd("b-breath"); d.BreathUntil = t + 600; PointF m = Mouth(d); d.BreathLen = Math.Min(360 * ui, (float)Math.Sqrt((fb.X - m.X) * (fb.X - m.X) + (fb.Y - m.Y) * (fb.Y - m.Y)) + 60 * ui); d.BreathAngle = (float)(Math.Atan2(fb.Y - m.Y, Math.Abs(fb.X - m.X) + 1) * 180 / Math.PI); DrakeHit(f, 2, d.Dir * 200 * ui); FxBurst(3, fb.X, fb.Y, 18, 260 * ui, 0.6f, 20 * ui); }
                if (mt > 2000) { d.Move = 0; d.NextMove = t + 2600 + rng.NextDouble() * 1500; }
            }
            else   // Thunder Coil
            {
                if (mt < 400) { d.X += (f.X + d.Dir * 40 * ui - d.X) * Math.Min(1, dt * 9); d.Y += (f.Y - d.Y) * Math.Min(1, dt * 9); }
                else if (mt < 1600)
                {
                    d.X = f.X + (float)Math.Cos(mt / 120) * 60 * ui; d.Y = f.Y + (float)Math.Sin(mt / 120) * 30 * ui; f.VX = 0; f.VY = 0; f.Flinch = 0.6f;   // coiled round it
                    if (Crossed(mt, dt, 420)) comboFx.Add(new float[] { 4, 0, 0, (float)t, 0, 0 });
                    foreach (double at in new[] { 700.0, 1000, 1300 }) if (Crossed(mt, dt, at)) { DrakeHit(f, 1, 0); comboFx.Add(new float[] { 5, fb.X, fb.Y, (float)t, 0, 0 }); Flash(Color.FromArgb(200, 225, 255), 0.18f); Snd("b-boom"); }
                }
                if (Crossed(mt, dt, 1600)) { comboFx.RemoveAll(c => c[0] == 4); int dir = f.X > W / 2 ? -1 : 1; f.VX = dir * 900 * ui; f.VY = -300 * ui; DrakeHit(f, 2, 0); brawlBolts.Add(new float[] { d.X, d.Y - off, fb.X + dir * 200 * ui, fb.Y, 0 }); Shake(10 * ui, 350); Snd("b-boom"); }
                if (mt > 2200) { d.Move = 0; d.NextMove = t + 2600 + rng.NextDouble() * 1500; }
            }
        }
        void DrakeHit(Drake f, int dmg, float push) { f.Hp -= dmg; f.Flinch = 1; f.LastHurt = nowT; f.VX += push; }

        void StepCombos(float dt)
        {
            comboFx.RemoveAll(c => ComboAge(c) > (c[0] == 7 ? 2000 : c[0] == 4 ? 1300 : c[0] == 6 ? 600 : 400));
        }
        void DrawCombos(Graphics g, double t)
        {
            foreach (float[] c in comboFx)
            {
                float age = ComboAge(c), a;
                switch ((int)c[0])
                {
                    case 1: a = 1 - age / 400; { float r = (c[4] > 0 ? 34 : 24) * ui * (0.6f + 0.4f * (1 - a)); GlowSprite.Draw(g, c[1], c[2], r * 2.2f, 255, 160, 60, 0.6f * a); PointF[] st = new PointF[16]; for (int k = 0; k < 16; k++) { double an = k * Math.PI / 8; float rr = k % 2 == 0 ? r : r * 0.4f; st[k] = new PointF(c[1] + (float)Math.Cos(an) * rr, c[2] + (float)Math.Sin(an) * rr); } using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(240 * a), 255, 250, 235))) g.FillPolygon(b, st); } break;
                    case 2: a = 1 - age / 400; using (Pen p = new Pen(Color.FromArgb((int)(240 * a), 240, 248, 255), 3 * ui)) for (int k = -1; k <= 1; k++) g.DrawLine(p, c[1] - c[4] * 30 * ui + k * 12 * ui, c[2] - 40 * ui, c[1] + c[4] * 10 * ui + k * 12 * ui, c[2] + 30 * ui); break;
                    case 3: a = 1 - age / 400; using (Pen p = new Pen(Color.FromArgb((int)(230 * a), 200, 225, 255), 6 * ui)) g.DrawArc(p, c[1] - 90 * ui, c[2] - 70 * ui, 180 * ui, 140 * ui, c[4] > 0 ? 200 : -20, 140); break;
                    case 4:
                        {
                            Drake w = null, f = null; foreach (Drake k in drakes) if (k.Kind == 1 && k.Move == 7) w = k; if (w != null) foreach (Drake k in drakes) if (k != w && k.Kind == 0) f = k;
                            if (f == null) break; PointF fb = new PointF(f.X, f.Y - 150 * DrakeScale / 0.42f);
                            using (Pen p = new Pen(Color.FromArgb(230, 150, 200, 240), 12 * ui)) g.DrawEllipse(p, fb.X - 75 * ui, fb.Y - 45 * ui, 150 * ui, 90 * ui);   // the coil
                            using (Pen p2 = new Pen(Color.FromArgb(200, 230, 245, 255), 3 * ui)) g.DrawEllipse(p2, fb.X - 75 * ui, fb.Y - 45 * ui, 150 * ui, 90 * ui);
                            GlowSprite.Draw(g, fb.X, fb.Y, 150 * ui, 160, 210, 255, 0.3f); break;
                        }
                    case 5:
                        {
                            a = 1 - age / 400; Random r = new Random((int)c[3]);
                            for (int b = 0; b < 3; b++) { float x = c[1] - 50 * ui + b * 50 * ui, y = c[2] - 70 * ui; PointF[] pts = new PointF[6]; for (int j = 0; j < 6; j++) { pts[j] = new PointF(x + (float)(r.NextDouble() - 0.5) * 20 * ui, y); y += 26 * ui; } using (Pen p = new Pen(Color.FromArgb((int)(255 * a), 250, 252, 255), 3 * ui)) g.DrawLines(p, pts); }
                            break;
                        }
                    case 6: { a = 1 - age / 600; Bitmap q = Fun("boss-queen"); if (q != null) { float h = DuelH(1), w2 = h * q.Width / q.Height; using (ImageAttributes ia = new ImageAttributes()) { ColorMatrix m = new ColorMatrix(); m.Matrix33 = 0.45f * a; ia.SetColorMatrix(m); GraphicsState st = g.Save(); g.TranslateTransform(c[1], c[2]); if (c[4] < 0) g.ScaleTransform(-1, 1); g.DrawImage(q, new Rectangle((int)(-w2 / 2), (int)(-h), (int)w2, (int)h), 0, 0, q.Width, q.Height, GraphicsUnit.Pixel, ia); g.Restore(st); } } break; }
                    case 7:
                        {
                            float z = 11 * ui, x = c[1] + (float)Math.Sin(nowT / 200 + c[4]) * 3 * ui, y = c[2];
                            PointF[] p = { new PointF(x, y - z), new PointF(x + z * 0.5f, y), new PointF(x, y + z), new PointF(x - z * 0.5f, y) };
                            GlowSprite.Draw(g, x, y, 30 * ui, 170, 110, 255, 0.4f);
                            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 40, 20, 64))) g.FillPolygon(b, p); using (Pen e = new Pen(Color.FromArgb(255, 220, 190, 255), 1.5f * ui)) g.DrawPolygon(e, p);
                            break;
                        }
                }
            }
        }

        // ---------------- finishers
        class Finisher { public int Kind; public double T0; public object By, Loser; public float X, Y, H; public bool Burst; }
        Finisher fin; const double FinLen = 3300;
        static readonly string[] FinNames = { "ENTOMBED", "FROZEN REQUIEM", "BLUE PYRE", "JUDGMENT BOLT" };
        object FinisherFor(object loser)   // who ends it: its own rival if still standing, else whoever was aiming at it, else anyone
        {
            object nat = loser is Duelist ? (object)Foe((Duelist)loser) : ((Drake)loser).Foe;
            if (nat != null && Alive(nat)) return nat;
            foreach (object o in Fighters()) if (o != loser) { object tg = o is Duelist ? ((Duelist)o).Target : ((Drake)o).Target; if (tg == loser) return o; }
            foreach (object o in Fighters()) if (o != loser) return o;
            return null;
        }
        bool StartFinisher(object by, object loser, double t)
        {
            if (fin != null || by == null || loser == null) return false;
            fin = new Finisher(); fin.Kind = Who(by); fin.T0 = t; fin.By = by; fin.Loser = loser;
            PointF p = FoePoint(loser); fin.X = p.X; fin.Y = p.Y; Duelist ld = loser as Duelist; fin.H = ld != null ? DuelH(ld.Kind) * ld.Scale : 200 * DrakeScale / 0.42f;
            if (ld != null) ld.Scale = 1;
            if (brawlEndAt > 0) brawlEndAt = Math.Max(brawlEndAt, t + FinLen + 1500);
            Snd(fin.Kind == 3 ? "b-boom" : "b-spell");
            return true;
        }
        bool FinHolds(object o) { return fin != null && fin.Loser == o; }   // the beaten fighter stays put for the finisher
        bool FinHides(object o)   // and is gone once it's sealed, frozen, burned or struck
        {
            if (fin == null || fin.Loser != o) return false; double k = nowT - fin.T0;
            return fin.Kind == 0 ? k > 1000 : fin.Kind == 1 ? k > 1000 : fin.Kind == 2 ? k > 1700 : k > 950;
        }
        void StepFinisher(double t, float dt)
        {
            if (fin == null) return; double k = t - fin.T0;
            foreach (Duelist d in duelists) if (d != fin.By && d != fin.Loser) d.FrozenUntil = Math.Max(d.FrozenUntil, t + 120);   // everyone else holds still
            foreach (Drake d in drakes) if (d != fin.By && d != fin.Loser) { d.VX *= 0.6f; d.VY *= 0.6f; }
            Drake pd = fin.By as Drake; if (pd != null && fin.Kind == 2 && k < 900) { pd.X += (fin.X - pd.X) * Math.Min(1, dt * 4); pd.Y += (fin.Y - fin.H * 1.4f + 150 * DrakeScale / 0.42f - pd.Y) * Math.Min(1, dt * 4); pd.VX = 0; pd.VY = 0; }   // the dragon rises above
            switch (fin.Kind)
            {
                case 0: if (!fin.Burst && k > 1900) { fin.Burst = true; FxBurst(1, fin.X, fin.Y, 30, 520 * ui, 1.3f, 11 * ui); FxBurst(0, fin.X, fin.Y, 30, 460 * ui, 1f, 6 * ui); Flash(Color.FromArgb(255, 200, 140), 0.5f); Shake(18 * ui, 600); Snd("b-boom"); } break;
                case 1: if (!fin.Burst && k > 1900) { fin.Burst = true; FxBurst(5, fin.X, fin.Y, 40, 520 * ui, 1.1f, 12 * ui); Flash(Color.FromArgb(220, 200, 255), 0.5f); Shake(12 * ui, 500); Snd("b-ice"); } break;
                case 2: if (k > 900 && k < 2200 && rng.NextDouble() < 0.9) Fx(14, fin.X + (float)(rng.NextDouble() - 0.5) * 120 * ui, fin.Y + fin.H * 0.4f, 0, -(200 + (float)rng.NextDouble() * 200) * ui, 1.2f, 5 * ui); if (!fin.Burst && k > 2200) { fin.Burst = true; for (int j = 0; j < 30; j++) Fx(14, fin.X + (float)(rng.NextDouble() - 0.5) * 140 * ui, fin.Y + (float)(rng.NextDouble() - 0.3) * fin.H, (float)(rng.NextDouble() - 0.5) * 60 * ui, -(40 + (float)rng.NextDouble() * 120) * ui, 2.2f, 3 * ui); } break;
                case 3: if (!fin.Burst && k > 950) { fin.Burst = true; Flash(Color.White, 1f); Shake(30 * ui, 900); Snd("b-boom"); Snd("b-boom"); FxBurst(4, fin.X, fin.Y, 40, 640 * ui, 0.6f, 20 * ui); fissures.Add(new float[] { fin.X - 300 * ui, fin.X + 300 * ui, 0 }); } break;
            }
            if (k > FinLen)   // over: the beaten fighter is gone; outside a brawl, the winner leaves too
            {
                Duelist ld = fin.Loser as Duelist; if (ld != null) duelists.Remove(ld);
                Drake lk = fin.Loser as Drake; if (lk != null) { drakes.Remove(lk); foreach (Drake x in drakes) if (x.Foe == lk) x.Foe = null; }
                if (!brawl) { Drake w = fin.By as Drake; if (w != null) w.Leaving = true; }
                fin = null;
            }
        }
        void DrawFinisher(Graphics g, double t)
        {
            if (fin == null) return; double k = t - fin.T0; float x = fin.X, y = fin.Y, h = fin.H;
            Region keep = OpenClip(g);
            switch (fin.Kind)
            {
                case 0:   // Entombed: pillars close in, a tomb of rock, then it shatters
                    if (k < 1900)
                    {
                        for (int j = 0; j < 6; j++)
                        {
                            float px = x + (j - 2.5f) * 46 * ui * (float)Math.Max(0.4, 1 - k / 1600), rise = (float)Math.Min(1, k / 600), ph = h * (1.1f + 0.25f * (j % 2)) * rise;
                            PointF[] pl = { new PointF(px - 26 * ui, Ground), new PointF(px - 14 * ui, Ground - ph), new PointF(px + 10 * ui, Ground - ph + 12 * ui), new PointF(px + 26 * ui, Ground) };
                            using (LinearGradientBrush br = new LinearGradientBrush(new PointF(px - 30 * ui, 0), new PointF(px + 30 * ui, 0), Color.FromArgb(255, 108, 96, 90), Color.FromArgb(255, 34, 30, 30))) g.FillPolygon(br, pl);
                            using (Pen c = new Pen(Color.FromArgb(230, 255, 150, 50), 2.5f * ui)) g.DrawLine(c, px, Ground - 4 * ui, px + 3 * ui, Ground - ph * 0.6f);
                        }
                        if (k > 900) { Bitmap rs = Fun("rocksphere"); float sz = h * 1.5f * (float)Math.Min(1, (k - 900) / 300); if (rs != null && sz > 4) { GraphicsState st = g.Save(); g.SetClip(new RectangleF(x - sz, Ground - sz * 1.2f, sz * 2, sz * 1.2f), CombineMode.Intersect); DrawSprite(g, rs, x, Ground + sz * 0.45f, sz / rs.Height, false, 0); g.Restore(st); } GlowSprite.Draw(g, x, Ground - h * 0.4f, h * 0.8f, 255, 120, 30, 0.3f); }
                    }
                    break;
                case 1:   // Frozen Requiem: ice creeps up, an ice statue, a rune pulse shatters it
                    if (k < 1000) { float p = (float)(k / 1000); using (SolidBrush ice = new SolidBrush(Color.FromArgb(150, 200, 230, 255))) g.FillRectangle(ice, x - h * 0.32f, Ground - h * p * 1.05f, h * 0.64f, h * p * 1.05f); }
                    else if (k < 1900) DrawStatue(g, fin.Loser);
                    if (k > 1700 && k < 2500) { float p = (float)((k - 1700) / 800); for (int j = 0; j < 3; j++) { float r = (60 + j * 70) * ui * (0.3f + p); using (Pen rp = new Pen(Color.FromArgb((int)(220 * (1 - p)), 190, 140, 255), 3 * ui)) g.DrawEllipse(rp, x - r, y - r * 0.5f, r * 2, r); } }
                    break;
                case 2:   // Blue Pyre: a column of blue fire engulfs it, then only embers
                    if (k > 700 && k < 2300)
                    {
                        float a = (float)Math.Min(1, Math.Min((k - 700) / 250, (2300 - k) / 300)), cw = h * 0.7f;
                        using (LinearGradientBrush b = new LinearGradientBrush(new PointF(x - cw, 0), new PointF(x + cw, 0), Color.FromArgb(0, 70, 130, 255), Color.FromArgb(0, 70, 130, 255)))
                        { ColorBlend cb = new ColorBlend(3); cb.Colors = new[] { Color.FromArgb(0, 70, 130, 255), Color.FromArgb((int)(230 * a), 210, 235, 255), Color.FromArgb(0, 70, 130, 255) }; cb.Positions = new[] { 0f, 0.5f, 1f }; b.InterpolationColors = cb; g.FillRectangle(b, x - cw, 0, cw * 2, Ground); }
                        GlowSprite.Draw(g, x, y, h * 1.6f, 90, 150, 255, 0.6f * a);
                    }
                    break;
                case 3:   // Judgment Bolt: the sky goes dark, one colossal bolt
                    {
                        float dark = (float)(k < 900 ? k / 900 : k > FinLen - 600 ? (FinLen - k) / 600 : 1);
                        using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(170 * dark), 4, 6, 14))) g.FillRectangle(b, 0, 0, W, H);
                        if (k > 950 && k < 1500)
                        {
                            float a = (float)(1 - (k - 950) / 550); Random r = new Random(7); List<PointF> pts = new List<PointF>(); float bx = x, by = 0;
                            while (by < y) { pts.Add(new PointF(bx, by)); by += 40 * ui; bx += (float)(r.NextDouble() - 0.5) * 50 * ui + (x - bx) * 0.15f; }
                            pts.Add(new PointF(x, y));
                            using (Pen p0 = new Pen(Color.FromArgb((int)(150 * a), 150, 210, 255), 40 * ui)) g.DrawLines(p0, pts.ToArray());
                            using (Pen p1 = new Pen(Color.FromArgb((int)(255 * a), 255, 255, 255), 9 * ui)) g.DrawLines(p1, pts.ToArray());
                        }
                        if (k > 950) GlowSprite.Draw(g, x, Ground - 20 * ui, 160 * ui, 150, 200, 255, 0.5f * (float)Math.Max(0, 1 - (k - 950) / 2000));
                        break;
                    }
            }
            // the cinematic: black bars slide in, and the finisher's name (around your windows, like everything else)
            float bar = 70 * ui * (float)Math.Min(1, Math.Min(k / 300, (FinLen - k) / 300));
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(255, 0, 0, 0))) { g.FillRectangle(bb, 0, 0, W, bar); g.FillRectangle(bb, 0, H - bar, W, bar); }
            if (k > 1800 && k < FinLen - 200)
            {
                float a = (float)Math.Min(1, (k - 1800) / 250); Color[] cs = { Color.FromArgb(255, 255, 210, 150), Color.FromArgb(255, 220, 200, 255), Color.FromArgb(255, 180, 215, 255), Color.FromArgb(255, 200, 230, 255) };
                using (Font f = new Font("Segoe UI Semibold", 40 * ui, FontStyle.Regular, GraphicsUnit.Pixel)) using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)(255 * a), cs[fin.Kind])))
                { SizeF sz = g.MeasureString(FinNames[fin.Kind], f); g.DrawString(FinNames[fin.Kind], f, tb, W / 2 - sz.Width / 2, bar + 30 * ui); }
            }
            g.Clip = keep; keep.Dispose();
        }

        void DrawStatue(Graphics g, object o)   // the beaten fighter as an ice statue
        {
            Duelist d = o as Duelist; Drake k = o as Drake;
            Bitmap sp = d != null ? Fun(d.Kind == 0 ? "boss-golem" : "boss-queen") : Fun(k.Kind == 0 ? "dragon2-a" : "wyrm2-a"); if (sp == null) return;
            float h = d != null ? DuelH(d.Kind) : 200 * DrakeScale / 0.42f, w = h * sp.Width / sp.Height, bx = d != null ? d.X : k.X, by = d != null ? d.Y : k.Y - 40 * DrakeScale / 0.42f; int dir = d != null ? d.Dir : k.Dir;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix m = new ColorMatrix(new float[][] { new float[] { 0.25f, 0.25f, 0.3f, 0, 0 }, new float[] { 0.3f, 0.35f, 0.35f, 0, 0 }, new float[] { 0.15f, 0.2f, 0.25f, 0, 0 }, new float[] { 0, 0, 0, 1, 0 }, new float[] { 0.45f, 0.55f, 0.65f, 0, 1 } }); ia.SetColorMatrix(m);
                GraphicsState st = g.Save(); g.TranslateTransform(bx, by); if (dir < 0) g.ScaleTransform(-1, 1);
                g.DrawImage(sp, new Rectangle((int)(-w / 2), (int)(-h), (int)w, (int)h), 0, 0, sp.Width, sp.Height, GraphicsUnit.Pixel, ia); g.Restore(st);
            }
            GlowSprite.Draw(g, bx, by - h * 0.5f, h * 0.8f, 200, 230, 255, 0.3f);
        }
    }
}
