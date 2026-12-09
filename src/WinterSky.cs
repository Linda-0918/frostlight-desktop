using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Frostlight
{
    // Aurora, shooting star, and gust adapted from Griswold's shaders and Director (MIT).
    internal sealed class WinterSky : IDisposable
    {
        private const int AuroraWidth = 384;
        private const int AuroraHeight = 96;
        private const float AuroraDuration = 46f;
        private readonly Random random = new Random(Guid.NewGuid().GetHashCode());
        private readonly ImageAttributes meteorAlpha = new ImageAttributes();
        private readonly ColorMatrix meteorColor = new ColorMatrix();
        private Bitmap aurora, meteor;
        private int[] pixels;
        private float auroraTime = AuroraDuration, auroraSample = -1;
        private float gustAge, gustDuration, gustPower;
        private float meteorAge, meteorDuration, meteorLength;
        private PointF meteorOrigin, meteorMotion;
        private bool meteorRequested;

        internal float Wind { get; private set; }
        internal bool Visible { get { return auroraTime < AuroraDuration || meteorAge < meteorDuration || meteorRequested; } }

        internal void RequestAurora() { auroraTime = 0; auroraSample = -1; }
        internal void RequestMeteor() { meteorRequested = true; }

        internal void RequestGust()
        {
            gustAge = 0;
            gustDuration = Between(6, 9);
            gustPower = Between(300, 440) * (random.Next(2) == 0 ? -1 : 1);
        }

        internal void Advance(float delta)
        {
            auroraTime = Math.Min(AuroraDuration, auroraTime + delta);
            meteorAge = Math.Min(meteorDuration, meteorAge + delta);
            gustAge = Math.Min(gustDuration, gustAge + delta);
            Wind = gustAge < gustDuration ? gustPower * (float)Math.Pow(Math.Sin(Math.PI * gustAge / gustDuration), 1.5) : 0;
        }

        internal void Render(Graphics g, Rectangle area, float scale)
        {
            if (area.Width < 2 || area.Height < 2) return;
            if (auroraTime < AuroraDuration)
                DrawAurora(g, area, scale);
            if (meteorRequested)
            {
                meteorRequested = false;
                meteorAge = 0;
                meteorDuration = Between(0.75f, 1.15f);
                meteorLength = Between(170, 260) * scale;
                float speed = Between(900, 1350) * scale;
                float angle = Between(0.22f, 0.5f);
                bool rightward = random.Next(2) == 0;
                meteorOrigin = new PointF(area.Left + area.Width * (rightward ? Between(0.05f, 0.55f) : Between(0.45f, 0.95f)),
                    area.Top + Between(20 * scale, Math.Max(20 * scale, area.Height * 0.28f)));
                meteorMotion = new PointF((float)Math.Cos(angle) * speed * (rightward ? 1 : -1), (float)Math.Sin(angle) * speed);
            }
            if (meteorAge > 0 && meteorAge < meteorDuration)
                DrawMeteor(g, scale);
        }

        private void DrawAurora(Graphics g, Rectangle area, float scale)
        {
            if (aurora == null)
            {
                aurora = new Bitmap(AuroraWidth, AuroraHeight, PixelFormat.Format32bppPArgb);
                pixels = new int[AuroraWidth * AuroraHeight];
            }
            if (auroraTime - auroraSample >= 0.072f)
            {
                auroraSample = auroraTime;
                float t = auroraTime * 0.13f;
                float visibility = Smooth(0, 6, auroraTime) * (1 - Smooth(38, 46, auroraTime));
                for (int column = 0; column < AuroraWidth; column++)
                {
                    float pos = (area.Left + column * area.Width / (float)(AuroraWidth - 1)) / scale;
                    float x = pos * 0.0042f;
                    float a = Sin(x * 2.1f + t * 1.7f + Sin(x * 0.7f - t) * 1.6f);
                    float b = Sin(x * 4.3f - t * 2.3f + Sin(x * 1.9f + t * 0.6f) * 1.1f);
                    float rays = 0.62f + 0.38f * Sin(pos * 0.105f + Sin(pos * 0.031f + t * 3f) * 4f);
                    float border = 0.38f + 0.50f * (0.5f + 0.25f * a + 0.25f * b);
                    for (int row = 0; row < AuroraHeight; row++)
                    {
                        float y = row / (float)(AuroraHeight - 1);
                        float above = Math.Max(border - y, 0);
                        float intensity = (1 - Smooth(border - 0.03f, border + 0.05f, y))
                            * (float)Math.Exp(-above * 3.4f) * Smooth(0, 0.05f, y) * rays * visibility * 0.54f;
                        float violet = Smooth(0.05f, 0.85f, above / border + 0.18f * b);
                        pixels[row * AuroraWidth + column] = Premultiply(intensity,
                            0.12f + 0.44f * violet, 1 - 0.74f * violet, 0.50f + 0.50f * violet);
                    }
                }
                Upload(aurora, pixels);
            }
            int height = (int)Math.Min(area.Height * 0.42f, 480 * scale);
            if (height > 0) g.DrawImage(aurora, new Rectangle(area.Left, area.Top, area.Width, height));
        }

        private void DrawMeteor(Graphics g, float scale)
        {
            if (meteor == null) meteor = BakeMeteor();
            float fade = (float)Math.Pow(Math.Sin(Math.PI * meteorAge / meteorDuration), 0.6);
            meteorColor.Matrix33 = fade;
            meteorAlpha.SetColorMatrix(meteorColor);
            var head = new PointF(meteorOrigin.X + meteorMotion.X * meteorAge, meteorOrigin.Y + meteorMotion.Y * meteorAge);
            GraphicsState state = g.Save();
            g.TranslateTransform(head.X, head.Y);
            g.RotateTransform((float)(Math.Atan2(meteorMotion.Y, meteorMotion.X) * 180 / Math.PI));
            int width = Math.Max(2, (int)meteorLength), height = Math.Max(2, (int)(9 * scale));
            g.DrawImage(meteor, new Rectangle(-(int)(width * 0.93f), -height / 2, width, height),
                0, 0, meteor.Width, meteor.Height, GraphicsUnit.Pixel, meteorAlpha);
            g.Restore(state);
        }

        private static Bitmap BakeMeteor()
        {
            const int width = 256, height = 20;
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            var data = new int[width * height];
            for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                {
                    float x = 2f * column / (width - 1) - 1f, y = 2f * row / (height - 1) - 1f;
                    float along = 0.5f * x + 0.5f;
                    float spread = 0.12f + 0.43f * along;
                    float body = (float)Math.Exp(-(y * y) / (spread * spread)) * along * along * along;
                    float tipX = (x - 0.86f) * 256 / 20;
                    float head = (float)Math.Exp(-(tipX * tipX + y * y) * 2.4f);
                    float intensity = (body * 0.65f + 1.4f * head) * (1 - Smooth(0.90f, 1, Math.Abs(x)));
                    data[row * width + column] = Premultiply(Math.Min(1, intensity), 0.86f, 0.93f, 1);
                }
            Upload(bitmap, data);
            return bitmap;
        }

        private static void Upload(Bitmap bitmap, int[] data)
        {
            BitmapData locked = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(data, 0, locked.Scan0, data.Length); }
            finally { bitmap.UnlockBits(locked); }
        }

        private static int Premultiply(float alpha, float r, float g, float b)
        {
            float a = alpha * 255;
            return (int)a << 24 | (int)(a * r) << 16 | (int)(a * g) << 8 | (int)(a * b);
        }

        private static float Smooth(float start, float end, float x)
        {
            float t = Math.Max(0, Math.Min(1, (x - start) / (end - start)));
            return t * t * (3 - 2 * t);
        }

        private static float Sin(float x) { return (float)Math.Sin(x); }
        private float Between(float low, float high) { return low + (high - low) * (float)random.NextDouble(); }

        public void Dispose()
        {
            if (aurora != null) aurora.Dispose();
            if (meteor != null) meteor.Dispose();
            meteorAlpha.Dispose();
        }
    }
}
