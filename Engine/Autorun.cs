using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Drawing;
using Microsoft.Win32;

namespace SmartMouseTiler
{

    public sealed partial class SmartTilerEngine
    {

        private const string AutorunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AutorunValueName = "SmartMouseTiler";

        private bool AutorunRegistryGetValue(out string existing)
        {
            existing = null;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutorunRegKey, false))
                {
                    if (key == null) return true;
                    object raw = key.GetValue(AutorunValueName);
                    if (raw != null) existing = raw.ToString();
                }
                return true;
            }
            catch { return false; }
        }

        private string BuildAutorunCommand()
        {
            try
            {
                string exePath;
                using (Process proc = Process.GetCurrentProcess())
                {
                    exePath = proc.MainModule.FileName;
                }
                string procName = System.IO.Path.GetFileNameWithoutExtension(exePath).ToLowerInvariant();
                if (procName == "powershell" || procName == "pwsh")
                {
                    string home = PortableStore.LocalDirectory;
                    if (string.IsNullOrEmpty(home)) home = System.IO.Path.GetDirectoryName(exePath);
                    string ps1 = System.IO.Path.Combine(home, "script.ps1");
                    return "powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File \"" + ps1 + "\"";
                }
                return "\"" + exePath + "\"";
            }
            catch
            {
                return null;
            }
        }

        internal bool IsAutorunEnabled()
        {
            string existing;
            if (!AutorunRegistryGetValue(out existing)) return false;
            return !string.IsNullOrEmpty(existing);
        }

        internal bool SetAutorunEnabled(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AutorunRegKey))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        string command = BuildAutorunCommand();
                        if (string.IsNullOrEmpty(command)) return false;
                        key.SetValue(AutorunValueName, command, RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(AutorunValueName) != null) key.DeleteValue(AutorunValueName);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.Write("warn", "autorun registry write failed: " + ex.Message);
                return false;
            }
        }

        private void ToggleAutorun()
        {
            bool want = !IsAutorunEnabled();
            bool ok = SetAutorunEnabled(want);
            string label = UiStrings.Text("Autostart");
            if (modeToast != null)
                modeToast.ShowMessage(label + ": " + (ok ? (want ? UiStrings.Text("on") : UiStrings.Text("off")) : UiStrings.Text("registry error")), Color.FromArgb(0, 120, 215));
            Logger.Write("info", "autorun " + (want ? "on" : "off") + (ok ? "" : " FAILED"));
        }
    }
}
