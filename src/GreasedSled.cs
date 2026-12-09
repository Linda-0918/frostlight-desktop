using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Frostlight
{
    // Greased saucer movement and art adapted from Griswold's ScreenScene.swift,
    // ArtPainter.swift and Shaders.swift. Copyright (c) 2026 Chris Kearney (MIT), see LICENSE.
    // https://github.com/chriskearney/griswold/tree/88bdcfcdb96cdda1469b93da445aada269f17a6e/Sources/GriswoldKit
    internal sealed class GreasedSled : IDisposable
    {
        private const int Passes = 3;
        private static readonly Color Amber = Color.FromArgb(255, 158, 41);
        private static readonly Color Gold = Color.FromArgb(255, 219, 107);
        private static readonly Color Scarlet = Color.FromArgb(212, 32, 47);
        private readonly Random random = new Random(Guid.NewGuid().GetHashCode());
        private readonly SolidBrush brush = new SolidBrush(Color.White);
        private readonly List<Spark> sparks = new List<Spark>(220);
        private readonly Dictionary<Rectangle, Sweep> cleared = new Dictionary<Rectangle, Sweep>();
        private Bitmap saucer;
        private Bitmap trail;
        private bool requested, running, grounded;
        private int pass;
        private float x, y, vx, vy, direction, rotation, wait;
        private float sparkCarry, flameCarry;

        private struct Sweep
        {
            internal float Start, End;
        }

        private struct Spark
        {
            internal float X, Y, Vx, Vy, Size, Age, Life, Gravity, Drag;
            internal Color Color;
        }

        internal void Request()
        {
            if (!running)
                requested = true;
        }

        internal void Render(Graphics g, Rectangle workArea, Rectangle ground, IList<Rectangle> ledges,
            float delta, float scale, Action<Rectangle, float, float> clearSnow)
        {
            if ((!requested && !running && sparks.Count == 0) || workArea.Width < 40 || workArea.Height < 40)
                return;
            float artScale = workArea.Height > 1300 ? 1.5f : 1.2f;
            if (requested)
            {
                if (saucer == null) saucer = PaintSaucer();
                if (trail == null) trail = PaintTrail();
                requested = false;
                running = true;
                pass = 0;
                wait = 0;
                sparkCarry = flameCarry = 0;
                direction = random.Next(2) == 0 ? -1 : 1;
                BeginPass(workArea, ground);
            }

            delta = Math.Min(delta, 0.12f);
            IntegrateSparks(delta);
            cleared.Clear();
            // Sweep with small steps so a fast sled cannot tunnel through a narrow ledge.
            float remaining = delta;
            while (running && remaining > 0.0001f)
            {
                float step = Math.Min(remaining, 1f / 120f);
                remaining -= step;
                Step(workArea, ground, ledges, step, scale, artScale);
            }
            if (clearSnow != null)
                foreach (var hit in cleared)
                    clearSnow(hit.Key, hit.Value.Start, hit.Value.End);

            GraphicsState state = g.Save();
            try
            {
                g.SetClip(workArea, CombineMode.Intersect);
                if (running && wait <= 0)
                    DrawSaucer(g, artScale);
                DrawSparks(g);
            }
            finally { g.Restore(state); }
        }

        private void BeginPass(Rectangle work, Rectangle ground)
        {
            x = direction > 0 ? work.Left - 140 : work.Right + 140;
            grounded = pass == Passes - 1;
            float height = pass == 0 ? 0.16f : 0.44f;
            y = grounded ? ground.Top : work.Top + Math.Max(60, work.Height * height);
            vx = direction * Range(1450, 1800) * Math.Min(1.5f, Math.Max(0.8f, work.Width / 1500f));
            vy = grounded ? 0 : -80;
            rotation = 0;
        }

        private void Step(Rectangle work, Rectangle ground, IList<Rectangle> ledges, float dt, float scale, float artScale)
        {
            if (wait > 0)
            {
                wait -= dt;
                if (wait <= 0) BeginPass(work, ground);
                return;
            }

            float oldX = x, oldY = y;
            x += vx * dt;
            if (grounded)
            {
                Rectangle support = pass == Passes - 1 ? ground : FindSupport(ledges, ground, x, y, 12 * scale, work);
                if (Valid(support, work))
                {
                    QueueSweep(support, oldX - direction * 12 * scale, x + direction * 14 * scale, work);
                    // Neighboring sections of the same ledge can have separate snowbanks.
                    if (ledges != null)
                        foreach (Rectangle edge in ledges)
                            if (edge != support && edge.Top == support.Top)
                                QueueSweep(edge, oldX - direction * 12 * scale, x + direction * 14 * scale, work);
                    y = support.Top;
                    rotation += -rotation * Math.Min(dt * 14, 1);
                    EmitGroundSparks(dt, artScale, work);
                }
                else
                {
                    Rectangle previous = FindSupport(ledges, ground, oldX, y, 12 * scale, work);
                    QueueSweep(previous, oldX - direction * 12 * scale, x + direction * 14 * scale, work);
                    grounded = false;
                    vy = -Range(160, 380);
                }
            }
            else
            {
                vy += 1500 * dt;
                y += vy * dt;
                rotation += ((float)Math.Atan2(vy, Math.Abs(vx)) * 0.8f - rotation) * Math.Min(dt * 8, 1);
                if (y > oldY)
                {
                    Rectangle hit = FindLanding(ledges, ground, oldX, oldY, work);
                    if (Valid(hit, work))
                    {
                        float cross = CrossingX(oldX, oldY, hit.Top);
                        QueueSweep(hit, cross - 30 * scale, cross + 30 * scale, work);
                        y = hit.Top;
                        vy = 0;
                        grounded = true;
                        EmitLandingSparks(artScale);
                    }
                }
            }
            EmitFlame(dt, artScale, work);

            if ((direction > 0 ? x <= work.Right + 180 : x >= work.Left - 180) && y <= work.Bottom + 200)
                return;
            running = ++pass < Passes;
            direction = -direction;
            wait = 0.5f;
        }

        private Rectangle FindLanding(IList<Rectangle> ledges, Rectangle ground, float oldX, float oldY, Rectangle work)
        {
            Rectangle best = Rectangle.Empty;
            if (ledges != null)
                foreach (Rectangle edge in ledges)
                    if (!edge.IsEmpty && edge.Top < ground.Top && (best.IsEmpty || edge.Top < best.Top) &&
                        Crosses(edge, oldX, oldY, work))
                        best = edge;
            return best.IsEmpty && Crosses(ground, oldX, oldY, work) ? ground : best;
        }

        private bool Crosses(Rectangle edge, float oldX, float oldY, Rectangle work)
        {
            return Valid(edge, work) && edge.Top >= oldY && edge.Top <= y && OnSurface(edge, CrossingX(oldX, oldY, edge.Top));
        }

        private float CrossingX(float oldX, float oldY, float surface)
        {
            return oldX + (x - oldX) * (surface - oldY) / (y - oldY);
        }

        private static Rectangle FindSupport(IList<Rectangle> ledges, Rectangle ground, float x, float y,
            float tolerance, Rectangle work)
        {
            Rectangle result = Rectangle.Empty;
            float closest = tolerance;
            if (ledges != null)
                foreach (Rectangle edge in ledges)
                {
                    float distance = Math.Abs(edge.Top - y);
                    if (Valid(edge, work) && edge.Top < ground.Top && distance <= closest && OnSurface(edge, x))
                    {
                        result = edge;
                        closest = distance;
                    }
                }
            return result.IsEmpty && Math.Abs(ground.Top - y) <= tolerance && OnSurface(ground, x) ? ground : result;
        }

        private static bool Valid(Rectangle edge, Rectangle work)
        {
            return edge.Width > 0 && edge.Top >= work.Top && edge.Top <= work.Bottom &&
                edge.Left < work.Right && edge.Right > work.Left;
        }

        private static bool OnSurface(Rectangle edge, float x)
        {
            return x >= edge.Left && x <= edge.Right;
        }

        private void QueueSweep(Rectangle edge, float a, float b, Rectangle work)
        {
            if (!Valid(edge, work))
                return;
            float from = Math.Max(Math.Max(edge.Left, work.Left), Math.Min(a, b));
            float to = Math.Min(Math.Min(edge.Right, work.Right), Math.Max(a, b));
            if (from >= to)
                return;
            Sweep span;
            if (cleared.TryGetValue(edge, out span))
            {
                from = Math.Min(from, span.Start);
                to = Math.Max(to, span.End);
            }
            cleared[edge] = new Sweep { Start = from, End = to };
        }

        private void EmitGroundSparks(float dt, float scale, Rectangle work)
        {
            if (x < work.Left - 24 || x > work.Right + 24) return;
            sparkCarry += dt * 260;
            while (sparkCarry >= 1)
            {
                sparkCarry -= 1;
                AddSpark(x - direction * Range(0, 24), y - 2, -direction * Range(40, 320), -Range(20, 260),
                    WarmSpark(), Range(3, 7) * scale, Range(0.2f, 0.6f), 520, 0.6f);
            }
        }

        private void EmitLandingSparks(float scale)
        {
            for (int i = 0; i < 26; i++)
            {
                double angle = random.NextDouble() * 2 * Math.PI;
                float speed = Range(80, 460);
                AddSpark(x, y - 2, speed * (float)Math.Cos(angle), -speed * (float)Math.Abs(Math.Sin(angle)),
                    i % 3 == 0 ? Color.White : WarmSpark(), Range(4, 9) * scale, Range(0.3f, 0.8f), 520, 0.8f);
            }
        }

        private void EmitFlame(float dt, float scale, Rectangle work)
        {
            if (x < work.Left - 80 || x > work.Right + 80) return;
            flameCarry += dt * 150;
            while (flameCarry >= 1)
            {
                flameCarry -= 1;
                float hot = Range(0, 1);
                Color color = Color.FromArgb(255, (int)(255 * (0.35f + 0.55f * hot)),
                    (int)(255 * (0.08f + 0.42f * hot * hot)));
                AddSpark(x - direction * 34 * scale + Range(-6, 6), y - 12 * scale + Range(-8, 8),
                    -direction * Range(40, 240), Range(-90, 40), color, Range(5, 11) * scale, Range(0.22f, 0.6f), -60, 1.6f);
            }
        }

        private void AddSpark(float px, float py, float sx, float sy, Color color, float size,
            float life, float gravity, float drag)
        {
            if (sparks.Count >= 310) return;
            sparks.Add(new Spark { X = px, Y = py, Vx = sx, Vy = sy, Color = color,
                Size = size, Life = life, Gravity = gravity, Drag = drag });
        }

        private void IntegrateSparks(float dt)
        {
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                Spark s = sparks[i];
                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    sparks[i] = sparks[sparks.Count - 1];
                    sparks.RemoveAt(sparks.Count - 1);
                    continue;
                }
                s.Vx *= 1 - s.Drag * dt;
                s.Vy += (s.Gravity - s.Vy * s.Drag) * dt;
                s.X += s.Vx * dt;
                s.Y += s.Vy * dt;
                sparks[i] = s;
            }
        }

        private void DrawSparks(Graphics g)
        {
            foreach (Spark s in sparks)
            {
                float fade = 1 - s.Age / s.Life;
                float size = s.Size * (0.35f + 0.65f * fade);
                brush.Color = Color.FromArgb((int)(90 * fade), s.Color);
                g.FillEllipse(brush, s.X - size * 0.5f, s.Y - size * 0.5f, size, size);
                brush.Color = Color.FromArgb((int)(235 * fade), s.Color);
                g.FillEllipse(brush, s.X - size * 0.23f, s.Y - size * 0.23f, size * 0.46f, size * 0.46f);
            }
        }

        private void DrawSaucer(Graphics g, float scale)
        {
            float centreY = y - 21 * scale;
            float tailLeft = direction > 0 ? x - 276 * scale : x - 24 * scale;
            var streak = new RectangleF(tailLeft, centreY - 18 * scale, 300 * scale, 40 * scale);
            GraphicsState saved = g.Save();
            if (direction < 0)
            {
                g.TranslateTransform(streak.Left + streak.Right, 0);
                g.ScaleTransform(-1, 1);
            }
            g.DrawImage(trail, streak);
            g.Restore(saved);

            saved = g.Save();
            g.TranslateTransform(x, centreY);
            g.RotateTransform(rotation * direction * (180f / (float)Math.PI));
            g.ScaleTransform(direction * scale, scale);
            g.DrawImage(saucer, new RectangleF(-39, -25, 78, 50));
            g.Restore(saved);
        }

        private static Bitmap PaintSaucer()
        {
            var image = new Bitmap(156, 100, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(image))
            using (var pen = new Pen(Color.FromArgb(246, 201, 78), 3.4f))
            using (var hat = new GraphicsPath())
            using (var red = new SolidBrush(Scarlet))
            {
                g.ScaleTransform(2, 2);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawBezier(pen, 38, 17, 26, 9, 18, 19, 6, 12);
                pen.Color = Scarlet;
                pen.Width = 1.2f;
                for (int x = 12; x <= 30; x += 6)
                    g.DrawLine(pen, x, 10.5f, x + 1, 15.5f);

                GraphicsState dish = g.Save();
                g.TranslateTransform(39, 40);
                g.RotateTransform(-0.07f * 180f / (float)Math.PI);
                using (var metal = new LinearGradientBrush(new PointF(0, -6), new PointF(0, 6),
                    Color.FromArgb(242, 246, 251), Color.FromArgb(111, 130, 154)))
                {
                    metal.InterpolationColors = new ColorBlend {
                        Colors = new[] { Color.FromArgb(242, 246, 251), Color.FromArgb(169, 185, 204), Color.FromArgb(111, 130, 154) },
                        Positions = new[] { 0f, 0.5f, 1f }
                    };
                    g.FillEllipse(metal, -31, -6, 62, 12);
                }
                pen.Color = Color.FromArgb(217, Color.White);
                pen.Width = 1.1f;
                g.DrawEllipse(pen, -29, -5.2f, 58, 7.6f);
                g.Restore(dish);

                Color parka = Color.FromArgb(31, 122, 82);
                Oval(g, 52, 33, 7.5f, 5, Color.FromArgb(43, 46, 58));
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                pen.Color = Color.FromArgb(58, 74, 122);
                pen.Width = 7;
                g.DrawLines(pen, new[] { new PointF(38, 33), new PointF(47, 30), new PointF(53, 33) });
                Oval(g, 34, 27, 11.5f, 11, parka);
                Oval(g, 30, 30, 8, 7, Color.FromArgb(20, 86, 58));
                pen.Color = parka;
                pen.Width = 5.2f;
                g.DrawLines(pen, new[] { new PointF(36, 24), new PointF(44, 32), new PointF(55, 37) });
                Oval(g, 56.4f, 37.4f, 3.1f, 2.8f, Scarlet);
                Oval(g, 42, 13, 6.2f, 6.2f, Color.FromArgb(246, 204, 170));
                hat.AddBezier(35.6f, 11.6f, 35, 3, 28, 1, 23, 5);
                hat.AddBezier(23, 5, 32, 5, 43, 2, 47.6f, 9.4f);
                hat.CloseFigure();
                g.FillPath(red, hat);
                pen.Color = Color.White;
                pen.Width = 3.4f;
                g.DrawLine(pen, 36.3f, 10.3f, 46.9f, 10.3f);
                Oval(g, 22.6f, 5.2f, 2.6f, 2.6f, Color.White);
                Oval(g, 44.6f, 12.2f, 1, 1.25f, Color.FromArgb(26, 20, 18));
                Oval(g, 45.6f, 16.2f, 1.7f, 2.1f, Color.FromArgb(90, 30, 30));
                Oval(g, 47.6f, 13.8f, 1.3f, 1.2f, Color.FromArgb(235, 158, 138));
            }
            return image;
        }

        private static void Oval(Graphics g, float x, float y, float rx, float ry, Color color)
        {
            using (var ink = new SolidBrush(color))
                g.FillEllipse(ink, x - rx, y - ry, rx * 2, ry * 2);
        }

        private static Bitmap PaintTrail()
        {
            const int width = 300, height = 40;
            var image = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float u = 2f * (x + 0.5f) / width - 1;
                    float v = 2f * (y + 0.5f) / height - 1;
                    float along = (u + 1) * 0.5f;
                    float broad = 0.12f + 0.43f * along;
                    float body = (float)Math.Exp(-v * v / (broad * broad)) * along * along * along;
                    float dx = (u - 0.86f) * width / height;
                    float head = (float)Math.Exp(-(dx * dx + v * v) * 2.4f);
                    float intensity = Math.Min(1, (body * 0.8f + head * 1.4f) * Math.Max(0, Math.Min(1, (1 - Math.Abs(u)) * 10)));
                    if (intensity > 0.005f)
                        image.SetPixel(x, y, Color.FromArgb((int)(intensity * 180), 255, 133 + (int)(intensity * 51), 31));
                }
            return image;
        }

        private Color WarmSpark() { return random.Next(2) == 0 ? Amber : Gold; }
        private float Range(float minimum, float maximum) { return minimum + (maximum - minimum) * (float)random.NextDouble(); }

        public void Dispose()
        {
            brush.Dispose();
            if (saucer != null) saucer.Dispose();
            if (trail != null) trail.Dispose();
        }
    }
}
