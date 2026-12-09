using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Frostlight
{
    internal sealed class WallpaperSnow : IDisposable
    {
        // Each silhouette is traced in coordinates of the complete photo. Windows Fill
        // scales that image to cover the display, clipping it equally on opposite edges.
        private static readonly float[] Aspects = { 3840f / 2561f, 4212f / 2369f, 4000f / 2248f };
        private static readonly float[][][] Silhouettes = {
            new[] {
                // Alaska cabin roof, walls and porch.
                new[] { .175f,.50f, .390f,.308f, .436f,.319f, .659f,.447f,
                    .683f,.604f, .665f,.749f, .512f,.772f, .366f,.778f,
                    .341f,.762f, .219f,.770f, .222f,.634f, .176f,.611f }
            },
            new[] {
                // Finnish forest's three nearest tree trunks and long low limbs.
                new[] { .076f,0f, .185f,0f, .166f,.15f, .151f,.42f, .177f,.55f,
                    .215f,.506f, .320f,.426f, .257f,.50f, .183f,.628f, .185f,.79f,
                    .169f,.97f, .110f,1f, .129f,.80f, .114f,.686f, 0f,.582f, 0f,.548f,
                    .12f,.646f, .111f,.381f, .087f,.2f },
                new[] { .459f,0f, .546f,0f, .539f,.28f, .55f,.45f, .523f,.64f,
                    .554f,.781f, .545f,.864f, .640f,.841f, .670f,.87f, .56f,.90f,
                    .436f,.918f, .334f,1f, .309f,1f, .437f,.885f, .487f,.862f,
                    .503f,.733f, .5f,.565f, .485f,.415f, .496f,.3f, .456f,.156f },
                new[] { .921f,0f, .956f,0f, .948f,.224f, .953f,.406f, .977f,.702f,
                    .971f,.928f, .99f,1f, .933f,1f, .935f,.732f, .924f,.535f, .911f,.283f }
            },
            new[] {
                // Austrian chalet and the foreground bank carved alongside the road.
                new[] { 0f,.456f, .027f,.381f, .152f,.292f, .249f,.26f, .315f,.256f,
                    .409f,.291f, .453f,.331f, .467f,.268f, .484f,.214f, .541f,.178f,
                    .591f,.172f, .628f,.21f, .66f,.275f, .667f,.387f, .656f,.458f,
                    .688f,.524f, .740f,.565f, .787f,.655f, .775f,.725f, .722f,.796f,
                    .660f,.861f, .523f,1f, 0f,1f }
            }
        };

        private struct Flake { internal float X, Y, Speed, Phase; }
        private readonly Random random = new Random(71423);
        private readonly Flake[] flakes = new Flake[76];
        private readonly GraphicsPath mask = new GraphicsPath(FillMode.Winding);
        private readonly Region silhouette = new Region();
        private readonly SolidBrush far = new SolidBrush(Color.FromArgb(127, 214, 233, 252));
        private readonly SolidBrush near = new SolidBrush(Color.FromArgb(196, 230, 246, 253));
        private Size lastSize;
        private int lastPhoto = -1;
        private float time;

        internal void Render(Graphics graphics, Size size, Rectangle workArea,
            IList<Rectangle> occlusions, int photoIndex, float delta)
        {
            if (photoIndex < 0 || photoIndex >= Silhouettes.Length || size.Width <= 0 || size.Height <= 0)
                return;
            Rectangle exposed = Rectangle.Intersect(new Rectangle(Point.Empty, size), workArea);
            if (exposed.Width <= 0 || exposed.Height <= 0) return;
            if (photoIndex != lastPhoto || size != lastSize)
                Reset(size, photoIndex);

            delta = Math.Max(0f, Math.Min(.07f, delta));
            time += delta;
            float scale = Math.Max(.75f, Math.Min(2f, size.Height / 1000f));
            Advance(size, delta, scale);

            GraphicsState desktop = graphics.Save();
            try
            {
                graphics.SetClip(exposed, CombineMode.Intersect);
                if (occlusions != null)
                    for (int i = 0; i < occlusions.Count; i++) graphics.ExcludeClip(occlusions[i]);
                GraphicsState background = graphics.Save();
                try
                {
                    graphics.ExcludeClip(silhouette);
                    for (int i = 0; i < 56; i++) Paint(graphics, flakes[i], scale * 1.75f, far);
                }
                finally { graphics.Restore(background); }
                for (int i = 56; i < flakes.Length; i++) Paint(graphics, flakes[i], scale * 4.2f, near);
            }
            finally { graphics.Restore(desktop); }
        }

        private void Reset(Size size, int photo)
        {
            lastSize = size;
            lastPhoto = photo;
            mask.Reset();
            float width = Math.Max(size.Width, size.Height * Aspects[photo]);
            float height = width / Aspects[photo];
            float left = (size.Width - width) * .5f;
            float top = (size.Height - height) * .5f;
            foreach (float[] shape in Silhouettes[photo])
            {
                var points = new PointF[shape.Length / 2];
                for (int i = 0; i < points.Length; i++)
                    points[i] = new PointF(left + shape[i * 2] * width, top + shape[i * 2 + 1] * height);
                mask.AddPolygon(points);
            }
            silhouette.MakeEmpty();
            silhouette.Union(mask);
            for (int i = 0; i < flakes.Length; i++)
            {
                flakes[i].X = Next() * size.Width;
                flakes[i].Y = Next() * size.Height;
                flakes[i].Speed = (i < 56 ? 13f : 27f) + Next() * 13f;
                flakes[i].Phase = Next() * 6.3f;
            }
        }

        private void Advance(Size size, float delta, float scale)
        {
            for (int i = 0; i < flakes.Length; i++)
            {
                Flake flake = flakes[i];
                flake.X += (5f + (float)Math.Sin(time * 1.1f + flake.Phase) * 7f) * scale * delta;
                flake.Y += flake.Speed * scale * delta;
                if (flake.X < -3f) flake.X += size.Width + 6f;
                if (flake.X > size.Width + 3f) flake.X -= size.Width + 6f;
                if (flake.Y > size.Height + 3f)
                {
                    flake.X = Next() * size.Width;
                    flake.Y = -3f;
                }
                flakes[i] = flake;
            }
        }

        private static void Paint(Graphics graphics, Flake flake, float size, Brush brush)
        {
            float diameter = size * (.75f + flake.Phase * .075f);
            graphics.FillEllipse(brush, flake.X, flake.Y, diameter, diameter);
        }

        private float Next() { return (float)random.NextDouble(); }

        public void Dispose()
        {
            mask.Dispose();
            silhouette.Dispose();
            far.Dispose();
            near.Dispose();
        }
    }
}
