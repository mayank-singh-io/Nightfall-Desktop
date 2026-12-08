// Snow cannons you place on the taskbar (up to 3) that defend your gifts from waves of snowmen and help fight the Yeti,
// a penguin that ice-fishes through the top of your browser, and snowmen who turn their snow into igloos, towers and castles.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        public bool PenguinFish = true, TdAuto = true, CannonYeti = true, Castles = true, Placing, CannonsChanged;
        public string CastlePace = "quick";
        public List<float> CannonFracs = new List<float>();   // where the cannons sit, as fractions of the screen width
        public List<string> CannonTypes = new List<string>(); // turret, blaster or mortar
        public string PlaceType = "turret";

        class Cannon { public float X, Angle = -20, Recoil, Y = -1, Build = 1, Capture; public double NextShot; public string Type = "turret"; public int Burst, Team = -1, Hp = 6, Parts = 3; }   // Parts: how many of base, body and barrel have been delivered
        readonly List<Cannon> cannonList = new List<Cannon>();
        class Marcher { public float X, Dir = -1; public int Hp = 2; public bool Carry, HasGift; public double Born; }
        readonly List<Marcher> marchers = new List<Marcher>();
        int wave, spawnLeft, gifts = 5, stolen; double nextSpawn, nextWaveAt = -1, nextTd = -1; string banner = ""; double bannerUntil;
        readonly List<float[]> confetti = new List<float[]>();   // x, y, vx, vy, age, colour
        class Fortress { public float RX; public double Since; public int Team; }
        readonly Dictionary<IntPtr, Fortress> forts = new Dictionary<IntPtr, Fortress>();
        class Fisher { public IntPtr H; public float RX, HoleRX, Dir; public int State, Catches, Want, Catch; public double At, NextBite; }
        Fisher fisher; double nextFish = -1;
        readonly List<float[]> boots = new List<float[]>();   // x, y, vy, age (a tossed boot lands on the bank)

        float GiftX { get { return 48 * ui; } }
        float Unit { get { return 140 * MachineScale / 20f; } }   // machines and buildings: their own scale, not the characters'
        float CannonScale { get { return TinyScale * 1.3f / 0.23f * 0.23f; } }
        float BankTop(float x) { int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(x / Col))); return Ground - (Pile ? bank[c] : 0) + 2 * ui; }
        int YetiHp { get { return 8 + (cannonList.Count > 0 && CannonYeti ? 4 : 0); } }

        void SyncCannons()
        {
            while (cannonList.Count > CannonFracs.Count) cannonList.RemoveAt(cannonList.Count - 1);
            for (int i = 0; i < CannonFracs.Count; i++) { if (i >= cannonList.Count) cannonList.Add(new Cannon()); cannonList[i].X = CannonFracs[i] * W; cannonList[i].Type = i < CannonTypes.Count ? CannonTypes[i] : "turret"; }
        }

        // ---------------- tower defense
        public void StartWave(double t)
        {
            if (DesktopCalm) return;   // no waves of snowmen on the desktop
            if (!IsPrimary || cannonList.Count == 0 || NightCamp) return;
            if (wave == 0) { gifts = 5; wave = 1; } else if (marchers.Count > 0 || spawnLeft > 0) return; else wave++;
            spawnLeft = 4 + wave * 2; nextSpawn = t + 1500; stolen = 0; nextWaveAt = -1;
            banner = "Wave " + wave + " of 5"; bannerUntil = t + 3000;
        }
        void Confetti(float x, float y, int n)
        {
            for (int i = 0; i < n; i++) confetti.Add(new float[] { x, y, (float)(rng.NextDouble() - 0.5) * 300 * ui, -(150 + (float)rng.NextDouble() * 250) * ui, 0, rng.Next(5) });
        }

        void StepFun2(double t, float dt, float mx, float my, bool inside, bool down, bool click)
        {
            SyncCannons();
            // placing a cannon: a see-through one follows the pointer; a click puts it down (a fourth one moves the nearest)
            if (Placing && click && inside && IsPrimary)
            {
                float f = Math.Max(0.03f, Math.Min(0.97f, mx / W));
                while (CannonTypes.Count < CannonFracs.Count) CannonTypes.Add("turret");
                if (CannonFracs.Count < 3) { CannonFracs.Add(f); CannonTypes.Add(PlaceType); }
                else { int best = 0; for (int i = 1; i < 3; i++) if (Math.Abs(CannonFracs[i] - f) < Math.Abs(CannonFracs[best] - f)) best = i; CannonFracs[best] = f; CannonTypes[best] = PlaceType; }
                CannonsChanged = true; SyncCannons();
            }
            if (!SnowEnabled || !IsPrimary) return;
            // waves now and then by themselves
            if (TdAuto && cannonList.Count > 0 && wave == 0 && !NightCamp)
            {
                if (nextTd < 0) nextTd = t + CritterGap() * 2;
                if (t > nextTd) { nextTd = t + CritterGap() * 2; StartWave(t); }
            }
            if (wave > 0 && NightCamp) { wave = 0; marchers.Clear(); spawnLeft = 0; }   // the night truce ends any game
            if (wave > 0)
            {
                if (spawnLeft > 0 && t > nextSpawn) { for (int pair = 0; pair < (wave >= 3 ? 2 : 1) && spawnLeft > 0; pair++) { Marcher m = new Marcher(); m.X = W + 20 * ui + pair * 16 * ui; m.Hp = 2 + wave / 2 + (wave >= 5 ? 1 : 0); m.Born = t; marchers.Add(m); spawnLeft--; } nextSpawn = t + Math.Max(500, 1200 - wave * 140) + rng.NextDouble() * 500; }
                foreach (Marcher m in marchers.ToArray())
                {
                    m.X += m.Dir * (m.Carry ? 20 : 32 + wave * 7) * ui * dt;   // later waves march faster
                    if (!m.Carry && m.X <= GiftX + 26 * ui) { m.Carry = true; m.Dir = 1; if (gifts > 0) { gifts--; m.HasGift = true; } }   // grabs a gift (if any are left) and heads back
                    if (m.Carry && m.X > W + 20 * ui) { if (m.HasGift) stolen++; marchers.Remove(m); }
                }
                if (spawnLeft == 0 && marchers.Count == 0 && nextWaveAt < 0)
                {
                    if (gifts <= 0) { banner = "The snowmen took every gift!"; bannerUntil = t + 4000; wave = 0; }
                    else if (wave >= 5) { banner = stolen == 0 ? "All 5 waves defended!" : "Game over: " + gifts + " gifts saved"; bannerUntil = t + 4000; Confetti(GiftX, BankTop(GiftX) - 20 * ui, 80); wave = 0; }
                    else { banner = stolen == 0 ? "Wave " + wave + " defended!" : "They got away with " + stolen + (stolen == 1 ? " gift" : " gifts"); bannerUntil = t + 3000; if (stolen == 0) Confetti(GiftX, BankTop(GiftX) - 20 * ui, 40); nextWaveAt = t + 6000; }
                }
                if (nextWaveAt > 0 && t > nextWaveAt) StartWave(t);
            }
            // the cannons: each design fires its own way, at the marchers or at the Yeti
            foreach (Cannon c in new List<Cannon>(AllCannons()))
            {
                c.Recoil *= (float)Math.Pow(0.02, dt);
                if (c.Build < 1 || c == controlled as Cannon) continue;   // still being built, or you're at the controls
                float range = c.Type == "mortar" ? 640 * ui : c.Type == "blaster" ? 220 * ui : 260 * ui;
                object target = null; PointF tp = PointF.Empty; float best = range;
                if (c.Team >= 0) foreach (Soldier e in soldiers) if (e.Team <= 1 && e.Team != c.Team && e.State != 2) { float d = Math.Abs(e.X - c.X); if (d < best) { best = d; target = e; tp = SoldierCenter(e); } }
                if (boss != null && !boss.Leaving) { float d = Math.Abs(boss.X - c.X); if (d < range) { best = d; target = boss; tp = BossPoint(); } }   // everyone turns on the boss
                foreach (Marcher m in marchers) { float d = Math.Abs(m.X - c.X); if (d < best && (c.Type != "mortar" || d > 40 * ui)) { best = d; target = m; tp = new PointF(m.X, BankTop(m.X) - 140 * TinyScale * 0.45f); } }
                if (target == null && CannonYeti && yeti != null && yeti.State == 2) { PointF f = YetiFeet(); target = yeti; tp = new PointF(f.X, f.Y - 110 * BigYetiScale); }
                PointF piv = CannonPivot(c);
                float want = target == null ? -20 : c.Type == "mortar" ? (tp.X < c.X ? -120 : -60) : (float)(Math.Atan2(tp.Y - piv.Y, tp.X - piv.X) * 180 / Math.PI);
                if (target == null && c.Type == "mortar") want = -60;
                c.Angle += (want - c.Angle) * Math.Min(1, dt * 8);
                if (target == null || t < c.NextShot) continue;
                if (c.Type == "blaster") { c.Burst++; c.NextShot = t + (c.Burst % 3 == 0 ? 1500 : 130); }   // bursts of three
                else c.NextShot = t + (c.Type == "mortar" ? 2400 : target is YetiState ? 700 : 900);
                c.Recoil = 1;
                PointF mz = CannonMuzzle(c);
                Marcher mm = target as Marcher; float mv = mm != null ? mm.Dir * (mm.Carry ? 20 : 32 + wave * 7) * ui : 0;
                Ball b = new Ball(); b.Small = true; b.X = mz.X; b.Y = mz.Y; b.Target = target; b.Source = c; b.Style = c.Type == "mortar" ? 1 : c.Type == "turret" ? 2 : 3; Snd(c.Type == "mortar" ? "b-mortar" : "b-boom"); float g = 520 * ui;
                if (c.Type == "mortar")   // a high arc that lands where the marcher will be, and splashes
                {
                    b.Kind = 5; b.Style = 1; b.R = 4 * ui; b.T = 1.4f; b.TX = tp.X + mv * b.T; b.TY = mm != null ? BankTop(b.TX) - 6 * ui : tp.Y;
                    b.VX = (b.TX - mz.X) / b.T; b.VY = (b.TY - mz.Y - 0.5f * g * b.T * b.T) / b.T;
                }
                else
                {
                    b.Kind = 4; b.R = (c.Type == "blaster" ? 2.2f : 2.8f) * ui;
                    float T = Math.Max(0.15f, (float)Math.Sqrt((tp.X - mz.X) * (tp.X - mz.X) + (tp.Y - mz.Y) * (tp.Y - mz.Y)) / (750 * ui));
                    b.VX = (tp.X + mv * T - mz.X) / T; b.VY = (tp.Y - mz.Y - 0.5f * g * T * T) / T;
                }
                balls.Add(b);
            }
            for (int i = confetti.Count - 1; i >= 0; i--) { float[] p = confetti[i]; p[4] += dt; p[3] += 400 * ui * dt; p[0] += p[2] * dt; p[1] += p[3] * dt; p[2] *= (float)Math.Pow(0.4, dt); if (p[4] > 3) confetti.RemoveAt(i); }
            StepForts(t, dt);
            StepFisher(t, dt);
        }

        bool MortarLanded(Ball b)
        {
            if (b.Age < b.T) return false;
            { Cannon fc = b.Source as Cannon; FireSplash(b.TX, b.TY, fc != null ? fc.Team : -1, nowT); }   // a burning snowball: splash damage
            Burst(b.TX, b.TY, 10 * ui, 0); Burst(b.TX, b.TY, 8 * ui, 0);
            foreach (Marcher m in marchers.ToArray())
                if (Math.Abs(m.X - b.TX) < 46 * ui)
                {
                    m.Hp -= 2;
                    if (m.Hp <= 0) { Burst(m.X, BankTop(m.X) - 14 * ui, 8 * ui, 0); marchers.Remove(m); if (m.HasGift) gifts++; }
                }
            Cannon from = b.Source as Cannon; int team = from != null ? from.Team : -1;
            if (boss != null && Math.Abs(boss.X - b.TX) < BossH * 0.45f && b.TY > boss.Y - BossH) BossHit(3);
            foreach (Soldier s in soldiers.ToArray()) if (s.Team != team && s.Team <= 1 && Math.Abs(s.X - b.TX) < 46 * ui && Math.Abs(SoldierCenter(s).Y - b.TY) < 60 * ui) { s.Hp -= 2; s.Wobble = 1; if (s.Hp <= 0) { Burst(s.X, SoldierCenter(s).Y, 9 * ui, 0); soldiers.Remove(s); } }
            if (yeti != null && yeti.State == 2) { PointF f = YetiFeet(); if (Math.Abs(f.X - b.TX) < 80 * ui && Math.Abs(f.Y - 100 * BigYetiScale - b.TY) < 140 * ui) { yeti.Hits += 2; yeti.Flinch = 1; } }
            return true;
        }

        // a cannon shot: true = it hit something
        bool CannonBallHit(Ball b)
        {
            Boss bt = b.Target as Boss;
            if (bt != null) { if (bt != boss) return false; PointF bp = BossPoint(); if (Math.Abs(b.X - bp.X) < BossH * 0.35f && Math.Abs(b.Y - bp.Y) < BossH * 0.5f) { BossHit(2); return true; } return false; }
            Soldier sd = b.Target as Soldier;
            if (sd != null) { if (!soldiers.Contains(sd)) return false; PointF sc2 = SoldierCenter(sd); if (Math.Abs(b.X - sc2.X) < 14 * ui && Math.Abs(b.Y - sc2.Y) < 22 * ui) { SoldierHit(sd, b); return true; } return false; }
            Marcher m = b.Target as Marcher;
            if (m != null && marchers.Contains(m))
            {
                float my = BankTop(m.X) - 140 * TinyScale * 0.45f;
                if (Math.Abs(b.X - m.X) < 12 * ui && Math.Abs(b.Y - my) < 18 * ui)
                {
                    Burst(b.X, b.Y, 4 * ui, 0); m.Hp--;
                    if (m.Hp <= 0)
                    {
                        Burst(m.X, my, 8 * ui, 0); marchers.Remove(m);
                        if (m.HasGift) gifts++;   // the gift it was carrying goes back on the pile
                    }
                    return true;
                }
                return false;
            }
            YetiState ys = b.Target as YetiState;
            if (ys != null && ys == yeti)
            {
                PointF f = YetiFeet();
                if (Math.Abs(b.X - f.X) < 60 * BigYetiScale && b.Y > f.Y - 210 * BigYetiScale && b.Y < f.Y) { Burst(b.X, b.Y, 5 * ui, 0); ys.Hits++; ys.Flinch = 1; return true; }
            }
            return false;
        }

        // ---------------- left alone, snowmen build: pile, igloo, watchtower, castle
        int FortStage(Fortress f, double t)
        {
            double min = (t - f.Since) / 60000.0; double[] steps = CastlePace == "slow" ? new double[] { 4, 20, 60, 120 } : new double[] { 1, 5, 15, 30 };
            int s = 0; for (int i = 0; i < steps.Length; i++) if (min >= steps[i]) s = i + 1; return s;   // 0 nothing yet, 1 pile, 2 igloo, 3 tower, 4 castle
        }
        void StepForts(double t, float dt)
        {
            List<IntPtr> gone = new List<IntPtr>();
            foreach (KeyValuePair<IntPtr, Fortress> kv in forts) if (!Castles || !caps.ContainsKey(kv.Key)) gone.Add(kv.Key);   // a moved window loses its buildings
            foreach (IntPtr h in gone) forts.Remove(h);
            if (!Castles) return;
            foreach (Tiny m in tinies)
            {
                if (m.State == 0 || forts.ContainsKey(m.H)) continue;
                int i; SnowWindow w = WinOf(m.H, out i); if (w == null || w.Rect.Width < 220 * ui) continue;
                Fortress f = new Fortress(); f.RX = w.Rect.Width * (m.Team == 0 ? 0.35f : 0.65f); f.Since = t; f.Team = m.Team; forts[m.H] = f;
            }
            foreach (KeyValuePair<IntPtr, Fortress> kv in forts) foreach (Tiny m in tinies) if (m.H == kv.Key) kv.Value.Team = m.Team;
        }
        void CrushAt(IntPtr h, float rx, double t)   // the Yeti stomps on a building: back to the beginning
        {
            Fortress f; if (!forts.TryGetValue(h, out f) || Math.Abs(f.RX - rx) > 50 * ui || FortStage(f, t) == 0) return;
            int i; SnowWindow w = WinOf(h, out i); if (w != null) { Burst(w.Rect.Left + f.RX, w.Rect.Top - 20 * ui, 12 * ui, 0); Burst(w.Rect.Left + f.RX, w.Rect.Top - 8 * ui, 10 * ui, 0); }
            f.Since = t;
        }

        // ---------------- the ice-fishing penguin
        void StepFisher(double t, float dt)
        {
            for (int i = boots.Count - 1; i >= 0; i--) { float[] b = boots[i]; b[3] += dt; float floor = BankTop(b[0]) - 4 * ui; if (b[1] < floor) { b[2] += 700 * ui * dt; b[1] = Math.Min(floor, b[1] + b[2] * dt); } if (b[3] > 70) boots.RemoveAt(i); }
            if (!PenguinFish || NightCamp) { fisher = null; return; }
            if (nextFish < 0) nextFish = t + 120000 + rng.NextDouble() * 60000;
            if (fisher == null && t > nextFish)
            {
                nextFish = t + CritterGap() * 1.5;
                SnowWindow host = null;
                foreach (SnowWindow w in wins) if ((w.Class == "Chrome_WidgetWin_1" || w.Class == "MozillaWindowClass") && w.Rect.Width > 320 * ui && w.Rect.Top > 80 * ui) { host = w; break; }
                if (host == null) foreach (SnowWindow w in wins) if (w.Rect.Width > 400 * ui && w.Rect.Top > 80 * ui) { host = w; break; }
                if (host != null)
                {
                    fisher = new Fisher(); fisher.H = host.Hwnd; fisher.Dir = rng.NextDouble() < 0.5 ? 1 : -1;
                    fisher.RX = fisher.Dir > 0 ? 8 * ui : host.Rect.Width - 8 * ui; fisher.HoleRX = host.Rect.Width * (0.3f + 0.4f * (float)rng.NextDouble());
                    fisher.Want = 3 + rng.Next(3); fisher.At = t;
                }
            }
            Fisher fi = fisher; if (fi == null) return;
            int wi; SnowWindow win = WinOf(fi.H, out wi);
            if (win == null) { fisher = null; return; }
            float stand = fi.HoleRX - fi.Dir * 16 * ui;
            if (fi.State == 0) { fi.RX += fi.Dir * 26 * ui * dt; if ((fi.Dir > 0 && fi.RX >= stand) || (fi.Dir < 0 && fi.RX <= stand)) { fi.RX = stand; fi.State = 1; fi.At = t; } }   // waddling to the spot
            else if (fi.State == 1)   // sawing a round hole
            {
                if (rng.NextDouble() < dt * 20) { Chunk ch = new Chunk(); ch.X = win.Rect.Left + fi.HoleRX; ch.Y = win.Rect.Top - 2 * ui; ch.VX = (float)(rng.NextDouble() - 0.5) * 80 * ui; ch.VY = -(40 + (float)rng.NextDouble() * 60) * ui; ch.S = 1.3f * ui; ch.Life = 0.6f; chunks.Add(ch); }
                if (t - fi.At > 2200) { fi.State = 2; fi.At = t; fi.NextBite = t + 6000 + rng.NextDouble() * 8000; }
            }
            else if (fi.State == 2 && t > fi.NextBite) { fi.State = 3; fi.At = t; double r = rng.NextDouble(); fi.Catch = r < 0.07 ? 2 : r < 0.4 ? 1 : 0; }   // a bite! 0 fish, 1 boot, 2 treasure
            else if (fi.State == 3 && t - fi.At > 2600)
            {
                if (fi.Catch == 1) boots.Add(new float[] { win.Rect.Left + fi.RX + fi.Dir * -30 * ui, win.Rect.Top - 40 * ui, -200 * ui, 0 });   // the boot gets tossed away
                fi.Catches++; fi.State = fi.Catches >= fi.Want ? 4 : 2; fi.At = t; fi.NextBite = t + 6000 + rng.NextDouble() * 8000;
            }
            else if (fi.State == 4) { fi.RX += fi.Dir * 26 * ui * dt; if (fi.RX < -30 * ui || fi.RX > win.Rect.Width + 30 * ui || t - fi.At > 30000) fisher = null; }
        }

        // ---------------- drawing
        void DrawFun2(Graphics g, double t)
        {
            bool px = ArtStyle == "pixel"; SmoothingMode keep = g.SmoothingMode; if (px) g.SmoothingMode = SmoothingMode.None;
            float u = Unit;   // one "tiny unit": a tiny snowman is about 20 of these tall
            // buildings on windows
            foreach (KeyValuePair<IntPtr, Fortress> kv in forts)
            {
                int i; SnowWindow w = WinOf(kv.Key, out i); if (w == null) continue;
                float x = w.Rect.Left + kv.Value.RX, y = w.Rect.Top - CapAt(kv.Key, kv.Value.RX) + 1 * ui; if (Covered(x, w.Rect.Top - 2, i)) continue;
                DrawBuilding(g, x, y, u, FortStage(kv.Value, t), kv.Value.Team, t);
            }
            if (IsPrimary)
            {
                // the gifts, and anyone marching for them
                if (cannonList.Count > 0 || wave > 0)
                {
                    float gx = GiftX, gy = BankTop(gx); Color[] cols = { Color.FromArgb(220, 70, 80), Color.FromArgb(90, 170, 110), Color.FromArgb(160, 110, 220), Color.FromArgb(240, 190, 70), Color.FromArgb(90, 150, 230) };
                    for (int k = 0; k < gifts; k++)
                    {
                        float bx = gx - 9 * u + (k % 3) * 7 * u + (k >= 3 ? 3.5f * u : 0), by = gy - 6 * u - (k >= 3 ? 6 * u : 0);
                        using (SolidBrush b = new SolidBrush(cols[k])) g.FillRectangle(b, bx, by, 6.5f * u, 6 * u);
                        using (SolidBrush r = new SolidBrush(Color.FromArgb(250, 246, 236))) { g.FillRectangle(r, bx + 2.6f * u, by, 1.3f * u, 6 * u); g.FillRectangle(r, bx, by + 2.3f * u, 6.5f * u, 1.3f * u); }
                    }
                }
                foreach (Marcher m in marchers)
                {
                    float y = BankTop(m.X) - Math.Abs((float)Math.Sin(t / 110 + m.Born)) * 1.5f * ui; Tiny look = new Tiny(); look.Team = 2;
                    DrawSprite(g, SideSprite("tiny-3", look, m.Dir > 0 ? 0 : 1), m.X, y, ArtScale("tiny", TinyScale), m.Dir > 0, 0);
                    if (m.HasGift) using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 70, 80))) { g.FillRectangle(b, m.X - 4 * u, y - 27 * u, 8 * u, 6 * u); using (SolidBrush r = new SolidBrush(Color.FromArgb(250, 246, 236))) g.FillRectangle(r, m.X - 0.8f * u, y - 27 * u, 1.6f * u, 6 * u); }
                }
                foreach (Cannon c in AllCannons()) if (!Covered(c.X, CBase(c) - 10 * ui, wins.Count)) DrawCannonArt(g, c, 255);
                if (Placing && lastMx >= 0) { Cannon ghost = new Cannon(); ghost.X = lastMx; ghost.Type = PlaceType; ghost.Angle = PlaceType == "mortar" ? -60 : -20; DrawCannonArt(g, ghost, 130); }   // the see-through one following the pointer
                foreach (float[] p in confetti)
                {
                    Color[] cc = { Color.FromArgb(255, 110, 130), Color.FromArgb(255, 214, 90), Color.FromArgb(120, 220, 160), Color.FromArgb(140, 180, 255), Color.FromArgb(220, 150, 255) };
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(Alpha.Clamp(255 * (1 - p[4] / 3)), cc[(int)p[5]]))) g.FillRectangle(b, p[0], p[1], 3 * ui, 2 * ui);
                }
                if (t < bannerUntil && banner.Length > 0)
                    using (Font f = new Font(px ? "Consolas" : "Segoe UI Semibold", 18 * ui, FontStyle.Bold, GraphicsUnit.Pixel)) using (SolidBrush b = new SolidBrush(Color.FromArgb(Alpha.Clamp(255 * Math.Min(1, (bannerUntil - t) / 600)), 255, 236, 210)))
                    { SizeF sz = g.MeasureString(banner, f); g.DrawString(banner, f, b, W / 2f - sz.Width / 2, Ground - 140 * ui); }
            }
            // the Yeti's health bar, when cannons are helping
            if (yeti != null && yeti.State == 2 && cannonList.Count > 0 && CannonYeti)
            {
                PointF f = YetiFeet(); float bw = 70 * ui, left = Math.Max(0, YetiHp - yeti.Hits) / (float)YetiHp;
                float bx = f.X - bw / 2, by = f.Y - 240 * BigYetiScale - 14 * ui;
                using (SolidBrush back = new SolidBrush(Color.FromArgb(160, 20, 16, 30))) g.FillRectangle(back, bx - 2 * ui, by - 2 * ui, bw + 4 * ui, 9 * ui);
                using (SolidBrush hp = new SolidBrush(Color.FromArgb(230, 240, 110, 110))) g.FillRectangle(hp, bx, by, bw * left, 5 * ui);
            }
            // the fishing penguin, its hole, line and catch
            DrawFisher(g, t, u);
            foreach (float[] b in boots) DrawBoot(g, b[0], b[1], u, 0, Alpha.Clamp(255 * Math.Min(1, (70 - b[3]) / 5)));
            g.SmoothingMode = keep;
        }

        // where each design's barrel turns, and how long it is (design units; the art is stored at twice that)
        static void CannonGeom(string type, out float bodyW, out float bodyH, out float feet, out float pivX, out float pivY, out float barW, out float barH, out float barPX)
        {
            if (type == "blaster") { bodyW = 130; bodyH = 100; feet = 88; pivX = 70; pivY = 48; barW = 80; barH = 36; barPX = 4; }
            else if (type == "mortar") { bodyW = 130; bodyH = 90; feet = 88; pivX = 65; pivY = 43; barW = 64; barH = 44; barPX = 6; }
            else { bodyW = 150; bodyH = 100; feet = 70; pivX = 96; pivY = 34; barW = 70; barH = 30; barPX = 2; }
        }
        float CannonK { get { return 26 * Unit / 60f; } }
        PointF CannonPivot(Cannon c)
        {
            float bw, bh, ft, px, py, brw, brh, bpx; CannonGeom(c.Type, out bw, out bh, out ft, out px, out py, out brw, out brh, out bpx);
            bool left = c.Angle < -90 || c.Angle > 90; float k = CannonK;
            return new PointF(c.X + (left ? -1 : 1) * (px - bw / 2) * k, CBase(c) + (py - ft) * k);
        }
        PointF CannonMuzzle(Cannon c)
        {
            float bw, bh, ft, px, py, brw, brh, bpx; CannonGeom(c.Type, out bw, out bh, out ft, out px, out py, out brw, out brh, out bpx);
            PointF p = CannonPivot(c); double a = c.Angle * Math.PI / 180; float len = (brw - bpx) * CannonK;
            return new PointF(p.X + (float)Math.Cos(a) * len, p.Y + (float)Math.Sin(a) * len);
        }
        void DrawCannonArt(Graphics g, Cannon c, int alpha)
        {
            Bitmap body = FunT("cannon-" + c.Type + "-body"), bar = FunT("cannon-" + c.Type + "-barrel"); if (body == null || bar == null) return;
            float bw, bh, ft, px, py, brw, brh, bpx; CannonGeom(c.Type, out bw, out bh, out ft, out px, out py, out brw, out brh, out bpx);
            float k = CannonK; bool left = c.Angle < -90 || c.Angle > 90; float ang = left ? 180 - c.Angle : c.Angle;   // facing left: draw mirrored
            System.Drawing.Imaging.ImageAttributes ia = null;
            if (alpha < 255) { ia = new System.Drawing.Imaging.ImageAttributes(); System.Drawing.Imaging.ColorMatrix cm = new System.Drawing.Imaging.ColorMatrix(); cm.Matrix33 = alpha / 255f; ia.SetColorMatrix(cm); }
            GraphicsState st = g.Save();
            if (c.Build < 1) g.SetClip(new RectangleF(c.X - bw * k, CBase(c) - (ft + 20) * k * c.Build, bw * 2 * k, (ft + 20) * k * c.Build + 2));   // rises from the bottom as it's built
            g.InterpolationMode = ArtStyle == "pixel" ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.TranslateTransform(c.X, CBase(c)); if (left) g.ScaleTransform(-1, 1);
            GraphicsState sb = g.Save(); g.TranslateTransform((px - bw / 2) * k, (py - ft) * k); g.RotateTransform(ang); g.TranslateTransform(-c.Recoil * 4 * k, 0);
            g.DrawImage(bar, new Rectangle((int)(-bpx * k), (int)(-brh / 2 * k), (int)(brw * k), (int)(brh * k)), 0, 0, bar.Width, bar.Height, GraphicsUnit.Pixel, ia);
            g.Restore(sb);
            g.DrawImage(body, new Rectangle((int)(-bw / 2 * k), (int)(-ft * k), (int)(bw * k), (int)(bh * k)), 0, 0, body.Width, body.Height, GraphicsUnit.Pixel, ia);
            g.Restore(st);
            if (ia != null) ia.Dispose();
            if (c.Build < 1) DrawScaffold(g, c, CBase(c), k);   // the scaffolding in front while it goes up
        }

        void DrawCannon(Graphics g, float x, float y, float angle, float recoil, int alpha, float u)
        {
            GraphicsState st = g.Save(); g.TranslateTransform(x, y);
            using (SolidBrush body = new SolidBrush(Color.FromArgb(alpha, 150, 182, 232))) using (SolidBrush dark = new SolidBrush(Color.FromArgb(alpha, 92, 120, 172))) using (SolidBrush wheel = new SolidBrush(Color.FromArgb(alpha, 66, 60, 86))) using (SolidBrush snow = new SolidBrush(Color.FromArgb(alpha, 248, 250, 255)))
            {
                GraphicsState s2 = g.Save(); g.TranslateTransform(0, -11 * u); g.RotateTransform(angle);
                g.FillRectangle(dark, -recoil * 3 * u, -3 * u, 22 * u, 6 * u); g.FillRectangle(body, 18 * u - recoil * 3 * u, -4 * u, 4 * u, 8 * u);
                g.Restore(s2);
                g.FillEllipse(body, -12 * u, -16 * u, 24 * u, 13 * u); g.FillEllipse(snow, -5 * u, -21 * u, 10 * u, 8 * u);
                g.FillEllipse(wheel, -11 * u, -7 * u, 8 * u, 8 * u); g.FillEllipse(wheel, 3 * u, -7 * u, 8 * u, 8 * u);
            }
            g.Restore(st);
        }

        void DrawBuilding(Graphics g, float x, float y, float u, int stage, int team, double t)
        {
            if (stage == 0) return;
            Color flagC = team == 1 ? Color.FromArgb(90, 150, 230) : Color.FromArgb(220, 70, 80);
            using (Pen seam = new Pen(Color.FromArgb(200, 202, 210, 234), Math.Max(1f, 0.45f * u))) using (SolidBrush dark = new SolidBrush(Color.FromArgb(255, 40, 36, 60))) using (SolidBrush cap = new SolidBrush(Color.FromArgb(255, 252, 253, 255)))
            {
                Action<RectangleF> block = delegate (RectangleF r)   // a wall of ice blocks: soft shading, staggered seams, snow on top
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom + 1), Color.FromArgb(255, 248, 250, 255), Color.FromArgb(255, 212, 218, 240))) g.FillRectangle(lb, r);
                    float bh = 4 * u; int row = 0;
                    for (float yy = r.Bottom - bh; yy > r.Top + 0.5f; yy -= bh, row++)
                    {
                        g.DrawLine(seam, r.Left, yy, r.Right, yy);
                        for (float xx = r.Left + (row % 2 == 0 ? 3.5f : 7) * u; xx < r.Right - 1; xx += 7 * u) g.DrawLine(seam, xx, yy, xx, Math.Min(r.Bottom, yy + bh));
                    }
                    g.FillRectangle(cap, r.Left - 0.5f * u, r.Top - 1 * u, r.Width + 1 * u, 1.6f * u);
                };
                Action<float, float> flag = delegate (float fx, float top)
                {
                    using (Pen pole = new Pen(Color.FromArgb(255, 120, 100, 80), Math.Max(1f, 0.6f * u))) g.DrawLine(pole, fx, top, fx, top - 12 * u);
                    float wv = (float)Math.Sin(t / 220 + fx) * 1.5f * u;
                    using (SolidBrush fb = new SolidBrush(flagC)) g.FillPolygon(fb, new PointF[] { new PointF(fx, top - 12 * u), new PointF(fx + 4 * u, top - 11 * u + wv * 0.5f), new PointF(fx + 8 * u, top - 10 * u + wv), new PointF(fx + 4 * u, top - 8.5f * u + wv * 0.5f), new PointF(fx, top - 7 * u) });
                };
                Action<float, float, float> tower = delegate (float tx, float w, float h)
                {
                    block(new RectangleF(tx - w / 2, y - h, w, h));
                    for (int k = 0; k < 3; k++) block(new RectangleF(tx - w / 2 + k * (w - w / 4) / 2f, y - h - 3 * u, w / 4, 3 * u));   // battlements
                    g.FillRectangle(dark, tx - 0.9f * u, y - h * 0.62f, 1.8f * u, 4 * u);
                };
                if (stage == 1)
                    using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(0, y - 6 * u), new PointF(0, y + 1), Color.FromArgb(255, 250, 251, 255), Color.FromArgb(255, 214, 220, 240))) g.FillEllipse(lb, x - 10 * u, y - 6 * u, 20 * u, 8 * u);
                else if (stage == 2)
                {
                    RectangleF dome = new RectangleF(x - 13 * u, y - 13 * u, 26 * u, 26 * u);
                    using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(0, dome.Top), new PointF(0, y + 1), Color.FromArgb(255, 250, 251, 255), Color.FromArgb(255, 212, 218, 240))) g.FillPie(lb, dome.X, dome.Y, dome.Width, dome.Height, 180, 180);
                    for (int r = 1; r <= 2; r++) { float yy = y - r * 4.2f * u, half = (float)Math.Sqrt(Math.Max(0, 13 * 13 - (r * 4.2) * (r * 4.2))) * u; g.DrawLine(seam, x - half, yy, x + half, yy); for (float xx = x - half + (r % 2 == 0 ? 3 : 6) * u; xx < x + half - 1; xx += 6 * u) g.DrawLine(seam, xx, yy, xx, yy + 4.2f * u); }
                    g.FillPie(dark, x - 4 * u, y - 6 * u, 8 * u, 12 * u, 180, 180);
                    using (SolidBrush glowDoor = new SolidBrush(Color.FromArgb(90, 150, 200, 255))) g.FillPie(glowDoor, x - 2.5f * u, y - 4 * u, 5 * u, 8 * u, 180, 180);
                }
                else if (stage == 3) { tower(x, 10 * u, 27 * u); flag(x, y - 30 * u); }
                else
                {
                    block(new RectangleF(x - 16 * u, y - 15 * u, 32 * u, 15 * u));
                    g.FillPie(dark, x - 4.5f * u, y - 9 * u, 9 * u, 18 * u, 180, 180);
                    tower(x - 17 * u, 10 * u, 25 * u); tower(x + 17 * u, 10 * u, 25 * u); flag(x - 17 * u, y - 28 * u); flag(x + 17 * u, y - 28 * u);
                }
            }
        }

        void DrawFisher(Graphics g, double t, float u)
        {
            Fisher fi = fisher; if (fi == null) return;
            int i; SnowWindow w = WinOf(fi.H, out i); if (w == null) return;
            float hx = w.Rect.Left + fi.HoleRX, top = w.Rect.Top - CapAt(fi.H, fi.HoleRX) + 1 * ui;
            if (Covered(hx, w.Rect.Top - 2, i)) return;
            if (fi.State >= 2 || (fi.State == 1 && t - fi.At > 1200))   // the hole
                using (SolidBrush hole = new SolidBrush(Color.FromArgb(255, 24, 30, 48))) using (SolidBrush water = new SolidBrush(Color.FromArgb(255, 40, 70, 110))) { g.FillEllipse(hole, hx - 7 * u, top - 2 * u, 14 * u, 4.5f * u); g.FillEllipse(water, hx - 5 * u, top - 1 * u, 10 * u, 2.5f * u); }
            float px = w.Rect.Left + fi.RX, py = w.Rect.Top - CapAt(fi.H, fi.RX) + 1 * ui;
            float bob = fi.State == 0 || fi.State == 4 ? (float)Math.Sin(t / 160) * 6 : 0;
            Bitmap sp = ArtStyle == "pixel" ? Fun("penguin") : Art2("char-penguin");
            DrawSprite(g, sp, px, py, ArtStyle == "pixel" ? 0.42f * ui : 0.22f * ui, fi.Dir < 0, bob);
            if (fi.State == 1)   // the little saw
                using (Pen saw = new Pen(Color.FromArgb(255, 200, 206, 220), 1.5f * ui)) { float s = (float)Math.Sin(t / 50) * 3 * u; g.DrawLine(saw, hx - 5 * u + s, top - 6 * u, hx + 5 * u + s, top - 1 * u); }
            if (fi.State >= 2 && fi.State <= 3)
            {
                float tipX = px + fi.Dir * 9 * u, tipY = py - 17 * u - (fi.State == 3 ? 2 * u : 0);
                using (Pen rod = new Pen(Color.FromArgb(255, 150, 110, 70), 1.4f * ui)) g.DrawLine(rod, px + fi.Dir * 2 * u, py - 8 * u, tipX, tipY);
                float k = fi.State == 3 ? (float)Math.Min(1, (t - fi.At) / 1200.0) : 0;
                float cy = top - k * 20 * u;
                using (Pen ln = new Pen(Color.FromArgb(200, 230, 230, 240), 1f)) g.DrawLine(ln, tipX, tipY, hx, fi.State == 3 ? cy : top);   // the line disappears into the hole
                if (fi.State == 2) using (SolidBrush bb = new SolidBrush(Color.FromArgb(255, 230, 80, 80))) g.FillEllipse(bb, hx - 1.5f * u, top - 2 * u + (float)Math.Sin(t / 300) * 0.8f * u, 3 * u, 3 * u);
                if (fi.State == 3 && k > 0.1f)
                {
                    double since = t - fi.At;
                    if (fi.Catch == 0)   // a flopping fish, then a happy gulp
                    {
                        if (since < 2300) { GraphicsState st = g.Save(); g.TranslateTransform(hx, cy); g.RotateTransform((float)Math.Sin(t / 60) * 30); using (SolidBrush f = new SolidBrush(Color.FromArgb(255, 120, 180, 220))) { g.FillEllipse(f, -6 * u, -2.5f * u, 12 * u, 5 * u); g.FillPolygon(f, new PointF[] { new PointF(6 * u, 0), new PointF(10 * u, -3 * u), new PointF(10 * u, 3 * u) }); } g.Restore(st); }
                    }
                    else if (fi.Catch == 1) { if (since < 2300) DrawBoot(g, hx, cy, u, (float)Math.Sin(t / 120) * 15, 255); }
                    else { using (SolidBrush ch = new SolidBrush(Color.FromArgb(255, 150, 96, 50))) g.FillRectangle(ch, hx - 5 * u, cy - 4 * u, 10 * u, 7 * u); using (SolidBrush gold = new SolidBrush(Color.FromArgb(255, 250, 210, 90))) g.FillRectangle(gold, hx - 5 * u, cy - 1 * u, 10 * u, 1.5f * u); GlowSprite.Draw(g, hx, cy - 4 * u, 14 * u, 255, 230, 140, 0.6f); }
                }
            }
        }
        void DrawBoot(Graphics g, float x, float y, float u, float angle, int alpha)
        {
            GraphicsState st = g.Save(); g.TranslateTransform(x, y); g.RotateTransform(angle);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 110, 76, 50))) { g.FillRectangle(b, -3 * u, -8 * u, 5 * u, 8 * u); g.FillRectangle(b, -3 * u, -2 * u, 9 * u, 3 * u); }
            g.Restore(st);
        }
        Bitmap Art2(string name)   // the existing character art in the current style (detailed or soft)
        {
            string key = name + "-" + (VehicleStyle == "silhouette" ? "soft" : "detailed"); Bitmap b;
            if (!critterSprites.TryGetValue(key, out b))
            {
                string file = System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath), "snow"), key + ".png");
                if (!System.IO.File.Exists(file)) file = System.IO.Path.Combine("snow", key + ".png");
                try { using (Image src = Image.FromFile(file)) b = new Bitmap(src); } catch { b = null; }
                critterSprites[key] = b;
            }
            return b;
        }
    }
}
