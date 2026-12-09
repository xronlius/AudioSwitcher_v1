using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SimpleAudioSwitcher
{
    /// <summary>One row per sound device: click the box, press the keys you want, Save.</summary>
    public class SettingsForm : Form
    {
        [DllImport("user32.dll")]
        private static extern short GetKeyState(int vk);

        private class Row
        {
            public string DeviceId;
            public string DeviceName;
            public TextBox Box;
            public uint Mods;
            public Keys Key;
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly CheckBox _popup;
        private readonly CheckBox _startup;

        public SettingsForm()
        {
            Text = "Simple Audio Switcher - Hotkeys";
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            Icon = TrayIcon.Create();
            Width = 640;

            var intro = new Label();
            intro.Text = "Click a box and press the keys you want for that device (for example Ctrl + Alt + 1). "
                + "Backspace clears it. Pressing the hotkey switches all sound to that device.";
            intro.Dock = DockStyle.Top;
            intro.Height = 48;
            intro.Padding = new Padding(10, 10, 10, 0);

            var table = new TableLayoutPanel();
            table.Dock = DockStyle.Top;
            table.AutoSize = true;
            table.ColumnCount = 3;
            table.Padding = new Padding(10, 6, 10, 6);
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180f));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90f));

            // Connected devices first, then saved hotkeys for devices that are currently off.
            var devices = AudioDevices.GetPlaybackDevices();
            var used = new HashSet<HotkeyBinding>();
            foreach (var d in devices)
            {
                var row = new Row();
                row.DeviceId = d.Id;
                row.DeviceName = d.Name;
                foreach (var b in Settings.Bindings)
                {
                    if (used.Contains(b))
                        continue;
                    if (Settings.Resolve(b, devices) == d)
                    {
                        row.Mods = b.Modifiers;
                        row.Key = b.Key;
                        used.Add(b);
                        break;
                    }
                }
                AddRow(table, row, d.Name + (d.IsDefault ? "   (in use now)" : ""), true);
            }
            foreach (var b in Settings.Bindings)
            {
                if (used.Contains(b))
                    continue;
                var row = new Row();
                row.DeviceId = b.DeviceId;
                row.DeviceName = b.DeviceName;
                row.Mods = b.Modifiers;
                row.Key = b.Key;
                AddRow(table, row, b.DeviceName + "   (not connected)", false);
            }

            var options = new FlowLayoutPanel();
            options.Dock = DockStyle.Top;
            options.AutoSize = true;
            options.FlowDirection = FlowDirection.TopDown;
            options.Padding = new Padding(10, 4, 10, 4);

            _popup = new CheckBox();
            _popup.Text = "Show a small popup when switching";
            _popup.AutoSize = true;
            _popup.Checked = Settings.ShowPopup;
            options.Controls.Add(_popup);

            _startup = new CheckBox();
            _startup.Text = "Start with Windows";
            _startup.AutoSize = true;
            _startup.Checked = Startup.IsEnabled();
            options.Controls.Add(_startup);

            var buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Bottom;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.AutoSize = true;
            buttons.Padding = new Padding(10);

            var cancel = new Button();
            cancel.Text = "Cancel";
            cancel.AutoSize = true;
            cancel.DialogResult = DialogResult.Cancel;
            var save = new Button();
            save.Text = "Save";
            save.AutoSize = true;
            save.Click += OnSave;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            AcceptButton = null; // Enter must be usable as a hotkey key
            CancelButton = cancel;

            Controls.Add(buttons);
            Controls.Add(options);
            Controls.Add(table);
            Controls.Add(intro);

            Load += delegate
            {
                int h = intro.Height + table.Height + options.Height + buttons.Height;
                ClientSize = new Size(ClientSize.Width, h + 10);
                save.Focus();
            };
        }

        private void AddRow(TableLayoutPanel table, Row row, string label, bool connected)
        {
            var name = new Label();
            name.Text = label;
            name.AutoEllipsis = true;
            name.Dock = DockStyle.Fill;
            name.TextAlign = ContentAlignment.MiddleLeft;
            if (!connected)
                name.ForeColor = SystemColors.GrayText;

            var box = new TextBox();
            box.ReadOnly = true;
            box.BackColor = SystemColors.Window;
            box.Dock = DockStyle.Fill;
            box.ShortcutsEnabled = false;
            box.Text = Hotkeys.Format(row.Mods, row.Key);
            box.Tag = row;
            box.KeyDown += OnHotkeyBoxKeyDown;
            box.Leave += delegate { box.Text = Hotkeys.Format(row.Mods, row.Key); };
            box.PreviewKeyDown += delegate (object s, PreviewKeyDownEventArgs e) { e.IsInputKey = true; };
            row.Box = box;

            var test = new Button();
            test.Text = "Switch now";
            test.AutoSize = true;
            test.Enabled = connected;
            test.Click += delegate
            {
                if (!AudioDevices.SetDefault(row.DeviceId))
                    MessageBox.Show(this, "Windows didn't accept the switch to " + row.DeviceName + ".", Text);
            };

            int r = table.RowCount;
            table.RowCount = r + 1;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(name, 0, r);
            table.Controls.Add(box, 1, r);
            table.Controls.Add(test, 2, r);
            _rows.Add(row);
        }

        private void OnHotkeyBoxKeyDown(object sender, KeyEventArgs e)
        {
            var box = (TextBox)sender;
            var row = (Row)box.Tag;
            e.Handled = true;
            e.SuppressKeyPress = true;

            var key = e.KeyCode;
            uint mods = 0;
            if (e.Control) mods |= Hotkeys.ModControl;
            if (e.Alt) mods |= Hotkeys.ModAlt;
            if (e.Shift) mods |= Hotkeys.ModShift;
            if (GetKeyState(0x5B) < 0 || GetKeyState(0x5C) < 0) mods |= Hotkeys.ModWin;

            if (mods == 0 && (key == Keys.Back || key == Keys.Delete || key == Keys.Escape))
            {
                row.Mods = 0;
                row.Key = Keys.None;
                box.Text = "";
                return;
            }
            if (mods == 0 && key == Keys.Tab)
            {
                SelectNextControl(box, !e.Shift, true, true, true);
                return;
            }
            if (Hotkeys.IsModifierKey(key))
            {
                box.Text = PartialText(mods) + " + ...";
                return;
            }

            bool isFunctionKey = key >= Keys.F1 && key <= Keys.F24;
            if (mods == 0 && !isFunctionKey)
            {
                box.Text = "Add Ctrl, Alt, Shift or Win";
                row.Mods = 0;
                row.Key = Keys.None;
                return;
            }

            row.Mods = mods;
            row.Key = key;
            box.Text = Hotkeys.Format(mods, key);
        }

        private static string PartialText(uint mods)
        {
            var parts = new List<string>();
            if ((mods & Hotkeys.ModControl) != 0) parts.Add("Ctrl");
            if ((mods & Hotkeys.ModAlt) != 0) parts.Add("Alt");
            if ((mods & Hotkeys.ModShift) != 0) parts.Add("Shift");
            if ((mods & Hotkeys.ModWin) != 0) parts.Add("Win");
            return string.Join(" + ", parts.ToArray());
        }

        private void OnSave(object sender, EventArgs e)
        {
            var seen = new Dictionary<string, string>();
            var bindings = new List<HotkeyBinding>();
            foreach (var row in _rows)
            {
                if (row.Key == Keys.None)
                    continue;
                var text = Hotkeys.Format(row.Mods, row.Key);
                string other;
                if (seen.TryGetValue(text, out other))
                {
                    MessageBox.Show(this, text + " is set for both \"" + other + "\" and \"" + row.DeviceName
                        + "\". Give each device a different hotkey.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                seen[text] = row.DeviceName;

                var b = new HotkeyBinding();
                b.DeviceId = row.DeviceId;
                b.DeviceName = row.DeviceName;
                b.Modifiers = row.Mods;
                b.Key = row.Key;
                bindings.Add(b);
            }

            Settings.Bindings = bindings;
            Settings.ShowPopup = _popup.Checked;
            try
            {
                Settings.Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't save the hotkeys: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            try
            {
                Startup.Set(_startup.Checked);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't change the Start with Windows setting: " + ex.Message, Text);
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
