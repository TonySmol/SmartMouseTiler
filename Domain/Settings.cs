using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed class Settings
    {
        public string StartMode = "last";
        public string LastMode = "tiling";
        public string Language = "auto";
        public int Gaps = 6;
        public bool TileMaximized;
        public bool ReflowOnMinimize = true;
        public int HeartbeatMs = 5000;
        public bool Log;
        public string LogLevel = "info";

        public string HotkeyCycle = "Ctrl+Alt+C";

        public bool TopBarEnabled = false;
        public string HotkeyFloat = "Ctrl+Alt+F";
        public string HotkeyReset = "Ctrl+Alt+R";
        public string ExcludeProcess = "";
        public string ExcludeClass = "";
        public string ExcludeTitleSubstring = "";

        public int RibbonSlotsH = 3;
        public int RibbonSlotsV = 2;
        public int RibbonMinRatio = 30;
        public int IniVersion = 2;

        public static Settings Parse(string text)
        {
            Settings s = new Settings();
            if (string.IsNullOrEmpty(text)) return s;
            string[] lines = text.TrimStart(new char[] { '\uFEFF' }).Replace("\r", "").Split(new char[] { '\n' });
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string value = line.Substring(eq + 1).Trim();
                int comment = value.IndexOf('#'); if (comment >= 0) value = value.Substring(0, comment).Trim();
                int n;
                switch (key)
                {
                    case "language": if (value == "auto" || value == "ru" || value == "en") s.Language = value; break;
                    case "last_mode": if (value == "off" || value == "cascade" || value == "tiling" || value == "ribbon") s.LastMode = value; break;
                    case "start_mode": if (value == "off" || value == "cascade" || value == "tiling" || value == "ribbon" || value == "last") s.StartMode = value; break;
                    case "gaps": if (int.TryParse(value, out n) && n >= 0 && n <= 16 && n % 2 == 0) s.Gaps = n; break;
                    case "tile_maximized": s.TileMaximized = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "reflow_on_minimize": s.ReflowOnMinimize = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "heartbeat_ms": if (int.TryParse(value, out n) && n >= 250 && n <= 60000) s.HeartbeatMs = n; break;
                    case "log": s.Log = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "log_level": if (value == "info" || value == "debug") s.LogLevel = value; break;
                    case "hotkey_cycle": uint modsHotkeyCycle, keyHotkeyCycle; if (HotkeyParser.TryParse(value, out modsHotkeyCycle, out keyHotkeyCycle)) s.HotkeyCycle = value; break;
                    case "topbar_enabled": s.TopBarEnabled = value == "1"; break;
                    case "version": int.TryParse(value, out s.IniVersion); break;
                    case "hotkey_float": uint modsHotkeyFloat, keyHotkeyFloat; if (HotkeyParser.TryParse(value, out modsHotkeyFloat, out keyHotkeyFloat)) s.HotkeyFloat = value; break;
                    case "hotkey_reset": uint modsHotkeyReset, keyHotkeyReset; if (HotkeyParser.TryParse(value, out modsHotkeyReset, out keyHotkeyReset)) s.HotkeyReset = value; break;
                    case "exclude_process": s.ExcludeProcess = value; break;
                    case "exclude_class": s.ExcludeClass = value; break;
                    case "exclude_title_substring": s.ExcludeTitleSubstring = value; break;
                    case "ribbon_slots_h": if (int.TryParse(value, out n) && n >= 1 && n <= 8) s.RibbonSlotsH = n; break;
                    case "ribbon_slots_v": if (int.TryParse(value, out n) && n >= 1 && n <= 8) s.RibbonSlotsV = n; break;
                    case "ribbon_min_ratio": if (int.TryParse(value, out n) && n >= 5 && n <= 80) s.RibbonMinRatio = n; break;
                }
            }

            if (s.HotkeyCycle == "Win+Shift+T" || s.HotkeyCycle == "Win+Alt+T" || s.HotkeyCycle == "Ctrl+Alt+T") s.HotkeyCycle = "Ctrl+Alt+C";
            if (s.HotkeyFloat == "Win+Shift+F" || s.HotkeyFloat == "Win+Alt+F") s.HotkeyFloat = "Ctrl+Alt+F";
            if (s.HotkeyReset == "Win+Shift+R" || s.HotkeyReset == "Win+Alt+X") s.HotkeyReset = "Ctrl+Alt+R";

            if (s.IniVersion < 2)
            {
                if (s.RibbonMinRatio == 20) s.RibbonMinRatio = 30;
                s.IniVersion = 2;
            }
            return s;
        }
        public string ToText()
        {
            return string.Join("\r\n", new string[] { "version=2", "start_mode=" + StartMode, "last_mode=" + LastMode, "language=" + Language, "gaps=" + Gaps, "tile_maximized=" + (TileMaximized ? "1" : "0"), "reflow_on_minimize=" + (ReflowOnMinimize ? "1" : "0"), "heartbeat_ms=" + HeartbeatMs, "log=" + (Log ? "1" : "0"), "log_level=" + LogLevel, "hotkey_cycle=" + HotkeyCycle, "hotkey_float=" + HotkeyFloat, "hotkey_reset=" + HotkeyReset, "exclude_process=" + ExcludeProcess, "exclude_class=" + ExcludeClass, "exclude_title_substring=" + ExcludeTitleSubstring, "ribbon_slots_h=" + RibbonSlotsH, "ribbon_slots_v=" + RibbonSlotsV, "ribbon_min_ratio=" + RibbonMinRatio, "topbar_enabled=" + (TopBarEnabled ? "1" : "0") }) + "\r\n";
        }
    }

    public static class HotkeyParser
    {
        public static bool TryParse(string value, out uint modifiers, out uint key)
        {
            modifiers = 0; key = 0; if (string.IsNullOrEmpty(value)) return false;
            string[] parts = value.Split(new char[] { '+' });
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Equals("Win", StringComparison.OrdinalIgnoreCase)) modifiers |= 8;
                else if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) modifiers |= 2;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= 1;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= 4;
                else
                {
                    if (key != 0) return false;
                    if (p.Length == 1 && ((p[0] >= 'A' && p[0] <= 'Z') || (p[0] >= 'a' && p[0] <= 'z') || (p[0] >= '0' && p[0] <= '9'))) key = (uint)char.ToUpperInvariant(p[0]);
                    else if (p.StartsWith("F", StringComparison.OrdinalIgnoreCase)) { int n; if (!int.TryParse(p.Substring(1), out n) || n < 1 || n > 24) return false; key = (uint)(0x70 + n - 1); }
                    else return false;
                }
            }
            return key != 0 && modifiers != 0;
        }
    }
}
