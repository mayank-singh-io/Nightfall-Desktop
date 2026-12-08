#pragma warning disable 0649, 0414, 0169   // (data slots of retired battle features, never filled in anymore)
// The battle features retired from the desktop (outposts, catapult crews, flags, medics, night battles, power-ups,
// rides, heroes, the old boss, turret crews and battle limits, the soldiers' animations) used to live in five files.
// Those files are gone; what remains here is what the rest still needs: the live parts (the keyboard release when you
// switch apps, cannon sizing and placement, the settings they hold) and small stand-ins that do nothing.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    // which window has the keyboard: when you switch to another app, the controls let go (so your typing isn't caught)
    static class FgCheck
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        public static IntPtr Now() { try { return GetForegroundWindow(); } catch { return IntPtr.Zero; } }
        public static bool DesktopLike(IntPtr h)
        {
            if (h == IntPtr.Zero || SnowWindows.Ours.Contains(h)) return true;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(64); try { GetClassName(h, sb, 64); } catch { return true; }
            string c = sb.ToString(); return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "NotifyIconOverflowWindow" || c == "Shell_SecondaryTrayWnd";
        }
    }

    partial class SnowWorld
    {
        // ---------------- settings that are still read and written (so your settings file keeps its values)
        public bool PowerUps = true, Rides = true, Heroes = true, Bosses = true, CaptureFlag = true, Medics = true;
        public int MaxCannons = 2, MaxCatapults = 1, SoldiersPerSide = 4;
        public int[] HeroXP = new int[2]; public bool HeroXPChanged; public int BattlesSinceBoss;

        // ---------------- cannon sizing and placement (live: your snow cannons use these)
        float MachineScale { get { return TinyScale * 0.65f; } }
        float MachHalf { get { return 46 * ui * (MachineScale / (0.38f * ui)); } }
        bool BankBusy(float x, float half, object except)
        {
            float gap = 10 * ui;
            foreach (GroundFort f in groundForts) if (f != except && Math.Abs(f.X - x) < half + MachHalf * 0.9f + gap) return true;
            foreach (GroundCat c in groundCats) if (c != except && Math.Abs(c.X - x) < half + MachHalf * 1.5f + gap) return true;
            foreach (Cannon c in AllCannons()) if (c != except && c.Y < 0 && Math.Abs(c.X - x) < half + MachHalf + gap) return true;
            foreach (Ride r in rides) if (r != except && Math.Abs(r.X - x) < half + RideW(r) / 2 + gap) return true;
            foreach (Built b in built) if (b != except && b.H == IntPtr.Zero && b.R.Count > 0 && Math.Abs(b.X - x) < half + b.R[0] + gap) return true;
            foreach (Outpost o in outposts) if (Math.Abs(o.X - x) < half + o.Wd * 0.5f + gap) return true;
            if (hillP > 0.05f && Math.Abs(x - HillX) < W * 0.08f + half) return true;
            if (castleP > 0.05f && x + half > W * 0.81f) return true;
            return false;
        }
        float FreeX(float pref, float half, object except)   // the nearest free spot to where it would like to be
        {
            for (int step = 0; step < 90; step++)
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    if (step == 0 && sgn == 1) continue;
                    float x = pref + sgn * step * 14 * ui;
                    if (x < half + 8 * ui || x > W - half - 8 * ui) continue;
                    if (!BankBusy(x, half, except)) return x;
                }
            return pref;
        }

        // ---------------- fences: a glitch in one feature is written down and skipped, never stopping the snow itself
        void G(Action a) { try { a(); } catch (Exception e) { SnowLog.Write(e); } }
        void GD(Graphics g, Action a) { GraphicsState st = g.Save(); try { a(); } catch (Exception e) { SnowLog.Write(e); } finally { g.Restore(st); } }   // and whatever drawing state it left is put back
        // ---------------- the shapes the remaining code still mentions
        class Outpost { public float X, Top, Wd, Ladder, Plat, Fort; public int Team; }
        class Ride { public int Kind; public float X, VX; public int Dir = 1, Team; public Soldier Rider; public double NextShot; }
        public class Boss { public int Kind; public float X, Y, Flinch; public int Hp, MaxHp, Dir = 1, Attack; public double NextAttack, Born; public bool Leaving; }
        Boss boss; double bossAt = -1;
        readonly List<Outpost> outposts = new List<Outpost>();
        readonly List<Ride> rides = new List<Ride>();
        readonly bool[] noRoom = new bool[2];
        readonly Soldier[] runner = new Soldier[2];

        // ---------------- stand-ins for the retired features (they do nothing)
        float BossH { get { return SoldierH * 3.3f; } }
        PointF BossPoint() { return PointF.Empty; }
        void BossHit(int dmg) { }
        bool BossShotLanded(Ball b) { return false; }
        public void StartBoss(double t) { }
        void StepBoss(double t, float dt) { }
        void DrawBoss(Graphics g, double t) { }
        public int HeroLevel(int team) { return 1; }
        void EnsureHeroes() { }
        void ResetHeroes() { }
        float Spd(Soldier s) { return 1f; }
        bool Riding(Soldier s) { return false; }
        bool StepRide(Soldier s, double t, float dt, bool left, bool right, bool click, float mx, float my) { return false; }
        void StepRidesPlaced() { }
        void DrawRides(Graphics g, double t) { }
        void PowerShot(Soldier s, object target, double t) { }
        void StepPowerUps(double t, float dt) { }
        public void DropPowerUp(double t) { }
        void DrawPowerUps(Graphics g, double t) { }
        public void ResetFlags() { }
        void StepFlags(double t, float dt) { }
        void DrawFlags(Graphics g, double t) { }
        bool StepRunner(Soldier s, double t, float dt) { return false; }
        void AssignRoles() { }
        bool StepRole(Soldier s, double t, float dt) { return false; }
        void DrawRoles(Graphics g, double t) { }
        void DrawTorches(Graphics g, double t) { }
        void DrawNightDim(Graphics g) { }
        void ShotGlow(Graphics g, Ball b) { }
        void OnBattleEnd(double t) { }
        bool OutpostWork(int team) { return false; }
        bool BuildingScaffold(int team) { return false; }
        void AdvanceOutpost(int team) { }
        PointF OutpostTop(Outpost o) { return PointF.Empty; }
        Outpost NextOutpost(int team) { return null; }
        float RideW(Ride r) { return SoldierH * (r.Kind == 0 ? 1.7f : 2.1f); }
        string OutpostsState() { return ""; }
        void LoadOutposts(string s) { }
        void HurtOutposts(float x, float y, float r) { }
        void DrawOutposts(Graphics g, double t) { }
        void DrawPlank(Graphics g, float x, float y) { }
        void StepCatapultBuilds(double t, float dt) { }
        void DrawCatScaffold(Graphics g, float x, float y) { }
        void StepParts(float dt) { }
        void DrawWorkshops(Graphics g) { }
        void DrawCrew(Graphics g) { }
        List<Rectangle> Platforms() { return Blocks(); }
        void AnimPose(Soldier s, double t, out float dy, out float ang) { dy = 0; ang = 0; }
        void StepMelts(float dt) { }
        void DrawMelts(Graphics g, double t) { }
    }
}
