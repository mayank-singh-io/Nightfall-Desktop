// The desktop's big matchups, kept uncrowded: the frost dragon against the ice wyrm, the ice golem against the snow
// queen, and the small soldier skirmish. Each of the four big fighters has its own moves.
//   golem:  ground slam (a shockwave along the snow), boulder throw, shoulder charge
//   queen:  ice shard volley, frost nova (freezes the golem), blink (teleports out of reach)
//   dragon: blue fire, dive bomb, wing gust (blasts the foe back)
//   wyrm:   snow lightning, lightning storm (bolts from the sky), coil lunge
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        // ================================================================ the boss duel
        public class Duelist { public int Kind, Dir = 1, Hp = 40, MaxHp = 40, Move; public float X, Y, VX, Flinch, Fade = 1, BlinkTo; public double MoveT, NextMove, FrozenUntil, Born; public bool Leaving, Lost, Used, UsedAtmos; public double[] Cool = new double[10]; public float Scale = 1, Air, AirV; public double NextUlt, NextDomain, NextCross, LeapT0 = -1; public float LeapX0; public object Target; public Drake Grabbed; }
        readonly List<Duelist> duelists = new List<Duelist>();
        readonly List<float[]> duelShots = new List<float[]>();   // x, y, vx, vy, kind (0 boulder, 1 shard), owner kind, age
        readonly List<float[]> shockwaves = new List<float[]>();  // x, dir, age, owner kind
        readonly List<float[]> novas = new List<float[]>();       // x, y, age
        double nextBigDuel = -1; public bool DragonsOn = true;
        float DuelH(int kind) { return SoldierH * (kind == 1 ? 3.6f : 3.3f); }
        float DuelGround { get { return Ground - (Pile && Theme == "winter" ? 6 * ui : 0); } }

        public void StartBossDuel(double t)
        {
            if (!IsPrimary || duelists.Count > 0) return;
            Duelist g = new Duelist(); g.Kind = 0; g.X = -160 * ui; g.Dir = 1; g.Born = t; g.NextMove = t + 3000;
            Duelist q = new Duelist(); q.Kind = 1; q.X = W + 160 * ui; q.Dir = -1; q.Born = t; q.NextMove = t + 3600;
            duelists.Add(g); duelists.Add(q); ResetAtmosTimer(t); g.NextUlt = t + 15000 + rng.NextDouble() * 8000; q.NextUlt = t + 18000 + rng.NextDouble() * 8000; g.NextDomain = t + 12000 + rng.NextDouble() * 8000; q.NextDomain = t + 15000 + rng.NextDouble() * 9000;
            banner = "The ice golem and the snow queen fight!"; bannerUntil = t + 2800; Snd("b-roar"); TruceOffUntil = t + 600000;
        }
        Duelist Foe(Duelist d) { foreach (Duelist o in duelists) if (o != d) return o; return null; }
        void HurtDuelist(Duelist d, int dmg, float push, double t)
        {
            if (d == null || d.Leaving || d.Fade < 0.5f) return;
            d.Hp -= dmg; d.Flinch = 1; d.VX += push; Snd("b-thunk");
        }

        void StepBossDuel(double t, float dt)
        {
            if (DesktopCalm && soldiers.Count > 0)   // (a safety net: no soldiers on the desktop, whatever the route)
            { foreach (Soldier so in soldiers) Burst(so.X, so.Y - SoldierH * 0.5f, 8 * ui, 0); soldiers.Clear(); if (controlled is Soldier) controlled = null; battleOn = false; }
            // now and then, on the desktop, one of the big duels happens on its own
            if (DesktopCalm && IsPrimary)
            {
                if (nextBigDuel < 0) nextBigDuel = t + 180000;
                if (t > nextBigDuel && duelists.Count == 0 && drakes.Count == 0 && DesktopShown && !NightTime)
                {
                    nextBigDuel = t + 480000 + rng.NextDouble() * 360000;   // every 8 to 14 minutes
                    bool boss = Bosses && (!DragonsOn || rng.NextDouble() < 0.5);
                    if (DragonsOn && Bosses && rng.NextDouble() < 0.25) StartBrawl(t); else if (boss) StartBossDuel(t); else if (DragonsOn) StartDuel(t);   // now and then, the four-way brawl
                }
            }
            for (int i = duelists.Count - 1; i >= 0; i--)
            {
                Duelist d = duelists[i]; Duelist f = Foe(d);
                d.Flinch *= (float)Math.Pow(0.05, dt); d.X += d.VX * dt; d.VX *= (float)Math.Pow(0.02, dt);
                float hover = d.Kind == 1 ? 34 * ui + (float)Math.Sin(t / 700) * 8 * ui : 0;
                d.Y = DuelGround - hover;
                if (d.Air > 0 || d.AirV != 0) { d.AirV -= 2200 * ui * dt; d.Air = Math.Max(0, d.Air + d.AirV * dt); if (d.Air <= 0) d.AirV = 0; d.Y -= d.Air; }   // launched by an uppercut, and falling back
                if (d.Leaving && FinHolds(d)) continue;   // it stays put for the finisher
                if (d.Leaving) { d.X += (d.Lost ? -d.Dir : d.Dir) * 160 * ui * dt; if (d.X < -300 * ui || d.X > W + 300 * ui) duelists.RemoveAt(i); continue; }
                if ((f == null || f.Leaving) && (d.Move == 30 || d.Move == 31)) AbortCombo(d, t);   // its rival is gone mid-combo: tidy up
                if (f == null || f.Leaving) { if (brawl && !d.Leaving) { if (d.Move != 0 && d.Move != 22) d.Move = 0; continue; } if (t - d.MoveT > 2500 && fin == null) { d.Leaving = true; } continue; }   // (in a brawl it stays and turns on the others; the winner waits for its finisher)
                d.Dir = f.X > d.X ? 1 : -1;
                float dist = Math.Abs(f.X - d.X);
                bool frozen = t < d.FrozenUntil;
                // walk (or float) to a fighting distance
                if (d.Move == 0 && !frozen && controlled != d)
                {
                    float want = d.Kind == 0 ? 260 * ui : 420 * ui;   // the golem likes it close, the queen keeps away
                    if (dist > want + 40 * ui) d.X += d.Dir * (d.Kind == 0 ? 70 : 90) * ui * dt;
                    else if (dist < want - 60 * ui && d.Kind == 1) d.X -= d.Dir * 80 * ui * dt;
                    d.X = Math.Max(60 * ui, Math.Min(W - 60 * ui, d.X));
                }
                if (frozen) continue;
                if (d.Kind == 0 && !d.Used && d.Hp <= 12 && d.Move == 0 && controlled != d) { d.Move = 9; d.MoveT = t; d.Used = true; }   // the volcano: once, when the golem is nearly beaten
                if (d.Move == 0 && controlled != d && f != null && t > d.NextDomain) { if (dom == null || (dom.By == f && dom2 == null && rng.NextDouble() < 0.5)) StartDomain(d, f, t); d.NextDomain = t + (InDomain(d) ? 50000 + rng.NextDouble() * 10000 : 6000); }   // a domain, when ready
                if (d.Move == 0 && controlled != d && ult == null && t > d.NextUlt && f != null && StartUlt(d, f, t)) { if (ult.Kind != 1) { d.Move = 20; d.MoveT = t; } }   // an ultimate, whenever it's ready
                // choose a move
                if (d.Move == 0 && controlled != d && t > d.NextMove && Math.Abs(d.X - Math.Max(60 * ui, Math.Min(W - 60 * ui, d.X))) < 1)
                {
                    if (rng.NextDouble() < 0.16 && (d.Kind == 1 || dist < 520 * ui)) d.Move = 30 + d.Kind;   // a combo: Rockfall Rush or Shard Waltz
                    else if (atmosKind == 0 && t > nextAtmos && rng.NextDouble() < 0.6) d.Move = d.Kind == 0 ? 13 + rng.Next(2) : 15 + rng.Next(2);   // an atmosphere move: ash storm or heat wave; eclipse or frozen time
                    else if (d.Kind == 0) { int[] far = { 3, 2, 8 }, near = { 1, 2, 7 }; d.Move = dist > 420 * ui ? far[rng.Next(far.Length)] : near[rng.Next(near.Length)]; }   // far: charge, boulder, meteors; near: slam, boulder, eruption
                    else { int[] near = { 6, 5, 11 }, far = { 4, 5, 10, 12 }; d.Move = dist < 220 * ui ? near[rng.Next(near.Length)] : far[rng.Next(far.Length)]; }   // near: blink, rune circle, prison; far: shards, rune circle, ravens, beam
                    d.MoveT = t;
                }
                double mt = t - d.MoveT;
                switch (d.Move)
                {
                    case 1:   // golem: ground slam, a shockwave along the snow
                        if (mt > 450 && mt - dt * 1000 <= 450) { Snd("b-stomp"); shockwaves.Add(new float[] { d.X + d.Dir * 40 * ui, d.Dir, 0, 0 }); FxBurst(1, d.X + d.Dir * 30 * ui, Ground - 4 * ui, 8, 260 * ui, 1.2f, 6 * ui); FxBurst(0, d.X + d.Dir * 30 * ui, Ground - 6 * ui, 16, 240 * ui, 0.9f, 4 * ui); }   // the slam: rock and embers fly
                        if (mt > 900) EndMove(d, t, 3500);
                        break;
                    case 2:   // golem: boulder throw
                        if (mt > 500 && mt - dt * 1000 <= 500)
                        {
                            Snd("b-throw"); float sx = d.X + d.Dir * 30 * ui, sy = d.Y - DuelH(0) * 0.9f, T = 1.1f, gr = 700 * ui;
                            duelShots.Add(new float[] { sx, sy, (f.X - sx) / T, (f.Y - DuelH(f.Kind) * 0.5f - sy - 0.5f * gr * T * T) / T, 0, 0, 0 });
                        }
                        if (mt > 900) EndMove(d, t, 3800);
                        break;
                    case 3:   // golem: shoulder charge
                        if (mt > 400)
                        {
                            d.X += d.Dir * 520 * ui * dt; for (int k = 0; k < 3; k++) Fx(0, d.X - d.Dir * 40 * ui, d.Y - DuelH(0) * (0.15f + (float)rng.NextDouble() * 0.6f), -d.Dir * (120 + (float)rng.NextDouble() * 160) * ui, -60 * ui, 0.8f, 5 * ui);   // a trail of embers
                            if (rng.NextDouble() < 0.4) Fx(1, d.X - d.Dir * 30 * ui, Ground - 6 * ui, -d.Dir * 160 * ui, -200 * ui, 0.8f, 5 * ui);   // and kicked-up rock
                            if (Math.Abs(f.X - d.X) < 90 * ui) { HurtDuelist(f, 6, d.Dir * 700 * ui, t); Snd("b-boom"); FxBurst(0, (d.X + f.X) / 2, d.Y - DuelH(0) * 0.5f, 22, 300 * ui, 0.8f, 5 * ui); FxBurst(1, (d.X + f.X) / 2, d.Y - DuelH(0) * 0.4f, 6, 240 * ui, 1f, 5 * ui); EndMove(d, t, 4200); }
                            else if (mt > 2200 || d.X < 40 * ui || d.X > W - 40 * ui) EndMove(d, t, 3000);   // missed (she blinked away)
                        }
                        break;
                    case 4:   // queen: a volley of ice shards
                        if (mt > 350 && mt - dt * 1000 <= 350)
                        {
                            Snd("b-ice"); float sx = d.X + d.Dir * 30 * ui, sy = d.Y - DuelH(1) * 0.7f;
                            for (int k = 0; k < 5; k++)
                            {
                                float ty = f.Y - DuelH(f.Kind) * (0.25f + 0.12f * k), dx2 = f.X - sx, dy2 = ty - sy, L = (float)Math.Sqrt(dx2 * dx2 + dy2 * dy2) + 1, sp = 620 * ui;
                                duelShots.Add(new float[] { sx, sy, dx2 / L * sp, dy2 / L * sp, 1, 1, -k * 0.08f });
                            }
                        }
                        if (mt > 900) EndMove(d, t, 3200);
                        break;
                    case 5:   // queen: frost nova, freezing the golem if it's close
                        if (mt > 500 && mt - dt * 1000 <= 500) { Snd("b-spell"); novas.Add(new float[] { d.X, Ground - 6 * ui, 0 }); FxBurst(2, d.X, d.Y - DuelH(1) * 0.4f, 10, 160 * ui, 1f, 22 * ui); if (dist < 300 * ui) { f.FrozenUntil = t + 2200; f.Move = 0; HurtDuelist(f, 3, 0, t); } }
                        if (mt > 1000) EndMove(d, t, 4500);
                        break;
                    case 6:   // queen: blink, out of reach
                        if (mt < 260) { if (mt - dt * 1000 <= 0) { FxBurst(2, d.X, d.Y - DuelH(1) * 0.5f, 16, 140 * ui, 1.1f, 26 * ui); for (int k = 0; k < 5; k++) Fx(5, d.X + (float)(rng.NextDouble() - 0.5) * 80 * ui, d.Y - DuelH(1) * (float)rng.NextDouble(), 0, -30 * ui, 1.2f, 12 * ui); } d.Fade = 1 - (float)mt / 260; }   // dissolving into violet smoke
                        else if (d.Fade < 0.05f && d.BlinkTo == 0) { d.BlinkTo = 1; float nx = f.X + (f.X < W / 2 ? 1 : -1) * (420 + (float)rng.NextDouble() * 200) * ui; d.X = Math.Max(80 * ui, Math.Min(W - 80 * ui, nx)); Snd("b-spell"); FxBurst(2, d.X, d.Y - DuelH(1) * 0.5f, 14, 120 * ui, 1f, 24 * ui); }   // and re-forming
                        else { d.Fade = Math.Min(1, d.Fade + dt * 4); if (d.Fade >= 1) { d.BlinkTo = 0; EndMove(d, t, 2400); } }
                        break;
                    default: StepNewBossMove(d, f, t, dt, mt, dist); break;   // the newer moves
                }
                if (f.Hp <= 0 && !f.Leaving)
                {
                    f.Leaving = true; f.Lost = true; f.Move = 0; d.Move = 0; d.MoveT = t;
                    StartFinisher(d, f, t);   // the winner ends it
                    if (brawl) { banner = FighterNames[f.Kind] + " is OUT!"; bannerUntil = t + 2500; } else { banner = d.Kind == 0 ? "The ice golem wins!" : "The snow queen wins!"; bannerUntil = t + 3500; Snd("b-fanfare"); }
                }
                if (!brawl && t - d.Born > (controlled is Duelist ? 240000 : 90000)) { d.Leaving = true; }   // a duel doesn't go on forever (longer while you're fighting it)
            }
            // the shots, shockwaves and novas
            for (int i = duelShots.Count - 1; i >= 0; i--)
            {
                float[] s = duelShots[i]; s[6] += dt; if (s[6] < 0) continue;
                if (s[4] == 0) s[3] += 700 * ui * dt;
                s[0] += s[2] * dt; s[1] += s[3] * dt;
                if (s[4] != 1) { if (rng.NextDouble() < 0.8) Fx(0, s[0], s[1], -s[2] * 0.1f, -s[3] * 0.1f, 0.5f, 4 * ui); }   // a molten boulder sheds embers
                else if (rng.NextDouble() < 0.12) Fx(5, s[0], s[1], 0, 0, 0.7f, 9 * ui);   // a shard leaves a rune in the air
                Duelist target = null; foreach (Duelist d in duelists) if (d.Kind != (int)s[5] && !d.Leaving) target = d;
                bool hit = target != null && target.Fade > 0.5f && Math.Abs(target.X - s[0]) < 50 * ui && s[1] > target.Y - DuelH(target.Kind) && s[1] < target.Y;
                if (hit) { HurtDuelist(target, s[4] == 0 ? 5 : s[4] == 2 ? 3 : 1, Math.Sign(s[2]) * (s[4] == 0 ? 300 : 60) * ui, nowT); if (s[4] == 0) Snd("b-boom"); }
                if (hit || s[1] > Ground || s[0] < -100 * ui || s[0] > W + 100 * ui || s[6] > 4)
                {
                    if (s[4] != 1 && (hit || s[1] > Ground)) { FxBurst(0, s[0], Math.Min(s[1], Ground - 4 * ui), 18, 280 * ui, 0.9f, 5 * ui); FxBurst(1, s[0], Math.Min(s[1], Ground - 4 * ui), 5, 220 * ui, 1f, 5 * ui); if (s[1] > Ground) fissures.Add(new float[] { s[0] - 40 * ui, s[0] + 40 * ui, 0 }); }   // a lava splash
                    else if (s[4] == 1 && hit) FxBurst(2, s[0], s[1], 4, 80 * ui, 0.6f, 12 * ui);
                    duelShots.RemoveAt(i);
                }
            }
            for (int i = shockwaves.Count - 1; i >= 0; i--)
            {
                float[] s = shockwaves[i]; s[2] += dt; s[0] += s[1] * 600 * ui * dt;
                fissures.Add(new float[] { s[0] - s[1] * 600 * ui * dt, s[0], 0 });
                if (rng.NextDouble() < 0.5) Fx(0, s[0], Ground - 4 * ui, (float)(rng.NextDouble() - 0.5) * 80 * ui, -180 * ui, 0.7f, 4 * ui);
                if (rng.NextDouble() < 0.15) Fx(1, s[0], Ground - 4 * ui, (float)(rng.NextDouble() - 0.5) * 120 * ui, -260 * ui, 1f, 5 * ui);
                foreach (Duelist d in duelists) if (d.Kind != (int)s[3] && !d.Leaving && Math.Abs(d.X - s[0]) < 40 * ui) { HurtDuelist(d, 4, s[1] * 260 * ui, nowT); s[2] = 99; }
                foreach (Soldier so in soldiers) if (so.State == 0 && Math.Abs(so.X - s[0]) < 20 * ui) { so.VY = -260 * ui; so.State = 1; }   // a little hop for anyone in the way
                if (s[2] > 1.4f || s[0] < 0 || s[0] > W) shockwaves.RemoveAt(i);
            }
            for (int i = novas.Count - 1; i >= 0; i--) { novas[i][2] += dt; if (novas[i][2] > 0.7f) novas.RemoveAt(i); }
        }
        void EndMove(Duelist d, double t, double rest) { d.Move = 0; d.NextMove = t + rest * (0.7 + rng.NextDouble() * 0.6); }

        void DrawBossDuel(Graphics g, double t)
        {
            if (duelists.Count == 0 && duelShots.Count == 0 && shockwaves.Count == 0) return;
            foreach (float[] s in shockwaves)   // a rolling wave of snow and ice
            {
                float a = Math.Max(0, 1 - s[2] / 1.4f);
                GlowSprite.Draw(g, s[0], Ground - 16 * ui, 64 * ui, 255, 130, 40, 0.6f * a);   // molten
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), 46, 38, 38)))   // jagged rock thrust up by the wave
                    for (int j = -2; j <= 2; j++) g.FillPolygon(b, new PointF[] { new PointF(s[0] + j * 15 * ui - 8 * ui, Ground), new PointF(s[0] + j * 15 * ui + 2 * ui, Ground - (60 - Math.Abs(j) * 12) * ui), new PointF(s[0] + j * 15 * ui + 8 * ui, Ground) });
                using (Pen e = new Pen(Color.FromArgb((int)(230 * a), 255, 150, 50), 2 * ui))
                    for (int j = -2; j <= 2; j++) g.DrawLine(e, s[0] + j * 15 * ui - 6 * ui, Ground - 2 * ui, s[0] + j * 15 * ui + 2 * ui, Ground - (60 - Math.Abs(j) * 12) * ui);
            }
            foreach (Duelist d in duelists)
            {
                if (FinHides(d)) continue;   // sealed, frozen or struck by a finisher
                Bitmap sp = Fun(d.Kind == 0 ? "boss-golem" : "boss-queen"); if (sp == null) continue;
                float h = DuelH(d.Kind) * d.Scale, sc = h / sp.Height, sway = d.Kind == 0 ? (float)Math.Sin(t / 260) * 2.5f : (float)Math.Sin(t / 900) * 2f;
                double mt = t - d.MoveT; float lift = 0, lean = 0;
                if (d.Move == 1) lift = mt < 450 ? (float)(mt / 450) * 18 * ui : Math.Max(0, 18 * ui - (float)(mt - 450) / 60 * ui * 18);   // up, then down hard
                if (d.Move == 2 && mt < 500) lean = -12 * d.Dir;
                if (d.Move == 3) lean = 14 * d.Dir;
                if (d.Move == 4 || d.Move == 5) { GlowSprite.Draw(g, d.X + d.Dir * 30 * ui, d.Y - h * 0.7f, 30 * ui, 160, 90, 240, 0.8f); GlowSprite.Draw(g, d.X + d.Dir * 30 * ui, d.Y - h * 0.7f, 10 * ui, 240, 220, 255, 0.9f); }   // casting, in violet
                if (d.Kind == 0 && (d.Move == 3 || d.Move == 1)) { GlowSprite.Draw(g, d.X, d.Y - h * 0.5f, h * 0.7f, 255, 120, 30, 0.6f); GlowSprite.Draw(g, d.X, d.Y - h * 0.5f, h * 0.25f, 255, 230, 160, 0.8f); }   // the golem's core flares
                if (d.Kind == 1) GlowSprite.Draw(g, d.X, Ground - 8 * ui, h * 0.3f, 40, 10, 60, 0.4f * d.Fade);
                if (t < d.FrozenUntil) DrawBind(g, d.X, d.Y, h, t);   // bound by her runes
                if (d.Fade < 0.99f)
                {
                    using (ImageAttributesFade ia = new ImageAttributesFade(d.Fade)) DrawSpriteFaded(g, sp, d.X, d.Y - lift, sc, d.Dir < 0, sway + lean, ia.Attr);
                }
                else DrawSprite(g, sp, d.X, d.Y - lift, sc, d.Dir < 0, sway + lean + (d.Flinch > 0.4f ? (float)Math.Sin(t / 25) * 4 : 0));
            }
            foreach (float[] s in duelShots)
            {
                if (s[6] < 0) continue;
                if (s[4] != 1)   // a molten boulder (or a meteor)
                {
                    GlowSprite.Draw(g, s[0], s[1], 60 * ui, 255, 120, 30, 0.8f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 50, 40, 40))) g.FillEllipse(b, s[0] - 24 * ui, s[1] - 21 * ui, 48 * ui, 42 * ui);   // molten rock
                    using (Pen c = new Pen(Color.FromArgb(255, 255, 190, 80), 3 * ui)) { g.DrawLine(c, s[0] - 10 * ui, s[1] - 4 * ui, s[0] + 2 * ui, s[1] + 6 * ui); g.DrawLine(c, s[0] + 2 * ui, s[1] + 6 * ui, s[0] + 11 * ui, s[1] - 2 * ui); g.DrawLine(c, s[0] - 4 * ui, s[1] - 12 * ui, s[0], s[1] - 3 * ui); }   // glowing cracks
                }
                else   // an ice shard, pointing where it flies
                {
                    float sp = (float)Math.Sqrt(s[2] * s[2] + s[3] * s[3]) + 1, ux = s[2] / sp, uy = s[3] / sp;
                    using (Pen trail = new Pen(Color.FromArgb(140, 160, 90, 240), 3 * ui)) g.DrawLine(trail, s[0], s[1], s[0] - ux * 50 * ui, s[1] - uy * 50 * ui);   // a violet trail
                    GlowSprite.Draw(g, s[0], s[1], 20 * ui, 160, 90, 240, 0.85f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 44, 24, 64))) { PointF[] cr = { new PointF(s[0] + ux * 32 * ui, s[1] + uy * 32 * ui), new PointF(s[0] - uy * 7 * ui - ux * 20 * ui, s[1] + ux * 7 * ui - uy * 20 * ui), new PointF(s[0] + uy * 7 * ui - ux * 20 * ui, s[1] - ux * 7 * ui - uy * 20 * ui) }; g.FillPolygon(b, cr); using (Pen e = new Pen(Color.FromArgb(255, 210, 170, 255), 1.4f * ui)) g.DrawPolygon(e, cr); }   // an obsidian crystal
                }
            }
            foreach (float[] n in novas) { float k = n[2] / 0.7f; DrawRuneCircle(g, n[0], n[1], 320 * ui * (0.25f + 0.75f * k), Math.Min(1, (1 - k) * 1.6f), t); }   // the queen's magic circle
            // their health bars, side by side at the top
            int idx = 0;
            foreach (Duelist d in duelists)
            {
                if (brawl) break;   // (a brawl shows one panel of four)
                if (d.Leaving) { idx++; continue; }
                float bw = 220 * ui, bh = 9 * ui, bx = d.Kind == 0 ? W / 2 - bw - 20 * ui : W / 2 + 20 * ui, by = 60 * ui;
                using (SolidBrush back = new SolidBrush(Color.FromArgb(200, 20, 16, 30))) g.FillRectangle(back, bx - 2 * ui, by - 2 * ui, bw + 4 * ui, bh + 4 * ui);
                using (SolidBrush fill = new SolidBrush(d.Kind == 0 ? Color.FromArgb(255, 230, 120, 40) : Color.FromArgb(255, 150, 90, 230))) g.FillRectangle(fill, bx, by, bw * Math.Max(0, d.Hp) / (float)d.MaxHp, bh);
                using (Font fnt = new Font("Segoe UI Semibold", 12 * ui, FontStyle.Regular, GraphicsUnit.Pixel)) using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 255, 236, 210)))
                    g.DrawString(d.Kind == 0 ? "The ice golem" : "The snow queen", fnt, b, bx, by + bh + 2 * ui);
                idx++;
            }
        }
        class ImageAttributesFade : IDisposable
        {
            public readonly System.Drawing.Imaging.ImageAttributes Attr = new System.Drawing.Imaging.ImageAttributes();
            public ImageAttributesFade(float a) { System.Drawing.Imaging.ColorMatrix m = new System.Drawing.Imaging.ColorMatrix(); m.Matrix33 = Math.Max(0, Math.Min(1, a)); Attr.SetColorMatrix(m); }
            public void Dispose() { Attr.Dispose(); }
        }
        void DrawSpriteFaded(Graphics g, Bitmap sp, float x, float feetY, float sc, bool flip, float angle, System.Drawing.Imaging.ImageAttributes ia)
        {
            float w = sp.Width * sc, h = sp.Height * sc; GraphicsState st = g.Save();
            g.TranslateTransform(x, feetY); g.RotateTransform(angle); if (flip) g.ScaleTransform(-1, 1);
            g.DrawImage(sp, new Rectangle((int)(-w / 2), (int)(-h), (int)w, (int)h), 0, 0, sp.Width, sp.Height, GraphicsUnit.Pixel, ia);
            g.Restore(st);
        }

        // ================================================================ the dragons' moves
        readonly List<float[]> stormBolts = new List<float[]>();   // x, age, delay
        readonly List<float[]> gusts = new List<float[]>();        // x, y, dir, age
        void StepDrakeMoves(Drake d, Drake f, double t, float dt)
        {
            if (d.Move == 0)
            {
                if (t < d.NextMove || t < d.BreathUntil) return;
                if (controlled != d && t > d.NextDomain) { if (dom == null || (dom.By == f && dom2 == null && rng.NextDouble() < 0.5)) StartDomain(d, f, t); d.NextDomain = t + (InDomain(d) ? 50000 + rng.NextDouble() * 10000 : 6000); }   // a domain, when ready
                if (ult == null && t > d.NextUlt && StartUlt(d, f, t)) { d.Move = 20; d.MoveT = t; return; }   // an ultimate, whenever it's ready
                d.Move = rng.NextDouble() < 0.16 ? 7 : atmosKind == 0 && t > nextAtmos && rng.NextDouble() < 0.6 ? 5 + rng.Next(2) : 1 + rng.Next(4); d.MoveT = t;   // 7: a combo   // 5, 6: blue inferno or aurora of fire; tempest or whiteout   // dragon: 1 dive bomb, 2 wing gust; wyrm: 1 coil lunge, 2 lightning storm
                Snd(d.Kind == 0 ? "b-roar" : "b-spell");
            }
            double mt = Math.Max(0, t - d.MoveT - 1);
            if (d.Move >= 20) return;   // (an ultimate or a brawl swoop is under way)
            if (d.Move >= 3) { StepNewDrakeMove(d, f, t, dt, mt); return; }   // fire rain, ring of fire, chain lightning, ball lightning
            if (d.Move == 1)   // a dive bomb (dragon) or a coil lunge (wyrm): straight at the foe
            {
                float dx = f.X - d.X, dy = f.Y - d.Y, L = (float)Math.Sqrt(dx * dx + dy * dy) + 1, sp = (d.Kind == 0 ? 900 : 760) * ui;
                d.VX = dx / L * sp; d.VY = dy / L * sp;
                PointF body = new PointF(d.X, d.Y - 150 * DrakeScale / 0.42f);
                if (d.Kind == 0) for (int k = 0; k < 4; k++) Fx(3, body.X + (float)(rng.NextDouble() - 0.5) * 80 * ui, body.Y + (float)(rng.NextDouble() - 0.5) * 50 * ui, -d.VX * 0.25f, -d.VY * 0.25f, 0.6f, 20 * ui);   // wreathed in blue fire
                else if (rng.NextDouble() < 0.6) Fx(4, body.X + (float)(rng.NextDouble() - 0.5) * 120 * ui, body.Y + (float)(rng.NextDouble() - 0.5) * 60 * ui, (float)(rng.NextDouble() - 0.5) * 300 * ui, (float)(rng.NextDouble() - 0.5) * 300 * ui, 0.25f, 14 * ui);   // crackling
                if (L < 130 * ui) { if (nowT - f.LastHurt > 300) { f.Hp -= d.Kind == 0 ? 3 : 2; f.Flinch = 1; f.LastHurt = nowT; f.VX += Math.Sign(dx) * 500 * ui; Snd("b-boom"); PointF fb = new PointF(f.X, f.Y - 150 * DrakeScale / 0.42f); if (d.Kind == 0) FxBurst(3, fb.X, fb.Y, 24, 320 * ui, 0.6f, 16 * ui); else FxBurst(4, fb.X, fb.Y, 22, 520 * ui, 0.35f, 16 * ui); } EndDrakeMove(d, t); }
                else if (mt > 1300) EndDrakeMove(d, t);
            }
            else if (d.Kind == 0)   // wing gust: blasts the wyrm back
            {
                if (mt >= 0 && mt - dt * 1000 < 0.5) { gusts.Add(new float[] { d.X + d.Dir * 80 * ui, d.Y - 90 * ui, d.Dir, 0 }); Snd("b-breath"); }   // a tornado of blue fire
                if (mt > 300 && mt < 700 && Math.Abs(f.X - d.X) < 700 * ui) { f.VX += d.Dir * 1600 * ui * dt; f.Flinch = Math.Max(f.Flinch, 0.6f); }
                if (mt > 300 && mt - dt * 1000 <= 300 && Math.Abs(f.X - d.X) < 700 * ui) { f.Hp -= 1; f.LastHurt = nowT; }
                if (mt > 900) EndDrakeMove(d, t);
            }
            else   // lightning storm: three bolts from the sky around the dragon
            {
                if (mt >= 0 && mt - dt * 1000 < 0.5) { clouds.Add(new float[] { f.X, Math.Max(60 * ui, f.Y - 330 * ui), 0, 2.2f }); for (int k = 0; k < 3; k++) stormBolts.Add(new float[] { f.X + (float)(rng.NextDouble() - 0.5) * 160 * ui, 0, 0.5f + k * 0.35f, f.Y, Math.Max(60 * ui, f.Y - 330 * ui) }); }   // a thundercloud gathers, then strikes
                if (mt > 1500) EndDrakeMove(d, t);
            }
        }
        void EndDrakeMove(Drake d, double t) { d.Move = 0; d.NextMove = t + 4500 + rng.NextDouble() * 3500; }
        void StepDrakeEffects(float dt)
        {
            for (int i = stormBolts.Count - 1; i >= 0; i--)
            {
                float[] b = stormBolts[i]; b[1] += dt;
                if (b[1] > b[2] && b[1] - dt <= b[2])   // the strike
                {
                    Snd("b-boom");
                    foreach (Drake d in drakes) if (d.Kind == 0 && Math.Abs(d.X - b[0]) < 110 * ui && nowT - d.LastHurt > 300) { d.Hp -= 2; d.Flinch = 1; d.LastHurt = nowT; }
                    FxBurst(4, b[0], b[3] - 40 * ui, 12, 460 * ui, 0.3f, 14 * ui);
                }
                if (b[1] > b[2] + 0.35f) stormBolts.RemoveAt(i);
            }
            for (int i = gusts.Count - 1; i >= 0; i--) { gusts[i][3] += dt; gusts[i][0] += gusts[i][2] * 480 * ui * dt; if (rng.NextDouble() < 0.5) Fx(3, gusts[i][0] + (float)(rng.NextDouble() - 0.5) * 60 * ui, gusts[i][1] + 40 * ui, 0, -80 * ui, 0.5f, 12 * ui); if (gusts[i][3] > 1.2f) gusts.RemoveAt(i); }
            StepSfx(dt); StepNewMoveFx(dt);
        }
        void DrawDrakeEffects(Graphics g, double t)
        {
            foreach (float[] b in stormBolts)
            {
                if (b[1] < b[2]) { GlowSprite.Draw(g, b[0], b[3] - 60 * ui, 40 * ui, 150, 200, 255, 0.25f); continue; }   // the warning glow
                float a = Math.Max(0, 1 - (b[1] - b[2]) / 0.35f); Random jr = new Random((int)(b[0] * 7) + (int)(t / 60));
                List<PointF> pts = new List<PointF>(); float y = b.Length > 4 ? b[4] : 0, x = b[0] + (float)(jr.NextDouble() - 0.5) * 30 * ui;   // from the cloud down
                while (y < b[3] - 40 * ui) { pts.Add(new PointF(x, y)); y += 40 * ui; x += (float)(jr.NextDouble() - 0.5) * 40 * ui; }
                pts.Add(new PointF(b[0], b[3] - 40 * ui));
                if (pts.Count > 1)
                {
                    using (Pen p1 = new Pen(Color.FromArgb((int)(90 * a), 120, 200, 255), 8 * ui)) g.DrawLines(p1, pts.ToArray());
                    using (Pen p2 = new Pen(Color.FromArgb((int)(255 * a), 235, 248, 255), 2 * ui)) g.DrawLines(p2, pts.ToArray());
                }
                GlowSprite.Draw(g, b[0], b[3] - 40 * ui, 50 * ui, 190, 230, 255, 0.6f * a);
            }
            foreach (float[] s in gusts) DrawFireTornado(g, s[0], s[1], Math.Max(0, 1 - s[3] / 1.2f), t);   // the dragon's tornado of blue fire
            foreach (Drake d in drakes) if (d.Kind == 1 && d.Move == 1) DrawArcs(g, d.X, d.Y - 150 * DrakeScale / 0.42f, 150 * ui, t);   // the wyrm crackles as it lunges
            DrawNewMoveFx(g, t); DrawSfx(g, t);
        }
    }
}
