using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Frostlight
{
    internal sealed class HolidayVisitors : IDisposable
    {
        private const int FrameCount = 10;
        private const int SpriteWidth = 128;
        private const int SpriteHeight = 133;
        private const int Ground = 127;
        private static readonly Color GingerOutline = Color.FromArgb(121, 63, 48);
        private static readonly Color GingerCrumb = Color.FromArgb(195, 105, 55);
        private static readonly Color Cream = Color.FromArgb(255, 237, 192);
        private static readonly Color Snow = Color.FromArgb(255, 246, 219);
        private static readonly Color Cranberry = Color.FromArgb(197, 45, 82);
        private static readonly Color Emerald = Color.FromArgb(49, 163, 119);
        private static readonly Color Gold = Color.FromArgb(255, 201, 93);
        private static readonly Color FawnOutline = Color.FromArgb(105, 72, 63);
        private static readonly Color Fawn = Color.FromArgb(206, 145, 99);
        private static readonly Color FrostBounce = Color.FromArgb(149, 155, 210);
        private readonly Bitmap[,] gingerbread = new Bitmap[2, FrameCount];
        private readonly Bitmap[,] reindeer = new Bitmap[2, FrameCount];
        private Bitmap shadow;
        private Bitmap glimmer;
        private double clock;
        private float gingerAttention;
        private float deerAttention;

        internal void Render(Graphics graphics, Rectangle desktopEdge, Point cursor, float scale, float delta,
            float gingerHome = float.NaN, float deerHome = float.NaN)
        {
            if (desktopEdge.Width < 200 || desktopEdge.Top < 90 || scale <= 0f)
                return;

            delta = Math.Max(0f, Math.Min(0.08f, delta));
            clock += delta;
            float spriteScale = Math.Min(scale * 0.78f, desktopEdge.Width / 540f);
            float gingerPhase = (float)((clock * 1.27) % 1.0);
            float deerPhase = (float)((clock * 1.78 + 0.31) % 1.0);
            float drift = Math.Min(24f * spriteScale, desktopEdge.Width * 0.04f);
            bool gingerAnchored = !float.IsNaN(gingerHome);
            bool deerAnchored = !float.IsNaN(deerHome);
            float gingerX = (gingerAnchored ? gingerHome : desktopEdge.Left + desktopEdge.Width * 0.37f)
                + (float)Math.Sin(clock * 1.9f) * drift * (gingerAnchored ? 0.70f : 1f);
            float deerX = (deerAnchored ? deerHome : desktopEdge.Left + desktopEdge.Width * 0.66f)
                + (float)Math.Sin(clock * 1.55f + 1.5f) * drift * (deerAnchored ? 0.70f : 1f);
            float ground = desktopEdge.Top - 0.5f;
            gingerAttention = PointerClose(cursor, gingerX, ground, spriteScale)
                ? 0.46f : Math.Max(0f, gingerAttention - delta);
            deerAttention = PointerClose(cursor, deerX, ground, spriteScale)
                ? 0.46f : Math.Max(0f, deerAttention - delta);

            float gingerHop = Math.Abs(Wave(gingerPhase)) * 2.1f * spriteScale;
            float deerHop = (float)Math.Pow(Math.Abs(Wave(deerPhase)), 3) * 6.2f * spriteScale;
            PaintVisitor(graphics, GetFrame(gingerbread, gingerPhase, gingerAttention > 0, true),
                gingerX, ground, gingerHop, spriteScale);
            PaintVisitor(graphics, GetFrame(reindeer, deerPhase, deerAttention > 0, false),
                deerX, ground, deerHop, spriteScale);

            if (gingerAttention > 0)
                PaintGlimmer(graphics, gingerX + 50 * spriteScale, ground - 84 * spriteScale, spriteScale,
                    0.78f + 0.22f * Wave((float)((clock * 2.0) % 1.0)));
            if (deerAttention > 0)
                PaintGlimmer(graphics, deerX - 48 * spriteScale, ground - 103 * spriteScale, spriteScale,
                    0.74f + 0.26f * Wave((float)((clock * 1.67 + 0.4) % 1.0)));
        }

        private static bool PointerClose(Point pointer, float x, float ground, float scale)
        {
            if (pointer.X < 0 || pointer.Y < 0)
                return false;
            float dx = (pointer.X - x) / (62f * scale);
            float dy = (pointer.Y - ground + 60f * scale) / (64f * scale);
            return dx * dx + dy * dy < 1f;
        }

        private void PaintVisitor(Graphics graphics, Bitmap sprite, float x, float ground, float hop, float scale)
        {
            if (shadow == null)
            {
                shadow = new Bitmap(140, 22, PixelFormat.Format32bppPArgb);
                using (Graphics softShadow = Graphics.FromImage(shadow))
                {
                    softShadow.SmoothingMode = SmoothingMode.AntiAlias;
                    SoftOval(softShadow, new RectangleF(1f, 1f, 138f, 20f), Color.FromArgb(92, 65, 66, 113));
                    SoftOval(softShadow, new RectangleF(36f, 6f, 68f, 10f), Color.FromArgb(110, 54, 56, 91));
                }
            }
            graphics.DrawImage(shadow, x - 56f * scale, ground - 9.4f * scale, 112f * scale, 10f * scale);
            graphics.DrawImage(sprite, x - SpriteWidth * scale / 2f, ground - hop - Ground * scale,
                SpriteWidth * scale, SpriteHeight * scale);
        }

        private Bitmap GetFrame(Bitmap[,] frames, float phase, bool attentive, bool ginger)
        {
            int mode = attentive ? 1 : 0;
            int index = Math.Min(FrameCount - 1, (int)(phase * FrameCount));
            Bitmap frame = frames[mode, index];
            if (frame != null)
                return frame;

            frame = new Bitmap(SpriteWidth, SpriteHeight, PixelFormat.Format32bppPArgb);
            using (Graphics graphics = Graphics.FromImage(frame))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float pose = index / (float)FrameCount;
                if (ginger)
                    DrawGingerbread(graphics, pose, attentive);
                else
                    DrawReindeer(graphics, pose, attentive);
            }
            frames[mode, index] = frame;
            return frame;
        }

        private static float Wave(float cycles)
        {
            return (float)Math.Sin(cycles * Math.PI * 2.0);
        }

        private static void DrawGingerbread(Graphics g, float phase, bool waving)
        {
            float stroll = Wave(phase);

            // Rounded cookie limbs have darker baked edges and hand-piped frosting.
            Limb(g, GingerCrumb, GingerOutline, 22f, 53f, 89f, 45f + stroll * 5f, 114f - Math.Max(0f, stroll) * 3.5f);
            Limb(g, GingerCrumb, GingerOutline, 22f, 73f, 89f, 82f - stroll * 5f, 114f + Math.Min(0f, stroll) * 3.5f);
            IcingCuff(g, 45f + stroll * 5f, 109f - Math.Max(0f, stroll) * 3.5f, 8, 2.7f);
            IcingCuff(g, 82f - stroll * 5f, 109f + Math.Min(0f, stroll) * 3.5f, 8, 2.7f);
            Limb(g, GingerCrumb, GingerOutline, 19f, 46f, 69f, 24f + stroll * 2.9f, 86f + stroll * 4.1f);
            Stroke(g, Snow, 2.5f, 29f + stroll * 2.9f, 78f + stroll * 4.1f,
                35f + stroll * 2.9f, 88f + stroll * 4.1f);

            float rightX = waving ? 104f + stroll * 5.2f : 103f + stroll * 2f;
            float rightY = waving ? 49f + stroll * 4.9f : 83f - stroll * 4f;
            Limb(g, GingerCrumb, GingerOutline, 19f, 79f, 67f, rightX, rightY);
            Stroke(g, Snow, 2.5f, rightX - 9f, rightY - 3f, rightX - 2f, rightY + 7f);

            BakedOval(g, new RectangleF(42f, 53f, 43f, 50f),
                Color.FromArgb(253, 178, 104), Color.FromArgb(221, 127, 72), GingerOutline, 2.1f);
            SoftOval(g, new RectangleF(42f, 55f, 43f, 18f), Color.FromArgb(115, 105, 61, 79));
            BakedOval(g, new RectangleF(30f, 10f, 65f, 60f),
                Color.FromArgb(255, 211, 150), Color.FromArgb(230, 146, 85), GingerOutline, 2.4f);
            SoftOval(g, new RectangleF(37f, 22f, 29f, 16f), Color.FromArgb(82, 255, 237, 199));

            // Small lace waves along the top are a signature frosting pattern.
            using (var icing = RoundedPen(Snow, 3.4f))
            using (var path = new GraphicsPath())
            {
                path.AddBezier(38f, 29f, 45f, 19f, 47f, 31f, 54f, 22f);
                path.AddBezier(54f, 22f, 59f, 17f, 61f, 26f, 67f, 21f);
                path.AddBezier(67f, 21f, 74f, 17f, 76f, 27f, 85f, 26f);
                g.TranslateTransform(0.4f, 1.3f);
                using (var relief = RoundedPen(Color.FromArgb(92, 123, 64, 68), 4.0f))
                {
                    g.DrawPath(relief, path);
                    g.DrawArc(relief, 53f, 45f, 23f, 12f, 18f, 144f);
                }
                g.TranslateTransform(-0.4f, -1.3f);
                g.DrawPath(icing, path);
                g.DrawArc(icing, 53f, 45f, 23f, 12f, 18f, 144f);
            }

            Color chocolate = Color.FromArgb(75, 43, 42);
            float eyesOffset = waving ? 1.2f : -0.45f;
            FillOval(g, chocolate, 47f + eyesOffset, 34f, 7.1f, 9.8f);
            FillOval(g, chocolate, 73f + eyesOffset, 34.5f, 7f, 9.5f);
            FillOval(g, Snow, 48.4f + eyesOffset, 35.3f, 2.8f, 3.1f);
            FillOval(g, Snow, 74.4f + eyesOffset, 35.7f, 2.7f, 3f);
            SoftOval(g, new RectangleF(36.5f, 43f, 13f, 10f), Color.FromArgb(236, 242, 119, 115));
            SoftOval(g, new RectangleF(76.5f, 43f, 13f, 10f), Color.FromArgb(216, 231, 104, 107));

            float tail = 2f * stroll + (waving ? 4f : 0f);
            FillShape(g, Color.FromArgb(121, 45, 65), new PointF(73f, 65f),
                new PointF(91f, 79f + tail), new PointF(84.5f, 84f + tail), new PointF(73f, 77f));
            FillShape(g, Cranberry, new PointF(72f, 63f),
                new PointF(91f, 77f + tail), new PointF(86f, 80.5f + tail), new PointF(76f, 76f));
            Stroke(g, Gold, 1.5f, 86f, 76f + tail, 84f, 78f + tail);
            BakedOval(g, new RectangleF(42f, 60f, 42f, 14f),
                Color.FromArgb(250, 118, 131), Cranberry, Color.FromArgb(112, 50, 80), 1.6f);
            BakedOval(g, new RectangleF(60f, 76f, 8f, 8f),
                Color.FromArgb(255, 233, 153), Gold, Color.FromArgb(166, 102, 56), 0.8f);
            BakedOval(g, new RectangleF(60f, 87.5f, 8f, 8f),
                Color.FromArgb(151, 228, 151), Emerald, Color.FromArgb(63, 104, 98), 0.8f);
            FillOval(g, Snow, 61.3f, 77.0f, 2.2f, 2.2f);
            FillOval(g, Color.FromArgb(176, 243, 188), 61.3f, 88.6f, 2.3f, 2.1f);
        }

        private static void DrawReindeer(Graphics g, float phase, bool curious)
        {
            float trot = Wave(phase);
            float earTwitch = curious ? 3.9f + trot * 3.1f : trot * 1.9f;

            // Front and back hoof arcs give it a short, distinctly four-legged prance.
            DrawHoof(g, 50f, 93f, 46f + trot * 9f, 113f + Math.Min(0f, trot) * 4f, true);
            DrawHoof(g, 92f, 93f, 98f - trot * 8f, 113f - Math.Max(0f, trot) * 4f, true);
            DrawHoof(g, 55f, 99f, 56f - trot * 9f, 120f - Math.Max(0f, trot) * 6f, false);
            DrawHoof(g, 88f, 99f, 91f + trot * 10f, 120f + Math.Min(0f, trot) * 6f, false);
            Limb(g, Fawn, FawnOutline, 12f, 101f, 83f, 111f, 70f + trot * 5f);
            Stroke(g, Cream, 4f, 106f, 77f + trot * 5f, 112f, 71f + trot * 5f);

            BakedOval(g, new RectangleF(44f, 67f, 63f, 42f),
                Color.FromArgb(249, 194, 140), Color.FromArgb(217, 153, 104), FawnOutline, 2.1f);
            BakedOval(g, new RectangleF(47f, 75f, 26f, 31f),
                Snow, Cream, Color.FromArgb(177, 141, 115), 0.8f);
            SoftOval(g, new RectangleF(42f, 65f, 43f, 19f), Color.FromArgb(110, 121, 82, 104));
            Color spots = Color.FromArgb(244, 215, 170);
            FillOval(g, spots, 75f, 76f, 7f, 3.7f);
            FillOval(g, spots, 87f, 79f, 7.1f, 4.1f);
            FillOval(g, spots, 78f, 85f, 6f, 3.8f);
            FillOval(g, spots, 93f, 87f, 5.3f, 3.2f);

            float raise = curious ? -3f : 0f;
            GraphicsState head = g.Save();
            try
            {
                g.TranslateTransform(0f, raise + trot * 1.2f);
                Color branch = Color.FromArgb(120, 81, 65);
                Stroke(g, branch, 5f, 43f, 34f, 37f, 22f);
                Stroke(g, branch, 4.4f, 37f, 23f, 29f, 16f);
                Stroke(g, branch, 4.2f, 36f, 22f, 37f, 13f);
                Stroke(g, branch, 4.8f, 68f, 34f, 75f, 21f);
                Stroke(g, branch, 4.2f, 74f, 23f, 81f, 17f);
                Stroke(g, branch, 4f, 75f, 21f, 73f, 13f);

                using (GraphicsPath ear = new GraphicsPath())
                {
                    ear.StartFigure();
                    ear.AddBezier(46f, 47f, 29f, 48f, 19f, 37f - earTwitch, 17f, 28f - earTwitch);
                    ear.AddBezier(17f, 28f - earTwitch, 36f, 30f - earTwitch, 45f, 36f, 46f, 47f);
                    ear.CloseFigure();
                    PaintToy(g, ear, Color.FromArgb(242, 181, 130), Fawn, FawnOutline, 1.25f);
                    ear.Reset();
                    ear.AddBezier(32f, 42f, 26f, 40f - earTwitch, 24f, 34f - earTwitch, 24f, 34f - earTwitch);
                    ear.AddBezier(24f, 34f - earTwitch, 32f, 34f - earTwitch, 37f, 38f, 39f, 43f);
                    ear.CloseFigure();
                    FillInk(g, ear, Color.FromArgb(250, 176, 143), Color.Transparent, 0f);
                    ear.Reset();
                    ear.AddBezier(69f, 44f, 75f, 31f, 90f, 26f + trot * 2f, 98f, 30f + trot * 2f);
                    ear.AddBezier(98f, 30f + trot * 2f, 94f, 43f, 83f, 49f, 69f, 44f);
                    ear.CloseFigure();
                    PaintToy(g, ear, Color.FromArgb(242, 181, 130), Fawn, FawnOutline, 1.25f);
                    ear.Reset();
                    ear.AddBezier(78f, 42f, 82f, 34f, 91f, 33f, 91f, 33f);
                    ear.AddBezier(91f, 33f, 88f, 40f, 84f, 44f, 78f, 42f);
                    ear.CloseFigure();
                    FillInk(g, ear, Color.FromArgb(250, 176, 143), Color.Transparent, 0f);
                }

                BakedOval(g, new RectangleF(31f, 29f, 55f, 58f),
                    Color.FromArgb(255, 220, 164), Color.FromArgb(231, 162, 115), FawnOutline, 2f);
                BakedOval(g, new RectangleF(33.5f, 55f, 46f, 29f),
                    Color.FromArgb(255, 250, 218), Cream, Color.FromArgb(179, 134, 120), 0.95f);
                SoftOval(g, new RectangleF(31.8f, 53f, 13f, 9.1f), Color.FromArgb(233, 239, 131, 133));
                SoftOval(g, new RectangleF(68f, 53f, 13f, 9.1f), Color.FromArgb(210, 228, 108, 132));
                DrawEye(g, 39.6f, 46f, 8.1f, curious);
                DrawEye(g, 66f, 46.4f, 9f, curious);
                BakedOval(g, new RectangleF(45f, 60.5f, 17f, 10.2f), Color.FromArgb(178, 116, 104),
                    Color.FromArgb(116, 69, 68), Color.FromArgb(72, 58, 75), 1.15f);
                SoftOval(g, new RectangleF(46f, 60.7f, 9.2f, 4.4f), Color.FromArgb(225, 255, 216, 179));
                using (var smile = RoundedPen(Color.FromArgb(133, 72, 63), 1.9f))
                    g.DrawArc(smile, 45f, 68f, 16f, 8f, 10f, 160f);
                SoftOval(g, new RectangleF(41f, 31f, 23f, 16f), Color.FromArgb(156, 255, 237, 196));

                // A sky-blue collar and small bell distinguish this visitor from the gingerbread scarf.
                using (var band = RoundedPen(Color.FromArgb(71, 140, 174), 8.6f))
                    g.DrawArc(band, 44.3f, 75f, 37f, 14f, 8f, 156f);
                using (var flourish = RoundedPen(Color.FromArgb(163, 225, 250), 3f))
                    g.DrawArc(flourish, 45f, 74f, 36f, 14f, 8f, 156f);
                BakedOval(g, new RectangleF(57f, 85.5f, 11.5f, 10.7f),
                    Color.FromArgb(255, 223, 110), Gold, Color.FromArgb(174, 114, 62), 1.4f);
                FillOval(g, Color.FromArgb(149, 101, 56), 60f, 92f, 5.4f, 1.6f);
            }
            finally
            {
                g.Restore(head);
            }
        }

        private static void DrawHoof(Graphics g, float x1, float y1, float x2, float y2, bool behind)
        {
            Limb(g, behind ? Color.FromArgb(180, 118, 91) : Fawn, FawnOutline, 11f, x1, y1, x2, y2);
            BakedOval(g, new RectangleF(x2 - 5.5f, y2 - 2.4f, 11f, 6.9f),
                Color.FromArgb(152, 111, 101), Color.FromArgb(109, 77, 80), Color.FromArgb(80, 64, 81), 0.9f);
            if (!behind)
                Stroke(g, Color.FromArgb(235, 173, 124), 2.1f, x2 - 1f, y2 - 8.4f, x2 + 2.8f, y2 - 5.6f);
        }

        private static void DrawEye(Graphics g, float x, float y, float width, bool curious)
        {
            float height = curious ? 13.3f : 11.7f;
            BakedOval(g, new RectangleF(x, y - (curious ? 1.4f : 0f), width, height),
                Color.FromArgb(100, 63, 63), Color.FromArgb(66, 48, 57), Color.FromArgb(48, 43, 57), 0.6f);
            FillOval(g, Snow, x + 1.4f, y + 0.9f, width * 0.41f, 4.1f);
            FillOval(g, Color.FromArgb(255, 181, 119), x + width * 0.64f, y + 7.7f, 1.6f, 1.5f);
        }

        private void PaintGlimmer(Graphics g, float x, float y, float scale, float pulse)
        {
            if (glimmer == null)
            {
                glimmer = new Bitmap(30, 30, PixelFormat.Format32bppPArgb);
                using (Graphics star = Graphics.FromImage(glimmer))
                {
                    star.SmoothingMode = SmoothingMode.AntiAlias;
                    FillOval(star, Color.FromArgb(25, Gold), 0, 0, 30, 30);
                    FillOval(star, Color.FromArgb(34, Gold), 5, 5, 20, 20);
                    FillShape(star, Gold, new PointF(15, 2), new PointF(17.2f, 12.8f),
                        new PointF(28, 15), new PointF(17.2f, 17.2f), new PointF(15, 28),
                        new PointF(12.8f, 17.2f), new PointF(2, 15), new PointF(12.8f, 12.8f));
                    FillOval(star, Snow, 13, 13, 4, 4);
                }
            }
            float size = 28f * scale * pulse;
            g.DrawImage(glimmer, x - size / 2f, y - size / 2f, size, size);
        }

        private static void IcingCuff(Graphics g, float x, float y, float width, float height)
        {
            using (var pen = RoundedPen(Snow, 2.45f))
                g.DrawBezier(pen, x - width, y, x - width / 3f, y + height * 2f,
                    x + width / 3f, y - height * 2f, x + width, y);
        }

        private static void Limb(Graphics g, Color body, Color outline, float width, float x1, float y1, float x2, float y2)
        {
            float dx = x2 - x1;
            float dy = y2 - y1;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            float radius = width / 2f;
            using (var capsule = new GraphicsPath())
            using (var transform = new Matrix(dx / length, dy / length, -dy / length, dx / length, x1, y1))
            {
                capsule.AddArc(-radius, -radius, width, width, 90, 180);
                capsule.AddArc(length - radius, -radius, width, width, 270, 180);
                capsule.CloseFigure();
                capsule.Transform(transform);
                PaintToy(g, capsule, Mix(body, Color.FromArgb(255, 222, 160), 0.57f), body, outline, 1.2f);
            }
        }

        private static void Stroke(Graphics g, Color color, float width, float x1, float y1, float x2, float y2)
        {
            using (var pen = RoundedPen(color, width))
                g.DrawLine(pen, x1, y1, x2, y2);
        }

        private static Pen RoundedPen(Color color, float width)
        {
            return new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        private static void BakedOval(Graphics g, RectangleF bounds, Color light, Color baseColor, Color ink, float width)
        {
            using (var shape = new GraphicsPath())
            {
                shape.AddEllipse(bounds);
                PaintToy(g, shape, light, baseColor, ink, width * 0.65f);
            }
        }

        private static void PaintToy(Graphics g, GraphicsPath shape, Color light, Color body, Color ink, float width)
        {
            RectangleF bounds = shape.GetBounds();
            Color shade = Mix(Mix(body, ink, 0.76f), FrostBounce, 0.21f);
            using (var brush = new LinearGradientBrush(bounds, light, shade, 59f))
            {
                brush.InterpolationColors = new ColorBlend {
                    Colors = new[] { light, body, shade },
                    Positions = new[] { 0f, 0.53f, 1f }
                };
                g.FillPath(brush, shape);
            }

            GraphicsState state = g.Save();
            try
            {
                g.SetClip(shape, CombineMode.Intersect);
                // All pieces share an upper-left warm key and cool reflection from the snow.
                SoftOval(g, new RectangleF(bounds.Left + bounds.Width * 0.07f, bounds.Top + bounds.Height * 0.04f,
                    bounds.Width * 0.66f, bounds.Height * 0.62f), Color.FromArgb(124, light));
                SoftOval(g, new RectangleF(bounds.Left + bounds.Width * 0.46f, bounds.Top + bounds.Height * 0.53f,
                    bounds.Width * 0.53f, bounds.Height * 0.49f), Color.FromArgb(111, FrostBounce));
            }
            finally
            {
                g.Restore(state);
            }
            using (var pen = RoundedPen(Color.FromArgb(145, Mix(ink, FrostBounce, 0.22f)), width))
                g.DrawPath(pen, shape);
        }

        private static void SoftOval(Graphics g, RectangleF bounds, Color center)
        {
            using (var oval = new GraphicsPath())
            {
                oval.AddEllipse(bounds);
                using (var glow = new PathGradientBrush(oval))
                {
                    glow.CenterColor = center;
                    glow.SurroundColors = new[] { Color.FromArgb(0, center) };
                    g.FillPath(glow, oval);
                }
            }
        }

        private static Color Mix(Color a, Color b, float amount)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * amount),
                (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));
        }

        private static void FillOval(Graphics g, Color color, float x, float y, float width, float height)
        {
            using (var brush = new SolidBrush(color))
                g.FillEllipse(brush, x, y, width, height);
        }

        private static void FillShape(Graphics g, Color color, params PointF[] points)
        {
            using (var brush = new SolidBrush(color))
                g.FillPolygon(brush, points);
        }

        private static void FillInk(Graphics g, GraphicsPath shape, Color color, Color outline, float width)
        {
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, shape);
            if (width > 0f)
                using (var pen = RoundedPen(outline, width))
                    g.DrawPath(pen, shape);
        }

        public void Dispose()
        {
            foreach (Bitmap frame in gingerbread)
            {
                if (frame != null)
                    frame.Dispose();
            }
            foreach (Bitmap frame in reindeer)
            {
                if (frame != null)
                    frame.Dispose();
            }
            if (glimmer != null)
                glimmer.Dispose();
            if (shadow != null)
                shadow.Dispose();
        }
    }
}
