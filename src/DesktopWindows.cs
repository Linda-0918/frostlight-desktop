using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Frostlight
{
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

        internal static List<Rectangle> GetLedges(Rectangle screenBounds, int processId)
        {
            var ledges = new List<Rectangle>();
            var higherWindows = new List<Rectangle>();
            var className = new StringBuilder(128);
            IntPtr shellWindow = GetShellWindow();

            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                Rectangle bounds;
                if (!TryGetApplicationBounds(window, shellWindow, processId, className, out bounds))
                    return true;

                Rectangle clipped = Rectangle.Intersect(screenBounds, bounds);
                if (clipped.Width <= 0 || clipped.Height <= 0)
                    return true;

                // A window extending above a monitor has no visible top edge on it.
                if (bounds.Top >= screenBounds.Top && bounds.Height >= MinimumWindowHeight)
                {
                    int firstSpan = ledges.Count;
                    ledges.Add(new Rectangle(clipped.Left, bounds.Top, clipped.Width, 1));
                    foreach (Rectangle higherWindow in higherWindows)
                        SubtractCoveredSpans(ledges, firstSpan, higherWindow);

                    for (int i = ledges.Count - 1; i >= firstSpan; i--)
                    {
                        if (ledges[i].Width < MinimumLedgeWidth)
                            ledges.RemoveAt(i);
                    }
                }

                higherWindows.Add(clipped);
                return true;
            }, IntPtr.Zero);

            for (int i = 0; i < ledges.Count; i++)
            {
                Rectangle local = ledges[i];
                local.Offset(-screenBounds.Left, -screenBounds.Top);
                ledges[i] = local;
            }
            return ledges;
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
                if (!TryGetApplicationBounds(window, shellWindow, processId, className, out bounds))
                    return true;

                Rectangle overlap = Rectangle.Intersect(screenBounds, bounds);
                if (overlap.Width < MinimumFullscreenOverlap || overlap.Height < MinimumFullscreenOverlap)
                    return true;

                fullscreen = bounds.Left <= screenBounds.Left + FullscreenTolerance
                    && bounds.Top <= screenBounds.Top + FullscreenTolerance
                    && bounds.Right >= screenBounds.Right - FullscreenTolerance
                    && bounds.Bottom >= screenBounds.Bottom - FullscreenTolerance;
                if (fullscreen && IsZoomed(window))
                {
                    // A decorated maximized window can fill a monitor with an auto-hidden taskbar.
                    int style = GetWindowLongW(window, WindowStyle);
                    fullscreen = (style & Caption) != Caption && (style & ThickFrame) == 0;
                }

                return false;
            }, IntPtr.Zero);
            return fullscreen;
        }

        private static void SubtractCoveredSpans(List<Rectangle> spans, int firstSpan, Rectangle cover)
        {
            for (int i = spans.Count - 1; i >= firstSpan; i--)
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

        private static bool TryGetApplicationBounds(IntPtr window, IntPtr shellWindow, int processId,
            StringBuilder className, out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            if (window == IntPtr.Zero || window == shellWindow || !IsWindowVisible(window) || IsIconic(window))
                return false;

            uint ownerProcess;
            if (GetWindowThreadProcessId(window, out ownerProcess) == 0 || ownerProcess == unchecked((uint)processId))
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
