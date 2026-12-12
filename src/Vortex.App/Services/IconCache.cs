using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Vortex.App.ViewModels;

namespace Vortex.App.Services;

internal static class IconCache
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<FlowRowViewModel> Pending = new();
    private static bool _scheduled;

    public static void Queue(FlowRowViewModel row)
    {
        if (string.IsNullOrWhiteSpace(row.ExecutablePath))
            return;
        if (Cache.TryGetValue(row.ExecutablePath, out var cached))
        {
            row.Icon = cached;
            return;
        }

        Pending.Enqueue(row);
        if (_scheduled)
            return;
        _scheduled = true;
        Application.Current.Dispatcher.BeginInvoke(Drain, DispatcherPriority.Background);
    }

    private static void Drain()
    {
        var count = 0;
        while (Pending.Count > 0 && count < 12)
        {
            var row = Pending.Dequeue();
            count++;
            var path = row.ExecutablePath;
            if (string.IsNullOrWhiteSpace(path))
                continue;
            if (!Cache.TryGetValue(path, out var image))
            {
                image = Load(path);
                Cache[path] = image;
            }

            row.Icon = image;
        }

        if (Pending.Count > 0)
            Application.Current.Dispatcher.BeginInvoke(Drain, DispatcherPriority.Background);
        else
            _scheduled = false;
    }

    private static ImageSource? Load(string path)
    {
        var info = new ShFileInfo();
        var result = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), 0x100 | 0x1);
        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            return null;

        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr hIcon;
        public int Icon;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref ShFileInfo info, uint size, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr icon);
}
