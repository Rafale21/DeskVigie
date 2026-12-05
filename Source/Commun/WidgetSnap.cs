using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class WidgetSnap
{
    private const string Marker = "GadgetsPC.WidgetSurface.1";
    private delegate bool EnumCallback(IntPtr window, IntPtr state);

    [StructLayout(LayoutKind.Sequential)]
    internal struct MovingRectangle { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetProp(IntPtr window, string name, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetProp(IntPtr window, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr RemoveProp(IntPtr window, string name);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumCallback callback, IntPtr state);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out MovingRectangle area);

    public static void Register(IntPtr handle) { SetProp(handle, Marker, new IntPtr(1)); }
    public static void Unregister(IntPtr handle) { if (handle != IntPtr.Zero) RemoveProp(handle, Marker); }

    public static void Adjust(IntPtr handle, IntPtr rectPointer, int threshold)
    {
        if (rectPointer == IntPtr.Zero) return;
        var moving = (MovingRectangle)Marshal.PtrToStructure(rectPointer, typeof(MovingRectangle));
        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        int? x = null, y = null;
        Offer(ref x, work.Left - moving.Left, threshold);
        Offer(ref x, work.Right - moving.Right, threshold);
        Offer(ref y, work.Top - moving.Top, threshold);
        Offer(ref y, work.Bottom - moving.Bottom, threshold);

        EnumWindows(delegate(IntPtr otherHandle, IntPtr ignored)
        {
            MovingRectangle other;
            if (otherHandle == handle || !IsWindowVisible(otherHandle) || IsIconic(otherHandle) ||
                GetProp(otherHandle, Marker) == IntPtr.Zero || !GetWindowRect(otherHandle, out other))
                return true;

            bool verticalTouch = Near(moving.Top, other.Bottom, threshold) || Near(moving.Bottom, other.Top, threshold);
            bool horizontalTouch = Near(moving.Left, other.Right, threshold) || Near(moving.Right, other.Left, threshold);
            if (Math.Min(moving.Bottom, other.Bottom) - Math.Max(moving.Top, other.Top) >= -threshold)
            {
                Offer(ref x, other.Right - moving.Left, threshold);
                Offer(ref x, other.Left - moving.Right, threshold);
            }
            if (Math.Min(moving.Right, other.Right) - Math.Max(moving.Left, other.Left) >= -threshold)
            {
                Offer(ref y, other.Bottom - moving.Top, threshold);
                Offer(ref y, other.Top - moving.Bottom, threshold);
            }
            if (verticalTouch)
            {
                Offer(ref x, other.Left - moving.Left, threshold);
                Offer(ref x, other.Right - moving.Right, threshold);
            }
            if (horizontalTouch)
            {
                Offer(ref y, other.Top - moving.Top, threshold);
                Offer(ref y, other.Bottom - moving.Bottom, threshold);
            }
            return true;
        }, IntPtr.Zero);

        int dx = x.GetValueOrDefault(), dy = y.GetValueOrDefault();
        if (dx == 0 && dy == 0) return;
        moving.Left += dx;
        moving.Right += dx;
        moving.Top += dy;
        moving.Bottom += dy;
        Marshal.StructureToPtr(moving, rectPointer, false);
    }

    private static bool Near(int first, int second, int threshold)
    {
        return Math.Abs(first - second) <= threshold;
    }

    private static void Offer(ref int? best, int offset, int threshold)
    {
        if (Math.Abs(offset) <= threshold && (!best.HasValue || Math.Abs(offset) < Math.Abs(best.Value)))
            best = offset;
    }
}
