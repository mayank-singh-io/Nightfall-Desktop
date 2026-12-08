// Live wallpaper: plays a scene behind the desktop icons, only while the desktop is actually visible.
// C# 5 syntax (built with the compiler that ships with Windows).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Windows.Automation;

namespace NightfallMoonClock
{
    static class WallpaperNative
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POWER { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr w, IntPtr l, int flags, int timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr hWnd, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out POWER status);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(int action, int param, string value, int winIni);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint key, byte alpha, uint flags);

        // Where the live wallpaper goes. Windows has two layouts:
        //  classic (Windows 10, Windows 11 before 24H2): a hidden top-level WorkerW sits behind the window holding the
        //    icons (SHELLDLL_DefView); our window becomes its child.
        //  raised (Windows 11 24H2 and later): the icons and Windows' own wallpaper (a WorkerW) are both children of
        //    Progman; our window becomes a layered child of Progman, just below the icons and above that WorkerW.
        public class DesktopLayout { public IntPtr Host, Icons, Wallpaper; public bool Raised; }

        public static DesktopLayout FindLayout()
        {
            DesktopLayout lay = new DesktopLayout();
            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return lay;
            IntPtr res;
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out res);   // asks Explorer to create the layer behind the icons (as always)
            bool newShell = WindowsBuild() >= 26100;   // Windows 11 24H2 and later
            if (newShell) SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out res);
            IntPtr worker = IntPtr.Zero;
            EnumWindows(delegate(IntPtr top, IntPtr l)
            {
                if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    worker = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
                return true;
            }, IntPtr.Zero);
            IntPtr iconsInProgman = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (worker != IntPtr.Zero && iconsInProgman == IntPtr.Zero) { lay.Host = worker; return lay; }   // classic
            if (newShell && iconsInProgman != IntPtr.Zero)
            {
                lay.Raised = true; lay.Host = progman; lay.Icons = iconsInProgman;
                lay.Wallpaper = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
                return lay;
            }
            lay.Host = worker != IntPtr.Zero ? worker : progman;   // anything else: the old behaviour
            return lay;
        }

        public static IntPtr FindWallpaperHost() { return FindLayout().Host; }

        static int WindowsBuild()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int build; if (k != null && int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")), out build)) return build;
                }
            }
            catch { }
            return 0;
        }
    }

    // Decides whether the wallpaper should be moving right now.
    static class WallpaperGate
    {
        static readonly int myPid = Process.GetCurrentProcess().Id;
        static readonly HashSet<string> ignore = new HashSet<string> {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow",
            "Windows.UI.Core.CoreWindow", "TopLevelWindowForOverflowXamlIsland", "Xaml_WindowedPopupClass", "ForegroundStaging", "MultitaskingViewFrame"
        };

        // true when any real app window overlaps this screen
        public static bool ScreenHasWindows(Rectangle screen)
        {
            bool found = false;
            long minArea = (long)screen.Width * screen.Height / 20;   // ignore tiny things like tooltips
            WallpaperNative.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!WallpaperNative.IsWindowVisible(h) || WallpaperNative.IsIconic(h)) return true;
                int pid; WallpaperNative.GetWindowThreadProcessId(h, out pid);
                if (pid == myPid) return true;
                int ex = WallpaperNative.GetWindowLong(h, -20);
                if ((ex & 0x80) != 0) return true;                               // tool windows
                int cloaked;
                if (WallpaperNative.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                StringBuilder sb = new StringBuilder(80);
                WallpaperNative.GetClassName(h, sb, 80);
                if (ignore.Contains(sb.ToString())) return true;
                WallpaperNative.RECT r;
                if (!WallpaperNative.GetWindowRect(h, out r)) return true;
                Rectangle overlap = Rectangle.Intersect(screen, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
                if ((long)overlap.Width * overlap.Height >= minArea) { found = true; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static bool BatteryAllows(Settings s)
        {
            WallpaperNative.POWER p;
            if (!WallpaperNative.GetSystemPowerStatus(out p)) return true;
            bool onBattery = p.ACLineStatus == 0;
            if (s.WallPauseSaver && p.SystemStatusFlag == 1) return false;
            if (onBattery && s.WallPauseOnBattery) return false;
            if (onBattery && s.WallPauseBelow > 0 && p.BatteryLifePercent != 255 && p.BatteryLifePercent < s.WallPauseBelow) return false;
            return true;
        }
    }

    // One window per monitor, parented behind the desktop icons.
    class WallpaperForm : Form
    {
        readonly Settings settings;
        readonly Rectangle screen;
        readonly SceneRenderer scene = new SceneRenderer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Timer frame = new Timer();
        double lastMs, lastCheck = -99999;
        bool running;
        public bool IsShowing { get { return running && !IsDisposed; } }
        public IntPtr HostHandle;

        public WallpaperForm(Settings s, Screen sc, SceneData data)
        {
            settings = s;
            screen = sc.Bounds;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Color.Black;
            Bounds = screen;
            float ui;
            using (Graphics g = CreateGraphics()) ui = g.DpiX / 96f;
            scene.AllowShootingStars = s.SkyShooting;
            scene.TrainGapSeconds = s.TrainGap();
            scene.ClickStars = s.WallClickStars; scene.ClickLights = s.WallClickLights; scene.ClickWater = s.WallClickWater; scene.Parallax = s.WallParallax;
            scene.Build(data, screen.Width, screen.Height, ui);
            scene.SetDawn(SunClock.DawnAmount(s, DateTime.Now), true);
            scene.MoonInfo = delegate { return MoonCard.Lines(settings); };
            UpdateOptions(s);
            frame.Interval = 40;
            frame.Tick += delegate { Tick(); };
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000; return cp; }   // tool window, never activates
        }

        WallpaperNative.DesktopLayout layout;
        public void Attach(WallpaperNative.DesktopLayout lay)
        {
            layout = lay; HostHandle = lay.Host;
            IntPtr created = Handle;   // creates the window without showing it
            const int GWL_STYLE = -16, GWL_EXSTYLE = -20, WS_CHILD = 0x40000000, WS_EX_LAYERED = 0x80000;
            int style = WallpaperNative.GetWindowLong(Handle, GWL_STYLE);
            WallpaperNative.SetWindowLong(Handle, GWL_STYLE, (style & ~unchecked((int)0x80000000)) | WS_CHILD);
            if (lay.Raised)   // 24H2: a child of the desktop must be layered to be drawn at all
            {
                WallpaperNative.SetWindowLong(Handle, GWL_EXSTYLE, WallpaperNative.GetWindowLong(Handle, GWL_EXSTYLE) | WS_EX_LAYERED);
                WallpaperNative.SetLayeredWindowAttributes(Handle, 0, 255, 0x2);
            }
            WallpaperNative.SetParent(Handle, lay.Host);
            Rectangle vs = SystemInformation.VirtualScreen;   // the host spans every monitor, starting at the virtual-screen origin
            if (lay.Raised) WallpaperNative.SetWindowPos(Handle, lay.Icons, screen.X - vs.X, screen.Y - vs.Y, screen.Width, screen.Height, 0x0010 | 0x0040);   // right below the icons
            else WallpaperNative.SetWindowPos(Handle, IntPtr.Zero, screen.X - vs.X, screen.Y - vs.Y, screen.Width, screen.Height, 0x0010 | 0x0040);
            KeepOrder();
            Show();   // only now, already behind the desktop icons
            frame.Start();
        }

        // 24H2: keep the icons on top, our scene in the middle, and Windows' own wallpaper underneath
        // (Explorer can reshuffle these, for example after the wallpaper picture changes)
        void KeepOrder()
        {
            if (layout == null || !layout.Raised) return;
            const uint NOMOVE_NOSIZE_NOACTIVATE = 0x0002 | 0x0001 | 0x0010;
            if (layout.Wallpaper != IntPtr.Zero && WallpaperNative.IsWindow(layout.Wallpaper)) WallpaperNative.SetWindowPos(layout.Wallpaper, new IntPtr(1), 0, 0, 0, 0, NOMOVE_NOSIZE_NOACTIVATE);   // HWND_BOTTOM
            if (layout.Icons != IntPtr.Zero && WallpaperNative.IsWindow(layout.Icons)) WallpaperNative.SetWindowPos(Handle, layout.Icons, 0, 0, 0, 0, NOMOVE_NOSIZE_NOACTIVATE);
        }

        void Tick()
        {
            double t = clock.Elapsed.TotalMilliseconds;
            if (t - lastCheck > 1000)
            {
                lastCheck = t;
                if (!WallpaperNative.IsWindow(HostHandle) || (layout != null && layout.Raised && !WallpaperNative.IsWindow(layout.Icons))) { LiveWallpaper.Rebuild(); return; }   // Explorer restarted
                KeepOrder();
                scene.SetDawn(SunClock.DawnAmount(settings, DateTime.Now));
                if (DateTime.Now - lastSkyCheck > TimeSpan.FromMinutes(1))
                {
                    lastSkyCheck = DateTime.Now;
                    scene.SetWeather(settings.SceneWeather ? WeatherService.SceneKind(settings) : "clear");
                    scene.SetMoonPhase(settings.RealMoon ? Moon.Phase(DateTime.UtcNow) : -1);
                    scene.SetFestival(Festivals.Today(settings, DateTime.Now));
                }
                scene.SetMusicPlaying(settings.PlayMusicGlow && NowPlaying.Last != null);
                running = !SkyManager.Active && WallpaperGate.BatteryAllows(settings) && !WallpaperGate.ScreenHasWindows(screen);
            }
            if (!running) { lastMs = t; return; }   // frozen: keeps the last frame, uses no CPU
            // hover and press-and-hold, read straight from the mouse while the desktop is showing
            {
                Point cp = Cursor.Position;
                bool over = screen.Contains(cp) && IsDesktopAt(cp);
                bool ctrl = (WallpaperNative.GetAsyncKeyState(0x11) & 0x8000) != 0, left = (WallpaperNative.GetAsyncKeyState(0x01) & 0x8000) != 0;
                bool active = over && (settings.PlayHover == "always" || (settings.PlayHover == "ctrl" && ctrl));
                scene.SetHover(cp.X - screen.X, cp.Y - screen.Y, active);
                if (left && !wasLeft && over && !IsIconAt(cp)) { scene.PointerDown(cp.X - screen.X, cp.Y - screen.Y, t); pressing = true; }
                if (!left && wasLeft && pressing) { scene.PointerUp(cp.X - screen.X, cp.Y - screen.Y, t); pressing = false; }
                wasLeft = left;
            }
            if (settings.WallParallax)
            {
                Point c = Cursor.Position;
                scene.SetPointer((c.X - screen.X) / (float)screen.Width * 2 - 1, (c.Y - screen.Y) / (float)screen.Height * 2 - 1);
            }
            scene.Step(t, Math.Min(0.1, (t - lastMs) / 1000.0));
            lastMs = t;
            Invalidate();
        }

        public Rectangle ScreenBounds { get { return screen; } }
        bool wasLeft, pressing;
        DateTime lastSkyCheck = DateTime.Now;
        static bool IsDesktopAt(Point p)
        {
            StringBuilder sb = new StringBuilder(64);
            WallpaperNative.GetClassName(WallpaperNative.WindowFromPoint(p), sb, 64);
            return sb.ToString() == "SysListView32";
        }
        public static bool IconUnder(Point p) { try { return IsIconAt(p); } catch { return false; } }
        static bool IsIconAt(Point p)
        {
            try { AutomationElement el = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y)); return el != null && el.Current.ControlType == ControlType.ListItem; }
            catch { return false; }
        }
        public void UpdateOptions(Settings s)
        {
            scene.HFireflies = s.PlayFireflies; scene.HStars = s.PlayStars; scene.HCat = s.PlayCat; scene.HWater = s.PlayWater;
            scene.HGrassSnow = s.PlayGrassSnow; scene.HBirds = s.PlayBirds; scene.HLamps = s.PlayLamps;
            scene.CMeteorHold = s.PlayMeteorHold; scene.CMoon = s.PlayMoon; scene.CTrain = s.PlayTrain; scene.CCatMug = s.PlayCatMug;
            scene.CCatch = s.PlayCatch; scene.CDraw = s.PlayDraw; scene.CWeather = s.PlayWeather; scene.Surprises = s.PlaySurprises;
            scene.TrailStyle = s.TrailStyle; scene.TrailLength = s.TrailLength;
            scene.SetWeather(s.SceneWeather ? WeatherService.SceneKind(s) : "clear"); scene.SetMoonPhase(s.RealMoon ? Moon.Phase(DateTime.UtcNow) : -1);
            scene.SetFestival(Festivals.Today(s, DateTime.Now));
            scene.ClickStars = s.WallClickStars; scene.ClickLights = s.WallClickLights; scene.ClickWater = s.WallClickWater;
            scene.Parallax = s.WallParallax; scene.AllowShootingStars = s.SkyShooting;
            if (!s.WallParallax) scene.SetPointer(0, 0);
        }
        public bool IsRunning { get { return running; } }
        public void ClickAt(Point p)
        {
            if (!running) return;
            if (scene.Click(p.X - screen.X, p.Y - screen.Y, clock.Elapsed.TotalMilliseconds)) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try { scene.Paint(e.Graphics, clock.Elapsed.TotalMilliseconds); }
            catch (Exception) { }   // skip a frame rather than ever take down the wallpaper
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { frame.Dispose(); scene.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // Watches for clicks on the desktop itself (not on windows) and passes them to the wallpaper.
    static class DesktopClicks
    {
        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct MSLL { public int X, Y, Data, Flags, Time; public IntPtr Extra; }
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, int thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        static IntPtr hook;
        static HookProc proc;   // kept alive so it isn't garbage collected
        public static Action<Point> OnClick;
        static Point downAt;
        static System.Threading.SynchronizationContext ui;

        public static void Start()
        {
            if (hook != IntPtr.Zero) return;
            ui = System.Threading.SynchronizationContext.Current;
            proc = Callback;
            hook = SetWindowsHookEx(14, proc, GetModuleHandle(null), 0);   // WH_MOUSE_LL
        }
        public static void Stop() { if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } }

        static IntPtr Callback(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                int msg = w.ToInt32();
                MSLL info = (MSLL)Marshal.PtrToStructure(l, typeof(MSLL));
                Point p = new Point(info.X, info.Y);
                if (msg == 0x0201) downAt = p;   // left button down
                else if (msg == 0x0202 && Math.Abs(p.X - downAt.X) < 6 && Math.Abs(p.Y - downAt.Y) < 6 && OnClick != null)   // a click, not a drag
                {
                    StringBuilder sb = new StringBuilder(64);
                    WallpaperNative.GetClassName(WindowFromPoint(p), sb, 64);
                    if (sb.ToString() == "SysListView32" && ui != null)   // the desktop surface
                    {
                        Point cp = p;
                        ui.Post(delegate
                        {
                            try
                            {
                                AutomationElement el = AutomationElement.FromPoint(new System.Windows.Point(cp.X, cp.Y));
                                if (el != null && el.Current.ControlType == ControlType.ListItem) return;   // that was an icon
                            }
                            catch { }
                            if (OnClick != null) OnClick(cp);
                        }, null);
                    }
                }
            }
            return CallNextHookEx(hook, code, w, l);
        }
    }

    static class LiveWallpaper
    {
        static readonly List<WallpaperForm> forms = new List<WallpaperForm>();
        static Settings current;
        // true while at least one screen is actually showing the live wallpaper (not covered by windows)
        public static bool AnyShowing { get { foreach (WallpaperForm f in forms) if (f.IsShowing) return true; return false; } }
        static string unlockPick;
        static readonly Random rng = new Random();
        static bool hooked;

        public static string CurrentKey(Settings s)
        {
            if (s.WallMode == "daily") return SceneData.Keys[DateTime.Now.DayOfYear % SceneData.Keys.Length];
            if (s.WallMode == "unlock") { if (unlockPick == null) unlockPick = SceneData.Keys[rng.Next(SceneData.Keys.Length)]; return unlockPick; }
            return Array.IndexOf(SceneData.Keys, s.WallScene) >= 0 ? s.WallScene : "aurora";
        }

        static string builtSignature;
        static string Signature(Settings s)
        {
            return s.WallpaperOn + "|" + s.WallMode + "|" + s.WallScene + "|" + s.TrainEvery + "|" + s.RoomView + "|" + Screen.AllScreens.Length + "|" + s.WallMonitors;
        }

        public static void Apply(Settings s)
        {
            if (current == s && forms.Count > 0 && builtSignature == Signature(s))
            {
                foreach (WallpaperForm f in forms) f.UpdateOptions(s);   // just the switches changed: no restart, no flicker
                HookClicks();
                return;
            }
            current = s;
            if (!hooked)
            {
                hooked = true;
                SystemEvents.SessionSwitch += delegate(object o, SessionSwitchEventArgs e)
                {
                    if (e.Reason == SessionSwitchReason.SessionUnlock && current != null && current.WallMode == "unlock")
                    { unlockPick = SceneData.Keys[rng.Next(SceneData.Keys.Length)]; Rebuild(); }
                };
                SystemEvents.DisplaySettingsChanged += delegate { if (current != null && current.WallpaperOn) Rebuild(); };
            }
            Rebuild();
        }

        static string builtDay;
        public static void Rebuild()
        {
            bool had = forms.Count > 0;
            Stop(false);
            if (current == null || !current.WallpaperOn) { DesktopClicks.Stop(); if (had) RestoreDesktop(); return; }
            string key = SceneData.Resolve(CurrentKey(current), current);   // the same Cozy Room view on every monitor
            WallpaperNative.DesktopLayout layout = WallpaperNative.FindLayout();
            if (layout.Host == IntPtr.Zero) return;
            int screenIndex = 0;
            foreach (Screen sc in Screen.AllScreens)
            {
                string k = key;
                if (screenIndex > 0 && current.WallMonitors != "same")   // other screens: a different scene, steady for the day
                {
                    int baseIdx = Array.IndexOf(SceneData.Keys, CurrentKey(current)); if (baseIdx < 0) baseIdx = 0;
                    int idx = (baseIdx + screenIndex * 7 + DateTime.Now.DayOfYear) % SceneData.Keys.Length;
                    if (SceneData.Keys[idx] == CurrentKey(current)) idx = (idx + 1) % SceneData.Keys.Length;
                    k = SceneData.Resolve(SceneData.Keys[idx], current);
                }
                screenIndex++;
                SceneData data = SceneData.Load(k, current);   // each monitor gets its own copy
                if (data == null) continue;
                WallpaperForm f = new WallpaperForm(current, sc, data);
                f.Attach(layout);
                forms.Add(f);
            }
            builtDay = DateTime.Now.ToString("yyyyMMdd");
            builtSignature = Signature(current);
            HookClicks();
        }

        // called every minute by the clock, so "a new scene each day" switches over at midnight
        public static void CheckDay()
        {
            if (current != null && current.WallpaperOn && current.WallMode == "daily" && builtDay != DateTime.Now.ToString("yyyyMMdd")) Rebuild();
        }

        static void Stop(bool restore)
        {
            if (restore) DesktopClicks.Stop();
            foreach (WallpaperForm f in forms) { try { f.Close(); f.Dispose(); } catch { } }
            forms.Clear();
            if (restore) RestoreDesktop();
        }

        public static void Shutdown() { Stop(true); builtSignature = null; }

        static void HookClicks()
        {
            if (current != null && current.WallpaperOn && (current.WallClickStars || current.WallClickLights || current.WallClickWater))
            {
                DesktopClicks.OnClick = delegate(Point p) { foreach (WallpaperForm f in forms) if (f.ScreenBounds.Contains(p)) f.ClickAt(p); };
                DesktopClicks.Start();
            }
            else DesktopClicks.Stop();
        }

        // asks Windows to redraw the normal wallpaper where ours was
        static void RestoreDesktop()
        {
            try
            {
                string path = Convert.ToString(Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", ""));
                WallpaperNative.SystemParametersInfo(0x0014, 0, path, 0);   // SPI_SETDESKWALLPAPER, re-applies the current one
            }
            catch { }
        }
    }
}
