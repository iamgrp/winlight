using System.Runtime.InteropServices;

namespace Winlight.Services;

/// <param name="Pixels">Premultiplied BGRA, top row first.</param>
public sealed record IconPixels(byte[] Pixels, int Width, int Height);

/// <summary>
/// Reads the icon Windows shows for a file, folder, shortcut or Store app.
/// </summary>
internal static class ShellIconReader
{
    // Icons only: thumbnails would open the file itself, which downloads it when it is stored in the cloud.
    private const int IconOnly = 0x4;
    private const uint DibRgbColors = 0;

    /// <summary>Returns null when there is no icon, for example because the file is gone.</summary>
    public static IconPixels? Read(string path, int size)
    {
        var factoryId = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref factoryId, out var factory) < 0 || factory == null)
        {
            return null;
        }

        try
        {
            if (factory.GetImage(new Size { Width = size, Height = size }, IconOnly, out var bitmap) < 0)
            {
                return null;
            }

            try
            {
                return ReadPixels(bitmap);
            }
            finally
            {
                DeleteObject(bitmap);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(factory);
        }
    }

    private static IconPixels? ReadPixels(IntPtr bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<Bitmap>(), out var info) == 0)
        {
            return null;
        }

        var height = Math.Abs(info.Height);
        var header = new BitmapInfoHeader
        {
            Size = Marshal.SizeOf<BitmapInfoHeader>(),
            Width = info.Width,
            Height = -height,
            Planes = 1,
            BitCount = 32
        };
        var pixels = new byte[info.Width * height * 4];
        var screen = GetDC(IntPtr.Zero);
        try
        {
            if (GetDIBits(screen, bitmap, 0, (uint)height, pixels, ref header, DibRgbColors) == 0)
            {
                return null;
            }
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screen);
        }

        MakeOpaqueIfAlphaIsMissing(pixels);
        return new IconPixels(pixels, info.Width, height);
    }

    // Very old icons have no transparency channel and would otherwise be invisible.
    private static void MakeOpaqueIfAlphaIsMissing(byte[] pixels)
    {
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
            {
                return;
            }
        }

        for (var i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = byte.MaxValue;
        }
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(Size size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public int Width;
        public int Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public IntPtr Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ColorsUsed;
        public uint ColorsImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        string path,
        IntPtr bindContext,
        ref Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? factory);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static extern int GetObject(IntPtr handle, int size, out Bitmap bitmap);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BitmapInfoHeader info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
}
