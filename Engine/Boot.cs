using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SmartMouseTiler
{

    public static class PortableStore
    {
        private static readonly string root = ResolveRoot();

        private static string ResolveRoot()
        {

            try
            {
                string home = Environment.GetEnvironmentVariable("SMT_HOME");
                if (!string.IsNullOrEmpty(home) && System.IO.Directory.Exists(home)) return home;
            }
            catch { }

            try
            {
                System.Reflection.Assembly entry = System.Reflection.Assembly.GetEntryAssembly();
                if (entry != null && !string.IsNullOrEmpty(entry.Location))
                    return System.IO.Path.GetDirectoryName(entry.Location);
            }
            catch { }

            try { return System.IO.Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName); }
            catch { return System.IO.Directory.GetCurrentDirectory(); }
        }

        private static bool IsProtectedSystemDirectory(string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return true;
            string path;
            try { path = System.IO.Path.GetFullPath(candidate).TrimEnd('\\', '/').ToUpperInvariant(); }
            catch { return true; }
            string windir;
            try { windir = Environment.GetEnvironmentVariable("SystemRoot"); } catch { windir = null; }
            if (string.IsNullOrEmpty(windir))
            {
                try { windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows); } catch { windir = null; }
            }
            if (!string.IsNullOrEmpty(windir))
            {
                string windows = System.IO.Path.GetFullPath(windir).TrimEnd('\\', '/').ToUpperInvariant();
                if (path.Equals(windows, StringComparison.Ordinal)) return true;
                if (path.StartsWith(windows + "\\", StringComparison.Ordinal)) return true;
            }
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(programFiles))
            {
                string pf = System.IO.Path.GetFullPath(programFiles).TrimEnd('\\', '/').ToUpperInvariant();
                if (path.Equals(pf, StringComparison.Ordinal)) return true;
                if (path.StartsWith(pf + "\\", StringComparison.Ordinal)) return true;
            }
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(programFilesX86))
            {
                string pfx86 = System.IO.Path.GetFullPath(programFilesX86).TrimEnd('\\', '/').ToUpperInvariant();
                if (path.Equals(pfx86, StringComparison.Ordinal)) return true;
                if (path.StartsWith(pfx86 + "\\", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public static string LocalDirectory
        {
            get
            {
                if (IsProtectedSystemDirectory(root)) return null;
                return root;
            }
        }

        public static string Combine(string fileName)
        {
            string dir = LocalDirectory;
            return dir == null ? null : System.IO.Path.Combine(dir, fileName);
        }

    }

    public static class SettingsStore
    {
        public static string FilePath { get { return PortableStore.Combine("settings.ini"); } }
        public static Settings Load()
        {
            try
            {
                string path = FilePath;
                if (path == null || !System.IO.File.Exists(path)) return new Settings();
                return Settings.Parse(System.IO.File.ReadAllText(path, new System.Text.UTF8Encoding(false, true)));
            }
            catch (Exception ex) { Logger.Write("warn", "Cannot read settings: " + ex.Message); return new Settings(); }
        }
        public static bool Save(Settings settings)
        {
            try
            {
                string path = FilePath;
                if (path == null) return false;
                string tmp = path + ".tmp";
                System.IO.File.WriteAllText(tmp, settings.ToText(), new System.Text.UTF8Encoding(false));
                if (System.IO.File.Exists(path)) System.IO.File.Replace(tmp, path, null); else System.IO.File.Move(tmp, path);
                return true;
            }
            catch (Exception ex) { Logger.Write("warn", "Cannot save settings: " + ex.Message); return false; }
        }
    }

    public static class SessionFiles
    {
        public static string FilePath { get { return PortableStore.Combine("session.txt"); } }
        public static List<SessionEntry> Load()
        {
            try
            {
                string path = FilePath;
                if (path == null || !System.IO.File.Exists(path)) return new List<SessionEntry>();
                return SessionStore.Parse(System.IO.File.ReadAllText(path, new System.Text.UTF8Encoding(false, true)));
            }
            catch { return new List<SessionEntry>(); }
        }
        public static bool Save(IList<SessionEntry> entries)
        {
            try
            {
                string path = FilePath;
                if (path == null) return false;
                string tmp = path + ".tmp";
                System.IO.File.WriteAllText(tmp, SessionStore.Serialize(entries), new System.Text.UTF8Encoding(false));
                if (System.IO.File.Exists(path)) System.IO.File.Replace(tmp, path, null); else System.IO.File.Move(tmp, path);
                return true;
            }
            catch { return false; }
        }
        public static bool Delete()
        {
            try
            {
                string path = FilePath;
                if (path == null || !System.IO.File.Exists(path)) return true;
                System.IO.File.Delete(path);
                return true;
            }
            catch { return false; }
        }
    }

    public sealed class Logger
    {
        private static bool enabled;
        private static bool debug;
        private static readonly object gate = new object();

        private static readonly Dictionary<string, long> lastKeyMs = new Dictionary<string, long>(64);
        public static void Configure(Settings settings) { enabled = settings.Log; debug = settings.LogLevel == "debug"; }
        public static string Format(DateTime time, string level, string message) { return LogFormat.Format(time, level, message); }
        public static void Write(string level, string message)
        {

            if (level == "debug" && !debug) return;
            if (!enabled && level != "warn" && level != "error" && level != "fatal") return;
            try
            {
                string key = level;
                if (message != null)
                {
                    int sp = message.IndexOf(' ');
                    key = sp > 0 ? message.Substring(0, sp) : message;
                    if (key.Length > 24) key = key.Substring(0, 24);
                }
                long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
                long last;
                lock (gate)
                {
                    if (lastKeyMs.TryGetValue(key, out last) && now - last < 50) return;
                    lastKeyMs[key] = now;
                }
                string path = PortableStore.Combine("smt.log");
                if (path != null) Append(path, Format(DateTime.Now, level, message));
            }
            catch { }
        }
        public static void Append(string path, string line)
        {
            lock (gate)
            {
                string dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir)) return;
                string row = line + Environment.NewLine;
                if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length + Encoding.UTF8.GetByteCount(row) > 524288)
                {
                    string old = path + ".1"; if (System.IO.File.Exists(old)) System.IO.File.Delete(old);
                    System.IO.File.Move(path, old);
                }
                System.IO.File.AppendAllText(path, row, new UTF8Encoding(false));
            }
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {

            using (System.Threading.Mutex instance = new System.Threading.Mutex(false, @"Local\SmartMouseTiler.Engine"))
            {
                bool acquired = false;
                try
                {
                    try { acquired = instance.WaitOne(0, false); }
                    catch (System.Threading.AbandonedMutexException) { acquired = true; }
                    if (!acquired)
                    {

                        MessageBox.Show(
                            UiStrings.AlreadyRunning + "\r\n\r\n" +
                            "Не запущена версия " + SmartTilerEngine.AppVersion + ".\r\n" +
                            "Наведите курсор на значок SmartMouseTiler в трее — в подсказке видно ВЕРСИЮ работающей копии.\r\n" +
                            "Если она старая: удалите её из автозагрузки (в Диспетчере задач → Автозагрузка, или в СТАРОЙ папке через autorun.bat → [3]), затем запустите эту.",
                            "SmartMouseTiler " + SmartTilerEngine.AppVersion, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    NativeMethods.EnableBestDpiAwareness();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    SmartTilerEngine engine = null;
                    System.Threading.ThreadExceptionEventHandler uiFailure = delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
                    {
                        Logger.Write("error", e.Exception.ToString());
                        if (engine != null) { engine.EmergencyRestore(); engine.StopAfterFailure(); }
                        else Application.Exit();
                    };
                    UnhandledExceptionEventHandler fatalFailure = delegate(object sender, UnhandledExceptionEventArgs e)
                    {
                        Logger.Write("fatal", Convert.ToString(e.ExceptionObject));
                        if (engine != null) engine.EmergencyRestore();
                    };
                    Application.ThreadException += uiFailure;
                    AppDomain.CurrentDomain.UnhandledException += fatalFailure;
                    try { engine = new SmartTilerEngine(); engine.Start(); Application.Run(engine); }
                    catch (Exception ex)
                    {
                        Logger.Write("fatal", ex.ToString());
                        if (engine != null) engine.EmergencyRestore();
                        MessageBox.Show(ex.Message, "SmartMouseTiler", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        Application.ThreadException -= uiFailure;
                        AppDomain.CurrentDomain.UnhandledException -= fatalFailure;
                    }
                }
                finally { if (acquired) instance.ReleaseMutex(); }
            }
        }
    }
}
