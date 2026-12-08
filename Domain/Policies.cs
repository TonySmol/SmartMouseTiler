using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public static class WindowPolicy
    {
        public static bool ShouldRestoreMaximized(WindowState state, bool enabled)
        { return enabled && state == WindowState.Maximized; }
    }

    public static class ExclusionRules
    {
        public static bool Matches(string rules, string value, bool substring)
        {
            if (string.IsNullOrEmpty(rules) || string.IsNullOrEmpty(value)) return false;
            string[] tokens = rules.Split(new char[] { ';' });
            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i].Trim();
                if (token.Length > 0 && (substring ? value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 : string.Equals(token, value, StringComparison.OrdinalIgnoreCase))) return true;
            }
            return false;
        }
        public static string Add(string rules, string value)
        { return Matches(rules, value, false) ? rules : (string.IsNullOrEmpty(rules) ? value : rules + ";" + value); }
    }
}
