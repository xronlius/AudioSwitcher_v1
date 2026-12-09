using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SimpleAudioSwitcher
{
    public class HotkeyBinding
    {
        public string DeviceId;
        public string DeviceName;
        public uint Modifiers;   // MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8
        public Keys Key;

        public string HotkeyText
        {
            get { return Hotkeys.Format(Modifiers, Key); }
        }
    }

    /// <summary>
    /// Saves hotkeys in %AppData%\SimpleAudioSwitcher\hotkeys.txt.
    /// Each device is stored by Windows ID and by name. If Windows gives a device a new ID
    /// (common with wireless headsets and when changing USB port), it is found again by name,
    /// so hotkeys don't go missing.
    /// </summary>
    public static class Settings
    {
        public static List<HotkeyBinding> Bindings = new List<HotkeyBinding>();
        public static bool ShowPopup = true;

        private static readonly Regex PortPrefix = new Regex(@"\(\s*\d+\s*-\s*", RegexOptions.Compiled);

        public static string Folder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SimpleAudioSwitcher");
            }
        }

        private static string FilePath
        {
            get { return Path.Combine(Folder, "hotkeys.txt"); }
        }

        public static void Load()
        {
            Bindings.Clear();
            ShowPopup = true;
            if (!File.Exists(FilePath))
                return;

            foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                var line = raw.TrimEnd('\r', '\n');
                if (line.Length == 0)
                    continue;
                if (line.StartsWith("#showpopup="))
                {
                    ShowPopup = line.Substring("#showpopup=".Length).Trim() != "0";
                    continue;
                }
                if (line.StartsWith("#"))
                    continue;

                var parts = line.Split('\t');
                if (parts.Length < 4)
                    continue;
                uint mods;
                int key;
                if (!uint.TryParse(parts[0], out mods) || !int.TryParse(parts[1], out key))
                    continue;

                var b = new HotkeyBinding();
                b.Modifiers = mods;
                b.Key = (Keys)key;
                b.DeviceId = parts[2];
                b.DeviceName = parts[3];
                Bindings.Add(b);
            }
        }

        public static void Save()
        {
            Directory.CreateDirectory(Folder);
            var sb = new StringBuilder();
            sb.AppendLine("# Simple Audio Switcher hotkeys: modifiers<TAB>key<TAB>device id<TAB>device name");
            sb.AppendLine("#showpopup=" + (ShowPopup ? "1" : "0"));
            foreach (var b in Bindings)
            {
                sb.Append(b.Modifiers).Append('\t')
                  .Append((int)b.Key).Append('\t')
                  .Append(Clean(b.DeviceId)).Append('\t')
                  .Append(Clean(b.DeviceName)).AppendLine();
            }
            File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        /// <summary>"Speakers (2- Sound BlasterX Katana)" and "Speakers (Sound BlasterX Katana)" count as the same device.</summary>
        public static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "";
            return PortPrefix.Replace(name, "(").Trim().ToLowerInvariant();
        }

        /// <summary>
        /// Finds the connected device a hotkey belongs to: by ID first, then by name.
        /// Updates the saved ID/name when they have changed. Returns null if the device isn't connected.
        /// </summary>
        public static AudioDevice Resolve(HotkeyBinding binding, List<AudioDevice> devices)
        {
            foreach (var d in devices)
            {
                if (string.Equals(d.Id, binding.DeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    if (d.Name != binding.DeviceName)
                    {
                        binding.DeviceName = d.Name;
                        TrySave();
                    }
                    return d;
                }
            }

            var wanted = NormalizeName(binding.DeviceName);
            foreach (var d in devices)
            {
                if (NormalizeName(d.Name) == wanted)
                {
                    binding.DeviceId = d.Id;
                    binding.DeviceName = d.Name;
                    TrySave();
                    return d;
                }
            }
            return null;
        }

        public static void TrySave()
        {
            try { Save(); } catch { }
        }
    }
}
