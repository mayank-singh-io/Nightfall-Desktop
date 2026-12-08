// Scene-aware battles: the wallpaper's scene picks a theme. Each theme has its own two armies (with red and blue
// scarves), its own building materials, its own throws and its own weather.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        public string Theme = "winter";
        public static string ThemeOf(string scene)
        {
            switch (scene ?? "")
            {
                case "ocean": case "lakedawn": case "river": case "falls": case "room-lake": case "room-sea": return "water";
                case "village": case "city": case "raincity": case "rooftop": case "train": case "room-city": case "porch": return "towns";
                case "desert": return "desert";
                case "meadow": case "fireflies": return "meadow";
                case "galaxy": case "space": return "space";
                default: return "winter";   // the snow cabin, the snowy room, the aurora, and anything else
            }
        }
        // weather: 0 snow (as before, with the rain mix), 1 rain, 2 blowing sand, 3 drifting leaves, 4 stars
        int WeatherCode { get { return Theme == "water" || Theme == "towns" ? 1 : Theme == "desert" ? 2 : Theme == "meadow" ? 3 : Theme == "space" ? 4 : 0; } }

        // ---------------- machines in the theme's materials (the usual picture if a themed one is missing)
        Bitmap FunT(string name) { return Theme == "winter" ? Fun(name) : (Fun(name + "-" + Theme) ?? Fun(name)); }

        // the reinforcements, the campfire circle and other helpers: the theme's own characters too
        Bitmap SideSprite(string pose, Tiny look, int team) { Bitmap b = Theme != "winter" ? ThemeSprite(team & 1, team & 1, 0) : null; return b ?? TinySprite(pose, look); }

        // ---------------- the themed armies
        Bitmap ThemeSprite(int kind, int team, int scheme)
        {
            if (Theme == "space" && kind == 0) return Fun("army-space-0-" + team + "-" + (scheme & 3));   // robots: a random mix of colour schemes
            return Fun("army-" + Theme + "-" + kind + "-" + team);
        }

        // ---------------- the themed building materials: wall top, wall bottom, seams, caps, platforms
        static readonly Dictionary<string, int[][]> ThemePal = new Dictionary<string, int[][]>
        {
            { "winter", new[] { new[] { 248, 250, 255 }, new[] { 210, 216, 238 }, new[] { 200, 208, 232 }, new[] { 252, 253, 255 }, new[] { 214, 232, 252 } } },
            { "water",  new[] { new[] { 240, 218, 168 }, new[] { 200, 168, 112 }, new[] { 180, 148, 96 }, new[] { 248, 232, 196 }, new[] { 176, 132, 86 } } },
            { "towns",  new[] { new[] { 214, 170, 112 }, new[] { 168, 124, 74 }, new[] { 140, 100, 60 }, new[] { 226, 190, 136 }, new[] { 150, 112, 70 } } },
            { "desert", new[] { new[] { 232, 190, 124 }, new[] { 186, 140, 80 }, new[] { 160, 116, 64 }, new[] { 244, 210, 150 }, new[] { 200, 156, 96 } } },
            { "meadow", new[] { new[] { 150, 170, 110 }, new[] { 96, 120, 70 }, new[] { 80, 100, 56 }, new[] { 190, 210, 140 }, new[] { 140, 100, 60 } } },
            { "space",  new[] { new[] { 200, 210, 226 }, new[] { 120, 132, 156 }, new[] { 90, 100, 124 }, new[] { 150, 220, 255 }, new[] { 170, 186, 210 } } },
        };
        Color Th(int a, int slot)
        {
            int[][] p; if (!ThemePal.TryGetValue(Theme, out p)) p = ThemePal["winter"];
            int[] c = p[slot]; return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c[0], c[1], c[2]);
        }

        // ---------------- the themed throws
        void DrawThemeBall(Graphics g, Ball b, float r)
        {
            if (Theme == "winter") { DrawBall(g, b.X, b.Y, r); return; }
            if (Theme == "water")   // a water balloon
            {
                using (SolidBrush f = new SolidBrush(Color.FromArgb(210, 90, 170, 240))) g.FillEllipse(f, b.X - r, b.Y - r * 1.1f, r * 2, r * 2.2f);
                using (SolidBrush h = new SolidBrush(Color.FromArgb(220, 230, 246, 255))) g.FillEllipse(h, b.X - r * 0.55f, b.Y - r * 0.8f, r * 0.6f, r * 0.5f);
                using (SolidBrush k = new SolidBrush(Color.FromArgb(230, 60, 130, 210))) g.FillEllipse(k, b.X - r * 0.25f, b.Y + r * 1.0f, r * 0.5f, r * 0.4f);
            }
            else if (Theme == "towns")   // a crumpled paper ball
            {
                using (SolidBrush f = new SolidBrush(Color.FromArgb(255, 238, 236, 228))) g.FillEllipse(f, b.X - r, b.Y - r, r * 2, r * 2);
                using (Pen p = new Pen(Color.FromArgb(200, 150, 150, 150), Math.Max(1f, r * 0.18f))) { g.DrawLine(p, b.X - r * 0.6f, b.Y - r * 0.2f, b.X + r * 0.3f, b.Y + r * 0.4f); g.DrawLine(p, b.X - r * 0.1f, b.Y - r * 0.7f, b.X + r * 0.5f, b.Y - r * 0.1f); }
            }
            else if (Theme == "desert")   // a sand ball, shedding a little dust
            {
                GlowSprite.Draw(g, b.X - b.VX * 0.02f, b.Y - b.VY * 0.02f, r * 2.2f, 226, 196, 140, 0.3f);
                using (SolidBrush f = new SolidBrush(Color.FromArgb(255, 222, 186, 126))) g.FillEllipse(f, b.X - r, b.Y - r, r * 2, r * 2);
                using (SolidBrush s = new SolidBrush(Color.FromArgb(200, 160, 120, 70))) { g.FillEllipse(s, b.X - r * 0.4f, b.Y - r * 0.2f, r * 0.3f, r * 0.3f); g.FillEllipse(s, b.X + r * 0.2f, b.Y + r * 0.2f, r * 0.25f, r * 0.25f); }
            }
            else if (Theme == "meadow")   // an acorn
            {
                using (SolidBrush f = new SolidBrush(Color.FromArgb(255, 176, 120, 60))) g.FillEllipse(f, b.X - r * 0.85f, b.Y - r * 0.6f, r * 1.7f, r * 1.9f);
                using (SolidBrush c = new SolidBrush(Color.FromArgb(255, 110, 76, 40))) g.FillPie(c, b.X - r, b.Y - r * 1.2f, r * 2, r * 1.4f, 180, 180);
                using (Pen p = new Pen(Color.FromArgb(255, 90, 60, 30), Math.Max(1f, r * 0.25f))) g.DrawLine(p, b.X, b.Y - r * 0.6f, b.X + r * 0.2f, b.Y - r * 1.2f);
            }
            else   // a laser blast: a glowing streak along its path
            {
                float sp = (float)Math.Sqrt(b.VX * b.VX + b.VY * b.VY) + 1, L = r * 5;
                float ex = b.X - b.VX / sp * L, ey = b.Y - b.VY / sp * L;
                using (Pen p1 = new Pen(Color.FromArgb(90, 110, 230, 255), r * 2.4f)) { p1.StartCap = LineCap.Round; p1.EndCap = LineCap.Round; g.DrawLine(p1, ex, ey, b.X, b.Y); }
                using (Pen p2 = new Pen(Color.FromArgb(255, 220, 250, 255), r * 0.8f)) { p2.StartCap = LineCap.Round; p2.EndCap = LineCap.Round; g.DrawLine(p2, ex, ey, b.X, b.Y); }
            }
        }

        // ---------------- the themed weather (drawing; the movement is in the flake loop)
        void DrawWeatherFlake(Graphics g, int i, double t)
        {
            float x = fx[i], y = fy[i], s = Math.Max(1f, fs[i]);
            switch ((int)frain[i])
            {
                case 2:   // blowing sand: short tan streaks
                    using (Pen p = new Pen(Color.FromArgb(170, 226, 196, 140), Math.Max(1f, s * 0.6f))) g.DrawLine(p, x - 8 * ui, y, x, y + 0.6f * ui);
                    break;
                case 3:   // drifting leaves, turning as they fall
                    {
                        float a = (float)(t / 400 + fph[i]) % 6.283f, w = 4 * ui * (0.6f + 0.4f * (float)Math.Abs(Math.Cos(a)));
                        Color c = (int)(fph[i] * 10) % 3 == 0 ? Color.FromArgb(220, 210, 120, 40) : (int)(fph[i] * 10) % 3 == 1 ? Color.FromArgb(220, 190, 80, 40) : Color.FromArgb(220, 150, 170, 60);
                        using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, x - w, y - 1.8f * ui, w * 2, 3.6f * ui);
                        break;
                    }
                default:   // stars: twinkling points, now and then a shooting star
                    {
                        float tw = 0.5f + 0.5f * (float)Math.Sin(t / 300 + fph[i] * 7);
                        using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(120 + 130 * tw), 255, 252, 230))) g.FillEllipse(b, x - s * 0.6f, y - s * 0.6f, s * 1.2f, s * 1.2f);
                        if ((int)(fph[i] * 100) % 23 == 0) using (Pen p = new Pen(Color.FromArgb((int)(160 * tw), 255, 250, 220), Math.Max(1f, ui))) g.DrawLine(p, x, y, x - 30 * ui, y - 12 * ui);
                        break;
                    }
            }
        }
    }
}
