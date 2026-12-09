// Quest Cursor Lock - https://github.com/Iouzy/quest-cursor-lock - MIT License
// Keeps the PC mouse inside the Windows desktop when using Mixed Reality Link /
// Virtual Display on Meta Quest 3/3S, so it can't escape into Horizon OS.
// Used both by QuestCursorLock.ps1 (loaded at runtime) and compiled into QuestCursorLock.exe.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuestCursorLock {

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT {
        public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr extra;
    }

    static class Native {
        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SetWindowsHookEx(int idHook, HookProc cb, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool ClipCursor(ref RECT r);
        [DllImport("user32.dll")] public static extern bool GetClipCursor(out RECT r);
        [DllImport("user32.dll", EntryPoint = "ClipCursor")] public static extern bool ClipCursorNull(IntPtr r);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
    }

    class HotkeyWindow : NativeWindow {
        public event EventHandler Pressed;
        public HotkeyWindow() { CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m) {
            if (m.Msg == 0x0312 /* WM_HOTKEY */ && Pressed != null) Pressed(this, EventArgs.Empty);
            base.WndProc(ref m);
        }
    }

    public class App : ApplicationContext {
        const int WH_MOUSE_LL = 14;
        const int WM_MOUSEMOVE = 0x0200;
        const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
        const uint VK_L = 0x4C;

        static Native.HookProc hookProc;   // kept alive so the GC doesn't collect it
        static IntPtr hook = IntPtr.Zero;
        static volatile bool locked = false;
        static RECT box;
        static Rectangle lockedScreen;     // bounds of the monitor we locked to

        readonly int margin;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem toggleItem;
        readonly HotkeyWindow hotkeyWindow;
        readonly System.Windows.Forms.Timer reclipTimer;
        readonly bool hotkeyOk;

        public App(int margin, bool lockOnStart) {
            this.margin = margin;

            hookProc = HookCallback;
            hook = Native.SetWindowsHookEx(WH_MOUSE_LL, hookProc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) throw new Exception("Could not install the mouse hook.");

            // Windows drops ClipCursor whenever focus changes; re-apply it as a second layer.
            reclipTimer = new System.Windows.Forms.Timer();
            reclipTimer.Interval = 10;
            reclipTimer.Tick += delegate { Reclip(); };
            reclipTimer.Start();

            hotkeyWindow = new HotkeyWindow();
            hotkeyWindow.Pressed += delegate { Toggle(); };
            hotkeyOk = Native.RegisterHotKey(hotkeyWindow.Handle, 1, MOD_CONTROL | MOD_ALT | MOD_SHIFT | MOD_NOREPEAT, VK_L);

            toggleItem = new ToolStripMenuItem("Lock", null, delegate { Toggle(); });
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(toggleItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Exit", null, delegate { ExitThread(); }));

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { Toggle(); };
            tray.Visible = true;

            // Games often change resolution when they go fullscreen; rebuild the box when that happens.
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            if (lockOnStart) Lock(); else Unlock();

            string hk = hotkeyOk ? "Ctrl+Shift+Alt+L or double-click the tray icon to toggle."
                                 : "Ctrl+Shift+Alt+L is taken by another app - use the tray icon to toggle.";
            tray.ShowBalloonTip(3000, "Quest Cursor Lock", (locked ? "Cursor locked. " : "Cursor free. ") + hk, ToolTipIcon.Info);
        }

        void Toggle() { if (locked) Unlock(); else Lock(); }

        void Lock() {
            POINT p; Native.GetCursorPos(out p);
            LockTo(Screen.FromPoint(new Point(p.X, p.Y)).Bounds);
        }

        void LockTo(Rectangle s) {
            lockedScreen = s;
            int m = Math.Min(margin, Math.Min(s.Width, s.Height) / 4);   // never make the box absurdly small
            box.Left = s.Left + m; box.Top = s.Top + m;
            box.Right = s.Right - m; box.Bottom = s.Bottom - m;
            locked = true;
            Native.ClipCursor(ref box);
            UpdateUi();
        }

        // Re-apply the clip, unless the current one (e.g. a game confining the cursor to its
        // own window) already sits inside our box - overriding it would let the cursor wander.
        static void Reclip() {
            if (!locked) return;
            RECT c;
            if (Native.GetClipCursor(out c) && c.Left >= box.Left && c.Top >= box.Top &&
                c.Right <= box.Right && c.Bottom <= box.Bottom) return;
            Native.ClipCursor(ref box);
        }

        void OnDisplaySettingsChanged(object sender, EventArgs e) {
            if (!locked) return;
            // Find the same monitor again (its size may have changed) by its top-left corner.
            Screen target = Screen.PrimaryScreen;
            foreach (Screen sc in Screen.AllScreens)
                if (sc.Bounds.Contains(lockedScreen.Location)) { target = sc; break; }
            LockTo(target.Bounds);
        }

        void Unlock() {
            locked = false;
            Native.ClipCursorNull(IntPtr.Zero);
            UpdateUi();
        }

        void UpdateUi() {
            tray.Icon = locked ? SystemIcons.Shield : SystemIcons.Application;
            tray.Text = locked ? "Quest Cursor Lock - LOCKED" : "Quest Cursor Lock - free";
            toggleItem.Text = locked ? "Unlock (Ctrl+Shift+Alt+L)" : "Lock (Ctrl+Shift+Alt+L)";
        }

        static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam) {
            if (locked && nCode >= 0 && wParam.ToInt32() == WM_MOUSEMOVE) {
                MSLLHOOKSTRUCT m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                int x = Math.Max(box.Left, Math.Min(box.Right - 1, m.pt.X));
                int y = Math.Max(box.Top, Math.Min(box.Bottom - 1, m.pt.Y));
                if (x != m.pt.X || y != m.pt.Y) {
                    Native.SetCursorPos(x, y);   // pin the cursor to the edge of the box
                    return (IntPtr)1;            // and swallow the move that would leave it
                }
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        protected override void ExitThreadCore() {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            locked = false;
            Native.ClipCursorNull(IntPtr.Zero);
            if (hotkeyOk) Native.UnregisterHotKey(hotkeyWindow.Handle, 1);
            hotkeyWindow.DestroyHandle();
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            reclipTimer.Stop();
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }

        [STAThread]
        public static void Main(string[] args) {
            int margin = 100; bool lockOnStart = true;
            for (int i = 0; i < args.Length; i++) {
                string a = args[i].ToLowerInvariant();
                int parsed;
                if ((a == "--margin" || a == "-margin") && i + 1 < args.Length) {
                    if (int.TryParse(args[++i], out parsed) && parsed >= 0) margin = parsed;   // ignore junk, keep 100
                }
                else if (a == "--no-lock-on-start") lockOnStart = false;
            }
            try { Run(margin, lockOnStart); }
            catch (Exception e) { MessageBox.Show("Quest Cursor Lock failed to start:\n\n" + e.Message, "Quest Cursor Lock"); }
        }

        public static void Run(int margin, bool lockOnStart) {
            if (margin < 0) margin = 0;
            bool firstInstance;
            using (Mutex mutex = new Mutex(true, "QuestCursorLock_SingleInstance", out firstInstance)) {
                if (!firstInstance) {
                    MessageBox.Show("Quest Cursor Lock is already running (check the tray icon).", "Quest Cursor Lock");
                    return;
                }
                // Per-monitor DPI awareness, so screen bounds and hook coordinates are both in real
                // pixels even with monitors at different scaling. Falls back on older Windows.
                bool dpiSet = false;
                try { dpiSet = Native.SetProcessDpiAwarenessContext(new IntPtr(-4) /* PER_MONITOR_AWARE_V2 */); }
                catch (EntryPointNotFoundException) { }
                if (!dpiSet) Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.Run(new App(margin, lockOnStart));
            }
        }
    }
}
