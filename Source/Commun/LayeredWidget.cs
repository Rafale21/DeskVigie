using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class LayeredWidget
{
    public const int HaloRadius = 3, EmptyAlpha = 1;
    private const int ExtendedStyle = -20, LayeredStyle = 0x80000;
    private static readonly HaloTap[] halo = BuildHalo();

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction { public byte Operation, Flags, Alpha, Format; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, ImageSize;
        public int HorizontalResolution, VerticalResolution;
        public uint ColorsUsed, ImportantColors;
    }

    private struct HaloTap
    {
        public int X, Y, Weight;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr window, int index, int style);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, IntPtr position,
        ref NativeSize size, IntPtr source, ref NativePoint origin, int colorKey, ref BlendFunction blend, uint flags);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint usage,
        out IntPtr pixels, IntPtr mapping, uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr bitmap);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr bitmap);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    public static void SetLayered(IntPtr window, bool enabled)
    {
        int style = GetWindowLong(window, ExtendedStyle);
        int target = enabled ? style | LayeredStyle : style & ~LayeredStyle;
        if (style == target) return;
        SetWindowLong(window, ExtendedStyle, target);
        if ((GetWindowLong(window, ExtendedStyle) & LayeredStyle) != (target & LayeredStyle))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static int[] Draw(IntPtr window, Size size, Action<Graphics> render)
    {
        var pixels = new int[size.Width * size.Height];
        using (var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb))
        {
            using (Graphics graphics = Graphics.FromImage(bitmap))
                render(graphics);

            Rectangle area = new Rectangle(Point.Empty, size);
            BitmapData data = bitmap.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < size.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * size.Width, size.Width);
            }
            finally { bitmap.UnlockBits(data); }
        }
        ApplyHalo(pixels, size.Width, size.Height);
        Present(window, size, pixels);
        return pixels;
    }

    private static HaloTap[] BuildHalo()
    {
        var taps = new List<HaloTap>();
        for (int y = -HaloRadius; y <= HaloRadius; y++)
            for (int x = -HaloRadius; x <= HaloRadius; x++)
            {
                double distance = Math.Sqrt(x * x + y * y);
                if (distance > 0 && distance <= HaloRadius)
                    taps.Add(new HaloTap { X = x, Y = y,
                        Weight = (int)Math.Round(255 * (HaloRadius + 1 - distance) / (HaloRadius + 1)) });
            }
        return taps.ToArray();
    }

    private static void ApplyHalo(int[] pixels, int width, int height)
    {
        // Use the original coverage so the outline cannot spread beyond its radius.
        var coverage = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++) coverage[i] = (byte)((uint)pixels[i] >> 24);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                int foreground = coverage[index];
                if (foreground == 255) continue;

                int shadow = 0;
                foreach (HaloTap tap in halo)
                {
                    int nx = x + tap.X, ny = y + tap.Y;
                    if ((uint)nx < (uint)width && (uint)ny < (uint)height)
                        shadow = Math.Max(shadow, coverage[ny * width + nx] * tap.Weight / 255);
                }
                // A black premultiplied layer contributes alpha but no RGB.
                int alpha = foreground + (shadow * (255 - foreground) + 127) / 255;
                // Keep the window draggable where Windows would pass a zero-alpha pixel through.
                pixels[index] = (pixels[index] & 0x00ffffff) | (Math.Max(EmptyAlpha, alpha) << 24);
            }
    }

    private static void Present(IntPtr window, Size size, int[] pixels)
    {
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());

        IntPtr bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            var header = new BitmapHeader
            {
                Size = (uint)Marshal.SizeOf(typeof(BitmapHeader)),
                Width = size.Width,
                Height = -size.Height,
                Planes = 1,
                BitCount = 32
            };
            IntPtr bits;
            bitmap = CreateDIBSection(dc, ref header, 0, out bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero || bits == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());

            previous = SelectObject(dc, bitmap);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());

            Marshal.Copy(pixels, 0, bits, pixels.Length);
            var dimensions = new NativeSize { Width = size.Width, Height = size.Height };
            var origin = new NativePoint();
            var blend = new BlendFunction { Alpha = 255, Format = 1 };
            if (!UpdateLayeredWindow(window, IntPtr.Zero, IntPtr.Zero, ref dimensions, dc, ref origin, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(dc, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }
}
