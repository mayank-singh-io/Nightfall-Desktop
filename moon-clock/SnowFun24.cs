// The four-way brawl: the golem and queen's duel and the dragons' sky duel collide, and everyone fights everyone.
// Each keeps fighting its own rival with its usual moves, and now and then turns on someone from the other pair:
// the golem hurls boulders up or leaps to grab a low dragon, the queen fires shards up, the dragons swoop down to
// claw or breathe fireballs, the wyrm strikes down with lightning. A beaten fighter is out; the survivor of a pair
// turns on the others. Last one standing wins. One health panel shows all four; subtle rings show who's aiming at whom.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        bool brawl, brawlCollided; double brawlT0, brawlEndAt = -1;
        readonly List<float[]> brawlShots = new List<float[]>();   // x, y, vx, vy, kind (0 boulder, 1 shard, 2 fireball), owner (0–3), age
        readonly List<float[]> brawlBolts = new List<float[]>();   // x0, y0, x1, y1, age
        public bool BrawlOn { get { return brawl; } }

        int Who(object o) { Duelist d = o as Duelist; if (d != null) return d.Kind; Drake k = o as Drake; return k != null ? 2 + k.Kind : -1; }
        static readonly string[] FighterNames = { "The ice golem", "The snow queen", "The frost dragon", "The ice wyrm" };
        static readonly Color[] FighterColors = { Color.FromArgb(255, 230, 120, 40), Color.FromArgb(255, 150, 90, 230), Color.FromArgb(255, 100, 160, 255), Color.FromArgb(255, 150, 210, 255) };
        bool Alive(object o)
        {
            Duelist d = o as Duelist; if (d != null) return duelists.Contains(d) && !d.Leaving && d.Hp > 0;
            Drake k = o as Drake; return k != null && drakes.Contains(k) && !k.Leaving && k.Hp > 0;
        }
        List<object> Fighters() { List<object> l = new List<object>(); foreach (Duelist d in duelists) if (Alive(d)) l.Add(d); foreach (Drake k in drakes) if (Alive(k)) l.Add(k); return l; }
        object NativeFoe(object o) { Duelist d = o as Duelist; if (d != null) { Duelist f = Foe(d); return f != null && Alive(f) ? f : null; } Drake k = o as Drake; return k != null && k.Foe != null && Alive(k.Foe) ? k.Foe : null; }
        object PickCross(object o)   // someone from the other pair (or anyone left, once its own rival is out)
        {
            object nat = NativeFoe(o); List<object> l = new List<object>();
            foreach (object x in Fighters()) if (x != o && (nat == null || x != nat) && (nat == null || (x is Duelist) != (o is Duelist))) l.Add(x);
            if (l.Count == 0) foreach (object x in Fighters()) if (x != o) l.Add(x);
            return l.Count == 0 ? null : l[rng.Next(l.Count)];
        }

        public void StartBrawl(double t)
        {
            if (brawl) return;
            duelists.Clear(); drakes.RemoveAll(k => k.Foe != null || k.Mode == 1);   // (any duel already under way gives way)
            if (dom != null) EndDomain(dom); if (dom != null) EndDomain(dom); if (ult != null) EndUlt(t);
            StartBossDuel(t); StartDuel(t);
            foreach (Drake k in drakes) { k.Y = -320 * ui; k.VY = 900 * ui; k.NextCross = t + 5000 + rng.NextDouble() * 3000; k.Born = t; }   // the sky duel comes crashing down
            foreach (Duelist d in duelists) { d.NextCross = t + 5000 + rng.NextDouble() * 3000; d.MaxHp *= 2; d.Hp = d.MaxHp; }   // twice the health: three rivals at once
            foreach (Drake k in drakes) k.Hp *= 2;
            brawl = true; brawlCollided = false; brawlT0 = t; brawlEndAt = -1; brawlShots.Clear(); brawlBolts.Clear();
            banner = "The two duels are about to collide…"; bannerUntil = t + 1300;
        }

        void BrawlOut(object o, double t)   // a fighter is beaten: it's out of the brawl
        {
            Duelist d = o as Duelist; if (d != null) { d.Leaving = true; d.Lost = true; d.Move = 0; d.LeapT0 = -1; }
            Drake k = o as Drake; if (k != null) { k.Leaving = true; k.Foe = null; foreach (Drake x in drakes) if (x.Foe == k) x.Foe = null; }
            banner = FighterNames[Who(o)] + " is OUT!"; bannerUntil = t + 2500; Snd("b-boom"); Shake(12 * ui, 400);
            StartFinisher(FinisherFor(o), o, t);   // every knockout gets a finisher
            if (controlled == o) controlled = null;
        }

        void StepBrawl(double t, float dt)
        {
            if (!brawl) return;
            if (!brawlCollided && t - brawlT0 > 1300)   // the collision
            {
                brawlCollided = true; banner = "FOUR-WAY BRAWL!"; bannerUntil = t + 3000; Snd("b-boom"); Snd("b-roar");
                Flash(Color.White, 0.7f); Shake(24 * ui, 900); fissures.Add(new float[] { W * 0.1f, W * 0.9f, 0 });
                FxBurst(4, W / 2, Ground - 40 * ui, 40, 700 * ui, 0.6f, 18 * ui); FxBurst(1, W / 2, Ground - 20 * ui, 24, 600 * ui, 1.2f, 9 * ui);
                foreach (Duelist d in duelists) d.VX += (d.X < W / 2 ? -1 : 1) * 500 * ui;
            }
            foreach (object o in new List<object>(Fighters())) if (HpOf(o) <= 0) BrawlOut(o, t);
            foreach (Duelist d in duelists) if (!d.Leaving && d.Hp <= 0) BrawlOut(d, t);
            foreach (Drake k in drakes.ToArray()) if (!k.Leaving && k.Hp <= 0) BrawlOut(k, t);
            List<object> alive = Fighters();
            if (brawlEndAt < 0 && brawlCollided && (alive.Count <= 1 || t - brawlT0 > 200000))
            {
                brawlEndAt = t + 3000;
                if (alive.Count == 1) { banner = FighterNames[Who(alive[0])] + " wins the BRAWL!"; Snd("b-fanfare"); } else banner = "The brawl ends in a draw";
                bannerUntil = t + 3500;
            }
            if (brawlEndAt > 0 && t > brawlEndAt && fin == null)
            {
                foreach (Duelist d in duelists) d.Leaving = true; foreach (Drake k in drakes) { k.Leaving = true; k.Foe = null; }
                brawl = false; brawlEndAt = -1; if (controlled is Duelist || (controlled is Drake)) controlled = null; return;
            }
            // cross attacks, now and then (more often once a fighter's own rival is out)
            if (brawlCollided && brawlEndAt < 0)
                foreach (object o in alive)
                {
                    if (o == controlled) continue;
                    Duelist d = o as Duelist; Drake k = o as Drake;
                    double next = d != null ? d.NextCross : k.NextCross; if (t < next) continue;
                    bool busy = d != null ? (d.Move != 0 || t < d.FrozenUntil || d.LeapT0 >= 0) : (k.Move != 0 || k.SwoopT0 >= 0);
                    if (busy) continue;
                    object target = PickCross(o); if (target == null) continue;
                    if (d != null) d.Target = target; else k.Target = target;
                    BrawlAttack(o, target, t);
                    double gap = NativeFoe(o) != null ? 3500 + rng.NextDouble() * 2500 : 1600 + rng.NextDouble() * 1200;
                    if (d != null) d.NextCross = t + gap; else k.NextCross = t + gap;
                }
            // the golem's leaps, the dragons' swoops
            foreach (Duelist d in duelists) if (d.LeapT0 >= 0) StepLeap(d, t, dt);
            foreach (Drake k in drakes) if (k.SwoopT0 >= 0) StepSwoop(k, t, dt);
            // the shots in flight
            for (int i = brawlShots.Count - 1; i >= 0; i--)
            {
                float[] s = brawlShots[i]; s[6] += dt; if (s[4] == 0) s[3] += 900 * ui * dt;
                s[0] += s[2] * dt; s[1] += s[3] * dt;
                if (s[4] == 2 && rng.NextDouble() < 0.7) Fx(3, s[0], s[1], -s[2] * 0.1f, -s[3] * 0.1f, 0.4f, 14 * ui);
                if (s[4] == 0 && rng.NextDouble() < 0.6) Fx(0, s[0], s[1], 0, -60 * ui, 0.6f, 5 * ui);
                bool done = s[6] > 4 || s[1] > Ground || s[0] < -200 * ui || s[0] > W + 200 * ui;
                float hitR = (s[4] == 0 ? 75 : s[4] == 1 ? 50 : 65) * ui;
                foreach (object o in alive)
                {
                    if (Who(o) == (int)s[5]) continue; PointF p = FoePoint(o);
                    if (Math.Abs(p.X - s[0]) < hitR && Math.Abs(p.Y - s[1]) < hitR * 1.3f)
                    {
                        UltDamage(o, s[4] == 0 ? 3 : s[4] == 1 ? 1 : 2, s[2] * 0.3f); done = true;
                        FxBurst(s[4] == 0 ? 1 : s[4] == 1 ? 5 : 3, s[0], s[1], 8, 220 * ui, 0.6f, 9 * ui); Snd(s[4] == 1 ? "b-ice" : "b-hit"); break;
                    }
                }
                if (done) brawlShots.RemoveAt(i);
            }
            for (int i = brawlBolts.Count - 1; i >= 0; i--) { brawlBolts[i][4] += dt; if (brawlBolts[i][4] > 0.3f) brawlBolts.RemoveAt(i); }
            // a fighter whose own rival is out keeps itself busy in the brawl
            foreach (Duelist d in duelists) if (!d.Leaving && d.Move == 0 && d.LeapT0 < 0 && NativeFoe(d) == null && d != controlled)
            {
                object tg = d.Target != null && Alive(d.Target) ? d.Target : PickCross(d); if (tg == null) continue;
                PointF p = FoePoint(tg); d.Dir = p.X > d.X ? 1 : -1;
                if (Math.Abs(p.X - d.X) > 260 * ui) d.X += d.Dir * (d.Kind == 0 ? 110 : 140) * ui * dt;
            }
        }
        int HpOf(object o) { Duelist d = o as Duelist; if (d != null) return d.Hp; Drake k = o as Drake; return k != null ? k.Hp : 0; }

        void BrawlAttack(object o, object target, double t)
        {
            PointF tp = FoePoint(target); int who = Who(o);
            if (who == 0)   // the golem: a boulder hurled up, or a leap to grab a low dragon
            {
                Duelist g = (Duelist)o; Drake dk = target as Drake;
                if (dk != null && tp.Y > Ground - 820 * ui && Math.Abs(tp.X - g.X) < 700 * ui && rng.NextDouble() < 0.55) { g.LeapT0 = t; g.LeapX0 = g.X; g.Grabbed = null; g.Move = 22; Snd("b-roar"); banner = "The ice golem leaps!"; bannerUntil = t + 1200; return; }
                float sx = g.X, sy = g.Y - DuelH(0) * 0.85f, T = 1.0f, gr = 900 * ui;
                brawlShots.Add(new float[] { sx, sy, (tp.X - sx) / T, (tp.Y - sy - 0.5f * gr * T * T) / T, 0, 0, 0 }); Snd("b-throw");
            }
            else if (who == 1)   // the queen: a volley of shards
            {
                Duelist q = (Duelist)o; float sx = q.X, sy = q.Y - DuelH(1) * 0.7f;
                for (int j = 0; j < 3; j++) { float tx = tp.X + (j - 1) * 50 * ui, dx = tx - sx, dy = tp.Y - sy, L = (float)Math.Sqrt(dx * dx + dy * dy) + 1, sp = 820 * ui; brawlShots.Add(new float[] { sx, sy, dx / L * sp, dy / L * sp, 1, 1, -j * 0.08f }); }
                Snd("b-ice");
            }
            else   // the dragons: a swoop to claw at the ground, a fireball, or (the wyrm) a bolt of lightning
            {
                Drake k = (Drake)o; bool ground = target is Duelist; PointF m = FoePoint(k);
                if (ground && rng.NextDouble() < 0.5) { k.SwoopT0 = t; k.SwX0 = k.X; k.SwY0 = k.Y; k.Target = target; k.Move = 21; Snd("b-roar"); return; }
                if (who == 3) { brawlBolts.Add(new float[] { m.X, m.Y, tp.X, tp.Y, 0 }); UltDamage(target, 2, 0); FxBurst(4, tp.X, tp.Y, 10, 260 * ui, 0.4f, 14 * ui); Flash(Color.FromArgb(200, 225, 255), 0.15f); Snd("b-boom"); return; }
                float dx = tp.X - m.X, dy = tp.Y - m.Y, L = (float)Math.Sqrt(dx * dx + dy * dy) + 1, sp = 700 * ui;
                brawlShots.Add(new float[] { m.X, m.Y, dx / L * sp, dy / L * sp, 2, 2, 0 }); Snd("b-breath");
            }
        }

        void StepLeap(Duelist g, double t, float dt)   // up, a grab at the apex if a dragon is close, then down with a slam
        {
            double k = t - g.LeapT0; float p = (float)Math.Min(1, k / 1000); Drake tg = g.Target as Drake;
            float tx = tg != null && Alive(tg) ? tg.X : g.LeapX0; g.X += (tx - g.X) * Math.Min(1, dt * 2.2f);
            float lift = (float)Math.Sin(p * Math.PI) * 520 * ui; g.Y -= lift;
            if (g.Grabbed == null && tg != null && Alive(tg) && p > 0.35f && p < 0.65f)
            {
                PointF body = FoePoint(tg); if (Math.Abs(body.X - g.X) < 220 * ui && Math.Abs(body.Y - (g.Y - DuelH(0) * 0.8f)) < 230 * ui) { g.Grabbed = tg; banner = "The ice golem grabs " + FighterNames[Who(tg)].ToLower() + "!"; bannerUntil = t + 1300; Snd("b-thunk"); }
            }
            if (g.Grabbed != null && drakes.Contains(g.Grabbed)) { Drake dk = g.Grabbed; dk.X = g.X + g.Dir * 50 * ui; dk.Y = g.Y - DuelH(0) * 0.9f + 150 * DrakeScale / 0.42f; dk.VX = 0; dk.VY = 0; dk.Flinch = 1; }
            if (p >= 1)
            {
                g.LeapT0 = -1; g.Move = 0; g.MoveT = t; Shake(18 * ui, 600); Snd("b-stomp"); fissures.Add(new float[] { g.X - 380 * ui, g.X + 380 * ui, 0 });
                FxBurst(1, g.X, Ground - 8 * ui, 12, 420 * ui, 1.1f, 9 * ui); FxBurst(0, g.X, Ground - 8 * ui, 20, 360 * ui, 0.9f, 5 * ui);
                if (g.Grabbed != null && drakes.Contains(g.Grabbed)) { Drake dk = g.Grabbed; UltDamage(dk, 4, 0); dk.VY = -700 * ui; dk.VX = g.Dir * 300 * ui; banner = "SLAM!"; bannerUntil = t + 1000; }
                else foreach (object o in Fighters()) if (o is Duelist && o != g && Math.Abs(((Duelist)o).X - g.X) < 260 * ui) UltDamage(o, 2, Math.Sign(((Duelist)o).X - g.X) * 400 * ui);
                g.Grabbed = null;
            }
        }
        void StepSwoop(Drake k, double t, float dt)   // down to the ground fighter, a claw, then back up
        {
            double s = t - k.SwoopT0; object tg = k.Target; PointF tp = tg != null && Alive(tg) ? FoePoint(tg) : new PointF(k.SwX0, Ground - 200 * ui);
            float off = 150 * DrakeScale / 0.42f;
            if (s < 500) { float p = (float)(s / 500), e = p * p; k.X = k.SwX0 + (tp.X - k.Dir * 60 * ui - k.SwX0) * e; k.Y = k.SwY0 + (tp.Y + off - 40 * ui - k.SwY0) * e; k.Dir = tp.X > k.SwX0 ? 1 : -1; }
            else if (s < 560) { if (!k.Swiped) { k.Swiped = true; if (tg != null && Alive(tg)) { UltDamage(tg, 3, k.Dir * 400 * ui); FxBurst(4, tp.X, tp.Y, 12, 300 * ui, 0.4f, 14 * ui); Snd("b-thunk"); Shake(8 * ui, 250); } } }
            else if (s < 1200) { float p = (float)((s - 560) / 640), e = 1 - (1 - p) * (1 - p); k.Y = (tp.Y + off - 40 * ui) + (k.SwY0 - (tp.Y + off - 40 * ui)) * e; k.X += k.Dir * 260 * ui * dt; }
            else { k.SwoopT0 = -1; k.Swiped = false; if (k.Move == 21) k.Move = 0; }
        }
        void StepBrawlHover(Drake k, double t, float dt)   // a dragon whose own rival is out keeps to the sky above the others
        {
            if (k.Move >= 20 || k.SwoopT0 >= 0) return;
            object tg = k.Target != null && Alive(k.Target) ? k.Target : PickCross(k); PointF tp = tg != null ? FoePoint(tg) : new PointF(W / 2, Ground - 400 * ui);
            float wantX = Math.Max(120 * ui, Math.Min(W - 120 * ui, tp.X - (tp.X > k.X ? 1 : -1) * 320 * ui)), wantY = Math.Max(H * 0.18f, Math.Min(Ground - 300 * ui, tp.Y - 260 * ui + (float)Math.Sin(t / 800 + k.Kind) * 50 * ui)) + 150 * DrakeScale / 0.42f;
            k.VX += (wantX - k.X) * 1.6f * dt - k.VX * 1.4f * dt; k.VY += (wantY - k.Y) * 1.6f * dt - k.VY * 1.4f * dt; k.X += k.VX * dt; k.Y += k.VY * dt; k.Dir = tp.X > k.X ? 1 : -1;
        }
        object NextFighter(object o) { List<object> l = Fighters(); if (l.Count == 0) return null; int i = l.IndexOf(o); return l[(i + 1) % l.Count]; }

        // ---------------- drawing: the shots, the bolts, the subtle target rings, the one health panel
        void DrawBrawl(Graphics g, double t)
        {
            if (!brawl && brawlShots.Count == 0) return;
            foreach (float[] s in brawlShots)
            {
                if (s[6] < 0) continue;
                if (s[4] == 0) { GlowSprite.Draw(g, s[0], s[1], 60 * ui, 255, 120, 30, 0.5f); Bitmap ch = Fun("rockchunk1"); if (ch != null) DrawRot(g, ch, s[0], s[1], 70 * ui, (float)(t / 3 % 360)); }
                else if (s[4] == 1) { float a = (float)Math.Atan2(s[3], s[2]), z = 22 * ui; PointF[] p = { new PointF(s[0] + (float)Math.Cos(a) * z, s[1] + (float)Math.Sin(a) * z), new PointF(s[0] + (float)Math.Cos(a + 2.6) * z * 0.45f, s[1] + (float)Math.Sin(a + 2.6) * z * 0.45f), new PointF(s[0] + (float)Math.Cos(a - 2.6) * z * 0.45f, s[1] + (float)Math.Sin(a - 2.6) * z * 0.45f) }; using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 40, 20, 64))) g.FillPolygon(b, p); using (Pen e = new Pen(Color.FromArgb(255, 220, 190, 255), 1.5f * ui)) g.DrawPolygon(e, p); }
                else { GlowSprite.Draw(g, s[0], s[1], 70 * ui, 90, 150, 255, 0.8f); GlowSprite.Draw(g, s[0], s[1], 24 * ui, 235, 248, 255, 1f); }
            }
            foreach (float[] b in brawlBolts)
            {
                Random br = new Random((int)(b[0] + b[2])); List<PointF> pts = new List<PointF>(); float x = b[0], y = b[1];
                for (int j = 0; j < 10; j++) { pts.Add(new PointF(x, y)); x += (b[2] - x) * 0.22f + (float)(br.NextDouble() - 0.5) * 40 * ui; y += (b[3] - y) * 0.22f + (float)(br.NextDouble() - 0.5) * 40 * ui; }
                pts.Add(new PointF(b[2], b[3])); float a = 1 - b[4] / 0.3f;
                using (Pen p0 = new Pen(Color.FromArgb((int)(130 * a), 140, 200, 255), 12 * ui)) g.DrawLines(p0, pts.ToArray()); using (Pen p1 = new Pen(Color.FromArgb((int)(255 * a), 245, 250, 255), 3 * ui)) g.DrawLines(p1, pts.ToArray());
            }
            if (!brawl) return;
            foreach (object o in Fighters())   // subtle rings: who each fighter is aiming at
            {
                if (o == controlled) continue; object tg = o is Duelist ? ((Duelist)o).Target : ((Drake)o).Target; if (tg == null || !Alive(tg)) continue;
                PointF p = FoePoint(tg); Color c = FighterColors[Who(o)]; float r = 70 * ui;
                using (Pen ring = new Pen(Color.FromArgb(70, c), 1.5f * ui)) { ring.DashStyle = DashStyle.Dash; g.DrawEllipse(ring, p.X - r, p.Y - r * 0.8f, r * 2, r * 1.6f); }
            }
            // the one health panel, all four side by side
            object[] all = new object[4]; foreach (Duelist d in duelists) if (d.Kind >= 0 && d.Kind < 2) all[d.Kind] = d; foreach (Drake k in drakes) if (k.Kind >= 0 && k.Kind < 2) all[2 + k.Kind] = k;
            float bw = 190 * ui, gap = 20 * ui, total = 4 * bw + 3 * gap, x0 = (W - total) / 2, y0 = 34 * ui;
            using (SolidBrush back = new SolidBrush(Color.FromArgb(210, 16, 12, 22))) g.FillRectangle(back, x0 - 16 * ui, y0 - 14 * ui, total + 32 * ui, 60 * ui);
            using (Font fnt = new Font("Segoe UI Semibold", 11 * ui, FontStyle.Regular, GraphicsUnit.Pixel))
                for (int i = 0; i < 4; i++)
                {
                    float x = x0 + i * (bw + gap); object o = all[i]; bool out_ = o == null || !Alive(o); float frac = o == null ? 0 : Math.Max(0, Math.Min(1, HpFrac(o)));
                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(255, 40, 34, 52))) g.FillRectangle(bb, x, y0, bw, 10 * ui);
                    if (!out_) using (SolidBrush fb = new SolidBrush(FighterColors[i])) g.FillRectangle(fb, x, y0, bw * frac, 10 * ui);
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(out_ ? 120 : 235, 230, 222, 240))) g.DrawString(FighterNames[i] + (out_ ? "  OUT" : ""), fnt, tb, x, y0 + 14 * ui);
                }
        }
    }
}
