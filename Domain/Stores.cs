using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed class SessionEntry
    {
        public long Hwnd;
        public int ProcessId;
        public string MonitorId;
        public RectI Bounds;
        public SessionEntry(long hwnd, int processId, string monitorId, RectI bounds) { Hwnd = hwnd; ProcessId = processId; MonitorId = monitorId ?? ""; Bounds = bounds; }
    }

    public static class SessionStore
    {
        public static string Serialize(IList<SessionEntry> entries)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            for (int i=0;i<entries.Count;i++) b.Append("v1|hwnd=0x").Append(entries[i].Hwnd.ToString("X8")).Append("|pid=").Append(entries[i].ProcessId).Append("|mon=").Append(entries[i].MonitorId.Replace("|","_")).Append("|rect=").Append(entries[i].Bounds.Left).Append(',').Append(entries[i].Bounds.Top).Append(',').Append(entries[i].Bounds.Width).Append(',').Append(entries[i].Bounds.Height).Append("\r\n");
            return b.ToString();
        }
        public static List<SessionEntry> Parse(string text)
        {
            List<SessionEntry> list=new List<SessionEntry>(); if(string.IsNullOrEmpty(text))return list;
            string[] lines=text.TrimStart(new char[] { '\uFEFF' }).Replace("\r","").Split(new char[] { '\n' });
            for(int i=0;i<lines.Length;i++) { string[] p=lines[i].Split(new char[] { '|' }); if(p.Length!=5||p[0]!="v1"||!p[1].StartsWith("hwnd=0x")||!p[2].StartsWith("pid=")||!p[3].StartsWith("mon=")||!p[4].StartsWith("rect="))continue; try { long hwnd=Convert.ToInt64(p[1].Substring(5),16); int pid=Convert.ToInt32(p[2].Substring(4)); string mon=p[3].Substring(4); string[] r=p[4].Substring(5).Split(new char[] { ',' }); int x=Convert.ToInt32(r[0]),y=Convert.ToInt32(r[1]),w=Convert.ToInt32(r[2]),h=Convert.ToInt32(r[3]); if(hwnd!=0&&pid>0&&w>0&&h>0)list.Add(new SessionEntry(hwnd,pid,mon,RectI.FromXYWH(x,y,w,h))); } catch {} }
            return list;
        }
    }

    public sealed class SyncScheduler
    {
        private readonly int heartbeatMs;
        private long next;
        public SyncScheduler(int heartbeat) { heartbeatMs = heartbeat; }
        public void Completed(long now) { next = now + heartbeatMs; }
        public void Request(long now, int delay) { next = now + Math.Max(30, delay); }
        public bool IsDue(long now) { return now >= next; }
    }

    public static class LogFormat
    {
        public static string Format(DateTime time, string level, string message) { return time.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " " + level.ToUpperInvariant() + " " + message.Replace("\r", " ").Replace("\n", " "); }
    }
}
