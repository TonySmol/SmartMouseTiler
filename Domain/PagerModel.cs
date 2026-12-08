using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed class PageWindowSpec
    {
        public bool IsEllipsis;
        public bool EllipsisLeft;
        public int PageIndex = -1;
    }

    public static class PagerModel
    {
        public static int MaxVisible(int pageCount, int slots)
        {
            if (pageCount <= 0 || slots <= 0) return 0;
            if (pageCount <= slots) return pageCount;
            return slots - 1;
        }

        public static int ClampOffset(int pageCount, int firstVisible)
        {
            if (pageCount <= 0) return 0;
            if (firstVisible < 0) return 0;
            if (firstVisible > pageCount - 1) firstVisible = pageCount - 1;
            return firstVisible;
        }

        public static List<PageWindowSpec> Compute(int pageCount, int firstVisible, int slots)
        {
            List<PageWindowSpec> result = new List<PageWindowSpec>();
            if (pageCount <= 0 || slots <= 0) return result;
            if (firstVisible < 0) firstVisible = 0;
            if (firstVisible > pageCount - 1) firstVisible = pageCount - 1;

            if (pageCount <= slots)
            {
                for (int i = 0; i < pageCount; i++)
                    result.Add(new PageWindowSpec { PageIndex = i });
                return result;
            }

            bool hasLeft = firstVisible > 0;
            int room = slots - (hasLeft ? 1 : 0);
            int tail = pageCount - firstVisible;

            if (tail <= room)
            {
                if (hasLeft)
                    result.Add(new PageWindowSpec { IsEllipsis = true, EllipsisLeft = true, PageIndex = firstVisible - 1 });
                for (int i = 0; i < tail; i++)
                    result.Add(new PageWindowSpec { PageIndex = firstVisible + i });
                return result;
            }

            if (room <= 0)
            {
                result.Add(new PageWindowSpec { IsEllipsis = true, EllipsisLeft = hasLeft, PageIndex = firstVisible });
                return result;
            }

            int chipCount = room - 1;
            if (chipCount < 1) chipCount = 1;
            if (hasLeft)
                result.Add(new PageWindowSpec { IsEllipsis = true, EllipsisLeft = true, PageIndex = firstVisible - 1 });
            for (int i = 0; i < chipCount; i++)
                result.Add(new PageWindowSpec { PageIndex = firstVisible + i });
            result.Add(new PageWindowSpec { IsEllipsis = true, PageIndex = firstVisible + chipCount });
            return result;
        }
    }
}
