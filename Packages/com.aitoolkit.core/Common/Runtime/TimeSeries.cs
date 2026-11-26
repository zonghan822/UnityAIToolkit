using System;

namespace AIToolkit.Common {

    //Helpers for anything recorded over time in order: AI traces, replay snapshots, etc.
    public static class TimeSeries {

        //Index of the last sample at or before `time`, found by binary search.
        //Samples must be in increasing time order. Returns -1 when there are no samples;
        //a time before the first sample returns 0.
        public static int IndexAtTime(int count, Func<int, float> timeAt, float time) {
            if (count <= 0) return -1;

            int lo = 0, hi = count - 1;
            while (lo < hi) {
                int mid = (lo + hi + 1) / 2;
                if (timeAt(mid) <= time) lo = mid;
                else hi = mid - 1;
            }
            return lo;
        }
    }
}
