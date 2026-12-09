using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Frostlight
{
    internal sealed class SnowScene : IDisposable
    {
        private const float MaximumDensityArea = 3840f * 2160f;
        internal readonly FestiveScene Festive = new FestiveScene();
        private readonly HolidayVisitors visitors = new HolidayVisitors();
        private const int MaximumSnowChunks = 220;
        private readonly Random random = new Random(Guid.NewGuid().GetHashCode());
        private readonly List<Flake> flakes = new List<Flake>();
        private readonly List<SnowChunk> snowChunks = new List<SnowChunk>();
        private readonly Dictionary<Rectangle, Snowbank> banks = new Dictionary<Rectangle, Snowbank>();
        private readonly List<Snowbank> activeBanks = new List<Snowbank>();
        private readonly List<Rectangle> emptyBanks = new List<Rectangle>();
        private readonly SolidBrush flakeBrush = new SolidBrush(Color.White);
        private readonly SolidBrush snowShadow = new SolidBrush(Color.FromArgb(148, 137, 189, 216));
        private readonly SolidBrush snowFill = new SolidBrush(Color.FromArgb(232, 232, 247, 255));
        private readonly GraphicsPath bankPath = new GraphicsPath();
        private readonly Bitmap crystal = CreateCrystal();
        private readonly Bitmap tree = CreateTree();
        private readonly Bitmap snowman = CreateSnowman();
        private readonly Bitmap redGift = CreateGift(Color.FromArgb(232, 53, 86), Color.FromArgb(255, 210, 84));
        private readonly Bitmap blueGift = CreateGift(Color.FromArgb(56, 134, 234), Color.FromArgb(255, 239, 181));
        private Size lastSize;
        private Point lastCursor = new Point(-1, -1);
        private Rectangle taskbarWorkArea;
        private Snowbank taskbarFrost;
        private Matrix taskbarFrostTransform;
        private float frostDeposits;
        private float time;
        private Dictionary<IntPtr, WindowTrack> windows = new Dictionary<IntPtr, WindowTrack>();
        private long windowSample;

        private sealed class Flake
        {
            public float X;
            public float Y;
            public float Phase;
            public float Depth;
            public float Speed;
            public float Push;
            public float Lift;
            public bool Crystal;
        }

        private sealed class WindowTrack
        {
            internal readonly Rectangle Bounds;
            internal readonly List<Rectangle> Edges = new List<Rectangle>();

            internal WindowTrack(Rectangle bounds)
            {
                Bounds = bounds;
            }
        }

        private sealed class MovingBank
        {
            internal Snowbank Bank;
            internal WindowTrack Destination;
            internal int OffsetX;
        }

        private struct SnowChunk
        {
            internal float X, Y, VelocityX, VelocityY, Radius, Age;
            internal int SourceTop;
        }

        private sealed class Snowbank
        {
            public readonly Rectangle Edge;
            private readonly float[] heights;
            private readonly PointF[] outline;
            private readonly float cellWidth;
            public bool Active;
            public float Peak { get; private set; }

            public Snowbank(Rectangle edge)
            {
                Edge = edge;
                heights = new float[Math.Max(1, (edge.Width + 11) / 12)];
                outline = new PointF[heights.Length + 2];
                cellWidth = (float)edge.Width / heights.Length;
            }

            public void SeedFrost(float scale)
            {
                Active = true;
                for (int i = 0; i < heights.Length; i++)
                    heights[i] = (1.3f + 0.4f * (float)Math.Sin(i * 1.1)) * scale;
            }

            public void Collect(float x, float scale)
            {
                int cell = Math.Min(heights.Length - 1, Math.Max(0, (int)((x - Edge.Left) / cellWidth)));
                float limit = 8.5f * scale;
                heights[cell] = Math.Min(limit, heights[cell] + 1.1f * scale);
                if (cell > 0)
                    heights[cell - 1] = Math.Min(limit, heights[cell - 1] + 0.38f * scale);
                if (cell + 1 < heights.Length)
                    heights[cell + 1] = Math.Min(limit, heights[cell + 1] + 0.38f * scale);
            }

            public void TransferTo(Snowbank destination, int offsetX, float scale)
            {
                for (int i = 0; i < heights.Length; i++)
                {
                    float x = CellCenter(i) + offsetX;
                    if (heights[i] <= 0.18f || x < destination.Edge.Left || x >= destination.Edge.Right)
                        continue;
                    int cell = Math.Min(destination.heights.Length - 1, (int)((x - destination.Edge.Left)
                        / destination.cellWidth));
                    destination.heights[cell] = Math.Min(8.5f * scale, destination.heights[cell] + heights[i]);
                    destination.Peak = Math.Max(destination.Peak, destination.heights[cell]);
                }
            }

            public void Shed(Action<float, float> emit)
            {
                // Combine nearby occupied cells so a long ledge emits clumps, not one particle per cell.
                int group = Math.Max(1, (heights.Length + 21) / 22);
                for (int start = 0; start < heights.Length; start += group)
                {
                    int peakCell = start;
                    for (int i = start + 1; i < Math.Min(start + group, heights.Length); i++)
                    {
                        if (heights[i] > heights[peakCell])
                            peakCell = i;
                    }
                    if (heights[peakCell] >= 0.65f)
                        emit(CellCenter(peakCell), heights[peakCell]);
                }
            }

            public void ClearRange(float start, float end)
            {
                int first = Math.Max(0, (int)Math.Floor(Math.Min(start, end) / cellWidth));
                int last = Math.Min(heights.Length, (int)Math.Ceiling(Math.Max(start, end) / cellWidth));
                if (last > first)
                    Array.Clear(heights, first, last - first);
            }

            private float CellCenter(int cell)
            {
                return Edge.Left + (cell + 0.5f) * cellWidth;
            }

            public void Melt(float delta, float scale)
            {
                float rate = (Active ? 0.03f : 13f) * scale * delta;
                Peak = 0;
                for (int i = 0; i < heights.Length; i++)
                {
                    heights[i] = Math.Max(0, heights[i] - rate);
                    Peak = Math.Max(Peak, heights[i]);
                }
            }

            public void Paint(Graphics g, GraphicsPath path, Brush fill, Brush shadow)
            {
                if (Peak < 0.18f)
                    return;
                float baseline = Edge.Top + 0.5f;
                float right = Edge.Right;
                outline[0] = new PointF(Edge.Left, baseline);
                for (int i = 0; i < heights.Length; i++)
                    outline[i + 1] = new PointF(Edge.Left + (i + 0.5f) * cellWidth, baseline - heights[i]);
                outline[heights.Length + 1] = new PointF(right, baseline);
                path.Reset();
                path.AddCurve(outline, 0.36f);
                path.CloseFigure();
                g.TranslateTransform(0, 1.2f);
                g.FillPath(shadow, path);
                g.TranslateTransform(0, -1.2f);
                g.FillPath(fill, path);
            }
        }

        internal void UpdateWindows(IList<WindowLedge> ledges)
        {
            var nextWindows = new Dictionary<IntPtr, WindowTrack>();
            Rectangle ground = GetDesktopEdge(lastSize, taskbarWorkArea);
            foreach (WindowLedge ledge in ledges)
            {
                // Track the same exposed window ledges that RefreshEdges uses for accumulation.
                if (ledge.Edge.Top < 3 || (!lastSize.IsEmpty && ledge.Edge.Top >= ground.Top))
                    continue;
                WindowTrack current;
                if (!nextWindows.TryGetValue(ledge.Window, out current))
                {
                    current = new WindowTrack(ledge.WindowBounds);
                    nextWindows.Add(ledge.Window, current);
                }
                current.Edges.Add(ledge.Edge);
            }

            long now = Stopwatch.GetTimestamp();
            float elapsed = Math.Max(0.06f, Math.Min(0.30f, (float)(now - windowSample) / Stopwatch.Frequency));
            windowSample = now;
            float scale = Math.Max(0.82f, Math.Min(1.7f, lastSize.Height / 1000f));
            var movingBanks = new List<MovingBank>();
            foreach (KeyValuePair<IntPtr, WindowTrack> previous in windows)
            {
                WindowTrack current;
                bool tracked = nextWindows.TryGetValue(previous.Key, out current);
                WindowTrack old = previous.Value;
                if (tracked && current.Bounds == old.Bounds && SameEdges(current.Edges, old.Edges))
                    continue;

                int x = tracked ? current.Bounds.X - old.Bounds.X : 0;
                int y = tracked ? current.Bounds.Y - old.Bounds.Y : 0;
                bool dislodged = tracked ? (Math.Abs(x) + Math.Abs(y)) / elapsed >= 430f * scale
                    : DesktopWindows.IsHiddenOrMinimized(previous.Key);
                foreach (Rectangle edge in old.Edges)
                {
                    Snowbank bank;
                    if (edge == ground || !banks.TryGetValue(edge, out bank))
                        continue;
                    banks.Remove(edge);
                    if (dislodged)
                        ShedBank(bank, x, y, scale);
                    else if (tracked)
                        movingBanks.Add(new MovingBank { Bank = bank, Destination = current, OffsetX = x });
                }
            }

            // Remove all old locations before merging so simultaneous moves cannot erase a new bank.
            foreach (MovingBank moved in movingBanks)
            {
                foreach (Rectangle destination in moved.Destination.Edges)
                {
                    if (moved.Bank.Edge.Right + moved.OffsetX <= destination.Left
                        || moved.Bank.Edge.Left + moved.OffsetX >= destination.Right)
                        continue;
                    Snowbank receiving;
                    if (!banks.TryGetValue(destination, out receiving))
                    {
                        receiving = new Snowbank(destination);
                        banks.Add(destination, receiving);
                    }
                    moved.Bank.TransferTo(receiving, moved.OffsetX, scale);
                }
            }
            windows = nextWindows;
        }

        private static bool SameEdges(List<Rectangle> current, List<Rectangle> old)
        {
            if (current.Count != old.Count)
                return false;
            for (int i = 0; i < current.Count; i++)
            {
                if (current[i] != old[i])
                    return false;
            }
            return true;
        }

        private void ShedBank(Snowbank bank, int offsetX, int offsetY, float scale)
        {
            float slideX = Math.Max(-35f * scale, Math.Min(35f * scale, offsetX * 0.23f));
            float slideY = Math.Max(-18f * scale, Math.Min(12f * scale, offsetY * 0.24f));
            float push = Math.Max(-108f, Math.Min(108f, offsetX * 0.85f));
            bank.Shed(delegate(float x, float depth)
            {
                if (snowChunks.Count >= MaximumSnowChunks)
                    return;
                snowChunks.Add(new SnowChunk {
                    X = x + slideX,
                    Y = bank.Edge.Top + slideY - depth * 0.7f,
                    VelocityX = push + (Next() - 0.5f) * 44f * scale,
                    VelocityY = -(8f + Next() * 31f) * scale,
                    Radius = (2.8f + Next() * 1.9f) * scale + depth * 0.46f,
                    SourceTop = bank.Edge.Top
                });
            });
        }

        public void Render(Graphics graphics, Size size, IList<Rectangle> ledges, Rectangle workArea,
            Point cursor, float elapsedSeconds, int density, bool decorations,
            FestiveOptions options = null, DateTime localTime = default(DateTime))
        {
            if (size.Width < 2 || size.Height < 2)
                return;
            density = Math.Max(1, Math.Min(3, density));
            bool resized = size != lastSize;
            if (resized)
            {
                lastSize = size;
                flakes.Clear();
                banks.Clear();
                snowChunks.Clear();
            }

            float delta = Math.Max(0, Math.Min(0.07f, elapsedSeconds));
            float scale = Math.Max(0.82f, Math.Min(1.7f, size.Height / 1000f));
            time = (time + delta) % 10000f;
            Rectangle usableArea = Rectangle.Intersect(new Rectangle(Point.Empty, size), workArea);
            if (resized || usableArea != taskbarWorkArea)
                RefreshTaskbarFrost(size, usableArea, scale);

            Rectangle desktopEdge = GetDesktopEdge(size, workArea);
            float villageScale = Math.Min(scale, Math.Max(0.42f, (desktopEdge.Width - 24f) / 600f));
            Rectangle leftVillage, rightVillage;
            PlaceVillage(desktopEdge, villageScale, out leftVillage, out rightVillage);
            RefreshEdges(size, ledges, desktopEdge);
            SetFlakeCount(size, density, resized);
            AdvanceFlakes(size, desktopEdge, cursor, delta, scale);
            AdvanceSnowChunks(size, desktopEdge, delta, scale);

            GraphicsState clip = taskbarFrost == null ? null : graphics.Save();
            try
            {
                if (clip != null)
                    graphics.SetClip(taskbarWorkArea, CombineMode.Intersect);
                if (decorations || (options != null && options.Characters))
                {
                    DrawVillageBase(graphics, leftVillage, villageScale);
                    DrawVillageBase(graphics, rightVillage, villageScale);
                }
                if (options != null)
                {
                    Snowbank plowBank = taskbarFrost;
                    if (plowBank == null)
                        banks.TryGetValue(desktopEdge, out plowBank);
                    Action<float, float> clearSnow = plowBank == null ? null : (Action<float, float>)plowBank.ClearRange;
                    Festive.Render(graphics, size, desktopEdge, usableArea, cursor, delta, scale, decorations,
                        options.Lights, options.Pet, options.Surprises, options.AutoPlow,
                        plowBank == null ? 0f : plowBank.Peak, clearSnow, localTime, options.WarmLights, ledges,
                        leftVillage, villageScale);
                    if (options.Characters)
                        visitors.Render(graphics, desktopEdge, cursor, villageScale, delta,
                            leftVillage.Left + leftVillage.Width * 0.77f,
                            rightVillage.Left + rightVillage.Width * 0.26f);
                }
                DrawBanks(graphics, delta, scale);
                if (decorations)
                    DrawVillage(graphics, leftVillage, rightVillage, villageScale,
                        options == null ? 0f : Festive.TreeBend);
                DrawFlakes(graphics, scale);
                DrawSnowChunks(graphics);
                if (taskbarFrost != null)
                    DrawTaskbarFrost(graphics, delta, scale, density);
            }
            finally
            {
                if (clip != null)
                    graphics.Restore(clip);
            }
        }

        private void RefreshTaskbarFrost(Size size, Rectangle workArea, float scale)
        {
            taskbarWorkArea = workArea;
            taskbarFrost = null;
            frostDeposits = 0;
            if (taskbarFrostTransform != null)
            {
                taskbarFrostTransform.Dispose();
                taskbarFrostTransform = null;
            }
            if (workArea.Width <= 0 || workArea.Height <= 0)
                return;

            int left = workArea.Left;
            int top = workArea.Top;
            int right = size.Width - workArea.Right;
            int largest = Math.Max(top, Math.Max(left, right));
            // The bottom taskbar already catches falling snow on its upper edge.
            if (largest <= size.Height - workArea.Bottom)
                return;

            // Map a horizontal snowbank to the taskbar's inner edge, with frost facing the work area.
            int length = workArea.Height;
            const float inset = 1.4f;
            if (largest == top)
            {
                length = workArea.Width;
                taskbarFrostTransform = new Matrix(1, 0, 0, -1, left, top + inset);
            }
            else if (largest == left)
                taskbarFrostTransform = new Matrix(0, 1, -1, 0, left + inset, top);
            else
                taskbarFrostTransform = new Matrix(0, 1, 1, 0, workArea.Right - inset, top);

            taskbarFrost = new Snowbank(new Rectangle(0, 0, length, 1));
            taskbarFrost.SeedFrost(scale);
        }

        private void DrawTaskbarFrost(Graphics graphics, float delta, float scale, int density)
        {
            frostDeposits += delta * (8f + 4f * density);
            while (frostDeposits >= 1f)
            {
                taskbarFrost.Collect(Next() * taskbarFrost.Edge.Width, scale);
                frostDeposits -= 1f;
            }
            taskbarFrost.Melt(delta, scale);
            graphics.MultiplyTransform(taskbarFrostTransform);
            taskbarFrost.Paint(graphics, bankPath, snowFill, snowShadow);
        }

        private static Rectangle GetDesktopEdge(Size screen, Rectangle workArea)
        {
            int left = Math.Max(0, workArea.Left);
            int right = Math.Min(screen.Width, workArea.Right);
            int top = workArea.Bottom;
            if (right <= left || top <= 0)
                return new Rectangle(0, screen.Height - 2, screen.Width, 1);
            return new Rectangle(left, Math.Min(top, screen.Height - 2), right - left, 1);
        }

        private static void PlaceVillage(Rectangle edge, float scale, out Rectangle left, out Rectangle right)
        {
            int width = Math.Min(edge.Width / 2, (int)Math.Round(260 * scale));
            int inset = Math.Min(Math.Max(0, (edge.Width - 2 * width) / 3),
                (int)Math.Round(Math.Min(edge.Width * 0.095f, 96 * scale)));
            left = new Rectangle(edge.Left + inset, edge.Top, width, edge.Height);
            right = new Rectangle(edge.Right - inset - width, edge.Top, width, edge.Height);
        }

        private void RefreshEdges(Size size, IList<Rectangle> ledges, Rectangle desktopEdge)
        {
            foreach (Snowbank bank in banks.Values)
                bank.Active = false;
            activeBanks.Clear();
            TrackEdge(desktopEdge);
            foreach (Rectangle ledge in ledges)
            {
                int left = Math.Max(0, ledge.Left);
                int right = Math.Min(size.Width, ledge.Right);
                if (ledge.Top >= 3 && ledge.Top < desktopEdge.Top && right - left >= 16)
                    TrackEdge(new Rectangle(left, ledge.Top, right - left, 1));
            }
        }

        private void TrackEdge(Rectangle edge)
        {
            Snowbank bank;
            if (!banks.TryGetValue(edge, out bank))
            {
                bank = new Snowbank(edge);
                banks.Add(edge, bank);
            }
            if (bank.Active)
                return;
            bank.Active = true;
            activeBanks.Add(bank);
        }

        private void SetFlakeCount(Size size, int density, bool fillScreen)
        {
            // Stop scaling at 4K so the same particle cap cannot flatten all three intensities.
            float surface = Math.Min(MaximumDensityArea, (float)size.Width * size.Height);
            float coverage = (float)Math.Sqrt(surface / 1450000f);
            int count = Math.Min(700, Math.Max(35, (int)(coverage * (70 + 75 * density))));
            if (flakes.Count > count)
                flakes.RemoveRange(count, flakes.Count - count);
            while (flakes.Count < count)
            {
                Flake flake = new Flake();
                Reset(flake, size, fillScreen);
                flakes.Add(flake);
            }
        }

        private void Reset(Flake flake, Size size, bool fillScreen)
        {
            flake.X = Next() * (size.Width + 12) - 6;
            flake.Y = fillScreen ? Next() * size.Height : -12f - Next() * 85f;
            flake.Phase = Next() * 7f;
            flake.Depth = Next();
            flake.Speed = 23f + 57f * flake.Depth + Next() * 13f;
            flake.Push = 0;
            flake.Lift = 0;
            flake.Crystal = flake.Depth > 0.48f && Next() > 0.84f;
        }

        private void AdvanceFlakes(Size size, Rectangle desktopEdge, Point cursor, float delta, float scale)
        {
            float wind = 10f + 12f * (float)Math.Sin(time * 0.42f);
            bool sweep = cursor.X >= 0 && cursor.Y >= 0 && lastCursor.X >= 0 && lastCursor.Y >= 0
                && Math.Abs(cursor.X - lastCursor.X) + Math.Abs(cursor.Y - lastCursor.Y) > 3;
            float reach = 37f * scale;
            foreach (Flake flake in flakes)
            {
                if (sweep)
                {
                    float dx = flake.X - cursor.X;
                    float dy = flake.Y - cursor.Y;
                    float distance = dx * dx + dy * dy;
                    if (distance < reach * reach)
                    {
                        float influence = 1f - (float)Math.Sqrt(distance) / reach;
                        flake.Push = Math.Max(-130f, Math.Min(130f, flake.Push + dx * 4f * influence));
                        flake.Lift = Math.Max(flake.Lift, 96f * influence);
                    }
                }

                float oldY = flake.Y;
                float oldX = flake.X;
                float sway = (float)Math.Sin(flake.Phase + time * (0.55f + flake.Depth)) * (6f + flake.Depth * 13f);
                flake.X += (sway + wind + flake.Push) * delta * scale;
                flake.Y += (flake.Speed - flake.Lift) * delta * scale;
                flake.Push *= Math.Max(0, 1f - 4f * delta);
                flake.Lift *= Math.Max(0, 1f - 4.7f * delta);

                float hitX;
                Snowbank hit = FindLanding(oldX, oldY, flake.X, flake.Y, desktopEdge,
                    flake.Depth > 0.68f, 0, out hitX);

                if (hit != null)
                {
                    hit.Collect(hitX, scale);
                    Reset(flake, size, false);
                }
                else if (flake.Y > size.Height + 8)
                    Reset(flake, size, false);
                else if (flake.X > size.Width + 10)
                    flake.X = -9;
                else if (flake.X < -10)
                    flake.X = size.Width + 9;
            }
            lastCursor = cursor;
        }

        private void AdvanceSnowChunks(Size size, Rectangle desktopEdge, float delta, float scale)
        {
            for (int i = snowChunks.Count - 1; i >= 0; i--)
            {
                SnowChunk chunk = snowChunks[i];
                float oldX = chunk.X;
                float oldY = chunk.Y;
                chunk.X += chunk.VelocityX * delta;
                chunk.Y += chunk.VelocityY * delta;
                chunk.VelocityY += 340f * scale * delta;
                chunk.VelocityX *= Math.Max(0f, 1f - 0.7f * delta);
                chunk.Age += delta;

                float hitX;
                Snowbank hit = FindLanding(oldX, oldY, chunk.X, chunk.Y, desktopEdge, false,
                    chunk.SourceTop + 4, out hitX);
                if (hit != null)
                {
                    int deposits = Math.Max(1, (int)(chunk.Radius / (2.5f * scale)));
                    for (int j = 0; j < deposits; j++)
                        hit.Collect(hitX, scale);
                    snowChunks.RemoveAt(i);
                }
                else if (chunk.Age > 3.5f || chunk.X < -30f || chunk.X > size.Width + 30f
                    || chunk.Y > size.Height + 20f)
                    snowChunks.RemoveAt(i);
                else
                    snowChunks[i] = chunk;
            }
        }

        private Snowbank FindLanding(float oldX, float oldY, float x, float y,
            Rectangle desktopEdge, bool groundOnly, int minimumY, out float hitX)
        {
            hitX = 0;
            if (y <= oldY)
                return null;
            Snowbank hit = null;
            foreach (Snowbank bank in activeBanks)
            {
                if (bank.Edge.Top < minimumY || (groundOnly && bank.Edge != desktopEdge))
                    continue;
                float lip = bank.Edge.Top - Math.Min(3f, bank.Peak * 0.45f);
                if (oldY >= lip || y < lip || (hit != null && bank.Edge.Top >= hit.Edge.Top))
                    continue;
                float point = oldX + (x - oldX) * ((lip - oldY) / (y - oldY));
                if (point >= bank.Edge.Left && point < bank.Edge.Right)
                {
                    hit = bank;
                    hitX = point;
                }
            }
            return hit;
        }

        private void DrawSnowChunks(Graphics graphics)
        {
            foreach (SnowChunk chunk in snowChunks)
            {
                float size = chunk.Radius * 2f;
                graphics.FillEllipse(snowShadow, chunk.X - chunk.Radius, chunk.Y - chunk.Radius * 0.52f,
                    size, size * 0.71f);
                graphics.FillEllipse(snowFill, chunk.X - chunk.Radius, chunk.Y - chunk.Radius * 0.70f,
                    size * 0.86f, size * 0.61f);
            }
        }

        private void DrawBanks(Graphics graphics, float delta, float scale)
        {
            emptyBanks.Clear();
            foreach (KeyValuePair<Rectangle, Snowbank> pair in banks)
            {
                Snowbank bank = pair.Value;
                bank.Melt(delta, scale);
                bank.Paint(graphics, bankPath, snowFill, snowShadow);
                if (!bank.Active && bank.Peak < 0.18f)
                    emptyBanks.Add(pair.Key);
            }
            foreach (Rectangle edge in emptyBanks)
                banks.Remove(edge);
        }

        private void DrawVillage(Graphics g, Rectangle left, Rectangle right, float scale, float treeBend)
        {
            if (left.Width < 110 || left.Top < 100)
                return;
            float start = left.Left + 61 * scale;
            float end = right.Right - 53 * scale;
            float baseline = left.Top - 2f * scale;
            if (Math.Abs(treeBend) < 0.04f)
                DrawSprite(g, tree, start, baseline, scale * 0.91f);
            else
            {
                GraphicsState treePosition = g.Save();
                g.TranslateTransform(start, baseline);
                g.RotateTransform(treeBend);
                DrawSprite(g, tree, 0, 0, scale * 0.91f);
                g.Restore(treePosition);
            }
            DrawSprite(g, blueGift, start + 58 * scale, baseline - 1.5f * scale, scale * 0.54f);
            DrawSprite(g, redGift, start + 41 * scale, baseline + 2.5f * scale, scale * 0.69f);
            DrawSprite(g, snowman, end, baseline + (float)Math.Sin(time * 1.7f) * 0.65f, scale * 0.76f);
            DrawSprite(g, blueGift, end - 36 * scale, baseline + 1.5f * scale, scale * 0.57f);
        }

        private static void DrawVillageBase(Graphics g, Rectangle edge, float scale)
        {
            if (edge.Width < 110 || edge.Top < 100)
                return;
            float y = edge.Top - 0.7f;
            float left = edge.Left, right = edge.Right, middle = left + edge.Width * 0.55f;
            using (var slope = new GraphicsPath())
            using (var reflectedLight = new LinearGradientBrush(
                new RectangleF(left, y - 15 * scale, edge.Width, 15 * scale),
                Color.FromArgb(120, 185, 213, 250), Color.FromArgb(20, 33, 60, 121), 90))
            {
                slope.AddBezier(left, y, left + edge.Width * 0.12f, y - 13 * scale,
                    left + edge.Width * 0.28f, y - 9 * scale, middle, y - 5 * scale);
                slope.AddBezier(middle, y - 5 * scale, left + edge.Width * 0.76f, y - 14 * scale,
                    right - edge.Width * 0.11f, y - 8 * scale, right, y);
                slope.CloseFigure();
                g.FillPath(reflectedLight, slope);
            }
        }

        private static void DrawSprite(Graphics graphics, Bitmap bitmap, float center, float bottom, float scale)
        {
            float width = bitmap.Width * scale;
            float height = bitmap.Height * scale;
            graphics.DrawImage(bitmap, center - width / 2f, bottom - height, width, height);
        }

        private void DrawFlakes(Graphics g, float scale)
        {
            foreach (Flake flake in flakes)
            {
                if (flake.Y < -8f)
                    continue;
                float size = scale * (1.15f + flake.Depth * 3.15f);
                if (flake.Crystal)
                {
                    float crystalSize = size * 2.7f;
                    g.DrawImage(crystal, flake.X - crystalSize / 2f, flake.Y - crystalSize / 2f,
                        crystalSize, crystalSize);
                    continue;
                }
                flakeBrush.Color = Color.FromArgb(107 + (int)(123 * flake.Depth), 238, 249, 255);
                g.FillEllipse(flakeBrush, flake.X - size / 2f, flake.Y - size / 2f, size, size);
            }
        }

        private float Next()
        {
            return (float)random.NextDouble();
        }

        private static Bitmap DrawBitmap(int width, int height, Action<Graphics> draw)
        {
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                draw(graphics);
            }
            return bitmap;
        }

        private static Bitmap CreateCrystal()
        {
            return DrawBitmap(24, 24, delegate(Graphics g)
            {
                using (Pen spoke = new Pen(Color.FromArgb(213, 235, 249, 255), 1.65f))
                {
                    spoke.StartCap = LineCap.Round;
                    spoke.EndCap = LineCap.Round;
                    for (int i = 0; i < 6; i++)
                    {
                        float angle = (float)(i * Math.PI / 3.0);
                        float x = (float)Math.Cos(angle);
                        float y = (float)Math.Sin(angle);
                        g.DrawLine(spoke, 12, 12, 12 + x * 10, 12 + y * 10);
                        g.DrawLine(spoke, 12 + x * 6, 12 + y * 6, 12 + x * 8 - y * 3, 12 + y * 8 + x * 3);
                        g.DrawLine(spoke, 12 + x * 6, 12 + y * 6, 12 + x * 8 + y * 3, 12 + y * 8 - x * 3);
                    }
                }
            });
        }

        private static Bitmap CreateTree()
        {
            return DrawBitmap(112, 149, delegate(Graphics g)
            {
                Ellipse(g, Color.FromArgb(85, 25, 54, 78), 7, 139, 98, 8);
                Fill(g, Color.FromArgb(99, 67, 64), 48, 116, 16, 24);
                Fill(g, Color.FromArgb(167, 104, 79), 48, 118, 7, 19);
                PaintBough(g, 56, 63, 49, 65, Color.FromArgb(12, 125, 92));
                PaintBough(g, 56, 48, 40, 62, Color.FromArgb(13, 153, 101));
                PaintBough(g, 56, 31, 31, 58, Color.FromArgb(35, 176, 116));
                PaintBough(g, 56, 19, 21, 48, Color.FromArgb(54, 198, 133));
                PaintOrnament(g, 31, 82, Color.FromArgb(255, 94, 119));
                PaintOrnament(g, 62, 76, Color.FromArgb(255, 220, 96));
                PaintOrnament(g, 44, 50, Color.FromArgb(255, 230, 124));
                PaintOrnament(g, 71, 54, Color.FromArgb(146, 224, 255));
                PaintOrnament(g, 40, 111, Color.FromArgb(255, 220, 96));
                PaintOrnament(g, 77, 119, Color.FromArgb(255, 101, 135));
                PaintOrnament(g, 60, 101, Color.FromArgb(151, 227, 255));
                Ellipse(g, Color.FromArgb(92, 255, 199, 77), 40, 0, 32, 32);
                Star(g, 56, 15, 13.5f, 5.8f, Color.FromArgb(255, 210, 72));
                Star(g, 55, 13, 7.5f, 3.2f, Color.FromArgb(255, 248, 193));
            });
        }

        private static void PaintBough(Graphics g, int x, int top, int spread, int height, Color green)
        {
            int bottom = top + height;
            using (GraphicsPath path = new GraphicsPath())
            using (var branch = new LinearGradientBrush(new RectangleF(x - spread, top, spread * 2, height),
                ControlShade(green, 1.25f), Color.FromArgb(11, 71, 68), 47))
            using (var rim = new Pen(Color.FromArgb(132, 20, 75, 66), 1.2f))
            {
                path.AddBezier(x, top, x - 10, bottom - 22, x - spread + 9, bottom - 8, x - spread, bottom - 7);
                path.AddBezier(x - spread, bottom - 7, x - spread + 8, bottom + 4, x + spread - 5, bottom + 2, x + spread, bottom - 7);
                path.AddBezier(x + spread, bottom - 7, x + spread - 9, bottom - 12, x + 14, bottom - 31, x, top);
                path.CloseFigure();
                g.FillPath(branch, path);
                g.DrawPath(rim, path);
            }
            using (Pen garland = new Pen(Color.FromArgb(237, 255, 225, 130), 2.2f))
            {
                garland.StartCap = LineCap.Round;
                garland.EndCap = LineCap.Round;
                g.DrawBezier(garland, x - spread * 0.76f, bottom - 8, x - 5, bottom + 1,
                    x + spread * 0.4f, bottom - 9, x + spread * 0.54f, bottom - 18);
            }
            using (var highlight = new Pen(Color.FromArgb(125, 148, 255, 183), 1.45f))
            {
                highlight.StartCap = LineCap.Round;
                highlight.EndCap = LineCap.Round;
                g.DrawBezier(highlight, x - 1f, top + height * 0.32f, x - spread * 0.18f, bottom - 22f,
                    x - spread * 0.47f, bottom - 14f, x - spread * 0.62f, bottom - 12f);
            }
        }

        private static void PaintOrnament(Graphics g, int x, int y, Color color)
        {
            Ellipse(g, Color.FromArgb(48, color), x - 7, y - 7, 14, 14);
            Ellipse(g, color, x - 3.6f, y - 3.6f, 7.2f, 7.2f);
            Ellipse(g, Color.FromArgb(216, Color.White), x - 2, y - 2.5f, 2, 2);
        }

        private static Bitmap CreateSnowman()
        {
            return DrawBitmap(100, 125, delegate(Graphics g)
            {
                Ellipse(g, Color.FromArgb(85, 25, 54, 78), 10, 115, 80, 8);
                using (Pen twig = new Pen(Color.FromArgb(126, 85, 69), 3f))
                {
                    twig.StartCap = LineCap.Round;
                    twig.EndCap = LineCap.Round;
                    g.DrawLines(twig, new[] { new Point(33, 87), new Point(14, 70), new Point(9, 57) });
                    g.DrawLine(twig, 14, 70, 6, 68);
                    g.DrawLines(twig, new[] { new Point(70, 86), new Point(86, 67), new Point(90, 56) });
                    g.DrawLine(twig, 86, 67, 96, 63);
                }
                ShadeSphere(g, new RectangleF(20, 64, 64, 54));
                ShadeSphere(g, new RectangleF(26, 32, 51, 48));
                Ellipse(g, Color.FromArgb(30, 55, 76), 40, 52, 4, 5);
                Ellipse(g, Color.FromArgb(30, 55, 76), 59, 51, 4, 5);
                Ellipse(g, Color.FromArgb(151, 244, 130, 152), 33, 61, 8, 4);
                Ellipse(g, Color.FromArgb(151, 244, 130, 152), 62, 59, 8, 4);
                Polygon(g, Color.FromArgb(245, 151, 64), new PointF(49, 57), new PointF(72, 57), new PointF(50, 63));
                using (Pen smile = new Pen(Color.FromArgb(60, 82, 98), 1.7f))
                    g.DrawArc(smile, 43, 60, 18, 10, 28, 125);
                Polygon(g, Color.FromArgb(211, 44, 89), new PointF(55, 73), new PointF(65, 75),
                    new PointF(74, 99), new PointF(67, 97), new PointF(61, 102));
                using (Pen wrap = new Pen(Color.FromArgb(249, 73, 114), 7))
                {
                    wrap.StartCap = LineCap.Round;
                    wrap.EndCap = LineCap.Round;
                    g.DrawBezier(wrap, 33, 71, 39, 81, 59, 83, 72, 69);
                }
                Ellipse(g, Color.FromArgb(89, 109, 127), 50, 92, 4, 4);
                Ellipse(g, Color.FromArgb(89, 109, 127), 51, 102, 4, 4);
                using (GraphicsPath cap = new GraphicsPath())
                using (SolidBrush wool = new SolidBrush(Color.FromArgb(61, 109, 204)))
                {
                    cap.AddBezier(29, 43, 26, 13, 52, 11, 61, 17);
                    cap.AddBezier(61, 17, 75, 24, 78, 27, 76, 39);
                    cap.CloseFigure();
                    g.FillPath(wool, cap);
                }
                using (Pen brim = new Pen(Color.FromArgb(129, 204, 255), 8f))
                {
                    brim.StartCap = LineCap.Round;
                    brim.EndCap = LineCap.Round;
                    g.DrawLine(brim, 28, 43, 77, 35);
                }
                Ellipse(g, Color.FromArgb(209, 243, 247), 46, 7, 15, 15);
                Ellipse(g, Color.FromArgb(235, 255, 255, 255), 48, 7, 8, 7);
            });
        }

        private static void ShadeSphere(Graphics g, RectangleF shape)
        {
            using (var outline = new GraphicsPath())
            {
                outline.AddEllipse(shape);
                using (var brush = new PathGradientBrush(outline))
                {
                    brush.CenterPoint = new PointF(shape.Left + shape.Width * 0.34f,
                        shape.Top + shape.Height * 0.28f);
                    brush.InterpolationColors = new ColorBlend {
                        Colors = new[] { Color.FromArgb(131, 171, 216), Color.FromArgb(219, 240, 255),
                            Color.FromArgb(255, 253, 239) },
                        Positions = new[] { 0f, 0.48f, 1f }
                    };
                    g.FillPath(brush, outline);
                }
                Ellipse(g, Color.FromArgb(155, 255, 255, 247), shape.Left + shape.Width * 0.19f,
                    shape.Top + shape.Height * 0.14f, shape.Width * 0.22f, shape.Height * 0.12f);
            }
        }

        private static Bitmap CreateGift(Color box, Color ribbon)
        {
            return DrawBitmap(55, 49, delegate(Graphics g)
            {
                Ellipse(g, Color.FromArgb(94, 28, 44, 98), 6, 43, 44, 5);
                using (var face = new LinearGradientBrush(new Rectangle(7, 18, 42, 26),
                    ControlShade(box, 1.18f), ControlShade(box, 0.81f), 52))
                    g.FillRectangle(face, 9, 19, 31, 24);
                Polygon(g, ControlShade(box, 0.73f), new PointF(40, 19), new PointF(48, 16),
                    new PointF(48, 37), new PointF(40, 43));
                Polygon(g, ControlShade(box, 1.24f), new PointF(6, 17), new PointF(16, 10),
                    new PointF(49, 10), new PointF(41, 17));
                Fill(g, ControlShade(box, 1.08f), 6, 17, 35, 6);
                Polygon(g, ControlShade(box, 0.88f), new PointF(41, 17), new PointF(49, 10),
                    new PointF(49, 16), new PointF(41, 23));
                Fill(g, ribbon, 21, 17, 6, 26);
                Polygon(g, ControlShade(ribbon, 1.16f), new PointF(21, 17), new PointF(29, 10),
                    new PointF(35, 10), new PointF(27, 17));
                using (Pen bow = new Pen(ribbon, 2.7f))
                {
                    bow.StartCap = LineCap.Round;
                    bow.EndCap = LineCap.Round;
                    g.DrawBezier(bow, 26, 16, 6, 14, 14, -5, 26, 16);
                    g.DrawBezier(bow, 26, 16, 38, -4, 47, 13, 26, 16);
                }
            });
        }

        private static Color ControlShade(Color color, float factor)
        {
            return Color.FromArgb(Math.Min(255, (int)(color.R * factor)),
                Math.Min(255, (int)(color.G * factor)), Math.Min(255, (int)(color.B * factor)));
        }

        private static void Star(Graphics g, float x, float y, float radius, float inset, Color color)
        {
            PointF[] shape = new PointF[10];
            for (int i = 0; i < shape.Length; i++)
            {
                double angle = i * Math.PI / 5 - Math.PI / 2;
                float length = i % 2 == 0 ? radius : inset;
                shape[i] = new PointF(x + length * (float)Math.Cos(angle), y + length * (float)Math.Sin(angle));
            }
            Polygon(g, color, shape);
        }

        private static void Polygon(Graphics graphics, Color color, params PointF[] points)
        {
            using (SolidBrush brush = new SolidBrush(color))
                graphics.FillPolygon(brush, points);
        }

        private static void Ellipse(Graphics graphics, Color color, float x, float y, float width, float height)
        {
            using (SolidBrush brush = new SolidBrush(color))
                graphics.FillEllipse(brush, x, y, width, height);
        }

        private static void Fill(Graphics graphics, Color color, float x, float y, float width, float height)
        {
            using (SolidBrush brush = new SolidBrush(color))
                graphics.FillRectangle(brush, x, y, width, height);
        }

        public void Dispose()
        {
            visitors.Dispose();
            Festive.Dispose();
            if (taskbarFrostTransform != null)
                taskbarFrostTransform.Dispose();
            bankPath.Dispose();
            snowFill.Dispose();
            snowShadow.Dispose();
            flakeBrush.Dispose();
            crystal.Dispose();
            tree.Dispose();
            snowman.Dispose();
            redGift.Dispose();
            blueGift.Dispose();
        }
    }
}
