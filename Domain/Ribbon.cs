using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public enum PageWindowState { Active, Minimized, Foreign }

    public sealed class PageWindow
    {
        public long WindowId;

        public int Desired;

        public PageWindowState State;

        public bool ManuallyResized;

        public bool Foreign;

        public int DevianceStrikes;

        public PageWindow(long windowId, int desired)
        {
            WindowId = windowId;
            Desired = desired;
            State = PageWindowState.Active;
        }
    }

    public sealed class RibbonPage
    {

        public readonly List<PageWindow> Windows = new List<PageWindow>();

        public int ActiveCount()
        {
            int n = 0;
            for (int i = 0; i < Windows.Count; i++)
                if (Windows[i].State == PageWindowState.Active && !Windows[i].Foreign) n++;
            return n;
        }
    }

    public sealed class MonitorRibbon
    {

        public readonly List<RibbonPage> Pages = new List<RibbonPage>();

        public int Active;

        public long FocusedWindowId;

        public int AxisLen;

        public int MissingCount;
    }

    public struct WheelAccum
    {
        private int accum;
        private long lastAt;

        public int Feed(int delta, long nowMs, int threshold, long decayMs)
        {
            if (threshold < 1) threshold = 1;
            if (lastAt == 0 || nowMs - lastAt > decayMs) accum = 0;
            lastAt = nowMs;
            accum += delta;
            int steps = 0;
            while (accum >= threshold) { steps++; accum -= threshold; }
            while (accum <= -threshold) { steps--; accum += threshold; }
            return steps;
        }
    }
}
