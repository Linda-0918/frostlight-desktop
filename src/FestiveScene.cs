using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace Frostlight
{
    internal sealed class FestiveScene : IDisposable
    {
        private enum TaskbarSide { Bottom, Top, Left, Right }
        private enum PenguinRoute { Ground, Hop, Ledge, Fall, Home }

        private struct Powder
        {
            internal float X;
            internal float Y;
            internal float Dx;
            internal float Dy;
            internal float Life;
        }

        private struct Footprint
        {
            internal float X;
            internal float Y;
            internal float Life;
        }

        private struct Present
        {
            internal float X, Y, Dx, Dy, Rotation, Spin, Scale, Delay, Life;
            internal int Style;
            internal bool Resting;
        }

        private struct SleighSpark
        {
            internal float X, Y, Dx, Dy, Life, Duration, Size;
            internal Color Tint;
        }

        private static readonly Color[] Lights = {
            Color.FromArgb(255, 210, 96), Color.FromArgb(76, 239, 169),
            Color.FromArgb(255, 99, 139), Color.FromArgb(132, 179, 255),
            Color.FromArgb(255, 231, 168)
        };

        private static readonly Color Ink = Color.FromArgb(24, 43, 78);
        private static readonly Color Ice = Color.FromArgb(209, 235, 255);
        private static readonly Color Cream = Color.FromArgb(255, 242, 213);
        private static readonly Color Gold = Color.FromArgb(255, 200, 83);
        private static readonly Color DeepGold = Color.FromArgb(188, 91, 32);
        private static readonly Color Ribbon = Color.FromArgb(222, 48, 87);
        private static readonly Color BerryShadow = Color.FromArgb(146, 40, 77);
        private static readonly Color Juniper = Color.FromArgb(30, 173, 122);
        private static readonly Color Forest = Color.FromArgb(20, 91, 79);
        private static readonly Color Cornflower = Color.FromArgb(125, 180, 248);
        private readonly SolidBrush brush = new SolidBrush(Color.White);
        private readonly Pen pen = new Pen(Color.White);
        private readonly GraphicsPath path = new GraphicsPath();
        private readonly Font countdownFont = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font captionFont = new Font("Microsoft YaHei UI", 11, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly LightString lightString = new LightString();
        private readonly StringFormat centered = new StringFormat { Alignment = StringAlignment.Center };
        private readonly bool chinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        private readonly Random random = new Random();
        private readonly List<Powder> treePowder = new List<Powder>(48);
        private readonly List<Powder> plowPowder = new List<Powder>(64);
        private readonly List<Present> gifts = new List<Present>(16);
        private readonly List<SleighSpark> sleighDust = new List<SleighSpark>(165);
        internal readonly GriswoldProps Props = new GriswoldProps();
        private readonly GriswoldSnowSurprises snowSurprises = new GriswoldSnowSurprises();
        private readonly List<Footprint> footprints = new List<Footprint>(16);

        private float elapsed;
        private Point lastPointer = new Point(-1, -1);
        private float treeSway;
        private float treeVelocity;
        private float treeBurstCooldown;
        private bool plowRequested;
        private bool plowing;
        private TaskbarSide plowSide;
        private float plowPosition;
        private float plowCooldown;
        private float plowSprayDelay;
        private float penguinX = float.NaN;
        private float penguinY;
        private float penguinDirection = 1;
        private float penguinCycle;
        private PenguinRoute penguinRoute;
        private Rectangle penguinLedge;
        private PointF penguinLaunch;
        private float penguinTripTime;
        private float hopDuration;
        private float fallSpeed;
        private float nextLedgeVisit = 4.5f;
        private float stepDistance;
        private bool santaRequested;
        private bool presentsRequested;
        private bool sleighFlying;
        private float sleighPosition;
        private float sleighStart;
        private float sleighTravel;
        private float sleighBaseY;
        private float sleighAmplitude;
        private float sleighSpeed;
        private float sleighScale;
        private float sleighAge;
        private int sleighDirection;
        private float nextSanta = 12f;
        private bool welcomeSleigh = true;
        private float countdownPreview = -1;
        private float fireworksAge = -1;
        private int lastNewYear;

        internal float TreeBend { get { return treeSway; } }

        internal void RequestPlow() { plowRequested = true; }
        internal void RequestSanta() { santaRequested = true; }
        internal void RequestPresents() { presentsRequested = true; }
        internal void RequestSnowman() { snowSurprises.RequestSnowman(); }
        internal void RequestSnowball() { snowSurprises.RequestSnowball(); }
        internal void RequestCountdown() { countdownPreview = 10f; }
        internal void RequestFireworks() { fireworksAge = 0; }

        internal void Render(Graphics g, Size size, Rectangle desktopEdge, Rectangle workArea,
            Point cursor, float delta, float scale, bool decorations, bool lights, bool pet,
            bool surprises, bool autoPlow, float bankPeak, Action<float, float> clearSnow, DateTime now,
            bool warmLights = false, IList<Rectangle> ledges = null,
            Rectangle? villageEdge = null, float villageScale = 0, bool lightLeft = false, bool lightRight = false)
        {
            if (size.Width < 2 || size.Height < 2)
                return;
            Rectangle usable = Rectangle.Intersect(new Rectangle(Point.Empty, size), workArea);
            if (usable.IsEmpty || usable.Width == 0 || usable.Height == 0)
                usable = new Rectangle(Point.Empty, size);

            elapsed = (elapsed + delta) % 2400f;
            float motionX = 0;
            float motionY = 0;
            if (usable.Contains(cursor) && usable.Contains(lastPointer))
            {
                motionX = Clamp(cursor.X - lastPointer.X, -45, 45);
                motionY = Clamp(cursor.Y - lastPointer.Y, -45, 45);
            }
            lastPointer = cursor;

            Rectangle treeEdge = villageEdge ?? desktopEdge;
            float figureScale = villageScale > 0 ? villageScale : scale;
            lightString.Render(g, size, usable, cursor, motionX, motionY, scale, elapsed, delta, lights, warmLights,
                lightLeft, lightRight);
            UpdateTree(g, treeEdge, cursor, motionX, motionY, figureScale, delta, decorations && lights);
            UpdatePlow(g, size, usable, desktopEdge, scale, delta, autoPlow, bankPeak, clearSnow);
            if (pet)
                UpdatePenguin(g, desktopEdge, usable, villageEdge, ledges, cursor, figureScale, delta);
            else
            {
                footprints.Clear();
                penguinRoute = PenguinRoute.Ground;
            }
            UpdateSleigh(g, usable, scale, delta, surprises, now);
            UpdatePresents(g, usable, desktopEdge, ledges, scale, delta);
            snowSurprises.Render(g, usable, desktopEdge, scale, delta, Props);
            UpdateNewYear(g, usable, scale, delta, surprises, now);
        }

        private void UpdateTree(Graphics g, Rectangle edge, Point cursor, float dx, float dy,
            float scale, float delta, bool enabled)
        {
            if (!enabled || edge.Width < 180 || edge.Top < 100)
            {
                treeSway = treeVelocity = 0;
                treePowder.Clear();
                return;
            }

            float treeX = edge.Left + 61 * scale;
            float branchY = edge.Top - 75 * scale;
            treeBurstCooldown -= delta;
            if (Math.Abs(cursor.X - treeX) < 52 * scale && cursor.Y > branchY - 55 * scale &&
                cursor.Y < edge.Top - 2 * scale && (Math.Abs(dx) + Math.Abs(dy)) > 4)
            {
                treeVelocity += Clamp(dx * 3.3f + Math.Sign(cursor.X - treeX) * Math.Abs(dy), -74, 74);
                if (treeBurstCooldown <= 0)
                {
                    treeBurstCooldown = 0.26f;
                    AddPowder(treePowder, 48, treeX + Math.Sign(cursor.X - treeX) * 23 * scale,
                        Math.Max(branchY - 35 * scale, cursor.Y), Math.Sign(cursor.X - treeX) * 22 * scale, scale, 10);
                }
            }
            Spring(ref treeSway, ref treeVelocity, 58, 7.4f, 10, delta);
            DrawPowder(g, treePowder, scale, delta);
        }

        private void UpdatePlow(Graphics g, Size size, Rectangle work, Rectangle desktopEdge,
            float scale, float delta, bool autoPlow, float bankPeak, Action<float, float> clear)
        {
            plowCooldown -= delta;
            TaskbarSide side = FindTaskbar(size, work);
            float length = side == TaskbarSide.Left || side == TaskbarSide.Right ? work.Height : work.Width;
            if (plowing && side != plowSide)
            {
                plowing = false;
                plowPowder.Clear();
            }
            if (!plowing && length >= 60 && (plowRequested || (autoPlow && plowCooldown <= 0 && bankPeak >= 7f * scale)))
            {
                plowing = true;
                plowSide = side;
                plowPosition = -59 * scale;
                plowSprayDelay = 0;
            }
            plowRequested = false;
            if (!plowing)
                return;

            float oldFront = plowPosition + 51 * scale;
            plowPosition += Math.Min(375 * scale, Math.Max(130 * scale, length / 10f)) * delta;
            float front = plowPosition + 51 * scale;
            if (front >= 0 && oldFront < length)
            {
                float a = Clamp(oldFront - 15 * scale, 0, length);
                float b = Clamp(front + 3 * scale, 0, length);
                if (clear != null && b > a)
                    clear(a, b);

                plowSprayDelay -= delta;
                if (bankPeak > 0.35f && plowSprayDelay <= 0)
                {
                    plowSprayDelay = 0.11f;
                    AddPowder(plowPowder, 64, front, -6 * scale, 28 * scale, scale, 3);
                }
            }

            GraphicsState state = g.Save();
            try
            {
                g.SetClip(work, CombineMode.Intersect);
                using (Matrix direction = PlowTransform(side, work, desktopEdge))
                    g.MultiplyTransform(direction);
                DrawPowder(g, plowPowder, scale, delta);
                g.TranslateTransform(plowPosition, -1);
                g.ScaleTransform(scale, scale);
                DrawPlow(g);
            }
            finally
            {
                g.Restore(state);
            }

            if (plowPosition > length + 10 * scale)
            {
                plowing = false;
                plowCooldown = 35;
                plowPowder.Clear();
            }
        }

        private static TaskbarSide FindTaskbar(Size size, Rectangle work)
        {
            int right = size.Width - work.Right;
            int largest = Math.Max(work.Top, Math.Max(work.Left, right));
            if (largest <= size.Height - work.Bottom)
                return TaskbarSide.Bottom;
            if (largest == work.Top)
                return TaskbarSide.Top;
            return largest == work.Left ? TaskbarSide.Left : TaskbarSide.Right;
        }

        private static Matrix PlowTransform(TaskbarSide side, Rectangle work, Rectangle desktopEdge)
        {
            if (side == TaskbarSide.Top)
                return new Matrix(1, 0, 0, -1, work.Left, work.Top + 1);
            if (side == TaskbarSide.Left)
                return new Matrix(0, 1, -1, 0, work.Left + 1, work.Top);
            if (side == TaskbarSide.Right)
                return new Matrix(0, 1, 1, 0, work.Right - 1, work.Top);
            return new Matrix(1, 0, 0, 1, work.Left, desktopEdge.Top);
        }

        private void DrawPlow(Graphics g)
        {
            Ellipse(g, Color.FromArgb(100, Ink), 2, -5, 48, 8);
            Rounded(g, Forest, 0, -21, 43, 16, 6);
            Rounded(g, Juniper, 2, -25, 40, 14, 6);
            Rounded(g, Ink, 9, -36, 23, 21, 5);
            Rounded(g, Cornflower, 12, -33, 15, 10, 3);
            Line(g, Ice, 1.3f, 16, -25, 23, -32);
            Rounded(g, Gold, 14, -39, 13, 4, 2);
            Ellipse(g, Color.FromArgb(92, Gold), 7, -44, 26, 13);
            for (int wheel = 0; wheel < 3; wheel++)
            {
                float x = 3 + 11 * wheel;
                Ellipse(g, Ink, x, -12, 10, 10);
                Ellipse(g, Cornflower, x + 2.5f, -9.5f, 5, 5);
            }
            Rounded(g, Cream, 34, -22, 7, 4, 1.4f);
            Polygon(g, DeepGold, new PointF(40, -18), new PointF(51, -20),
                new PointF(48, -4), new PointF(40, -7));
            Polygon(g, Gold, new PointF(43, -17), new PointF(52, -20), new PointF(50, -7),
                new PointF(43, -9));
            Line(g, Ice, 1.4f, 43, -8, 50, -6);
        }

        private void UpdatePenguin(Graphics g, Rectangle edge, Rectangle work, Rectangle? villageEdge,
            IList<Rectangle> ledges, Point cursor, float scale, float delta)
        {
            if (edge.Width < 220 * scale || edge.Top < 90 * scale)
                return;

            float first = edge.Left + 101 * scale;
            float last = edge.Right - 83 * scale;
            float ground = edge.Top - 1;
            bool staged = villageEdge.HasValue && villageEdge.Value.Width >= 180 * scale;
            if (staged)
            {
                Rectangle stage = villageEdge.Value;
                bool compact = stage.Width < 340 * scale;
                float home = stage.Left + stage.Width * (compact ? 0.51f : 0.266f);
                float roam = (compact ? 13f : 4.5f) * scale;
                first = home - roam;
                last = home + roam;
                ground = stage.Top - 1;
            }
            if (float.IsNaN(penguinX))
            {
                penguinX = first;
                penguinY = ground;
            }
            if (penguinRoute == PenguinRoute.Hop || penguinRoute == PenguinRoute.Ledge)
            {
                Rectangle updated = FindMovingLedge(ledges, penguinLedge, work, ground, scale);
                if (updated.IsEmpty)
                    BeginPenguinFall();
                else if (updated != penguinLedge)
                {
                    if (penguinRoute == PenguinRoute.Ledge)
                        penguinX += updated.Left - penguinLedge.Left;
                    penguinLedge = updated;
                    footprints.Clear();
                }
            }

            float oldX = penguinX;
            bool walking = false;
            bool resting = false;
            penguinTripTime += delta;
            if (penguinRoute == PenguinRoute.Hop)
            {
                float t = Clamp(penguinTripTime / hopDuration, 0, 1);
                float ease = t * t * (3 - 2 * t);
                float landingX = Clamp(penguinLaunch.X, penguinLedge.Left + 21 * scale, penguinLedge.Right - 21 * scale);
                penguinX = penguinLaunch.X + (landingX - penguinLaunch.X) * ease;
                penguinY = penguinLaunch.Y + (penguinLedge.Top - 1 - penguinLaunch.Y) * ease
                    - 18f * scale * (float)Math.Sin(Math.PI * t);
                if (t >= 1)
                {
                    penguinRoute = PenguinRoute.Ledge;
                    penguinDirection = landingX - penguinLedge.Left < penguinLedge.Right - landingX ? 1 : -1;
                    penguinTripTime = 0;
                }
            }
            else if (penguinRoute == PenguinRoute.Fall)
            {
                fallSpeed += 680 * scale * delta;
                penguinY += fallSpeed * delta;
                penguinX = Clamp(penguinX + penguinDirection * 16f * scale * delta,
                    edge.Left + 25 * scale, edge.Right - 25 * scale);
                if (penguinY >= ground)
                {
                    penguinY = ground;
                    if (staged && (penguinX < first || penguinX > last))
                        penguinRoute = PenguinRoute.Home;
                    else
                        RestPenguin();
                }
            }
            else if (penguinRoute == PenguinRoute.Ledge)
            {
                penguinY = penguinLedge.Top - 1;
                first = Math.Max(work.Left + 21 * scale, penguinLedge.Left + 21 * scale);
                last = Math.Min(work.Right - 21 * scale, penguinLedge.Right - 21 * scale);
                if (penguinTripTime < 6f)
                    walking = WalkPenguin(cursor, first, last, scale, delta, false);
                else
                {
                    penguinDirection = penguinX - first <= last - penguinX ? -1 : 1;
                    penguinX += penguinDirection * 65 * scale * delta;
                    walking = true;
                    if (penguinX <= first || penguinX >= last || penguinTripTime > 10)
                    {
                        BeginPenguinFall();
                        walking = false;
                    }
                }
            }
            else
            {
                penguinY = ground;
                if (staged && (penguinX < first || penguinX > last))
                {
                    penguinRoute = PenguinRoute.Home;
                    float destination = (first + last) * 0.5f;
                    float distance = destination - penguinX;
                    penguinDirection = Math.Sign(distance);
                    penguinX += penguinDirection * Math.Min(Math.Abs(distance), 106 * scale * delta);
                    walking = true;
                    if (penguinX >= first && penguinX <= last)
                        RestPenguin();
                }
                else
                {
                    if (penguinRoute == PenguinRoute.Home)
                        RestPenguin();
                    penguinCycle = (penguinCycle + delta) % 11f;
                    bool pointerNear = PointerNearPenguin(cursor, scale);
                    resting = !pointerNear && penguinCycle >= 7.5f;
                    walking = WalkPenguin(cursor, first, last, scale, delta, resting, staged ? 17 : 38);
                    nextLedgeVisit -= delta;
                    if (!resting && !pointerNear && nextLedgeVisit <= 0)
                    {
                        nextLedgeVisit = 4.5f;
                        Rectangle target = ChoosePenguinLedge(ledges, work, ground, scale);
                        if (!target.IsEmpty)
                        {
                            penguinLedge = target;
                            penguinLaunch = new PointF(penguinX, ground);
                            penguinRoute = PenguinRoute.Hop;
                            penguinTripTime = 0;
                            hopDuration = Math.Min(2.15f, 0.72f + (ground - target.Top) / (660 * scale));
                            footprints.Clear();
                            walking = false;
                        }
                    }
                }
            }

            if (walking)
            {
                stepDistance += Math.Abs(penguinX - oldX);
                if (stepDistance >= 13 * scale)
                {
                    stepDistance = 0;
                    if (footprints.Count == 16)
                        footprints.RemoveAt(0);
                    footprints.Add(new Footprint { X = oldX, Y = penguinY - 1.2f * scale, Life = 3.1f });
                }
            }
            for (int i = footprints.Count - 1; i >= 0; i--)
            {
                Footprint footprint = footprints[i];
                footprint.Life -= delta;
                if (footprint.Life <= 0)
                {
                    footprints.RemoveAt(i);
                    continue;
                }
                footprints[i] = footprint;
                Ellipse(g, Color.FromArgb((int)(23 * footprint.Life), 158, 189, 208),
                    footprint.X - 2.5f * scale, footprint.Y, 5 * scale, 1.8f * scale);
            }

            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(penguinX, penguinY);
                float spriteScale = scale * 1.22f;
                g.ScaleTransform(penguinDirection * spriteScale, spriteScale);
                DrawPenguin(g, walking, resting,
                    penguinRoute != PenguinRoute.Hop && penguinRoute != PenguinRoute.Fall);
            }
            finally
            {
                g.Restore(state);
            }
        }

        private bool WalkPenguin(Point cursor, float first, float last, float scale, float delta, bool resting,
            float pace = 38)
        {
            penguinX = Clamp(penguinX, first, last);
            float velocity = 0;
            if (PointerNearPenguin(cursor, scale))
            {
                float distance = cursor.X - penguinX;
                if (Math.Abs(distance) > 10 * scale)
                    penguinDirection = Math.Sign(distance);
                if (Math.Abs(distance) > 31 * scale)
                    velocity = penguinDirection * 46 * scale;
            }
            else if (!resting)
            {
                if (penguinX <= first + 0.1f)
                    penguinDirection = 1;
                else if (penguinX >= last - 0.1f)
                    penguinDirection = -1;
                velocity = penguinDirection * pace * scale;
            }

            float oldX = penguinX;
            penguinX = Clamp(penguinX + velocity * delta, first, last);
            return penguinX != oldX;
        }

        private bool PointerNearPenguin(Point cursor, float scale)
        {
            return cursor.X >= 0 && cursor.Y >= 0 && Math.Abs(cursor.X - penguinX) < 124 * scale &&
                Math.Abs(cursor.Y - penguinY + 17 * scale) < 84 * scale;
        }

        private void BeginPenguinFall()
        {
            penguinRoute = PenguinRoute.Fall;
            penguinLedge = Rectangle.Empty;
            fallSpeed = 12;
            footprints.Clear();
        }

        private void RestPenguin()
        {
            penguinRoute = PenguinRoute.Ground;
            penguinCycle = 7.5f;
            nextLedgeVisit = 8;
        }

        private Rectangle ChoosePenguinLedge(IList<Rectangle> ledges, Rectangle work, float ground, float scale)
        {
            var result = Rectangle.Empty;
            float closest = float.MaxValue;
            if (ledges == null)
                return result;
            foreach (Rectangle edge in ledges)
            {
                Rectangle clipped = VisiblePenguinLedge(edge, work, ground, scale);
                if (clipped.IsEmpty)
                    continue;
                float x = Clamp(penguinX, clipped.Left + 21 * scale, clipped.Right - 21 * scale);
                float distance = Math.Abs(penguinX - x) + (ground - clipped.Top) * 0.8f;
                if (distance < closest)
                {
                    result = clipped;
                    closest = distance;
                }
            }
            return result;
        }

        private static Rectangle FindMovingLedge(IList<Rectangle> ledges, Rectangle previous, Rectangle work,
            float ground, float scale)
        {
            var result = Rectangle.Empty;
            float closest = 42 * scale;
            if (ledges == null)
                return result;
            foreach (Rectangle edge in ledges)
            {
                Rectangle clipped = VisiblePenguinLedge(edge, work, ground, scale);
                if (clipped.IsEmpty || clipped.Left >= previous.Right || clipped.Right <= previous.Left)
                    continue;
                if (clipped == previous)
                    return clipped;
                float distance = Math.Abs(clipped.Top - previous.Top)
                    + Math.Abs(clipped.Left - previous.Left) * 0.5f;
                if (distance < closest)
                {
                    result = clipped;
                    closest = distance;
                }
            }
            return result;
        }

        private static Rectangle VisiblePenguinLedge(Rectangle edge, Rectangle work, float ground, float scale)
        {
            int left = Math.Max(work.Left, edge.Left);
            int right = Math.Min(work.Right, edge.Right);
            if (right - left < 112 * scale || edge.Top < work.Top + 51 * scale || edge.Top > ground - 60 * scale)
                return Rectangle.Empty;
            return new Rectangle(left, edge.Top, right - left, 1);
        }

        private void DrawPenguin(Graphics g, bool walking, bool resting, bool onSurface)
        {
            float step = walking ? 2.8f * (float)Math.Sin(elapsed * 13) : 0;
            float bob = walking ? -1.3f * Math.Abs(step) : 0;
            float squat = resting ? 4 : 0;
            float pose = bob + squat;
            if (onSurface)
            {
                path.Reset();
                path.AddEllipse(-18, -4, 38, 7);
                using (var shadow = new PathGradientBrush(path))
                {
                    shadow.CenterColor = Color.FromArgb(119, 40, 61, 105);
                    shadow.SurroundColors = new[] { Color.FromArgb(0, 40, 61, 105) };
                    g.FillPath(shadow, path);
                }
            }

            Color shellLight = Color.FromArgb(87, 113, 164);
            Color shellShade = Color.FromArgb(15, 31, 68);
            Color snowLight = Color.FromArgb(255, 248, 226);
            Color snowShade = Color.FromArgb(164, 193, 231);
            PenguinVolume(g, Gold, DeepGold, -11 + step, -4, 13, 5);
            PenguinVolume(g, Gold, DeepGold, 1 - step, -4.5f, 13, 5);
            PenguinVolume(g, shellLight, shellShade, -17, -36 + pose, 35, 33 - squat);
            PenguinVolume(g, snowLight, snowShade, -8, -27 + pose, 23, 23 - squat);
            PenguinVolume(g, shellLight, shellShade, -14, -46 + pose, 30, 28);
            PenguinVolume(g, snowLight, snowShade, -4, -39 + pose, 18, 18);
            PenguinVolume(g, Color.FromArgb(105, 134, 185), shellShade, -19, -27 + pose, 8, 16 - step / 2);
            Ellipse(g, Color.FromArgb(164, 250, 164, 170), -3, -27 + pose, 5, 2.5f);
            Polygon(g, DeepGold, new PointF(10, -28 + pose), new PointF(18, -26 + pose),
                new PointF(10, -23.5f + pose));
            Polygon(g, Gold, new PointF(10, -29 + pose), new PointF(18, -26 + pose),
                new PointF(10, -25.5f + pose));
            if (resting || elapsed % 4.5f < 0.13f)
                Line(g, Ink, 1.5f, 3.5f, -33 + pose, 8.5f, -32.6f + pose);
            else
            {
                Ellipse(g, Ink, 3.5f, -36 + pose, 5.2f, 5.7f);
                float catchlight = penguinDirection > 0 ? 4.5f : 6f;
                Ellipse(g, Color.White, catchlight, -35.5f + pose, 1.6f, 1.6f);
            }
            Rounded(g, BerryShadow, -13, -24 + pose, 26, 6.6f, 2.7f);
            Rounded(g, Ribbon, -12, -24.5f + pose, 24, 4.7f, 2.1f);
            Polygon(g, Ribbon, new PointF(-7, -22 + pose), new PointF(-3.5f, -19 + pose),
                new PointF(-9, -11 + pose + step), new PointF(-15, -12 + pose + step));
            Line(g, Color.FromArgb(208, Gold), 1f, -13, -13 + pose + step, -9, -12.7f + pose + step);
        }

        private void PenguinVolume(Graphics g, Color light, Color shadow, float x, float y, float width, float height)
        {
            var oval = new RectangleF(x, y, width, height);
            float direction = penguinDirection > 0 ? 55f : 125f;
            using (var shading = new LinearGradientBrush(oval, light, shadow, direction))
                g.FillEllipse(shading, oval);
        }

        private void UpdateSleigh(Graphics g, Rectangle work, float scale, float delta, bool surprises, DateTime now)
        {
            bool christmastime = now.Month == 12 && (now.Day == 24 || now.Day == 25);
            bool automatic = surprises && (welcomeSleigh || christmastime);
            if (automatic && !sleighFlying && work.Width > 100)
                nextSanta -= delta;
            if (santaRequested || (automatic && nextSanta <= 0))
            {
                if (!sleighFlying && work.Width > 100)
                {
                    sleighScale = scale;
                    sleighDirection = random.NextDouble() < 0.65 ? 1 : -1;
                    sleighStart = sleighPosition = sleighDirection > 0
                        ? work.Left - 90 * sleighScale : work.Right + 90 * sleighScale;
                    sleighTravel = work.Width + (180 + GriswoldProps.TrainLength) * sleighScale;
                    sleighBaseY = work.Top + work.Height * Between(0.24f, 0.36f);
                    sleighAmplitude = work.Height * Between(0.07f, 0.13f);
                    sleighSpeed = Between(250f, 330f) * sleighScale;
                    sleighAge = 0;
                    sleighFlying = true;
                    welcomeSleigh = false;
                    nextSanta = 100;
                }
                santaRequested = false;
            }

            DrawSleighDust(g, delta);
            if (sleighFlying)
            {
                sleighAge += delta;
                sleighPosition += sleighSpeed * sleighDirection * delta;
                PointF dust = GriswoldProps.SleighDustOrigin(sleighPosition, sleighStart, sleighTravel,
                    sleighBaseY, sleighAmplitude, sleighScale, sleighDirection);
                if (dust.X > work.Left - 40 * sleighScale && dust.X < work.Right + 40 * sleighScale)
                    ReleaseSleighDust(dust, delta);
                Props.DrawSanta(g, sleighPosition, sleighStart, sleighTravel, sleighBaseY, sleighAmplitude,
                    sleighScale, sleighAge, sleighDirection);
                if (Math.Abs(sleighPosition - sleighStart) >= sleighTravel)
                    sleighFlying = false;
            }
        }

        private void ReleaseSleighDust(PointF position, float delta)
        {
            float wanted = delta * 85;
            int count = (int)wanted;
            if (random.NextDouble() < wanted - count)
                count++;
            for (int i = 0; i < count && sleighDust.Count < 165; i++)
            {
                float life = Between(0.7f, 1.9f);
                sleighDust.Add(new SleighSpark
                {
                    X = position.X + Between(-10, 10) * sleighScale,
                    Y = position.Y + Between(-14, 14) * sleighScale,
                    Dx = -sleighDirection * Between(20, 90) * sleighScale,
                    Dy = Between(-20, 34) * sleighScale,
                    Tint = random.NextDouble() < 0.7 ? Color.FromArgb(255, 209, 92) : Color.FromArgb(255, 247, 230),
                    Size = Between(2.5f, 6.5f) * sleighScale,
                    Duration = life,
                    Life = life
                });
            }
        }

        private void DrawSleighDust(Graphics g, float delta)
        {
            float drag = (float)Math.Exp(-0.9f * delta);
            for (int i = sleighDust.Count - 1; i >= 0; i--)
            {
                SleighSpark spark = sleighDust[i];
                spark.Life -= delta;
                if (spark.Life <= 0)
                {
                    sleighDust.RemoveAt(i);
                    continue;
                }
                spark.Dx *= drag;
                spark.Dy = spark.Dy * drag + 46 * sleighScale * delta;
                spark.X += spark.Dx * delta;
                spark.Y += spark.Dy * delta;
                sleighDust[i] = spark;
                float life = spark.Life / spark.Duration;
                float length = spark.Size * (0.35f + 0.65f * life);
                Color glow = Color.FromArgb((int)(225 * life * life), spark.Tint);
                if (length < 3)
                    Ellipse(g, glow, spark.X - length / 2, spark.Y - length / 2, length, length);
                else
                {
                    Line(g, glow, length * 0.19f, spark.X - length / 2, spark.Y, spark.X + length / 2, spark.Y);
                    Line(g, glow, length * 0.19f, spark.X, spark.Y - length / 2, spark.X, spark.Y + length / 2);
                }
            }
        }

        private void UpdatePresents(Graphics g, Rectangle work, Rectangle ground, IList<Rectangle> ledges,
            float scale, float delta)
        {
            if (presentsRequested)
            {
                presentsRequested = false;
                int count = Math.Min(16 - gifts.Count, random.Next(6, 11));
                for (int index = 0; index < count; index++)
                {
                    gifts.Add(new Present
                    {
                        X = work.Left + work.Width * Between(0.08f, 0.92f),
                        Y = work.Top - 30 * scale,
                        Dx = Between(-50, 50) * scale,
                        Dy = Between(40, 120) * scale,
                        Rotation = Between(-0.6f, 0.6f),
                        Spin = Between(-3.2f, 3.2f),
                        Scale = Between(0.95f, 1.35f) * scale,
                        Style = random.Next(3),
                        Delay = index * Between(0.18f, 0.5f),
                        Life = Between(13, 18)
                    });
                }
            }

            for (int i = gifts.Count - 1; i >= 0; i--)
            {
                Present gift = gifts[i];
                if (gift.Delay > 0)
                {
                    gift.Delay -= delta;
                    gifts[i] = gift;
                    continue;
                }
                if ((gift.Life -= delta) <= 0)
                {
                    gifts.RemoveAt(i);
                    continue;
                }

                float floor = ground.Top > work.Top && ground.Top < work.Bottom ? ground.Top : work.Bottom;
                float half = GriswoldProps.PresentHalfHeight * gift.Scale;
                float bottom = gift.Y + half;
                if (gift.Resting)
                {
                    float support = PresentSurface(ledges, gift.X, bottom - 5 * scale, bottom + 5 * scale, floor);
                    if (float.IsNaN(support))
                    {
                        gift.Resting = false;
                        gift.Spin = Between(-2, 2);
                    }
                    else
                        gift.Y = support - half;
                    gift.Rotation *= Math.Max(1 - delta * 8, 0);
                }
                else
                {
                    gift.Dy = Math.Min(gift.Dy + 760 * scale * delta, 900 * scale);
                    gift.Dx *= Math.Max(1 - delta * 0.6f, 0);
                    gift.X += gift.Dx * delta;
                    gift.Y += gift.Dy * delta;
                    gift.Rotation += gift.Spin * delta;
                    float support = gift.Dy > 0
                        ? PresentSurface(ledges, gift.X, bottom, gift.Y + half, floor) : float.NaN;
                    if (!float.IsNaN(support))
                    {
                        gift.Y = support - half;
                        if (gift.Dy < 130 * scale)
                        {
                            gift.Resting = true;
                            gift.Dy = gift.Dx = 0;
                        }
                        else
                        {
                            gift.Dy *= -0.36f;
                            gift.Dx *= 0.6f;
                            gift.Spin *= 0.4f;
                        }
                    }
                }
                gifts[i] = gift;
                Props.DrawPresent(g, gift.X, gift.Y, gift.Scale, gift.Rotation, gift.Style, Math.Min(1f, gift.Life * 4));
            }
        }

        private static float PresentSurface(IList<Rectangle> ledges, float x, float from, float to, float floor)
        {
            float surface = floor <= to ? floor : float.PositiveInfinity;
            if (ledges != null)
                foreach (Rectangle ledge in ledges)
                    if (x >= ledge.Left && x < ledge.Right && ledge.Top >= from && ledge.Top <= to && ledge.Top < surface)
                        surface = ledge.Top;
            return float.IsPositiveInfinity(surface) ? float.NaN : surface;
        }

        private float Between(float low, float high) { return low + (high - low) * (float)random.NextDouble(); }

        private void UpdateNewYear(Graphics g, Rectangle work, float scale, float delta, bool surprises, DateTime now)
        {
            float counting = 0;
            if (countdownPreview >= 0)
            {
                counting = countdownPreview;
                countdownPreview -= delta;
                if (countdownPreview < 0)
                    fireworksAge = 0;
            }
            if (surprises && now.Month == 12 && now.Day == 31)
            {
                float left = (float)(TimeSpan.FromDays(1) - now.TimeOfDay).TotalSeconds;
                if (left <= 10)
                    counting = left;
            }
            if (surprises && now.Month == 1 && now.Day == 1 && now.TimeOfDay.TotalSeconds < 4 &&
                lastNewYear != now.Year)
            {
                lastNewYear = now.Year;
                fireworksAge = 0;
            }
            if (counting > 0)
                DrawCountdown(g, work, scale, (int)Math.Ceiling(counting));
            if (fireworksAge < 0)
                return;
            DrawFireworks(g, work, scale, fireworksAge);
            fireworksAge += delta;
            if (fireworksAge > 4.25f)
                fireworksAge = -1;
        }

        private void DrawCountdown(Graphics g, Rectangle work, float scale, int seconds)
        {
            float x = work.Left + work.Width / 2f;
            float y = work.Top + 53 * scale;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(x, y);
                g.ScaleTransform(scale, scale);
                Rounded(g, Color.FromArgb(218, Ink), -61, -4, 122, 47, 14);
                Rounded(g, Color.FromArgb(163, 47, 80, 129), -59, -2, 118, 43, 12);
                brush.Color = Cream;
                g.DrawString(seconds.ToString(CultureInfo.InvariantCulture), countdownFont, brush,
                    new PointF(0, -2), centered);
                brush.Color = Gold;
                g.DrawString(chinese ? "跨年倒数" : "New Year", captionFont, brush, new PointF(0, 23), centered);
            }
            finally
            {
                g.Restore(state);
            }
        }

        private void DrawFireworks(Graphics g, Rectangle work, float scale, float age)
        {
            float radius = Math.Min(100 * scale, Math.Min(work.Width, work.Height) / 7f);
            for (int burst = 0; burst < 5; burst++)
            {
                float progress = (age - burst * 0.42f) / 1.85f;
                if (progress < 0 || progress > 1)
                    continue;
                float x = work.Left + work.Width * (0.20f + ((burst * 3) % 5) * 0.15f);
                float y = work.Top + work.Height * (0.20f + (burst % 3) * 0.10f);
                float spread = radius * (float)Math.Sqrt(progress);
                int alpha = (int)(198 * Math.Min(1, progress * 6) * (1 - progress));
                Color color = Color.FromArgb(alpha, Lights[burst]);
                Color trail = Color.FromArgb(alpha / 2, Lights[burst]);
                for (int dot = 0; dot < 21; dot++)
                {
                    double angle = dot * Math.PI * 2 / 21 + burst * 0.25;
                    float reach = spread * (0.67f + ((dot * 7 + burst) % 11) * 0.032f);
                    float dx = (float)Math.Cos(angle);
                    float dy = (float)Math.Sin(angle);
                    float px = x + reach * dx;
                    float py = y + reach * dy + 28 * progress * progress * scale;
                    float length = (4 + 5 * (1 - progress)) * scale;
                    Line(g, trail, 1.4f * scale, px - length * dx, py - length * dy, px, py);
                    Ellipse(g, color, px - 1.5f * scale, py - 1.5f * scale, 3f * scale, 3f * scale);
                }
            }
        }

        private void AddPowder(List<Powder> particles, int limit, float x, float y, float drift,
            float scale, int count)
        {
            for (int i = 0; i < count && particles.Count < limit; i++)
                particles.Add(new Powder { X = x + (float)(random.NextDouble() - 0.5) * 18 * scale,
                    Y = y + (float)(random.NextDouble() - 0.5) * 8 * scale,
                    Dx = drift + (float)(random.NextDouble() - 0.5) * 55 * scale,
                    Dy = (-13 - (float)random.NextDouble() * 36) * scale,
                    Life = 0.34f + 0.45f * (float)random.NextDouble() });
        }

        private void DrawPowder(Graphics g, List<Powder> particles, float scale, float delta)
        {
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                Powder snow = particles[i];
                snow.Life -= delta;
                if (snow.Life <= 0)
                {
                    particles.RemoveAt(i);
                    continue;
                }
                snow.X += snow.Dx * delta;
                snow.Y += snow.Dy * delta;
                snow.Dy += 77f * scale * delta;
                particles[i] = snow;
                Ellipse(g, Color.FromArgb((int)(204 * snow.Life), Ice), snow.X, snow.Y, 3.5f * scale, 3.5f * scale);
            }
        }

        private static void Spring(ref float value, ref float velocity, float stiffness, float damping,
            float limit, float delta)
        {
            velocity += (-stiffness * value - damping * velocity) * delta;
            value = Clamp(value + velocity * delta, -limit, limit);
        }

        private static float Clamp(float value, float low, float high)
        {
            return Math.Max(low, Math.Min(high, value));
        }

        private void Ellipse(Graphics g, Color color, float x, float y, float width, float height)
        {
            brush.Color = color;
            g.FillEllipse(brush, x, y, width, height);
        }

        private void Rect(Graphics g, Color color, float x, float y, float width, float height)
        {
            brush.Color = color;
            g.FillRectangle(brush, x, y, width, height);
        }

        private void Line(Graphics g, Color color, float width, float x0, float y0, float x1, float y1)
        {
            pen.Color = color;
            pen.Width = width;
            g.DrawLine(pen, x0, y0, x1, y1);
        }

        private void Rounded(Graphics g, Color color, float x, float y, float width, float height, float radius)
        {
            float arc = 2 * radius;
            path.Reset();
            path.AddArc(x, y, arc, arc, 180, 90);
            path.AddArc(x + width - arc, y, arc, arc, 270, 90);
            path.AddArc(x + width - arc, y + height - arc, arc, arc, 0, 90);
            path.AddArc(x, y + height - arc, arc, arc, 90, 90);
            path.CloseFigure();
            brush.Color = color;
            g.FillPath(brush, path);
        }

        private void Polygon(Graphics g, Color color, params PointF[] points)
        {
            brush.Color = color;
            g.FillPolygon(brush, points);
        }

        public void Dispose()
        {
            Props.Dispose();
            lightString.Dispose();
            centered.Dispose();
            captionFont.Dispose();
            countdownFont.Dispose();
            path.Dispose();
            pen.Dispose();
            brush.Dispose();
        }
    }
}
