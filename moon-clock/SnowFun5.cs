// Easier to use: presets (Calm, Playful, Full battle), a first-time tour with a little snowman guide,
// a lighter frame rate when little is happening, and saved army setups.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    static class SnowPresets
    {
        public static void Apply(Settings s, string name)
        {
            bool calm = name == "calm", full = name == "full";
            s.SnowOnWindows = true; s.SnowPile = true; s.SnowShovel = true; s.SnowBalls = true; s.SnowFling = true; s.SnowBuild = true; s.Icicles = true; s.FrostWin = true;
            s.SnowVehicle = !calm; s.SnowBlizzard = !calm;
            s.CharSnowman = s.CharFox = s.CharDeer = s.CharPenguin = !calm; s.CharWhen = full ? "often" : "sometimes";
            s.WinSnowmen = !calm; s.WinSnowmenMax = full ? 6 : 3;
            s.Yeti = !calm; s.YetiWhen = full ? "sometimes" : "rare";
            s.Ginger = !calm; s.Dragon = !calm; s.Campfire = !calm; s.Forts = !calm; s.RollBall = !calm; s.PenguinFish = !calm;
            s.Castles = !calm; s.CastlePace = full ? "quick" : "slow";
            s.Camps = full; s.BattleAuto = full; s.TdAuto = full; s.CannonYeti = !calm;
            s.CursorEffect = calm ? "none" : s.CursorEffect;
        }
    }

    partial class SnowWorld
    {
        // ---------------- the first-time tour: a little snowman with a speech bubble
        public int TourStep = -1; public bool TourAdvance; bool overBubble; RectangleF bubble;
        static readonly string[] Tips = {
            "Psst! I'm your snow guide. Click this bubble for the next tip (Esc skips the tour).",
            "Hold the left button still on the snow to roll a snowball. Flick to throw it, or let go gently to start building a snowman.",
            "Hold Alt and click anywhere to throw your own snowballs.",
            "Click the Yeti, a dragon or a snow cannon you've placed to take the controls. Esc lets go.",
            "Every so often the frost dragon fights the ice wyrm, or the ice golem fights the snow queen, and now and then both duels collide into a four-way brawl. From 9 pm to 6 am it stays quiet unless you summon one.",
            "In a duel, click a fighter to fight it yourself. A small bar shows its keys: Enter, 1 to 4, Q, R, F and C. Tab switches sides.",
            "Hold Ctrl+Shift and draw a rune to summon: a circle, a zigzag, a peak or a square.",
            "Snow controls in the tray has everything else: presets, summons and this tour." };
        public static int TipCount { get { return Tips.Length; } }
        void StepTour(float mx, float my, bool inside, bool click)
        {
            overBubble = TourStep >= 0 && IsPrimary && inside && bubble.Contains(mx, my);
            if (overBubble && click) TourAdvance = true;
        }
        void DrawTour(Graphics g, double t)
        {
            if (TourStep < 0 || !IsPrimary) return;
            float gx = W * 0.5f, gy = BankTop(gx);   // the middle of the bottom, where nothing else stands
            Tiny look = new Tiny(); look.Team = 0;
            DrawSprite(g, TinySprite((t / 600) % 2 < 1 ? "tiny-3" : "tiny-throw", look), gx, gy - Math.Abs((float)Math.Sin(t / 300)) * 3 * ui, ArtScale("tiny", TinyScale), false, 0);
            string text = Tips[Math.Min(TourStep, Tips.Length - 1)] + "   (" + (TourStep + 1) + " of " + Tips.Length + ")";
            using (Font f = new Font("Segoe UI", 13 * ui, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF sz = g.MeasureString(text, f, (int)(340 * ui));
                float bw = sz.Width + 28 * ui, bx = Math.Max(8 * ui, Math.Min(W - bw - 8 * ui, gx - bw * 0.3f)), by = Math.Max(8 * ui, gy - SoldierH - sz.Height - 34 * ui);
                bubble = new RectangleF(bx, by, sz.Width + 28 * ui, sz.Height + 22 * ui);
                using (GraphicsPath p = new GraphicsPath())
                {
                    float r = 12 * ui; RectangleF b = bubble;
                    p.AddArc(b.X, b.Y, r, r, 180, 90); p.AddArc(b.Right - r, b.Y, r, r, 270, 90); p.AddArc(b.Right - r, b.Bottom - r, r, r, 0, 90); p.AddArc(b.X, b.Bottom - r, r, r, 90, 90); p.CloseFigure();
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(overBubble ? 255 : 245, 250, 248, 255))) { g.FillPath(fill, p); g.FillPolygon(fill, new PointF[] { new PointF(gx + 4 * ui, b.Bottom - 1), new PointF(gx + 22 * ui, b.Bottom - 1), new PointF(gx + 6 * ui, b.Bottom + 14 * ui) }); }
                }
                using (SolidBrush ink = new SolidBrush(Color.FromArgb(255, 40, 32, 60))) g.DrawString(text, f, ink, new RectangleF(bubble.X + 14 * ui, bubble.Y + 11 * ui, sz.Width + 2, sz.Height + 2));
            }
        }

        public int WindowCount { get { return wins.Count; } }

        // ---------------- is anything much happening? (if not, the manager draws fewer frames)
        public bool Calm
        {
            get
            {
                return !battleOn && !vActive && balls.Count == 0 && held == null && controlled == null && yeti == null && critter == null && roller == null && fisher == null
                    && marchers.Count == 0 && gingers.Count == 0 && chunks.Count < 30 && sparks.Count == 0 && !Aiming && !Placing && SetupItem == "" && TourStep < 0 && !blizzardOn;
            }
        }
    }
}
