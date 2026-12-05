using System;

internal static class ImageRefreshSchedule
{
    internal static DateTime Next(DateTime now,DateTime anchor,TimeSpan interval)
    {
        if(now<anchor)return anchor;
        long steps=(now.Ticks-anchor.Ticks)/interval.Ticks+1;
        return anchor.AddTicks(steps*interval.Ticks);
    }
}
