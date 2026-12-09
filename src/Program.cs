using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Simple Audio Switcher")]
[assembly: AssemblyProduct("Simple Audio Switcher")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace SimpleAudioSwitcher
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--selftest")
            {
                SelfTest(args[1]);
                return;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "SimpleAudioSwitcher_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("Simple Audio Switcher is already running. Look for its icon in the system tray (bottom-right, near the clock).",
                        "Simple Audio Switcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
                GC.KeepAlive(mutex);
            }
        }

        // Used by the GitHub build to check the audio and window code actually runs.
        private static void SelfTest(string reportPath)
        {
            var report = new System.Text.StringBuilder();
            try
            {
                var devices = AudioDevices.GetPlaybackDevices();
                report.AppendLine("devices=" + devices.Count);
                foreach (var d in devices)
                    report.AppendLine("  " + d.Name + (d.IsDefault ? " [default]" : ""));

                var b = new HotkeyBinding();
                b.DeviceId = "test-id";
                b.DeviceName = "Speakers (2- Sound BlasterX Katana)";
                b.Modifiers = Hotkeys.ModControl | Hotkeys.ModAlt;
                b.Key = Keys.D1;
                report.AppendLine("hotkey=" + b.HotkeyText);
                report.AppendLine("normalized=" + Settings.NormalizeName(b.DeviceName));

                Application.EnableVisualStyles();
                using (var hk = new Hotkeys())
                {
                    var failed = hk.RegisterAll(new List<HotkeyBinding> { b });
                    report.AppendLine("hotkeyRegistered=" + (failed.Count == 0));
                }
                using (var form = new SettingsForm())
                {
                    form.Show();
                    Application.DoEvents();
                    report.AppendLine("settingsForm=" + form.ClientSize.Width + "x" + form.ClientSize.Height);
                    form.Close();
                }
                using (var icon = TrayIcon.Create())
                    report.AppendLine("icon=" + icon.Width + "x" + icon.Height);
                report.AppendLine("RESULT=OK");
            }
            catch (Exception ex)
            {
                report.AppendLine("RESULT=FAIL " + ex);
            }
            System.IO.File.WriteAllText(reportPath, report.ToString());
        }
    }

    internal class TrayContext : ApplicationContext
    {
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly Hotkeys _hotkeys;
        private SettingsForm _settings;

        public TrayContext()
        {
            Settings.Load();

            _menu = new ContextMenuStrip();
            _menu.Opening += delegate { BuildMenu(); };

            _tray = new NotifyIcon();
            _tray.Icon = TrayIcon.Create();
            _tray.Text = "Simple Audio Switcher";
            _tray.ContextMenuStrip = _menu;
            _tray.Visible = true;
            _tray.MouseUp += OnTrayMouseUp;
            _tray.DoubleClick += delegate { OpenSettings(); };

            _hotkeys = new Hotkeys();
            _hotkeys.Pressed += OnHotkey;
            RegisterHotkeys(true);

            if (Settings.Bindings.Count == 0)
                OpenSettings();
        }

        private void OnTrayMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
                return;
            // Show the same menu on left-click as on right-click.
            var show = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
            if (show != null)
                show.Invoke(_tray, null);
        }

        private void BuildMenu()
        {
            _menu.Items.Clear();

            var header = new ToolStripMenuItem("Switch sound to:");
            header.Enabled = false;
            _menu.Items.Add(header);

            List<AudioDevice> devices;
            try
            {
                devices = AudioDevices.GetPlaybackDevices();
            }
            catch (Exception ex)
            {
                devices = new List<AudioDevice>();
                _menu.Items.Add(new ToolStripMenuItem("Couldn't read sound devices: " + ex.Message) { Enabled = false });
            }

            foreach (var d in devices)
            {
                var device = d;
                string hotkey = "";
                foreach (var b in Settings.Bindings)
                {
                    if (string.Equals(b.DeviceId, d.Id, StringComparison.OrdinalIgnoreCase)
                        || Settings.NormalizeName(b.DeviceName) == Settings.NormalizeName(d.Name))
                    {
                        hotkey = b.HotkeyText;
                        break;
                    }
                }
                var item = new ToolStripMenuItem(d.Name);
                item.Checked = d.IsDefault;
                item.ShortcutKeyDisplayString = hotkey;
                item.Click += delegate { SwitchTo(device); };
                _menu.Items.Add(item);
            }

            _menu.Items.Add(new ToolStripSeparator());
            var setup = new ToolStripMenuItem("Set up hotkeys...");
            setup.Font = new Font(setup.Font, FontStyle.Bold);
            setup.Click += delegate { OpenSettings(); };
            _menu.Items.Add(setup);

            var sound = new ToolStripMenuItem("Windows sound settings");
            sound.Click += delegate
            {
                try { System.Diagnostics.Process.Start("ms-settings:sound"); } catch { }
            };
            _menu.Items.Add(sound);

            _menu.Items.Add(new ToolStripSeparator());
            var exit = new ToolStripMenuItem("Exit");
            exit.Click += delegate { ExitThread(); };
            _menu.Items.Add(exit);
        }

        private void OpenSettings()
        {
            if (_settings != null && !_settings.IsDisposed)
            {
                _settings.Activate();
                return;
            }

            // Turn hotkeys off while editing so pressing one types it into the box instead of switching.
            _hotkeys.UnregisterAll();
            _settings = new SettingsForm();
            _settings.FormClosed += delegate
            {
                _settings = null;
                RegisterHotkeys(true);
            };
            _settings.Show();
            _settings.Activate();
        }

        private void RegisterHotkeys(bool warn)
        {
            var failed = _hotkeys.RegisterAll(Settings.Bindings);
            if (warn && failed.Count > 0)
            {
                var names = new List<string>();
                foreach (var b in failed)
                    names.Add(b.HotkeyText + " (" + b.DeviceName + ")");
                _tray.ShowBalloonTip(5000, "Some hotkeys are taken",
                    "Another program already uses: " + string.Join(", ", names.ToArray()) + ". Pick different keys in Set up hotkeys.",
                    ToolTipIcon.Warning);
            }
        }

        private void OnHotkey(int index)
        {
            if (index < 0 || index >= Settings.Bindings.Count)
                return;
            var binding = Settings.Bindings[index];

            List<AudioDevice> devices;
            try
            {
                devices = AudioDevices.GetPlaybackDevices();
            }
            catch
            {
                return;
            }

            var device = Settings.Resolve(binding, devices);
            if (device == null)
            {
                Popup.ShowMessage(binding.DeviceName, "isn't connected", true);
                return;
            }
            SwitchTo(device);
        }

        private void SwitchTo(AudioDevice device)
        {
            bool ok;
            try
            {
                ok = AudioDevices.SetDefault(device.Id);
            }
            catch
            {
                ok = false;
            }

            if (!ok)
                Popup.ShowMessage(device.Name, "Windows didn't accept the switch", true);
            else if (Settings.ShowPopup)
                Popup.ShowMessage(device.Name, "is now playing all sound", false);
        }

        protected override void ExitThreadCore()
        {
            _hotkeys.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            base.ExitThreadCore();
        }
    }

    /// <summary>Small popup in the bottom-right corner that disappears by itself. Never steals focus from a game.</summary>
    internal class Popup : Form
    {
        private static Popup _current;
        private readonly System.Windows.Forms.Timer _timer;

        public static void ShowMessage(string deviceName, string message, bool isWarning)
        {
            if (_current != null && !_current.IsDisposed)
                _current.Close();
            _current = new Popup(deviceName, message, isWarning);
            _current.Show();
        }

        private Popup(string deviceName, string message, bool isWarning)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = isWarning ? Color.FromArgb(120, 40, 30) : Color.FromArgb(32, 32, 32);
            Padding = new Padding(14, 10, 14, 10);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var title = new Label();
            title.Text = deviceName;
            title.ForeColor = Color.White;
            title.Font = new Font("Segoe UI Semibold", 11f);
            title.AutoSize = true;
            title.MaximumSize = new Size(420, 0);

            var sub = new Label();
            sub.Text = message;
            sub.ForeColor = Color.FromArgb(210, 210, 210);
            sub.Font = new Font("Segoe UI", 9f);
            sub.AutoSize = true;

            var stack = new FlowLayoutPanel();
            stack.FlowDirection = FlowDirection.TopDown;
            stack.AutoSize = true;
            stack.BackColor = Color.Transparent;
            stack.Controls.Add(title);
            stack.Controls.Add(sub);
            Controls.Add(stack);

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 1800;
            _timer.Tick += delegate { Close(); };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */ | 0x00000008 /* WS_EX_TOPMOST */;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
            _timer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Dispose();
            base.OnFormClosed(e);
        }
    }

    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SimpleAudioSwitcher";

        public static bool IsEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(ValueName) != null;
        }

        public static void Set(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled)
                    key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
                else if (key.GetValue(ValueName) != null)
                    key.DeleteValue(ValueName);
            }
        }
    }

    internal static class TrayIcon
    {
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        /// <summary>Draws a white speaker on a blue circle.</summary>
        public static Icon Create()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var bg = new SolidBrush(Color.FromArgb(0, 120, 215)))
                        g.FillEllipse(bg, 1, 1, 30, 30);
                    using (var white = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(white, 7, 12, 5, 8);
                        g.FillPolygon(white, new[] { new Point(11, 12), new Point(17, 7), new Point(17, 25), new Point(11, 20) });
                    }
                    using (var pen = new Pen(Color.White, 2f))
                    {
                        g.DrawArc(pen, 15, 11, 7, 10, -60, 120);
                        g.DrawArc(pen, 15, 7, 12, 18, -60, 120);
                    }
                }
                IntPtr h = bmp.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                DestroyIcon(h);
                return icon;
            }
        }
    }
}
