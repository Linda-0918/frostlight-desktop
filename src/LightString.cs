using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Frostlight
{
    // Adapted from Griswold's Lights/LightString.swift, Render/Shaders.swift, and Util/Random.swift.
    // Copyright (c) 2026 Chris Kearney (MIT). See LICENSE.
    // https://github.com/chriskearney/griswold/tree/88bdcfcdb96cdda1469b93da445aada269f17a6e/Sources/GriswoldKit
    internal sealed class LightString : IDisposable
    {
        private const int LampsPerScallop = 3;
        private const int BrightnessLevels = 16;
        private const float AngleStep = 0.045f;
        private const float MaximumBrightness = 0.96f;
        private const float Glow = 0.82f;
        private const float HalfBulbWidth = 5.5f;
        private const float HalfBulbHeight = 11f;
        private const float Aspect = HalfBulbHeight / HalfBulbWidth;

        private static readonly Color[] Palette = {
            Color.FromArgb(255, 38, 33), Color.FromArgb(255, 199, 31),
            Color.FromArgb(26, 219, 82), Color.FromArgb(38, 107, 255),
            Color.FromArgb(255, 112, 20), Color.FromArgb(255, 204, 128)
        };
        private const int WarmWhiteIndex = 5;

        private enum Edge { Top, Left, Right }

        private sealed class Run
        {
            internal Edge Edge;
            internal bool Visible;
            internal PointF Start;
            internal PointF Along;
            internal PointF Inward;
            internal float Span;
            internal float Sag;
            internal Scallop[] Scallops;
            internal Lamp[] Lamps;

            internal PointF PointAt(float along, float inward)
            {
                return new PointF(Start.X + Along.X * along + Inward.X * inward,
                    Start.Y + Along.Y * along + Inward.Y * inward);
            }
        }

        private struct Scallop
        {
            internal float Bend;
            internal float Velocity;
        }

        private struct Lamp
        {
            internal float Seed;
            internal float Angle;
            internal int Order;
        }

        private readonly Pen wire = new Pen(Color.FromArgb(235, 9, 43, 26), 1.5f);
        private readonly List<Run> runs = new List<Run>(3);
        private readonly Bitmap[,] halos = new Bitmap[Palette.Length, BrightnessLevels];
        private readonly Dictionary<int, Bitmap> glass = new Dictionary<int, Bitmap>();
        private int[] pixels;
        private int haloSize;
        private int glassSize;
        private Size display;
        private Rectangle work;
        private float lightScale;
        private bool active;

        internal void Render(Graphics g, Size size, Rectangle workArea, Point cursor,
            float dx, float dy, float scale, float time, float delta, bool enabled, bool warm,
            bool left = false, bool right = false)
        {
            if (!enabled)
            {
                active = false;
                return;
            }

            if (!active || size != display || workArea != work || scale != lightScale)
                Hang(size, workArea, scale);

            GraphicsState saved = null;
            try
            {
                if (work.Location != Point.Empty || work.Size != display)
                {
                    saved = g.Save();
                    g.SetClip(work, CombineMode.Intersect);
                }
                foreach (Run run in runs)
                {
                    bool visible = run.Edge == Edge.Top || (run.Edge == Edge.Left ? left : right);
                    if (visible)
                        DrawWire(g, run, cursor, dx, dy, Math.Min(0.08f, delta));
                    else if (run.Visible)
                        Array.Clear(run.Scallops, 0, run.Scallops.Length);
                    run.Visible = visible;
                }
                foreach (Run run in runs)
                    if (run.Visible)
                        DrawLamps(g, run, time, warm);
            }
            finally
            {
                if (saved != null)
                    g.Restore(saved);
            }
        }

        private void Hang(Size size, Rectangle workArea, float scale)
        {
            display = size;
            work = workArea;
            if (lightScale != scale || pixels == null)
            {
                ClearSprites();
                lightScale = scale;
                haloSize = 2 * (int)Math.Ceiling(32f * scale) + 1;
                glassSize = 2 * (int)Math.Ceiling(13f * scale) + 1;
                pixels = new int[haloSize * haloSize];
            }
            active = true;
            runs.Clear();

            const float inset = 12f;
            float top = work.Top + 2.5f;
            float sideTop = top + 6f;
            float sideBottom = work.Bottom - 10f;
            int order = 0;
            ulong seed = 0x51AB;
            // Plan every available run in the same order so toggling a side never reseeds the top bulbs.
            // Keep both side runs out of the taskbar strip when a taskbar occupies that edge.
            if (work.Left == 0)
                AddRun(Edge.Left, new PointF(3.5f, sideBottom), new PointF(0, -1), new PointF(1, 0),
                    sideBottom - sideTop, 4.5f * scale, -0.86f, ref order, ref seed);
            AddRun(Edge.Top, new PointF(work.Left + inset, top), new PointF(1, 0), new PointF(0, 1),
                work.Width - 2 * inset, 7f * scale, 0, ref order, ref seed);
            if (work.Right == size.Width)
                AddRun(Edge.Right, new PointF(size.Width - 3.5f, sideTop), new PointF(0, 1), new PointF(-1, 0),
                    sideBottom - sideTop, 4.5f * scale, 0.86f, ref order, ref seed);
        }

        private void AddRun(Edge edge, PointF start, PointF along, PointF inward, float length, float sag,
            float angle, ref int order, ref ulong seed)
        {
            float pitch = 40f * Math.Max(lightScale, 0.75f);
            if (length <= pitch)
                return;

            int scallops = Math.Max(1, (int)(length / pitch) / LampsPerScallop);
            var run = new Run {
                Edge = edge,
                Start = start,
                Along = along,
                Inward = inward,
                Span = length / scallops,
                Sag = sag,
                Scallops = new Scallop[scallops],
                Lamps = new Lamp[scallops * LampsPerScallop]
            };
            for (int i = 0; i < run.Lamps.Length; i++)
            {
                run.Lamps[i] = new Lamp {
                    Angle = angle + (NextUnit(ref seed) * 2f - 1f) * 0.16f,
                    Seed = NextUnit(ref seed),
                    Order = order++
                };
            }
            runs.Add(run);
        }

        private void DrawWire(Graphics g, Run run, Point cursor, float dx, float dy, float delta)
        {
            float cursorX = cursor.X - run.Start.X;
            float cursorY = cursor.Y - run.Start.Y;
            float cursorInward = cursorX * run.Inward.X + cursorY * run.Inward.Y;
            float cursorAlong = cursorX * run.Along.X + cursorY * run.Along.Y;
            float inwardMotion = dx * run.Inward.X + dy * run.Inward.Y;
            float alongMotion = dx * run.Along.X + dy * run.Along.Y;
            bool near = cursor.X >= 0 && cursor.Y >= 0 && Math.Abs(cursorInward) < 33f * lightScale;
            float damp = (float)Math.Exp(-6f * delta);
            for (int i = 0; i < run.Scallops.Length; i++)
            {
                float start = run.Span * i;
                Scallop scallop = run.Scallops[i];
                if (near)
                {
                    float distance = Math.Abs(cursorAlong - (start + run.Span * 0.5f));
                    float influence = Math.Max(0, 1f - distance / (run.Span * 0.8f));
                    scallop.Velocity += Clamp(inwardMotion * 1.6f + alongMotion * 0.8f, -46f, 46f) * influence;
                }
                scallop.Velocity = (scallop.Velocity - scallop.Bend * 32f * delta) * damp;
                scallop.Bend = Clamp(scallop.Bend + scallop.Velocity * delta, -3f * lightScale, 4f * lightScale);
                run.Scallops[i] = scallop;

                float control = (run.Sag + scallop.Bend) * (4f / 3f);
                g.DrawBezier(wire, run.PointAt(start, 0), run.PointAt(start + run.Span / 3f, control),
                    run.PointAt(start + run.Span * (2f / 3f), control), run.PointAt(start + run.Span, 0));
            }
        }

        private void DrawLamps(Graphics g, Run run, float time, bool warm)
        {
            float hang = HalfBulbHeight * lightScale - 1f;
            for (int i = 0; i < run.Lamps.Length; i++)
            {
                Lamp lamp = run.Lamps[i];
                int group = i / LampsPerScallop;
                float fraction = ((i % LampsPerScallop) + 0.5f) / LampsPerScallop;
                float sag = run.Sag + run.Scallops[group].Bend;
                PointF anchor = run.PointAt((group + fraction) * run.Span, sag * 4f * fraction * (1f - fraction));
                float sway = (float)Math.Sin(time * 1.35f + lamp.Seed * 6.283f) * 0.045f;
                float angle = lamp.Angle + sway + run.Scallops[group].Bend * 0.021f / lightScale;
                float sin = (float)Math.Sin(angle);
                float cos = (float)Math.Cos(angle);
                int centerX = (int)Math.Round(anchor.X - sin * hang);
                int centerY = (int)Math.Round(anchor.Y + cos * hang);

                float noise = ValueNoise(time * 1.30f * 0.9f + lamp.Seed * 100f, lamp.Order);
                float level = 0.50f + 0.50f * SmoothStep(0.22f, 0.64f, noise);
                int frame = (int)(level * (BrightnessLevels - 1) + 0.5f);
                int color = warm ? WarmWhiteIndex : lamp.Order % WarmWhiteIndex;
                float lit = frame * MaximumBrightness / (BrightnessLevels - 1);

                if (halos[color, frame] == null)
                    halos[color, frame] = RasterizeHalo(Palette[color], lit);
                g.DrawImageUnscaled(halos[color, frame], centerX - haloSize / 2, centerY - haloSize / 2);

                int tilt = (int)Math.Round(angle / AngleStep);
                int key = (tilt * Palette.Length + color) * BrightnessLevels + frame;
                Bitmap body;
                if (!glass.TryGetValue(key, out body))
                {
                    body = RasterizeGlass(Palette[color], lit, tilt * AngleStep);
                    glass.Add(key, body);
                }
                g.DrawImageUnscaled(body, centerX - glassSize / 2, centerY - glassSize / 2);
            }
        }

        private Bitmap RasterizeHalo(Color tint, float lit)
        {
            float red = tint.R / 255f;
            float green = tint.G / 255f;
            float blue = tint.B / 255f;
            float radius = 4f * HalfBulbWidth * (0.7f + 0.9f * Glow) * (0.75f + 0.25f * lit) * lightScale;
            for (int y = 0; y < haloSize; y++)
            {
                int py = y - haloSize / 2;
                for (int x = 0; x < haloSize; x++)
                {
                    int px = x - haloSize / 2;
                    float falloff = Math.Max(1f - (float)Math.Sqrt(px * px + py * py) / radius, 0f);
                    // A layered HWND uses ordinary premultiplied alpha, so approximate Metal's
                    // additive halo with a soft translucent halo that is valid on any wallpaper.
                    float alpha = falloff * falloff * (0.48f + 0.52f * falloff) * lit * Glow * 0.66f;
                    pixels[y * haloSize + x] = PremultipliedPixel(alpha, red, green, blue);
                }
            }
            return CreateSprite(haloSize);
        }

        private Bitmap RasterizeGlass(Color tint, float lit, float angle)
        {
            float red = tint.R / 255f;
            float green = tint.G / 255f;
            float blue = tint.B / 255f;
            float sin = (float)Math.Sin(angle) / (HalfBulbWidth * lightScale);
            float cos = (float)Math.Cos(angle) / (HalfBulbWidth * lightScale);
            float antialias = 1.5f / (HalfBulbWidth * lightScale);
            for (int y = 0; y < glassSize; y++)
            {
                int py = y - glassSize / 2;
                for (int x = 0; x < glassSize; x++)
                {
                    int px = x - glassSize / 2;
                    float localX = px * cos + py * sin;
                    float localY = py * cos - px * sin;
                    int pixel = 0;
                    if (Math.Abs(localX) <= 1f && Math.Abs(localY) <= Aspect)
                    {
                        float a, r, g, b;
                        ShadeGlass(localX, localY, red, green, blue, lit, antialias, out a, out r, out g, out b);
                        pixel = PremultipliedPixel(a, r, g, b);
                    }
                    pixels[y * glassSize + x] = pixel;
                }
            }
            return CreateSprite(glassSize);
        }

        private Bitmap CreateSprite(int length)
        {
            var bounds = new Rectangle(0, 0, length, length);
            var image = new Bitmap(length, length, PixelFormat.Format32bppPArgb);
            try
            {
                BitmapData data = image.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    for (int y = 0; y < length; y++)
                        Marshal.Copy(pixels, y * length, IntPtr.Add(data.Scan0, y * data.Stride), length);
                }
                finally { image.UnlockBits(data); }
                return image;
            }
            catch
            {
                image.Dispose();
                throw;
            }
        }

        private static int PremultipliedPixel(float alpha, float red, float green, float blue)
        {
            return (ToByte(alpha) << 24) | (ToByte(red * alpha) << 16)
                | (ToByte(green * alpha) << 8) | ToByte(blue * alpha);
        }

        private static void ShadeGlass(float x, float y, float red, float green, float blue, float lit,
            float antialias, out float alpha, out float outRed, out float outGreen, out float outBlue)
        {
            float glass = UnevenCapsule(x, y + Aspect - 1.80f);
            float socketX = Math.Abs(x) - 0.38f;
            float socketY = Math.Abs(y + Aspect - 0.50f) - 0.38f;
            float socket = (float)Math.Sqrt(Math.Max(socketX, 0) * Math.Max(socketX, 0)
                + Math.Max(socketY, 0) * Math.Max(socketY, 0)) + Math.Min(Math.Max(socketX, socketY), 0) - 0.12f;
            float glassAlpha = Clamp(0.5f - glass / antialias, 0f, 1f);
            float socketAlpha = Clamp(0.5f - socket / antialias, 0f, 1f);
            alpha = Math.Max(glassAlpha * 0.96f, socketAlpha);

            float inside = Clamp(-glass, 0f, 1f);
            float core = SmoothStep(0f, 0.75f, inside);
            float hotY = y + Aspect - 1.90f;
            float filament = (float)Math.Exp(-(x * x + hotY * hotY * 0.49f) * 3.2f);
            float specX = (x + 0.34f) / 0.13f;
            float specY = (hotY + 0.30f) / 0.30f;
            float spec = Math.Max(0, 1f - specX * specX - specY * specY);
            float specular = spec * spec * (0.42f + 0.20f * lit);
            float rimGlow = SmoothStep(0.30f, 0f, inside) * lit * 0.32f;
            float bodyTint = 0.48f * (1f - lit) + (0.87f + 0.63f * core) * lit;
            float flame = 0.84f * filament * lit;
            float ridge = 0.5f + 0.5f * (float)Math.Cos((y + Aspect) * 14f);
            float socketShade = (0.75f + 0.35f * ridge) * (1f - 0.45f * SmoothStep(-0.2f, 0.6f, x));
            float unlit = 1f - lit;
            // Mix with the cap only where it exists. Outer glass pixels fade to transparent
            // with their own hue instead of picking up the dark green cap on the whole outline.
            float glassMix = alpha > 0f ? Math.Min(1f, glassAlpha / alpha) : 0f;
            outRed = GlassChannel(red, 0.06f, 0.03f, flame, socketShade, bodyTint, unlit, rimGlow, specular, glassMix);
            outGreen = GlassChannel(green, 0.27f, 0.03f, 0.97f * flame, socketShade, bodyTint, unlit, rimGlow, specular, glassMix);
            outBlue = GlassChannel(blue, 0.16f, 0.04f, 0.90f * flame, socketShade, bodyTint, unlit, rimGlow, specular, glassMix);
        }

        private static float GlassChannel(float tint, float socketColor, float dark, float filament,
            float socketShade, float bodyTint, float unlit, float rimGlow, float specular, float glassMix)
        {
            float socket = socketColor * socketShade + tint * (1f - unlit) * 0.10f;
            float glass = tint * bodyTint + dark * unlit + filament + specular + rimGlow * (0.34f + 0.66f * tint);
            return Clamp(socket + (glass - socket) * glassMix, 0f, 1f);
        }

        private static float UnevenCapsule(float x, float y)
        {
            const float wide = 0.92f;
            const float narrow = 0.34f;
            const float height = Aspect * 2f - 2.19f;
            const float slope = (wide - narrow) / height;
            const float normal = 0.94727f;
            x = Math.Abs(x);
            float projection = y * normal - x * slope;
            if (projection < 0)
                return (float)Math.Sqrt(x * x + y * y) - wide;
            if (projection > normal * height)
            {
                float tip = y - height;
                return (float)Math.Sqrt(x * x + tip * tip) - narrow;
            }
            return x * normal + y * slope - wide;
        }

        private static float NextUnit(ref ulong state)
        {
            state ^= state >> 12;
            state ^= state << 25;
            state ^= state >> 27;
            return (unchecked(state * 0x2545F4914F6CDD1DUL) >> 40) * (1f / 16777216f);
        }

        private static float ValueNoise(float x, int seed)
        {
            int whole = (int)Math.Floor(x);
            float u = SmoothStep(0f, 1f, x - whole);
            float first = Hash(unchecked(whole * 73856093 ^ seed * 19349663));
            float next = Hash(unchecked((whole + 1) * 73856093 ^ seed * 19349663));
            return first + (next - first) * u;
        }

        private static float Hash(int value)
        {
            uint x = unchecked((uint)value * 0x27D4EB2DU);
            x = unchecked((x ^ (x >> 15)) * 0x85EBCA6BU);
            x = unchecked((x ^ (x >> 13)) * 0xC2B2AE35U);
            x ^= x >> 16;
            return (x & 0x00FFFFFFU) * (1f / 16777216f);
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Clamp((x - a) / (b - a), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static float Clamp(float value, float minimum, float maximum)
        {
            return Math.Min(maximum, Math.Max(minimum, value));
        }

        private static int ToByte(float channel) { return (int)(channel * 255f + 0.5f); }

        public void Dispose()
        {
            ClearSprites();
            wire.Dispose();
        }

        private void ClearSprites()
        {
            foreach (Bitmap halo in halos)
                if (halo != null)
                    halo.Dispose();
            Array.Clear(halos, 0, halos.Length);
            foreach (Bitmap body in glass.Values)
                body.Dispose();
            glass.Clear();
        }
    }
}
