using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Frostlight
{
    // Vector artwork adapted from Griswold by Chris Kearney (MIT).
    // https://github.com/chriskearney/griswold/blob/88bdcfc/Sources/GriswoldKit/Render/ArtPainter.swift
    internal sealed class GriswoldProps : IDisposable
    {
        internal const int ReindeerCount = 5;
        internal const float ReindeerGap = 50;
        internal const float TrainLength = ReindeerCount * ReindeerGap + 150;
        internal const float PresentHalfHeight = 14.5f;
        private const int RasterScale = 3;
        private static readonly Color Gold = Rgb(0xF2C14B);
        private static readonly Color Red = Rgb(0xD4202F);
        private readonly Bitmap[] deer = new Bitmap[2];
        private readonly Bitmap[] presents = new Bitmap[3];
        private readonly ImageAttributes fade = new ImageAttributes();
        private Bitmap sleigh;
        private Bitmap rudolphGlow;
        private Bitmap snowman;
        private Bitmap bareSnowman;
        private Bitmap splat;

        internal void DrawSanta(Graphics g, float lead, float start, float travel, float baseY, float amplitude,
            float scale, float age, int direction)
        {
            float trailing = lead - direction * (ReindeerCount * ReindeerGap + 62) * scale;
            float sleighY = FlightY(trailing, start, travel, baseY, amplitude)
                + (float)Math.Sin(age * 3.1f) * 3f * scale;
            float sleighTilt = FlightTilt(trailing, start, travel, amplitude);
            if (sleigh == null)
            {
                sleigh = Bake(118, 80, DrawSleigh);
                deer[0] = Bake(70, 58, sprite => DrawDeer(sprite, false));
                deer[1] = Bake(70, 58, sprite => DrawDeer(sprite, true));
                rudolphGlow = Bake(46, 46, DrawNose);
            }

            var reins = new PointF[ReindeerCount + 1];
            reins[0] = PosePoint(trailing, sleighY, 27, 0.8f, sleighTilt, scale, direction);
            for (int index = ReindeerCount - 1; index >= 0; index--)
            {
                float x = lead - direction * index * ReindeerGap * scale;
                float y = DeerY(x, start, travel, baseY, amplitude, scale, age, index);
                reins[ReindeerCount - index] =
                    PosePoint(x, y, -5, -5, FlightTilt(x, start, travel, amplitude), scale, direction);
            }
            using (var pen = new Pen(Color.FromArgb(242, 107, 64, 31), 1.1f * scale))
                g.DrawLines(pen, reins);

            for (int index = ReindeerCount - 1; index >= 0; index--)
            {
                float x = lead - direction * index * ReindeerGap * scale;
                float y = DeerY(x, start, travel, baseY, amplitude, scale, age, index);
                float tilt = FlightTilt(x, start, travel, amplitude);
                int pose = (int)(age * 7 + index * 0.5f) % 2;
                DrawSprite(g, deer[pose], 70, 58, x, y, scale, tilt, direction, 1);
            }
            DrawSprite(g, sleigh, 118, 80, trailing, sleighY, scale, sleighTilt, direction, 1);

            PointF nose = PosePoint(lead, DeerY(lead, start, travel, baseY, amplitude, scale, age, 0),
                29.2f, -13.7f, FlightTilt(lead, start, travel, amplitude), scale, direction);
            float pulse = 0.8f + 0.2f * (float)Math.Sin(age * 5f);
            DrawSprite(g, rudolphGlow, 46, 46, nose.X, nose.Y, scale, 0f, 1, pulse);
        }

        internal static PointF SleighDustOrigin(float lead, float start, float travel, float baseY,
            float amplitude, float scale, int direction)
        {
            float x = lead - direction * (ReindeerCount * ReindeerGap + 70) * scale;
            return P(x - direction * 46 * scale, FlightY(x, start, travel, baseY, amplitude) + 14 * scale);
        }

        internal void DrawPresent(Graphics g, float x, float y, float scale, float rotation, int style, float opacity)
        {
            if (presents[style] == null)
            {
                Color box;
                Color ribbon;
                switch (style)
                {
                    case 0: box = Rgb(0xD92B3A); ribbon = Rgb(0xF6C94E); break;
                    case 1: box = Rgb(0x1F8A4C); ribbon = Rgb(0xF23D4F); break;
                    default: box = Rgb(0x2D6CDF); ribbon = Rgb(0xF4F7FB); break;
                }
                presents[style] = Bake(30, 32, sprite => PaintPresent(sprite, box, ribbon));
            }
            DrawSprite(g, presents[style], 30, 32, x, y, scale, rotation, 1, opacity);
        }

        internal void DrawSnowman(Graphics g, float x, float baseline, float scale)
        {
            if (snowman == null)
                snowman = Bake(92, 128, sprite => PaintSnowman(sprite, true));
            DrawSprite(g, snowman, 92, 128, x, baseline - 61 * scale, scale, 0, 1, 1);
        }

        internal void DrawSurpriseSnowman(Graphics g, float x, float baseline, float scaleX, float scaleY,
            float rotation, float opacity, float wave)
        {
            if (bareSnowman == null)
                bareSnowman = Bake(92, 128, sprite => PaintSnowman(sprite, false));
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(x, baseline);
                g.RotateTransform(rotation * 180f / (float)Math.PI);
                g.ScaleTransform(scaleX, scaleY);
                g.TranslateTransform(-46, -125);
                PaintSnowmanArm(g, wave, opacity);
                DrawSprite(g, bareSnowman, 92, 128, 46, 64, 1, 0, 1, opacity);
            }
            finally
            {
                g.Restore(state);
            }
        }

        internal void DrawThrownSnowball(Graphics g, PointF center, float radius)
        {
            Snowball(g, center.X, center.Y, radius);
        }

        internal void DrawSnowSplat(Graphics g, PointF center, float scale, float rotation, float opacity)
        {
            if (splat == null)
                splat = Bake(150, 190, PaintSplat);
            DrawSprite(g, splat, 150, 190, center.X, center.Y + 29 * scale, scale, rotation, 1, opacity * 0.95f);
        }

        private static float DeerY(float x, float start, float travel, float baseY, float amplitude,
            float scale, float age, int index)
        {
            return FlightY(x, start, travel, baseY, amplitude)
                + (float)Math.Sin(age * 6.2f + index * 1.1f) * 3.5f * scale;
        }

        private static float FlightY(float x, float start, float travel, float baseY, float amplitude)
        {
            double progress = Math.Abs(x - start) / Math.Max(1, travel) * Math.PI;
            return baseY + amplitude * (float)(-Math.Sin(progress) + 0.22 * Math.Sin(progress * 5));
        }

        private static float FlightTilt(float x, float start, float travel, float amplitude)
        {
            float difference = FlightY(x + 12, start, travel, 0, amplitude)
                - FlightY(x - 12, start, travel, 0, amplitude);
            return (float)Math.Atan2(difference, 24);
        }

        private static PointF PosePoint(float x, float y, float offsetX, float offsetY, float tilt,
            float scale, int direction)
        {
            float cos = (float)Math.Cos(tilt);
            float sin = (float)Math.Sin(tilt);
            return new PointF(x + scale * (offsetX * direction * cos - offsetY * sin),
                y + scale * (offsetX * direction * sin + offsetY * cos));
        }

        private void DrawSprite(Graphics g, Bitmap sprite, float width, float height, float x, float y,
            float scale, float rotation, int direction, float opacity)
        {
            var bounds = new RectangleF(-width / 2, -height / 2, width, height);
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(x, y);
                g.RotateTransform(rotation * 180f / (float)Math.PI);
                g.ScaleTransform(scale * direction, scale);
                if (opacity >= 1f)
                    g.DrawImage(sprite, bounds);
                else
                {
                    fade.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
                    g.DrawImage(sprite, new[] { bounds.Location, new PointF(bounds.Right, bounds.Top),
                        new PointF(bounds.Left, bounds.Bottom) }, new RectangleF(0, 0, sprite.Width, sprite.Height),
                        GraphicsUnit.Pixel, fade);
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static Bitmap Bake(int width, int height, Action<Graphics> draw)
        {
            var bitmap = new Bitmap(width * RasterScale, height * RasterScale, PixelFormat.Format32bppPArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.ScaleTransform(RasterScale, RasterScale);
                draw(graphics);
            }
            return bitmap;
        }

        private static void DrawDeer(Graphics g, bool gathered)
        {
            Color coat = Rgb(0x9A6434);
            Color darker = Rgb(0x6F4522);
            Color hoof = Rgb(0x2E1D12);
            if (gathered)
            {
                Leg(g, darker, hoof, 2.6f, 41, 37, 45, 46, 39, 50);
                Leg(g, darker, hoof, 2.6f, 22, 37, 29, 45, 25, 51);
            }
            else
            {
                Leg(g, darker, hoof, 2.6f, 41, 37, 50, 46, 57, 48);
                Leg(g, darker, hoof, 2.6f, 21, 37, 14, 46, 8, 51);
            }

            Oval(g, 13.2f, 28.5f, 3.2f, 2.4f, Rgb(0xF6EFE4));
            using (var body = new GraphicsPath())
            {
                body.AddEllipse(14, 23.5f, 32, 17);
                Gradient(g, body, P(30, 23), P(30, 41), Rgb(0xA9703C), coat, Rgb(0xC69862));
            }

            if (gathered)
            {
                Leg(g, coat, hoof, 2.9f, 43, 37, 49, 45, 44, 51);
                Leg(g, coat, hoof, 2.9f, 19, 37, 25, 46, 20, 52);
            }
            else
            {
                Leg(g, coat, hoof, 2.9f, 43, 36, 54, 43, 62, 42);
                Leg(g, coat, hoof, 2.9f, 18, 36, 10, 43, 3, 46);
            }
            using (var neck = new GraphicsPath())
            {
                Quadratic(neck, P(39, 27), P(43, 17), P(50.5f, 12.5f));
                neck.AddLine(P(50.5f, 12.5f), P(56, 17.5f));
                Quadratic(neck, P(56, 17.5f), P(51, 27), P(47, 35));
                neck.CloseFigure();
                Fill(g, neck, coat);
            }
            Oval(g, 46.5f, 30.5f, 3.4f, 5.2f, Color.FromArgb(230, Rgb(0xE9D9C0)), 0.35f);
            Antler(g, 2.6f, Rgb(0xA88455));
            Antler(g, 0, Rgb(0xD9B880));
            Oval(g, 49.6f, 11.2f, 3.4f, 1.7f, darker, -0.5f);
            Oval(g, 55, 14.2f, 6.8f, 4.7f, coat, 0.18f);
            Oval(g, 60.6f, 15.8f, 4.2f, 3.1f, Rgb(0xB47C48), 0.2f);
            Oval(g, 64.2f, 15.3f, 1.8f, 1.6f, hoof);
            Oval(g, 56.6f, 12.8f, 0.95f, 1.05f, Rgb(0x160E08));
            Oval(g, 56.9f, 12.5f, 0.32f, 0.32f, Color.White);
            Stroke(g, Red, 2.2f, P(40.5f, 26), P(47.5f, 34.5f));
            Stroke(g, Red, 2, P(30, 23.8f), P(30, 40.2f));
            Oval(g, 45.6f, 33.4f, 1.5f, 1.5f, Rgb(0xF6C94E));
            Oval(g, 30, 24.2f, 1.2f, 1.2f, Rgb(0xF6C94E));
        }

        private static void Leg(Graphics g, Color coat, Color hoof, float width, float x, float y,
            float kneeX, float kneeY, float hoofX, float hoofY)
        {
            Stroke(g, coat, width, P(x, y), P(kneeX, kneeY), P(hoofX, hoofY));
            Oval(g, hoofX, hoofY, width < 2.8f ? 1.9f : 2, width < 2.8f ? 1.6f : 1.7f, hoof);
        }

        private static void Antler(Graphics g, float dx, Color color)
        {
            Stroke(g, color, 1.5f, P(52 + dx, 10.5f), P(50 + dx, 5), P(45.5f + dx, 1.6f));
            Stroke(g, color, 1.3f, P(50.3f + dx, 5.6f), P(53.6f + dx, 2));
            Stroke(g, color, 1.3f, P(48.3f + dx, 3.6f), P(44 + dx, 5.4f));
        }

        private static void DrawNose(Graphics g)
        {
            using (var halo = new GraphicsPath())
            {
                halo.AddEllipse(2, 2, 42, 42);
                using (var brush = new PathGradientBrush(halo))
                {
                    brush.CenterColor = Color.FromArgb(105, 255, 30, 26);
                    brush.SurroundColors = new[] { Color.FromArgb(0, 255, 30, 26) };
                    g.FillPath(brush, halo);
                }
            }
            Oval(g, 23, 23, 2.6f, 2.6f, Rgb(0xFF382E));
        }

        private static void DrawSleigh(Graphics g)
        {
            g.TranslateTransform(0, 9);
            Round(g, 17, -3, 9, 9, 1.2f, Rgb(0x2D6CDF));
            Round(g, 30, -6, 10, 10, 1.2f, Rgb(0x1F8A4C));
            Stroke(g, Gold, 1.4f, P(35, -6), P(35, 4));
            using (var sack = new GraphicsPath())
            {
                sack.AddEllipse(14, 2, 32, 34);
                Gradient(g, sack, P(20, 4), P(42, 36), Rgb(0xA87442), Rgb(0x764B27));
            }
            Stroke(g, Rgb(0x5A381B), 1.6f, P(24, 6), P(37, 5));

            Oval(g, 58, 28, 12.5f, 14, Red);
            Round(g, 46, 31, 24, 4, 1, Rgb(0x1E1B1B));
            Round(g, 61, 30.2f, 5.6f, 5.6f, 1, Gold);
            Oval(g, 62, 10.5f, 6.3f, 6.3f, Rgb(0xF6CCAA));
            Oval(g, 66.2f, 11.6f, 1.5f, 1.4f, Rgb(0xEB9E8A));
            Oval(g, 64.6f, 9.2f, 0.85f, 0.95f, Rgb(0x1A1412));
            Oval(g, 63.6f, 16.6f, 6.6f, 5.4f, Color.White);
            Oval(g, 58.4f, 13.2f, 2.8f, 4.6f, Color.White);
            Oval(g, 66.4f, 13.6f, 2.9f, 1.5f, Rgb(0xF4F7FB));
            using (var hat = new GraphicsPath())
            {
                hat.AddBezier(P(55.6f, 6.6f), P(56, -3.4f), P(47, -4.6f), P(44.5f, 3.6f));
                hat.AddBezier(P(44.5f, 3.6f), P(52, 0.2f), P(63, -2.2f), P(68.6f, 6.4f));
                hat.CloseFigure();
                Fill(g, hat, Red);
            }
            Round(g, 54.6f, 4.6f, 15, 3.6f, 1.8f, Color.White);
            Oval(g, 44.6f, 4.2f, 2.7f, 2.7f, Color.White);
            Stroke(g, Color.White, 2.4f, P(62, 21), P(62.4f, 31));

            using (var body = new GraphicsPath())
            {
                body.AddBezier(P(9, 20), P(15, 28), P(14, 43), P(22, 51));
                body.AddLine(P(22, 51), P(76, 51));
                body.AddBezier(P(76, 51), P(92, 51), P(101, 41), P(101, 28));
                body.AddBezier(P(101, 28), P(101, 21.5f), P(93, 21.5f), P(93, 27.5f));
                body.AddBezier(P(93, 27.5f), P(93, 34), P(86, 38.5f), P(78, 38.5f));
                body.AddLine(P(78, 38.5f), P(34, 38.5f));
                body.AddBezier(P(34, 38.5f), P(25, 38.5f), P(20, 29), P(16.5f, 19));
                body.CloseFigure();
                Gradient(g, body, P(50, 20), P(50, 52), Rgb(0xE82F40), Rgb(0xA81422));
                using (var pen = new Pen(Gold, 1.5f))
                    g.DrawPath(pen, body);
            }
            using (var pen = new Pen(Color.FromArgb(230, Gold), 1.2f))
                g.DrawBezier(pen, P(28, 46), P(48, 47.5f), P(74, 48), P(86, 41));
            Oval(g, 56, 44.6f, 1.6f, 1.6f, Gold);

            Stroke(g, Rgb(0xBE1A29), 6, P(60, 24), P(70, 31), P(80, 31.5f));
            Oval(g, 81.4f, 31.6f, 3.3f, 3.5f, Color.White);
            Oval(g, 85, 31.8f, 2.7f, 2.6f, Rgb(0x1E4D33));
            Stroke(g, Rgb(0xB88622), 2, P(28, 51), P(26, 61));
            Stroke(g, Rgb(0xB88622), 2, P(70, 51), P(72, 61));
            using (var runners = new GraphicsPath())
            using (var pen = new Pen(Gold, 2.6f))
            {
                runners.AddBezier(P(5, 54.5f), P(1.5f, 56), P(3, 61.5f), P(9, 61.5f));
                runners.AddLine(P(9, 61.5f), P(90, 61.5f));
                runners.AddBezier(P(90, 61.5f), P(102, 61.5f), P(110, 54), P(108, 46));
                runners.AddBezier(P(108, 46), P(106.5f, 40.5f), P(99.5f, 41), P(100.5f, 45.5f));
                g.DrawPath(pen, runners);
            }
        }

        private static void PaintPresent(Graphics g, Color box, Color ribbon)
        {
            Oval(g, 10.6f, 5.6f, 4.8f, 3.2f, ribbon, 0.42f);
            Oval(g, 19.4f, 5.6f, 4.8f, 3.2f, ribbon, -0.42f);
            Oval(g, 10.8f, 5.8f, 2.2f, 1.2f, Color.FromArgb(46, Color.Black), 0.42f);
            Oval(g, 19.2f, 5.8f, 2.2f, 1.2f, Color.FromArgb(46, Color.Black), -0.42f);
            Round(g, 3, 12, 24, 18.5f, 2, box);
            Round(g, 19, 12, 8, 18.5f, 2, Color.FromArgb(41, Color.Black));
            Round(g, 13, 12, 4, 18.5f, 0, ribbon);
            Round(g, 1.5f, 8, 27, 5.8f, 1.6f, box);
            Round(g, 1.5f, 8, 27, 2.2f, 1.2f, Color.FromArgb(56, Color.White));
            Round(g, 1.5f, 12.4f, 27, 1.4f, 0.6f, Color.FromArgb(46, Color.Black));
            Round(g, 12.6f, 8, 4.8f, 5.8f, 0, ribbon);
            Oval(g, 15, 7.2f, 2.3f, 2.1f, ribbon);
            Oval(g, 15, 7.2f, 1.1f, 1.0f, Color.FromArgb(36, Color.Black));
        }

        private static void PaintSnowman(Graphics g, bool showArm)
        {
            Color twig = Rgb(0x6B4423);
            Color coal = Rgb(0x1C1C22);
            Stroke(g, twig, 2.4f, P(29, 60), P(9, 46));
            Stroke(g, twig, 1.6f, P(15, 50.2f), P(11, 41));
            Stroke(g, twig, 1.6f, P(13, 48.8f), P(5, 51));
            if (showArm)
                PaintSnowmanArm(g, 0, 1);
            Snowball(g, 46, 96, 29);
            Snowball(g, 46, 61, 20.5f);
            Snowball(g, 46, 34, 14.5f);

            using (var scarf = new GraphicsPath())
            {
                Quadratic(scarf, P(32.5f, 42.5f), P(46, 51), P(59.5f, 42.5f));
                scarf.AddLine(P(59.5f, 42.5f), P(58.5f, 48.5f));
                Quadratic(scarf, P(58.5f, 48.5f), P(46, 57), P(33.5f, 48.5f));
                scarf.CloseFigure();
                Fill(g, scarf, Red);
            }
            Polygon(g, Red, P(36, 49), P(43, 51), P(40, 69), P(32.5f, 67));
            Color white = Color.FromArgb(230, Color.White);
            Stroke(g, white, 1.6f, P(34.6f, 59), P(41.6f, 61));
            Stroke(g, white, 1.6f, P(33.4f, 64), P(40.6f, 66));
            foreach (int y in new[] { 62, 71, 88, 98 })
                Oval(g, 46, y, 2.2f, 2.2f, coal);

            Oval(g, 41, 30, 1.9f, 2.1f, coal);
            Oval(g, 51, 30, 1.9f, 2.1f, coal);
            foreach (PointF smile in new[] { P(39.5f, 38.4f), P(42.6f, 40.4f), P(46, 41.1f),
                P(49.4f, 40.4f), P(52.5f, 38.4f) })
                Oval(g, smile.X, smile.Y, 1.05f, 1.05f, coal);
            Polygon(g, Rgb(0xF58A1F), P(45, 32.6f), P(62, 36), P(45.4f, 37.4f));

            GraphicsState state = g.Save();
            g.TranslateTransform(46, 21.5f);
            g.RotateTransform(-0.14f * 180f / (float)Math.PI);
            Round(g, -15, -1.6f, 30, 3.6f, 1.6f, coal);
            Round(g, -10, -18.5f, 20, 18, 1.6f, coal);
            Round(g, -10, -6.6f, 20, 4.4f, 0, Red);
            Round(g, -8.4f, -17.2f, 3, 9.6f, 1.2f, Color.FromArgb(41, Color.White));
            g.Restore(state);
        }

        private static void PaintSnowmanArm(Graphics g, float wave, float opacity)
        {
            Color twig = Color.FromArgb((int)(255 * opacity), Rgb(0x6B4423));
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(63, 60);
                if (wave != 0)
                    g.RotateTransform(wave);
                Stroke(g, twig, 2.4f, P(0, 0), P(21, -20));
                Stroke(g, twig, 1.6f, P(15, -14.4f), P(22, -11));
                Stroke(g, twig, 1.6f, P(17, -16.4f), P(17, -25));
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static void PaintSplat(Graphics g)
        {
            ulong state = 0xC0FFEE;
            using (var pool = new GraphicsPath())
            {
                pool.AddEllipse(-50, -60, 250, 250);
                using (var color = new PathGradientBrush(pool))
                {
                    color.CenterPoint = P(67, 56);
                    color.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { Rgb(0xD3E1F2), Rgb(0xF2F7FD), Color.White },
                        Positions = new[] { 0f, 0.5f, 1f }
                    };
                    g.FillEllipse(color, 45, 38, 60, 56);
                    for (int i = 0; i < 22; i++)
                    {
                        double angle = i * Math.PI * 2 / 22 + SplatRange(ref state, -0.14f, 0.14f);
                        PointF p = SplatPoint(angle, SplatRange(ref state, 24, 36));
                        float r = SplatRange(ref state, 5, 11);
                        g.FillEllipse(color, p.X - r, p.Y - r, 2 * r, 2 * r);
                    }
                    for (int i = 0; i < 15; i++)
                    {
                        double angle = i * Math.PI * 2 / 15 + SplatRange(ref state, -0.18f, 0.18f);
                        float inner = SplatRange(ref state, 22, 30);
                        float outer = SplatRange(ref state, 42, 60);
                        float spread = SplatRange(ref state, 0.08f, 0.16f);
                        g.FillPolygon(color, new[] { SplatPoint(angle - spread, inner),
                            SplatPoint(angle, outer, 0.92f), SplatPoint(angle + spread, inner) });
                    }
                    for (int i = 0; i < 11; i++)
                    {
                        double angle = i * Math.PI * 2 / 11 + SplatRange(ref state, -0.2f, 0.2f);
                        PointF p = SplatPoint(angle, SplatRange(ref state, 50, 68), 0.9f);
                        float r = SplatRange(ref state, 2.2f, 5f);
                        g.FillEllipse(color, p.X - r, p.Y - r, 2 * r, 2.3f * r);
                    }
                    const float start = 82;
                    foreach (int x in new[] { 57, 71, 88 })
                    {
                        float length = SplatRange(ref state, 30, 86);
                        float top = SplatRange(ref state, 4.5f, 7);
                        float tip = top * 0.42f;
                        float end = start + length;
                        using (var drip = new GraphicsPath())
                        {
                            Quadratic(drip, P(x - top, start), P(x - tip, start + length * 0.35f), P(x - tip, end));
                            drip.AddLine(P(x - tip, end), P(x + tip, end));
                            Quadratic(drip, P(x + tip, end), P(x + tip, start + length * 0.35f), P(x + top, start));
                            drip.CloseFigure();
                            g.FillPath(color, drip);
                        }
                        float drop = tip * 1.9f;
                        g.FillEllipse(color, x - drop, end - drop * 0.8f, 2 * drop, 2.4f * drop);
                    }
                }
            }
        }

        private static PointF SplatPoint(double angle, float distance, float height = 1)
        {
            return P(75 + (float)Math.Cos(angle) * distance, 66 + (float)Math.Sin(angle) * distance * height);
        }

        private static float SplatRange(ref ulong state, float low, float high)
        {
            state ^= state >> 12;
            state ^= state << 25;
            state ^= state >> 27;
            ulong value = unchecked(state * 0x2545F4914F6CDD1DUL);
            return low + (high - low) * ((value >> 40) / 16777216f);
        }

        private static void Snowball(Graphics g, float x, float y, float radius)
        {
            using (var oval = new GraphicsPath())
            {
                oval.AddEllipse(x - radius, y - radius, radius * 2, radius * 2);
                Color shade = Rgb(0xC9D9EC);
                using (var brush = new PathGradientBrush(oval))
                {
                    brush.CenterPoint = P(x - radius * 0.32f, y - radius * 0.36f);
                    brush.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { shade, Rgb(0xF1F6FC), Color.White },
                        Positions = new[] { 0f, 0.45f, 1f }
                    };
                    g.FillPath(brush, oval);
                }
                using (var pen = new Pen(Color.FromArgb(191, Rgb(0x9DB4CF)), 0.8f))
                    g.DrawPath(pen, oval);
            }
        }

        private static void Gradient(Graphics g, GraphicsPath path, PointF from, PointF to, params Color[] colors)
        {
            // A slightly extended gradient covers the entire illustration without the GDI+ edge wrap.
            var start = P(from.X - (to.X - from.X) * 0.25f, from.Y - (to.Y - from.Y) * 0.25f);
            var end = P(to.X + (to.X - from.X) * 0.25f, to.Y + (to.Y - from.Y) * 0.25f);
            float[] positions = colors.Length == 2
                ? new[] { 0f, 1f / 6f, 5f / 6f, 1f }
                : new[] { 0f, 1f / 6f, 0.5f, 5f / 6f, 1f };
            Color[] stops = colors.Length == 2
                ? new[] { colors[0], colors[0], colors[1], colors[1] }
                : new[] { colors[0], colors[0], colors[1], colors[2], colors[2] };
            using (var brush = new LinearGradientBrush(start, end, stops[0], stops[stops.Length - 1]))
            {
                brush.InterpolationColors = new ColorBlend { Colors = stops, Positions = positions };
                g.FillPath(brush, path);
            }
        }

        private static Color Rgb(int color)
        {
            return Color.FromArgb(unchecked((int)0xFF000000) | color);
        }

        private static PointF P(float x, float y) { return new PointF(x, y); }

        private static void Fill(Graphics g, GraphicsPath path, Color color)
        {
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        private static void Polygon(Graphics g, Color color, params PointF[] points)
        {
            using (var brush = new SolidBrush(color))
                g.FillPolygon(brush, points);
        }

        private static void Stroke(Graphics g, Color color, float width, params PointF[] points)
        {
            using (var pen = new Pen(color, width))
                g.DrawLines(pen, points);
        }

        private static void Quadratic(GraphicsPath path, PointF start, PointF control, PointF end)
        {
            path.AddBezier(start, P(start.X + (control.X - start.X) * 2 / 3, start.Y + (control.Y - start.Y) * 2 / 3),
                P(end.X + (control.X - end.X) * 2 / 3, end.Y + (control.Y - end.Y) * 2 / 3), end);
        }

        private static void Oval(Graphics g, float x, float y, float rx, float ry, Color color, float rotation = 0)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(x - rx, y - ry, 2 * rx, 2 * ry);
                if (rotation != 0)
                    using (var matrix = new Matrix())
                    {
                        matrix.RotateAt(rotation * 180f / (float)Math.PI, P(x, y));
                        path.Transform(matrix);
                    }
                Fill(g, path, color);
            }
        }

        private static void Round(Graphics g, float x, float y, float width, float height, float radius, Color color)
        {
            using (var path = new GraphicsPath())
            {
                if (radius == 0)
                    path.AddRectangle(new RectangleF(x, y, width, height));
                else
                {
                    float diameter = Math.Min(2 * radius, Math.Min(width, height));
                    path.AddArc(x, y, diameter, diameter, 180, 90);
                    path.AddArc(x + width - diameter, y, diameter, diameter, 270, 90);
                    path.AddArc(x + width - diameter, y + height - diameter, diameter, diameter, 0, 90);
                    path.AddArc(x, y + height - diameter, diameter, diameter, 90, 90);
                    path.CloseFigure();
                }
                Fill(g, path, color);
            }
        }

        public void Dispose()
        {
            if (sleigh != null)
                sleigh.Dispose();
            if (rudolphGlow != null)
                rudolphGlow.Dispose();
            if (snowman != null)
                snowman.Dispose();
            if (bareSnowman != null)
                bareSnowman.Dispose();
            if (splat != null)
                splat.Dispose();
            foreach (Bitmap pose in deer)
                if (pose != null)
                    pose.Dispose();
            foreach (Bitmap present in presents)
                if (present != null)
                    present.Dispose();
            fade.Dispose();
        }
    }
}
