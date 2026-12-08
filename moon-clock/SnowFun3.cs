#pragma warning disable 0649, 0414, 0169   // (data slots of retired battle features, never filled in anymore)
// Snowball battles on your desktop (snowmen versus penguins along the snowbank), characters you can pick up, throw
// and poke, a setup mode for placing your armies, and a control panel for starting fights and summoning things.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        public float CharSize = 0.6f;
        public bool BattleAuto = true;
        public string SetupItem = "";      // what the control panel is placing, if anything
        public bool HoverGrab;             // the pointer is over something you can pick up or poke
        public string Layout = "";         // your armies: "snowman:0.120;penguin:0.880;fort:0.150;catapult0:0.300"
        public bool LayoutChanged;
        public bool DesktopShown   // windows cover less than about a fifth of the screen
        {
            get
            {
                double a = 0; Rectangle all = new Rectangle(0, 0, W, H);
                foreach (SnowWindow w in wins) { Rectangle r = Rectangle.Intersect(w.Rect, all); if (r.Width > 0 && r.Height > 0) a += (double)r.Width * r.Height; }
                return a < 0.2 * W * H;
            }
        }
        // the part of the screen that catches clicks while you aim, place things or are at the controls (never the taskbar)
        public RectangleF CaptureArea
        {
            get
            {
                if (Aiming || controlled != null) return new RectangleF(0, 0, W, Ground);
                if (SetupItem != "" || Placing) { float top = Ground - 3.2f * SoldierH; return new RectangleF(0, top, W, Ground - top); }
                return RectangleF.Empty;
            }
        }

        class Soldier { public float X, Y, VX, VY, Angle, Wobble; public int Team, Hp = 3, State; public double NextThrow, Until, ThrowShow; public bool OnBlock; public Rectangle Stand; public int Kind, Face = 1, Role, Giant, FreezeShots, Triple; public double FrozenUntil, ShieldUntil, SpeedUntil; public bool Thrown, Hero; public float PrevX = -1e9f, WalkPh; public int Scheme; }   // Role: 1 medic, 2 repairer   // State 0 standing, 1 toppled, 2 flying
        readonly List<Soldier> soldiers = new List<Soldier>();
        class GroundFort { public float X; public int Hp = 4; }
        readonly List<GroundFort> groundForts = new List<GroundFort>();
        class GroundCat { public float X, Build; public int Team, Hp = 6; public double NextFire, FireStart = -1e9, Born; }   // Build: 0 to 1 while the crew puts it together
        readonly List<GroundCat> groundCats = new List<GroundCat>();
        bool battleOn, forceGinger; double battleRestart = -1, desktopSince = -1;
        class Held { public int Kind, Team, Hp; public double At; public float StartX, StartY; public object Source; public bool HasGift; }   // Kind -1: poke only
        Held held;

        float SoldierH { get { return 140 * TinyScale; } }
        PointF SoldierCenter(Soldier s) { return new PointF(s.X, s.Y - SoldierH * 0.45f); }
        bool SoldierPoint(object target, out PointF p)
        {
            Soldier s = target as Soldier; p = PointF.Empty;
            if (s == null || !soldiers.Contains(s) || s.State == 2) return false;
            p = SoldierCenter(s); return true;
        }
        Soldier Walker(float x, int team, double t)
        {
            Soldier s = AddSoldier(x, team, t); s.X = team == 0 ? 12 * ui : W - 12 * ui; homes[s] = Math.Max(10 * ui, Math.Min(W - 10 * ui, x)); return s;
        }
        Soldier AddSoldier(float x, int team, double t)
        {
            Soldier s = new Soldier(); s.X = Math.Max(10 * ui, Math.Min(W - 10 * ui, x)); s.Y = BankTop(s.X); s.Team = team; s.NextThrow = t + 1200 + rng.NextDouble() * 2000; soldiers.Add(s); s.Kind = rng.Next(2); s.Face = team == 0 ? 1 : -1;   // a snowman or a penguin, on either team
            s.Scheme = rng.Next(4);   // (a robot's colour scheme)
            return s;
        }

        // ---------------- commands from the control panel
        public void Command(string what, double t)
        {
            if (DesktopCalm && (what == "fight" || what == "stop" || what == "wave" || what == "ginger" || what == "roll" || what == "powerup")) return;   // those are gone from the desktop
            if (what != "stop" && what != "clear" && what != "flatten") TruceOffUntil = t + 600000;   // you asked: everyone wakes up for 10 minutes
            if (what == "yeti") forcedYeti = true;
            if (what == "fight") StartBattle(t);
            else if (what == "stop") { battleOn = false; battleRestart = t + 600000; }
            else if (what == "yeti") { if (yeti == null) nextYeti = Math.Max(0, t - 1); }   // (never below zero, which means "not scheduled yet")
            else if (what == "ginger") { nextGinger = Math.Max(0, t - 1); forceGinger = true; }
            else if (what == "roll") { if (roller == null) nextRoll = Math.Max(0, t - 1); }
            else if (what == "wave") { if (cannonList.Count == 0) { banner = "Place a cannon first (Set up, then a cannon)"; bannerUntil = t + 3500; } else StartWave(t); }
            else if (what == "flatten") FlattenWorks();
            else if (what == "swoop") StartSwoop(t, rng.Next(2));
            else if (what == "duel") StartDuel(t);
            else if (what == "brawl") StartBrawl(t);   // the four-way brawl
            else if (what == "boss") { if (DesktopCalm) StartBossDuel(t); else { if (!battleOn) StartBattle(t); StartBoss(t); } }   // on the desktop: the golem against the queen
            else if (what == "powerup") { if (!battleOn) StartBattle(t); DropPowerUp(t); }
            else if (what == "clear") { soldiers.Clear(); groundForts.Clear(); groundCats.Clear(); built.Clear(); battleOn = false; Layout = ""; LayoutChanged = true; }
        }

        void StartBattle(double t)
        {
            ResetFlags(); ResetHeroes(); rides.Clear();   // (the sled and snowmobile park once the machines have their spots)
            if (Bosses && !DesktopCalm && BattlesSinceBoss >= 3 && boss == null) { bossAt = t + 20000; BattlesSinceBoss = 0; }   // every few battles, a boss
            if (string.IsNullOrEmpty(Layout))   // no saved army: keep everyone already here and only top each side up
            {
                int[] have = new int[2]; foreach (Soldier s in soldiers) if (s.Team <= 1 && s.State != 2) have[s.Team]++;
                for (int i = have[0]; i < SoldiersPerSide; i++) Walker(W * (0.08f + 0.06f * i), 0, t);   // they walk in from the edges
                for (int i = have[1]; i < SoldiersPerSide; i++) Walker(W * (0.92f - 0.06f * i), 1, t);
                if (groundForts.Count == 0 && !DesktopCalm) { PlaceThing("fort", FreeX(W * 0.31f, MachHalf * 0.9f, null), t, false); PlaceThing("fort", FreeX(W * 0.69f, MachHalf * 0.9f, null), t, false); }   // each in a free spot
                int k0 = 0, k1 = 0; foreach (GroundCat c in groundCats) { if (c.Team == 0) k0++; else k1++; }
                for (; k0 < MaxCatapults; k0++) { float cx = FreeX(W * 0.04f, MachHalf * 1.5f, null); if (cx < W * 0.3f) PlaceThing("catapult0", cx, t, false); }   // no room near its side: none
                for (; k1 < MaxCatapults; k1++) { float cx = FreeX(W * 0.96f, MachHalf * 1.5f, null); if (cx > W * 0.7f) PlaceThing("catapult1", cx, t, false); }
                battleOn = true; battleRestart = -1; banner = "The snowball fight begins!"; bannerUntil = t + 2500;
                return;
            }
            soldiers.Clear(); groundForts.Clear(); groundCats.Clear();
            bool any = false;
            foreach (string part in Layout.Split(';'))
            {
                string[] kv = part.Split(':'); float f;
                if (kv.Length != 2 || !float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out f) || float.IsNaN(f) || f < 0 || f > 1) continue;   // damaged entries are skipped
                PlaceThing(kv[0], f * W, t, false); any = true;
            }
            if (!any)   // no armies set up yet: four snowmen against four penguins, a fort and a catapult each
            {
                for (int i = 0; i < 4; i++) { AddSoldier(W * (0.08f + 0.06f * i), 0, t); AddSoldier(W * (0.92f - 0.06f * i), 1, t); }
                PlaceThing("fort", W * 0.31f, t, false); PlaceThing("fort", W * 0.69f, t, false);
                PlaceThing("catapult0", W * 0.04f, t, false); PlaceThing("catapult1", W * 0.96f, t, false);
            }
            battleOn = true; battleRestart = -1; banner = "The snowball fight begins!"; bannerUntil = t + 2500;
        }

        void PlaceThing(string item, float x, double t, bool remember)
        {
            if (item == "snowman" || item == "penguin")   // the team comes from the side of the screen, the kind from what you picked
            { int tm = x < W / 2 ? 0 : 1; Soldier ns = remember ? AddSoldier(x, tm, t) : Walker(x, tm, t); ns.Kind = item == "penguin" ? 1 : 0; }
            else if (item == "fort") { GroundFort f = new GroundFort(); f.X = x; groundForts.Add(f); }
            else if (item == "catapult0" || item == "catapult1") { GroundCat c = new GroundCat(); c.X = x; c.Team = item == "catapult1" ? 1 : 0; c.Born = t; c.NextFire = t + 3000 + rng.NextDouble() * 3000; groundCats.Add(c); }
            else if (item == "turret" || item == "blaster" || item == "mortar")
            {
                if (CannonFracs.Count >= 3) { CannonFracs.RemoveAt(0); CannonTypes.RemoveAt(0); }
                CannonFracs.Add(x / W); CannonTypes.Add(item); CannonsChanged = true; SyncCannons(); return;
            }
            else if (item == "remove")
            {
                float best = 46 * ui; object hit = null;
                foreach (Soldier s in soldiers) if (Math.Abs(s.X - x) < best) { best = Math.Abs(s.X - x); hit = s; }
                foreach (GroundFort f in groundForts) if (Math.Abs(f.X - x) < best) { best = Math.Abs(f.X - x); hit = f; }
                foreach (GroundCat c in groundCats) if (Math.Abs(c.X - x) < best) { best = Math.Abs(c.X - x); hit = c; }
                for (int i = 0; i < CannonFracs.Count; i++) if (Math.Abs(CannonFracs[i] * W - x) < best) { best = Math.Abs(CannonFracs[i] * W - x); hit = i; }
                if (hit is Soldier) soldiers.Remove((Soldier)hit); else if (hit is GroundFort) groundForts.Remove((GroundFort)hit); else if (hit is GroundCat) groundCats.Remove((GroundCat)hit);
                else if (hit is int) { CannonFracs.RemoveAt((int)hit); CannonTypes.RemoveAt((int)hit); CannonsChanged = true; SyncCannons(); }
                if (hit != null) Burst(x, BankTop(x) - 12 * ui, 8 * ui, 0);
            }
            if (remember) SaveLayout();
        }
        void SaveLayout()
        {
            List<string> parts = new List<string>();
            foreach (Soldier s in soldiers) if (s.Team <= 1) parts.Add((s.Team == 0 ? "snowman:" : "penguin:") + (s.X / W).ToString("0.000", CultureInfo.InvariantCulture));
            foreach (GroundFort f in groundForts) parts.Add("fort:" + (f.X / W).ToString("0.000", CultureInfo.InvariantCulture));
            foreach (GroundCat c in groundCats) parts.Add("catapult" + c.Team + ":" + (c.X / W).ToString("0.000", CultureInfo.InvariantCulture));
            Layout = string.Join(";", parts.ToArray()); LayoutChanged = true;
        }

        // a snowman on a window that moved or closed tumbles down to the snowbank instead of vanishing
        void TumbleDown(Tiny m, SnowWindow w)
        {
            float x = m.LastX, y = m.LastY;
            if (x == 0 && y == 0 && w != null) { PointF f = TinyFeet(m, w); x = f.X; y = f.Y; }
            if (m.State == 0 || (x == 0 && y == 0) || DesktopCalm) { Burst(x, y - 10 * ui, 10 * ui, 0); return; }   // on the desktop: a puff of snow, no soldier
            Soldier s = new Soldier(); s.X = x; s.Y = y; s.VX = (float)(rng.NextDouble() - 0.5) * 120 * ui; s.VY = -60 * ui; s.State = 2; s.Team = m.Team == 1 ? 1 : 0; s.Hp = Math.Max(1, m.Hp);
            soldiers.Add(s);
        }

        void SoldierHit(Soldier s, Ball b)
        {
            if (s.ShieldUntil > nowT) { Burst(s.X, s.Y - SoldierH * 0.5f, 6 * ui, 0); return; }   // the ice shield takes it
            Snd(b != null && b.Style == 2 ? "b-ice" : "b-splat");
            if (b != null && b.Style == 4)   // a giant snowball knocks everyone around flying
                foreach (Soldier e in soldiers) if (e != s && e.Team == s.Team && e.State != 2 && Math.Abs(e.X - s.X) < 55 * ui) { e.State = 2; e.OnBlock = false; e.VX = Math.Sign(e.X - s.X + 0.1f) * 220 * ui; e.VY = -260 * ui; e.Hp--; }
            if (b != null && b.Style == 2) s.FrozenUntil = nowT + 3000;   // an icicle spear freezes
            foreach (GroundFort f in groundForts)
                if (Math.Abs(f.X - s.X) < 28 * ui && rng.NextDouble() < 0.6)   // the fort takes the hit
                { f.Hp--; Burst(f.X, BankTop(f.X) - 10 * ui, 7 * ui, 0); if (f.Hp <= 0) { Burst(f.X, BankTop(f.X) - 8 * ui, 12 * ui, 0); groundForts.Remove(f); } return; }
            s.Hp -= b.Source is GroundCat || b.Style == 4 ? 2 : 1; s.Wobble = 1;
            { Soldier hs = b.Source as Soldier; if (hs != null && hs.Hero && HeroLevel(hs.Team) >= 3) s.Hp--; }   // a seasoned hero hits harder
            if (s.Hp <= 0) { PointF c = SoldierCenter(s); Burst(c.X, c.Y, 9 * ui, 0); Burst(c.X, c.Y + 6 * ui, 7 * ui, 0); soldiers.Remove(s); }
        }

        void StepBattle(double t, float dt)
        {
            if (DesktopShown) { if (desktopSince < 0) desktopSince = t; } else desktopSince = -1;
            if (BattleAuto && !battleOn && SetupItem == "" && IsPrimary && DesktopShown && t - desktopSince > 4000 && !NightCamp && (battleRestart < 0 || t > battleRestart)) StartBattle(t);
            foreach (Soldier s in soldiers.ToArray())
            {
                s.Wobble *= (float)Math.Pow(0.05, dt);
                if (s.State == 2)   // flying: thrown by you, or tumbling off a window
                {
                    float prevY = s.Y; s.VY += 900 * ui * dt; s.X += s.VX * dt; s.Y += s.VY * dt; s.Angle += s.VX * dt * 0.6f;
                    if (LandOnBlock(s, prevY)) continue;   // landed on a desktop icon
                    bool landedOnWindow = false;
                    foreach (KeyValuePair<IntPtr, Cap> kv in caps)   // caught by a snowy window top on the way down
                    {
                        Rectangle r = kv.Value.Rect; float top = r.Top - CapAt(kv.Key, s.X - r.Left);
                        if (s.VY > 0 && s.Team <= 1 && s.X > r.Left + 8 * ui && s.X < r.Right - 8 * ui && prevY <= top && s.Y >= top)
                        {
                            Tiny m = new Tiny(); m.H = kv.Key; m.RX = s.X - r.Left; m.State = 1; m.Build = 1; m.Team = s.Team; m.Hp = s.Hp; m.NextAct = t + 1500; tinies.Add(m);
                            soldiers.Remove(s); landedOnWindow = true; break;
                        }
                    }
                    if (landedOnWindow) continue;
                    if (s.X < -40 * ui || s.X > W + 40 * ui) { soldiers.Remove(s); continue; }
                    float floor = BankTop(s.X);
                    if (s.Y >= floor)
                    {
                        float speed = Math.Abs(s.VY); s.Y = floor;
                        if (speed > 1300 * ui || s.Team == 2) { Burst(s.X, s.Y - 10 * ui, 10 * ui, 0); soldiers.Remove(s); continue; }   // too hard a landing (or a thrown marcher): poof
                        if (speed > 520 * ui) { s.State = 1; s.Angle = s.VX >= 0 ? 80 : -80; s.Until = t + 1800; } else { s.State = 0; s.Angle = 0; }
                        s.VX = 0; s.VY = 0; Burst(s.X, s.Y, 4 * ui, 0);
                    }
                    continue;
                }
                if (s.State == 1) { if (t > s.Until) { s.State = 0; s.Angle = 0; } continue; }   // toppled: gets back up
                if (IsBuried(s)) continue;   // plowed into the snow for a moment
                if (s.FrozenUntil > t) continue;   // frozen in a block of ice
                if (s == controlled) { if (!Riding(s)) s.Y = s.OnBlock ? s.Stand.Top : BankTop(s.X); continue; }   // you're in charge of this one
                if (StepRunner(s, t, dt)) continue;   // off to grab the other team's flag
                if (StepRole(s, t, dt)) continue;     // a medic or repairer at work
                if (!s.OnBlock) StepWalkHome(s, dt);
                SoldierBlocks(s, t, dt); if (s.State == 2) continue;   // up onto an icon, or down from one
                if (!s.OnBlock) s.Y = PerchY(s);
                if (NightCamp) continue;
                object target = null;
                if (yeti != null && yeti.State == 2) target = yeti;   // the Yeti: everyone pelts him
                else if (battleOn)
                {
                    List<object> enemies = new List<object>();
                    foreach (Soldier e in soldiers) if (e.Team != s.Team && e.Team <= 1 && e.State != 2) enemies.Add(e);
                    foreach (GingerMan gm in gingers) if (gm.H == IntPtr.Zero && gm.State == 1) enemies.Add(gm);
                    if (enemies.Count > 0) target = enemies[rng.Next(enemies.Count)];
                    object mach = EnemyMachine(s); if (mach != null && target != null) target = mach;   // sometimes they go for a cannon or catapult
                    if (boss != null && !boss.Leaving) target = boss;   // a boss: both teams fight it together
                }
                if (target != null && t > s.NextThrow)
                {
                    bool ok; PointF tp = TargetPoint(target, out ok);
                    if (ok)
                    {
                        float dir = tp.X < s.X ? -1 : 1; s.ThrowShow = t + 350;
                        LaunchFrom(s.X + dir * 8 * ui, s.Y - SoldierH * 0.75f, target, s, 2.8f * ui, 380); PowerShot(s, target, t);   // giant, triple or a freeze ray
                    }
                    s.NextThrow = t + (target is YetiState ? 900 + rng.NextDouble() * 800 : 1600 + rng.NextDouble() * 1800);
                    if (s.SpeedUntil > t || (s.Hero && HeroLevel(s.Team) >= 4)) s.NextThrow = t + (s.NextThrow - t) * 0.6;   // faster with speed boots or a seasoned hero
                }
            }
            if (battleOn && !NightCamp)
                foreach (GroundCat c in groundCats)
                {
                    if (t < c.NextFire || t - c.Born < 2000) continue;
                    c.NextFire = t + 6000 + rng.NextDouble() * 3000; c.FireStart = t;
                    List<Soldier> en = soldiers.FindAll(delegate (Soldier e) { return e.Team != c.Team && e.Team <= 1 && e.State != 2; });
                    if (en.Count > 0) { float k = 30 * Unit / 95f; LaunchFrom(c.X + (c.Team == 0 ? 1 : -1) * 30 * k, BankTop(c.X) - 120 * k, en[rng.Next(en.Count)], c, 4 * ui, 300); }
                }
            if (battleOn)   // has one side won?
            {
                bool a = false, b = false; foreach (Soldier s in soldiers) { if (s.Team == 0) a = true; if (s.Team == 1) b = true; }
                if (!a || !b)
                {
                    battleOn = false; banner = !a && !b ? "It's a draw!" : a ? "The red team wins!" : "The blue team wins!"; bannerUntil = t + 4500; OnBattleEnd(t);
                    Confetti(W / 2f, Ground - 80 * ui, 80); battleRestart = t + 30000;
                }
            }
        }

        // gingerbread men who parachute onto the snowbank (no window to land on) duel the nearest soldier
        void GingerOnGround(GingerMan gm, double t, float dt)
        {
            Soldier best = null; float bd = 1e9f;
            foreach (Soldier s in soldiers) if (s.State != 2 && s.Team <= 1) { float d = Math.Abs(s.X - gm.X); if (d < bd) { bd = d; best = s; } }
            if (best == null) { gm.X += gm.Dir * 14 * ui * dt; if (gm.X < 20 * ui || gm.X > W - 20 * ui) gm.Dir = -gm.Dir; if (t - gm.Born > 45000) gingers.Remove(gm); return; }
            gm.Dir = best.X < gm.X ? -1 : 1;
            if (bd > 110 * ui) gm.X += gm.Dir * 18 * ui * dt;
            else if (t > gm.NextThrow) { PointF f = GingerFeet(gm); LaunchFrom(f.X + gm.Dir * 6 * ui, f.Y - 30 * ui, best, gm, 2.6f * ui, 300); gm.NextThrow = t + 1300 + rng.NextDouble() * 900; }
        }
        void SquashSoldiers(float x)
        {
            foreach (Soldier s in soldiers.ToArray()) if (s.State != 2 && Math.Abs(s.X - x) < 36 * ui) { PointF c = SoldierCenter(s); Burst(c.X, c.Y, 10 * ui, 0); soldiers.Remove(s); }
        }

        // ---------------- picking things up, throwing them, and poking them
        // what's under the pointer: the closest thing wins, so a soldier in front of a big snowman doesn't hide it
        object FindGrab(float mx, float my)
        {
            if (AdventDay > 0 && Math.Abs(mx - AdventAt.X) < 22 * ui && my > AdventAt.Y - 46 * ui && my < AdventAt.Y + 4 * ui) return null;   // today's advent door always wins
            float h = SoldierH, bestD = float.MaxValue; object best = null;
            Action<object, float, float, float, float> consider = delegate (object o, float cx, float feet, float halfW, float tall)
            {
                if (Math.Abs(mx - cx) > halfW || my < feet - tall || my > feet + 4 * ui) return;
                float d = (mx - cx) * (mx - cx) + (my - (feet - tall / 2)) * (my - (feet - tall / 2));
                if (d < bestD) { bestD = d; best = o; }
            };
            foreach (Duelist dd in duelists) if (!dd.Leaving && dd.Fade > 0.5f) consider(dd, dd.X, dd.Y, DuelH(dd.Kind) * 0.28f, DuelH(dd.Kind));   // the golem and the queen
            foreach (Soldier s in soldiers) if (s.State != 2 && !IsBuried(s) && !Covered(s.X, s.Y - h / 2, wins.Count)) consider(s, s.X, s.Y, h * 0.32f, h);
            // (snowmen on top of windows stay click-through, so title bars keep working; hit them with Alt+click snowballs)
            foreach (Marcher m in marchers) consider(m, m.X, BankTop(m.X), h * 0.32f, h);
            foreach (GingerMan gm in gingers) { PointF f = GingerFeet(gm); consider(gm, f.X, f.Y, 18 * ui, 50 * ui); }
            foreach (Built b in built)
            {
                if (b.H != IntPtr.Zero) continue; float y = BankTop(b.X), tall = 0; foreach (float r in b.R) tall += r * 1.7f;
                if (!Covered(b.X, y - 8 * ui, wins.Count)) consider(b, b.X, y, b.R[0], tall);
            }
            if (yeti != null && yeti.State == 2) { PointF f = YetiFeet(); consider(yeti, f.X, f.Y, 60 * BigYetiScale, 220 * BigYetiScale); }
            foreach (Cannon c in AllCannons()) if (c.Build >= 1 && !Covered(c.X, CBase(c) - 10 * ui, wins.Count)) consider(c, c.X, CBase(c), 22 * ui * MachineScale / (0.38f * ui), 44 * ui * MachineScale / (0.38f * ui));
            foreach (GroundCat c in groundCats) { if (c.Build < 1) continue; float y = BankTop(c.X); if (!Covered(c.X, y - 8 * ui, wins.Count)) consider(c, c.X, y, 34 * ui * MachineScale / (0.38f * ui), 50 * ui * MachineScale / (0.38f * ui)); }
            foreach (Drake dk in drakes) consider(dk, dk.X, dk.Y, 260 * DrakeScale, 440 * DrakeScale);   // (a generous area: they're quick)
            return best;
        }

        void StepGrab(double t, float dt, float mx, float my, bool inside, bool down, bool click)
        {
            if (controlled != null) return;   // you're at the controls of a cannon or catapult
            if (overBubble) { HoverGrab = true; return; }   // the tour's speech bubble
            if (held != null)
            {
                HoverGrab = true;
                if (!down) Release(t, mx, my);
                return;
            }
            object hit = inside && SetupItem == "" && !Aiming && !Placing ? FindGrab(mx, my) : null;
            if (click && hit == null && pendingGrab != null && nowT - pendingAt < 450 && (!(pendingGrab is Drake) || drakes.Contains((Drake)pendingGrab)) && (!(pendingGrab is Duelist) || duelists.Contains((Duelist)pendingGrab))) hit = pendingGrab;   // what was under the pointer when you clicked
            if (click) pendingGrab = null;
            HoverGrab = hit != null;
            if (!click || hit == null) return;
            if (hit is Cannon || hit is GroundCat) { controlled = hit; controlCool = t + 300; banner = ""; return; }   // take the controls
            if (hit is YetiState || hit is Drake || hit is Duelist) { TakeOver(hit, t); return; }
            held = new Held(); held.At = t; held.StartX = mx; held.StartY = my; held.Source = hit; held.Kind = -1;
            Soldier sd = hit as Soldier; Tiny tm = hit as Tiny; Marcher mr = hit as Marcher;
            if (sd != null) { held.Kind = sd.Team == 1 ? 1 : 0; held.Team = sd.Team; held.Hp = sd.Hp; soldiers.Remove(sd); }
            else if (tm != null) { held.Kind = tm.Team == 1 ? 1 : 0; held.Team = tm.Team == 1 ? 1 : 0; held.Hp = tm.Hp; tinies.Remove(tm); }
            else if (mr != null) { held.Kind = 2; held.Team = 2; held.Hp = mr.Hp; held.HasGift = mr.HasGift; marchers.Remove(mr); }
        }

        void Release(double t, float mx, float my)
        {
            Held h = held; held = null;
            float moved = (float)Math.Sqrt((mx - h.StartX) * (mx - h.StartX) + (my - h.StartY) * (my - h.StartY));
            float[] first = mouseTrail.Count > 0 ? mouseTrail.Peek() : new float[] { (float)t, mx, my };
            float span = Math.Max(0.03f, (float)(t - first[0]) / 1000f), vx = (mx - first[1]) / span, vy = (my - first[2]) / span;
            bool poke = h.Kind == -1 || (moved < 8 * ui && t - h.At < 400);
            if (poke) { PutBack(h); if (h.Source is Soldier && soldiers.Contains((Soldier)h.Source)) TakeOver(h.Source, t); else Poke(h.Source, t, mx, my); return; }   // a quick click on a soldier: you take over
            // thrown
            if (h.Kind == 2 && h.HasGift) gifts++;   // a thrown marcher drops its gift back on the pile
            Soldier s = new Soldier(); s.X = mx; s.Y = my + SoldierH * 0.5f; s.Team = h.Team; s.Hp = Math.Max(1, h.Hp); s.State = 2;
            float sp = (float)Math.Sqrt(vx * vx + vy * vy), max = 2400 * ui; if (sp > max) { vx *= max / sp; vy *= max / sp; }
            s.VX = vx; s.VY = vy; soldiers.Add(s);
        }
        void PutBack(Held h)
        {
            if (h.Source is Soldier) soldiers.Add((Soldier)h.Source);
            else if (h.Source is Tiny) { Tiny m = (Tiny)h.Source; int i; if (WinOf(m.H, out i) != null && caps.ContainsKey(m.H)) tinies.Add(m); else { Soldier s = AddSoldier(m.LastX, m.Team == 1 ? 1 : 0, 0); s.Hp = m.Hp; } }
            else if (h.Source is Marcher) marchers.Add((Marcher)h.Source);
        }
        void Poke(object o, double t, float mx, float my)
        {
            if (Sounds != null) Sounds.Crunch();
            Built b = o as Built;
            if (b != null)   // knock the big snowman down
            {
                float y = BankTop(b.X), cy = y;
                for (int i = 0; i < b.R.Count; i++) { float r = b.R[i]; cy -= r * 1.6f; Burst(b.X, cy, r, (i - 1) * 60 * ui); Burst(b.X + (i - 1) * r, cy + r * 0.5f, r * 0.8f, 0); }
                built.Remove(b); return;
            }
            GingerMan gm = o as GingerMan; if (gm != null) { gm.Wobble = 1; gm.Hp--; if (gm.Hp <= 0) Crumble(gm); return; }
            YetiState ys = o as YetiState; if (ys != null) { ys.Hits++; ys.Flinch = 1; return; }
            double r2 = rng.NextDouble();
            Soldier s = o as Soldier; Tiny m = o as Tiny; Marcher mr = o as Marcher;
            if (s != null && r2 < 0.35) { s.State = 1; s.Angle = mx < s.X ? 80 : -80; s.Until = t + 1800; return; }   // topples over
            if (r2 < 0.7 || mr != null)
            {
                if (s != null) s.Wobble = 1; if (m != null) m.Wobble = 1;
                return;
            }
            // throws a snowball back at your pointer
            PointF from = s != null ? SoldierCenter(s) : PointF.Empty;
            if (m != null) { int i; SnowWindow w = WinOf(m.H, out i); if (w == null) return; PointF f = TinyFeet(m, w); from = new PointF(f.X, f.Y - SoldierH * 0.7f); m.State = 2; m.Target = null; m.ThrowAt = t + 1e9; m.State = 1; }
            if (s != null) s.ThrowShow = t + 350;
            float g = 520 * ui, T = 0.6f;
            Ball ball = new Ball(); ball.Small = true; ball.R = 2.8f * ui; ball.X = from.X; ball.Y = from.Y; ball.VX = (mx - from.X) / T; ball.VY = (my - from.Y - 0.5f * g * T * T) / T; balls.Add(ball);
        }

        // ---------------- drawing
        void DrawCatapultAt(Graphics g, float x, float y, bool towardsLeft, double since, float grow)
        {
            Bitmap bs = FunT("catapult2-base"), arm = FunT("catapult2-arm"); if (bs == null || arm == null) return;
            float k = 30 * Unit / 95f * grow;
            float ang = since < 350 ? 20 - 170 * (float)since / 350f : since < 1600 ? -150 + 170 * ((float)since - 350) / 1250f : 20;
            GraphicsState st = g.Save();
            g.InterpolationMode = ArtStyle == "pixel" ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.TranslateTransform(x, y); if (!towardsLeft) g.ScaleTransform(-1, 1);
            GraphicsState sa = g.Save(); g.TranslateTransform(-2 * k, -77 * k); g.RotateTransform(ang);
            g.DrawImage(arm, new RectangleF(-56 * k, -15 * k, 140 * k, 30 * k));
            if (since > 1600 && grow >= 1) DrawBall(g, 70 * k, -8 * k, 5 * k);
            g.Restore(sa);
            g.DrawImage(bs, new RectangleF(-100 * k, -95 * k, 200 * k, 100 * k));
            g.Restore(st);
        }

        void DrawBattle(Graphics g, double t)
        {
            if (!IsPrimary && soldiers.Count == 0) return;
            foreach (GroundFort f in groundForts)
            {
                float y = BankTop(f.X); if (Covered(f.X, y - 8 * ui, wins.Count) || NightCamp) continue;
                Bitmap sp = Fun(Theme == "winter" ? "fort" : "fort-" + Theme);   // the fort in the theme's material
                 float sc = (ArtStyle == "pixel" ? 0.45f : 0.42f) * ui * 1.6f * (MachineScale / (0.38f * ui)) * (f.Hp >= 3 ? 1 : 0.75f);
                DrawSprite(g, sp, f.X, y, sc, false, 0);
            }
            foreach (GroundCat c in groundCats)
            {
                float y = BankTop(c.X); if (Covered(c.X, y - 8 * ui, wins.Count) || NightCamp) continue;
                GraphicsState cs0 = null;
                if (c.Build < 1) { cs0 = g.Save(); float hgt = 150 * (30 * Unit / 95f); g.SetClip(new RectangleF(c.X - 200 * ui, y - hgt * c.Build, 400 * ui, hgt * c.Build + 4)); }   // rising from the bottom as it's built
                DrawCatapultAt(g, c.X, y, c.Team == 1, t - c.FireStart, 1);
                if (cs0 != null) { g.Restore(cs0); DrawCatScaffold(g, c.X, y); }
            }
            if (!NightCamp)
                foreach (Soldier s in soldiers)
                {
                    if (IsBuried(s) || (s.State != 2 && Covered(s.X, s.Y - SoldierH / 2, wins.Count))) continue;
                    Bitmap sp = SoldierSprite(s, t < s.ThrowShow);
                    bool faceLeft = s.Face < 0;   // facing where they're going
                    Region behind = BehindIcons(s); GraphicsState gs0 = null;
                    if (behind != null) { gs0 = g.Save(); g.SetClip(behind, CombineMode.Intersect); }   // standing behind an icon: hidden by it
                    float ady, aang; AnimPose(s, t, out ady, out aang);   // the walk, the waddle, the throw
                    DrawSprite(g, sp, s.X, s.Y - ady, ArtScale("tiny", TinyScale), faceLeft, s.Angle + aang + s.Wobble * (float)Math.Sin(t / 40) * 14);
                    if (gs0 != null) { g.Restore(gs0); behind.Dispose(); }
                }
            // what you're holding swings under the pointer
            if (held != null && held.Kind >= 0 && lastMx >= 0)
            {
                Tiny look = new Tiny(); look.Team = held.Team;
                DrawSprite(g, TinySprite("tiny-3", look), lastMx, lastMouseY + SoldierH * 0.55f, ArtScale("tiny", TinyScale), false, (float)Math.Sin(t / 120) * 12);
            }
            // setup mode: a see-through preview of what a click will place
            if (SetupItem != "" && lastMx >= 0 && IsPrimary)
            {
                float x = lastMx, y = BankTop(x);
                using (Pen p = new Pen(Color.FromArgb(160, 255, 255, 255), 1.5f * ui)) { p.DashStyle = DashStyle.Dash; g.DrawLine(p, x, y - SoldierH * 1.3f, x, y); }
                string label = SetupItem == "snowman" ? "snowman" : SetupItem == "penguin" ? "penguin" : SetupItem == "fort" ? "fort" : SetupItem == "catapult0" ? "snowmen's catapult" : SetupItem == "catapult1" ? "penguins' catapult" : SetupItem == "remove" ? "remove" : SetupItem;
                if (SetupItem == "snowman" || SetupItem == "penguin") { Tiny look = new Tiny(); look.Team = SetupItem == "penguin" ? 1 : 0; GraphicsState st = g.Save(); DrawSprite(g, TinySprite("tiny-3", look), x, y, ArtScale("tiny", TinyScale), SetupItem == "penguin", 0); g.Restore(st); }
                using (Font f = new Font("Segoe UI Semibold", 12 * ui, FontStyle.Regular, GraphicsUnit.Pixel)) using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                    g.DrawString("click to place: " + label, f, b, x + 10 * ui, y - SoldierH * 1.3f);
            }
        }
    }

    // ------------------------------------------------------------------ the control panel
    class SnowPanel : Form
    {
        static SnowPanel open;
        public static Rectangle OpenBounds { get { return open != null && !open.IsDisposed && open.Visible ? open.Bounds : Rectangle.Empty; } }
        public static void ShowPanel()
        {
            if (open != null && !open.IsDisposed) { open.Activate(); return; }
            open = new SnowPanel(); open.Show();
        }
        readonly Label status = new Label();
        SnowPanel()
        {
            Text = "Snow controls"; FormBorderStyle = FormBorderStyle.FixedToolWindow; TopMost = true; ShowInTaskbar = true; StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(28, 22, 40); ForeColor = Color.FromArgb(236, 228, 244); Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
            FlowLayoutPanel col = new FlowLayoutPanel(); col.FlowDirection = FlowDirection.TopDown; col.WrapContents = false; col.AutoSize = true; col.Padding = new Padding(10); col.Dock = DockStyle.Fill;
            Controls.Add(col);
            Action<string> heading = delegate (string s) { Label l = new Label(); l.Text = s; l.AutoSize = true; l.Font = new Font("Segoe UI Semibold", 10f); l.Margin = new Padding(0, 8, 0, 2); col.Controls.Add(l); };
            Func<FlowLayoutPanel> row = delegate { FlowLayoutPanel r = new FlowLayoutPanel(); r.AutoSize = true; r.WrapContents = true; r.MaximumSize = new Size(380, 0); r.Margin = new Padding(0); col.Controls.Add(r); return r; };
            string[] gone = { "Full battle", "Start a fight", "Stop the fight", "Drop a power-up", "Gingerbread men", "A wave of snowmen", "A giant snowball", "Done placing", "Save army", "Use army", "Clear the battlefield", "Flatten the buildings" };
            Action<FlowLayoutPanel, string, Action> button = delegate (FlowLayoutPanel r, string text, Action act)
            {
                foreach (string gn in gone) if (text.StartsWith(gn)) return;   // (removed from the desktop)
                if (text == "Snowman" || text == "Penguin" || text == "Fort" || text == "Snowmen's catapult" || text == "Penguins' catapult") return;
                if (text == "A boss") text = "Golem against queen";
                Button b = new Button(); b.Text = text; b.AutoSize = true; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Color.FromArgb(90, 76, 120);
                b.BackColor = Color.FromArgb(44, 36, 62); b.ForeColor = ForeColor; b.Margin = new Padding(0, 0, 6, 6); b.Click += delegate { act(); }; r.Controls.Add(b);
            };
            heading("Presets");
            FlowLayoutPanel r0 = row();
            button(r0, "Calm (just snow)", delegate { SnowManager.Preset("calm"); status.Text = "Calm: just the snow."; });
            button(r0, "Playful", delegate { SnowManager.Preset("playful"); status.Text = "Playful: the Yeti, the dragons and the duels now and then."; });
            button(r0, "Full battle", delegate { SnowManager.Preset("full"); status.Text = "Full battle: everything on."; });
            button(r0, "Show the tour", delegate { SnowManager.ShowTour(); });
            button(r0, "Save a problem report", delegate { SnowManager.SaveReport(); status.Text = "Saved snow-report.txt (the folder opens). Send it to Claude."; });
            heading("Smoothness");   // the same setting as Settings → Snow → Extras, here for quick changes
            FlowLayoutPanel rs = row(); List<Button> fpsButtons = new List<Button>();
            int[] fpsValues = { 20, 15, 10 }; string[] fpsNames = { "Smooth", "Balanced", "Light" }, fpsNotes = { "Smooth: 20 frames a second.", "Balanced: 15 frames a second, lighter on laptops.", "Light: 10 frames a second, the lightest." };
            Action markFps = delegate
            {
                Settings cur = SnowManager.Current; int now = cur != null ? cur.SnowFps : 15;
                for (int k = 0; k < fpsButtons.Count; k++) { bool on = fpsValues[k] == now; fpsButtons[k].Text = (on ? "● " : "") + fpsNames[k]; fpsButtons[k].BackColor = on ? Color.FromArgb(84, 66, 120) : Color.FromArgb(44, 36, 62); }
            };
            for (int k = 0; k < 3; k++)
            {
                int fps = fpsValues[k]; string note = fpsNotes[k];
                Button b = new Button(); b.AutoSize = true; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Color.FromArgb(90, 76, 120); b.ForeColor = ForeColor; b.Margin = new Padding(0, 0, 6, 6);
                b.Click += delegate { Settings cur = SnowManager.Current; if (cur == null) return; cur.SnowFps = fps; try { cur.Save(); } catch { } markFps(); status.Text = note; };
                rs.Controls.Add(b); fpsButtons.Add(b);
            }
            markFps();
            heading("Desktop");
            FlowLayoutPanel r1 = row();
            button(r1, "Show the desktop", delegate { SnowManager.ShowDesktop(); });
            button(r1, "Start a fight", delegate { status.Text = SnowManager.Command("fight"); });
            button(r1, "Stop the fight", delegate { status.Text = SnowManager.Command("stop"); });
            heading("Summon");
            FlowLayoutPanel r2 = row();
            button(r2, "The Yeti", delegate { status.Text = SnowManager.Command("yeti"); });
            button(r2, "The frost dragon", delegate { status.Text = SnowManager.Command("dragon"); });
            button(r2, "Dragon duel", delegate { status.Text = SnowManager.Command("duel"); });
            button(r2, "A boss", delegate { status.Text = SnowManager.Command("boss"); });
            button(r2, "Four-way brawl", delegate { status.Text = SnowManager.Command("brawl"); });
            button(r2, "Drop a power-up", delegate { status.Text = SnowManager.Command("powerup"); });
            button(r2, "Gingerbread men", delegate { status.Text = SnowManager.Command("ginger"); });
            button(r2, "A wave of snowmen", delegate { status.Text = SnowManager.Command("wave"); });
            button(r2, "A giant snowball", delegate { status.Text = SnowManager.Command("roll"); });
            heading("Snow cannons");
            Label hint = new Label(); hint.Text = "Pick something, then click on the snowbank to place it. Right-click or Esc when you're done."; hint.AutoSize = true; hint.MaximumSize = new Size(380, 0); hint.ForeColor = Color.FromArgb(170, 160, 190); col.Controls.Add(hint);
            FlowLayoutPanel r3 = row();
            string[][] items = { new[] { "Snowman", "snowman" }, new[] { "Penguin", "penguin" }, new[] { "Fort", "fort" }, new[] { "Snowmen's catapult", "catapult0" }, new[] { "Penguins' catapult", "catapult1" },
                                 new[] { "Igloo turret", "turret" }, new[] { "Snowball blaster", "blaster" }, new[] { "Snow mortar", "mortar" }, new[] { "Remove", "remove" } };
            foreach (string[] it in items) { string key = it[1], name = it[0]; button(r3, name, delegate { SnowManager.Setup(key); status.Text = "Placing: " + name.ToLowerInvariant() + ". Click on the snowbank."; }); }
            FlowLayoutPanel r4 = row();
            button(r4, "Done placing", delegate { SnowManager.Setup(""); status.Text = ""; });
            FlowLayoutPanel r5 = row();
            for (int a = 0; a < 3; a++) { int slot = a; button(r5, "Save army " + (a + 1), delegate { status.Text = SnowManager.Army(slot, true); }); }
            for (int a = 0; a < 3; a++) { int slot = a; button(r5, "Use army " + (a + 1), delegate { status.Text = SnowManager.Army(slot, false); }); }
            button(r4, "Clear the battlefield", delegate { SnowManager.Command("clear"); });
            button(r4, "Flatten the buildings", delegate { SnowManager.Command("flatten"); });
            Label tip = new Label(); tip.Text = "Click any cannon to take the controls: aim with the mouse, click or press Enter to fire, Esc to let go."; tip.AutoSize = true; tip.MaximumSize = new Size(380, 0); tip.ForeColor = Color.FromArgb(170, 160, 190); tip.Margin = new Padding(0, 6, 0, 0); col.Controls.Add(tip);
            status.AutoSize = true; status.ForeColor = Color.FromArgb(255, 226, 190); status.Margin = new Padding(0, 6, 0, 0); col.Controls.Add(status);
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea; Location = new Point(wa.Right - 420, wa.Top + 80);
            HandleCreated += delegate { SnowWindows.Ours.Add(Handle); };   // the panel doesn't count as a window that hides the desktop
            FormClosed += delegate { SnowWindows.Ours.Remove(Handle); SnowManager.Setup(""); };
        }
    }
}
