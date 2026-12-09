using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Frostlight
{
    internal struct WindowLedge
    {
        internal readonly IntPtr Window;
        internal readonly Rectangle Edge;
        internal readonly Rectangle WindowBounds;

        internal WindowLedge(IntPtr window, Rectangle edge, Rectangle windowBounds)
        {
            Window = window;
            Edge = edge;
            WindowBounds = windowBounds;
        }
    }

    internal static class DesktopWindows
    {
        private const int WindowStyle = -16;
        private const int ExtendedWindowStyle = -20;
        private const int Caption = 0x00C00000;
        private const int ThickFrame = 0x00040000;
        private const int ToolWindow = 0x00000080;
        private const int TransparentWindow = 0x00000020;
        private const int ExtendedFrameBounds = 9;
        private const int Cloaked = 14;
        private const int MinimumLedgeWidth = 24;
        private const int MinimumWindowHeight = 24;
        private const int MinimumFullscreenOverlap = 24;
        private const int FullscreenTolerance = 2;
        private const uint NearestMonitor = 2;

        internal static List<Rectangle> GetLedges(Rectangle screenBounds, int processId)
        {
            var geometry = GetWindowLedges(screenBounds, processId, null);
            var ledges = new List<Rectangle>(geometry.Count);
            foreach (WindowLedge ledge in geometry)
                ledges.Add(ledge.Edge);
            return ledges;
        }

        internal static List<WindowLedge> GetWindowLedges(Rectangle screenBounds, int processId,
            List<Rectangle> occlusions)
        {
            var geometry = new List<WindowLedge>();
            var ledges = new List<Rectangle>();
            var higherWindows = new List<Rectangle>();
            var className = new StringBuilder(128);
            IntPtr shellWindow = GetShellWindow();
            if (occlusions != null)
                occlusions.Clear();

            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                Rectangle bounds;
                uint ownerProcess;
                if (!TryGetApplicationBounds(window, shellWindow, className, out bounds, out ownerProcess))
                    return true;

                Rectangle clipped = Rectangle.Intersect(screenBounds, bounds);
                if (clipped.Width <= 0 || clipped.Height <= 0)
                    return true;
                if (occlusions != null)
                {
                    Rectangle localClip = clipped;
                    localClip.Offset(-screenBounds.Left, -screenBounds.Top);
                    occlusions.Add(localClip);
                }
                if (ownerProcess == unchecked((uint)processId))
                    return true;

                int top = bounds.Top;
                // Some maximized frames include invisible borders beyond their own display.
                if (top < screenBounds.Top && IsZoomed(window) && IsOnMonitor(window, screenBounds))
                    top = screenBounds.Top;
                if (top >= screenBounds.Top && bounds.Height >= MinimumWindowHeight)
                {
                    ledges.Clear();
                    ledges.Add(new Rectangle(clipped.Left, top, clipped.Width, 1));
                    foreach (Rectangle higherWindow in higherWindows)
                        SubtractCoveredSpans(ledges, higherWindow);

                    Rectangle localBounds = bounds;
                    localBounds.Offset(-screenBounds.Left, -screenBounds.Top);
                    foreach (Rectangle ledge in ledges)
                    {
                        if (ledge.Width < MinimumLedgeWidth)
                            continue;
                        Rectangle localEdge = ledge;
                        localEdge.Offset(-screenBounds.Left, -screenBounds.Top);
                        geometry.Add(new WindowLedge(window, localEdge, localBounds));
                    }
                }

                higherWindows.Add(clipped);
                return true;
            }, IntPtr.Zero);

            return geometry;
        }

        internal static bool IsHiddenOrMinimized(IntPtr window)
        {
            return !IsWindowVisible(window) || IsIconic(window);
        }

        private static bool IsOnMonitor(IntPtr window, Rectangle screenBounds)
        {
            var screen = new NativeRectangle
            {
                Left = screenBounds.Left, Top = screenBounds.Top, Right = screenBounds.Right, Bottom = screenBounds.Bottom
            };
            return MonitorFromWindow(window, NearestMonitor) == MonitorFromRect(ref screen, NearestMonitor);
        }

        internal static bool IsFullscreen(Rectangle screenBounds, int processId)
        {
            bool fullscreen = false;
            var className = new StringBuilder(128);
            IntPtr shellWindow = GetShellWindow();

            // The top application can differ per monitor, independently of keyboard focus.
            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                Rectangle bounds;
                uint ownerProcess;
                if (!TryGetApplicationBounds(window, shellWindow, className, out bounds, out ownerProcess)
                    || ownerProcess == unchecked((uint)processId))
                    return true;

                Rectangle overlap = Rectangle.Intersect(screenBounds, bounds);
                if (overlap.Width < MinimumFullscreenOverlap || overlap.Height < MinimumFullscreenOverlap)
                    return true;

                fullscreen = bounds.Left <= screenBounds.Left + FullscreenTolerance
                    && bounds.Top <= screenBounds.Top + FullscreenTolerance
                    && bounds.Right >= screenBounds.Right - FullscreenTolerance
                    && bounds.Bottom >= screenBounds.Bottom - FullscreenTolerance;
                if (fullscreen)
                {
                    // A snapped or custom-maximized app can fill the monitor without reporting IsZoomed.
                    int style = GetWindowLongW(window, WindowStyle);
                    fullscreen = (style & Caption) != Caption
                        && ((style & ThickFrame) == 0 || !IsZoomed(window));
                }

                return false;
            }, IntPtr.Zero);
            return fullscreen;
        }

        private static void SubtractCoveredSpans(List<Rectangle> spans, Rectangle cover)
        {
            for (int i = spans.Count - 1; i >= 0; i--)
            {
                Rectangle span = spans[i];
                if (span.Y < cover.Top || span.Y >= cover.Bottom
                    || span.Right <= cover.Left || span.Left >= cover.Right)
                    continue;

                bool hasLeft = span.Left < cover.Left;
                bool hasRight = span.Right > cover.Right;
                Rectangle right = Rectangle.FromLTRB(cover.Right, span.Top, span.Right, span.Bottom);
                if (hasLeft)
                {
                    spans[i] = Rectangle.FromLTRB(span.Left, span.Top, cover.Left, span.Bottom);
                    if (hasRight)
                        spans.Insert(i + 1, right);
                }
                else if (hasRight)
                {
                    spans[i] = right;
                }
                else
                {
                    spans.RemoveAt(i);
                }
            }
        }

        private static bool TryGetApplicationBounds(IntPtr window, IntPtr shellWindow, StringBuilder className,
            out Rectangle bounds, out uint ownerProcess)
        {
            bounds = Rectangle.Empty;
            ownerProcess = 0;
            if (window == IntPtr.Zero || window == shellWindow || !IsWindowVisible(window) || IsIconic(window))
                return false;

            if (GetWindowThreadProcessId(window, out ownerProcess) == 0)
                return false;

            int style = GetWindowLongW(window, ExtendedWindowStyle);
            if ((style & (ToolWindow | TransparentWindow)) != 0)
                return false;

            int cloaked;
            if (GetDwmIntAttribute(window, Cloaked, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                return false;

            if (GetClassNameW(window, className, className.Capacity) == 0)
                return false;

            switch (className.ToString())
            {
                case "Progman":
                case "WorkerW":
                case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":
                    return false;
            }

            NativeRectangle frame;
            if (GetDwmRectangleAttribute(window, ExtendedFrameBounds, out frame, Marshal.SizeOf(typeof(NativeRectangle))) != 0
                && !GetWindowRect(window, out frame))
                return false;

            if (frame.Right <= frame.Left || frame.Bottom <= frame.Top)
                return false;

            bounds = Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);
            return true;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        private delegate bool WindowCallback(IntPtr window, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(WindowCallback callback, IntPtr data);

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(ref NativeRectangle rectangle, uint flags);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int GetWindowLongW(IntPtr window, int index);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetClassNameW(IntPtr window, StringBuilder className, int capacity);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out NativeRectangle bounds);

        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
        private static extern int GetDwmIntAttribute(IntPtr window, int attribute, out int value, int size);

        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
        private static extern int GetDwmRectangleAttribute(IntPtr window, int attribute, out NativeRectangle value, int size);
    }
}
