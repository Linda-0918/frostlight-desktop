using System;
using System.Collections.Generic;
using System.Drawing;

namespace Frostlight
{
    // Snowman and snowball choreography adapted from the MIT-licensed Griswold ScreenScene.swift.
    internal sealed class GriswoldSnowSurprises
    {
        private const float ImpactTime = 0.28f;
        private const float SnowballEnd = 9f;
        private readonly List<GlassSnowball> snowballs = new List<GlassSnowball>(4);
        private readonly List<SnowDust> dust = new List<SnowDust>(176);
        private readonly Random random = new Random();
        private bool snowmanRequested;
        private bool snowballRequested;
        private float snowmanX;
        private float snowmanAge;
        private float snowmanDuration;

        private struct GlassSnowball
        {
            internal PointF Center;
            internal float Age, Scale, Rotation;
        }

        private struct SnowDust
        {
            internal float X, Y, Dx, Dy, Duration, Remaining, Radius, Scale;
        }

        internal void RequestSnowman() { snowmanRequested = true; }
        internal void RequestSnowball() { snowballRequested = true; }

        internal void Render(Graphics g, Rectangle work, Rectangle desktopEdge, float scale, float delta, GriswoldProps props)
        {
            float floor = desktopEdge.Top > work.Top && desktopEdge.Top < work.Bottom ? desktopEdge.Top : work.Bottom;
            if (snowmanRequested)
            {
                snowmanRequested = false;
                if (snowmanAge >= snowmanDuration)
                {
                    bool left = random.NextDouble() < 0.5;
                    float inset = Math.Min(70 * scale, work.Width * 0.24f);
                    float offset = inset + work.Width * Between(0, 0.16f);
                    snowmanX = left ? work.Left + offset : work.Right - offset;
                    snowmanAge = 0;
                    NewDust(new PointF(snowmanX, floor - 8 * scale), scale, 26, true);
                }
                else
                    snowmanAge = Math.Min(snowmanAge, 0.65f);
                snowmanDuration = Between(34, 46);
            }
            if (snowballRequested)
            {
                snowballRequested = false;
                if (snowballs.Count == 4)
                    snowballs.RemoveAt(0);
                snowballs.Add(new GlassSnowball
                {
                    Center = new PointF(work.Left + work.Width * Between(0.15f, 0.85f),
                        work.Top + work.Height * Between(0.18f, 0.6f)),
                    Rotation = Between(-0.3f, 0.3f),
                    Scale = scale * Between(0.9f, 1.35f)
                });
            }

            snowmanAge = Math.Min(snowmanDuration, snowmanAge + delta);
            if (snowmanAge > 0 && snowmanAge < snowmanDuration)
                DrawSnowman(g, floor, scale, props);
            for (int index = snowballs.Count - 1; index >= 0; index--)
            {
                GlassSnowball ball = snowballs[index];
                if (ball.Age < ImpactTime && ball.Age + delta >= ImpactTime)
                    NewDust(ball.Center, ball.Scale, 44, false);
                ball.Age += delta;
                if (ball.Age >= SnowballEnd)
                {
                    snowballs.RemoveAt(index);
                    continue;
                }
                snowballs[index] = ball;
                DrawSnowball(g, ball, props);
            }
            UpdateDust(g, delta);
        }

        private void DrawSnowman(Graphics g, float floor, float scale, GriswoldProps props)
        {
            float age = snowmanAge;
            float pop = 1 - (float)(Math.Exp(-age * 5.5) * Math.Cos(age * 10));
            float leaving = Ease((age - snowmanDuration + 1.6f) / 1.6f);
            float pose = pop * 0.92f * scale;
            float salute = Ease((age - 0.65f) / 0.35f) * (1 - Ease((age - 2.0f) / 0.45f));
            float wave = salute * (-22 - 13 * (float)Math.Sin((age - 1f) * 9));
            float tilt = (float)Math.Sin(age * 1.3f) * 0.03f * (1 - leaving);
            props.DrawSurpriseSnowman(g, snowmanX, floor, pose * (1 + 0.22f * leaving),
                pose * (1 - 0.94f * leaving), tilt, 1 - 0.5f * leaving, wave);
        }

        private static void DrawSnowball(Graphics g, GlassSnowball ball, GriswoldProps props)
        {
            if (ball.Age < ImpactTime)
            {
                float approach = ball.Age / ImpactTime;
                props.DrawThrownSnowball(g, ball.Center, (4 + 31 * approach * approach) * ball.Scale);
                return;
            }
            float time = ball.Age - ImpactTime;
            float squash = 1 + 0.22f * (float)Math.Exp(-time * 10);
            float slide = 5 * time + 3.2f * time * time;
            float opacity = 1 - Ease((time - 4.5f) / 4.1f);
            props.DrawSnowSplat(g, new PointF(ball.Center.X, ball.Center.Y + slide * ball.Scale),
                ball.Scale * squash, ball.Rotation, opacity);
        }

        private void NewDust(PointF center, float scale, int count, bool ground)
        {
            for (int index = 0; index < count && dust.Count < 176; index++)
            {
                float angle = ground ? Between(-3.10f, -0.04f) : Between(0, (float)Math.PI * 2);
                float speed = ground ? Between(28, 110) : Between(60, index < 32 ? 330 : 260);
                float duration = Between(0.55f, 1f);
                dust.Add(new SnowDust
                {
                    X = center.X + (ground ? Between(-12, 12) * scale : 0),
                    Y = center.Y,
                    Dx = (float)Math.Cos(angle) * speed * scale,
                    Dy = (float)Math.Sin(angle) * speed * scale,
                    Scale = scale,
                    Radius = (index < 32 ? Between(0.8f, 2.5f) : Between(2.5f, 5f)) * scale,
                    Duration = duration,
                    Remaining = duration
                });
            }
        }

        private void UpdateDust(Graphics g, float delta)
        {
            if (dust.Count == 0)
                return;
            using (var brush = new SolidBrush(Color.White))
                for (int index = dust.Count - 1; index >= 0; index--)
                {
                    SnowDust flake = dust[index];
                    flake.Remaining -= delta;
                    if (flake.Remaining <= 0)
                    {
                        dust.RemoveAt(index);
                        continue;
                    }
                    flake.Dy += 170 * flake.Scale * delta;
                    flake.X += flake.Dx * delta;
                    flake.Y += flake.Dy * delta;
                    dust[index] = flake;
                    brush.Color = Color.FromArgb((int)(215 * flake.Remaining / flake.Duration), 232, 244, 255);
                    float diameter = flake.Radius * 2;
                    g.FillEllipse(brush, flake.X - flake.Radius, flake.Y - flake.Radius, diameter, diameter);
                }
        }

        private static float Ease(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        private float Between(float low, float high) { return low + (high - low) * (float)random.NextDouble(); }
    }
}
