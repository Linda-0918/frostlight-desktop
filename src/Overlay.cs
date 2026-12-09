using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Frostlight
{
    internal sealed class Overlay : NativeWindow, IDisposable
    {
        private readonly Rectangle bounds;
        private readonly SnowScene scene = new SnowScene();
        private IntPtr memoryDc;
        private IntPtr dib;
        private IntPtr previousDib;
        private Bitmap bitmap;
        private Graphics graphics;
        private bool visible;
        private IList<Rectangle> ledges = new Rectangle[0];
        private Rectangle workArea;

        internal Overlay(Rectangle bounds)
        {
            this.bounds = bounds;
            workArea = new Rectangle(Point.Empty, bounds.Size);
            try
            {
                CreateHandle(new CreateParams {
                    Caption = "Frostlight Desktop overlay",
                    X = bounds.X,
                    Y = bounds.Y,
                    Width = bounds.Width,
                    Height = bounds.Height,
                    Style = unchecked((int)0x80000000), // WS_POPUP
                    ExStyle = 0x080800A8 // No activate, layered, tool window, transparent, topmost.
                });
                CreateSurface(bounds.Size);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void SetDesktop(IList<Rectangle> localLedges, Rectangle localWorkArea)
        {
            ledges = localLedges;
            workArea = localWorkArea;
        }

        internal void Render(Point screenCursor, float elapsedSeconds, int density, bool decorations)
        {
            var cursor = new Point(-1, -1);
            if (bounds.Contains(screenCursor))
                cursor = new Point(screenCursor.X - bounds.X, screenCursor.Y - bounds.Y);

            graphics.Clear(Color.Transparent);
            scene.Render(graphics, bounds.Size, ledges, workArea, cursor, elapsedSeconds, density, decorations);
            graphics.Flush(FlushIntention.Sync);

            var destination = new NativePoint(bounds.X, bounds.Y);
            var size = new NativePoint(bounds.Width, bounds.Height);
            var origin = new NativePoint(0, 0);
            var blend = new BlendFunction { ConstantAlpha = 255, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref destination, ref size,
                    memoryDc, ref origin, 0, ref blend, 2))
                throw new Win32Exception();

            if (!visible)
            {
                ShowWindow(Handle, 4); // SW_SHOWNOACTIVATE
                visible = true;
            }
        }

        internal void Hide()
        {
            if (!visible)
                return;
            ShowWindow(Handle, 0);
            visible = false;
        }

        private void CreateSurface(Size size)
        {
            memoryDc = CreateCompatibleDC(IntPtr.Zero);
            if (memoryDc == IntPtr.Zero)
                throw new Win32Exception();
            var info = new BitmapInfoHeader {
                Size = (uint)Marshal.SizeOf(typeof(BitmapInfoHeader)),
                Width = size.Width,
                Height = -size.Height, // Top-down BGRA.
                Planes = 1,
                BitCount = 32
            };
            IntPtr pixels;
            dib = CreateDIBSection(memoryDc, ref info, 0, out pixels, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero)
                throw new Win32Exception();
            previousDib = SelectObject(memoryDc, dib);
            if (previousDib == IntPtr.Zero || previousDib == new IntPtr(-1))
                throw new Win32Exception();
            bitmap = new Bitmap(size.Width, size.Height, checked(size.Width * 4),
                PixelFormat.Format32bppPArgb, pixels);
            graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x84) // WM_NCHITTEST
                message.Result = new IntPtr(-1); // HTTRANSPARENT
            else
                base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
                DestroyHandle();
            scene.Dispose();
            if (graphics != null)
            {
                graphics.Dispose();
                graphics = null;
            }
            if (bitmap != null)
            {
                bitmap.Dispose();
                bitmap = null;
            }
            if (memoryDc != IntPtr.Zero)
            {
                if (previousDib != IntPtr.Zero && previousDib != new IntPtr(-1))
                    SelectObject(memoryDc, previousDib);
                DeleteDC(memoryDc);
                memoryDc = IntPtr.Zero;
            }
            if (dib != IntPtr.Zero)
            {
                DeleteObject(dib);
                dib = IntPtr.Zero;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;

            internal NativePoint(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BlendFunction
        {
            public byte Operation;
            public byte Flags;
            public byte ConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public uint Size;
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

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr reference);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader info,
            uint usage, out IntPtr pixels, IntPtr section, uint offset);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int command);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr destinationDc,
            ref NativePoint destination, ref NativePoint size, IntPtr sourceDc, ref NativePoint origin,
            uint colorKey, ref BlendFunction blend, uint flags);
    }
}
