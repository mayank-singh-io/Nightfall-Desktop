// The armies build up the desktop (up to a third of the screen): the snowmen's hill and tower, the penguins' castle,
// and floating ice platforms with ladders in between. They keep growing over hours and days. Each side builds its own
// cannons, can capture or wreck the other side's, and you can take control of any cannon or catapult. Vehicles now
// push or plow small characters, and stop for (then scoop up) big snowmen, forts and cannons.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        // ---------------- the buildings, kept between sessions ("hill:0.53;tower:0.20;castle:0.40;plats:2.0")
        public string WorksState = "";
        public bool WorksChanged, IconHover;
        float hillP, towerP, castleP, platsP; double lastWorksSave; bool worksLoaded;
        float MaxBuild { get { return H / 3f; } }   // they may build up to a third of the screen

        void LoadWorks()
        {
            worksLoaded = true; hillP = towerP = castleP = platsP = 0;
            foreach (string part in (WorksState ?? "").Split(';'))
            {
                if (part.StartsWith("op:")) { LoadOutposts(part.Substring(3)); continue; }   // the outposts out on the desktop
                string[] kv = part.Split(':'); float v; if (kv.Length != 2 || !float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (float.IsNaN(v) || float.IsInfinity(v) || v < 0) continue; v = Math.Min(kv[0] == "plats" ? 4 : 1, v);   // damaged values are ignored
                if (kv[0] == "hill") hillP = v; else if (kv[0] == "tower") towerP = v; else if (kv[0] == "castle") castleP = v; else if (kv[0] == "plats") platsP = v;
            }
        }
        string SaveWorks()
        {
            Func<float, string> f = delegate (float v) { return v.ToString("0.0000", CultureInfo.InvariantCulture); };
            return "hill:" + f(hillP) + ";tower:" + f(towerP) + ";castle:" + f(castleP) + ";plats:" + f(platsP) + ";op:" + OutpostsState();
        }

        // the shapes, from the growth so far
        float HillX { get { return W * 0.075f; } }   // the bases out at the edges, leaving the middle free
        float HillTop { get { return Ground - MaxBuild * 0.42f * Math.Min(1, hillP); } }
        RectangleF TowerRect { get { float h = MaxBuild * 0.95f * Math.Min(1, towerP), w = Math.Max(40 * ui, W * 0.04f); return new RectangleF(HillX + W * 0.01f - w / 2, Ground - h, w, h); } }
        RectangleF CastleWall { get { float h = MaxBuild * 0.6f * Math.Min(1, castleP); return new RectangleF(W * 0.835f, Ground - h, W * 0.15f, h); } }
        RectangleF CastleTower(int i) { float h = MaxBuild * 0.95f * Math.Min(1, castleP), w = Math.Max(40 * ui, W * 0.035f); float x = i == 0 ? W * 0.835f - w * 0.5f : W - w - 2; return new RectangleF(x, Ground - h, w, h); }
        static readonly float[] PlatX = { 0.36f, 0.46f, 0.56f, 0.64f }, PlatLv = { 0.35f, 0.62f, 0.88f, 0.5f };
        RectangleF Plat(int i) { float w = W * 0.075f; return new RectangleF(W * PlatX[i] - w / 2, Ground - MaxBuild * PlatLv[i], w, 12 * ui); }
        int PlatCount { get { return Math.Min(4, (int)platsP); } }

        void StepWorks(double t, float dt)
        {
            if (!worksLoaded) LoadWorks();
            if (float.IsNaN(hillP + towerP + castleP + platsP)) { hillP = towerP = castleP = platsP = 0; }   // never let a bad number stick
            if (!SnowEnabled || !Castles) return;
            // (the buildings now grow only as builders deliver blocks: see StepBuilders)
            if (t - lastWorksSave > 60000) { lastWorksSave = t; WorksState = SaveWorks(); WorksChanged = true; }
        }
        public void FlattenWorks() { hillP = towerP = castleP = platsP = 0; outposts.Clear(); noRoom[0] = noRoom[1] = false; WorksState = SaveWorks(); WorksChanged = true; teamCannons.Clear(); }

        // spots high up where defenders stand and cannons go
        List<PointF> Spots(int team)
        {
            List<PointF> l = new List<PointF>(); if (DesktopCalm) return l;   // (no buildings on the desktop)
            if (team == 0) { if (towerP > 0.3f) { RectangleF r = TowerRect; l.Add(new PointF(r.X + r.Width / 2, r.Top)); } if (hillP > 0.3f) l.Add(new PointF(HillX - W * 0.04f, Ground - (Ground - HillTop) * 0.75f)); }
            else if (castleP > 0.3f) { RectangleF w = CastleWall; l.Add(new PointF(w.X + w.Width * 0.35f, w.Top)); l.Add(new PointF(w.X + w.Width * 0.65f, w.Top)); for (int i = 0; i < 2; i++) { RectangleF r = CastleTower(i); l.Add(new PointF(r.X + r.Width / 2, r.Top)); } }
            for (int i = 0; i < PlatCount; i++) { RectangleF p = Plat(i); if ((team == 0 && i < 2) || (team == 1 && i >= 2)) l.Add(new PointF(p.X + p.Width / 2, p.Top)); }
            foreach (Outpost o in outposts) if (o.Team == team && o.Plat >= 1) l.Insert(0, new PointF(o.X, o.Top));   // up on the outposts first: closest to the action
            return l;
        }

        // ---------------- climbing: some soldiers go up their buildings to fight from above
        class Perch { public float X, Y; public int Step; }   // Step 0 walking to the foot, 1 climbing, 2 up there
        readonly Dictionary<object, Perch> perches = new Dictionary<object, Perch>();
        readonly Dictionary<object, float> homes = new Dictionary<object, float>();
        void StepClimbers(double t, float dt)
        {
            foreach (object k in new List<object>(perches.Keys)) if (!soldiers.Contains((Soldier)k)) perches.Remove(k);
            foreach (object k in new List<object>(homes.Keys)) if (!soldiers.Contains((Soldier)k)) homes.Remove(k);   // forget soldiers who are gone
            if (battleOn)
                for (int team = 0; team < 2; team++)
                {
                    List<PointF> spots = Spots(team); int used = 0;
                    foreach (KeyValuePair<object, Perch> kv in perches) if (((Soldier)kv.Key).Team == team) used++;
                    if (used >= Math.Min(4, spots.Count)) continue;   // up to four climbers a side
                    foreach (Soldier s in soldiers)
                        if (s.Team == team && s.State == 0 && !s.OnBlock && s.Role == 0 && s != runner[team] && !perches.ContainsKey(s))   // medics, repairers and flag runners stay on the ground
                        {
                            PointF free = PointF.Empty; bool ok = false;
                            foreach (PointF p in spots) { bool taken = false; foreach (Perch q in perches.Values) if (Math.Abs(q.X - p.X) < 6 && Math.Abs(q.Y - p.Y) < 6) taken = true; if (!taken) { free = p; ok = true; break; } }
                            if (ok) { Perch pc = new Perch(); pc.X = free.X; pc.Y = free.Y; perches[s] = pc; }
                            break;
                        }
                }
            foreach (object k in new List<object>(perches.Keys))   // buildings grow or get flattened: follow the spot, or fall if it's gone
            {
                Soldier s = (Soldier)k; Perch p = perches[k]; PointF best = PointF.Empty; float bd = 70 * ui;
                foreach (PointF sp in Spots(s.Team)) { float d = Math.Abs(sp.X - p.X); if (d < bd) { bd = d; best = sp; } }
                if (bd >= 70 * ui) { perches.Remove(k); if (p.Step >= 1 && s.State == 0) { s.State = 2; s.VX = 0; s.VY = 0; } continue; }
                p.X = best.X; p.Y = best.Y; if (p.Step == 2 && s.State == 0) s.Y = p.Y;
            }
            foreach (KeyValuePair<object, Perch> kv in perches)
            {
                Soldier s = (Soldier)kv.Key; Perch p = kv.Value; if (s.State != 0) continue;
                if (p.Step == 0) { float d = p.X - s.X; s.X += Math.Sign(d) * Math.Min(Math.Abs(d), 40 * ui * dt); if (Math.Abs(d) < 2 * ui) p.Step = 1; }
                else if (p.Step == 1) { s.Y = Math.Max(p.Y, s.Y - 55 * ui * dt); if (s.Y <= p.Y + 0.5f) p.Step = 2; }   // up the steps or the ladder
            }
        }
        bool Perched(Soldier s) { Perch p; return perches.TryGetValue(s, out p) && p.Step >= 1; }
        float PerchY(Soldier s) { Perch p; return perches.TryGetValue(s, out p) && p.Step >= 1 ? (p.Step == 2 ? p.Y : s.Y) : BankTop(s.X); }

        // a soldier knocked about by a vehicle walks back to where it was
        void StepWalkHome(Soldier s, float dt)
        {
            float home; if (perches.ContainsKey(s) || !homes.TryGetValue(s, out home) || s.State != 0) return;
            float d = home - s.X; if (Math.Abs(d) < 3 * ui) { homes.Remove(s); return; }
            s.X += Math.Sign(d) * Math.Min(Math.Abs(d), (Math.Abs(d) > 100 * ui ? 75 : 30) * ui * dt * Spd(s));
        }

        // ---------------- cannons that belong to a side: built by them, captured, wrecked
        readonly List<Cannon> teamCannons = new List<Cannon>();
        double nextBuild0 = -1, nextBuild1 = -1;
        IEnumerable<Cannon> AllCannons() { foreach (Cannon c in cannonList) yield return c; foreach (Cannon c in teamCannons) yield return c; }
        float CBase(Cannon c) { return c.Y >= 0 ? c.Y : BankTop(c.X); }
        int NearestTeam(float x)
        {
            Soldier best = null; float bd = 1e9f;
            foreach (Soldier s in soldiers) if (s.Team <= 1 && Math.Abs(s.X - x) < bd) { bd = Math.Abs(s.X - x); best = s; }
            return best != null ? best.Team : (x < W / 2 ? 0 : 1);   // your cannons join the side nearest to them
        }
        void StepTeamCannons(double t, float dt)
        {
            foreach (Cannon c in cannonList) if (c.Team < 0) c.Team = NearestTeam(c.X);
            for (int team = 0; team < 2 && battleOn && !NightCamp; team++)   // during fights, every so often a side builds another cannon, up on its buildings if it can
            {
                double next = team == 0 ? nextBuild0 : nextBuild1;
                if (next < 0) { next = t + 20000 + rng.NextDouble() * 20000; if (team == 0) nextBuild0 = next; else nextBuild1 = next; }
                int mine = 0; foreach (Cannon c in teamCannons) if (c.Team == team) mine++;
                if (t < next || mine >= MaxCannons) continue;
                if (team == 0) nextBuild0 = t + 45000 + rng.NextDouble() * 45000; else nextBuild1 = t + 45000 + rng.NextDouble() * 45000;
                PointF spot = PointF.Empty; bool high = false;
                foreach (PointF p in Spots(team)) { bool taken = false; foreach (Cannon c in teamCannons) if (Math.Abs(c.X - p.X) < 30 * ui && Math.Abs(CBase(c) - p.Y) < 20 * ui) taken = true; if (!taken) { spot = p; high = true; break; } }
                if (!high) continue;   // cannons only go up on towers, castles and outposts, never on the snowbank
                string[] types = { "turret", "blaster", "mortar" };
                Cannon nc = new Cannon(); nc.X = spot.X; nc.Y = high ? spot.Y : -1; nc.Type = types[rng.Next(3)]; nc.Team = team; nc.Build = 0; nc.Parts = 0; nc.Angle = team == 0 ? -20 : -160; teamCannons.Add(nc);   // the crew brings its parts
            }
            foreach (Cannon c in teamCannons)   // cannons up on buildings follow them, or drop to the snowbank
                {
                    if (c.Y < 0) continue; PointF best = PointF.Empty; float bd = 70 * ui;
                    foreach (PointF sp in Spots(c.Team >= 0 ? c.Team : 0)) { float d = Math.Abs(sp.X - c.X) + Math.Abs(sp.Y - c.Y) * 0.2f; if (d < bd) { bd = d; best = sp; } }
                    if (bd >= 70 * ui) { Burst(c.X, c.Y, 8 * ui, 0); c.Y = -1; } else { c.X = best.X; c.Y = best.Y; }
                }
            foreach (Cannon c in AllCannons())
            {
                if (c.Build < 1)   // going up: a nearby friend busy working on it
                {
                    // (the crew builds it: see CrewWork)
                    foreach (Soldier s in soldiers) if (s.Team == c.Team && Math.Abs(s.X - c.X) < 120 * ui && s.State == 0) { if (rng.NextDouble() < dt * 2) s.ThrowShow = t + 250; break; }
                    if (rng.NextDouble() < dt * 6) Burst(c.X, CBase(c) - 10 * ui, 3 * ui, 0);
                }
                // capture: enemies right beside it and no friends nearby for three seconds
                bool foe = false, friend = false;
                foreach (Soldier s in soldiers)
                {
                    if (s.State != 0 || s.Team > 1) continue; float dx = Math.Abs(s.X - c.X), dy = Math.Abs(PerchY(s) - CBase(c));
                    if (dy > 50 * ui) continue;
                    if (s.Team != c.Team && dx < 40 * ui) foe = true; if (s.Team == c.Team && dx < 80 * ui) friend = true;
                }
                c.Capture = foe && !friend ? c.Capture + dt : Math.Max(0, c.Capture - dt);
                if (c.Capture > 3) { c.Team = 1 - c.Team; c.Capture = 0; banner = c.Team == 0 ? "The red team captured a cannon!" : "The blue team captured a cannon!"; bannerUntil = t + 2500; }
            }
        }
        void CannonDamaged(Cannon c, int dmg)
        {
            c.Hp -= dmg; Burst(c.X, CBase(c) - 12 * ui, 6 * ui, 0);
            if (c.Hp > 0) return;
            Burst(c.X, CBase(c) - 14 * ui, 14 * ui, 0); Burst(c.X, CBase(c) - 6 * ui, 10 * ui, 0);   // wrecked
            if (teamCannons.Contains(c)) teamCannons.Remove(c);
            else { int i = cannonList.IndexOf(c); if (i >= 0 && i < CannonFracs.Count) { CannonFracs.RemoveAt(i); CannonTypes.RemoveAt(i); CannonsChanged = true; SyncCannons(); } }
            if (controlled == c) controlled = null;
        }
        void CatDamaged(GroundCat c, int dmg)
        {
            c.Hp -= dmg; Burst(c.X, BankTop(c.X) - 14 * ui, 6 * ui, 0);
            if (c.Hp <= 0) { Burst(c.X, BankTop(c.X) - 14 * ui, 14 * ui, 0); groundCats.Remove(c); if (controlled == c) controlled = null; }
        }
        // anything can be aimed at: soldiers, cannons, catapults
        bool FunPoint(object target, out PointF p)
        {
            if (SoldierPoint(target, out p)) return true;
            Cannon c = target as Cannon; if (c != null && (cannonList.Contains(c) || teamCannons.Contains(c))) { p = new PointF(c.X, CBase(c) - 14 * ui); return true; }
            GroundCat gc = target as GroundCat; if (gc != null && groundCats.Contains(gc)) { p = new PointF(gc.X, BankTop(gc.X) - 16 * ui); return true; }
            Boss bo = target as Boss; if (bo != null && bo == boss) { p = BossPoint(); return true; }
            p = PointF.Empty; return false;
        }
        // sometimes a soldier goes for an enemy cannon or catapult instead of an enemy soldier
        object EnemyMachine(Soldier s)
        {
            List<object> l = new List<object>();
            foreach (Cannon c in AllCannons()) if (c.Team >= 0 && c.Team != s.Team && Math.Abs(c.X - s.X) < 500 * ui) l.Add(c);
            foreach (GroundCat gc in groundCats) if (gc.Team != s.Team && Math.Abs(gc.X - s.X) < 500 * ui) l.Add(gc);
            return l.Count > 0 && rng.NextDouble() < 0.3 ? l[rng.Next(l.Count)] : null;
        }

        // ---------------- you at the controls of a cannon or catapult
        object controlled; double controlCool, controlUsed;
        public bool Controlling { get { return controlled != null; } }
        public void LetGo()
        {
            if (controlled != null) { controlled = null; controlUsed = 0; banner = ""; }
            if (yetiHolding != null) { Soldier e = (Soldier)yetiHolding; yetiHolding = null; if (yeti != null) { PointF f = YetiFeet(); e.X = f.X; e.Y = f.Y - 60 * ui; } e.State = 2; e.VX = 0; e.VY = 0; soldiers.Add(e); }
        }
        void StepControl(double t, float mx, float my, bool click)
        {
            if (controlled == null) return;
            if (SnowKeys.Pressed[0x0D]) { SnowKeys.Pressed[0x0D] = false; click = true; }   // Enter shoots, for everything you control, toward the pointer
            if (controlled is Soldier || controlled is YetiState || controlled is Drake || controlled is Duelist) { StepControl2(t, mx, my, click); return; }   // (the golem and the queen go this way too)
            Cannon c = controlled as Cannon; GroundCat gc = controlled as GroundCat;
            if ((c != null && !cannonList.Contains(c) && !teamCannons.Contains(c)) || (gc != null && !groundCats.Contains(gc))) { controlled = null; return; }
            HoverGrab = true;
            if (controlUsed <= 0) controlUsed = t;
            if (t - controlUsed > 20000) { controlled = null; controlUsed = 0; banner = "Let go of the controls"; bannerUntil = t + 1500; return; }   // forgotten: let go by itself
            if (c != null) { PointF piv = CannonPivot(c); c.Angle = (float)(Math.Atan2(my - piv.Y, mx - piv.X) * 180 / Math.PI); if (c.Type == "mortar") c.Angle = mx < c.X ? -120 : -60; }
            if (!click || t < controlCool) return;
            controlUsed = t;
            string type = c != null ? c.Type : "catapult";
            controlCool = t + (type == "blaster" ? 160 : type == "mortar" ? 1600 : type == "catapult" ? 1800 : 450);
            PointF from = c != null ? CannonMuzzle(c) : new PointF(gc.X, BankTop(gc.X) - 120 * (30 * Unit / 95f));
            if (gc != null) gc.FireStart = t; if (c != null) c.Recoil = 1;
            float dist = (float)Math.Sqrt((mx - from.X) * (mx - from.X) + (my - from.Y) * (my - from.Y));
            Ball b = new Ball(); b.Kind = 7; b.Small = true; b.X = from.X; b.Y = from.Y; b.TX = mx; b.TY = my; b.Source = controlled;
            b.Style = type == "mortar" ? 1 : type == "turret" ? 2 : type == "blaster" ? 3 : 0;
            b.T = type == "mortar" ? 1.2f : type == "catapult" ? 1.0f : Math.Max(0.15f, dist / (800 * ui)); b.R = (type == "mortar" || type == "catapult" ? 4.5f : 2.8f) * ui;
            float g = 520 * ui; b.VX = (mx - from.X) / b.T; b.VY = (my - from.Y - 0.5f * g * b.T * b.T) / b.T; balls.Add(b);
            if (type == "blaster")   // the blaster's spread: four more pellets fanned around the aim
                for (int k = -2; k <= 2; k++)
                {
                    if (k == 0) continue; double a = k * 7 * Math.PI / 180; float dx = mx - from.X, dy = my - from.Y;
                    Ball p = new Ball(); p.Kind = 7; p.Small = true; p.Style = 3; p.Source = controlled; p.X = from.X; p.Y = from.Y; p.T = b.T; p.R = b.R;
                    p.TX = from.X + (float)(dx * Math.Cos(a) - dy * Math.Sin(a)); p.TY = from.Y + (float)(dx * Math.Sin(a) + dy * Math.Cos(a));
                    p.VX = (p.TX - from.X) / p.T; p.VY = (p.TY - from.Y - 0.5f * g * p.T * p.T) / p.T; balls.Add(p);
                }
            Snd(type == "mortar" ? "b-mortar" : type == "catapult" ? "b-thunk" : "b-boom");
        }
        // your shot lands where you clicked: everything of the other side close by is hit
        bool AimedLanded(Ball b)
        {
            if (b.Age < b.T) return false;
            if (b.Source is Boss) return BossShotLanded(b);
            Soldier thrower = b.Source as Soldier;
            if (thrower != null)   // a snowball you threw as a snowman or penguin
            {
                Burst(b.TX, b.TY, 5 * ui, 0);
                if (boss != null && Math.Abs(boss.X - b.TX) < BossH * 0.4f && b.TY > boss.Y - BossH && b.TY < boss.Y + 10 * ui) BossHit(b.Style == 4 ? 3 : 1);
                if (b.Style == 4) foreach (Soldier e in soldiers) if (e.Team != thrower.Team && e.State != 2 && Math.Abs(e.X - b.TX) < 55 * ui) { e.State = 2; e.OnBlock = false; e.VX = Math.Sign(e.X - b.TX + 0.1f) * 220 * ui; e.VY = -260 * ui; e.Hp--; }
                foreach (Soldier e in soldiers.ToArray()) if (e.Team != thrower.Team && Math.Abs(e.X - b.TX) < 22 * ui && Math.Abs(e.Y - SoldierH * 0.5f - b.TY) < SoldierH * 0.7f) { e.Hp--; e.Wobble = 1; if (e.Hp <= 0) { Burst(e.X, e.Y - SoldierH / 2, 9 * ui, 0); soldiers.Remove(e); } }
                return true;
            }
            Cannon sc = b.Source as Cannon; GroundCat sg = b.Source as GroundCat;
            int myTeam = sc != null ? sc.Team : sg != null ? sg.Team : -1;
            string type = sc != null ? sc.Type : "catapult";
            float radius = (type == "mortar" ? 50 : type == "catapult" ? 44 : type == "blaster" ? 18 : 26) * ui; int dmg = type == "mortar" || type == "catapult" ? 2 : 1;
            Burst(b.TX, b.TY, radius * 0.3f, 0); Burst(b.TX, b.TY, radius * 0.22f, 0);
            if (type == "mortar") FireSplash(b.TX, b.TY, myTeam, nowT);   // the burning snowball's splash
            if (boss != null && Math.Abs(boss.X - b.TX) < BossH * 0.4f + radius && b.TY > boss.Y - BossH && b.TY < boss.Y + radius) BossHit(dmg + 1);
            if (type == "turret") FreezeAround(b.TX, b.TY, radius, myTeam);   // the icicles freeze
            foreach (Soldier s in soldiers.ToArray()) { PointF c = SoldierCenter(s); if (s.Team != myTeam && Math.Abs(c.X - b.TX) < radius && Math.Abs(c.Y - b.TY) < radius * 1.4f) { s.Hp -= dmg; s.Wobble = 1; if (s.Hp <= 0) { Burst(c.X, c.Y, 9 * ui, 0); soldiers.Remove(s); } } }
            foreach (Marcher m in marchers.ToArray()) if (Math.Abs(m.X - b.TX) < radius && Math.Abs(BankTop(m.X) - 20 * ui - b.TY) < radius * 1.6f) { m.Hp -= dmg; if (m.Hp <= 0) { marchers.Remove(m); if (m.HasGift) gifts++; Burst(m.X, BankTop(m.X) - 14 * ui, 8 * ui, 0); } }
            foreach (GingerMan gm in gingers.ToArray()) { PointF f = GingerFeet(gm); if (Math.Abs(f.X - b.TX) < radius && Math.Abs(f.Y - 20 * ui - b.TY) < radius * 1.6f) { gm.Hp -= dmg; gm.Wobble = 1; if (gm.Hp <= 0) Crumble(gm); } }
            foreach (Cannon c in new List<Cannon>(AllCannons())) if (c != sc && c.Team != myTeam && Math.Abs(c.X - b.TX) < radius && Math.Abs(CBase(c) - 12 * ui - b.TY) < radius * 1.5f) CannonDamaged(c, dmg);
            foreach (GroundCat c in groundCats.ToArray()) if (c != sg && c.Team != myTeam && Math.Abs(c.X - b.TX) < radius && Math.Abs(BankTop(c.X) - 14 * ui - b.TY) < radius * 1.5f) CatDamaged(c, dmg);
            if (yeti != null && yeti.State == 2) { PointF f = YetiFeet(); if (Math.Abs(f.X - b.TX) < 60 * BigYetiScale + radius && b.TY > f.Y - 220 * BigYetiScale && b.TY < f.Y + radius) { yeti.Hits += dmg; yeti.Flinch = 1; } }
            return true;
        }

        // ---------------- vehicles and what's in their way
        double vStopUntil = -1; bool vWaiting; readonly HashSet<object> waitedFor = new HashSet<object>(); readonly Dictionary<object, int> vMode = new Dictionary<object, int>();   // 0 push, 1 plow
        readonly Dictionary<object, double> buried = new Dictionary<object, double>();
        public bool VehicleWaiting { get { return vWaiting; } }
        bool VehicleMayMove(double t) { if (t < vStopUntil) return false; vWaiting = false; return true; }
        void VehicleObstacles(double t, float bladeX)
        {
            if (!vActive) { vMode.Clear(); waitedFor.Clear(); return; }
            float behind = bladeX + (520 - BladeX[vType]) * VScale + 24 * ui;
            // small characters: pushed ahead of the blade (and tumbled off the edge), or plowed into the pile
            foreach (Soldier s in soldiers.ToArray())
            {
                if (s.State == 2 || s.OnBlock || Perched(s) || buried.ContainsKey(s) || s.X > bladeX + 6 * ui || s.X < bladeX - 8 * ui) continue;
                int mode; if (!vMode.TryGetValue(s, out mode)) { mode = rng.Next(2); vMode[s] = mode; if (!homes.ContainsKey(s)) homes[s] = s.X; }
                if (mode == 1) { buried[s] = t + 2200; pushed += 6 * ui; continue; }
                s.X = bladeX - 6 * ui;
                if (s.X < 12 * ui) { s.X = 14 * ui; s.State = 2; s.VX = 90 * ui; s.VY = -340 * ui; }   // off the edge: a tumble, then it walks back
            }
            foreach (Marcher m in marchers) if (m.X <= bladeX + 6 * ui && m.X > bladeX - 8 * ui) m.X = bladeX - 6 * ui;
            // big things: the vehicle stops, beacons flashing, then scoops them up and sets them down behind
            object big = null; float bigX = 0;
            foreach (Built b in built) if (b.H == IntPtr.Zero && b.X > bladeX - 4 * ui && b.X < bladeX + b.R[0]) { big = b; bigX = b.X; }
            foreach (GroundFort f in groundForts) if (f.X > bladeX - 4 * ui && f.X < bladeX + 20 * ui) { big = f; bigX = f.X; }
            foreach (GroundCat c in groundCats) if (c.X > bladeX - 4 * ui && c.X < bladeX + 30 * ui) { big = c; bigX = c.X; }
            foreach (Cannon c in AllCannons()) if (c.Y < 0 && c.X > bladeX - 4 * ui && c.X < bladeX + 30 * ui) { big = c; bigX = c.X; }
            if (big == null) return;
            if (!waitedFor.Contains(big)) { waitedFor.Add(big); vWaiting = true; vStopUntil = t + 1800; return; }   // stop, beacons flashing
            if (t < vStopUntil) return;
            float nx = Math.Min(W - 20 * ui, behind + 10 * ui); Burst(bigX, BankTop(bigX) - 20 * ui, 10 * ui, 0); Burst(nx, BankTop(nx) - 20 * ui, 10 * ui, 0);
            if (big is Built) ((Built)big).X = nx; else if (big is GroundFort) ((GroundFort)big).X = nx; else if (big is GroundCat) ((GroundCat)big).X = nx;
            else { Cannon c = (Cannon)big; c.X = nx; int i = cannonList.IndexOf(c); if (i >= 0 && i < CannonFracs.Count) { CannonFracs[i] = nx / W; CannonsChanged = true; } }
            vWaiting = false; vStopUntil = t + 300;
        }
        void StepBuried(double t)
        {
            foreach (object k in new List<object>(buried.Keys))
                if (t > buried[k]) { buried.Remove(k); Soldier s = k as Soldier; if (s != null && soldiers.Contains(s)) { Burst(s.X, s.Y - 14 * ui, 9 * ui, 0); s.Wobble = 1; } }   // pops out and shakes off the snow
        }
        bool IsBuried(Soldier s) { return buried.ContainsKey(s); }

        // ---------------- drawing the buildings (see-through near the pointer when it's over a desktop icon)
        void DrawWorks(Graphics g, double t)
        {
            if (!IsPrimary || DesktopCalm || (hillP <= 0 && castleP <= 0 && platsP < 1 && outposts.Count == 0)) return;
            float u = Unit;
            Func<float, float, int> alphaAt = delegate (float x, float y) { return IconHover && lastMx >= 0 && Math.Abs(lastMx - x) < 220 * ui && Math.Abs(lastMouseY - y) < 220 * ui ? 80 : 255; };
            Action<RectangleF> wall = delegate (RectangleF r)
            {
                if (r.Height < 1 || Covered(r.X + r.Width / 2, r.Bottom - 4 * ui, wins.Count)) return;
                int a = alphaAt(r.X + r.Width / 2, r.Y + r.Height / 2);
                using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(0, r.Top - 1), new PointF(0, r.Bottom + 1), Th(a, 0), Th(a, 1))) g.FillRectangle(lb, r);
                using (Pen seam = new Pen(Th(a * 200 / 255, 2), Math.Max(1f, 0.45f * u)))
                {
                    float bh = 5 * u; int row = 0;
                    for (float yy = r.Bottom - bh; yy > r.Top + 0.5f; yy -= bh, row++) { g.DrawLine(seam, r.Left, yy, r.Right, yy); for (float xx = r.Left + (row % 2 == 0 ? 4.5f : 9) * u; xx < r.Right - 1; xx += 9 * u) g.DrawLine(seam, xx, yy, xx, Math.Min(r.Bottom, yy + bh)); }
                }
                using (SolidBrush cap = new SolidBrush(Th(a, 3))) g.FillRectangle(cap, r.Left - 1 * u, r.Top - 1.2f * u, r.Width + 2 * u, 2 * u);
            };
            Action<RectangleF, int> battlements = delegate (RectangleF r, int n) { if (r.Height < 6 * u) return; float w = r.Width / (2 * n - 1); for (int k = 0; k < n; k++) wall(new RectangleF(r.X + k * 2 * w, r.Top - 4 * u, w, 4 * u)); };
            Action<float, float, Color> flag = delegate (float x, float top, Color c)
            {
                int a = alphaAt(x, top);
                using (Pen pole = new Pen(Color.FromArgb(a, 120, 100, 80), Math.Max(1f, 0.7f * u))) g.DrawLine(pole, x, top, x, top - 16 * u);
                float wv = (float)Math.Sin(t / 220 + x) * 2 * u;
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(a, c))) g.FillPolygon(fb, new PointF[] { new PointF(x, top - 16 * u), new PointF(x + 6 * u, top - 14 * u + wv * 0.5f), new PointF(x + 11 * u, top - 13 * u + wv), new PointF(x + 6 * u, top - 11 * u + wv * 0.5f), new PointF(x, top - 10 * u) });
            };
            // the snowmen's hill with steps, and their tower
            if (hillP > 0 && !Covered(HillX, Ground - 6 * ui, wins.Count))
            {
                float top = HillTop, half = W * 0.075f; int a = alphaAt(HillX, top);
                PointF[] hill = { new PointF(HillX - half, Ground + 2), new PointF(HillX - half * 0.45f, top + (Ground - top) * 0.15f), new PointF(HillX, top), new PointF(HillX + half * 0.5f, top + (Ground - top) * 0.3f), new PointF(HillX + half, Ground + 2) };
                using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(0, top - 1), new PointF(0, Ground + 3), Th(a, 0), Th(a, 1))) g.FillClosedCurve(lb, hill, FillMode.Winding, 0.35f);
                using (SolidBrush step = new SolidBrush(Color.FromArgb(a * 200 / 255, 204, 212, 234)))
                    for (int k = 0; k < 9; k++) { float kx = HillX - half * 0.8f + k * half * 0.09f, ky = Ground - (Ground - top) * (k + 1) / 11f; g.FillRectangle(step, kx, ky, 7 * u, 1.6f * u); }
            }
            if (towerP > 0) { RectangleF r = TowerRect; wall(r); battlements(r, 3); if (towerP > 0.3f && !Covered(r.X + r.Width / 2, r.Bottom - 4 * ui, wins.Count)) { using (SolidBrush d = new SolidBrush(Color.FromArgb(alphaAt(r.X, r.Y), 40, 36, 60))) { g.FillRectangle(d, r.X + r.Width / 2 - 2 * u, r.Y + r.Height * 0.35f, 4 * u, 8 * u); g.FillPie(d, r.X + r.Width / 2 - 6 * u, r.Bottom - 12 * u, 12 * u, 24 * u, 180, 180); } flag(r.X + r.Width / 2, r.Top - 4 * u, Color.FromArgb(220, 70, 80)); } }
            // the penguins' castle
            if (castleP > 0)
            {
                RectangleF w = CastleWall; wall(w); battlements(w, 7);
                for (int i = 0; i < 2; i++) { RectangleF r = CastleTower(i); wall(r); battlements(r, 3); if (castleP > 0.3f && !Covered(r.X + r.Width / 2, r.Bottom - 4 * ui, wins.Count)) flag(r.X + r.Width / 2, r.Top - 4 * u, Color.FromArgb(90, 150, 230)); }
                if (castleP > 0.35f && !Covered(w.X + w.Width / 2, w.Bottom - 4 * ui, wins.Count)) using (SolidBrush d = new SolidBrush(Color.FromArgb(alphaAt(w.X + w.Width / 2, w.Bottom), 40, 36, 60))) g.FillPie(d, w.X + w.Width / 2 - 14 * u, w.Bottom - 24 * u, 28 * u, 48 * u, 180, 180);
            }
            // floating ice platforms, each with a ladder down
            for (int i = 0; i < PlatCount; i++)
            {
                RectangleF p = Plat(i); if (Covered(p.X + p.Width / 2, p.Y + 4 * ui, wins.Count)) continue;
                int a = alphaAt(p.X + p.Width / 2, p.Y);
                float below = i == 1 ? Plat(0).Top : i == 2 ? Plat(1).Top : Ground;
                float lx = i == 1 ? p.Left + 8 * u : i == 2 ? p.Left + 8 * u : p.Right - 16 * u;
                using (Pen rail = new Pen(Color.FromArgb(a, 150, 108, 70), Math.Max(1.5f, 1.2f * u)))
                { g.DrawLine(rail, lx, p.Bottom, lx, below); g.DrawLine(rail, lx + 7 * u, p.Bottom, lx + 7 * u, below); for (float yy = p.Bottom + 5 * u; yy < below; yy += 6 * u) g.DrawLine(rail, lx, yy, lx + 7 * u, yy); }
                using (SolidBrush ice = new SolidBrush(Th(a * 235 / 255, 4))) using (SolidBrush top = new SolidBrush(Th(a, 3)))
                { g.FillRectangle(ice, p); g.FillRectangle(top, p.X + 2 * u, p.Y - 1 * u, p.Width - 4 * u, 2.5f * u);
                  for (int k = 0; k < 4; k++) { float ix = p.X + 6 * u + k * (p.Width - 12 * u) / 3; g.FillPolygon(ice, new PointF[] { new PointF(ix - 2 * u, p.Bottom), new PointF(ix + 2 * u, p.Bottom), new PointF(ix, p.Bottom + (4 + (k % 2) * 3) * u) }); } }
            }
            DrawOutposts(g, t);
        }

        // a flashing health bar over damaged machines, and a hint while you're at the controls
        void DrawMachinesInfo(Graphics g, double t)
        {
            foreach (Cannon c in AllCannons())
            {
                if (c.Build < 1)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 255, 226, 190))) g.FillRectangle(b, c.X - 15 * ui, CBase(c) - 44 * ui, 30 * ui * c.Build, 3 * ui);
                if (c.Team >= 0 && c.Build >= 1)
                    using (SolidBrush b = new SolidBrush(c.Team == 0 ? Color.FromArgb(200, 220, 70, 80) : Color.FromArgb(200, 90, 150, 230))) g.FillEllipse(b, c.X - 3 * ui, CBase(c) - 40 * ui, 6 * ui, 6 * ui);   // whose side it's on
            }
            if (controlled != null && lastMx >= 0)
            {
                using (Pen p = new Pen(Color.FromArgb(230, 255, 226, 190), 1.6f * ui)) { float x = lastMx, y = lastMouseY, r = 12 * ui; g.DrawEllipse(p, x - r, y - r, r * 2, r * 2); g.DrawLine(p, x - r * 1.6f, y, x + r * 1.6f, y); g.DrawLine(p, x, y - r * 1.6f, x, y + r * 1.6f); }
                if (controlled is Cannon || controlled is GroundCat)   // (characters and dragons show their own hint)
                    using (Font f = new Font("Segoe UI Semibold", 13 * ui, FontStyle.Regular, GraphicsUnit.Pixel)) using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 255, 236, 210)))
                        g.DrawString("Click or Enter to fire · Esc or right-click to let go", f, b, W / 2f - 150 * ui, Ground - 170 * ui);
            }
        }
    }
}
