using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SimpleAudioSwitcher
{
    /// <summary>Registers system-wide hotkeys and raises an event when one is pressed.</summary>
    public class Hotkeys : NativeWindow, IDisposable
    {
        public const uint ModAlt = 0x1;
        public const uint ModControl = 0x2;
        public const uint ModShift = 0x4;
        public const uint ModWin = 0x8;
        private const uint ModNoRepeat = 0x4000;
        private const int WmHotkey = 0x0312;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly List<int> _registered = new List<int>();

        public event Action<int> Pressed;

        public Hotkeys()
        {
            CreateHandle(new CreateParams());
        }

        /// <summary>Registers every binding. Returns the bindings that another program already uses.</summary>
        public List<HotkeyBinding> RegisterAll(List<HotkeyBinding> bindings)
        {
            UnregisterAll();
            var failed = new List<HotkeyBinding>();
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                int id = i + 1;
                if (RegisterHotKey(Handle, id, b.Modifiers | ModNoRepeat, (uint)b.Key))
                    _registered.Add(id);
                else
                    failed.Add(b);
            }
            return failed;
        }

        public void UnregisterAll()
        {
            foreach (var id in _registered)
                UnregisterHotKey(Handle, id);
            _registered.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey)
            {
                var handler = Pressed;
                if (handler != null)
                    handler(m.WParam.ToInt32() - 1);
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterAll();
            DestroyHandle();
        }

        public static string Format(uint mods, Keys key)
        {
            if (key == Keys.None)
                return "";
            var parts = new List<string>();
            if ((mods & ModControl) != 0) parts.Add("Ctrl");
            if ((mods & ModAlt) != 0) parts.Add("Alt");
            if ((mods & ModShift) != 0) parts.Add("Shift");
            if ((mods & ModWin) != 0) parts.Add("Win");
            parts.Add(KeyName(key));
            return string.Join(" + ", parts.ToArray());
        }

        public static string KeyName(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9)
                return ((int)(key - Keys.D0)).ToString();
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
                return "Num " + (int)(key - Keys.NumPad0);
            switch (key)
            {
                case Keys.Oemplus: return "=";
                case Keys.OemMinus: return "-";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemPipe: return "\\";
                case Keys.Oemtilde: return "`";
                case Keys.Multiply: return "Num *";
                case Keys.Add: return "Num +";
                case Keys.Subtract: return "Num -";
                case Keys.Divide: return "Num /";
                case Keys.Decimal: return "Num .";
                case Keys.Next: return "PageDown";
                case Keys.Prior: return "PageUp";
                case Keys.Return: return "Enter";
                case Keys.Capital: return "CapsLock";
                case Keys.Scroll: return "ScrollLock";
                case Keys.Snapshot: return "PrintScreen";
                default: return key.ToString();
            }
        }

        public static bool IsModifierKey(Keys key)
        {
            return key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu
                || key == Keys.LControlKey || key == Keys.RControlKey
                || key == Keys.LShiftKey || key == Keys.RShiftKey
                || key == Keys.LMenu || key == Keys.RMenu
                || key == Keys.LWin || key == Keys.RWin;
        }
    }
}
