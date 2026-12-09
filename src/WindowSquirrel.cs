using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Frostlight
{
    // Squirrel artwork and movement adapted from Griswold (Chris Kearney, MIT).
    internal sealed class WindowSquirrel : IDisposable
    {
        private readonly Random random = new Random(Guid.NewGuid().GetHashCode());
        private readonly Bitmap stride = PaintPose(false);
        private readonly Bitmap gather = PaintPose(true);
        private float x, y, vx, vy, direction, age, pause, powderDelay;
        private bool active, grounded, requested;
        private int pausesLeft;

        internal void Request() { requested = !active; }

        internal void Render(Graphics g, Rectangle ground, IList<Rectangle> ledges, float delta,
            float scale, Action<Rectangle, float, float, bool> kickSnow)
        {
            if (!active)
            {
                if (!requested) return;
                requested = false;
                active = true;
                grounded = false;
                age = pause = powderDelay = 0;
                pausesLeft = 2;
                direction = random.Next(2) == 0 ? -1f : 1f;
                float fromSide = Math.Min(ground.Width * 0.27f, (28 + random.Next(140)) * scale);
                x = direction > 0 ? ground.Left + fromSide : ground.Right - fromSide;
                y = 6 * scale;
                vx = direction * 160 * scale;
                vy = 40 * scale;
            }

            age += delta;
            powderDelay -= delta;
            float speed = 560 * scale;
            float gravity = 1500 * scale;
            if (grounded)
            {
                float target = pause > 0 ? x : x + direction * speed * delta;
                Rectangle support = SupportAt(ledges, ground, target, y, 8 * scale);
                if (support.IsEmpty)
                {
                    vx = direction * speed * 0.90f;
                    vy = pause > 0 ? 0 : -(300 + random.Next(100)) * scale;
                    grounded = false;
                    pause = 0;
                }
                else
                {
                    x = target;
                    y = support.Top;
                    if (pause > 0)
                        pause -= delta;
                    else
                    {
                        if (powderDelay <= 0)
                        {
                            kickSnow(support, x, direction, false);
                            powderDelay = 0.085f;
                        }
                        float jump = JumpAhead(ledges, support, speed * 0.92f, scale, gravity);
                        if (jump < 0)
                        {
                            vx = direction * speed * 0.92f;
                            vy = jump;
                            grounded = false;
                        }
                    }
                }
            }
            else
            {
                float oldX = x, oldY = y;
                vy += gravity * delta;
                x += vx * delta;
                y += vy * delta;
                if (y > oldY)
                {
                    Rectangle landing = FindLanding(ledges, ground, oldX, oldY);
                    if (!landing.IsEmpty)
                    {
                        x = CrossingX(oldX, oldY, landing.Top);
                        y = landing.Top;
                        grounded = true;
                        kickSnow(landing, x, direction, true);
                        if (landing != ground && pausesLeft > 0)
                        {
                            pausesLeft--;
                            pause = 0.48f + (float)random.NextDouble() * 0.40f;
                        }
                    }
                }
            }

            if (x < ground.Left - 85 * scale || x > ground.Right + 85 * scale || y > ground.Top + 120 * scale || age > 18)
            {
                active = false;
                return;
            }

            Bitmap pose = !grounded || (pause <= 0 && (int)(age * 11) % 2 == 0) ? stride : gather;
            float tilt = grounded ? 0 : (float)(Math.Atan2(vy, Math.Abs(vx)) * 31.5) * direction;
            GraphicsState state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(tilt);
            g.ScaleTransform(direction * scale, scale);
            float bottom = pose == stride ? 37 : 39;
            g.DrawImage(pose, new RectangleF(-30, -bottom, 60, 42));
            g.Restore(state);
        }

        private static Rectangle SupportAt(IList<Rectangle> ledges, Rectangle ground, float x, float y, float tolerance)
        {
            foreach (Rectangle edge in ledges)
                if (edge.Top >= 18 && edge.Top < ground.Top && OnEdge(edge, x) && Math.Abs(edge.Top - y) <= tolerance)
                    return edge;
            return OnEdge(ground, x) && Math.Abs(ground.Top - y) <= tolerance ? ground : Rectangle.Empty;
        }

        private Rectangle FindLanding(IList<Rectangle> ledges, Rectangle ground, float oldX, float oldY)
        {
            Rectangle best = Rectangle.Empty;
            foreach (Rectangle edge in ledges)
            {
                if (edge.Top < 18 || edge.Top >= ground.Top || (!best.IsEmpty && edge.Top >= best.Top)) continue;
                if (Crosses(edge, oldX, oldY)) best = edge;
            }
            return best.IsEmpty && Crosses(ground, oldX, oldY) ? ground : best;
        }

        private bool Crosses(Rectangle edge, float oldX, float oldY)
        {
            return edge.Top >= oldY && edge.Top <= y && OnEdge(edge, CrossingX(oldX, oldY, edge.Top));
        }

        private float CrossingX(float oldX, float oldY, float surface)
        {
            return oldX + (x - oldX) * (surface - oldY) / (y - oldY);
        }

        private static bool OnEdge(Rectangle edge, float x) { return x >= edge.Left && x < edge.Right; }

        private float JumpAhead(IList<Rectangle> ledges, Rectangle support, float speed, float scale, float gravity)
        {
            float best = 0, bestRise = float.MinValue;
            foreach (Rectangle edge in ledges)
            {
                if (edge == support || edge.Width < 70 * scale || edge.Top < 18) continue;
                float dx = ((direction > 0 ? edge.Left : edge.Right) - x) * direction;
                float rise = y - edge.Top;
                if (dx <= 50 * scale || dx >= 470 * scale || rise < -24 * scale || rise >= 330 * scale) continue;
                float time = (dx + 26 * scale) / speed;
                float launch = -rise / time - 0.5f * gravity * time;
                if (launch > -960 * scale && launch < -140 * scale && rise > bestRise && launch + gravity * time > 0)
                {
                    best = launch;
                    bestRise = rise;
                }
            }
            return best;
        }

        private static Bitmap PaintPose(bool gathered)
        {
            var bitmap = new Bitmap(120, 84, PixelFormat.Format32bppPArgb);
            Color coat = Color.FromArgb(0xB8, 0x64, 0x1E), dark = Color.FromArgb(0x84, 0x45, 0x12);
            Color cream = Color.FromArgb(0xF4, 0xE2, 0xC4), ink = Color.FromArgb(0x1B, 0x12, 0x0C);
            using (var g = Graphics.FromImage(bitmap))
            using (var tail = new GraphicsPath())
            using (var shine = new Pen(Color.FromArgb(204, 0xF1, 0xBE, 0x7C), 1.4f))
            using (var fur = new LinearGradientBrush(new PointF(4, 6), new PointF(24, 34), Color.SandyBrown, dark))
            {
                g.ScaleTransform(2, 2);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (gathered)
                {
                    tail.AddBezier(19, 33, 4, 33, -1, 17, 9, 9);
                    tail.AddBezier(9, 9, 15, 1, 27, 2, 27, 10);
                    tail.AddBezier(27, 10, 27, 17, 20, 16, 20, 22);
                    tail.AddBezier(20, 22, 20, 28, 23, 31, 25, 32);
                }
                else
                {
                    tail.AddBezier(20, 31, 10, 34, 0, 28, 1, 18);
                    tail.AddBezier(1, 18, 2, 10, 9, 5, 15, 7);
                    tail.AddBezier(15, 7, 21, 9, 14, 14, 15, 19);
                    tail.AddBezier(15, 19, 16, 24, 21, 26, 25, 27);
                }
                tail.CloseFigure();
                fur.InterpolationColors = new ColorBlend {
                    Colors = new[] { Color.FromArgb(0xDD, 0x92, 0x44), coat, dark },
                    Positions = new[] { 0f, 0.5f, 1f }
                };
                g.FillPath(fur, tail);
                if (gathered) g.DrawBezier(shine, 13, 28, 4, 20, 10, 6, 20, 8);
                else g.DrawBezier(shine, 15, 28, 3, 26, 4, 12, 12, 11);

                if (gathered) Leg(g, dark, 2.4f, 40, 30, 41, 36, 38, 38);
                else
                {
                    Leg(g, dark, 2.4f, 40, 29, 48, 33, 53, 32);
                    Leg(g, dark, 2.6f, 25, 30, 19, 35, 14, 37);
                }
                var body = new RectangleF(20, gathered ? 20 : 21, 25, gathered ? 15 : 12.5f);
                using (var gradient = new LinearGradientBrush(body, Color.FromArgb(0xC8, 0x73, 0x2A), coat, 90))
                    g.FillEllipse(gradient, body);
                Oval(g, cream, 34, gathered ? 32 : 30.5f, 8.5f, 3, -4.6f);
                if (gathered)
                {
                    Oval(g, coat, 25, 31, 6, 5);
                    Leg(g, coat, 2.8f, 24, 36, 28, 37, 32, 38);
                    Leg(g, coat, 2.6f, 42, 30, 44, 36, 41, 38);
                }
                else
                {
                    Leg(g, coat, 2.6f, 42, 29, 51, 31, 57, 29);
                    Leg(g, coat, 2.8f, 23, 29, 16, 33, 10, 34);
                }
                float head = gathered ? 17 : 20;
                Oval(g, dark, 44, head - 6.5f, 1.9f, 3.4f, -14.3f);
                Oval(g, coat, 47.4f, head - 6, 1.7f, 3, 5.7f);
                Oval(g, coat, 47, head, 6.4f, 5.4f);
                Oval(g, Color.FromArgb(0xCB, 0x7D, 0x36), 52.4f, head + 1.6f, 3.4f, 2.7f);
                Oval(g, cream, 49.5f, head + 2.8f, 3.2f, 2.2f);
                Oval(g, ink, 55.4f, head + 1, 1.05f, 0.95f);
                Oval(g, ink, 48.6f, head - 1.3f, 1.35f, 1.45f);
                Oval(g, Color.White, 49, head - 1.8f, 0.45f, 0.45f);
            }
            return bitmap;
        }

        private static void Oval(Graphics g, Color color, float x, float y, float rx, float ry, float angle = 0)
        {
            using (var brush = new SolidBrush(color))
            {
                GraphicsState state = g.Save();
                g.TranslateTransform(x, y);
                g.RotateTransform(angle);
                g.FillEllipse(brush, -rx, -ry, rx * 2, ry * 2);
                g.Restore(state);
            }
        }

        private static void Leg(Graphics g, Color color, float width, float x, float y, float middleX, float middleY,
            float endX, float endY)
        {
            using (var pen = new Pen(color, width))
                g.DrawLines(pen, new[] { new PointF(x, y), new PointF(middleX, middleY), new PointF(endX, endY) });
        }

        public void Dispose()
        {
            stride.Dispose();
            gather.Dispose();
        }
    }
}
