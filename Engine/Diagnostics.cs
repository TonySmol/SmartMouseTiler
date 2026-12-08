using System;

namespace SmartMouseTiler
{

    public struct DragStats
    {
        public int Ticks;
        public int Sent;
        public int HeldBackpressure;
        public int SuppressedDup;
        public int FinalCatchUpPx;
        public int WindowsMoved;
        public void Reset() { Ticks = 0; Sent = 0; HeldBackpressure = 0; SuppressedDup = 0; FinalCatchUpPx = 0; WindowsMoved = 0; }
    }
}
