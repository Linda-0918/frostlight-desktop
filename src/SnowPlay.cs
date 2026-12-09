using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Frostlight
{
    internal sealed class SnowPlay : IDisposable
    {
        internal sealed class Figure
        {
            internal float X, Base, Radius, MiddleRadius, HeadRadius, FallSpeed;
            internal int Count = 2;
            internal string Name = "";
            internal int Hat, Scarf;

            internal float MiddleY
            {
                get { return Base - 2 * Radius - MiddleRadius + Overlap(Radius, MiddleRadius); }
            }

            internal float HeadY
            {
                get { return MiddleY - MiddleRadius - HeadRadius + Overlap(MiddleRadius, HeadRadius); }
            }

            internal float Top { get { return Count == 3 ? HeadY - HeadRadius : MiddleY - MiddleRadius; } }

            private static float Overlap(float lowerRadius, float upperRadius)
            {
                return 0.55f * Math.Min(lowerRadius, upperRadius);
            }
        }

        private sealed class Ball
        {
            internal float X, Y, Radius, Vx, Vy, Support;
            internal bool Grounded;
        }

        private const int MaximumProps = 32;
        private static readonly Color[] Scarves = { Color.FromArgb(217, 54, 100), Color.FromArgb(21, 146, 109),
            Color.FromArgb(57, 114, 223), Color.FromArgb(157, 90, 217) };
        private readonly List<Ball> balls = new List<Ball>();
        private readonly List<Figure> figures = new List<Figure>();
        private readonly bool chinese;
        private readonly Font instructions;
        private readonly Font nameFont;
        private readonly SolidBrush fill = new SolidBrush(Color.White);
        private readonly Pen ink = new Pen(Color.FromArgb(45, 70, 83), 2);
        private Rectangle area;
        private Rectangle exitButton;
        private IList<Rectangle> ledges = new Rectangle[0];
        private Ball grabbed;
        private Point previousPointer;
        private long previousMotion;
        private bool rolling;
        private bool active;
        private float scale = 1;

        internal event Action ExitRequested;
        internal event Action<Figure> Customize;

        internal SnowPlay(bool chinese)
        {
            this.chinese = chinese;
            instructions = new Font("Segoe UI", 10, FontStyle.Regular);
            nameFont = new Font("Segoe UI", 9, FontStyle.Bold);
        }

        internal bool Active
        {
            get { return active; }
            set
            {
                active = value;
                if (!active)
                    CancelDrag();
            }
        }

        internal bool IsInside(Point point) { return area.Contains(point); }

        internal void SetGeometry(Rectangle workArea, IList<Rectangle> localLedges)
        {
            area = workArea;
            ledges = localLedges;
            scale = Math.Max(0.78f, Math.Min(1.5f, area.Height / 940f));
        }

        internal bool Press(Point point)
        {
            if (!active || !area.Contains(point))
                return false;
            if (exitButton.Contains(point))
            {
                if (ExitRequested != null)
                    ExitRequested();
                return false;
            }
            for (int i = balls.Count - 1; i >= 0; i--)
            {
                Ball ball = balls[i];
                float dx = point.X - ball.X, dy = point.Y - ball.Y;
                if (dx * dx + dy * dy <= (ball.Radius + 6) * (ball.Radius + 6))
                {
                    Grab(ball, point, false);
                    return true;
                }
            }
            foreach (Figure figure in figures)
            {
                float widest = Math.Max(figure.Radius, Math.Max(figure.MiddleRadius, figure.HeadRadius));
                if (figure.Count == 3 && Math.Abs(figure.X - point.X) < 1.3f * widest
                    && point.Y >= figure.Top - 18 * scale && point.Y <= figure.Base)
                {
                    if (Customize != null)
                        Customize(figure);
                    return false;
                }
            }
            if (balls.Count + figures.Count >= MaximumProps)
                return false;
            float support = FindRollSurface(point);
            if (support < 0)
                return false;
            var seed = new Ball { X = point.X, Radius = 7 * scale, Support = support };
            seed.Y = support - seed.Radius;
            balls.Add(seed);
            Grab(seed, point, true);
            return true;
        }

        private float FindRollSurface(Point point)
        {
            float floor = area.Bottom - 2;
            if (Math.Abs(point.Y - floor) < 31 * scale)
                return floor;
            foreach (Rectangle edge in ledges)
                if (point.X >= edge.Left && point.X < edge.Right && Math.Abs(point.Y - edge.Top) < 21 * scale)
                    return edge.Top;
            return -1;
        }

        private void Grab(Ball ball, Point point, bool roll)
        {
            grabbed = ball;
            rolling = roll;
            ball.Vx = ball.Vy = 0;
            ball.Grounded = false;
            previousPointer = point;
            previousMotion = Stopwatch.GetTimestamp();
        }

        internal void Move(Point point)
        {
            if (grabbed == null || point == previousPointer)
                return;
            int dx = point.X - previousPointer.X, dy = point.Y - previousPointer.Y;
            long now = Stopwatch.GetTimestamp();
            float seconds = Math.Max(0.015f, (now - previousMotion) / (float)Stopwatch.Frequency);
            if (rolling)
            {
                grabbed.Radius = Math.Min(25 * scale, grabbed.Radius + Math.Abs(dx) * 0.115f * scale);
                grabbed.Y = grabbed.Support - grabbed.Radius;
            }
            else
            {
                grabbed.Y = Math.Max(area.Top + grabbed.Radius,
                    Math.Min(area.Bottom - grabbed.Radius, point.Y));
                grabbed.Vx = Math.Max(-950f, Math.Min(950f, dx * 0.58f / seconds));
                grabbed.Vy = Math.Max(-650f, Math.Min(650f, dy * 0.48f / seconds));
            }
            grabbed.X = Math.Max(area.Left + grabbed.Radius,
                Math.Min(area.Right - grabbed.Radius, point.X));
            previousMotion = now;
            previousPointer = point;
        }

        internal void Release(Point point)
        {
            if (grabbed == null)
                return;
            Move(point);
            Ball released = grabbed;
            grabbed = null;
            if (rolling)
            {
                released.Grounded = IsSupported(released, released.Support);
                rolling = false;
                return;
            }
            if (TryStack(released))
                return;
            if (Stopwatch.GetTimestamp() - previousMotion > Stopwatch.Frequency / 6)
                released.Vx = released.Vy = 0;
        }

        internal void CancelDrag()
        {
            if (grabbed == null)
                return;
            grabbed.Vx = grabbed.Vy = 0;
            grabbed.Grounded = rolling && IsSupported(grabbed, grabbed.Support);
            grabbed = null;
            rolling = false;
        }

        private bool TryStack(Ball ball)
        {
            foreach (Figure figure in figures)
            {
                if (figure.Count == 2 && Math.Abs(figure.X - ball.X) < figure.MiddleRadius * 1.55f
                    && Math.Abs(figure.Top - ball.Y - ball.Radius) < figure.MiddleRadius * 1.9f)
                {
                    figure.HeadRadius = ball.Radius;
                    figure.Count = 3;
                    balls.Remove(ball);
                    return true;
                }
            }
            for (int i = 0; i < balls.Count; i++)
            {
                Ball lower = balls[i];
                if (lower == ball || !lower.Grounded || ball.Y > lower.Y - lower.Radius * 0.5f
                    || Math.Abs(lower.X - ball.X) > lower.Radius * 1.5f
                    || Math.Abs(lower.Y - lower.Radius - ball.Y - ball.Radius) > lower.Radius * 1.8f)
                    continue;
                figures.Add(new Figure {
                    X = lower.X, Base = lower.Y + lower.Radius,
                    Radius = lower.Radius, MiddleRadius = ball.Radius
                });
                balls.Remove(lower);
                balls.Remove(ball);
                return true;
            }
            return false;
        }

        private bool IsSupported(Ball ball, float y)
        {
            if (Math.Abs(y - (area.Bottom - 2)) < 2)
                return true;
            foreach (Rectangle edge in ledges)
                if (ball.X >= edge.Left && ball.X < edge.Right && Math.Abs(y - edge.Top) < 2)
                    return true;
            return false;
        }

        private void Advance(Ball ball, float delta)
        {
            if (ball == grabbed || (ball.Grounded && IsSupported(ball, ball.Y + ball.Radius)))
                return;
            ball.Grounded = false;
            float oldBottom = ball.Y + ball.Radius;
            ball.Vy += 950 * delta;
            ball.X += ball.Vx * delta;
            ball.Y += ball.Vy * delta;
            ball.Vx *= Math.Max(0, 1 - 0.55f * delta);
            if (ball.X < area.Left + ball.Radius || ball.X > area.Right - ball.Radius)
            {
                ball.X = Math.Max(area.Left + ball.Radius, Math.Min(area.Right - ball.Radius, ball.X));
                ball.Vx *= -0.46f;
            }
            if (ball.Y < area.Top + ball.Radius)
            {
                ball.Y = area.Top + ball.Radius;
                ball.Vy = Math.Abs(ball.Vy) * 0.5f;
            }
            if (ball.Vy < 0)
                return;
            float landing = FindLanding(ball.X, oldBottom);
            if (ball.Y + ball.Radius < landing)
                return;
            ball.Y = landing - ball.Radius;
            ball.Vx = ball.Vy = 0;
            ball.Grounded = true;
        }

        private float FindLanding(float x, float oldBottom)
        {
            float landing = area.Bottom - 2;
            foreach (Rectangle edge in ledges)
                if (x >= edge.Left && x < edge.Right && oldBottom <= edge.Top && edge.Top < landing)
                    landing = edge.Top;
            return landing;
        }

        internal void Render(Graphics g, float delta)
        {
            if (area.Width <= 0 || area.Height <= 0 || (!active && balls.Count == 0 && figures.Count == 0))
                return;
            if (active)
            {
                fill.Color = Color.FromArgb(20, 12, 35, 54);
                g.FillRectangle(fill, area);
            }
            foreach (Ball ball in balls)
            {
                Advance(ball, delta);
                SnowCircle(g, ball.X, ball.Y, ball.Radius);
            }
            foreach (Figure figure in figures)
            {
                float nextLedge = FindLanding(figure.X, figure.Base - 1);
                if (Math.Abs(nextLedge - figure.Base) > 1)
                {
                    figure.FallSpeed += 900 * delta;
                    figure.Base = Math.Min(nextLedge, figure.Base + figure.FallSpeed * delta);
                }
                else
                    figure.FallSpeed = 0;
                DrawFigure(g, figure);
            }
            if (active)
                DrawControls(g);
        }

        private void SnowCircle(Graphics g, float x, float y, float radius)
        {
            var shape = new RectangleF(x - radius, y - radius, radius * 2, radius * 2);
            using (var gradient = new LinearGradientBrush(shape, Color.FromArgb(252, 255, 255),
                Color.FromArgb(160, 209, 229), 64))
                g.FillEllipse(gradient, shape);
            ink.Color = Color.FromArgb(178, 222, 239);
            ink.Width = 1;
            g.DrawEllipse(ink, shape);
        }

        private void DrawFigure(Graphics g, Figure figure)
        {
            float x = figure.X, mid = figure.MiddleY;
            SnowCircle(g, x, figure.Base - figure.Radius, figure.Radius);
            SnowCircle(g, x, mid, figure.MiddleRadius);
            if (figure.Count < 3)
                return;
            float head = figure.HeadY, r = figure.HeadRadius;
            SnowCircle(g, x, head, r);
            Color scarf = Scarves[figure.Scarf];
            float neck = Math.Min(figure.MiddleRadius, r);
            fill.Color = scarf;
            g.FillEllipse(fill, x - neck * 1.08f, head + r - neck * 0.27f, neck * 2.16f, neck * 0.58f);
            g.FillRectangle(fill, x + neck * 0.53f, head + r, neck * 0.42f, neck * 0.88f);
            fill.Color = Color.FromArgb(255, 144, 71);
            g.FillPolygon(fill, new[] { new PointF(x, head + r * 0.09f),
                new PointF(x + r * 0.83f, head + r * 0.35f), new PointF(x, head + r * 0.38f) });
            fill.Color = Color.FromArgb(36, 57, 73);
            g.FillEllipse(fill, x - r * 0.45f, head - r * 0.27f, r * 0.21f, r * 0.24f);
            g.FillEllipse(fill, x + r * 0.24f, head - r * 0.27f, r * 0.21f, r * 0.24f);
            float button = figure.MiddleRadius * 0.2f;
            for (int i = 0; i < 2; i++)
                g.FillEllipse(fill, x - button / 2, mid + (i - 0.7f) * figure.MiddleRadius * 0.46f, button, button);

            if (figure.Hat == 1)
            {
                fill.Color = scarf;
                g.FillEllipse(fill, x - r * 0.92f, head - r * 1.47f, r * 1.84f, r * 0.97f);
                g.FillEllipse(fill, x - r * 0.2f, head - r * 1.65f, r * 0.4f, r * 0.36f);
            }
            else if (figure.Hat == 0)
            {
                g.FillRectangle(fill, x - r * 0.74f, head - r * 1.38f, r * 1.48f, r * 0.79f);
                g.FillEllipse(fill, x - r * 1.06f, head - r * 0.7f, r * 2.12f, r * 0.33f);
            }
            if (figure.Name.Length > 0)
            {
                SizeF measure = g.MeasureString(figure.Name, nameFont);
                float width = measure.Width + 14;
                float left = Math.Max(area.Left, Math.Min(area.Right - width, x - width / 2));
                float labelTop = head - r * 1.93f - measure.Height;
                fill.Color = Color.FromArgb(220, 16, 40, 59);
                g.FillRectangle(fill, left, labelTop, width, measure.Height + 2);
                fill.Color = Color.FromArgb(245, 251, 255);
                g.DrawString(figure.Name, nameFont, fill, left + 7, labelTop);
            }
        }

        private void DrawControls(Graphics g)
        {
            int width = Math.Min(area.Width - 20, 660);
            if (width < 120)
                return;
            var panel = new Rectangle(area.Left + (area.Width - width) / 2, area.Top + 24, width, 52);
            exitButton = new Rectangle(panel.Right - 105, panel.Top + 8, 95, 36);
            fill.Color = Color.FromArgb(247, 21, 39, 83);
            g.FillRectangle(fill, panel);
            fill.Color = Color.FromArgb(255, 121, 213, 255);
            g.FillRectangle(fill, panel.Left, panel.Top, panel.Width, 2);
            fill.Color = Color.FromArgb(255, 255, 218, 101);
            g.FillRectangle(fill, exitButton);
            fill.Color = Color.FromArgb(255, 18, 42, 57);
            using (var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(chinese ? "退出 · Esc" : "Exit · Esc", instructions, fill, exitButton, centered);
            if (width < 155)
                return;
            fill.Color = Color.FromArgb(255, 234, 247, 250);
            using (var layout = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(chinese ? "沿屏幕底部或窗口上沿横拖，拖得越远雪球越大。叠三颗后点击雪人换装。" :
                    "Drag along the bottom of the screen or the top of a window. Longer drags make bigger balls. Stack three, then click to dress.",
                    instructions, fill, Rectangle.FromLTRB(panel.Left + 13, panel.Top + 2, exitButton.Left - 8, panel.Bottom - 2), layout);
        }

        internal static void Dress(Figure figure, bool chinese, IWin32Window owner)
        {
            using (var dialog = new Form {
                Text = chinese ? "装扮雪人" : "Dress your snowman", FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, MaximizeBox = false,
                MinimizeBox = false, ClientSize = new Size(330, 204), AutoScaleMode = AutoScaleMode.Dpi
            })
            {
                var name = new TextBox { MaxLength = 24, Text = figure.Name, Dock = DockStyle.Fill };
                var hat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
                var scarf = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
                hat.Items.AddRange(chinese ? new object[] { "礼帽", "针织帽", "不戴帽" } :
                    new object[] { "Top hat", "Knit cap", "No hat" });
                scarf.Items.AddRange(chinese ? new object[] { "莓果红", "松石绿", "冬日蓝", "暮紫" } :
                    new object[] { "Berry red", "Juniper", "Winter blue", "Twilight" });
                hat.SelectedIndex = figure.Hat;
                scarf.SelectedIndex = figure.Scarf;
                var grid = new TableLayoutPanel {
                    ColumnCount = 2, RowCount = 4, Padding = new Padding(15),
                    Dock = DockStyle.Fill
                };
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                AddChoice(grid, 0, chinese ? "名字" : "Name", name);
                AddChoice(grid, 1, chinese ? "帽子" : "Hat", hat);
                AddChoice(grid, 2, chinese ? "围巾" : "Scarf", scarf);
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
                var ok = new Button { Text = chinese ? "保存" : "Save", DialogResult = DialogResult.OK, AutoSize = true };
                var cancel = new Button { Text = chinese ? "取消" : "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
                buttons.Controls.Add(ok);
                buttons.Controls.Add(cancel);
                grid.Controls.Add(buttons, 0, 3);
                grid.SetColumnSpan(buttons, 2);
                dialog.Controls.Add(grid);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(owner) == DialogResult.OK)
                {
                    figure.Name = name.Text.Trim();
                    figure.Hat = hat.SelectedIndex;
                    figure.Scarf = scarf.SelectedIndex;
                }
            }
        }

        private static void AddChoice(TableLayoutPanel grid, int row, string title, Control control)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            grid.Controls.Add(new Label { Text = title, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
            grid.Controls.Add(control, 1, row);
        }

        public void Dispose()
        {
            instructions.Dispose();
            nameFont.Dispose();
            fill.Dispose();
            ink.Dispose();
        }
    }
}
