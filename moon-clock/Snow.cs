// Desktop snow: snow that falls on the visible desktop, settles on top of windows and piles up at the bottom of the
// screen, a mouse shovel, a vehicle that clears the bank, string lights, a rain-and-snow mix, and optional soft sounds.
// It runs only when turned on (tray menu or a keyboard shortcut) and pauses on battery and in full-screen apps.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace NightfallMoonClock
{
    // ------------------------------------------------------------------ where the windows are
    // One snapshot of the visible app windows, top of the z-order first, in screen coordinates.
    class SnowWindow { public IntPtr Hwnd; public Rectangle Rect; public string Class = ""; }

    static class SnowWindows
    {
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

        public static readonly HashSet<IntPtr> Ours = new HashSet<IntPtr>();   // our own overlays and widgets
        static readonly string[] Skip = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "Windows.UI.Core.CoreWindow", "ApplicationFrameWindow_Hidden" };

        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        // invisible helpers and overlays some apps leave on screen; they must not count as windows
        static readonly string[] Overlays = { "CEF-OSC-WIDGET", "Shell_InputSwitchTopLevelWindow", "TaskListThumbnailWnd", "MultitaskingViewFrame", "ForegroundStaging",
            "XamlExplorerHostIslandWindow", "Windows.UI.Input.InputSite.WindowClass", "TopLevelWindowForOverflowXamlIsland", "Xaml_WindowedPopupClass", "tooltips_class32",
            "#32768", "SysShadow", "Ghost", "Internet Explorer_Hidden", "EdgeUiInputTopWndClass", "NativeHWNDHost", "DummyDWMListenerWindow" };

        // should this window count as a real window the snow settles on and hides behind? (and why not, if not)
        public static bool Counts(IntPtr h, out string why, out SnowWindow w)
        {
            w = null; why = "";
            if (Ours.Contains(h)) { why = "Nightfall's own"; return false; }
            if (!IsWindowVisible(h)) { why = "not visible"; return false; }
            if (IsIconic(h)) { why = "minimized"; return false; }
            int ex = GetWindowLong(h, -20);
            if ((ex & 0x80) != 0) { why = "tool window"; return false; }
            if ((ex & 0x20) != 0) { why = "click-through layer"; return false; }
            int cloaked; if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) { why = "hidden (cloaked)"; return false; }
            StringBuilder sb = new StringBuilder(128); GetClassName(h, sb, 128); string cls = sb.ToString();
            if (Array.IndexOf(Skip, cls) >= 0) { why = "desktop or taskbar"; return false; }
            if (Array.IndexOf(Overlays, cls) >= 0) { why = "system overlay"; return false; }
            if ((ex & 0x80000) != 0)   // layered: see-through ones don't count
            {
                uint key, flags; byte alpha;
                if (GetLayeredWindowAttributes(h, out key, out alpha, out flags) && (flags & 2) != 0 && alpha < 30) { why = "fully see-through layer"; return false; }
            }
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r);   // the visible frame, without invisible borders
            if (r.R - r.L < 60 || r.B - r.T < 40) { why = "too small"; return false; }
            Rectangle rect = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
            // a screen-filling layer with no title that isn't the window in use: almost always an invisible overlay
            if ((ex & 0x80000) != 0 && GetWindowTextLength(h) == 0 && h != GetForegroundWindow() && !IsZoomed(h))
                foreach (Screen sc in Screen.AllScreens) if (rect.Contains(sc.Bounds)) { why = "screen-filling overlay"; return false; }
            w = new SnowWindow(); w.Hwnd = h; w.Rect = rect; w.Class = cls;
            return true;
        }

        public static List<SnowWindow> Collect()
        {
            List<SnowWindow> list = new List<SnowWindow>();
            try
            {
                EnumWindows(delegate (IntPtr h, IntPtr l) { string why; SnowWindow w; if (Counts(h, out why, out w)) list.Add(w); return true; }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        // the problem report: every visible window, whether it counts and why, the screens, and any logged errors
        public static string Report(Settings s)
        {
            StringBuilder o = new StringBuilder();
            o.AppendLine("Nightfall snow report, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            o.AppendLine("Windows " + Environment.OSVersion.Version + ", " + (Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit"));
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) o.AppendLine("Display scale: " + (g.DpiX / 96f * 100).ToString("0") + "%");
            foreach (Screen sc in Screen.AllScreens) o.AppendLine("Screen " + sc.DeviceName + (sc.Primary ? " (main)" : "") + ": " + sc.Bounds + ", work area " + sc.WorkingArea);
            o.AppendLine("Snow on: " + SnowManager.On + ", art " + s.ArtStyle + ", size " + s.CharSize + ", calm frames " + s.SnowEco + ", battles on their own " + s.BattleAuto);
            o.AppendLine(SnowManager.ScreenStates());
            o.AppendLine();
            o.AppendLine("Windows, top first (COUNTS = the snow treats it as a window):");
            EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                string why; SnowWindow w; bool counts = Counts(h, out why, out w);
                StringBuilder c = new StringBuilder(128); GetClassName(h, c, 128); StringBuilder t = new StringBuilder(80); GetWindowText(h, t, 80);
                RECT r; GetWindowRect(h, out r);
                o.AppendLine((counts ? "COUNTS   " : "ignored  ") + c + "  \"" + t + "\"  " + Rectangle.FromLTRB(r.L, r.T, r.R, r.B) + (counts ? (IsZoomed(h) ? "  maximized" : "") : "  (" + why + ")") + "  ex=0x" + GetWindowLong(h, -20).ToString("X"));
                return true;
            }, IntPtr.Zero);
            string err = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NightfallMoonClock"), "snow-errors.txt");
            o.AppendLine(); o.AppendLine("Logged errors:"); o.AppendLine(File.Exists(err) ? File.ReadAllText(err) : "none");
            return o.ToString();
        }
    }

    // ------------------------------------------------------------------ the snow world for one screen
    // Pure drawing and simulation, so it can be tested without a real overlay.
    partial class SnowWorld : IDisposable
    {
        public readonly int W, H;                // the overlay's size (the whole screen)
        public Rectangle Screen;                 // the screen in desktop coordinates
        public int Ground;                       // where the bank sits: the bottom of the work area (above the taskbar), overlay coordinates
        readonly float ui;
        readonly Random rng = new Random();
        const int Col = 4;                       // snow heights are kept per 4-pixel column

        // settings
        public float Amount = 0.5f, FlakeSize = 0.5f, Speed = 0.5f, Wind, RainMix;
        public bool OnWindows = true, Pile = true, Shovel = true, Vehicle = true, LightsTop = false, LightsBottom = false;   // the string lights were retired
        public string VehicleStyle = "night", VehicleWhen = "deep", Pattern = "twinkle", Colours = "classic";
        public float VehicleSize = 0.6f;
        public SnowSounds Sounds;
        public bool SnowEnabled = true;                 // false: only the cursor trail runs
        public bool Snowballs = true, Fling = true, Blizzard = true, Lighter;
        public bool[] CharsOn = { true, true, true, true };   // snowman, fox, deer, penguin
        public string CharWhen = "sometimes";
        int pressMode; double pressAt; float pressX, pressY; bool pressOnSnow; float ballR;
        class Ball { public float X, Y, VX, VY, R; public bool Small; public object Target, Source; public int Kind, Style; public float Age, T, TX, TY; }
        readonly List<Ball> balls = new List<Ball>();
        class Splat { public IntPtr H; public float RX, RY, R, Age; public int Seed; }
        readonly List<Splat> splats = new List<Splat>();
        readonly Queue<float[]> mouseTrail = new Queue<float[]>();
        readonly List<double> reversals = new List<double>(); int lastDir; double blizzardUntil = -1e9; bool blizzardOn;
        class Critter { public int Kind; public float X, Dir, Speed, Angle, Scale = 1; public double Born, Until, NextStop, StopUntil, SlideUntil, NextSlide; }
        Critter critter; double nextCritter = -1; readonly List<float[]> prints = new List<float[]>();
        static readonly string[] CritterNames = { "snowman", "fox", "deer", "penguin" };
        readonly Dictionary<string, Bitmap> critterSprites = new Dictionary<string, Bitmap>();
        readonly Dictionary<string, int> critterFeet = new Dictionary<string, int>();
        public bool CritterActive { get { return critter != null; } }
        public string CursorEffect = "none";            // none, snow, bubbles, embers
        public float LightsOpacity = 1f; public string Cable = "dark";
        public Bitmap LightImage; int[] lightImageColour = { 255, 220, 160 };   // a custom bulb from the person's own picture
        class Spark { public float X, Y, VX, VY, S, Age, Life, Ph; }
        readonly List<Spark> sparks = new List<Spark>();
        float trailAcc, trailX = -1, trailY = -1;
        public bool Busy { get { return sparks.Count > 0; } }

        // flakes: x, y, size, phase, rain (0/1), previous y
        float[] fx = new float[0], fy, fs, fph, frain, fpy;
        class Cap { public Rectangle Rect; public float[] H; }
        readonly Dictionary<IntPtr, Cap> caps = new Dictionary<IntPtr, Cap>();
        public float[] bank;
        class Chunk { public float X, Y, VX, VY, S, Life, Age; public bool Brown; }
        readonly List<Chunk> chunks = new List<Chunk>();
        List<SnowWindow> wins = new List<SnowWindow>();

        // the vehicle
        bool vActive; float vx, pushed; int vType; double lastVehicle; static int nextType;
        static readonly string[] Types = { "truck", "tractor", "snowcat" };
        static readonly float[] BladeX = { 96, 98, 96 }, GroundY = { 220, 216, 204 };
        static readonly float[][] Heads = { new float[] { 158, 142 }, new float[] { 170, 122 }, new float[] { 158, 102 } };
        static readonly float[][][] Beacons = {
            new[] { new float[] { 312, 30 }, new float[] { 340, 30 }, new float[] { 368, 30 } },
            new[] { new float[] { 396, 13 } },
            new[] { new float[] { 276, 18 }, new float[] { 326, 18 }, new float[] { 376, 18 } } };
        readonly Dictionary<string, Bitmap> sprites = new Dictionary<string, Bitmap>();

        // lights
        class Bulb { public float X, Y, Ang, AngV; public int C; public float Ph; }
        readonly List<Bulb> bulbs = new List<Bulb>();
        readonly List<PointF[]> cables = new List<PointF[]>();
        int palette; double lastLightsDraw = -1e9; Bitmap lightsLayer; bool lightsDirty = true;
        static readonly Dictionary<string, int[][]> Palettes = new Dictionary<string, int[][]> {
            { "classic", new[] { new[] { 255, 90, 90 }, new[] { 255, 200, 80 }, new[] { 110, 210, 120 }, new[] { 110, 170, 255 }, new[] { 230, 130, 255 } } },
            { "warm", new[] { new[] { 255, 214, 150 }, new[] { 255, 196, 120 }, new[] { 255, 230, 180 } } },
            { "plum", new[] { new[] { 214, 150, 255 }, new[] { 255, 150, 210 }, new[] { 180, 140, 255 }, new[] { 255, 190, 230 } } },
            { "icy", new[] { new[] { 170, 220, 255 }, new[] { 220, 240, 255 }, new[] { 140, 190, 255 } } } };
        static readonly string[] PaletteOrder = { "classic", "warm", "plum", "icy" };

        // the mouse
        bool wasDown; float lastMx = -1, lastMouseY; double lastCrunch;

        public SnowWorld(int w, int h, float uiScale)
        {
            W = w; H = h; ui = uiScale; Ground = h;
            bank = new float[w / Col + 2];
        }

        public void Configure()
        {
            palette = Math.Max(0, Array.IndexOf(PaletteOrder, Colours));
            float amt = blizzardOn ? Math.Min(1, Amount + 0.45f) : Amount;
            if (!SnowEnabled && RainEnabled) amt = 0.6f;
            int want = SnowEnabled || RainEnabled ? (int)(W * H / 1920f / 1080f * (40 + 560 * amt * amt) * (Lighter ? 0.4f : 1)) : 0;
            if (fx.Length != want)
            {
                float[] ox = fx; int keep = Math.Min(ox.Length, want);
                float[] nx = new float[want], ny = new float[want], ns = new float[want], nph = new float[want], nr = new float[want], npy = new float[want];
                for (int i = 0; i < want; i++)
                {
                    if (i < keep) { nx[i] = fx[i]; ny[i] = fy[i]; ns[i] = fs[i]; nph[i] = fph[i]; nr[i] = frain[i]; npy[i] = fpy[i]; }
                    else { nx[i] = (float)rng.NextDouble() * W; ny[i] = (float)rng.NextDouble() * Ground; Respawn(i, nx, ny, ns, nph, nr, npy, false); ny[i] = (float)rng.NextDouble() * Ground; npy[i] = ny[i]; }
                }
                fx = nx; fy = ny; fs = ns; fph = nph; frain = nr; fpy = npy;
            }
            for (int i = 0; i < fx.Length; i++) frain[i] = WeatherCode != 0 ? WeatherCode : (rng.NextDouble() < MixNow ? 1 : 0);   // the scene's weather
            BuildLights();
            if (SnowEnabled)   // load the pictures now, so nothing stutters later when a character or vehicle first appears
            {
                int feet;
                for (int k = 0; k < 4; k++) if (CharsOn[k]) { CritterSprite(k, false, out feet); if (k != 0) CritterSprite(k, true, out feet); }
                if (Vehicle) for (int k = 0; k < Types.Length; k++) Sprite(k);
                if (WinSnowmen) foreach (string a in new[] { "tiny-1", "tiny-2", "tiny-3", "tiny-throw", "tiny-3-blue", "tiny-throw-blue" }) Art(a);
                foreach (string a in new[] { "bigyeti", "logs", "flame", "ginger", "chute", "dragon-a", "dragon-b", "catapult", "fort", "tiny-1", "tiny-2", "tiny-3", "tiny-throw", "tiny-3-blue", "tiny-throw-blue", "tiny-1-blue", "tiny-2-blue" }) if (ArtStyle == "pixel" || !a.StartsWith("tiny")) Fun(a);
                if (Yeti) Art("yeti");
            }
            if (!Pile || !SnowEnabled) Array.Clear(bank, 0, bank.Length);
            if (!OnWindows || !SnowEnabled) caps.Clear();
            if (LightImage != null)   // the glow takes the picture's average colour
            {
                long r = 0, g2 = 0, b = 0, n = 0;
                for (int y = 0; y < LightImage.Height; y += 2) for (int x = 0; x < LightImage.Width; x += 2) { Color c = LightImage.GetPixel(x, y); if (c.A > 100) { r += c.R; g2 += c.G; b += c.B; n++; } }
                if (n > 0) lightImageColour = new int[] { (int)(r / n), (int)(g2 / n), (int)(b / n) };
            }
        }

        void Respawn(int i, float[] x, float[] y, float[] s, float[] ph, float[] rain, float[] py, bool top)
        {
            x[i] = (float)rng.NextDouble() * (W + 200 * ui) - 100 * ui;
            y[i] = top ? -10 * ui : (float)rng.NextDouble() * Ground;
            py[i] = y[i];
            s[i] = (0.8f + (float)rng.NextDouble() * 1.8f) * (0.5f + FlakeSize * 1.5f) * ui;
            ph[i] = (float)rng.NextDouble() * 6.283f;
            rain[i] = rng.NextDouble() < MixNow ? 1 : 0;
        }

        public void SetWindows(List<SnowWindow> all)
        {
            // keep only windows on this screen, in overlay coordinates
            List<SnowWindow> mine = new List<SnowWindow>();
            foreach (SnowWindow sw in all)
            {
                Rectangle r = sw.Rect; r.Offset(-Screen.X, -Screen.Y);
                if (r.Right <= 0 || r.Bottom <= 0 || r.Left >= W || r.Top >= H) continue;
                SnowWindow c = new SnowWindow(); c.Hwnd = sw.Hwnd; c.Rect = r; mine.Add(c);
            }
            wins = mine;
        }

        bool Covered(float x, float y, int above)   // is (x, y) behind one of the first `above` windows?
        {
            for (int i = 0; i < above && i < wins.Count; i++) { Rectangle r = wins[i].Rect; if (x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom) return true; }
            return false;
        }

        float MixNow { get { return !SnowEnabled && RainEnabled ? 1 : RainMix; } }
        float CapMax { get { return (10 + 10 * FlakeSize) * ui; } }
        float BankMax { get { return (34 + 46 * Amount) * ui; } }

        public void Step(double t, float dt, Point mouse, bool mouseDown)
        {
            nowT = t;
            float mx = mouse.X - Screen.X, my = mouse.Y - Screen.Y;
            bool inside = mx >= 0 && my >= 0 && mx < W && my < H;
            // windows that moved, closed or were resized lose their snow, which slides off
            List<IntPtr> gone = new List<IntPtr>();
            foreach (KeyValuePair<IntPtr, Cap> kv in caps)
            {
                SnowWindow now = wins.Find(delegate (SnowWindow sw) { return sw.Hwnd == kv.Key; });
                bool shaking = now != null && t < NudgeUntil && Math.Abs(now.Rect.X - kv.Value.Rect.X) <= 10 && Math.Abs(now.Rect.Y - kv.Value.Rect.Y) <= 10 && now.Rect.Width == kv.Value.Rect.Width;
                if (!shaking && (now == null || Math.Abs(now.Rect.X - kv.Value.Rect.X) > 2 || Math.Abs(now.Rect.Y - kv.Value.Rect.Y) > 2 || Math.Abs(now.Rect.Width - kv.Value.Rect.Width) > 2))
                {
                    float wvx = 0, wvy = 0;
                    if (now != null && Fling) { wvx = (now.Rect.X - kv.Value.Rect.X) / 0.15f; wvy = (now.Rect.Y - kv.Value.Rect.Y) / 0.15f; }   // windows are checked about every 150 ms
                    Spill(kv.Value, wvx, wvy); gone.Add(kv.Key);
                }
            }
            foreach (IntPtr g in gone) caps.Remove(g);

            float fall = (40 + 120 * Speed) * ui * (blizzardOn ? 1.4f : 1), wind = Wind * 90 * ui + (blizzardOn ? (float)Math.Sin(t / 650) * 160 * ui : 0);
            for (int i = 0; i < fx.Length; i++)
            {
                fpy[i] = fy[i];
                if (TimeFrozen) continue;   // the queen froze time: every flake hangs in mid-air
                if (atmosKind == 7) fx[i] += 380 * ui * dt * AtmosA;   // the tempest drives the snow sideways
                if (frain[i] == 1) { fy[i] += fall * 5.5f * dt; fx[i] += wind * 1.4f * dt; }   // rain
                else if (frain[i] == 2) { fy[i] += fall * 0.35f * dt; fx[i] += (260 * ui + wind * 2) * dt; }   // blowing sand
                else if (frain[i] == 3) { fy[i] += fall * 0.45f * dt; fx[i] += (wind + (float)Math.Sin(t / 700 + fph[i]) * 50 * ui) * dt; }   // drifting leaves
                else if (frain[i] == 4) { fy[i] += fall * 0.12f * dt; fx[i] += 8 * ui * dt; }   // slowly drifting stars
                else { fy[i] += fall * (0.55f + fs[i] / (3 * ui)) * dt; fx[i] += (wind + (float)Math.Sin(t / 900 + fph[i]) * 16 * ui) * dt; }
                if (fx[i] < -120 * ui) fx[i] += W + 240 * ui; else if (fx[i] > W + 120 * ui) fx[i] -= W + 240 * ui;
                // settling on top of a window
                if (OnWindows && frain[i] == 0)
                    for (int k = 0; k < wins.Count; k++)
                    {
                        Rectangle r = wins[k].Rect;
                        if (fx[i] < r.Left || fx[i] >= r.Right || r.Top < 8 * ui) continue;
                        if (fpy[i] < r.Top && fy[i] >= r.Top - CapHeight(wins[k], fx[i]))
                        {
                            if (Covered(fx[i], r.Top - 1, k)) break;   // that bit of the window is behind another one
                            if ((fph[i] * 1000) % 1 > 0.35f) break;   // about a third land on top; the rest fall on, behind the window
                            AddToCap(wins[k], fx[i], fs[i]);
                            Respawn(i, fx, fy, fs, fph, frain, fpy, true); goto next;
                        }
                    }
                // the bank at the bottom
                {
                    int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(fx[i] / Col)));
                    if (fy[i] >= Ground - (Pile ? bank[c] : 0))
                    {
                        if (frain[i] == 0 && Pile && fx[i] >= 0 && fx[i] < W) AddToBank(c, fs[i]);
                        else if (frain[i] > 0 && Pile) bank[c] = Math.Max(0, bank[c] - 0.15f * ui);   // rain slowly melts the bank
                        Respawn(i, fx, fy, fs, fph, frain, fpy, true);
                    }
                }
            next:;
            }
            StepTrail(dt, mx, my, inside);
            if (!SnowEnabled) { StepExtras(t, dt, mx, my, inside, mouseDown, mouseDown && !wasDown); wasDown = mouseDown; lastMx = inside ? mx : -1; lastMouseY = my; return; }
            if (Pile) Smooth(bank, 0.08f);
            foreach (Cap cap in caps.Values) Smooth(cap.H, 0.04f);

            StepTour(mx, my, inside, mouseDown && !wasDown);
            StepGrab(t, dt, mx, my, inside, mouseDown, mouseDown && !wasDown);
            if (SetupItem != "" && IsPrimary && inside && mouseDown && !wasDown && !overBubble) PlaceThing(SetupItem, mx, t, true);   // setup mode: a click places the chosen thing
            StepMouseGestures(t, dt, mx, my, inside, mouseDown);
            StepExtras(t, dt, mx, my, inside, mouseDown, mouseDown && !wasDown && !Aiming && !Placing && !HoverGrab && SetupItem == "" && controlled == null);
            StepFun(t, dt, mx, my, inside, mouseDown);
            StepFun2(t, dt, mx, my, inside, mouseDown, mouseDown && !wasDown);
            StepBattle(t, dt);
            StepWorks(t, dt); StepBuilders(t, dt); G(delegate { StepDrakes(t, dt); }); StepThrown(); AssignRoles(); StepFlags(t, dt); StepPowerUps(t, dt); StepBoss(t, dt); EnsureHeroes(); StepParts(dt); StepRidesPlaced(); StepMelts(dt); G(delegate { StepBossDuel(t, dt); }); StepDrakeEffects(dt); G(delegate { StepDuelWeather(t, dt); }); G(delegate { StepYetiFx(dt); }); G(delegate { StepAtmos(t, dt); }); G(delegate { StepUlt(t, dt); }); G(delegate { StepDomains(t, dt); }); G(delegate { StepBrawl(t, dt); }); G(delegate { StepFinisher(t, dt); }); G(delegate { StepCombos(dt); }); StepClimbers(t, dt); StepTeamCannons(t, dt); StepCatapultBuilds(t, dt); StepBuried(t);
            StepControl(t, mx, my, mouseDown && !wasDown && Controlling);
            // shovelling with the mouse: hold the left button and sweep through the snow
            if (Shovel && inside && mouseDown && pressMode == 2)
            {
                float vxm = lastMx < 0 ? 0 : (mx - lastMx) / Math.Max(dt, 0.001f);
                float removed = 0, R = 30 * ui;
                if (Pile && my > Ground - BankMax - 30 * ui && my <= Ground + 4 * ui)
                    for (int c = Math.Max(0, (int)((mx - R) / Col)); c <= Math.Min(bank.Length - 1, (int)((mx + R) / Col)); c++)
                    {
                        float top = Ground - bank[c];
                        if (my < top - 22 * ui) continue;
                        float take = Math.Min(bank[c], 420 * ui * dt * (1 - Math.Abs(c * Col - mx) / R));
                        if (take > 0) { bank[c] -= take; removed += take; }
                    }
                foreach (KeyValuePair<IntPtr, Cap> kv in caps)
                {
                    Cap cap = kv.Value; Rectangle r = cap.Rect;
                    if (mx < r.Left - R || mx > r.Right + R || my < r.Top - CapMax - 24 * ui || my > r.Top + 10 * ui) continue;
                    for (int c = 0; c < cap.H.Length; c++)
                    {
                        float cx = r.Left + c * Col; if (Math.Abs(cx - mx) > R) continue;
                        float take = Math.Min(cap.H[c], 420 * ui * dt); cap.H[c] -= take; removed += take;
                    }
                }
                if (removed > 0.5f * ui)
                {
                    int n = Math.Min(6, 1 + (int)(removed / (3 * ui)));
                    for (int k = 0; k < n; k++)
                    {
                        Chunk ch = new Chunk(); ch.X = mx + (float)(rng.NextDouble() - 0.5) * 20 * ui; ch.Y = my - 4 * ui;
                        ch.VX = vxm * 0.35f + (float)(rng.NextDouble() - 0.5) * 120 * ui; ch.VY = -(120 + (float)rng.NextDouble() * 220) * ui;
                        ch.S = (2 + (float)rng.NextDouble() * 3.5f) * ui; ch.Life = 1.6f; chunks.Add(ch);
                    }
                    if (Sounds != null && t - lastCrunch > 240) { lastCrunch = t; Sounds.Crunch(); }
                }
            }
            // string lights: a nudge from the pointer makes them swing; a click changes their colours
            if (LightsTop || LightsBottom)
            {
                bool click = mouseDown && !wasDown;
                foreach (Bulb b in bulbs)
                {
                    float dx = mx - b.X, dy = my - (b.Y + 8 * ui);
                    if (inside && dx * dx + dy * dy < 18 * ui * 18 * ui)
                    {
                        if (lastMx >= 0) b.AngV += (mx - lastMx) * 0.012f;
                        if (click) { palette = (palette + 1) % PaletteOrder.Length; foreach (Bulb q in bulbs) q.C = rng.Next(16); lightsDirty = true; if (Sounds != null) Sounds.Chime(); click = false; }
                    }
                    b.AngV += -b.Ang * 22 * dt; b.AngV *= (float)Math.Pow(0.15, dt); b.Ang += b.AngV * dt;
                    if (Math.Abs(b.Ang) > 0.002f || Math.Abs(b.AngV) > 0.002f) lightsDirty = true;
                }
            }
            wasDown = mouseDown; lastMx = inside ? mx : -1; lastMouseY = my;

            // chunks of snow: thrown by the shovel, sliding off windows, tumbling off the screen edge
            for (int i = chunks.Count - 1; i >= 0; i--)
            {
                Chunk c = chunks[i]; c.Age += dt; c.VY += 520 * ui * dt; c.X += c.VX * dt; c.Y += c.VY * dt;
                if (c.Age > c.Life || c.Y > H + 20 * ui) chunks.RemoveAt(i);
            }
            if (chunks.Count > 400) chunks.RemoveRange(0, chunks.Count - 400);
            StepVehicle(t, dt);
            StepCritter(t, dt);
            StepTinies(t, dt);
        }

        // ---------------- the cursor trail: snow, bubbles or embers left behind as the pointer moves
        void StepTrail(float dt, float mx, float my, bool inside)
        {
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                Spark p = sparks[i]; p.Age += dt;
                if (CursorEffect == "snow") { p.X += (p.VX + (float)Math.Sin(p.Age * 3 + p.Ph) * 10 * ui) * dt; p.Y += p.VY * dt; }
                else { p.X += (p.VX + (float)Math.Sin(p.Age * 4 + p.Ph) * 8 * ui) * dt; p.Y += p.VY * dt; p.VY *= (float)Math.Pow(0.7, dt); }
                if (p.Age > p.Life) sparks.RemoveAt(i);
            }
            if (CursorEffect == "none" || !inside) { trailX = -1; return; }
            if (trailX < 0) { trailX = mx; trailY = my; return; }
            float moved = (float)Math.Sqrt((mx - trailX) * (mx - trailX) + (my - trailY) * (my - trailY));
            trailAcc += moved; trailX = mx; trailY = my;
            float every = CursorEffect == "bubbles" ? 14 * ui : 7 * ui;
            while (trailAcc > every && sparks.Count < 220)
            {
                trailAcc -= every;
                Spark p = new Spark(); p.X = mx + (float)(rng.NextDouble() - 0.5) * 10 * ui; p.Y = my + (float)(rng.NextDouble() - 0.5) * 10 * ui + 8 * ui; p.Ph = (float)rng.NextDouble() * 6.28f;
                if (CursorEffect == "snow") { p.VX = (float)(rng.NextDouble() - 0.5) * 20 * ui; p.VY = (22 + (float)rng.NextDouble() * 26) * ui; p.S = (1.2f + (float)rng.NextDouble() * 1.8f) * ui; p.Life = 1.6f; }
                else if (CursorEffect == "bubbles") { p.VX = (float)(rng.NextDouble() - 0.5) * 16 * ui; p.VY = -(30 + (float)rng.NextDouble() * 30) * ui; p.S = (3 + (float)rng.NextDouble() * 5) * ui; p.Life = 1.8f; }
                else { p.VX = (float)(rng.NextDouble() - 0.5) * 24 * ui; p.VY = -(40 + (float)rng.NextDouble() * 40) * ui; p.S = (1 + (float)rng.NextDouble() * 1.3f) * ui; p.Life = 1.1f + (float)rng.NextDouble() * 0.4f; }
                sparks.Add(p);
            }
            if (trailAcc > every) trailAcc = 0;
        }

        void DrawTrail(Graphics g)
        {
            if (sparks.Count == 0) return;
            using (SolidBrush b = new SolidBrush(Color.White)) using (Pen ring = new Pen(Color.White, Math.Max(1f, 1.1f * ui)))
                foreach (Spark p in sparks)
                {
                    float k = p.Age / p.Life, a = k < 0.15f ? k / 0.15f : 1 - (k - 0.15f) / 0.85f;
                    if (CursorEffect == "snow") { b.Color = Color.FromArgb(Alpha.Clamp(240 * a), 248, 248, 255); g.FillEllipse(b, p.X - p.S, p.Y - p.S, p.S * 2, p.S * 2); }
                    else if (CursorEffect == "bubbles")
                    {
                        float s = p.S * (k > 0.9f ? 1 + (k - 0.9f) * 6 : 1);   // a little pop at the end
                        ring.Color = Color.FromArgb(Alpha.Clamp(200 * a), 205, 224, 255); g.DrawEllipse(ring, p.X - s, p.Y - s, s * 2, s * 2);
                        b.Color = Color.FromArgb(Alpha.Clamp(40 * a), 205, 224, 255); g.FillEllipse(b, p.X - s, p.Y - s, s * 2, s * 2);
                        b.Color = Color.FromArgb(Alpha.Clamp(210 * a), 255, 255, 255); g.FillEllipse(b, p.X - s * 0.55f, p.Y - s * 0.6f, s * 0.45f, s * 0.4f);
                    }
                    else
                    {
                        float fl = 0.7f + 0.3f * (float)Math.Sin(p.Age * 30 + p.Ph * 5);
                        GlowSprite.Draw(g, p.X, p.Y, p.S * 6, 255, 150, 60, 0.55f * a * fl);
                        GlowSprite.Draw(g, p.X, p.Y, p.S * 1.6f, 255, 220, 150, a * fl);
                    }
                }
        }

        bool NearSnow(float x, float y)
        {
            int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(x / Col)));
            if (Pile && bank[c] > 3 * ui && y >= Ground - bank[c] - 24 * ui && y <= Ground + 4 * ui) return true;
            foreach (Cap cap in caps.Values)
            {
                Rectangle r = cap.Rect; if (x < r.Left || x >= r.Right || y < r.Top - CapMax - 24 * ui || y > r.Top + 8 * ui) continue;
                int k = (int)((x - r.Left) / Col); if (k >= 0 && k < cap.H.Length && cap.H[k] > 3 * ui) return true;
            }
            return false;
        }

        void StepMouseGestures(double t, float dt, float mx, float my, bool inside, bool down)
        {
            mouseTrail.Enqueue(new float[] { (float)t, mx, my }); while (mouseTrail.Count > 0 && t - mouseTrail.Peek()[0] > 120) mouseTrail.Dequeue();
            // shake the mouse quickly from side to side: a short blizzard
            if (Blizzard && inside && lastMx >= 0)
            {
                float vxm = (mx - lastMx) / Math.Max(dt, 0.001f); int dir = vxm > 900 * ui ? 1 : vxm < -900 * ui ? -1 : 0;
                if (dir != 0 && dir != lastDir) { reversals.Add(t); lastDir = dir; }
                reversals.RemoveAll(delegate (double r) { return t - r > 1100; });
                if (reversals.Count >= 5) { reversals.Clear(); blizzardUntil = t + 9000; if (!blizzardOn) { blizzardOn = true; Configure(); } }
            }
            if (blizzardOn && t > blizzardUntil) { blizzardOn = false; Configure(); }
            // pressing: shovel if you sweep, roll a snowball if you hold still on the snow
            if (down && !wasDown && inside && !Aiming && !Placing && !HoverGrab && held == null && SetupItem == "" && controlled == null) { pressMode = 1; pressAt = t; pressX = mx; pressY = my; pressOnSnow = NearSnow(mx, my); ballR = 0; }
            if (down && pressMode == 1)
            {
                if (Math.Abs(mx - pressX) > 8 * ui || Math.Abs(my - pressY) > 8 * ui) pressMode = 2;
                else if (Snowballs && pressOnSnow && t - pressAt > 350) { pressMode = 3; ballR = 3 * ui; }
            }
            if (down && pressMode == 3 && ballR < 14 * ui && NearSnow(pressX, pressY))   // the ball grows, taking snow from under it
            {
                float grow = 7 * ui * dt; ballR = Math.Min(14 * ui, ballR + grow);
                int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(pressX / Col)));
                for (int k = Math.Max(0, c - 3); k <= Math.Min(bank.Length - 1, c + 3); k++) bank[k] = Math.Max(0, bank[k] - grow * 1.2f);
            }
            if (!down && wasDown && pressMode == 3 && ballR > 2 * ui)   // let go: throw it the way the mouse was moving
            {
                float[] first = mouseTrail.Peek(); float span = Math.Max(0.03f, (float)(t - first[0]) / 1000f);
                Ball b = new Ball(); b.X = mx; b.Y = my; b.R = ballR; b.VX = (mx - first[1]) / span; b.VY = (my - first[2]) / span;
                float sp = (float)Math.Sqrt(b.VX * b.VX + b.VY * b.VY), max = 2600 * ui; if (sp > max) { b.VX *= max / sp; b.VY *= max / sp; }
                if (BuildSnowman && sp < 250 * ui) PlaceOrStack(mx, my, ballR); else balls.Add(b);
                if (Sounds != null) Sounds.Crunch();
            }
            if (!down) pressMode = 0;
            for (int i = balls.Count - 1; i >= 0; i--)   // snowballs in flight
            {
                if (StepFunBall(balls[i], dt)) { balls.RemoveAt(i); continue; }
                if (balls[i].Kind == 3) continue;
                Ball b = balls[i]; b.VY += (b.Small ? 520 : 900) * ui * dt; b.X += b.VX * dt; b.Y += b.VY * dt;
                bool hit = false;
                for (int k = 0; k < wins.Count && !hit && b.Kind < 4; k++)   // cannon shots and mortar shells fly past windows
                {
                    Rectangle r = wins[k].Rect;
                    if (b.X >= r.Left && b.X < r.Right && b.Y >= r.Top && b.Y < r.Bottom)
                    {
                        Splat sp = new Splat(); sp.H = wins[k].Hwnd; sp.RX = b.X - r.Left; sp.RY = b.Y - r.Top; sp.R = b.R; sp.Seed = rng.Next(); splats.Add(sp);
                        Burst(b.X, b.Y, b.R, -b.VX * 0.15f); hit = true;
                    }
                }
                int cc = Math.Max(0, Math.Min(bank.Length - 1, (int)(b.X / Col)));
                if (!hit && b.X >= 0 && b.X < W && b.Y >= Ground - (Pile ? bank[cc] : 0)) { if (Pile) for (int k = Math.Max(0, cc - 2); k <= Math.Min(bank.Length - 1, cc + 2); k++) bank[k] = Math.Min(BankMax, bank[k] + b.R * 0.5f); Burst(b.X, b.Y, b.R * 0.7f, 0); hit = true; }
                if (hit || b.Y > H + 50 * ui || b.X < -200 * ui || b.X > W + 200 * ui) balls.RemoveAt(i);
            }
            for (int i = splats.Count - 1; i >= 0; i--)
            {
                Splat sp = splats[i]; sp.Age += dt; if (sp.Age > 1.2f) sp.RY += 9 * ui * dt;   // slides down the window
                if (sp.Age > 7 || wins.Find(delegate (SnowWindow w2) { return w2.Hwnd == sp.H; }) == null) splats.RemoveAt(i);
            }
            if (splats.Count > 40) splats.RemoveRange(0, splats.Count - 40);
        }

        void Burst(float x, float y, float r, float vx)
        {
            for (int k = 0; k < 10; k++)
            {
                Chunk ch = new Chunk(); double a = rng.NextDouble() * 6.283; float sp = (60 + (float)rng.NextDouble() * 140) * ui;
                ch.X = x; ch.Y = y; ch.VX = (float)Math.Cos(a) * sp + vx; ch.VY = (float)Math.Sin(a) * sp - 60 * ui; ch.S = (1.5f + (float)rng.NextDouble() * r * 0.25f); ch.Life = 0.9f; chunks.Add(ch);
            }
        }

        // ---------------- characters: a snowman, a fox, a deer and a penguin take turns
        Bitmap CritterSprite(int kind, bool flip, out int feet)
        {
            string style = VehicleStyle == "silhouette" ? "soft" : "detailed", key = CritterNames[kind] + "-" + style + (flip ? "-f" : "");
            Bitmap b;
            if (!critterSprites.TryGetValue(key, out b))
            {
                string file = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "snow"), "char-" + CritterNames[kind] + "-" + style + ".png");
                if (!File.Exists(file)) file = Path.Combine("snow", "char-" + CritterNames[kind] + "-" + style + ".png");
                try { using (Image src = Image.FromFile(file)) b = new Bitmap(src); if (flip) b.RotateFlip(RotateFlipType.RotateNoneFlipX); } catch { b = null; }
                int lowest = 0;
                if (b != null) for (int y = b.Height - 1; y >= 0 && lowest == 0; y--) for (int x = 0; x < b.Width; x += 2) if (b.GetPixel(x, y).A > 200) { lowest = y; break; }
                critterSprites[key] = b; critterFeet[key] = lowest > 0 ? lowest : (b != null ? b.Height - 1 : 0);
            }
            feet = critterFeet[key]; return b;
        }
        float CritterScale { get { return (0.4f + 0.5f * CharSize) * ui; } }
        double CritterGap() { return CharWhen == "rare" ? (10 + rng.NextDouble() * 10) * 60000 : CharWhen == "often" ? (60 + rng.NextDouble() * 60) * 1000 : (3 + rng.NextDouble() * 3) * 60000; }
        public void SpawnCritter(double t, int kind)
        {
            Critter c = new Critter(); c.Kind = kind; c.Born = t; c.Scale = CritterScale;
            bool fromLeft = rng.NextDouble() < 0.5; c.Dir = fromLeft ? 1 : -1;
            if (kind == 0) { c.X = W * (0.15f + (float)rng.NextDouble() * 0.7f); c.Until = t + 30000; }   // the snowman stands in one spot
            else { c.X = fromLeft ? -120 * ui : W + 120 * ui; c.Speed = (kind == 1 ? 75 : kind == 2 ? 34 : 30) * ui; c.Until = t + 600000; c.NextStop = t + 5000 + rng.NextDouble() * 4000; c.NextSlide = t + 4000 + rng.NextDouble() * 3000; }
            critter = c;
        }
        void StepCritter(double t, float dt)
        {
            if (!SnowEnabled) { critter = null; return; }
            bool any = false; foreach (bool b in CharsOn) any |= b;
            if (critter == null)
            {
                if (nextCritter < 0) nextCritter = t + 25000 + rng.NextDouble() * 20000;
                if (any && t > nextCritter && !vActive)
                {
                    List<int> kinds = new List<int>(); for (int k = 0; k < 4; k++) if (CharsOn[k]) kinds.Add(k);
                    SpawnCritter(t, kinds[rng.Next(kinds.Count)]); nextCritter = t + CritterGap();
                }
            }
            for (int i = prints.Count - 1; i >= 0; i--) { prints[i][2] += dt; if (prints[i][2] > 10) prints.RemoveAt(i); }
            Critter c = critter; if (c == null) return;
            if (!CharsOn[c.Kind]) { critter = null; return; }
            if (c.Kind == 0) { if (t > c.Until + 2500) critter = null; return; }
            float speed = c.Speed;
            if (c.Kind == 2)   // the deer stops now and then to look around
            {
                if (t > c.NextStop && c.StopUntil < t) { c.StopUntil = t + 2500; c.NextStop = t + 7000 + rng.NextDouble() * 5000; }
                if (t < c.StopUntil) speed = 0;
            }
            if (c.Kind == 3)   // the penguin waddles, then slides on its belly
            {
                if (t > c.NextSlide && c.SlideUntil < t) { c.SlideUntil = t + 1600; c.NextSlide = t + 6000 + rng.NextDouble() * 4000; }
                if (t < c.SlideUntil) { float k = (float)((c.SlideUntil - t) / 1600.0); speed = 30 * ui + 170 * ui * k; c.Angle += ((c.Dir > 0 ? 80 : -80) - c.Angle) * Math.Min(1, dt * 8); }
                else c.Angle += ((float)Math.Sin(t / 160) * 7 - c.Angle) * Math.Min(1, dt * 10);
            }
            float before = c.X; c.X += c.Dir * speed * dt;
            if (c.Kind == 1 && Pile && (int)(c.X / (22 * ui)) != (int)(before / (22 * ui)))   // the fox leaves paw prints
            { int col = Math.Max(0, Math.Min(bank.Length - 1, (int)(c.X / Col))); if (bank[col] > 2 * ui) prints.Add(new float[] { c.X, Ground - bank[col] + 1.5f * ui, 0 }); }
            if (c.X < -200 * ui || c.X > W + 200 * ui) critter = null;
        }
        void DrawCritter(Graphics g, double t)
        {
            using (SolidBrush pb = new SolidBrush(Color.White))
                foreach (float[] p in prints) { pb.Color = Color.FromArgb(Alpha.Clamp(110 * (1 - p[2] / 10)), 150, 140, 180); g.FillEllipse(pb, p[0] - 2 * ui, p[1] - 1 * ui, 4 * ui, 2.4f * ui); }
            Critter c = critter; if (c == null) return;
            int feet; Bitmap sp = CritterSprite(c.Kind, c.Kind != 0 && c.Dir > 0, out feet); if (sp == null) return;
            int col = Math.Max(0, Math.Min(bank.Length - 1, (int)(c.X / Col)));
            float groundY = Ground - (Pile ? bank[col] : 0) + 2 * ui, sc = c.Scale;
            if (Covered(c.X, groundY - 6 * ui, wins.Count)) return;
            float grow = 1, angle = c.Angle, bob = 0;
            if (c.Kind == 0)   // the snowman rises out of the snow, waves, and later sinks back
            {
                double age = t - c.Born; grow = (float)Math.Min(1, age / 2500.0); if (t > c.Until) grow = (float)Math.Max(0, 1 - (t - c.Until) / 2500.0);
                angle = (float)Math.Sin(t / 700) * 3;
            }
            else if (c.Kind == 1) bob = Math.Abs((float)Math.Sin(t / 75)) * 2.5f * ui;
            else if (c.Kind == 2) bob = c.StopUntil > t ? 0 : Math.Abs((float)Math.Sin(t / 160)) * 1.5f * ui;
            if (grow <= 0.01f) return;
            GraphicsState st = g.Save();
            g.TranslateTransform(c.X, groundY - bob); g.RotateTransform(angle);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            float w = sp.Width * sc, h = feet * sc * grow;
            g.DrawImage(sp, new RectangleF(-w / 2, -h, w, h), new RectangleF(0, 0, sp.Width, feet), GraphicsUnit.Pixel);
            g.Restore(st);
        }

        // ---------------- tiny snowmen on top of windows, and the Yeti
        public bool WinSnowmen = true, Yeti = true; public int WinSnowmenMax = 3; public string YetiWhen = "sometimes";
        class Tiny { public IntPtr H; public float RX, Dir = 1, Build, Wobble, PrintAcc, Fort, LastX, LastY; public int State, Team, Hp = 3, FortHp; public double NextAct, ThrowAt, WalkUntil, DuckUntil; public object Target; }
        readonly List<Tiny> tinies = new List<Tiny>();
        class Foot { public IntPtr H; public float RX, Age; }
        readonly List<Foot> feetPrints = new List<Foot>();
        class YetiState { public IntPtr H; public float RX, Dir, X, Y, VY, Flinch; public bool Falling, Roared; public int State, Hits, Move; public double Born, LastStomp, StateUntil, MoveT, NextMove; }
        YetiState yeti; double nextTiny = -1, nextYeti = -1;
        public int TinyCount { get { return tinies.Count; } }
        public bool YetiActive { get { return yeti != null; } }
        float TinyScale { get { return (0.28f + 0.55f * CharSize) * ui; } }   // the character size setting: about 40 to 115 px tall, 85 px by default    // the sprites are drawn at twice size, so this is about 25 to 40 px tall
        float YetiScale { get { return (0.32f + 0.25f * VehicleSize) * ui; } }

        Bitmap Art(string name)
        {
            string style = VehicleStyle == "silhouette" ? "soft" : "detailed", key = name + "-" + style;
            Bitmap b;
            if (!critterSprites.TryGetValue(key, out b))
            {
                string file = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "snow"), key + ".png");
                if (!File.Exists(file)) file = Path.Combine("snow", key + ".png");
                try { using (Image src = Image.FromFile(file)) b = new Bitmap(src); } catch { b = null; }
                critterSprites[key] = b;
            }
            return b;
        }
        SnowWindow WinOf(IntPtr h, out int idx) { for (int k = 0; k < wins.Count; k++) if (wins[k].Hwnd == h) { idx = k; return wins[k]; } idx = -1; return null; }
        float CapAt(IntPtr h, float rx) { Cap cap; if (!caps.TryGetValue(h, out cap)) return 0; int c = (int)(rx / Col); return c >= 0 && c < cap.H.Length ? cap.H[c] : 0; }
        PointF TinyFeet(Tiny m, SnowWindow w) { return new PointF(w.Rect.Left + m.RX, w.Rect.Top - CapAt(m.H, m.RX) + 1 * ui); }

        void StepTinies(double t, float dt)
        {
            if (!SnowEnabled || !WinSnowmen) { tinies.Clear(); feetPrints.Clear(); }
            else
            {
                if (nextTiny < 0) nextTiny = t + 8000;
                // new snowmen build themselves where there's enough snow on a window
                if (tinies.Count < WinSnowmenMax && t > nextTiny)
                {
                    nextTiny = t + 5000 + rng.NextDouble() * 5000;
                    List<Cap> good = new List<Cap>(); List<IntPtr> goodH = new List<IntPtr>();
                    foreach (KeyValuePair<IntPtr, Cap> kv in caps) if (kv.Value.Rect.Width > 160 * ui) { good.Add(kv.Value); goodH.Add(kv.Key); }
                    if (good.Count > 0)
                    {
                        int pick = rng.Next(good.Count); Cap cap = good[pick]; IntPtr h = goodH[pick]; int idx; SnowWindow w = WinOf(h, out idx);
                        for (int tries = 0; tries < 12 && w != null; tries++)
                        {
                            int c = 4 + rng.Next(Math.Max(1, cap.H.Length - 8)); float rx = c * Col;
                            if (cap.H[c] < 4 * ui || Covered(w.Rect.Left + rx, w.Rect.Top - 2, idx)) continue;
                            bool crowded = false; foreach (Tiny o in tinies) if (o.H == h && Math.Abs(o.RX - rx) < 40 * ui) crowded = true;
                            if (crowded) continue;
                            Tiny m = new Tiny(); m.H = h; m.RX = rx; m.Dir = rng.NextDouble() < 0.5 ? -1 : 1; tinies.Add(m); break;
                        }
                    }
                }
            }
            for (int i = tinies.Count - 1; i >= 0; i--)
            {
                Tiny m = tinies[i]; int idx; SnowWindow w = WinOf(m.H, out idx);
                if (w == null || !caps.ContainsKey(m.H)) { TumbleDown(m, w); tinies.RemoveAt(i); continue; }   // window moved or closed: down to the snowbank it goes
                { PointF lf = TinyFeet(m, w); m.LastX = lf.X; m.LastY = lf.Y; }
                m.Wobble *= (float)Math.Pow(0.04, dt);
                if (m.State == 0)   // building itself from the snow under it
                {
                    m.Build += dt / 6f; Cap cap = caps[m.H]; int c = (int)(m.RX / Col);
                    for (int k = Math.Max(0, c - 2); k <= Math.Min(cap.H.Length - 1, c + 2); k++) cap.H[k] = Math.Max(1.5f * ui, cap.H[k] - 0.6f * ui * dt);
                    if (m.Build >= 1) { m.Build = 1; m.State = 1; m.NextAct = t + 1000 + rng.NextDouble() * 2000; }
                    continue;
                }
                if (m.State == 2)   // arm up, about to throw
                {
                    if (t > m.ThrowAt)
                    {
                        { PointF a = TinyFeet(m, w); LaunchFrom(a.X + m.Dir * 8 * ui, a.Y - 140 * TinyScale * 0.75f, m.Target, m, 2.6f * ui, 350); }
                        m.State = 1; m.NextAct = t + 1500 + rng.NextDouble() * 2500;
                    }
                    continue;
                }
                if (FunOverride(m, w, t, dt)) continue;
                if (t < m.WalkUntil)   // strolling along the top, leaving footprints
                {
                    float before = m.RX; m.RX += m.Dir * 12 * ui * dt;
                    if (m.RX < 10 * ui || m.RX > w.Rect.Width - 10 * ui) { m.Dir = -m.Dir; m.RX = Math.Max(10 * ui, Math.Min(w.Rect.Width - 10 * ui, m.RX)); }
                    m.PrintAcc += Math.Abs(m.RX - before);
                    if (m.PrintAcc > 6 * ui) { m.PrintAcc = 0; Foot f = new Foot(); f.H = m.H; f.RX = m.RX; feetPrints.Add(f); }
                }
                else if (t > m.NextAct)
                {
                    double roll = rng.NextDouble();
                    Tiny target = null;
                    foreach (Tiny o in tinies)
                    {
                        if (o == m || o.State == 0) continue; int oi; SnowWindow ow = WinOf(o.H, out oi); if (ow == null) continue;
                        float d = Math.Abs(ow.Rect.Left + o.RX - (w.Rect.Left + m.RX)); if (d > 60 * ui && (target == null || rng.NextDouble() < 0.5)) target = o;
                    }
                    if (target != null && roll < 0.45) { m.State = 2; m.Target = target; m.ThrowAt = t + 500; int tw2; SnowWindow tw = WinOf(target.H, out tw2); m.Dir = tw != null && tw.Rect.Left + target.RX < w.Rect.Left + m.RX ? -1 : 1; }
                    else if (roll < 0.8) { m.WalkUntil = t + 2000 + rng.NextDouble() * 3000; if (rng.NextDouble() < 0.5) m.Dir = -m.Dir; }
                    m.NextAct = t + 2000 + rng.NextDouble() * 3000;
                }
            }
            for (int i = feetPrints.Count - 1; i >= 0; i--) { feetPrints[i].Age += dt; int fi; if (feetPrints[i].Age > 12 || WinOf(feetPrints[i].H, out fi) == null) feetPrints.RemoveAt(i); }
            StepBigYeti(t, dt);
        }

        void StepYeti(double t, float dt)
        {
            if (!SnowEnabled || !Yeti) { yeti = null; return; }
            if (nextYeti < 0) nextYeti = t + 90000 + rng.NextDouble() * 60000;
            if (yeti == null && t > nextYeti)
            {
                nextYeti = t + (YetiWhen == "rare" ? (10 + rng.NextDouble() * 10) * 60000 : YetiWhen == "often" ? (60 + rng.NextDouble() * 60) * 1000 : (3 + rng.NextDouble() * 3) * 60000);
                IntPtr pick = IntPtr.Zero;
                foreach (Tiny m in tinies) if (m.State != 0) { pick = m.H; break; }   // it heads for a window with snowmen on it
                if (pick == IntPtr.Zero) foreach (KeyValuePair<IntPtr, Cap> kv in caps) if (kv.Value.Rect.Width > 300 * ui) { pick = kv.Key; break; }
                int idx; SnowWindow w = pick == IntPtr.Zero ? null : WinOf(pick, out idx);
                if (w != null) { yeti = new YetiState(); yeti.H = pick; yeti.Dir = rng.NextDouble() < 0.5 ? 1 : -1; yeti.RX = yeti.Dir > 0 ? 0 : w.Rect.Width; yeti.Born = t; }
            }
            if (yeti == null) return;
            YetiState y = yeti;
            if (y.Falling) { y.VY += 900 * ui * dt; y.Y += y.VY * dt; y.X += y.Dir * 60 * ui * dt; if (y.Y > H + 200 * ui) yeti = null; return; }
            int wi; SnowWindow win = WinOf(y.H, out wi);
            if (win == null) { yeti = null; return; }
            y.RX += y.Dir * 45 * ui * dt;
            if (t - y.LastStomp > 550)   // stomp: snow puffs up, and any snowman close by goes poof
            {
                y.LastStomp = t; float fx = win.Rect.Left + y.RX, fy = win.Rect.Top - CapAt(y.H, y.RX);
                for (int k = 0; k < 4; k++) { Chunk ch = new Chunk(); ch.X = fx + (float)(rng.NextDouble() - 0.5) * 30 * ui; ch.Y = fy; ch.VX = (float)(rng.NextDouble() - 0.5) * 80 * ui; ch.VY = -(40 + (float)rng.NextDouble() * 60) * ui; ch.S = (1.5f + (float)rng.NextDouble() * 2) * ui; ch.Life = 0.7f; chunks.Add(ch); }
                for (int i = tinies.Count - 1; i >= 0; i--)
                {
                    Tiny m = tinies[i]; if (m.H != y.H || Math.Abs(m.RX - y.RX) > 26 * ui) continue;
                    PointF f = TinyFeet(m, win); Burst(f.X, f.Y - 12 * ui, 10 * ui, y.Dir * 80 * ui); Burst(f.X, f.Y - 6 * ui, 8 * ui, 0); tinies.RemoveAt(i);
                }
            }
            if (y.RX < -10 * ui || y.RX > win.Rect.Width + 10 * ui)   // off the end: it hops down and away
            { y.Falling = true; y.X = win.Rect.Left + y.RX; y.Y = win.Rect.Top - CapAt(y.H, Math.Max(0, Math.Min(win.Rect.Width - 1, y.RX))); y.VY = -220 * ui; }
        }

        void DrawTinies(Graphics g, double t)
        {
            using (SolidBrush pb = new SolidBrush(Color.White))
                foreach (Foot f in feetPrints)
                {
                    int fi; SnowWindow w = WinOf(f.H, out fi); if (w == null) continue;
                    float x = w.Rect.Left + f.RX, y = w.Rect.Top - CapAt(f.H, f.RX) + 1 * ui; if (Covered(x, w.Rect.Top - 2, fi)) continue;
                    pb.Color = Color.FromArgb(Alpha.Clamp(120 * (1 - f.Age / 12)), 160, 156, 196); g.FillEllipse(pb, x - 1.6f * ui, y - 0.8f * ui, 3.2f * ui, 1.8f * ui);
                }
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            foreach (Tiny m in tinies)
            {
                int idx; SnowWindow w = WinOf(m.H, out idx); if (w == null) continue;
                PointF f = TinyFeet(m, w); if (Covered(f.X, w.Rect.Top - 2, idx)) continue;
                string frame = m.State == 2 ? "tiny-throw" : m.Build < 0.4f ? "tiny-1" : m.Build < 0.75f ? "tiny-2" : "tiny-3";
                if (NightCamp) continue;
                Bitmap sp = TinySprite(frame, m); if (sp == null) continue;
                float duck = t < m.DuckUntil && m.Fort > 0.6f ? 140 * TinyScale * 0.55f : 0;
                float sc = ArtScale("tiny", TinyScale), hop = t < m.WalkUntil ? Math.Abs((float)Math.Sin(t / 110)) * 1.4f * ui : 0;
                float grow = m.State == 0 ? 0.55f + 0.45f * (m.Build % 0.34f) / 0.34f : 1;   // each ball rolls up to size
                GraphicsState st = g.Save();
                g.SetClip(new RectangleF(f.X - 80 * ui, f.Y - 300 * ui, 160 * ui, 300 * ui));
                g.InterpolationMode = ArtStyle == "pixel" ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
                g.TranslateTransform(f.X, f.Y - hop + duck); g.RotateTransform((float)Math.Sin(t / 40) * 14 * m.Wobble);
                if (m.Dir < 0) g.ScaleTransform(-1, 1);
                float wdt = sp.Width * sc, hgt = sp.Height * sc;
                g.DrawImage(sp, new RectangleF(-wdt / 2, -hgt * (m.State == 0 ? grow : 1), wdt, hgt * (m.State == 0 ? grow : 1)));
                g.Restore(st);
                DrawFort(g, m, f.X + m.Dir * 4 * ui, f.Y);
            }
            DrawBigYeti(g, t);
        }

        // ---------------- your own snowman, icicles, frost, raindrops on windows, fireflies, and the advent door
        public bool BuildSnowman = true, Icicles = true, Frost = true, FrostScreen = true, RainEnabled, RainDrops = true, RainScreen = true, FirefliesEnabled;
        public IntPtr Foreground;            // the window in use: no frost or raindrops on it
        public int AdventDay;                // 1-24 while today's door is waiting on the snowbank
        public bool AdventClicked; public PointF AdventAt;
        class Built { public IntPtr H; public float X, RX; public List<float> R = new List<float>(); }   // on the bank (H = zero) or on a window top
        readonly List<Built> built = new List<Built>();
        class Icicle { public float RX, Len, Max; public double NextDrip; }
        class Pane { public Rectangle Rect; public double Still, IceUntil; public float[] Frost = new float[4]; public List<Icicle> Ice = new List<Icicle>(); public List<float[]> Drops = new List<float[]>(); }   // drops: rx, ry, size, slide speed, trail
        readonly Dictionary<IntPtr, Pane> panes = new Dictionary<IntPtr, Pane>();
        float[] ffx = new float[0], ffy, ffvx, ffvy, ffph;
        readonly List<float[]> screenDrops = new List<float[]>();   // x, y, size, age
        Bitmap frostCorner; readonly Dictionary<int, Bitmap> frostLevels = new Dictionary<int, Bitmap>();

        public bool Busy2 { get { return RainEnabled || FirefliesEnabled; } }

        void PlaceOrStack(float x, float y, float r)
        {
            // drop it gently: on top of a snowman being built nearby, or as a new base on the snow
            foreach (Built b in built)
            {
                float bx = b.H == IntPtr.Zero ? b.X : BuiltX(b); if (float.IsNaN(bx) || b.R.Count >= 3 || Math.Abs(bx - x) > 26 * ui) continue;
                b.R.Add(Math.Min(r, b.R[b.R.Count - 1] * 0.82f)); return;
            }
            Built nb = new Built(); nb.R.Add(Math.Max(r, 8 * ui));
            IntPtr host = IntPtr.Zero;
            foreach (KeyValuePair<IntPtr, Cap> kv in caps) { Rectangle cr = kv.Value.Rect; if (x >= cr.Left && x < cr.Right && Math.Abs(y - cr.Top) < 40 * ui) { host = kv.Key; nb.RX = x - cr.Left; } }
            nb.H = host; nb.X = x; built.Add(nb);
            if (built.Count > 6) built.RemoveAt(0);
        }
        float BuiltX(Built b) { int i; SnowWindow w = WinOf(b.H, out i); return w == null ? float.NaN : w.Rect.Left + b.RX; }

        void StepExtras(double t, float dt, float mx, float my, bool inside, bool down, bool pressStart)
        {
            // built snowmen on windows go when the window moves or closes
            built.RemoveAll(delegate (Built b) { return b.H != IntPtr.Zero && (!caps.ContainsKey(b.H) || float.IsNaN(BuiltX(b))); });
            // panes: every window's frost, icicles and raindrops
            List<IntPtr> seen = new List<IntPtr>();
            for (int k = 0; k < wins.Count; k++)
            {
                SnowWindow w = wins[k]; seen.Add(w.Hwnd); Pane p;
                if (!panes.TryGetValue(w.Hwnd, out p) || (p.Rect != w.Rect && !(t < NudgeUntil && Math.Abs(p.Rect.X - w.Rect.X) <= 10 && Math.Abs(p.Rect.Y - w.Rect.Y) <= 10 && p.Rect.Size == w.Rect.Size)))
                {
                    if (p != null) foreach (Icicle ic in p.Ice) { Chunk ch = new Chunk(); ch.X = p.Rect.Left + ic.RX; ch.Y = p.Rect.Bottom + ic.Len * 0.5f; ch.VY = 60 * ui; ch.S = 2 * ui; ch.Life = 1.2f; chunks.Add(ch); }
                    p = new Pane(); p.Rect = w.Rect; p.Still = t; panes[w.Hwnd] = p;
                }
                bool active = w.Hwnd == Foreground;
                float idle = (float)((t - p.Still) / 1000);
                for (int c = 0; c < 4; c++) p.Frost[c] = active || !Frost || !SnowEnabled || Theme != "winter" ? Math.Max(0, p.Frost[c] - dt * 2) : Math.Min(1, p.Frost[c] + (idle > 90 ? dt / 120f : 0));
                if (Icicles && SnowEnabled && Theme == "winter" && idle > 120 && p.Ice.Count < Math.Max(2, w.Rect.Width / (int)(44 * ui)) && rng.NextDouble() < dt * 0.05)
                { Icicle ic = new Icicle(); ic.RX = 14 * ui + (float)rng.NextDouble() * (w.Rect.Width - 28 * ui); ic.Max = (8 + (float)rng.NextDouble() * 18) * ui; ic.NextDrip = t + 4000 + rng.NextDouble() * 8000; p.Ice.Add(ic); }
                foreach (Icicle ic in p.Ice)
                {
                    ic.Len = Math.Min(ic.Max, ic.Len + dt * 0.1f * ui);
                    if (t > ic.NextDrip && ic.Len > 6 * ui) { ic.NextDrip = t + 5000 + rng.NextDouble() * 9000; Chunk ch = new Chunk(); ch.X = w.Rect.Left + ic.RX; ch.Y = w.Rect.Bottom + ic.Len; ch.VY = 20 * ui; ch.S = 1.4f * ui; ch.Life = 1.4f; chunks.Add(ch); }
                }
                if (!Icicles || !SnowEnabled || Theme != "winter") p.Ice.Clear();   // (no icicles in the desert)
                // raindrops gather near the edges of windows you're not using, then run down
                if (RainEnabled && RainDrops && !active)
                {
                    if (rng.NextDouble() < dt * 6 && p.Drops.Count < 70)
                    {
                        float edge = 110 * ui, rx = rng.NextDouble() < 0.5 ? (float)rng.NextDouble() * edge : w.Rect.Width - (float)rng.NextDouble() * edge;
                        p.Drops.Add(new float[] { rx, 34 * ui + (float)rng.NextDouble() * (w.Rect.Height - 50 * ui), (2 + (float)rng.NextDouble() * 3.5f) * ui, 0, 0 });
                    }
                    for (int i = p.Drops.Count - 1; i >= 0; i--)
                    {
                        float[] dr = p.Drops[i];
                        if (dr[3] == 0 && dr[2] > 4 * ui && rng.NextDouble() < dt * 0.25) dr[3] = (30 + (float)rng.NextDouble() * 50) * ui;   // big drops start to run
                        if (dr[3] > 0) { dr[1] += dr[3] * dt; dr[4] = Math.Min(60 * ui, dr[4] + dr[3] * dt); }
                        if (dr[1] > w.Rect.Height - 6 * ui) p.Drops.RemoveAt(i);
                    }
                }
                else p.Drops.Clear();
            }
            List<IntPtr> goneP = new List<IntPtr>(); foreach (IntPtr h in panes.Keys) if (!seen.Contains(h)) goneP.Add(h); foreach (IntPtr h in goneP) panes.Remove(h);
            // pressing: snap an icicle, or open the advent door
            if (pressStart && inside)
            {
                if (AdventDay > 0 && Math.Abs(mx - AdventAt.X) < 22 * ui && my > AdventAt.Y - 46 * ui && my < AdventAt.Y + 4 * ui) { AdventClicked = true; pressMode = 0; }
                foreach (KeyValuePair<IntPtr, Pane> kv in panes)
                    for (int i = kv.Value.Ice.Count - 1; i >= 0; i--)
                    {
                        Icicle ic = kv.Value.Ice[i]; float x = kv.Value.Rect.Left + ic.RX, y = kv.Value.Rect.Bottom;
                        if (Math.Abs(mx - x) < 6 * ui && my > y - 2 * ui && my < y + ic.Len + 4 * ui)
                        {
                            Chunk ch = new Chunk(); ch.X = x; ch.Y = y + ic.Len * 0.5f; ch.VY = 40 * ui; ch.VX = (float)(rng.NextDouble() - 0.5) * 30 * ui; ch.S = 2.5f * ui; ch.Life = 1.5f; chunks.Add(ch);
                            kv.Value.Ice.RemoveAt(i); if (Sounds != null) Sounds.Chime(); pressMode = 0;
                        }
                    }
            }
            // wiping frost away: hold the button and sweep over a frosty corner
            if (down && pressMode == 2)
                foreach (Pane p in panes.Values)
                {
                    Rectangle r = p.Rect; PointF[] cs = { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom), new PointF(r.Right, r.Bottom) };
                    for (int c = 0; c < 4; c++) if (p.Frost[c] > 0 && Math.Abs(mx - cs[c].X) < 80 * ui && Math.Abs(my - cs[c].Y) < 80 * ui) p.Frost[c] = Math.Max(0, p.Frost[c] - dt * 3);
                }
            // fireflies over the desktop
            int wantF = FirefliesEnabled ? 34 : 0;
            if (ffx.Length != wantF) { ffx = new float[wantF]; ffy = new float[wantF]; ffvx = new float[wantF]; ffvy = new float[wantF]; ffph = new float[wantF]; for (int i = 0; i < wantF; i++) { ffx[i] = (float)rng.NextDouble() * W; ffy[i] = H * 0.2f + (float)rng.NextDouble() * (Ground - H * 0.2f); ffph[i] = (float)rng.NextDouble() * 6.28f; } }
            for (int i = 0; i < ffx.Length; i++)
            {
                ffvx[i] = Math.Max(-18 * ui, Math.Min(18 * ui, ffvx[i] + (float)(rng.NextDouble() - 0.5) * 40 * ui * dt)); ffvy[i] = Math.Max(-12 * ui, Math.Min(12 * ui, ffvy[i] + (float)(rng.NextDouble() - 0.5) * 30 * ui * dt));
                ffx[i] += ffvx[i] * dt; ffy[i] += ffvy[i] * dt;
                if (ffx[i] < 0 || ffx[i] > W) ffvx[i] = -ffvx[i]; if (ffy[i] < H * 0.15f || ffy[i] > Ground - 10 * ui) ffvy[i] = -ffvy[i];
            }
            // a few faint drops across the whole screen while it rains
            if (RainEnabled && RainScreen && screenDrops.Count < 26 && rng.NextDouble() < dt * 1.5) screenDrops.Add(new float[] { (float)rng.NextDouble() * W, (float)rng.NextDouble() * H, (1.6f + (float)rng.NextDouble() * 2.6f) * ui, 0 });
            for (int i = screenDrops.Count - 1; i >= 0; i--) { screenDrops[i][3] += dt; if (screenDrops[i][3] > 14 || !RainEnabled || !RainScreen) screenDrops.RemoveAt(i); }
        }

        void DrawExtras(Graphics g, double t)
        {
            // your snowmen
            foreach (Built b in built)
            {
                float x = b.H == IntPtr.Zero ? b.X : BuiltX(b); if (float.IsNaN(x)) continue;
                float y;
                if (b.H == IntPtr.Zero) { int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(x / Col))); y = Ground - (Pile ? bank[c] : 0) + 2 * ui; if (Covered(x, y - 8 * ui, wins.Count)) continue; }
                else { int wi; SnowWindow w = WinOf(b.H, out wi); y = w.Rect.Top - CapAt(b.H, b.RX) + 2 * ui; if (Covered(x, w.Rect.Top - 2, wi)) continue; }
                float topR = 0, topY = y, prevR = 0;
                for (int i = 0; i < b.R.Count; i++) { float r = b.R[i]; topY = i == 0 ? y - r : topY - prevR * 0.8f - r * 0.85f; DrawBall(g, x, topY, r); topR = r; prevR = r; }
                if (b.R.Count == 3)   // the finished snowman gets a face, a scarf and a hat
                {
                    float r = topR; using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 34, 26, 34)))
                    { g.FillEllipse(br, x - r * 0.42f, topY - r * 0.2f, r * 0.22f, r * 0.26f); g.FillEllipse(br, x + r * 0.2f, topY - r * 0.2f, r * 0.22f, r * 0.26f); }
                    GlowSprite.Draw(g, x - r * 0.5f, topY + r * 0.25f, r * 0.3f, 255, 130, 150, 0.5f); GlowSprite.Draw(g, x + r * 0.5f, topY + r * 0.25f, r * 0.3f, 255, 130, 150, 0.5f);
                    using (SolidBrush nose = new SolidBrush(Color.FromArgb(255, 240, 136, 56))) g.FillPolygon(nose, new PointF[] { new PointF(x, topY + r * 0.05f), new PointF(x + r * 0.7f, topY + r * 0.15f), new PointF(x, topY + r * 0.28f) });
                    using (SolidBrush sc = new SolidBrush(Color.FromArgb(255, 200, 56, 70))) g.FillEllipse(sc, x - r * 1.05f, topY + r * 0.78f, r * 2.1f, r * 0.5f);
                    using (SolidBrush hat = new SolidBrush(Color.FromArgb(255, 46, 42, 54))) { g.FillEllipse(hat, x - r * 0.9f, topY - r * 1.0f, r * 1.8f, r * 0.35f); g.FillRectangle(hat, x - r * 0.55f, topY - r * 1.75f, r * 1.1f, r * 0.85f); }
                }
            }
            // the advent door, standing in the snow with snow on its roof
            if (AdventDay > 0 && SnowEnabled)
            {
                int c = Math.Max(0, Math.Min(bank.Length - 1, (int)(AdventAt.X / Col))); AdventAt.Y = Ground - (Pile ? bank[c] : 0) + 2 * ui;
                float x = AdventAt.X, y = AdventAt.Y, dw = 30 * ui, dh = 44 * ui;
                GlowSprite.Draw(g, x, y - dh * 0.5f, dh * 1.1f, 255, 200, 130, 0.25f + 0.08f * (float)Math.Sin(t / 600));
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddArc(x - dw / 2, y - dh, dw, dw, 180, 180); gp.AddLine(x + dw / 2, y - dh + dw / 2, x + dw / 2, y); gp.AddLine(x - dw / 2, y, x - dw / 2, y - dh + dw / 2);
                    using (SolidBrush db = new SolidBrush(Color.FromArgb(255, 136, 66, 60))) g.FillPath(db, gp);
                }
                using (SolidBrush knob = new SolidBrush(Color.FromArgb(255, 255, 214, 140))) g.FillEllipse(knob, x + dw * 0.22f, y - dh * 0.45f, 3 * ui, 3 * ui);
                using (SolidBrush roof = new SolidBrush(Color.FromArgb(255, 246, 248, 255))) g.FillEllipse(roof, x - dw * 0.62f, y - dh - 4 * ui, dw * 1.24f, 9 * ui);
                using (Font f = new Font("Segoe UI Semibold", 11 * ui, FontStyle.Regular, GraphicsUnit.Pixel)) using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 255, 236, 210)))
                { string n = AdventDay.ToString(); SizeF sz = g.MeasureString(n, f); g.DrawString(n, f, tb, x - sz.Width / 2, y - dh * 0.72f); }
            }
            // icicles, frost and raindrops on windows (only where the window shows)
            for (int k = wins.Count - 1; k >= 0; k--)
            {
                Pane p; if (!panes.TryGetValue(wins[k].Hwnd, out p)) continue; Rectangle r = p.Rect;
                using (SolidBrush ice = new SolidBrush(Color.FromArgb(235, 214, 228, 250))) using (Pen shine = new Pen(Color.FromArgb(190, 255, 255, 255), Math.Max(1f, ui)))
                    foreach (Icicle ic in p.Ice)
                    {
                        float x = r.Left + ic.RX; if (ic.Len < 2 * ui || Covered(x, r.Bottom + 1, k)) continue;
                        g.FillPolygon(ice, new PointF[] { new PointF(x - 3 * ui, r.Bottom), new PointF(x + 3 * ui, r.Bottom), new PointF(x, r.Bottom + ic.Len) });
                        g.DrawLine(shine, x - 1 * ui, r.Bottom + 2 * ui, x - 1 * ui, r.Bottom + ic.Len * 0.7f);
                    }
                PointF[] corners = { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom), new PointF(r.Right, r.Bottom) };
                for (int c = 0; c < 4; c++)
                {
                    if (p.Frost[c] < 0.02f) continue;
                    float cx = corners[c].X + (c % 2 == 0 ? 2 : -2), cy = corners[c].Y + (c < 2 ? 2 : -2); if (Covered(cx, cy, k)) continue;
                    DrawFrostCorner(g, corners[c].X, corners[c].Y, c, p.Frost[c] * 0.55f);
                }
                if (p.Drops.Count > 0)
                    using (SolidBrush bead = new SolidBrush(Color.FromArgb(70, 150, 166, 210))) using (Pen rim = new Pen(Color.FromArgb(110, 40, 36, 60), Math.Max(1f, 0.8f * ui))) using (SolidBrush hl = new SolidBrush(Color.FromArgb(180, 255, 255, 255))) using (Pen trail = new Pen(Color.FromArgb(36, 170, 186, 226), Math.Max(1f, 1.4f * ui)))
                        foreach (float[] dr in p.Drops)
                        {
                            float x = r.Left + dr[0], y = r.Top + dr[1], s = dr[2]; if (Covered(x, y, k)) continue;
                            if (dr[4] > 0) g.DrawLine(trail, x, y - dr[4], x, y - s);
                            g.FillEllipse(bead, x - s, y - s * 1.1f, s * 2, s * 2.1f); g.DrawEllipse(rim, x - s, y - s * 1.1f, s * 2, s * 2.1f); g.FillEllipse(hl, x - s * 0.5f, y - s * 0.7f, s * 0.45f, s * 0.45f);
                        }
            }
            // fireflies, behind the windows
            for (int i = 0; i < ffx.Length; i++)
            {
                if (Covered(ffx[i], ffy[i], wins.Count)) continue;
                float a = Math.Max(0, (float)Math.Sin(t / 700 + ffph[i] * 3));
                if (a < 0.05f) continue;
                GlowSprite.Draw(g, ffx[i], ffy[i], 14 * ui, 200, 255, 120, 0.45f * a); GlowSprite.Draw(g, ffx[i], ffy[i], 3.2f * ui, 240, 255, 190, a);
            }
        }

        // drawn over everything, last: the faint whole-screen frost and raindrops
        void DrawScreenTouches(Graphics g)
        {
            if (SnowEnabled && FrostScreen && Theme == "winter") { DrawFrostCorner(g, 0, 0, 0, 0.28f); DrawFrostCorner(g, W, 0, 1, 0.28f); DrawFrostCorner(g, 0, H, 2, 0.22f); DrawFrostCorner(g, W, H, 3, 0.22f); }
            if (screenDrops.Count > 0)
                using (SolidBrush bead = new SolidBrush(Color.White)) using (SolidBrush hl = new SolidBrush(Color.White))
                    foreach (float[] d in screenDrops)
                    {
                        float a = Math.Min(1, Math.Min(d[3] / 0.6f, (14 - d[3]) / 3)), s = d[2];
                        bead.Color = Color.FromArgb(Alpha.Clamp(40 * a), 190, 204, 236); hl.Color = Color.FromArgb(Alpha.Clamp(120 * a), 255, 255, 255);
                        g.FillEllipse(bead, d[0] - s, d[1] - s * 1.1f, s * 2, s * 2.1f); g.FillEllipse(hl, d[0] - s * 0.5f, d[1] - s * 0.7f, s * 0.45f, s * 0.45f);
                    }
        }

        void DrawFrostCorner(Graphics g, float x, float y, int corner, float alpha)
        {
            if (frostCorner == null)   // one frosty corner, made once: a soft icy patch with fine crystal lines
            {
                int n = (int)(90 * ui); frostCorner = new Bitmap(n, n, PixelFormat.Format32bppArgb); Random r = new Random(5);
                using (Graphics fg = Graphics.FromImage(frostCorner))
                {
                    fg.SmoothingMode = SmoothingMode.AntiAlias;
                    for (int k = 6; k >= 1; k--) using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 228, 236, 252))) fg.FillEllipse(b, -n * k / 6f, -n * k / 6f, n * k / 3f, n * k / 3f);
                    using (Pen p = new Pen(Color.FromArgb(120, 250, 252, 255), 1f))
                        for (int k = 0; k < 26; k++)
                        {
                            double a = r.NextDouble() * Math.PI / 2; float px = 0, py = 0, L = (float)(n * (0.25 + r.NextDouble() * 0.5));
                            for (int s = 0; s < 3; s++) { float nx = px + (float)Math.Cos(a) * L / 3, ny = py + (float)Math.Sin(a) * L / 3; fg.DrawLine(p, px, py, nx, ny); fg.DrawLine(p, nx, ny, nx + (float)Math.Cos(a + 0.9) * 5, ny + (float)Math.Sin(a + 0.9) * 5); px = nx; py = ny; }
                        }
                }
            }
            int level = (int)Math.Round(Math.Max(0, Math.Min(1, alpha)) * 12);   // faded copies are made once and reused, which is much faster than fading on every frame
            if (level == 0) return;
            Bitmap faded;
            if (!frostLevels.TryGetValue(level, out faded))
            {
                int n0 = frostCorner.Width; faded = new Bitmap(n0, n0, PixelFormat.Format32bppPArgb);
                ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = level / 12f;
                using (ImageAttributes ia = new ImageAttributes()) using (Graphics fg = Graphics.FromImage(faded)) { ia.SetColorMatrix(cm); fg.DrawImage(frostCorner, new Rectangle(0, 0, n0, n0), 0, 0, n0, n0, GraphicsUnit.Pixel, ia); }
                frostLevels[level] = faded;
            }
            GraphicsState st = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(corner % 2 == 0 ? 1 : -1, corner < 2 ? 1 : -1);
            g.DrawImageUnscaled(faded, 0, 0); g.Restore(st);
        }

        float CapHeight(SnowWindow w, float x)
        {
            Cap cap; if (!caps.TryGetValue(w.Hwnd, out cap)) return 0;
            int c = (int)((x - cap.Rect.Left) / Col); return c >= 0 && c < cap.H.Length ? cap.H[c] : 0;
        }

        void AddToCap(SnowWindow w, float x, float size)
        {
            Cap cap;
            if (!caps.TryGetValue(w.Hwnd, out cap)) { cap = new Cap(); cap.Rect = w.Rect; cap.H = new float[Math.Max(1, w.Rect.Width / Col)]; caps[w.Hwnd] = cap; }
            int c = (int)((x - w.Rect.Left) / Col); if (c < 0 || c >= cap.H.Length) return;
            float edge = Math.Min(1, Math.Min(c, cap.H.Length - 1 - c) / 4f + 0.3f);   // thinner towards the corners, like a real cap
            float lumpy = 0.55f + 0.25f * (float)Math.Sin(c * 0.37 + (long)w.Hwnd % 7) + 0.2f * (float)Math.Sin(c * 1.13);   // uneven, like real snow
            cap.H[c] = Math.Min(CapMax * edge * lumpy, cap.H[c] + size * 1.8f);
        }

        void AddToBank(int c, float size)
        {
            float max = BankMax * (0.85f + 0.15f * (float)Math.Sin(c * 0.21));
            bank[c] = Math.Min(max, bank[c] + size * 2.0f);   // spread to the neighbours by the smoothing below
        }

        void Spill(Cap cap, float wvx, float wvy)   // a window moved: its snow slides off, or flies off the way it was shaken
        {
            float speed = (float)Math.Sqrt(wvx * wvx + wvy * wvy);
            for (int c = 0; c < cap.H.Length; c += 3)
            {
                if (cap.H[c] < 1.5f * ui) continue;
                Chunk ch = new Chunk(); ch.X = cap.Rect.Left + c * Col; ch.Y = cap.Rect.Top - cap.H[c] * 0.5f;
                if (speed > 200 * ui) { float k = Math.Min(1.2f, 900 * ui / speed); ch.VX = wvx * 0.7f * k + (float)(rng.NextDouble() - 0.5) * 120 * ui; ch.VY = wvy * 0.7f * k - (float)rng.NextDouble() * 160 * ui; ch.Life = 2.2f; }
                else { ch.VX = (float)(rng.NextDouble() - 0.5) * 60 * ui; ch.VY = -(float)rng.NextDouble() * 40 * ui; ch.Life = 2.5f; }
                ch.S = Math.Min(6 * ui, cap.H[c] * 0.5f); chunks.Add(ch);
            }
        }

        static void Smooth(float[] h, float k)
        {
            for (int i = 1; i < h.Length - 1; i++) { float avg = (h[i - 1] + h[i + 1]) * 0.5f; if (h[i] > avg) { float d = (h[i] - avg) * k; h[i] -= d; h[i - 1] += d * 0.5f; h[i + 1] += d * 0.5f; } }
        }

        // ---------------- the vehicle that clears the bank
        float VScale { get { return (0.35f + 0.6f * VehicleSize) * ui; } }
        public void StartVehicle(double t)
        {
            if (vActive) return;
            vActive = true; vType = nextType; nextType = (nextType + 1) % Types.Length; pushed = 0;
            vx = W + 20 * ui;   // the blade's front edge, starting off the right side
            if (Sounds != null) Sounds.Hum(true);
        }
        void StepVehicle(double t, float dt)
        {
            if (!Vehicle || !Pile || !SnowEnabled) { if (vActive) { vActive = false; if (Sounds != null) Sounds.Hum(false); } return; }
            if (!vActive)
            {
                float avg = 0; for (int c = 0; c < bank.Length; c++) avg += bank[c]; avg /= bank.Length;
                bool due = VehicleWhen == "often" ? (t - lastVehicle > 4 * 60000 && avg > 6 * ui) : avg > BankMax * 0.55f;
                if (due) StartVehicle(t);
                return;
            }
            float speed = 70 * ui + 40 * VScale, prev = vx;
            if (VehicleMayMove(t)) vx -= speed * dt;   // it stops for big things in its way
            for (int c = Math.Max(0, (int)(vx / Col)); c <= Math.Min(bank.Length - 1, (int)(prev / Col)); c++) { pushed += bank[c]; bank[c] = 0; }
            VehicleObstacles(t, vx);
            if (vx < -BladeX[vType] * VScale - 520 * VScale)   // fully off the left side
            { vActive = false; lastVehicle = t; if (Sounds != null) Sounds.Hum(false); }
            if (vx < 0 && pushed > 0)   // the pile tumbles off the screen edge
            {
                for (int k = 0; k < 3 && pushed > 0; k++)
                {
                    Chunk ch = new Chunk(); ch.X = Math.Max(0, vx); ch.Y = Ground - 10 * ui; ch.VX = -(60 + (float)rng.NextDouble() * 80) * ui; ch.VY = -(float)rng.NextDouble() * 60 * ui; ch.S = (2.5f + (float)rng.NextDouble() * 3) * ui; ch.Life = 1.5f; chunks.Add(ch);
                    pushed = Math.Max(0, pushed - 30 * ui);
                }
            }
            // snow spraying up off the blade while it pushes
            if (pushed > 10 * ui && vx > 0 && rng.NextDouble() < 0.6)
            {
                Chunk ch = new Chunk(); ch.X = vx + (float)rng.NextDouble() * 20 * ui; ch.Y = Ground - Mound() * 0.8f;
                ch.VX = -(30 + (float)rng.NextDouble() * 90) * ui; ch.VY = -(90 + (float)rng.NextDouble() * 160) * ui; ch.S = (1.5f + (float)rng.NextDouble() * 2.5f) * ui; ch.Life = 1.2f; chunks.Add(ch);
            }
        }
        float Mound() { return Math.Min(70 * VScale + 20 * ui, (float)Math.Sqrt(Math.Max(0, pushed)) * 2.2f * (float)Math.Sqrt(ui)); }
        public bool VehicleActive { get { return vActive; } }

        Bitmap Sprite(int type)
        {
            string key = Types[type] + "-" + VehicleStyle;
            Bitmap b;
            if (!sprites.TryGetValue(key, out b))
            {
                string file = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "snow"), key + ".png");
                if (!File.Exists(file)) file = Path.Combine("snow", key + ".png");
                try { using (Image src = Image.FromFile(file)) b = new Bitmap(src); } catch { b = null; }
                sprites[key] = b;
            }
            return b;
        }

        // ---------------- string lights along the top of the screen and above the taskbar
        void BuildLights()
        {
            bulbs.Clear(); cables.Clear(); lightsDirty = true;
            if (!SnowEnabled) return;
            if (LightsTop) AddString(2 * ui, 10 * ui);
            if (LightsBottom) AddString(Ground - 2 * ui, 8 * ui);
        }
        void AddString(float y0, float sag)
        {
            float span = 240 * ui, spacing = 30 * ui;
            List<PointF> pts = new List<PointF>();
            for (float x = 0; x <= W; x += 6 * ui) pts.Add(new PointF(x, y0 + sag * (float)Math.Sin(Math.PI * ((x % span) / span))));
            cables.Add(pts.ToArray());
            for (float x = spacing * 0.5f; x < W; x += spacing)
            {
                Bulb b = new Bulb(); b.X = x; b.Y = y0 + sag * (float)Math.Sin(Math.PI * ((x % span) / span)); b.C = rng.Next(16); b.Ph = (float)rng.NextDouble() * 6.283f; bulbs.Add(b);
            }
        }
        void DrawLights(Graphics g, double t)
        {
            if (bulbs.Count == 0) return;
            if (t - lastLightsDraw > 110 || lightsDirty)   // the lights change slowly, so they're redrawn ten times a second at most
            {
                lastLightsDraw = t; lightsDirty = false;
                if (lightsLayer == null) lightsLayer = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
                using (Graphics lg = Graphics.FromImage(lightsLayer))
                {
                    lg.Clear(Color.Transparent); lg.SmoothingMode = SmoothingMode.AntiAlias;
                    Color cableCol = Cable == "green" ? Color.FromArgb(40, 80, 50) : Cable == "white" ? Color.FromArgb(220, 222, 232) : Cable == "gold" ? Color.FromArgb(190, 150, 70) : Color.FromArgb(24, 20, 26);
                    if (Cable != "none")
                        using (Pen cable = new Pen(Color.FromArgb(Alpha.Clamp(230 * LightsOpacity), cableCol), Math.Max(1.5f, 1.6f * ui))) foreach (PointF[] c in cables) lg.DrawLines(cable, c);
                    int[][] pal = Palettes[PaletteOrder[palette]];
                    for (int i = 0; i < bulbs.Count; i++)
                    {
                        Bulb b = bulbs[i]; int[] col = pal[b.C % pal.Length];
                        float on = Pattern == "steady" ? 0.92f + 0.08f * (float)Math.Sin(t / 900 + b.Ph)
                                 : Pattern == "chase" ? 0.35f + 0.65f * Math.Max(0, (float)Math.Sin(t / 260 - i * 0.55))
                                 : 0.55f + 0.45f * (float)Math.Max(0, Math.Sin(t / (700 + (b.Ph * 90)) + b.Ph * 3));
                        float len = 13 * ui, ax = b.X + (float)Math.Sin(b.Ang) * len, ay = b.Y + (float)Math.Cos(b.Ang) * len;
                        if (LightImage != null) col = lightImageColour;
                        GlowSprite.Draw(lg, ax, ay - 2 * ui, 15 * ui, col[0], col[1], col[2], 0.5f * on * LightsOpacity);
                        if (LightImage != null)   // a custom design: the person's own picture, hanging from the cable
                        {
                            GraphicsState cs = lg.Save();
                            lg.TranslateTransform(b.X, b.Y); lg.RotateTransform(-b.Ang * 57.3f);
                            float hgt = 18 * ui, wid = hgt * LightImage.Width / Math.Max(1, LightImage.Height);
                            ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = (0.55f + 0.45f * on) * LightsOpacity;
                            using (ImageAttributes ia = new ImageAttributes()) { ia.SetColorMatrix(cm); lg.DrawImage(LightImage, new Rectangle((int)(-wid / 2), (int)(1 * ui), (int)wid, (int)hgt), 0, 0, LightImage.Width, LightImage.Height, GraphicsUnit.Pixel, ia); }
                            lg.Restore(cs);
                            continue;
                        }
                        GraphicsState st = lg.Save();
                        lg.TranslateTransform(b.X, b.Y); lg.RotateTransform(-b.Ang * 57.3f);
                        int op = Alpha.Clamp(255 * LightsOpacity);
                        using (SolidBrush cap = new SolidBrush(Color.FromArgb(op, 70, 60, 50))) lg.FillRectangle(cap, -2.6f * ui, 0, 5.2f * ui, 4 * ui);
                        using (SolidBrush bulb = new SolidBrush(Color.FromArgb(op, (int)(col[0] * (0.55f + 0.45f * on)), (int)(col[1] * (0.55f + 0.45f * on)), (int)(col[2] * (0.55f + 0.45f * on)))))
                            lg.FillEllipse(bulb, -4 * ui, 3 * ui, 8 * ui, 12 * ui);
                        using (SolidBrush shine = new SolidBrush(Color.FromArgb((int)(150 * on * LightsOpacity), 255, 255, 255))) lg.FillEllipse(shine, -2 * ui, 5 * ui, 2.4f * ui, 4 * ui);
                        lg.Restore(st);
                    }
                }
            }
            g.DrawImageUnscaled(lightsLayer, 0, 0);
        }

        // ---------------- drawing everything onto a transparent surface
        public void Draw(Graphics g, double t)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush snow = new SolidBrush(Color.FromArgb(235, 246, 246, 255)))
            using (Pen rain = new Pen(Color.FromArgb(150, 200, 206, 232), Math.Max(1f, ui)))
            {
                for (int i = 0; i < fx.Length; i++)
                {
                    if (fy[i] < -8 * ui || fy[i] > Ground || Covered(fx[i], fy[i], wins.Count)) continue;   // behind a window: hidden
                    if (frain[i] == 1) g.DrawLine(rain, fx[i], fy[i], fx[i] - Wind * 6 * ui, fy[i] - 14 * ui * (0.6f + Speed));
                    else if (frain[i] > 1) DrawWeatherFlake(g, i, t);   // sand, leaves or stars
                    else { float s = fs[i]; snow.Color = Color.FromArgb(Math.Min(255, 150 + (int)(s / ui * 30)), 246, 246, 255); g.FillEllipse(snow, fx[i] - s, fy[i] - s, s * 2, s * 2); }
                }
                // caps on the windows
                for (int k = wins.Count - 1; k >= 0; k--)
                {
                    Cap cap; if (!caps.TryGetValue(wins[k].Hwnd, out cap)) continue;
                    DrawDrift(g, cap.H, cap.Rect.Left, cap.Rect.Top + 1, delegate (float x) { return Covered(x, cap.Rect.Top - 2, k); });
                }
                // the bank
                DrawNightDim(g); DrawWorks(g, t); DrawTorches(g, t); DrawWorkshops(g);   // the armies' buildings, behind everyone (torches at night)
                if (Pile && Theme == "winter") DrawDrift(g, bank, 0, Ground, delegate (float bx) { return Covered(bx, Ground - 3 * ui, wins.Count); });   // behind your windows (a snowbank only in the winter theme)
                DrawCritter(g, t);
                DrawTinies(g, t);
                DrawExtras(g, t);
                DrawFun(g, t);
                DrawFun2(g, t);
                GD(g, delegate { DrawAtmosBack(g, t); }); GD(g, delegate { DrawDomains(g, t); }); GD(g, delegate { DrawUltBack(g, t); }); GD(g, delegate { DrawDuelWeather(g, t); }); DrawRides(g, t); DrawBoss(g, t); GD(g, delegate { BeginShake(g, t); DrawBossDuel(g, t); });
                DrawBattle(g, t);
                DrawBuilders(g, t);
                GD(g, delegate { BeginShake(g, t); DrawDrakes(g, t); DrawDrakeEffects(g, t); }); DrawYetiFx(g); GD(g, delegate { DrawAtmosFront(g, t); }); GD(g, delegate { DrawUltFront(g, t); }); GD(g, delegate { DrawBrawl(g, t); }); GD(g, delegate { DrawCombos(g, t); }); GD(g, delegate { DrawFinisher(g, t); }); GD(g, delegate { DrawRunes(g, t); }); GD(g, delegate { DrawDuelBar(g, t); });
                DrawMachinesInfo(g, t);
                DrawControlInfo(g, t);
                DrawRoles(g, t); DrawFlags(g, t); DrawPowerUps(g, t); DrawCrew(g); DrawMelts(g, t);
                // splats stuck to windows (hidden if another window covers that spot)
                foreach (Splat sp in splats)
                {
                    SnowWindow win = null; int wi = -1;
                    for (int k = 0; k < wins.Count; k++) if (wins[k].Hwnd == sp.H) { win = wins[k]; wi = k; break; }
                    if (win == null) continue;
                    float x = win.Rect.Left + sp.RX, y = win.Rect.Top + sp.RY; if (y > win.Rect.Bottom || Covered(x, y, wi)) continue;
                    float a = sp.Age < 5 ? 1 : 1 - (sp.Age - 5) / 2; Random sr = new Random(sp.Seed);
                    snow.Color = Color.FromArgb(Alpha.Clamp(235 * a), 244, 245, 252);
                    for (int k = 0; k < 9; k++) { float ox = (float)(sr.NextDouble() - 0.5) * sp.R * 2.2f, oy = (float)(sr.NextDouble() - 0.5) * sp.R * 1.6f, rr = sp.R * (0.35f + (float)sr.NextDouble() * 0.5f); g.FillEllipse(snow, x + ox - rr, y + oy - rr, rr * 2, rr * 2); }
                    float drip = Math.Min(sp.R * 2.5f, Math.Max(0, sp.Age - 1.2f) * 9 * ui); g.FillEllipse(snow, x - sp.R * 0.25f, y, sp.R * 0.5f, sp.R * 0.6f + drip);
                }
                // the snowball being rolled, and snowballs in flight
                if (pressMode == 3 && ballR > 0) DrawBall(g, lastMx >= 0 ? lastMx : pressX, (lastMx >= 0 ? lastMouseY : pressY) - ballR * 0.3f, ballR);
                foreach (Ball b in balls) DrawShot(g, b, t);   // each cannon's shots look like their own
                // the vehicle and the snow it pushes
                if (vActive)
                {
                    Bitmap sp = Sprite(vType); float sc = VScale;
                    float mound = Mound();
                    if (mound > 1)
                    {
                        PointF[] m = { new PointF(vx + 6 * sc, Ground + 1), new PointF(vx + 4 * sc, Ground - mound * 0.9f), new PointF(vx - mound * 0.5f, Ground - mound), new PointF(vx - mound * 1.6f, Ground + 1) };
                        snow.Color = Color.FromArgb(255, 240, 242, 252); g.FillClosedCurve(snow, m, FillMode.Winding, 0.4f);
                    }
                    if (sp != null)
                    {
                        float bob = (float)Math.Sin(t / 70) * 0.8f * ui;
                        float left = vx - BladeX[vType] * sc, top = Ground - GroundY[vType] * sc + bob + 2 * ui;
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(sp, left, top, sp.Width * sc, sp.Height * sc);
                        float[] hd = Heads[vType]; GlowSprite.Draw(g, left + hd[0] * sc, top + hd[1] * sc, 26 * sc, 255, 236, 180, 0.55f);
                        int bi = 0;
                        foreach (float[] bc in Beacons[vType])   // beacons pulse in turn
                        {
                            float a = 0.35f + 0.65f * Math.Max(0, (float)Math.Sin(t / (vWaiting ? 55 : 160) - bi++ * 1.6));
                            GlowSprite.Draw(g, left + bc[0] * sc, top + bc[1] * sc, 22 * sc, 255, 170, 60, 0.7f * a);
                        }
                    }
                }
                foreach (Chunk c in chunks) { float a = Math.Max(0, 1 - c.Age / c.Life); snow.Color = c.Brown ? Color.FromArgb((int)(240 * a), 176, 104, 50) : Color.FromArgb((int)(240 * a), 248, 248, 255); g.FillEllipse(snow, c.X - c.S, c.Y - c.S, c.S * 2, c.S * 2); }
            }
            DrawLights(g, t);
            DrawTrail(g);
            DrawScreenTouches(g);
            DrawTour(g, t);
        }

        void DrawBall(Graphics g, float x, float y, float r)
        {
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(x - r, y - r, r * 2, r * 2);
                using (PathGradientBrush pg = new PathGradientBrush(gp)) { pg.CenterPoint = new PointF(x - r * 0.35f, y - r * 0.35f); pg.CenterColor = Color.FromArgb(255, 255, 255, 255); pg.SurroundColors = new Color[] { Color.FromArgb(255, 196, 204, 228) }; g.FillPath(pg, gp); }
            }
        }

        void DrawDrift(Graphics g, float[] h, float x0, float baseY, Func<float, bool> hidden)
        {
            List<PointF> top = new List<PointF>();
            Action flush = delegate
            {
                float tallest = 0; foreach (PointF q in top) tallest = Math.Max(tallest, baseY - q.Y);
                if (top.Count < 3 || tallest < 1.5f * ui) { top.Clear(); return; }   // too thin to see: skip it
                List<PointF> poly = new List<PointF>(top);
                poly.Add(new PointF(top[top.Count - 1].X, baseY)); poly.Add(new PointF(top[0].X, baseY));
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(250, 238, 240, 252))) g.FillPolygon(fill, poly.ToArray());
                using (Pen rim = new Pen(Color.FromArgb(255, 255, 255, 255), Math.Max(1.2f, 1.4f * ui))) g.DrawLines(rim, top.ToArray());
                top.Clear();
            };
            for (int c = 0; c < h.Length; c++)
            {
                float x = x0 + c * Col;
                if (h[c] < 0.6f * ui || (hidden != null && hidden(x))) { flush(); continue; }
                top.Add(new PointF(x, baseY - h[c]));
            }
            flush();
        }

        public void Dispose()
        {
            foreach (Bitmap b in sprites.Values) if (b != null) b.Dispose();
            foreach (Bitmap b in critterSprites.Values) if (b != null) b.Dispose();
            if (frostCorner != null) frostCorner.Dispose();
            foreach (Bitmap b in funArt.Values) if (b != null) b.Dispose();
            foreach (Bitmap b in scaledCache.Values) b.Dispose();
            foreach (Bitmap b in frostLevels.Values) b.Dispose();
            if (LightImage != null) LightImage.Dispose();
            if (lightsLayer != null) lightsLayer.Dispose();
        }
    }

    // ------------------------------------------------------------------ the transparent layer on one screen
    class SnowForm : Form
    {
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; }

        public readonly SnowWorld World;
        readonly Rectangle screen;
        IntPtr memDC, dib, oldObj; Bitmap surface; Graphics g;
        static readonly Stopwatch clock = Stopwatch.StartNew();   // shared by every screen, so the dragon flies across them in step
        public static double Now { get { return clock.Elapsed.TotalMilliseconds; } }
        public bool Clickable, HiddenNow; public int Tick2;
        double lastT, lastTop;
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        public void SetClickThrough(bool on) { int ex = GetWindowLong(Handle, -20); SetWindowLong(Handle, -20, on ? ex | 0x20 : ex & ~0x20); }

        public SnowForm(Screen sc, float ui)
        {
            screen = sc.Bounds; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Bounds = screen;
            World = new SnowWorld(screen.Width, screen.Height, ui);
            World.Screen = screen; World.Ground = sc.WorkingArea.Bottom - screen.Y;
        }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8; return cp; }   // layered, click-through, no taskbar button, never takes focus, topmost
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e); SnowWindows.Ours.Add(Handle);
            // draw straight into memory Windows can show, with no copy per frame
            BITMAPINFOHEADER bi = new BITMAPINFOHEADER(); bi.Size = 40; bi.Width = screen.Width; bi.Height = -screen.Height; bi.Planes = 1; bi.BitCount = 32;
            IntPtr sdc = GetDC(IntPtr.Zero); IntPtr bits;
            dib = CreateDIBSection(sdc, ref bi, 0, out bits, IntPtr.Zero, 0);
            memDC = CreateCompatibleDC(sdc); oldObj = SelectObject(memDC, dib); ReleaseDC(IntPtr.Zero, sdc);
            surface = new Bitmap(screen.Width, screen.Height, screen.Width * 4, PixelFormat.Format32bppPArgb, bits);
            g = Graphics.FromImage(surface);
        }
        public void Frame(Point mouse, bool down)
        {
            if (g == null) return;
            double t = clock.Elapsed.TotalMilliseconds; float dt = (float)Math.Min(0.1, (t - lastT) / 1000.0); lastT = t;
            try { World.Step(t, dt, mouse, down); } catch (Exception e) { SnowLog.Write(e); }   // (a glitch in the step still lets the frame draw)
            g.ResetClip(); g.ResetTransform(); g.CompositingMode = CompositingMode.SourceOver;   // every frame starts from a clean drawing state
            g.Clear(Color.Transparent);
            RectangleF cap = World.CaptureArea;   // an almost invisible layer catches clicks only where needed: never the taskbar or the Snow controls panel
            if (cap.Width > 0)
            {
                using (SolidBrush catcher = new SolidBrush(Color.FromArgb(1, 0, 0, 0))) g.FillRectangle(catcher, cap);
                Rectangle pr = SnowPanel.OpenBounds;
                if (!pr.IsEmpty) { pr.Offset(-screen.X, -screen.Y); g.CompositingMode = CompositingMode.SourceCopy; using (SolidBrush clear = new SolidBrush(Color.Transparent)) g.FillRectangle(clear, pr); g.CompositingMode = CompositingMode.SourceOver; }
            }
            World.Draw(g, t);
            g.Flush(FlushIntention.Sync);
            POINT dst; dst.X = screen.X; dst.Y = screen.Y; SIZE size; size.W = screen.Width; size.H = screen.Height; POINT src; src.X = 0; src.Y = 0;
            BLENDFUNCTION bf; bf.Op = 0; bf.Flags = 0; bf.Alpha = 255; bf.Format = 1;
            IntPtr sdc = GetDC(IntPtr.Zero);
            UpdateLayeredWindow(Handle, sdc, ref dst, ref size, memDC, ref src, 0, ref bf, 2);
            ReleaseDC(IntPtr.Zero, sdc);
            if (t - lastTop > 2000) { lastTop = t; SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010); }   // stay above other windows
        }
        public void Blank()   // paused: show nothing
        {
            if (g == null) return;
            g.Clear(Color.Transparent); g.Flush(FlushIntention.Sync);
            POINT dst; dst.X = screen.X; dst.Y = screen.Y; SIZE size; size.W = screen.Width; size.H = screen.Height; POINT src; src.X = 0; src.Y = 0;
            BLENDFUNCTION bf; bf.Op = 0; bf.Flags = 0; bf.Alpha = 255; bf.Format = 1;
            IntPtr sdc = GetDC(IntPtr.Zero); UpdateLayeredWindow(Handle, sdc, ref dst, ref size, memDC, ref src, 0, ref bf, 2); ReleaseDC(IntPtr.Zero, sdc);
        }
        protected override void Dispose(bool disposing)
        {
            if (Handle != IntPtr.Zero) SnowWindows.Ours.Remove(Handle);
            if (g != null) { g.Dispose(); g = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            if (memDC != IntPtr.Zero) { SelectObject(memDC, oldObj); DeleteDC(memDC); memDC = IntPtr.Zero; }
            if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
            World.Dispose();
            base.Dispose(disposing);
        }
    }

    // ------------------------------------------------------------------ turning it on and off
    static class SnowManager
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out SnowWindows.RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER p);
        [StructLayout(LayoutKind.Sequential)] struct POWER { public byte AC, Flag, Percent, Saver; public int Life, Full; }

        static readonly List<SnowForm> forms = new List<SnowForm>();
        static Timer timer; static Settings current; static SnowSounds sounds;
        static List<SnowWindow> wins = new List<SnowWindow>(); static double lastWins; static readonly Stopwatch clock = Stopwatch.StartNew();
        static bool snowOn, rainOn, fliesOn, rainAuto, fliesAuto;
        public static bool On { get { return snowOn; } }
        public static bool RainOn { get { return rainOn; } }
        public static bool FirefliesOn { get { return fliesOn; } }
        public static bool WantsWeather { get { return current != null && current.RainAuto; } }
        static bool Raining { get { return rainOn || rainAuto; } }
        static bool Flies { get { return fliesOn || fliesAuto; } }
        static bool placing;
        static string placeType = "turret", setupItem = ""; static bool forceDragon; static double lastIconCheck; static Point lastIconMouse; static IntPtr ctlFg; static bool wasControlling; static double lastThemeCheck;
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        public static string Command(string what)
        {
            if (current == null) return "";
            try { return CommandInner(what); } catch (Exception e) { SnowLog.Write(e); return "Something went wrong; it's written in snow-errors.txt."; }
        }
        static string CommandInner(string what)
        {
            if (!snowOn) Start(current);
            if (what == "brawl") foreach (SnowForm f in forms) if (f.World.IsPrimary && f.World.BrawlOn) return "A four-way brawl is already under way.";
            if (what == "dragon") what = "swoop";   // the frost dragon or the ice wyrm swoops over the battle
            foreach (SnowForm f in forms)
                if (f.World.IsPrimary)
                {
                    if (what == "yeti") f.World.Yeti = true; else if (what == "ginger") f.World.Ginger = true; else if (what == "roll") f.World.RollBall = true;   // summoning works even if it's switched off
                    f.World.Command(what, SnowForm.Now);
                }
            string why = PauseReason(); if (why != "") return why;   // it will happen once the snow resumes
            return HiddenNote();
        }
        static string HiddenNote()
        {
            foreach (SnowForm f in forms) if (f.World.IsPrimary && f.HiddenNow) return "It's happening behind your maximized window. Press Show the desktop to watch.";
            return "";
        }
        public static void Setup(string item) { if (current == null) return; if (item != "" && !snowOn) Start(current); setupItem = item; }
        // the mouse hook asks: should this click go to the snow? (a right-click cancels placing or the controls)
        static bool HookDecide(Point p, int button)
        {
            if (button == 2)
            {
                foreach (SnowForm f in forms) if (f.World.ControllingSomeone) { f.World.RightAction(SnowForm.Now); return true; }   // shove, or the Yeti's stomp
                bool busy = placing || setupItem != ""; foreach (SnowForm f in forms) busy |= f.World.Controlling;
                if (!busy) return false;
                placing = false; setupItem = ""; foreach (SnowForm f in forms) f.World.LetGo(); return true;
            }
            Rectangle panel = SnowPanel.OpenBounds; if (!panel.IsEmpty && panel.Contains(p)) return false;
            foreach (SnowForm f in forms) if (f.Bounds.Contains(p) && !f.HiddenNow) return f.World.Wants(p.X - f.Bounds.X, p.Y - f.Bounds.Y);
            return false;
        }
        public static void ShowDesktop()
        {
            try { Type t = Type.GetTypeFromProgID("Shell.Application"); object o = Activator.CreateInstance(t); t.InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, o, null); } catch { }
        }
        public static void PlaceCannon(Settings s, string type) { if (!snowOn) Start(s); placing = true; placeType = type; }
        public static void RemoveCannons(Settings s) { s.CannonSpots = ""; s.Save(); Settings(s); }
        public static void StartWave(Settings s) { if (!snowOn) Start(s); foreach (SnowForm f in forms) if (f.World.IsPrimary) f.World.StartWave(SnowForm.Now); }
        public static void ToggleRain(Settings s) { rainOn = !rainOn; Ensure(s); if (Changed != null) Changed(); }
        public static void ToggleFireflies(Settings s) { fliesOn = !fliesOn; Ensure(s); if (Changed != null) Changed(); }
        static Timer autoTimer;
        // every minute: is it raining where you live, and is it a summer evening?
        static void AutoCheck()
        {
            Settings s = current; if (s == null) return;
            if (s.RainAuto) WeatherService.Refresh(s, false);
            string k = WeatherService.SceneKind(s);
            bool r = s.RainAuto && (k == "rain" || k == "storm");
            bool f = false;
            if (s.FirefliesAuto)
            {
                DateTime now = DateTime.Now; double lat = double.IsNaN(s.Lat) ? 23 : s.Lat, lon = double.IsNaN(s.Lon) ? TimeZoneInfo.Local.GetUtcOffset(now).TotalHours * 15 : s.Lon;
                bool summer = lat >= 0 ? now.Month >= 4 && now.Month <= 9 : now.Month >= 10 || now.Month <= 3;
                DateTime rise, set; SunClock.Times(lat, lon, now, out rise, out set);
                f = summer && now > set;
            }
            if (r != rainAuto || f != fliesAuto) { rainAuto = r; fliesAuto = f; Ensure(s); }
        }
        public static event Action Changed;

        public static void Toggle(Settings s) { if (snowOn) Stop(); else Start(s); }
        public static void Start(Settings s) { snowOn = true; try { Ensure(s); if (s != null && !s.TourDone) tourStep = 0; } catch (Exception e) { SnowLog.Write(e); } finally { if (Changed != null) Changed(); } }   // the first time, the guide says hello
        static int tourStep = -1; static Point lastMouseEco;
        public static void ShowTour() { if (current == null) return; if (!snowOn) Start(current); tourStep = 0; }
        public static void Preset(string name) { if (current == null) return; SnowPresets.Apply(current, name); current.Save(); if (!snowOn) Start(current); else Settings(current); if (ClockWindow.Snow != null) ClockWindow.Snow.Register(); }
        public static string Army(int slot, bool keep)
        {
            if (current == null) return "";
            string[] slots = (current.ArmySlots ?? "").Split('|'); if (slots.Length < 3) { string[] n = new string[3]; for (int i = 0; i < 3; i++) n[i] = i < slots.Length ? slots[i] : ""; slots = n; }
            if (keep)
            {
                if (string.IsNullOrEmpty(current.BattleLayout)) return "Set up an army first, then save it.";
                slots[slot] = current.BattleLayout; current.ArmySlots = string.Join("|", slots); current.Save(); return "Saved as army " + (slot + 1) + ".";
            }
            if (string.IsNullOrEmpty(slots[slot])) return "Army " + (slot + 1) + " is empty.";
            current.BattleLayout = slots[slot]; current.Save(); Settings(current); Command("fight"); return "Army " + (slot + 1) + " is on the field.";
        }
        public static string ScreenStates()
        {
            StringBuilder o = new StringBuilder();
            foreach (SnowForm f in forms) o.Append("Screen at " + f.Bounds.Location + ": " + (f.HiddenNow ? "hidden (a maximized window)" : "showing") + ", windows counted " + f.World.WindowCount + ", desktop shown " + f.World.DesktopShown + "; ");
            return forms.Count == 0 ? "Snow layer not running." : o.ToString();
        }
        public static void SaveReport()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NightfallMoonClock"); Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "snow-report.txt"); File.WriteAllText(file, SnowWindows.Report(current ?? new Settings()));
                Process.Start("explorer.exe", "/select,\"" + file + "\"");
            }
            catch (Exception e) { SnowLog.Write(e); }
        }
        static float CoveredShare(Rectangle screen)
        {
            double area = 0; foreach (SnowWindow sw in wins) { Rectangle r = Rectangle.Intersect(sw.Rect, screen); if (r.Width > 0 && r.Height > 0) area += (double)r.Width * r.Height; }
            return (float)Math.Min(1, area / ((double)screen.Width * screen.Height));
        }
        public static void Stop() { snowOn = false; try { Ensure(current); } catch (Exception e) { SnowLog.Write(e); try { Close(); } catch { } } finally { if (Changed != null) Changed(); } }   // (the tick mark always follows)
        // the layer runs while it's snowing, or whenever a cursor trail is chosen
        public static void Ensure(Settings s)
        {
            current = s;
            if (autoTimer == null && s != null) { autoTimer = new Timer(); autoTimer.Interval = 60000; autoTimer.Tick += delegate { AutoCheck(); }; autoTimer.Start(); current = s; AutoCheck(); }
            bool need = s != null && (snowOn || Raining || Flies || s.CursorEffect != "none");
            if (!need) { Close(); return; }
            if (forms.Count > 0) { Settings(s); return; }
            if (sounds == null) sounds = new SnowSounds();
            foreach (Screen sc in Screen.AllScreens)
            {
                float ui; using (Graphics gg = Graphics.FromHwnd(IntPtr.Zero)) ui = gg.DpiX / 96f;
                SnowForm f = new SnowForm(sc, ui); f.World.IsPrimary = sc.Primary; f.World.DesktopCalm = true; Apply(f.World, s); f.Show(); forms.Add(f);
            }
            sounds.Configure(s); sounds.Hush(snowOn && s.SoundsOn && s.SoundHush);
            timer = new Timer(); timer.Interval = 50; timer.Tick += delegate { Tick(); }; timer.Start();   // 20 frames a second
            SnowHook.Decide = HookDecide; SnowHook.Install(); SnowKeys.Install();   // clicks on snow things are caught here; keys only while you control someone
        }
        static void Close()
        {
            try { SnowHook.Remove(); SnowKeys.Remove(); } catch (Exception e) { SnowLog.Write(e); }
            if (timer != null) { timer.Stop(); timer.Dispose(); timer = null; }
            foreach (SnowForm f in forms) { try { f.Close(); f.Dispose(); } catch (Exception e) { SnowLog.Write(e); } }
            forms.Clear();
            try { if (sounds != null) sounds.StopAll(); } catch (Exception e) { SnowLog.Write(e); }
        }
        public static void Settings(Settings s)   // settings changed
        {
            current = s;
            bool need = snowOn || Raining || Flies || s.CursorEffect != "none";
            if (need && forms.Count == 0) { Ensure(s); return; }
            if (!need) { Close(); return; }
            foreach (SnowForm f in forms) Apply(f.World, s);
            sounds.Configure(s); sounds.Hush(snowOn && s.SoundsOn && s.SoundHush);
        }
        public static void ApplyTo(SnowWorld w, Settings s) { Apply(w, s); }
        public static Settings Current { get { return current; } }
        public static SnowSounds SoundsNow { get { return sounds; } }
        static void Apply(SnowWorld w, Settings s)
        {
            ApplyBase(w, s);
            if (w.DesktopCalm)   // the desktop: small skirmishes, the Yeti and dragons; the big battles are in the battle window
            {
                w.Castles = false; w.MaxCannons = 0; w.MaxCatapults = 0; w.SoldiersPerSide = 0; w.Rides = false; w.PowerUps = false; w.CaptureFlag = false; w.Medics = false; w.Heroes = false;
                w.BattleAuto = false; w.CharsOn = new bool[4]; w.Ginger = false; w.RollBall = false; w.PenguinFish = false; w.Campfire = false; w.TdAuto = false;   // no ground units: no skirmishes, wanderers, gingerbread men, giant snowball, fishing penguin, campfire or waves
                w.ClearGround();
            }
        }
        static void ApplyBase(SnowWorld w, Settings s)
        {
            w.Amount = s.SnowAmount / 100f; w.FlakeSize = s.SnowSize / 100f; w.Speed = s.SnowSpeed / 100f; w.Wind = s.SnowWind / 100f; w.RainMix = s.SnowRain / 100f;
            w.OnWindows = s.SnowOnWindows; w.Pile = s.SnowPile; w.Shovel = s.SnowShovel; w.Vehicle = s.SnowVehicle;
            w.VehicleStyle = s.VehicleStyle; w.VehicleSize = s.VehicleSize / 100f; w.VehicleWhen = s.VehicleWhen;
            w.LightsTop = false; w.LightsBottom = false;   // the string lights were retired w.Pattern = s.LightsPattern; w.Colours = s.LightsColours;
            w.Sounds = sounds; w.SnowEnabled = snowOn; w.CursorEffect = s.CursorEffect;
            w.Snowballs = s.SnowBalls; w.Fling = s.SnowFling; w.Blizzard = s.SnowBlizzard; w.CharWhen = s.CharWhen;
            w.CharsOn = new bool[] { s.CharSnowman, s.CharFox, s.CharDeer, s.CharPenguin }; w.Lighter = lighter;
            w.WinSnowmen = s.WinSnowmen; w.WinSnowmenMax = s.WinSnowmenMax; w.Yeti = s.Yeti; w.YetiWhen = s.YetiWhen;
            w.BuildSnowman = s.SnowBuild; w.Icicles = s.Icicles; w.Frost = s.FrostWin; w.FrostScreen = s.FrostScreen; w.RainDrops = s.RainDrops; w.RainScreen = s.RainScreen;
            w.RainEnabled = Raining; w.FirefliesEnabled = Flies;
            if (string.IsNullOrEmpty(w.WorksState)) w.WorksState = s.SnowWorks ?? "";
            w.CaptureFlag = s.CaptureFlag; w.Medics = s.BattleMedics; w.PowerUps = s.PowerUps; w.Rides = s.Rides; w.Heroes = s.Heroes; w.Bosses = s.Bosses; w.MaxCannons = s.MaxCannons; w.MaxCatapults = s.MaxCatapults; w.SoldiersPerSide = s.SoldiersPerSide;
            { string[] hx = (s.HeroXP ?? "").Split(','); int h0, h1; if (hx.Length == 2 && int.TryParse(hx[0], out h0) && int.TryParse(hx[1], out h1)) { w.HeroXP[0] = Math.Max(0, Math.Min(99, h0)); w.HeroXP[1] = Math.Max(0, Math.Min(99, h1)); } }
            w.DragonsOn = s.Dragon;
            w.Theme = SnowWorld.ThemeOf(LiveWallpaper.CurrentKey(s));   // the wallpaper's scene picks the battle's theme
            w.CharSize = s.CharSize / 100f; w.BattleAuto = s.BattleAuto; w.Layout = s.BattleLayout ?? "";
            w.PenguinFish = s.PenguinFish; w.TdAuto = s.TdAuto; w.CannonYeti = s.CannonYeti; w.Castles = s.Castles; w.CastlePace = s.CastlePace;
            w.CannonFracs.Clear(); w.CannonTypes.Clear();
            foreach (string part in (s.CannonSpots ?? "").Split(';'))   // "0.300:turret"; older lists have no type
            {
                string[] bits = part.Split(':'); float cf;
                if (float.TryParse(bits[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cf) && cf > 0 && cf < 1 && w.CannonFracs.Count < 3)
                { w.CannonFracs.Add(cf); w.CannonTypes.Add(bits.Length > 1 && (bits[1] == "blaster" || bits[1] == "mortar") ? bits[1] : "turret"); }
            }
            w.ArtStyle = s.ArtStyle; w.RoarMode = s.RoarMode; w.Camps = s.Camps; w.Ginger = s.Ginger; w.Campfire = s.Campfire; w.Forts = s.Forts; w.RollBall = s.RollBall;
            int door = Advent.Waiting(s); w.AdventDay = door; if (door > 0) w.AdventAt = new PointF(w.W * (0.2f + 0.6f * ((door * 37) % 100) / 100f), w.Ground);
            w.LightsOpacity = s.LightsOpacity / 100f; w.Cable = s.LightsCable;
            if (w.LightImage != null) { w.LightImage.Dispose(); w.LightImage = null; }
            if (s.LightsDesign != "bulbs")
            {
                string file = Path.Combine(LightDesigns.Folder, s.LightsDesign);
                try { if (File.Exists(file)) using (Image src = Image.FromFile(file)) w.LightImage = new Bitmap(src, Math.Max(8, src.Width * 64 / Math.Max(1, src.Height)), 64); } catch { }
            }
            w.Configure();
        }
        static string PauseReason()   // why nothing seems to happen: the snow is paused
        {
            try
            {
                if (current == null || !Paused()) return "";
                POWER pw; bool battery = GetSystemPowerStatus(out pw) && (pw.AC == 0 || pw.Saver == 1);
                if (battery && current.SnowBattery == "pause") return "The snow is paused while your laptop is on battery. Plug in, or change it in Settings, Snow, Extras (On battery).";
                return "The snow is paused while a full-screen app is in front.";
            }
            catch { return ""; }
        }
        static bool Paused()
        {
            if (current == null) return false;
            POWER pw; bool battery = GetSystemPowerStatus(out pw) && (pw.AC == 0 || pw.Saver == 1);
            bool light = battery && current.SnowBattery == "lighter";
            if (light != lighter) { lighter = light; foreach (SnowForm f in forms) { f.World.Lighter = light; f.World.Configure(); } }
            if (battery && current.SnowBattery == "pause") return true;
            if (current.SnowPauseFullscreen)
            {
                IntPtr fg = GetForegroundWindow(); SnowWindows.RECT r;
                if (fg != IntPtr.Zero && GetWindowRect(fg, out r))
                {
                    StringBuilder sb = new StringBuilder(64); GetClassName(fg, sb, 64); string cls = sb.ToString();
                    if (cls != "Progman" && cls != "WorkerW")
                        foreach (Screen sc in Screen.AllScreens) if (r.L <= sc.Bounds.Left && r.T <= sc.Bounds.Top && r.R >= sc.Bounds.Right && r.B >= sc.Bounds.Bottom) return true;
                }
            }
            return false;
        }
        static bool wasPaused, idleBlank, lighter, skipFrame; static Point lastMouse;
        static double dragonT0 = -1, nextDragon = -1; static PointF dragonFrom, dragonTo; static readonly Random rnd = new Random();
        static void Tick()
        {
            try
            {
                bool paused = Paused();
                if (paused) { if (!wasPaused) foreach (SnowForm f in forms) f.Blank(); wasPaused = true; return; }
                wasPaused = false;
                if (lighter) { skipFrame = !skipFrame; if (skipFrame) return; }   // on battery, lighter: 10 frames a second
                double t = clock.Elapsed.TotalMilliseconds;
                if (t - lastWins > 150) { lastWins = t; wins = SnowWindows.Collect(); }
                Point mouse = Cursor.Position; bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0;
                if (SnowHook.Fresh) { mouse = SnowHook.At; SnowHook.Fresh = false; }   // a click the hook caught, exactly where it happened
                down = down || SnowHook.Down;
                IntPtr fg = GetForegroundWindow(); foreach (SnowForm f in forms) f.World.Foreground = fg;
                foreach (SnowForm f in forms)
                    if (f.World.AdventClicked)   // today's door was clicked: open it, and it disappears from the snow
                    {
                        f.World.AdventClicked = false; int day = f.World.AdventDay; f.World.AdventDay = 0;
                        if (day > 0) Advent.Open(current, day, new Point((int)(f.World.AdventAt.X + f.World.Screen.X), (int)(f.World.AdventAt.Y + f.World.Screen.Y)));
                    }
                if (!snowOn && !Raining && !Flies)   // only a cursor trail: nothing to draw while the pointer rests and the trail has faded
                {
                    bool busy = mouse != lastMouse; foreach (SnowForm f in forms) busy |= f.World.Busy;
                    lastMouse = mouse;
                    if (!busy) { if (!idleBlank) { foreach (SnowForm f in forms) f.Blank(); idleBlank = true; } return; }
                    idleBlank = false;
                }
                // holding the aiming key: clicks throw your snowballs (and don't reach your apps)
                int vk = current.AimKey == "ctrl" ? 0x11 : current.AimKey == "shift" ? 0x10 : current.AimKey == "alt" ? 0x12 : 0;
                bool aim = snowOn && vk != 0 && (GetAsyncKeyState(vk) & 0x8000) != 0;
                int hour = DateTime.Now.Hour; bool night = current.Campfire && snowOn && (hour >= 21 || hour < 6);
                double now = SnowForm.Now;
                if (snowOn && (current.Dragon || forceDragon) && (!night || forceDragon))   // the frost dragon: one path across all screens (a summon ignores the night)
                {
                    if (nextDragon < 0) nextDragon = now + 150000 + rnd.NextDouble() * 90000;
                    if (now > nextDragon)
                    {
                        Rectangle vs = SystemInformation.VirtualScreen; bool ltr = rnd.NextDouble() < 0.5;
                        PointF a = new PointF(vs.Left - 150, vs.Top + vs.Height * (0.1f + 0.15f * (float)rnd.NextDouble())), b = new PointF(vs.Right + 150, vs.Top + vs.Height * (0.55f + 0.15f * (float)rnd.NextDouble()));
                        dragonFrom = ltr ? a : new PointF(b.X, a.Y); dragonTo = ltr ? b : new PointF(a.X, b.Y); dragonT0 = now; forceDragon = false;
                        double gap = current.CharWhen == "rare" ? 15 * 60000 : current.CharWhen == "often" ? 2 * 60000 : 5 * 60000;
                        nextDragon = now + gap * (0.7 + rnd.NextDouble() * 0.6);
                    }
                }
                if ((GetAsyncKeyState(0x1B) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0)
                {
                    placing = false; setupItem = ""; foreach (SnowForm ef in forms) ef.World.LetGo();
                    if (tourStep >= 0 && (GetAsyncKeyState(0x1B) & 0x8000) != 0) { tourStep = -1; current.TourDone = true; current.Save(); }   // Esc skips the tour
                }   // Esc or a right-click stops placing, or lets go of the controls
                foreach (SnowForm f in forms)
                {
                    bool pl = placing && f.World.IsPrimary;
                    f.World.PlaceType = placeType; f.World.Aiming = aim; f.World.Placing = pl; f.World.SetupItem = f.World.IsPrimary ? setupItem : "";
                    f.World.NightTime = night; f.World.DragonT0 = dragonT0; f.World.DragonFrom = dragonFrom; f.World.DragonTo = dragonTo;
                }
                sounds.Crackle(night && current.SoundsOn && current.SoundCrackle);
                bool humming = false;
                foreach (SnowForm f in forms)
                {
                    // a maximized (or nearly full-screen) window on this screen: the whole snow world hides, and rests
                    bool covered = false; Rectangle wa = Screen.FromRectangle(f.Bounds).WorkingArea;
                    foreach (SnowWindow sw in wins)
                        if (sw.Rect.IntersectsWith(f.Bounds) && (IsZoomed(sw.Hwnd) || (sw.Rect.Width >= wa.Width * 0.95 && sw.Rect.Height >= wa.Height * 0.9))) { covered = true; break; }
                    if (covered) { if (!f.HiddenNow) { f.Blank(); f.HiddenNow = true; f.World.HoverGrab = false; } continue; }
                    f.HiddenNow = false;
                    f.World.TourStep = f.World.IsPrimary ? tourStep : -1;
                    // fewer frames when it's calm (about 13 a second) or when windows cover most of the screen (about 7)
                    f.Tick2++;
                    bool input = SnowHook.Down || SnowHook.UpPending;   // never skip a frame while you're clicking
                    if (!input && ((current.SnowFps == 15 && f.Tick2 % 4 == 0) || (current.SnowFps <= 10 && f.Tick2 % 2 == 0))) continue;   // the smoothness setting
                    if (current.SnowEco && !input)
                    {
                        bool mostlyCovered = CoveredShare(f.Bounds) > 0.7f, calmNow = f.World.Calm && mouse == lastMouseEco;
                        if ((mostlyCovered && f.Tick2 % 3 != 0) || (!mostlyCovered && calmNow && f.Tick2 % 3 == 0)) continue;
                    }
                    if (f.World.DesktopShown) IconMap.Refresh();   // where the desktop icons are (in the background, every few seconds)
                    List<Rectangle> icons = new List<Rectangle>(); foreach (Rectangle ir in IconMap.Get()) if (ir.IntersectsWith(f.Bounds)) { Rectangle lr = ir; lr.Offset(-f.Bounds.X, -f.Bounds.Y); icons.Add(lr); }
                    f.World.Icons = icons;
                    try { f.World.SetWindows(wins); f.Frame(mouse, down); } catch (Exception fe) { SnowLog.Write(fe); }   // (one screen's glitch never stops the others)
                    humming |= f.World.VehicleActive;
                }
                lastMouseEco = mouse;
                if (t - lastThemeCheck > 10000)   // the scene changed: so does the theme, on every screen
                {
                    lastThemeCheck = t; string th = SnowWorld.ThemeOf(LiveWallpaper.CurrentKey(current));
                    foreach (SnowForm f in forms) if (th != f.World.Theme) { f.World.Theme = th; f.World.Configure(); }
                }
                foreach (SnowForm f in forms) if (f.World.IsPrimary) RuneInput.Update(f.World, Cursor.Position, t, current.RuneSummon);   // draw a rune to summon
                bool someone = false, hidden = false; foreach (SnowForm f in forms) { someone |= f.World.Controlling; hidden |= f.HiddenNow && f.World.Controlling; }   // (cannons count too, so Enter reaches them)
                if (someone)   // you switched to another app, or a window was maximized: let go, so your typing goes where you expect
                {
                    IntPtr fgNow = FgCheck.Now();
                    if (!wasControlling) ctlFg = fgNow;
                    else if (hidden || (fgNow != ctlFg && !FgCheck.DesktopLike(fgNow))) { foreach (SnowForm f in forms) f.World.LetGo(); someone = false; }
                }
                wasControlling = someone; SnowKeys.Active = someone;   // keys are Nightfall's only while you control someone
                if (SnowHook.UpPending) { SnowHook.Down = false; SnowHook.UpPending = false; }   // the caught click is over
                foreach (SnowForm f in forms)
                    if (f.World.TourAdvance)   // the next tip, or the end of the tour
                    {
                        f.World.TourAdvance = false; tourStep++;
                        if (tourStep >= SnowWorld.TipCount) { tourStep = -1; current.TourDone = true; current.Save(); }
                    }
                foreach (SnowForm f in forms)   // clicks are caught only while aiming, placing, setting up, or over something you can grab
                {
                    bool want = false;   // the mouse hook takes the clicks now; the snow layer always lets them through
                    if (want != f.Clickable) { f.Clickable = want; f.SetClickThrough(!want); }
                    if (f.World.LayoutChanged) { f.World.LayoutChanged = false; current.BattleLayout = f.World.Layout; current.Save(); }
                    if (f.World.WorksChanged) { f.World.WorksChanged = false; current.SnowWorks = f.World.WorksState; current.Save(); }
                    if (f.World.HeroXPChanged) { f.World.HeroXPChanged = false; current.HeroXP = f.World.HeroXP[0] + "," + f.World.HeroXP[1]; current.Save(); }   // the heroes' experience is kept
                    if (f.World.DesktopShown && !f.HiddenNow && t - lastIconCheck > 400 && mouse != lastIconMouse && f.Bounds.Contains(mouse))   // is the pointer on a desktop icon? (asked only when it moves)
                    { lastIconCheck = t; lastIconMouse = mouse; f.World.IconHover = WallpaperForm.IconUnder(mouse); }
                }
                foreach (SnowForm f in forms)
                    if (f.World.CannonsChanged)   // a cannon was placed: remember where
                    {
                        f.World.CannonsChanged = false; placing = false;
                        List<string> spots = new List<string>();
                        for (int ci = 0; ci < f.World.CannonFracs.Count; ci++) spots.Add(f.World.CannonFracs[ci].ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + ":" + f.World.CannonTypes[ci]);
                        current.CannonSpots = string.Join(";", spots.ToArray()); current.Save();
                    }
                foreach (SnowForm f in forms)   // a roar: shake the windows near the Yeti, for real or just the look
                    if (f.World.RoarHwnds.Count > 0)
                    {
                        List<IntPtr> near = new List<IntPtr>(f.World.RoarHwnds); f.World.RoarHwnds.Clear();
                        if (current.RoarMode == "real") { foreach (SnowForm f2 in forms) f2.World.NudgeUntil = SnowForm.Now + 900; Nudger.Shake(near); }
                    }
                sounds.Hum(snowOn && current.SoundsOn && current.SoundHum && humming);
            }
            catch (Exception e) { SnowLog.Write(e); }   // a glitch is skipped, and written down so it can be found
        }
    }

    // ------------------------------------------------------------------ the advent calendar
    static class Advent
    {
        public static readonly string[] Lines = {
            "December begins quietly, like the first star of the night.", "Every snowflake lands exactly where it was meant to.", "A comet passes, unhurried. So can you.",
            "The moon keeps the windows company.", "The longest nights hold the brightest stars.", "A lantern rises; let one worry go with it.",
            "Warm hands, cold air, a sky full of patience.", "Somewhere a fox is curled up, perfectly warm.", "Snow makes every footstep a small promise.",
            "Tonight the stars are taking their time.", "Even the quietest light reaches far.", "The aurora writes in a language of calm.",
            "Breathe out slowly. Watch it become a cloud.", "Halfway there; the nights are proud of you.", "A comet is just a wish that kept going.",
            "Frost draws ferns on the windows for free.", "Let the evening be soft around the edges.", "Small lights in a big dark: that's the whole trick.",
            "The snowman doesn't hurry, and neither does joy.", "Stars are old letters, still arriving.", "The longest night. From here, the light grows.",
            "Snow on the branches, stillness in the air.", "Tomorrow's sky is already being decorated.", "Tonight, every window glows. Yours too." };
        public static readonly string[] Shows = { "star", "snow", "comet", "moon", "shooting", "lantern", "aurora", "star", "snow", "shooting", "star", "aurora", "snow", "moon", "comet", "snow", "lantern", "star", "snow", "shooting", "moon", "snow", "aurora", "lantern" };
        public static int Day { get { DateTime n = DateTime.Now; return n.Month == 12 && n.Day <= 24 ? n.Day : 0; } }
        static List<int> Opened(Settings s)
        {
            List<int> l = new List<int>(); string v = s.AdventOpened ?? "";
            if (!v.StartsWith(DateTime.Now.Year + ":")) return l;
            foreach (string p in v.Substring(v.IndexOf(':') + 1).Split(',')) { int d; if (int.TryParse(p, out d)) l.Add(d); }
            return l;
        }
        public static bool IsOpen(Settings s, int day) { return Opened(s).Contains(day); }
        public static int Waiting(Settings s) { int d = Day; return s.Advent && d > 0 && !IsOpen(s, d) ? d : 0; }   // today's door, if not opened yet
        public static void Open(Settings s, int day, Point near)
        {
            List<int> l = Opened(s); if (!l.Contains(day)) { l.Add(day); s.AdventOpened = DateTime.Now.Year + ":" + string.Join(",", l.ConvertAll(delegate (int x) { return x.ToString(); }).ToArray()); s.Save(); }
            new AdventCard(day, near).Show();
        }
    }

    class AdventCard : Form
    {
        readonly int day; readonly string show; readonly Stopwatch clock = Stopwatch.StartNew(); readonly Timer tick = new Timer(); readonly float ui;
        public AdventCard(int day, Point near)
        {
            this.day = day; show = Advent.Shows[day - 1];
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) ui = g.DpiX / 96f;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; DoubleBuffered = true;
            BackColor = Color.FromArgb(26, 20, 38); Size = new Size((int)(420 * ui), (int)(200 * ui));
            Rectangle wa = Screen.FromPoint(near.X < 0 ? Cursor.Position : near).WorkingArea;
            Point at = near.X < 0 ? new Point(wa.Right - Width - (int)(16 * ui), wa.Bottom - Height - (int)(16 * ui)) : new Point(near.X - Width / 2, near.Y - Height - (int)(20 * ui));
            Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - Width, at.X)), Math.Max(wa.Top, Math.Min(wa.Bottom - Height, at.Y)));
            using (GraphicsPath gp = new GraphicsPath()) { int r = (int)(18 * ui), w = Width, h = Height; gp.AddArc(0, 0, r, r, 180, 90); gp.AddArc(w - r, 0, r, r, 270, 90); gp.AddArc(w - r, h - r, r, r, 0, 90); gp.AddArc(0, h - r, r, r, 90, 90); gp.CloseFigure(); Region = new Region(gp); }
            Click += delegate { Close(); };
            tick.Interval = 33; tick.Tick += delegate { if (clock.ElapsedMilliseconds > 20000) Close(); else Invalidate(); }; tick.Start();
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnFormClosed(FormClosedEventArgs e) { tick.Stop(); tick.Dispose(); base.OnFormClosed(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float t = clock.ElapsedMilliseconds, s = ui;
            RectangleF sky = new RectangleF(16 * s, 16 * s, 150 * s, Height - 32 * s);
            using (LinearGradientBrush lb = new LinearGradientBrush(sky, Color.FromArgb(14, 10, 28), Color.FromArgb(44, 30, 64), 90f)) g.FillRectangle(lb, sky);
            Random r = new Random(day);
            using (SolidBrush st = new SolidBrush(Color.White))
                for (int i = 0; i < 40; i++) { float x = sky.X + (float)r.NextDouble() * sky.Width, y = sky.Y + (float)r.NextDouble() * sky.Height, a = 0.4f + 0.6f * (float)Math.Abs(Math.Sin(t / 900 + i)); st.Color = Color.FromArgb((int)(220 * a), 236, 230, 250); g.FillEllipse(st, x - 0.8f * s, y - 0.8f * s, 1.6f * s, 1.6f * s); }
            GraphicsState gs = g.Save(); g.SetClip(sky);
            float cx = sky.X + sky.Width / 2, cy = sky.Y + sky.Height / 2, k = (t % 4000) / 4000f;
            if (show == "comet") { float x = sky.X - 20 * s + k * (sky.Width + 40 * s), y = sky.Y + sky.Height * 0.3f + k * 30 * s; for (int i = 12; i >= 0; i--) GlowSprite.Draw(g, x - i * 7 * s, y - i * 1.5f * s, (5 + i * 1.2f) * s, 200, 220, 255, 0.5f * (1 - i / 13f)); GlowSprite.Draw(g, x, y, 7 * s, 255, 255, 255, 1); }
            else if (show == "snow") { for (int i = 0; i < 30; i++) { float x = sky.X + (float)((i * 37 % 150) * s + Math.Sin(t / 900 + i) * 6 * s), y = sky.Y + (float)((i * 53 * s + t / 30 * s * (0.6 + (i % 5) * 0.15)) % sky.Height); g.FillEllipse(Brushes.White, x, y, 2.4f * s, 2.4f * s); } }
            else if (show == "moon") { float ph = (t / 6000f) % 1; GlowSprite.Draw(g, cx, cy, 40 * s, 230, 224, 250, 0.4f); using (SolidBrush b_ = new SolidBrush(Color.FromArgb(240, 236, 250))) g.FillEllipse(b_, cx - 22 * s, cy - 22 * s, 44 * s, 44 * s); float off = (float)Math.Cos(ph * Math.PI * 2) * 22 * s; using (SolidBrush b_ = new SolidBrush(Color.FromArgb(30, 22, 46))) g.FillEllipse(b_, cx - 22 * s + off * 1.6f, cy - 23 * s, 46 * s, 46 * s); }
            else if (show == "shooting") { for (int j = 0; j < 3; j++) { float kk = ((t + j * 1300) % 3200) / 3200f; if (kk > 0.4f) continue; float q = kk / 0.4f, x = sky.Right - q * sky.Width * 0.9f, y = sky.Y + 20 * s + j * 30 * s + q * 50 * s; using (Pen p = new Pen(Color.FromArgb((int)(220 * (1 - q)), 255, 255, 255), 1.5f * s)) g.DrawLine(p, x, y, x + 26 * s, y - 14 * s); } }
            else if (show == "lantern") { for (int j = 0; j < 4; j++) { float kk = ((t + j * 1700) % 6800) / 6800f, x = sky.X + (25 + j * 32) * s + (float)Math.Sin(t / 900 + j) * 5 * s, y = sky.Bottom + 10 * s - kk * (sky.Height + 30 * s); GlowSprite.Draw(g, x, y, 14 * s, 255, 160, 70, 0.6f); using (SolidBrush b_ = new SolidBrush(Color.FromArgb(255, 200, 130))) g.FillRectangle(b_, x - 4 * s, y - 6 * s, 8 * s, 12 * s); } }
            else if (show == "aurora") { for (int i = 0; i < 30; i++) { float x = sky.X + i * sky.Width / 30, y = sky.Y + 40 * s + (float)Math.Sin(t / 900 + i * 0.35) * 14 * s; using (LinearGradientBrush ab = new LinearGradientBrush(new PointF(x, y - 40 * s), new PointF(x, y + 10 * s), Color.FromArgb(0, 120, 255, 190), Color.FromArgb(120, 120, 255, 190))) g.FillRectangle(ab, x, y - 40 * s, sky.Width / 30 + 1, 50 * s); } }
            else { float tw = 0.7f + 0.3f * (float)Math.Sin(t / 400); GlowSprite.Draw(g, cx, cy, 36 * s * tw, 255, 236, 190, 0.6f); GlowSprite.Draw(g, cx, cy, 8 * s, 255, 255, 240, 1); }
            g.Restore(gs);
            using (Font f1 = new Font("Segoe UI Semibold", 15 * s, FontStyle.Regular, GraphicsUnit.Pixel)) using (Font f2 = new Font("Segoe UI", 13.5f * s, FontStyle.Regular, GraphicsUnit.Pixel)) using (Font f3 = new Font("Segoe UI", 11 * s, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                using (SolidBrush b_ = new SolidBrush(Color.FromArgb(255, 226, 190))) g.DrawString("December " + day, f1, b_, 184 * s, 22 * s);
                using (SolidBrush b_ = new SolidBrush(Color.FromArgb(232, 226, 244))) g.DrawString(Advent.Lines[day - 1], f2, b_, new RectangleF(184 * s, 52 * s, Width - 200 * s, 100 * s));
                using (SolidBrush b_ = new SolidBrush(Color.FromArgb(150, 140, 175))) g.DrawString("Click to close", f3, b_, 184 * s, Height - 34 * s);
            }
        }
    }

    // custom light designs: pictures the person adds, kept in their settings folder
    static class LightDesigns
    {
        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NightfallMoonClock\\lights"); } }
        public static string[] List()
        {
            try { if (!Directory.Exists(Folder)) return new string[0]; List<string> names = new List<string>(); foreach (string f in Directory.GetFiles(Folder)) { string e = Path.GetExtension(f).ToLowerInvariant(); if (e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".gif" || e == ".bmp") names.Add(Path.GetFileName(f)); } names.Sort(); return names.ToArray(); }
            catch { return new string[0]; }
        }
        public static string Add(string path)   // copies the picture in and returns its name
        {
            Directory.CreateDirectory(Folder);
            using (Image test = Image.FromFile(path)) { }   // make sure it's really a picture
            string name = Path.GetFileName(path), dest = Path.Combine(Folder, name);
            int n = 2; while (File.Exists(dest)) { name = Path.GetFileNameWithoutExtension(path) + " " + n++ + Path.GetExtension(path); dest = Path.Combine(Folder, name); }
            File.Copy(path, dest); return name;
        }
    }

    // anything that goes wrong in the snow is written to snow-errors.txt in the settings folder (each different error once)
    static class SnowLog
    {
        static readonly HashSet<string> seen = new HashSet<string>();
        public static void Write(Exception e)
        {
            try
            {
                string where = (e.StackTrace ?? "").Split('\n')[0].Trim(), key = e.GetType().Name + e.Message + where;
                if (seen.Contains(key) || seen.Count > 50) return; seen.Add(key);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NightfallMoonClock");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "snow-errors.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + e.GetType().Name + ": " + e.Message + Environment.NewLine + e.StackTrace + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ optional soft sounds (all off unless switched on)
    class SnowSounds
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int mciSendString(string cmd, StringBuilder ret, int len, IntPtr cb);
        readonly string dir = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "snow");
        bool on, chime, crunch, opened, battle, battleOpened; int volume = 400; bool hushing, humming, crackling;
        static readonly string[] BattleNames = { "b-throw", "b-splat", "b-boom", "b-mortar", "b-ice", "b-thunk", "b-roar", "b-breath", "b-stomp", "b-spell", "b-pickup", "b-fanfare", "b-level", "b-ride" };
        readonly Dictionary<string, int> lastPlay = new Dictionary<string, int>();
        public void Configure(Settings s)
        {
            on = s.SoundsOn; chime = s.SoundChime; crunch = s.SoundCrunch; volume = Math.Max(0, Math.Min(1000, s.SoundVolume * 10));
            if (!on) StopAll();
            if (on && !opened) Open();
            if (opened) foreach (string a in new[] { "nf_hush", "nf_hum", "nf_chime", "nf_crunch", "nf_crackle" }) Cmd("setaudio " + a + " volume to " + (a == "nf_hush" ? volume * 6 / 10 : volume));
            battle = s.SoundBattle;
            if (on && battle && !battleOpened)   // the battle sounds, loaded only once they're wanted
            {
                battleOpened = true;
                foreach (string n in BattleNames) { string f = Path.Combine(dir, n + ".wav"); if (File.Exists(f)) Cmd("open \"" + f + "\" type mpegvideo alias nf_" + n.Replace("-", "_")); }
            }
            if (battleOpened) foreach (string n in BattleNames) Cmd("setaudio nf_" + n.Replace("-", "_") + " volume to " + volume * 7 / 10);
        }
        void Open()
        {
            opened = true;
            foreach (string n in new[] { "hush", "hum", "chime", "crunch", "crackle" })
            {
                string f = Path.Combine(dir, n + ".wav");
                if (File.Exists(f)) Cmd("open \"" + f + "\" type mpegvideo alias nf_" + n);
            }
        }
        static void Cmd(string c) { try { mciSendString(c, null, 0, IntPtr.Zero); } catch { } }
        public void Hush(bool play)
        {
            if (play && on && !hushing) { hushing = true; Cmd("play nf_hush from 0 repeat"); }
            else if (!play && hushing) { hushing = false; Cmd("stop nf_hush"); }
        }
        public void Hum(bool play)
        {
            if (play && on && !humming) { humming = true; Cmd("play nf_hum from 0 repeat"); }
            else if (!play && humming) { humming = false; Cmd("stop nf_hum"); }
        }
        public void Crackle(bool play)
        {
            if (play && on && !crackling) { crackling = true; Cmd("play nf_crackle from 0 repeat"); }
            else if (!play && crackling) { crackling = false; Cmd("stop nf_crackle"); }
        }
        public void Chime() { if (on && chime) Cmd("play nf_chime from 0"); }
        public void Crunch() { if (on && crunch) Cmd("play nf_crunch from 0"); }
        public void Battle(string n)   // a battle sound, never more than about seven times a second each
        {
            if (!on || !battle || !battleOpened) return;
            int now = Environment.TickCount, last; if (lastPlay.TryGetValue(n, out last) && now - last < 140) return;
            lastPlay[n] = now; Cmd("play nf_" + n.Replace("-", "_") + " from 0");
        }
        public void StopAll() { Hush(false); Hum(false); Crackle(false); hushing = humming = crackling = false; foreach (string a in new[] { "nf_hush", "nf_hum" }) Cmd("stop " + a); }
    }

    // ------------------------------------------------------------------ the keyboard shortcut and command-line control
    // Listens for the shortcut chosen in Settings, and for "MoonClock.exe --snow on|off|toggle" from another program.
    class SnowControl : NativeWindow, IDisposable
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        public const string Title = "NightfallSnowControl";
        const int WM_HOTKEY = 0x0312, WM_SNOW = 0x8000 + 0x51, HotId = 0x5A11;
        readonly Func<Settings> settings; bool registered;
        public SnowControl(Func<Settings> get)
        {
            settings = get;
            CreateParams cp = new CreateParams(); cp.Caption = Title; cp.Parent = new IntPtr(-3);   // a message-only window
            CreateHandle(cp);
            Register();
        }
        public bool Register()
        {
            if (registered) { UnregisterHotKey(Handle, HotId); registered = false; }
            RegisterSummons();
            Settings s = settings(); if (s == null || string.IsNullOrEmpty(s.SnowHotkeyKey) || s.SnowHotkeyMods == "off") return false;
            uint mods = 0x4000;   // no auto-repeat
            foreach (string m in s.SnowHotkeyMods.Split('+')) { if (m == "ctrl") mods |= 2; else if (m == "alt") mods |= 1; else if (m == "shift") mods |= 4; else if (m == "win") mods |= 8; }
            Keys key; if (!Enum.TryParse(s.SnowHotkeyKey, true, out key)) return false;
            registered = RegisterHotKey(Handle, HotId, mods, (uint)key);
            return registered;   // false if another app already uses that shortcut
        }
        static readonly string[] SummonCmd = { "yeti", "dragon", "boss", "duel", "brawl" };   // what's on the desktop now
        static readonly Keys[] SummonKey = { Keys.Y, Keys.D, Keys.G, Keys.F, Keys.B };
        void RegisterSummons()
        {
            for (int i = 0; i < SummonCmd.Length; i++) UnregisterHotKey(Handle, HotId + 1 + i);
            Settings s = settings(); if (s == null || !s.SummonKeys) return;
            for (int i = 0; i < SummonCmd.Length; i++) RegisterHotKey(Handle, HotId + 1 + i, 0x4000 | 2 | 1, (uint)SummonKey[i]);   // Ctrl+Alt+letter; quietly skipped if another app has it
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotId) SnowManager.Toggle(settings());
            else if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() > HotId && m.WParam.ToInt32() <= HotId + SummonCmd.Length) SnowManager.Command(SummonCmd[m.WParam.ToInt32() - HotId - 1]);
            else if (m.Msg == WM_SNOW)
            {
                int c = m.WParam.ToInt32();
                if (c == 1) { if (!SnowManager.On) SnowManager.Start(settings()); }
                else if (c == 2) SnowManager.Stop();
                else SnowManager.Toggle(settings());
            }
            base.WndProc(ref m);
        }
        // called by a second copy of the app started with --snow: pass the request on and quit
        public static bool Send(string what)
        {
            IntPtr h = FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, Title);
            if (h == IntPtr.Zero) return false;
            int c = what == "on" ? 1 : what == "off" ? 2 : 0;
            return PostMessage(h, WM_SNOW, new IntPtr(c), IntPtr.Zero);
        }
        public void Dispose() { if (registered) UnregisterHotKey(Handle, HotId); DestroyHandle(); }
    }
}
