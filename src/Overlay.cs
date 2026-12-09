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
        private const int PassiveStyle = 0x080800A8;
        private const int PlayingStyle = PassiveStyle & ~0x08000020;
        private const int EscapeShortcut = 0x41;
        private readonly Rectangle bounds;
        private readonly SnowScene scene = new SnowScene();
        private readonly SnowPlay play;
        private readonly WallpaperSnow wallpaper = new WallpaperSnow();
        private IntPtr memoryDc;
        private IntPtr dib;
        private IntPtr previousDib;
        private Bitmap bitmap;
        private Graphics graphics;
        private bool visible;
        private bool escapeRegistered;
        private bool dressing;
        private readonly List<Rectangle> ledges = new List<Rectangle>();
        private readonly List<Rectangle> occlusions = new List<Rectangle>();
        private Rectangle workArea;

        internal Overlay(Rectangle bounds, bool chinese)
        {
            this.bounds = bounds;
            play = new SnowPlay(chinese);
            play.ExitRequested += EndPlay;
            play.Customize += delegate(SnowPlay.Figure figure) {
                dressing = true;
                if (escapeRegistered) UnregisterHotKey(Handle, EscapeShortcut);
                escapeRegistered = false;
                try { SnowPlay.Dress(figure, chinese, this); }
                finally {
                    dressing = false;
                    if (play.Active) escapeRegistered = RegisterHotKey(Handle, EscapeShortcut, 0x4000, 0x1B);
                }
            };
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
                    ExStyle = PassiveStyle
                });
                CreateSurface(bounds.Size);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal bool Playing { get { return play.Active; } }
        internal FestiveScene Festive { get { return scene.Festive; } }
        internal void RequestSurprise(WinterSurprise effect) { scene.RequestSurprise(effect); }
        internal List<Rectangle> Occlusions { get { return occlusions; } }
        internal event Action PlayEnded;
        internal event Action AutomaticFrostRequested
        {
            add { scene.AutomaticFrostRequested += value; }
            remove { scene.AutomaticFrostRequested -= value; }
        }

        internal void SetDesktop(IList<WindowLedge> localLedges, Rectangle localWorkArea)
        {
            scene.UpdateWindows(localLedges);
            scene.SetSnowOcclusions(occlusions);
            ledges.Clear();
            foreach (WindowLedge ledge in localLedges)
                ledges.Add(ledge.Edge);
            workArea = localWorkArea;
            play.SetGeometry(workArea, ledges);
        }

        internal void Render(Point screenCursor, float elapsedSeconds, int density, bool decorations,
            FestiveOptions options, int photoIndex, DateTime localTime)
        {
            var cursor = new Point(-1, -1);
            if (bounds.Contains(screenCursor))
                cursor = new Point(screenCursor.X - bounds.X, screenCursor.Y - bounds.Y);

            graphics.Clear(Color.Transparent);
            wallpaper.Render(graphics, bounds.Size, workArea, occlusions, photoIndex, elapsedSeconds);
            scene.Render(graphics, bounds.Size, ledges, workArea, cursor, elapsedSeconds, density, decorations, options, localTime);
            play.Render(graphics, elapsedSeconds);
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
            EndPlay();
            if (!visible)
                return;
            ShowWindow(Handle, 0);
            visible = false;
        }

        internal bool BeginPlay()
        {
            if (!visible || workArea.Width <= 0 || workArea.Height <= 0)
                return false;
            play.Active = true;
            SetInteractionStyle(PlayingStyle);
            escapeRegistered = RegisterHotKey(Handle, EscapeShortcut, 0x4000, 0x1B);
            SetForegroundWindow(Handle);
            return play.Active;
        }

        internal void EndPlay()
        {
            if (!play.Active)
                return;
            play.Active = false;
            if (escapeRegistered)
                UnregisterHotKey(Handle, EscapeShortcut);
            escapeRegistered = false;
            if (GetCapture() == Handle)
                ReleaseCapture();
            SetInteractionStyle(PassiveStyle);
            if (PlayEnded != null)
                PlayEnded();
        }

        private void SetInteractionStyle(int style)
        {
            SetWindowLongW(Handle, -20, style); // GWL_EXSTYLE
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37); // Refresh cached window styles.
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
            switch (message.Msg)
            {
                case 0x06: // WM_ACTIVATE
                    if (play.Active && !dressing && (message.WParam.ToInt64() & 0xffff) == 0)
                        EndPlay();
                    break;
                case 0x84: // WM_NCHITTEST
                    Point point = MousePoint(message.LParam);
                    point.Offset(-bounds.X, -bounds.Y);
                    message.Result = new IntPtr(play.Active && play.IsInside(point) ? 1 : -1);
                    return;
                case 0x100: // WM_KEYDOWN
                    if (play.Active && !dressing && message.WParam.ToInt32() == 0x1B)
                    {
                        EndPlay();
                        return;
                    }
                    break;
                case 0x312: // WM_HOTKEY
                    if (message.WParam.ToInt32() == EscapeShortcut)
                    {
                        EndPlay();
                        return;
                    }
                    break;
                case 0x201: // WM_LBUTTONDOWN
                    if (play.Active && play.Press(MousePoint(message.LParam)))
                        SetCapture(Handle);
                    break;
                case 0x200: // WM_MOUSEMOVE
                    if (play.Active)
                        play.Move(MousePoint(message.LParam));
                    break;
                case 0x202: // WM_LBUTTONUP
                    if (play.Active)
                    {
                        play.Release(MousePoint(message.LParam));
                        if (GetCapture() == Handle)
                            ReleaseCapture();
                    }
                    break;
                case 0x215: // WM_CAPTURECHANGED
                    play.CancelDrag();
                    break;
            }
            base.WndProc(ref message);
        }

        private static Point MousePoint(IntPtr lParam)
        {
            long packed = lParam.ToInt64();
            return new Point(unchecked((short)packed), unchecked((short)(packed >> 16)));
        }

        public void Dispose()
        {
            EndPlay();
            if (Handle != IntPtr.Zero)
                DestroyHandle();
            play.Dispose();
            wallpaper.Dispose();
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

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int SetWindowLongW(IntPtr hwnd, int index, int value);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        [DllImport("user32.dll")]
        private static extern IntPtr SetCapture(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetCapture();

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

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
