using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Frostlight
{
    internal enum WinterSurprise
    {
        Squirrel, Presents, Snowman, Snowball, Aurora, Meteor, Gust, Frost, Sled, Fireworks
    }

    internal sealed class SnowScene : IDisposable
    {
        private const float MaximumDensityArea = 3840f * 2160f;
        internal readonly FestiveScene Festive = new FestiveScene();
        private readonly HolidayVisitors visitors = new HolidayVisitors();
        private readonly WindowSquirrel squirrel = new WindowSquirrel();
        private readonly GreasedSled sled = new GreasedSled();
        private readonly EdgeFrost edgeFrost = new EdgeFrost();
        private readonly WinterSky sky = new WinterSky();
        private readonly Region snowVisibility = new Region();
        private const int MaximumSnowChunks = 220;
        private readonly Random random = new Random(Guid.NewGuid().GetHashCode());
        private readonly List<Flake> flakes = new List<Flake>();
        private readonly List<SnowChunk> snowChunks = new List<SnowChunk>();
        private readonly Dictionary<Rectangle, Snowbank> banks = new Dictionary<Rectangle, Snowbank>();
        private readonly List<Snowbank> activeBanks = new List<Snowbank>();
        private readonly List<Rectangle> emptyBanks = new List<Rectangle>();
        private readonly SolidBrush snowShadow = new SolidBrush(Color.FromArgb(105, 96, 121, 158));
        private readonly SolidBrush snowFill = new SolidBrush(Color.FromArgb(241, 244, 248, 255));
        private readonly GraphicsPath bankPath = new GraphicsPath();
        private const int FlakeOpacityLevels = 8;
        private const int LargestCrystalRadius = 13;
        private readonly Bitmap[,] flakeSprites = new Bitmap[LargestCrystalRadius + 1, FlakeOpacityLevels];
        private readonly PointF[] crystalCorners = new PointF[3];
        private readonly Bitmap tree = CreateTree();
        private Size lastSize;
        private Point lastCursor = new Point(-1, -1);
        private Rectangle taskbarWorkArea;
        private Snowbank taskbarFrost;
        private Matrix taskbarFrostTransform;
        private float frostDeposits;
        private float time;
        private float nextSurprise;
        private Dictionary<IntPtr, WindowTrack> windows = new Dictionary<IntPtr, WindowTrack>();
        private long windowSample;

        internal SnowScene() { nextSurprise = 90 + random.Next(71); }

        internal event Action AutomaticFrostRequested;

        private enum FlakeShape
        {
            Far, Mid, Near, Bokeh, Crystal
        }

        private sealed class Flake
        {
            public float X;
            public float Y;
            public float Phase;
            public float SwayFrequency;
            public float SwayAmount;
            public float Wind;
            public float Drift;
            public float Speed;
            public float Push;
            public float Lift;
            public float Radius;
            public float Rotation;
            public float Spin;
            public bool LandsOnWindows;
            public FlakeShape Shape;
            public int OpacityLevel;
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
                int cell = CellIndex(x);
                float limit = 8.5f * scale;
                Deposit(cell, 1.1f * scale, limit);
                Deposit(cell - 1, 0.38f * scale, limit);
                Deposit(cell + 1, 0.38f * scale, limit);
            }

            public bool CollectFlake(float x, float radius, float scale)
            {
                int cell = CellIndex(x);
                float limit = 8.5f * scale;
                if (heights[cell] >= limit - 0.12f * scale)
                    return false;
                float rise = (1.5f + radius * 0.21f) * scale;
                Deposit(cell, rise, limit);
                Deposit(cell - 1, rise * 0.48f, limit);
                Deposit(cell + 1, rise * 0.48f, limit);
                Deposit(cell - 2, rise * 0.16f, limit);
                Deposit(cell + 2, rise * 0.16f, limit);
                return true;
            }

            private void Deposit(int cell, float amount, float limit)
            {
                if (cell >= 0 && cell < heights.Length)
                    heights[cell] = Math.Min(limit, heights[cell] + amount);
            }

            private int CellIndex(float x)
            {
                return Math.Min(heights.Length - 1, Math.Max(0, (int)((x - Edge.Left) / cellWidth)));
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

            public void Paint(Graphics g, GraphicsPath path, Brush shadow, float inset = 0f)
            {
                if (Peak < 0.18f)
                    return;
                float baseline = Edge.Top + 0.5f + inset;
                float right = Edge.Right;
                outline[0] = new PointF(Edge.Left, baseline);
                for (int i = 0; i < heights.Length; i++)
                {
                    float previous = heights[Math.Max(0, i - 1)];
                    float next = heights[Math.Min(heights.Length - 1, i + 1)];
                    float smoothed = (previous + 6f * heights[i] + next) * 0.125f;
                    outline[i + 1] = new PointF(CellCenter(i), baseline - smoothed);
                }
                outline[heights.Length + 1] = new PointF(right, baseline);
                path.Reset();
                path.AddCurve(outline, 0.36f);
                path.CloseFigure();
                g.TranslateTransform(0, 0.9f);
                g.FillPath(shadow, path);
                g.TranslateTransform(0, -0.9f);
                using (var drift = new LinearGradientBrush(new PointF(Edge.Left, baseline - Peak),
                    new PointF(Edge.Left, baseline + 0.6f), Color.White, Color.FromArgb(204, 222, 245)))
                {
                    drift.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { Color.White, Color.FromArgb(242, 247, 253), Color.FromArgb(204, 222, 245) },
                        Positions = new[] { 0f, 0.42f, 1f }
                    };
                    g.FillPath(drift, path);
                }
            }
        }

        internal void UpdateWindows(IList<WindowLedge> ledges)
        {
            var nextWindows = new Dictionary<IntPtr, WindowTrack>();
            Rectangle ground = GetDesktopEdge(lastSize, taskbarWorkArea);
            foreach (WindowLedge ledge in ledges)
            {
                // Track the same exposed window ledges that RefreshEdges uses for accumulation.
                if (ledge.Edge.Top < 0 || (!lastSize.IsEmpty && ledge.Edge.Top >= ground.Top))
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

        internal void RequestSquirrel() { squirrel.Request(); }

        internal void RequestSurprise(WinterSurprise effect)
        {
            switch (effect)
            {
                case WinterSurprise.Squirrel: RequestSquirrel(); break;
                case WinterSurprise.Presents: Festive.RequestPresents(); break;
                case WinterSurprise.Snowman: Festive.RequestSnowman(); break;
                case WinterSurprise.Snowball: Festive.RequestSnowball(); break;
                case WinterSurprise.Fireworks: Festive.RequestFireworks(); break;
                case WinterSurprise.Aurora: sky.RequestAurora(); break;
                case WinterSurprise.Meteor: sky.RequestMeteor(); break;
                case WinterSurprise.Gust: sky.RequestGust(); break;
                case WinterSurprise.Frost: edgeFrost.Request(); break;
                case WinterSurprise.Sled: sled.Request(); break;
            }
        }

        internal void SetSnowOcclusions(IList<Rectangle> windowBounds)
        {
            snowVisibility.MakeInfinite();
            foreach (Rectangle bounds in windowBounds)
                snowVisibility.Exclude(bounds);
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
            if (options != null && options.Surprises && (nextSurprise -= delta) <= 0)
            {
                var effect = (WinterSurprise)random.Next((int)WinterSurprise.Fireworks);
                if (effect == WinterSurprise.Frost && AutomaticFrostRequested != null)
                    AutomaticFrostRequested();
                else
                    RequestSurprise(effect);
                nextSurprise = 145 + random.Next(111);
            }
            sky.Advance(delta);
            Rectangle usableArea = Rectangle.Intersect(new Rectangle(Point.Empty, size), workArea);
            if (resized || usableArea != taskbarWorkArea)
                RefreshTaskbarFrost(size, usableArea, scale);

            Rectangle desktopEdge = GetDesktopEdge(size, workArea);
            float villageScale = Math.Min(scale, Math.Max(0.42f, (desktopEdge.Width - 24f) / 600f));
            Rectangle leftVillage, rightVillage;
            PlaceVillage(desktopEdge, villageScale, out leftVillage, out rightVillage);
            RefreshEdges(size, ledges, desktopEdge);
            SetFlakeCount(size, density, resized);
            AdvanceFlakes(size, desktopEdge, usableArea.Top, cursor, delta, scale);
            AdvanceSnowChunks(size, desktopEdge, delta, scale);

            GraphicsState clip = taskbarFrost == null ? null : graphics.Save();
            try
            {
                if (clip != null)
                    graphics.SetClip(taskbarWorkArea, CombineMode.Intersect);
                if (sky.Visible)
                {
                    GraphicsState skyClip = graphics.Save();
                    graphics.IntersectClip(snowVisibility);
                    sky.Render(graphics, usableArea, scale);
                    graphics.Restore(skyClip);
                }
                if (decorations || (options != null && options.Characters))
                {
                    DrawVillageBase(graphics, leftVillage, villageScale);
                    DrawVillageBase(graphics, rightVillage, villageScale);
                }
                DrawBanks(graphics, delta, scale, usableArea.Top);
                if (options != null)
                {
                    Snowbank plowBank = taskbarFrost;
                    if (plowBank == null)
                        banks.TryGetValue(desktopEdge, out plowBank);
                    Action<float, float> clearSnow = plowBank == null ? null : (Action<float, float>)plowBank.ClearRange;
                    Festive.Render(graphics, size, desktopEdge, usableArea, cursor, delta, scale, decorations,
                        options.Lights, options.Pet, options.Surprises, options.AutoPlow,
                        plowBank == null ? 0f : plowBank.Peak, clearSnow, localTime, options.WarmLights, ledges,
                        leftVillage, villageScale, options.LightLeft, options.LightRight);
                    if (options.Characters)
                        visitors.Render(graphics, desktopEdge, cursor, villageScale, delta,
                            leftVillage.Left + leftVillage.Width * 0.77f,
                            rightVillage.Left + rightVillage.Width * 0.26f);
                }
                squirrel.Render(graphics, desktopEdge, ledges, delta, scale,
                    (surface, x, direction, landed) => KickWindowSnow(surface, x, direction, landed, scale));
                sled.Render(graphics, usableArea, desktopEdge, ledges, delta, scale, ClearSurfaceSnow);
                if (decorations)
                    DrawVillage(graphics, leftVillage, rightVillage, villageScale,
                        options == null ? 0f : Festive.TreeBend);
                if (options != null && options.BehindWindows)
                {
                    GraphicsState snowClip = graphics.Save();
                    graphics.IntersectClip(snowVisibility);
                    DrawFlakes(graphics, scale);
                    graphics.Restore(snowClip);
                }
                else
                    DrawFlakes(graphics, scale);
                DrawSnowChunks(graphics);
                edgeFrost.Render(graphics, usableArea, cursor, delta, scale);
                if (taskbarFrost != null)
                    DrawTaskbarFrost(graphics, delta, scale, density);
            }
            finally
            {
                if (clip != null)
                    graphics.Restore(clip);
            }
        }

        private void KickWindowSnow(Rectangle surface, float x, float direction, bool landed, float scale)
        {
            Snowbank bank;
            bool snowy = banks.TryGetValue(surface, out bank) && bank.Peak > 0.55f;
            if (!landed && !snowy) return;
            if (snowy) bank.ClearRange(x - surface.Left - 5 * scale, x - surface.Left + 5 * scale);
            int count = landed ? 7 : 2;
            for (int i = 0; i < count && snowChunks.Count < MaximumSnowChunks; i++)
            {
                snowChunks.Add(new SnowChunk {
                    X = x + (Next() - 0.5f) * 15f * scale,
                    Y = surface.Top - 1.5f * scale,
                    VelocityX = (Next() * 96f - 48f - direction * 36f) * scale,
                    VelocityY = -(34f + Next() * (landed ? 123f : 58f)) * scale,
                    Radius = (0.65f + Next() * 1.5f) * scale,
                    SourceTop = surface.Top
                });
            }
        }

        private void ClearSurfaceSnow(Rectangle surface, float start, float end)
        {
            Snowbank bank;
            if (banks.TryGetValue(surface, out bank))
                bank.ClearRange(start - surface.Left, end - surface.Left);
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
            taskbarFrost.Paint(graphics, bankPath, snowShadow);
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
                if (ledge.Top >= 0 && ledge.Top < desktopEdge.Top && right - left >= 16)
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
            // Size, depth and motion profiles from Griswold's SnowSystem (MIT).
            float depth = Next();
            flake.LandsOnWindows = false;
            if (depth < 0.40f)
            {
                flake.Shape = FlakeShape.Far;
                flake.Radius = 1.3f * RandomBetween(0.8f, 1.5f);
                flake.Wind = 0.55f;
                flake.Speed = RandomBetween(26f, 44f);
            }
            else if (depth < 0.74f)
            {
                flake.Shape = FlakeShape.Mid;
                flake.Radius = 1.2f * RandomBetween(1.3f, 2.3f);
                flake.Wind = 0.8f;
                flake.Speed = RandomBetween(46f, 72f);
                flake.LandsOnWindows = Next() < 0.5f;
            }
            else if (depth < 0.975f)
            {
                float radius = RandomBetween(2f, 3.6f);
                if (radius > 2.9f && Next() < 0.42f)
                {
                    flake.Shape = FlakeShape.Crystal;
                    flake.Radius = RandomBetween(4.5f, 7.5f);
                    flake.Speed = RandomBetween(52f, 78f);
                }
                else
                {
                    flake.Shape = FlakeShape.Near;
                    flake.Radius = radius * 1.2f;
                    flake.Speed = RandomBetween(74f, 118f);
                }
                flake.Wind = 1f;
                flake.LandsOnWindows = true;
            }
            else
            {
                flake.Shape = FlakeShape.Bokeh;
                flake.Radius = RandomBetween(7f, 13f);
                flake.Wind = 1.35f;
                flake.Speed = RandomBetween(150f, 210f);
            }
            flake.X = RandomBetween(-60f, size.Width + 60f);
            flake.Y = fillScreen ? RandomBetween(-40f, size.Height) : RandomBetween(-90f, -8f);
            flake.Phase = RandomBetween(0f, 6.283f);
            flake.SwayFrequency = RandomBetween(0.5f, 1.6f);
            flake.SwayAmount = RandomBetween(6f, 22f) * (flake.Shape == FlakeShape.Far ? 0.6f : 1f);
            flake.Push = 0;
            flake.Lift = 0;
            flake.Drift = 0;
            flake.Rotation = RandomBetween(0f, 6.283f);
            flake.Spin = RandomBetween(-1.1f, 1.1f);
            flake.OpacityLevel = Math.Min(FlakeOpacityLevels - 1, (int)(Next() * FlakeOpacityLevels));
        }

        private void AdvanceFlakes(Size size, Rectangle desktopEdge, int workTop, Point cursor, float delta, float scale)
        {
            float wind = 10f + 12f * (float)Math.Sin(time * 0.42f) + sky.Wind;
            bool sweep = cursor.X >= 0 && cursor.Y >= 0 && lastCursor.X >= 0 && lastCursor.Y >= 0
                && Math.Abs(cursor.X - lastCursor.X) + Math.Abs(cursor.Y - lastCursor.Y) > 3;
            float reach = 37f * scale;
            float velocityEase = Math.Min(delta * 2.6f, 1f);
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
                float sway = (float)Math.Sin(flake.Phase + time * flake.SwayFrequency) * flake.SwayAmount;
                flake.Drift += (wind * flake.Wind + sway - flake.Drift) * velocityEase;
                flake.X += (flake.Drift + flake.Push) * delta * scale;
                flake.Y += (flake.Speed - flake.Lift) * delta * scale;
                flake.Push *= Math.Max(0, 1f - 4f * delta);
                flake.Lift *= Math.Max(0, 1f - 4.7f * delta);
                flake.Rotation += flake.Spin * delta;

                float hitX;
                Snowbank hit = FindLanding(oldX, oldY, flake.X, flake.Y, desktopEdge,
                    flake.LandsOnWindows, 0, out hitX);

                if (hit != null && hit.Edge == desktopEdge)
                {
                    hit.Collect(hitX, scale);
                    Reset(flake, size, false);
                }
                // A window flush with the work-area ceiling collects snow as it enters view.
                // Let these flakes continue so a maximized window still has snowfall in front.
                else if (hit != null && hit.CollectFlake(hitX, flake.Radius, scale) && hit.Edge.Top > workTop + 2)
                    Reset(flake, size, false);
                else if (flake.Y > size.Height + flake.Radius * scale + 4f)
                    Reset(flake, size, false);
                else if (flake.X > size.Width + 70f)
                    flake.X -= size.Width + 130f;
                else if (flake.X < -70f)
                    flake.X += size.Width + 130f;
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
                Snowbank hit = FindLanding(oldX, oldY, chunk.X, chunk.Y, desktopEdge, true,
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
            Rectangle desktopEdge, bool collectOnWindows, int minimumY, out float hitX)
        {
            hitX = 0;
            if (y <= oldY)
                return null;
            Snowbank hit = null;
            foreach (Snowbank bank in activeBanks)
            {
                if (bank.Edge.Top < minimumY || (!collectOnWindows && bank.Edge != desktopEdge))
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

        private void DrawBanks(Graphics graphics, float delta, float scale, int workTop)
        {
            emptyBanks.Clear();
            foreach (KeyValuePair<Rectangle, Snowbank> pair in banks)
            {
                Snowbank bank = pair.Value;
                bank.Melt(delta, scale);
                float inset = pair.Key.Top <= workTop + 2
                    ? Math.Max(0f, workTop - pair.Key.Top + Math.Min(bank.Peak, 5f * scale)) : 0f;
                bank.Paint(graphics, bankPath, snowShadow, inset);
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
            Festive.Props.DrawPresent(g, start + 60 * scale, baseline - 14 * scale, 0.85f * scale, 0.09f, 1, 1);
            Festive.Props.DrawPresent(g, start + 40 * scale, baseline - 11 * scale, 0.96f * scale, -0.09f, 0, 1);
            Festive.Props.DrawSnowman(g, end, baseline, 0.79f * scale);
            Festive.Props.DrawPresent(g, end - 43 * scale, baseline - 12 * scale, 0.88f * scale, 0.06f, 2, 1);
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
            GraphicsState background = g.Save();
            g.IntersectClip(snowVisibility);
            foreach (Flake flake in flakes)
            {
                if (flake.Shape == FlakeShape.Far)
                    DrawFlake(g, flake, scale);
            }
            g.Restore(background);
            foreach (Flake flake in flakes)
            {
                if (flake.Shape != FlakeShape.Far)
                    DrawFlake(g, flake, scale);
            }
        }

        private void DrawFlake(Graphics g, Flake flake, float scale)
        {
            float radius = flake.Radius * scale;
            if (flake.Y < -radius)
                return;
            bool crystal = flake.Shape == FlakeShape.Crystal;
            int spriteIndex = crystal
                ? Math.Min(LargestCrystalRadius, Math.Max(4, (int)(radius + 0.5f)))
                : (int)flake.Shape;
            Bitmap sprite = flakeSprites[spriteIndex, flake.OpacityLevel];
            if (sprite == null)
            {
                sprite = CreateFlakeSprite(flake.Shape, flake.OpacityLevel, spriteIndex);
                flakeSprites[spriteIndex, flake.OpacityLevel] = sprite;
            }

            if (!crystal)
            {
                g.DrawImage(sprite, flake.X - radius, flake.Y - radius, radius * 2f, radius * 2f);
                return;
            }
            float x = radius * (float)Math.Cos(flake.Rotation);
            float y = radius * (float)Math.Sin(flake.Rotation);
            crystalCorners[0] = new PointF(flake.X - x + y, flake.Y - y - x);
            crystalCorners[1] = new PointF(flake.X + x + y, flake.Y + y - x);
            crystalCorners[2] = new PointF(flake.X - x - y, flake.Y - y + x);
            g.DrawImage(sprite, crystalCorners);
        }

        private float Next()
        {
            return (float)random.NextDouble();
        }

        private float RandomBetween(float min, float max)
        {
            return min + (max - min) * Next();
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

        private static Bitmap CreateFlakeSprite(FlakeShape shape, int opacityLevel, int radius)
        {
            float core, minOpacity, maxOpacity;
            switch (shape)
            {
                case FlakeShape.Far: core = 0.15f; minOpacity = 0.45f; maxOpacity = 0.65f; break;
                case FlakeShape.Mid: core = 0.28f; minOpacity = 0.65f; maxOpacity = 0.85f; break;
                case FlakeShape.Near: core = 0.42f; minOpacity = 0.82f; maxOpacity = 0.97f; break;
                case FlakeShape.Bokeh: core = 0.05f; minOpacity = 0.16f; maxOpacity = 0.30f; break;
                default: core = 0.86f; minOpacity = 0.70f; maxOpacity = 0.92f; break;
            }

            // Bake Griswold's smoothstep and crystal distance shader into a small alpha sprite.
            // Radius selects the crystal's antialiasing width in output pixels.
            float opacity = minOpacity + (maxOpacity - minOpacity) * (opacityLevel + 0.5f) / FlakeOpacityLevels;
            const int side = 32;
            Bitmap image = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            BitmapData data = image.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.WriteOnly,
                PixelFormat.Format32bppPArgb);
            try
            {
                byte[] row = new byte[side * 4];
                for (int y = 0; y < side; y++)
                {
                    float localY = (y + 0.5f) * (2f / side) - 1f;
                    for (int x = 0; x < side; x++)
                    {
                        float localX = (x + 0.5f) * (2f / side) - 1f;
                        float distance = (float)Math.Sqrt(localX * localX + localY * localY);
                        float edge = ClampUnit((1f - distance) / (1f - core));
                        float alpha = opacity * edge * edge * (3f - 2f * edge);
                        if (shape == FlakeShape.Crystal && edge > 0f)
                        {
                            float sdf = CrystalDistance(localX, localY, distance);
                            alpha *= ClampUnit((0.055f + 1f / radius - sdf) * radius * 0.75f);
                        }
                        int channel = x * 4;
                        row[channel] = (byte)(255f * alpha + 0.5f);
                        row[channel + 1] = (byte)((shape == FlakeShape.Far ? 244.8f : 255f) * alpha + 0.5f);
                        row[channel + 2] = (byte)((shape == FlakeShape.Far ? 237.15f : 255f) * alpha + 0.5f);
                        row[channel + 3] = row[channel];
                    }
                    Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
                }
            }
            finally
            {
                image.UnlockBits(data);
            }
            return image;
        }

        private static float CrystalDistance(float x, float y, float radius)
        {
            const double sector = Math.PI / 3.0;
            double angle = Math.Abs((Math.Abs(Math.Atan2(y, x)) + sector * 0.5) % sector - sector * 0.5);
            float armX = radius * (float)Math.Cos(angle);
            float armY = radius * (float)Math.Sin(angle);
            float stem = DistanceToSegmentSquared(armX, armY, 0f, 0.92f, 0f);
            float insideFork = DistanceToSegmentSquared(armX, armY, 0.42f, 0.20f, 0.20f);
            float outsideFork = DistanceToSegmentSquared(armX, armY, 0.66f, 0.14f, 0.14f);
            return (float)Math.Sqrt(Math.Min(stem, Math.Min(insideFork, outsideFork)));
        }

        private static float DistanceToSegmentSquared(float x, float y, float fromX, float dx, float dy)
        {
            x -= fromX;
            float t = ClampUnit((x * dx + y * dy) / (dx * dx + dy * dy));
            x -= dx * t;
            y -= dy * t;
            return x * x + y * y;
        }

        private static float ClampUnit(float value)
        {
            return Math.Max(0f, Math.Min(1f, value));
        }

        private static Bitmap CreateTree()
        {
            return DrawBitmap(112, 149, delegate(Graphics g)
            {
                Ellipse(g, Color.FromArgb(78, 49, 61, 91), 7, 139, 98, 8);
                Fill(g, Color.FromArgb(99, 67, 64), 48, 116, 16, 24);
                Fill(g, Color.FromArgb(167, 104, 79), 48, 118, 7, 19);
                PaintBough(g, 56, 63, 49, 65, Color.FromArgb(37, 102, 79));
                PaintBough(g, 56, 48, 40, 62, Color.FromArgb(43, 115, 85));
                PaintBough(g, 56, 31, 31, 58, Color.FromArgb(56, 132, 92));
                PaintBough(g, 56, 19, 21, 48, Color.FromArgb(72, 146, 104));
                PaintOrnament(g, 31, 82, Color.FromArgb(220, 92, 107));
                PaintOrnament(g, 62, 76, Color.FromArgb(246, 199, 127));
                PaintOrnament(g, 44, 50, Color.FromArgb(252, 221, 160));
                PaintOrnament(g, 71, 54, Color.FromArgb(181, 217, 217));
                PaintOrnament(g, 40, 111, Color.FromArgb(246, 199, 127));
                PaintOrnament(g, 77, 119, Color.FromArgb(222, 101, 115));
                PaintOrnament(g, 60, 101, Color.FromArgb(181, 217, 217));
                Ellipse(g, Color.FromArgb(70, 255, 198, 113), 40, 0, 32, 32);
                Star(g, 56, 15, 13.5f, 5.8f, Color.FromArgb(247, 200, 121));
                Star(g, 55, 13, 7.5f, 3.2f, Color.FromArgb(255, 239, 202));
            });
        }

        private static void PaintBough(Graphics g, int x, int top, int spread, int height, Color green)
        {
            int bottom = top + height;
            using (GraphicsPath path = new GraphicsPath())
            using (var branch = new LinearGradientBrush(new RectangleF(x - spread, top, spread * 2, height),
                ControlShade(green, 1.16f), Color.FromArgb(25, 66, 57), 47))
            using (var rim = new Pen(Color.FromArgb(132, 20, 75, 66), 1.2f))
            {
                path.AddBezier(x, top, x - 10, bottom - 22, x - spread + 9, bottom - 8, x - spread, bottom - 7);
                path.AddBezier(x - spread, bottom - 7, x - spread + 8, bottom + 4, x + spread - 5, bottom + 2, x + spread, bottom - 7);
                path.AddBezier(x + spread, bottom - 7, x + spread - 9, bottom - 12, x + 14, bottom - 31, x, top);
                path.CloseFigure();
                g.FillPath(branch, path);
                g.DrawPath(rim, path);
            }
            using (Pen garland = new Pen(Color.FromArgb(218, 252, 215, 157), 2.2f))
            {
                garland.StartCap = LineCap.Round;
                garland.EndCap = LineCap.Round;
                g.DrawBezier(garland, x - spread * 0.76f, bottom - 8, x - 5, bottom + 1,
                    x + spread * 0.4f, bottom - 9, x + spread * 0.54f, bottom - 18);
            }
            using (var highlight = new Pen(Color.FromArgb(113, 160, 207, 173), 1.45f))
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
            squirrel.Dispose();
            sled.Dispose();
            edgeFrost.Dispose();
            sky.Dispose();
            snowVisibility.Dispose();
            Festive.Dispose();
            if (taskbarFrostTransform != null)
                taskbarFrostTransform.Dispose();
            bankPath.Dispose();
            snowFill.Dispose();
            snowShadow.Dispose();
            foreach (Bitmap sprite in flakeSprites)
                if (sprite != null)
                    sprite.Dispose();
            tree.Dispose();
        }
    }
}
