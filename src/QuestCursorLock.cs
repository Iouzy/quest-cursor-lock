// Quest Cursor Lock - https://github.com/Iouzy/quest-cursor-lock - MIT License
// Keeps the PC mouse inside the Windows desktop when using Mixed Reality Link /
// Virtual Display on Meta Quest 3/3S, so it can't escape into Horizon OS.
// Used both by QuestCursorLock.ps1 (loaded at runtime) and compiled into QuestCursorLock.exe.
// Keep it to C# 5: that is what Windows' built-in compiler (and so the script version) supports.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Reflection;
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
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
    }

    // ---------------------------------------------------------------- settings

    class Settings {
        public Keys Hotkey = Keys.Control | Keys.Shift | Keys.Alt | Keys.L;   // Keys.None = no hotkey
        public int Margin = 100;
        public bool LockOnStart = true;
        public bool AllMonitors = false;
        public bool Sound = false;
        public bool Notify = false;

        static string Folder {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuestCursorLock"); }
        }
        static string FilePath { get { return Path.Combine(Folder, "settings.ini"); } }

        public static Settings Load() {
            Settings s = new Settings();
            try {
                if (!File.Exists(FilePath)) return s;
                foreach (string line in File.ReadAllLines(FilePath)) {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                    int n;
                    if (k == "hotkey" && int.TryParse(v, out n)) s.Hotkey = (Keys)n;
                    else if (k == "margin" && int.TryParse(v, out n) && n >= 0) s.Margin = n;
                    else if (k == "lockonstart") s.LockOnStart = v == "1";
                    else if (k == "allmonitors") s.AllMonitors = v == "1";
                    else if (k == "sound") s.Sound = v == "1";
                    else if (k == "notify") s.Notify = v == "1";
                }
            } catch (Exception) { }   // a broken file just means defaults
            return s;
        }

        public void Save() {
            Directory.CreateDirectory(Folder);
            File.WriteAllLines(FilePath, new string[] {
                "; Quest Cursor Lock settings - edit them from the tray icon > Settings",
                "Hotkey=" + (int)Hotkey,
                "Margin=" + Margin,
                "LockOnStart=" + (LockOnStart ? 1 : 0),
                "AllMonitors=" + (AllMonitors ? 1 : 0),
                "Sound=" + (Sound ? 1 : 0),
                "Notify=" + (Notify ? 1 : 0),
            });
        }

        public static string Describe(Keys k) {
            if ((k & Keys.KeyCode) == Keys.None) return "None";
            return DescribeModifiers(k) + KeyName(k & Keys.KeyCode);
        }

        public static string DescribeModifiers(Keys k) {
            string s = "";
            if ((k & Keys.Control) != 0) s += "Ctrl+";
            if ((k & Keys.Shift) != 0) s += "Shift+";
            if ((k & Keys.Alt) != 0) s += "Alt+";
            return s;
        }

        static string KeyName(Keys key) {
            if (key >= Keys.D0 && key <= Keys.D9) return ((int)(key - Keys.D0)).ToString();
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9) return "Num " + (int)(key - Keys.NumPad0);
            switch (key) {
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.Next: return "PageDown";
                case Keys.Prior: return "PageUp";
                case Keys.Return: return "Enter";
                case Keys.Capital: return "CapsLock";
                case Keys.Scroll: return "ScrollLock";
                default: return key.ToString();
            }
        }
    }

    // "Start with Windows": a value under HKCU\...\Run, no admin rights needed.
    static class Startup {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "QuestCursorLock";

        public static bool Enabled {
            get {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(Name) != null;
            }
        }

        public static void Set(bool on, string command) {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) {
                if (on) k.SetValue(Name, command + " --autostart");
                else if (k.GetValue(Name) != null) k.DeleteValue(Name);
            }
        }
    }

    // ---------------------------------------------------------------- settings window

    // A box that records a key combination instead of text.
    class HotkeyBox : TextBox {
        Keys value;
        public Keys Value {
            get { return value; }
            set { this.value = value; Text = Settings.Describe(value); }
        }

        public HotkeyBox() { ReadOnly = true; BackColor = SystemColors.Window; ShortcutsEnabled = false; Cursor = Cursors.Arrow; }

        protected override bool IsInputKey(Keys k) { return (k & Keys.KeyCode) != Keys.Tab && (k & Keys.KeyCode) != Keys.Escape; }

        protected override void OnKeyDown(KeyEventArgs e) {
            e.Handled = true; e.SuppressKeyPress = true;
            Keys key = e.KeyCode;
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin) {
                Text = Settings.DescribeModifiers(e.Modifiers) + "...";
                return;
            }
            if ((key == Keys.Back || key == Keys.Delete) && e.Modifiers == Keys.None) { Value = Keys.None; return; }
            bool fKey = key >= Keys.F1 && key <= Keys.F24;
            if (e.Modifiers == Keys.None && !fKey) { Text = "Add Ctrl, Alt or Shift"; return; }
            Value = key | e.Modifiers;
        }

        protected override void OnKeyUp(KeyEventArgs e) {
            if (Text.EndsWith("...") || Text.StartsWith("Add ")) Text = Settings.Describe(value);
        }

        protected override void OnEnter(EventArgs e) { base.OnEnter(e); BeginInvoke((MethodInvoker)delegate { SelectionLength = 0; }); }

        protected override void OnLostFocus(EventArgs e) { Text = Settings.Describe(value); base.OnLostFocus(e); }
    }

    class SettingsForm : Form {
        readonly App app;
        readonly HotkeyBox hotkey = new HotkeyBox();
        readonly NumericUpDown margin = new NumericUpDown();
        readonly ComboBox area = new ComboBox();
        readonly CheckBox lockOnStart = new CheckBox(), startWithWindows = new CheckBox(), sound = new CheckBox(), notify = new CheckBox();

        public SettingsForm(App app, Settings s, Icon icon) {
            this.app = app;
            Text = "Quest Cursor Lock " + App.Version + " - Settings";
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);
            ShowInTaskbar = true;

            TableLayoutPanel t = new TableLayoutPanel();
            t.AutoSize = true; t.AutoSizeMode = AutoSizeMode.GrowAndShrink; t.ColumnCount = 2;
            t.Location = new Point(Padding.Left, Padding.Top);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            hotkey.Value = s.Hotkey; hotkey.Width = 200;
            AddRow(t, "Lock / unlock shortcut:", hotkey);
            AddHint(t, "Click the box and press the new shortcut. Backspace = no shortcut.");

            margin.Minimum = 0; margin.Maximum = 2000; margin.Value = Math.Min(2000, s.Margin); margin.Width = 80;
            AddRow(t, "Distance from screen edges (px):", margin);
            AddHint(t, "Raise it if the cursor still escapes, lower it if the area feels small.");

            area.DropDownStyle = ComboBoxStyle.DropDownList; area.Width = 200;
            area.Items.Add("Monitor the cursor is on");
            area.Items.Add("All monitors");
            area.SelectedIndex = s.AllMonitors ? 1 : 0;
            AddRow(t, "Keep the cursor on:", area);
            AddHint(t, "\"All monitors\" lets it move between screens but not off the outer edges.");

            lockOnStart.Text = "Lock as soon as the app starts"; lockOnStart.Checked = s.LockOnStart;
            startWithWindows.Text = "Start with Windows"; startWithWindows.Checked = Startup.Enabled;
            sound.Text = "Play a sound when locking / unlocking"; sound.Checked = s.Sound;
            notify.Text = "Show a notification when locking / unlocking"; notify.Checked = s.Notify;
            foreach (CheckBox c in new CheckBox[] { lockOnStart, startWithWindows, sound, notify }) {
                c.AutoSize = true; c.Margin = new Padding(3, 6, 3, 0);
                t.Controls.Add(c); t.SetColumnSpan(c, 2);
            }

            FlowLayoutPanel bottom = new FlowLayoutPanel();
            bottom.AutoSize = true; bottom.Anchor = AnchorStyles.Right; bottom.Margin = new Padding(0, 16, 0, 0);
            LinkLabel link = new LinkLabel();
            link.Text = "Project page / help"; link.AutoSize = true; link.Margin = new Padding(3, 8, 24, 0);
            link.LinkClicked += delegate { OpenUrl(App.Url); };
            Button ok = new Button(), cancel = new Button();
            ok.Text = "Save"; cancel.Text = "Cancel";
            ok.AutoSize = true; cancel.AutoSize = true;
            ok.Click += delegate { Save(); };
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok; CancelButton = cancel;
            bottom.Controls.Add(link); bottom.Controls.Add(ok); bottom.Controls.Add(cancel);
            t.Controls.Add(bottom); t.SetColumnSpan(bottom, 2);

            Controls.Add(t);
        }

        static void AddRow(TableLayoutPanel t, string label, Control c) {
            Label l = new Label();
            l.Text = label; l.AutoSize = true; l.Anchor = AnchorStyles.Left; l.Margin = new Padding(3, 10, 12, 0);
            c.Margin = new Padding(3, 8, 3, 0);
            t.Controls.Add(l); t.Controls.Add(c);
        }

        static void AddHint(TableLayoutPanel t, string text) {
            Label l = new Label();
            l.Text = text; l.AutoSize = true; l.ForeColor = SystemColors.GrayText; l.Margin = new Padding(3, 2, 3, 4);
            t.Controls.Add(l); t.SetColumnSpan(l, 2);
        }

        void Save() {
            Settings s = new Settings();
            s.Hotkey = hotkey.Value;
            s.Margin = (int)margin.Value;
            s.AllMonitors = area.SelectedIndex == 1;
            s.LockOnStart = lockOnStart.Checked;
            s.Sound = sound.Checked;
            s.Notify = notify.Checked;
            string error = app.Apply(s, startWithWindows.Checked);
            if (error != null) { MessageBox.Show(this, error, "Quest Cursor Lock", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            DialogResult = DialogResult.OK;
            Close();
        }

        public static void OpenUrl(string url) {
            try { Process.Start(url); } catch (Exception) { }
        }
    }

    class HotkeyWindow : NativeWindow {
        public event EventHandler Pressed;
        public HotkeyWindow() { CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m) {
            if (m.Msg == 0x0312 /* WM_HOTKEY */ && Pressed != null) Pressed(this, EventArgs.Empty);
            base.WndProc(ref m);
        }
    }

    // ---------------------------------------------------------------- the app

    public class App : ApplicationContext {
        public const string Url = "https://github.com/Iouzy/quest-cursor-lock";
        const int WH_MOUSE_LL = 14;
        const int WM_MOUSEMOVE = 0x0200;
        const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
        const int HOTKEY_ID = 1;

        static Native.HookProc hookProc;   // kept alive so the GC doesn't collect it
        static IntPtr hook = IntPtr.Zero;
        static volatile bool locked = false;
        static RECT[] zones = new RECT[0]; // where the cursor may be (one per monitor)
        static RECT clipBox;               // bounding box of the zones, for ClipCursor
        static Rectangle lockedScreen;     // bounds of the monitor we locked to

        Settings settings;
        readonly string launchCommand;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem toggleItem;
        readonly HotkeyWindow hotkeyWindow;
        readonly System.Windows.Forms.Timer reclipTimer;
        readonly Icon lockedIcon, freeIcon, windowIcon;
        readonly Control invoker;
        readonly RegisteredWaitHandle showSettingsWait;
        bool hotkeyRegistered;
        SettingsForm settingsForm;

        public static string Version {
            get {
                object[] a = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
                return a.Length > 0 ? "v" + ((AssemblyInformationalVersionAttribute)a[0]).InformationalVersion : "(script)";
            }
        }

        App(Settings settings, string launchCommand, EventWaitHandle showSettingsSignal, bool autostart, bool openSettings) {
            this.settings = settings;
            this.launchCommand = launchCommand;

            invoker = new Control();
            invoker.CreateControl();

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
            hotkeyRegistered = RegisterHotkey(settings.Hotkey);

            int iconSize = SystemInformation.SmallIconSize.Width;
            lockedIcon = MakeIcon(Color.FromArgb(30, 136, 229), Color.FromArgb(200, 228, 255), iconSize);
            freeIcon = MakeIcon(Color.FromArgb(117, 117, 117), Color.FromArgb(214, 214, 214), iconSize);
            windowIcon = MakeIcon(Color.FromArgb(30, 136, 229), Color.FromArgb(200, 228, 255), 32);

            toggleItem = new ToolStripMenuItem("Lock", null, delegate { Toggle(); });
            toggleItem.Font = new Font(toggleItem.Font, FontStyle.Bold);
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(toggleItem);
            menu.Items.Add(new ToolStripMenuItem("Settings...", null, delegate { ShowSettings(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Help / project page", null, delegate { SettingsForm.OpenUrl(Url); }));
            menu.Items.Add(new ToolStripMenuItem("Exit", null, delegate { ExitThread(); }));

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { Toggle(); };
            tray.Visible = true;

            // Games often change resolution when they go fullscreen; rebuild the area when that happens.
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            // Starting the app again (e.g. from the Start menu) opens the settings of this instance.
            showSettingsWait = ThreadPool.RegisterWaitForSingleObject(showSettingsSignal,
                delegate { invoker.BeginInvoke((MethodInvoker)ShowSettings); }, null, -1, false);

            // Keep the Start with Windows entry pointing at wherever the app is now.
            try { if (Startup.Enabled) Startup.Set(true, launchCommand); } catch (Exception) { }

            if (settings.LockOnStart) Lock(); else Unlock();

            if (!autostart) {
                string hk = !hotkeyRegistered
                    ? (settings.Hotkey == Keys.None ? "No shortcut set" : Settings.Describe(settings.Hotkey) + " is taken by another app")
                      + " - double-click the tray icon to toggle, right-click for settings."
                    : Settings.Describe(settings.Hotkey) + " or double-click the tray icon to toggle. Right-click it for settings.";
                tray.ShowBalloonTip(3000, "Quest Cursor Lock", (locked ? "Cursor locked. " : "Cursor free. ") + hk, ToolTipIcon.Info);
            }
            if (openSettings) invoker.BeginInvoke((MethodInvoker)ShowSettings);
        }

        // ---- hotkey

        bool RegisterHotkey(Keys k) {
            if ((k & Keys.KeyCode) == Keys.None) return false;
            uint mods = MOD_NOREPEAT;
            if ((k & Keys.Control) != 0) mods |= MOD_CONTROL;
            if ((k & Keys.Shift) != 0) mods |= MOD_SHIFT;
            if ((k & Keys.Alt) != 0) mods |= MOD_ALT;
            return Native.RegisterHotKey(hotkeyWindow.Handle, HOTKEY_ID, mods, (uint)(k & Keys.KeyCode));
        }

        void UnregisterHotkey() {
            if (hotkeyRegistered) Native.UnregisterHotKey(hotkeyWindow.Handle, HOTKEY_ID);
            hotkeyRegistered = false;
        }

        // ---- settings

        void ShowSettings() {
            if (settingsForm != null) { settingsForm.WindowState = FormWindowState.Normal; settingsForm.Activate(); return; }
            UnregisterHotkey();   // so pressing the current shortcut in the box doesn't toggle the lock
            settingsForm = new SettingsForm(this, settings, windowIcon);
            settingsForm.FormClosed += delegate {
                settingsForm = null;
                hotkeyRegistered = RegisterHotkey(settings.Hotkey);
                if (locked) { BuildZones(); Native.ClipCursor(ref clipBox); }   // new margin / area
                UpdateUi();
            };
            settingsForm.Show();
            settingsForm.Activate();
        }

        // Returns an error message, or null when everything was applied and saved.
        internal string Apply(Settings s, bool startWithWindows) {
            if ((s.Hotkey & Keys.KeyCode) != Keys.None) {
                if (!RegisterHotkey(s.Hotkey))
                    return Settings.Describe(s.Hotkey) + " is already used by another app. Pick another shortcut.";
                Native.UnregisterHotKey(hotkeyWindow.Handle, HOTKEY_ID);   // re-registered when the window closes
            }
            settings = s;
            try { s.Save(); } catch (Exception e) { return "Could not save the settings: " + e.Message; }
            try { Startup.Set(startWithWindows, launchCommand); } catch (Exception e) { return "Could not change Start with Windows: " + e.Message; }
            return null;
        }

        // ---- lock

        void Toggle() { if (locked) Unlock(); else Lock(); }

        void Lock() { Lock(true); }
        void Lock(bool feedback) {
            POINT p; Native.GetCursorPos(out p);
            lockedScreen = Screen.FromPoint(new Point(p.X, p.Y)).Bounds;
            BuildZones();
            locked = true;
            Native.ClipCursor(ref clipBox);
            UpdateUi();
            if (feedback) Feedback();
        }

        void Unlock() { Unlock(true); }
        void Unlock(bool feedback) {
            locked = false;
            Native.ClipCursorNull(IntPtr.Zero);
            UpdateUi();
            if (feedback) Feedback();
        }

        void Feedback() {
            if (settings.Sound) (locked ? SystemSounds.Asterisk : SystemSounds.Beep).Play();
            if (settings.Notify) tray.ShowBalloonTip(1000, "Quest Cursor Lock", locked ? "Cursor locked" : "Cursor free", ToolTipIcon.None);
        }

        // One zone per monitor in use: the monitor shrunk by the margin, except on sides that
        // touch another monitor in use, so the cursor can still cross over to it.
        void BuildZones() {
            List<Rectangle> mons = new List<Rectangle>();
            if (settings.AllMonitors) foreach (Screen sc in Screen.AllScreens) mons.Add(sc.Bounds);
            else mons.Add(lockedScreen);

            RECT[] z = new RECT[mons.Count];
            RECT clip = new RECT();
            for (int i = 0; i < mons.Count; i++) {
                Rectangle s = mons[i];
                int m = Math.Min(settings.Margin, Math.Min(s.Width, s.Height) / 4);   // never make the area absurdly small
                bool l = false, t = false, r = false, b = false;
                foreach (Rectangle o in mons) {
                    if (o == s) continue;
                    bool vOverlap = o.Top < s.Bottom && o.Bottom > s.Top, hOverlap = o.Left < s.Right && o.Right > s.Left;
                    if (vOverlap && o.Right == s.Left) l = true;
                    if (vOverlap && o.Left == s.Right) r = true;
                    if (hOverlap && o.Bottom == s.Top) t = true;
                    if (hOverlap && o.Top == s.Bottom) b = true;
                }
                z[i].Left = s.Left + (l ? 0 : m); z[i].Top = s.Top + (t ? 0 : m);
                z[i].Right = s.Right - (r ? 0 : m); z[i].Bottom = s.Bottom - (b ? 0 : m);
                if (i == 0) clip = z[i];
                else {
                    clip.Left = Math.Min(clip.Left, z[i].Left); clip.Top = Math.Min(clip.Top, z[i].Top);
                    clip.Right = Math.Max(clip.Right, z[i].Right); clip.Bottom = Math.Max(clip.Bottom, z[i].Bottom);
                }
            }
            zones = z;
            clipBox = clip;
        }

        // Re-apply the clip, unless the current one (e.g. a game confining the cursor to its
        // own window) already sits inside our area - overriding it would let the cursor wander.
        static void Reclip() {
            if (!locked) return;
            RECT c;
            if (Native.GetClipCursor(out c) && c.Left >= clipBox.Left && c.Top >= clipBox.Top &&
                c.Right <= clipBox.Right && c.Bottom <= clipBox.Bottom) return;
            Native.ClipCursor(ref clipBox);
        }

        void OnDisplaySettingsChanged(object sender, EventArgs e) {
            if (!locked) return;
            // Find the same monitor again (its size may have changed) by its top-left corner.
            Screen target = Screen.PrimaryScreen;
            foreach (Screen sc in Screen.AllScreens)
                if (sc.Bounds.Contains(lockedScreen.Location)) { target = sc; break; }
            lockedScreen = target.Bounds;
            BuildZones();
            Native.ClipCursor(ref clipBox);
        }

        void UpdateUi() {
            tray.Icon = locked ? lockedIcon : freeIcon;
            string hk = hotkeyRegistered ? " (" + Settings.Describe(settings.Hotkey) + ")" : "";
            tray.Text = Trim63("Quest Cursor Lock - " + (locked ? "LOCKED" : "free") + hk);
            toggleItem.Text = (locked ? "Unlock" : "Lock") + hk;
        }

        static string Trim63(string s) { return s.Length > 63 ? s.Substring(0, 63) : s; }   // NotifyIcon limit

        static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam) {
            if (locked && nCode >= 0 && wParam.ToInt32() == WM_MOUSEMOVE) {
                MSLLHOOKSTRUCT m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                RECT[] z = zones;
                int bestX = m.pt.X, bestY = m.pt.Y; long best = long.MaxValue;
                for (int i = 0; i < z.Length; i++) {
                    int x = Math.Max(z[i].Left, Math.Min(z[i].Right - 1, m.pt.X));
                    int y = Math.Max(z[i].Top, Math.Min(z[i].Bottom - 1, m.pt.Y));
                    long d = (long)(x - m.pt.X) * (x - m.pt.X) + (long)(y - m.pt.Y) * (y - m.pt.Y);
                    if (d < best) { best = d; bestX = x; bestY = y; }
                    if (d == 0) break;
                }
                if (best > 0 && best != long.MaxValue) {
                    Native.SetCursorPos(bestX, bestY);   // pin the cursor to the edge of the area
                    return (IntPtr)1;                    // and swallow the move that would leave it
                }
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        // ---- icon

        // The app icon (same design as assets/icon.ico): a rounded square with a box and a
        // cursor inside. Drawn here so the script version, which has no .ico, gets it too.
        static Icon MakeIcon(Color fill, Color frame, int size) {
            using (Bitmap bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp)) {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float n = size;
                using (GraphicsPath bg = RoundedRect(n * 0.04f, n * 0.04f, n * 0.92f, n * 0.92f, n * 0.22f))
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, bg);
                using (GraphicsPath box = RoundedRect(n * 0.17f, n * 0.17f, n * 0.66f, n * 0.66f, n * 0.08f))
                using (Pen p = new Pen(frame, Math.Max(1f, n * 0.07f))) g.DrawPath(p, box);
                float[,] arrow = { { 0, 0 }, { 0, 12 }, { 3, 9 }, { 5.5f, 14 }, { 8, 13 }, { 5.5f, 8.5f }, { 9.5f, 8.5f } };
                PointF[] pts = new PointF[arrow.GetLength(0)];
                float scale = n * 0.50f / 16, ox = n * 0.35f, oy = n * 0.26f;
                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(ox + arrow[i, 0] * scale, oy + arrow[i, 1] * scale);
                g.FillPolygon(Brushes.White, pts);

                IntPtr h = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(h).Clone(); }   // Clone owns its handle;
                finally { Native.DestroyIcon(h); }                  // the original must be freed.
            }
        }

        static GraphicsPath RoundedRect(float x, float y, float w, float h, float r) {
            float d = r * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // ---- shutdown

        protected override void ExitThreadCore() {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            showSettingsWait.Unregister(null);
            if (settingsForm != null) settingsForm.Close();
            locked = false;
            Native.ClipCursorNull(IntPtr.Zero);
            UnregisterHotkey();
            hotkeyWindow.DestroyHandle();
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            reclipTimer.Stop();
            tray.Visible = false;
            tray.Dispose();
            lockedIcon.Dispose(); freeIcon.Dispose(); windowIcon.Dispose();
            invoker.Dispose();
            base.ExitThreadCore();
        }

        // ---- entry points

        [STAThread]
        public static void Main(string[] args) {
            try { Run(args, "\"" + Application.ExecutablePath + "\""); }
            catch (Exception e) { MessageBox.Show("Quest Cursor Lock failed to start:\n\n" + e.Message, "Quest Cursor Lock"); }
        }

        // args: --margin N, --no-lock-on-start, --all-monitors, --settings, --autostart.
        // Command-line options apply to this run only; the Settings window saves for good.
        // launchCommand: how Windows should start the app ("Start with Windows").
        public static void Run(string[] args, string launchCommand) {
            Settings s = Settings.Load();
            bool autostart = false, openSettings = false;
            for (int i = 0; args != null && i < args.Length; i++) {
                string a = args[i].ToLowerInvariant().TrimStart('-');
                int n;
                if (a == "margin" && i + 1 < args.Length) {
                    if (int.TryParse(args[++i], out n) && n >= 0) s.Margin = n;   // ignore junk
                }
                else if (a == "no-lock-on-start") s.LockOnStart = false;
                else if (a == "lock-on-start") s.LockOnStart = true;
                else if (a == "all-monitors") s.AllMonitors = true;
                else if (a == "settings") openSettings = true;
                else if (a == "autostart") autostart = true;
            }

            bool firstInstance;
            using (Mutex mutex = new Mutex(true, "QuestCursorLock_SingleInstance", out firstInstance))
            using (EventWaitHandle showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, "QuestCursorLock_ShowSettings")) {
                if (!firstInstance) {
                    if (!autostart) showSettings.Set();   // the running copy opens its settings
                    return;
                }
                // Per-monitor DPI awareness, so screen bounds and hook coordinates are both in real
                // pixels even with monitors at different scaling. Falls back on older Windows.
                bool dpiSet = false;
                try { dpiSet = Native.SetProcessDpiAwarenessContext(new IntPtr(-4) /* PER_MONITOR_AWARE_V2 */); }
                catch (EntryPointNotFoundException) { }
                if (!dpiSet) Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.Run(new App(s, launchCommand, showSettings, autostart, openSettings));
            }
        }
    }
}
