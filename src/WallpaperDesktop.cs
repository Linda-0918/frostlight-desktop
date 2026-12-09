using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Frostlight
{
    internal enum WallpaperPosition { Center, Tile, Stretch, Fit, Fill, Span }
    internal enum WallpaperMode { Picture, SolidColor, Unsupported }

    internal sealed class WallpaperMonitor
    {
        internal readonly string Id;
        internal readonly Rectangle Bounds;
        internal readonly string Path;

        internal WallpaperMonitor(string id, Rectangle bounds, string path)
        {
            Id = id;
            Bounds = bounds;
            Path = path;
        }
    }

    internal interface IWallpaperDesktop : IDisposable
    {
        WallpaperPosition Position { get; set; }
        WallpaperMode Mode { get; }
        uint BackgroundColor { get; set; }
        List<WallpaperMonitor> ReadMonitors();
        void SetImage(string monitor, string path);
        void ShowSolidColor();
    }

    internal sealed class WindowsWallpaperDesktop : IWallpaperDesktop
    {
        private readonly DesktopWallpaper desktop = (DesktopWallpaper)Activator.CreateInstance(
            Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), true));

        public WallpaperPosition Position
        {
            get
            {
                WallpaperPosition position;
                desktop.GetPosition(out position);
                return position;
            }
            set { desktop.SetPosition(value); }
        }

        public WallpaperMode Mode
        {
            get
            {
                // IDesktopWallpaper reports slideshows but does not expose Windows Spotlight.
                object backgroundType = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers",
                    "BackgroundType", 0);
                uint status;
                desktop.GetStatus(out status);
                if ((status & 2) != 0 || (backgroundType is int && (int)backgroundType >= 2))
                    return WallpaperMode.Unsupported;
                return (status & 1) == 0 ? WallpaperMode.SolidColor : WallpaperMode.Picture;
            }
        }

        public uint BackgroundColor
        {
            get
            {
                uint color;
                desktop.GetBackgroundColor(out color);
                return color;
            }
            set { desktop.SetBackgroundColor(value); }
        }

        public List<WallpaperMonitor> ReadMonitors()
        {
            uint count;
            desktop.GetMonitorDevicePathCount(out count);
            var monitors = new List<WallpaperMonitor>();
            for (uint index = 0; index < count; index++)
            {
                string id;
                desktop.GetMonitorDevicePathAt(index, out id);
                NativeRectangle bounds;
                // Windows can retain wallpaper assignments for disconnected monitors.
                if (desktop.GetMonitorRECT(id, out bounds) != 0 || bounds.Right <= bounds.Left
                    || bounds.Bottom <= bounds.Top)
                    continue;
                string image;
                desktop.GetWallpaper(id, out image);
                monitors.Add(new WallpaperMonitor(id,
                    Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), image));
            }
            return monitors;
        }

        public void SetImage(string monitor, string path)
        {
            desktop.SetWallpaper(monitor, path);
        }

        public void ShowSolidColor()
        {
            desktop.Enable(false);
        }

        public void Dispose()
        {
            Marshal.ReleaseComObject(desktop);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle
        {
            internal int Left, Top, Right, Bottom;
        }

        // The declaration order is the native IDesktopWallpaper vtable order.
        [ComImport]
        [Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface DesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId,
                [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
            void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId,
                [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
            void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitorId);
            void GetMonitorDevicePathCount(out uint count);
            [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string id, out NativeRectangle rect);
            void SetBackgroundColor(uint color);
            void GetBackgroundColor(out uint color);
            void SetPosition(WallpaperPosition position);
            void GetPosition(out WallpaperPosition position);
            void SetSlideshow(IntPtr items);
            void GetSlideshow(out IntPtr items);
            void SetSlideshowOptions(uint options, uint tick);
            void GetSlideshowOptions(out uint options, out uint tick);
            void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string monitorId, int direction);
            void GetStatus(out uint flags);
            void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
        }
    }
}
