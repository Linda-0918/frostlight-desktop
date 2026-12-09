using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Frostlight
{
    // Frost growth, ice needles and the wipe mask are adapted from Griswold (MIT).
    internal sealed class EdgeFrost : IDisposable
    {
        private const float Duration = 52f;
        private const float MeltStart = Duration - 9f;
        private const float MaskCell = 12f;
        private const float BrushRadius = 48f;
        private const int RasterBudget = 180000;
        private readonly List<Band> bands = new List<Band>(4);
        private float age = Duration;
        private float untilRefresh;
        private float paintedGrowth;
        private Rectangle viewport;
        private float pointScale;
        private PointF? previousPointer;
        private float[] wipeMask;
        private int maskWidth, maskHeight;
        private bool hasWipe;
        private Rectangle wipeChanges;

        internal void Request()
        {
            age = 0f;
            untilRefresh = 0f;
            paintedGrowth = 0f;
            previousPointer = null;
            hasWipe = false;
            wipeChanges = viewport;
            if (wipeMask != null)
                Array.Clear(wipeMask, 0, wipeMask.Length);
        }

        internal void Render(Graphics g, Rectangle workArea, Point cursor, float delta, float scale)
        {
            if (age >= Duration)
                return;
            delta = Math.Max(0f, delta);
            age = Math.Min(Duration, age + delta);
            if (age >= Duration)
            {
                DisposeBands();
                return;
            }
            float growth = SmoothStep(0f, 10f, age) * (1f - SmoothStep(MeltStart, Duration, age));
            if (workArea.Width < 8 || workArea.Height < 8 || growth < 0.001f)
                return;

            scale = Math.Max(0.5f, scale);
            if (workArea != viewport || pointScale != scale || bands.Count == 0)
                CreateBands(workArea, scale);

            UpdateWipe(cursor, delta);
            untilRefresh -= delta;
            bool growthChanged = Math.Abs(growth - paintedGrowth) >= 0.01f || (growth == 1f && paintedGrowth != 1f);
            if (untilRefresh <= 0f && (growthChanged || !wipeChanges.IsEmpty))
            {
                foreach (Band band in bands)
                    if (growthChanged || band.Intersects(wipeChanges))
                        band.Rasterize(growthChanged ? growth : paintedGrowth, hasWipe ? wipeMask : null);
                untilRefresh = 0.075f;
                if (growthChanged)
                    paintedGrowth = growth;
                wipeChanges = Rectangle.Empty;
            }

            foreach (Band band in bands)
                band.Draw(g);
        }

        private void CreateBands(Rectangle workArea, float scale)
        {
            DisposeBands();
            viewport = workArea;
            pointScale = scale;
            float width = workArea.Width / scale;
            float height = workArea.Height / scale;
            maskWidth = (int)Math.Ceiling(width / MaskCell);
            maskHeight = (int)Math.Ceiling(height / MaskCell);
            wipeMask = new float[maskWidth * maskHeight];
            wipeChanges = workArea;
            paintedGrowth = 0f;
            untilRefresh = 0f;
            int depth = (int)Math.Ceiling(Math.Min(workArea.Width, workArea.Height) * 0.21f);
            int middleHeight = workArea.Height - 2 * depth;
            float footprint = (workArea.Width + (float)middleHeight) * 2f * depth;
            float stride = Math.Max(1.5f, (float)Math.Sqrt(footprint / RasterBudget));
            bands.Add(new Band(new Rectangle(workArea.Left, workArea.Top, workArea.Width, depth), this, stride));
            bands.Add(new Band(new Rectangle(workArea.Left, workArea.Bottom - depth, workArea.Width, depth), this, stride));
            bands.Add(new Band(new Rectangle(workArea.Left, workArea.Top + depth, depth, middleHeight), this, stride));
            bands.Add(new Band(new Rectangle(workArea.Right - depth, workArea.Top + depth, depth, middleHeight), this, stride));
        }

        private void UpdateWipe(Point cursor, float delta)
        {
            if (hasWipe && delta > 0f)
            {
                hasWipe = false;
                float regrow = 0.085f * delta;
                for (int i = 0; i < wipeMask.Length; i++)
                {
                    if (wipeMask[i] == 0f)
                        continue;
                    wipeMask[i] = Math.Max(0f, wipeMask[i] - regrow);
                    hasWipe |= wipeMask[i] > 0f;
                    MarkWipeChange(i % maskWidth, i / maskWidth);
                }
            }

            float x = (cursor.X - viewport.Left) / pointScale;
            float y = (cursor.Y - viewport.Top) / pointScale;
            float width = viewport.Width / pointScale;
            float height = viewport.Height / pointScale;
            if (cursor == new Point(-1, -1) || x < -40f || y < -40f || x > width + 40f || y > height + 40f)
            {
                previousPointer = null;
                return;
            }

            var point = new PointF(x, y);
            PointF from = previousPointer ?? point;
            previousPointer = point;
            float dx = x - from.X, dy = y - from.Y;
            float distance = (float)Math.Sqrt(dx * dx + dy * dy);
            if (distance >= 600f)
                return;

            float band = Math.Min(width, height) * 0.21f + BrushRadius;
            if (Math.Min(x, from.X) > band && Math.Max(x, from.X) < width - band
                && Math.Min(y, from.Y) > band && Math.Max(y, from.Y) < height - band)
                return;

            int steps = Math.Max(1, (int)(distance / MaskCell));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Stamp(from.X + t * dx, from.Y + t * dy);
            }
        }

        private void Stamp(float px, float py)
        {
            int left = Math.Max(0, (int)((px - BrushRadius) / MaskCell));
            int right = Math.Min(maskWidth - 1, (int)((px + BrushRadius) / MaskCell));
            int top = Math.Max(0, (int)((py - BrushRadius) / MaskCell));
            int bottom = Math.Min(maskHeight - 1, (int)((py + BrushRadius) / MaskCell));
            for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    float dx = (x + 0.5f) * MaskCell - px;
                    float dy = (y + 0.5f) * MaskCell - py;
                    float strength = 1f - SmoothStep(BrushRadius * 0.55f, BrushRadius, (float)Math.Sqrt(dx * dx + dy * dy));
                    int index = y * maskWidth + x;
                    if (strength <= wipeMask[index])
                        continue;
                    wipeMask[index] = strength;
                    MarkWipeChange(x, y);
                    hasWipe = true;
                }
        }

        private void MarkWipeChange(int x, int y)
        {
            // A sample affects neighboring pixels through the bilinear mask filter.
            float cell = MaskCell * pointScale;
            int left = viewport.Left + (int)Math.Floor((x - 0.5f) * cell);
            int top = viewport.Top + (int)Math.Floor((y - 0.5f) * cell);
            int size = (int)Math.Ceiling(2f * cell) + 2;
            Rectangle changed = new Rectangle(left, top, size, size);
            wipeChanges = wipeChanges.IsEmpty ? changed : Rectangle.Union(wipeChanges, changed);
        }

        private void DisposeBands()
        {
            foreach (Band band in bands)
                band.Dispose();
            bands.Clear();
            wipeMask = null;
            wipeChanges = Rectangle.Empty;
            previousPointer = null;
            hasWipe = false;
        }

        public void Dispose()
        {
            age = Duration;
            DisposeBands();
        }

        private sealed class Band : IDisposable
        {
            private readonly Rectangle bounds;
            private readonly Bitmap image;
            private readonly Bitmap scaledImage;
            private readonly Graphics scaler;
            private readonly Field[] field;
            private readonly Fraction[] maskX, maskY;
            private readonly float[] sampleX, sampleY, edgeX, edgeY;
            private readonly float shortSide;
            private readonly byte[] row;

            internal Band(Rectangle bounds, EdgeFrost scene, float stride)
            {
                this.bounds = bounds;
                var viewport = scene.viewport;
                float scale = scene.pointScale;
                int width = (int)Math.Ceiling(bounds.Width / stride);
                int height = (int)Math.Ceiling(bounds.Height / stride);
                float viewWidth = viewport.Width / scale, viewHeight = viewport.Height / scale;
                float stepX = bounds.Width / (scale * width), stepY = bounds.Height / (scale * height);
                float left = (bounds.Left - viewport.Left) / scale, top = (bounds.Top - viewport.Top) / scale;

                field = new Field[width * height];
                maskX = new Fraction[width];
                maskY = new Fraction[height];
                sampleX = new float[width];
                sampleY = new float[height];
                edgeX = new float[width];
                edgeY = new float[height];
                shortSide = Math.Min(viewWidth, viewHeight);
                row = new byte[width * 4];
                for (int x = 0; x < width; x++)
                {
                    float px = left + (x + 0.5f) * stepX;
                    sampleX[x] = px;
                    edgeX[x] = Math.Min(px, viewWidth - px);
                    maskX[x] = new Fraction(px / MaskCell, scene.maskWidth, 1);
                }
                for (int y = 0; y < height; y++)
                {
                    float py = top + (y + 0.5f) * stepY;
                    sampleY[y] = py;
                    edgeY[y] = Math.Min(py, viewHeight - py);
                    maskY[y] = new Fraction(py / MaskCell, scene.maskHeight, scene.maskWidth);
                }
                image = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                scaledImage = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
                scaler = Graphics.FromImage(scaledImage);
                scaler.CompositingMode = CompositingMode.SourceCopy;
                scaler.InterpolationMode = InterpolationMode.Bilinear;
                scaler.PixelOffsetMode = PixelOffsetMode.HighQuality;
            }

            internal void Rasterize(float growth, float[] mask)
            {
                int width = image.Width, height = image.Height;
                // Shade expensive crystal noise only when the leading edge can reach a sample.
                float maxReach = Math.Max(1f, shortSide * 0.105f * 1.55f * growth) * 1.225f;
                BitmapData data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly,
                    PixelFormat.Format32bppPArgb);
                try
                {
                    for (int y = 0; y < height; y++)
                    {
                        Fraction my = maskY[y];
                        for (int x = 0; x < width; x++)
                        {
                            int channel = x * 4;
                            float edge = Math.Min(edgeX[x], edgeY[y]);
                            if (edge > maxReach)
                            {
                                row[channel] = row[channel + 1] = row[channel + 2] = row[channel + 3] = 0;
                                continue;
                            }

                            int index = y * width + x;
                            Field ice = field[index];
                            if (ice.Reach == 0f)
                            {
                                ice = new Field(sampleX[x], sampleY[y], shortSide);
                                field[index] = ice;
                            }
                            float cover = SmoothStep(0f, 0.55f, 1f + ice.EdgeNoise - edge / Math.Max(1f, ice.Reach * growth));
                            float alpha = cover * Math.Max(0f, Math.Min(0.9f, ice.Haze + cover * ice.Texture));
                            if (mask != null && alpha > 0f)
                            {
                                Fraction mx = maskX[x];
                                float upper = Mix(mask[my.Lo + mx.Lo], mask[my.Lo + mx.Hi], mx.T);
                                float lower = Mix(mask[my.Hi + mx.Lo], mask[my.Hi + mx.Hi], mx.T);
                                alpha *= 1f - Mix(upper, lower, my.T);
                            }
                            row[channel] = (byte)(255f * alpha + 0.5f);
                            row[channel + 1] = (byte)(ice.Green * alpha + 0.5f);
                            row[channel + 2] = (byte)(ice.Red * alpha + 0.5f);
                            row[channel + 3] = row[channel];
                        }
                        Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
                    }
                }
                finally
                {
                    image.UnlockBits(data);
                }
                scaler.DrawImage(image, new Rectangle(Point.Empty, bounds.Size), 0, 0, width, height, GraphicsUnit.Pixel);
            }

            internal void Draw(Graphics g)
            {
                g.DrawImageUnscaled(scaledImage, bounds.Location);
            }

            internal bool Intersects(Rectangle region)
            {
                return bounds.IntersectsWith(region);
            }

            public void Dispose()
            {
                scaler.Dispose();
                scaledImage.Dispose();
                image.Dispose();
            }
        }

        private struct Fraction
        {
            internal readonly int Lo, Hi;
            internal readonly float T;

            internal Fraction(float cell, int length, int stride)
            {
                float value = Math.Max(0f, Math.Min(length - 1f, cell - 0.5f));
                int index = (int)value;
                Lo = index * stride;
                Hi = Math.Min(index + 1, length - 1) * stride;
                T = value - index;
            }
        }

        private struct Field
        {
            private static readonly float[] AlongX = new float[3];
            private static readonly float[] AlongY = new float[3];
            internal readonly float Reach, EdgeNoise, Haze, Texture;
            internal readonly byte Red, Green;

            static Field()
            {
                for (int i = 0; i < AlongX.Length; i++)
                {
                    double angle = Math.PI / 3.0 * i + 0.35;
                    AlongX[i] = (float)Math.Cos(angle);
                    AlongY[i] = (float)Math.Sin(angle);
                }
            }

            internal Field(float x, float y, float shortSide)
            {
                float lobes = FractalNoise(x * 0.0096f + 3.1f, y * 0.0096f + 3.1f);
                float fine = FractalNoise(x * 0.084f + 11f, y * 0.084f + 11f);
                Reach = shortSide * 0.105f * (0.55f + lobes);
                EdgeNoise = (fine - 0.5f) * 0.45f;
                float needles = 0f;
                for (int i = 0; i < AlongX.Length; i++)
                {
                    float along = x * AlongX[i] + y * AlongY[i];
                    float across = y * AlongX[i] - x * AlongY[i];
                    float v = across * 0.26f + Noise(along * 0.01f, i * 7f) * 3f;
                    float line = 1f - Math.Abs((float)Math.Sin(v));
                    line *= line;
                    line *= line;
                    line *= line;
                    float piece = Noise(along * 0.035f + i * 3f, (float)Math.Floor(v / Math.PI) * 1.7f);
                    needles = Math.Max(needles, line * SmoothStep(0.45f, 0.8f, piece));
                }
                float grain = Hash((float)Math.Floor(x * 1.2f), (float)Math.Floor(y * 1.2f));
                float haze = 0.20f + 0.13f * fine;
                Haze = haze + (grain - 0.5f) * 0.10f;
                Texture = haze + needles * 0.34f;
                Red = (byte)(255f * Mix(0.84f, 1f, needles * 0.8f) + 0.5f);
                Green = (byte)(255f * Mix(0.92f, 1f, needles * 0.8f) + 0.5f);
            }
        }

        private static float FractalNoise(float x, float y)
        {
            return Noise(x, y) * 0.55f + Noise(x * 2.03f + 17f, y * 2.03f + 17f) * 0.30f
                + Noise(x * 4.1f + 43f, y * 4.1f + 43f) * 0.15f;
        }

        private static float Noise(float x, float y)
        {
            float ix = (float)Math.Floor(x), iy = (float)Math.Floor(y);
            float u = SmoothStep(0f, 1f, x - ix), v = SmoothStep(0f, 1f, y - iy);
            return Mix(Mix(Hash(ix, iy), Hash(ix + 1f, iy), u),
                Mix(Hash(ix, iy + 1f), Hash(ix + 1f, iy + 1f), u), v);
        }

        private static float Hash(float x, float y)
        {
            x *= 123.34f;
            y *= 456.21f;
            x -= (float)Math.Floor(x);
            y -= (float)Math.Floor(y);
            float mix = x * (x + 45.32f) + y * (y + 45.32f);
            float value = (x + mix) * (y + mix);
            return value - (float)Math.Floor(value);
        }

        private static float Mix(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        private static float SmoothStep(float min, float max, float value)
        {
            float t = Math.Max(0f, Math.Min(1f, (value - min) / (max - min)));
            return t * t * (3f - 2f * t);
        }
    }
}
