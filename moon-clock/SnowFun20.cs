// Controlling the duel fighters. Left-click one during a duel to take over; its rival fights you at full strength.
//   golem / queen: A/D move, Enter (or click) basic attack, 1–4 special moves, Q atmosphere move (once per duel),
//                  W blink (the queen only)
//   dragon / wyrm: they follow the pointer; Enter (or click) breathe, 1–4 special moves, Q atmosphere move
//   Tab switches to the rival, Esc lets go; a small move bar shows the keys and cooldowns.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        // slots: 0 Enter, 1–4 the number keys, 5 Q, 6 W (the queen's blink)
        static readonly double[] SlotCool = { 900, 4000, 6000, 7000, 6000, 0, 3000, 25000, 50000, 8000 };
        static readonly int[] GolemMoves = { 2, 1, 7, 8, 3, 13, 0 }, QueenMoves = { 4, 5, 10, 12, 11, 16, 6 };
        static readonly string[] GolemNames = { "Boulder", "Slam", "Eruption", "Meteors", "Charge", "Ash storm", "", "Ultimate", "Domain", "Combo" };
        static readonly string[] QueenNames = { "Shards", "Rune circle", "Ravens", "Skull beam", "Prison", "Frozen time", "Blink", "Ultimate", "Domain", "Combo" };
        static readonly string[] DragonNames = { "Blue fire", "Dive bomb", "Fire tornado", "Fire rain", "Ring of fire", "Blue inferno", "", "Ultimate", "Domain", "Combo" };
        static readonly string[] WyrmNames = { "Lightning", "Coil lunge", "Storm", "Chain lightning", "Ball lightning", "Tempest", "", "Ultimate", "Domain", "Combo" };
        static readonly string[] SlotKeys = { "Enter", "1", "2", "3", "4", "Q", "W", "R", "F", "C" };


        // called from the control step, before the other characters' controls; true = handled
        bool StepDuelControl(double t, float mx, float my, bool click, bool left, bool right, bool jump)
        {
            Duelist me = controlled as Duelist; Drake dr = controlled as Drake;
            if (me == null && (dr == null || dr.Foe == null)) return false;
            float dt = 0.05f;
            if (SnowKeys.Take(0x09))   // Tab: switch sides
            {
                object rival = brawl ? NextFighter(me != null ? (object)me : dr) : (me != null ? (object)Foe(me) : dr.Foe);   // (in a brawl: the next fighter)
                if (rival != null) { TakeOver(rival, t); banner = "You switched sides"; bannerUntil = t + 1500; }
                return true;
            }
            int slot = -1;
            for (int k = 1; k <= 4; k++) if (SnowKeys.Take(0x30 + k)) slot = k;
            if (SnowKeys.Take(0x51)) slot = 5;
            if (SnowKeys.Take(0x43))   // C: the combo
            {
                double[] cl = me != null ? me.Cool : dr.Cool; int mv = me != null ? me.Move : dr.Move; bool rival = me != null ? NativeFoe(me) != null : dr.Foe != null && Alive(dr.Foe);
                if (t < cl[9]) { banner = "The combo isn't ready yet"; bannerUntil = t + 1000; }
                else if (!rival) { banner = "A combo needs its own rival"; bannerUntil = t + 1000; }
                else if (mv != 0) { banner = "Finishing a move: try again in a moment"; bannerUntil = t + 1000; }
                else { if (me != null) { me.Move = 30 + me.Kind; me.MoveT = t; } else { dr.Move = 7; dr.MoveT = t; } cl[9] = t + SlotCool[9]; }
                return true;
            }
            if (SnowKeys.Take(0x46))   // F: the domain
            {
                object who = me != null ? (object)me : dr; object foe = me != null ? (object)Foe(me) : dr.Foe; double[] cl = me != null ? me.Cool : dr.Cool;
                if (t < cl[8]) { banner = "The domain isn't ready yet"; bannerUntil = t + 1000; }
                else if (InDomain(who) || (dom != null && dom2 != null)) { banner = "Not now: the realms are full"; bannerUntil = t + 1000; }
                else if (StartDomain(who, foe, t)) cl[8] = t + SlotCool[8];
                return true;
            }
            if (SnowKeys.Take(0x52))   // R: the ultimate
            {
                object who = me != null ? (object)me : dr; object foe = me != null ? (object)Foe(me) : dr.Foe; double[] cl = me != null ? me.Cool : dr.Cool; int mv = me != null ? me.Move : dr.Move;
                if (t < cl[7]) { banner = "The ultimate isn't ready yet"; bannerUntil = t + 1000; }
                else if (ult != null) { banner = "Not now: another ultimate is under way"; bannerUntil = t + 1000; }
                else if (mv != 0) { banner = "Finishing a move: try again in a moment"; bannerUntil = t + 1000; }
                else if (StartUlt(who, foe, t)) { cl[7] = t + SlotCool[7]; if (ult.Kind != 1) { if (me != null) { me.Move = 20; me.MoveT = t; } else { dr.Move = 20; dr.MoveT = t; } } }
                return true;
            }
            if (me != null)
            {
                if (!duelists.Contains(me) || me.Leaving) { controlled = null; return true; }
                if (click) slot = 0;
                if (me.Kind == 1 && jump) slot = 6;
                if (t < me.FrozenUntil) return true;   // bound or frozen: wait
                if (brawl && NativeFoe(me) == null)   // its own rival is out: attack the others
                {
                    if (me.LeapT0 < 0 && (left || right)) me.X = Math.Max(60 * ui, Math.Min(W - 60 * ui, me.X + (left ? -1 : 1) * (me.Kind == 0 ? 150 : 175) * ui * dt));
                    if (click && t > controlCool && me.LeapT0 < 0) { object tg = PickCross(me); if (tg != null) { me.Target = tg; BrawlAttack(me, tg, t); controlCool = t + 900; } }
                    return true;
                }
                if (me.Move == 0 && (left || right)) me.X = Math.Max(60 * ui, Math.Min(W - 60 * ui, me.X + (left ? -1 : 1) * (me.Kind == 0 ? 150 : 175) * ui * dt));
                if (slot >= 0 && me.Move == 0 && t > controlCool)
                {
                    int move = (me.Kind == 0 ? GolemMoves : QueenMoves)[slot];
                    if (move == 0 || t < me.Cool[slot]) { }
                    else if (slot == 5 && (me.UsedAtmos || atmosKind != 0)) { banner = me.UsedAtmos ? "Already used in this duel" : "The sky is busy, try again in a moment"; bannerUntil = t + 1200; }
                    else { me.Move = move; me.MoveT = t; me.Cool[slot] = t + SlotCool[slot]; if (slot == 5) me.UsedAtmos = true; controlCool = t + 200; }
                }
                return true;
            }
            // a duelling dragon: it follows the pointer (the usual controls), and the number keys and Q do its special moves
            if (!drakes.Contains(dr)) { controlled = null; return true; }
            dr.NextMove = 1e18;   // (it never picks moves by itself while you fly it)
            if (slot >= 1 && dr.Move == 0 && t > controlCool && t > dr.Cool[slot])
            {
                if (slot == 5 && (dr.UsedAtmos || atmosKind != 0)) { banner = dr.UsedAtmos ? "Already used in this duel" : "The sky is busy, try again in a moment"; bannerUntil = t + 1200; }
                else { dr.Move = slot; dr.MoveT = t; dr.Cool[slot] = t + SlotCool[slot]; if (slot == 5) dr.UsedAtmos = true; controlCool = t + 200; }
            }
            if (click) dr.Cool[0] = t + SlotCool[0];   // (the usual breath, for the bar)
            if (dr.Move == 20) return true;   // an ultimate steers it
            if (dr.Move != 0)
            {
                StepDrakeMoves(dr, dr.Foe, t, dt);
                if (dr.Move == 7) return true;   // a combo steers it
                if (dr.Move == 1) { dr.X += dr.VX * dt; dr.Y += dr.VY * dt; return true; }   // diving or lunging: the move steers (then W A S D again)
            }
            return false;   // otherwise the usual dragon controls carry on (following the pointer, breathing)
        }

        // the move bar: the keys, the moves and their cooldowns
        void DrawDuelBar(Graphics g, double t)
        {
            Duelist me = controlled as Duelist; Drake dr = controlled as Drake;
            if (me == null && (dr == null || dr.Foe == null)) return;
            string[] names = me != null ? (me.Kind == 0 ? GolemNames : QueenNames) : (dr.Kind == 0 ? DragonNames : WyrmNames);
            double[] cool = me != null ? me.Cool : dr.Cool; bool used = me != null ? me.UsedAtmos : dr.UsedAtmos;
            List<int> slots = new List<int>(); for (int k = 0; k < 10; k++) if (names[k] != "") slots.Add(k);
            float bw = 84 * ui, bh = 44 * ui, gap = 6 * ui, total = slots.Count * bw + (slots.Count - 1) * gap, x0 = (W - total) / 2, y0 = Ground - bh - 16 * ui;
            using (SolidBrush back = new SolidBrush(Color.FromArgb(190, 16, 12, 26))) g.FillRectangle(back, x0 - 10 * ui, y0 - 8 * ui, total + 20 * ui, bh + 16 * ui);
            using (Font fc = new Font("Segoe UI", 10 * ui, FontStyle.Regular, GraphicsUnit.Pixel)) using (SolidBrush cb = new SolidBrush(Color.FromArgb(220, 200, 192, 220)))
            { string cap = (me != null ? "A/D move · " : "W A S D fly · ") + "Tab switches sides · Esc lets go"; SizeF sz = g.MeasureString(cap, fc); g.DrawString(cap, fc, cb, W / 2 - sz.Width / 2, y0 - 8 * ui - sz.Height - 2 * ui); }
            using (Font fk = new Font("Segoe UI Semibold", 10 * ui, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font fn = new Font("Segoe UI", 11 * ui, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                for (int i = 0; i < slots.Count; i++)
                {
                    int k = slots[i]; float x = x0 + i * (bw + gap);
                    bool spent = k == 5 && used; double left = Math.Max(0, cool[k] - t); float frac = SlotCool[k] > 0 ? (float)Math.Min(1, left / SlotCool[k]) : 0;
                    Color edge = k == 8 ? Color.FromArgb(240, 255, 120, 200) : k == 7 ? Color.FromArgb(240, 255, 190, 90) : k == 5 ? Color.FromArgb(230, 200, 160, 255) : Color.FromArgb(200, 150, 140, 190);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(spent ? 120 : 230, 34, 28, 52))) g.FillRectangle(b, x, y0, bw, bh);
                    if (frac > 0) using (SolidBrush c = new SolidBrush(Color.FromArgb(170, 10, 8, 18))) g.FillRectangle(c, x, y0 + bh * (1 - frac), bw, bh * frac);   // cooling down
                    using (Pen p = new Pen(spent ? Color.FromArgb(90, edge) : edge, 1.4f * ui)) g.DrawRectangle(p, x, y0, bw, bh);
                    using (SolidBrush kb = new SolidBrush(Color.FromArgb(spent ? 110 : 255, 255, 226, 150))) g.DrawString(SlotKeys[k], fk, kb, x + 6 * ui, y0 + 4 * ui);
                    using (SolidBrush nb = new SolidBrush(Color.FromArgb(spent ? 110 : 240, 236, 228, 246))) g.DrawString(spent ? names[k] + " (used)" : names[k], fn, nb, x + 6 * ui, y0 + 20 * ui);
                }
            }
        }
    }
}
