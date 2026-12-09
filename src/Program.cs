using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Frostlight Desktop")]
[assembly: AssemblyDescription("Desktop snowfall and winter decorations for Windows")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace Frostlight
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool firstInstance;
            using (var instance = new Mutex(true, @"Local\FrostlightDesktop", out firstInstance))
            {
                if (!firstInstance)
                    return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                try
                {
                    using (var app = new SnowApp())
                        Application.Run(app);
                }
                catch (Exception error)
                {
                    MessageBox.Show(error.Message, "Frostlight Desktop", MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }
    }

    internal sealed class SnowApp : ApplicationContext
    {
        private sealed class Display : IDisposable
        {
            internal readonly Rectangle Bounds;
            internal readonly Overlay Layer;
            internal bool Fullscreen;

            internal Display(Rectangle bounds) { Bounds = bounds; Layer = new Overlay(bounds); }
            public void Dispose() { Layer.Dispose(); }
        }

        private readonly Dictionary<string, Display> displays = new Dictionary<string, Display>();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 40 };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly int processId;
        private readonly NotifyIcon tray;
        private readonly Icon icon;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly ToolStripMenuItem pauseItem;
        private readonly ToolStripMenuItem decorationsItem;
        private readonly ToolStripMenuItem[] densities = new ToolStripMenuItem[3];
        private readonly string settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Frostlight Desktop", "settings.txt");
        private readonly bool chinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        private bool paused;
        private bool decorations = true;
        private int density = 2;
        private long previousFrame;
        private long desktopRefresh;
        private long fullscreenRefresh;
        private bool disposed;

        internal SnowApp()
        {
            using (Process process = Process.GetCurrentProcess())
                processId = process.Id;
            ReadSettings();
            pauseItem = new ToolStripMenuItem(T("暂停飘雪", "Pause snowfall"), null,
                delegate { SetPaused(!paused); });
            var densityMenu = new ToolStripMenuItem(T("雪量", "Snowfall"));
            AddDensity(densityMenu, 1, T("小雪", "Light"));
            AddDensity(densityMenu, 2, T("中雪", "Medium"));
            AddDensity(densityMenu, 3, T("大雪", "Heavy"));
            decorationsItem = new ToolStripMenuItem(T("节日摆件", "Holiday decorations"), null,
                delegate {
                    decorations = !decorations;
                    UpdateMenu();
                    SaveSettings();
                });
            menu.Items.Add(pauseItem);
            menu.Items.Add(densityMenu);
            menu.Items.Add(decorationsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(T("退出", "Exit"), null, delegate { ExitThread(); }));
            UpdateMenu();

            icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray = new NotifyIcon {
                Text = "Frostlight Desktop",
                Icon = icon ?? SystemIcons.Application,
                ContextMenuStrip = menu,
                Visible = true
            };
            timer.Tick += RenderFrame;
            timer.Start();
        }

        private string T(string zh, string en) { return chinese ? zh : en; }

        private void AddDensity(ToolStripMenuItem parent, int amount, string title)
        {
            var item = new ToolStripMenuItem(title, null, delegate {
                density = amount;
                UpdateMenu();
                SaveSettings();
            });
            densities[amount - 1] = item;
            parent.DropDownItems.Add(item);
        }

        private void UpdateMenu()
        {
            pauseItem.Text = paused ? T("继续飘雪", "Resume snowfall") : T("暂停飘雪", "Pause snowfall");
            decorationsItem.Checked = decorations;
            for (int i = 0; i < densities.Length; i++)
                densities[i].Checked = i + 1 == density;
        }

        private void SetPaused(bool value)
        {
            paused = value;
            UpdateMenu();
            tray.Text = paused ? T("Frostlight Desktop（已暂停）", "Frostlight Desktop (paused)") :
                "Frostlight Desktop";
            if (paused)
            {
                timer.Stop();
                foreach (Display display in displays.Values)
                    display.Layer.Hide();
            }
            else
            {
                previousFrame = clock.ElapsedMilliseconds;
                desktopRefresh = 0;
                timer.Start();
            }
        }

        private void RenderFrame(object sender, EventArgs args)
        {
            long now = clock.ElapsedMilliseconds;
            float elapsed = Math.Min(0.08f, (now - previousFrame) / 1000f);
            previousFrame = now;
            if (now >= desktopRefresh)
            {
                RefreshDisplays();
                desktopRefresh = now + 600;
                fullscreenRefresh = 0;
            }
            if (now >= fullscreenRefresh)
            {
                foreach (Display display in displays.Values)
                    display.Fullscreen = DesktopWindows.IsFullscreen(display.Bounds, processId);
                fullscreenRefresh = now + 160;
            }

            Point cursor = Cursor.Position;
            foreach (Display display in displays.Values)
            {
                if (display.Fullscreen)
                {
                    display.Layer.Hide();
                    continue;
                }

                try
                {
                    display.Layer.Render(cursor, elapsed, density, decorations);
                }
                catch (Win32Exception)
                {
                    // Display/session switches can invalidate the destination while a frame is being shown.
                    display.Layer.Hide();
                    desktopRefresh = 0;
                }
            }
        }

        private void RefreshDisplays()
        {
            var attached = new HashSet<string>();
            foreach (Screen screen in Screen.AllScreens)
            {
                Rectangle bounds = screen.Bounds;
                if (bounds.Width <= 0 || bounds.Height <= 0)
                    continue;
                attached.Add(screen.DeviceName);
                Display display;
                if (!displays.TryGetValue(screen.DeviceName, out display) || display.Bounds != bounds)
                {
                    if (display != null)
                    {
                        display.Dispose();
                        displays.Remove(screen.DeviceName);
                    }
                    display = new Display(bounds);
                    displays.Add(screen.DeviceName, display);
                }
                Rectangle workArea = Rectangle.Intersect(bounds, screen.WorkingArea);
                workArea.Offset(-bounds.X, -bounds.Y);
                display.Layer.SetDesktop(DesktopWindows.GetLedges(bounds, processId), workArea);
            }
            foreach (string displayId in new List<string>(displays.Keys))
            {
                if (attached.Contains(displayId))
                    continue;
                displays[displayId].Dispose();
                displays.Remove(displayId);
            }
        }

        private void ReadSettings()
        {
            try
            {
                if (!File.Exists(settingsPath))
                    return;
                string[] lines = File.ReadAllLines(settingsPath);
                int savedDensity;
                bool savedDecorations;
                if (lines.Length >= 1 && int.TryParse(lines[0], out savedDensity))
                    density = Math.Max(1, Math.Min(3, savedDensity));
                if (lines.Length >= 2 && bool.TryParse(lines[1], out savedDecorations))
                    decorations = savedDecorations;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                string temporary = settingsPath + ".tmp";
                File.WriteAllLines(temporary, new string[] {
                    density.ToString(CultureInfo.InvariantCulture), decorations.ToString()
                });
                if (File.Exists(settingsPath))
                    File.Replace(temporary, settingsPath, null);
                else
                    File.Move(temporary, settingsPath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                timer.Dispose();
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                if (icon != null)
                    icon.Dispose();
                foreach (Display display in displays.Values)
                    display.Dispose();
                displays.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
