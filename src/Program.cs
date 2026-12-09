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
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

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

    internal sealed class FestiveOptions
    {
        internal bool Lights = true;
        internal bool WarmLights;
        internal bool Pet;
        internal bool Characters;
        internal bool Surprises = true;
        internal bool AutoPlow = true;
        internal bool BehindWindows;
    }

    internal sealed class SnowApp : ApplicationContext
    {
        private sealed class Display : IDisposable
        {
            internal readonly Rectangle Bounds;
            internal readonly Overlay Layer;
            internal bool Fullscreen;

            internal Display(Rectangle bounds, bool chinese) { Bounds = bounds; Layer = new Overlay(bounds, chinese); }
            public void Dispose() { Layer.Dispose(); }
        }

        private readonly Dictionary<string, Display> displays = new Dictionary<string, Display>();
        private const int AcFrameInterval = 33;
        private const int BatteryFrameInterval = 50;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = AcFrameInterval };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly int processId;
        private readonly NotifyIcon tray;
        private readonly Icon icon;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly ToolStripMenuItem pauseItem;
        private readonly ToolStripMenuItem decorationsItem;
        private readonly ToolStripMenuItem playItem;
        private readonly WallpaperGallery wallpapers;
        private readonly FestiveOptions festive = new FestiveOptions();
        private readonly ToolStripMenuItem[] densities = new ToolStripMenuItem[3];
        private readonly string settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Frostlight Desktop", "settings.txt");
        private readonly bool chinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        private bool paused;
        private bool decorations;
        private bool wallpaperDepth = true;
        private bool galleryOpen;
        private int density = 2;
        private long previousFrame;
        private long desktopRefresh;
        private long fullscreenRefresh;
        private long wallpaperRefresh;
        private Overlay playingLayer;
        private bool disposed;

        internal SnowApp()
        {
            using (Process process = Process.GetCurrentProcess())
                processId = process.Id;
            ReadSettings();
            wallpapers = new WallpaperGallery(chinese);
            pauseItem = new ToolStripMenuItem(T("暂停飘雪", "Pause snowfall"), null,
                delegate { SetPaused(!paused); });
            var densityMenu = new ToolStripMenuItem(T("雪量", "Snowfall"));
            AddDensity(densityMenu, 1, T("小雪", "Light"));
            AddDensity(densityMenu, 2, T("中雪", "Medium"));
            AddDensity(densityMenu, 3, T("大雪", "Heavy"));
            densityMenu.DropDownItems.Add(new ToolStripSeparator());
            densityMenu.DropDownItems.Add(EffectToggle(T("只在窗口背后飘雪", "Snow behind windows"),
                festive.BehindWindows, delegate(bool value) { festive.BehindWindows = value; }));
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
            playItem = new ToolStripMenuItem(T("开始玩雪", "Play in the snow"), null, delegate { TogglePlay(); });
            menu.Items.Add(playItem);
            var effects = new ToolStripMenuItem(T("节日互动", "Winter activities"));
            effects.DropDownItems.Add(EffectToggle(T("彩灯与摇晃的树", "Lights and swaying fir"), festive.Lights,
                delegate(bool value) { festive.Lights = value; }));
            effects.DropDownItems.Add(EffectToggle(T("小企鹅", "Penguin"), festive.Pet,
                delegate(bool value) { festive.Pet = value; }));
            effects.DropDownItems.Add(EffectToggle(T("节日彩蛋", "Seasonal surprises"), festive.Surprises,
                delegate(bool value) { festive.Surprises = value; }));
            effects.DropDownItems.Add(EffectToggle(T("自动铲雪", "Automatic snowplow"), festive.AutoPlow,
                delegate(bool value) { festive.AutoPlow = value; }));
            effects.DropDownItems.Add(new ToolStripSeparator());
            effects.DropDownItems.Add(new ToolStripMenuItem(T("派出铲雪车", "Send the snowplow"), null,
                delegate { RunEffect(delegate(FestiveScene scene) { scene.RequestPlow(); }); }));
            effects.DropDownItems.Add(new ToolStripMenuItem(T("预览圣诞雪橇", "Preview Santa's sleigh"), null,
                delegate { RunEffect(delegate(FestiveScene scene) { scene.RequestSanta(); }); }));
            effects.DropDownItems.Add(new ToolStripMenuItem(T("放出小松鼠", "Let the squirrel out"), null,
                delegate { RunSurprise(WinterSurprise.Squirrel); }));
            effects.DropDownItems.Add(new ToolStripMenuItem(T("飘落礼物", "Drop holiday presents"), null,
                delegate { RunEffect(delegate(FestiveScene scene) { scene.RequestPresents(); }); }));
            effects.DropDownItems.Add(new ToolStripMenuItem(T("预览跨年倒数", "Preview New Year countdown"), null,
                delegate { RunEffect(delegate(FestiveScene scene) { scene.RequestCountdown(); }); }));
            effects.DropDownItems.Add(new ToolStripSeparator());
            effects.DropDownItems.Add(EffectToggle(T("暖白灯光", "Warm white lights"), festive.WarmLights,
                delegate(bool value) { festive.WarmLights = value; }));
            effects.DropDownItems.Add(EffectToggle(T("姜饼人与小麋鹿", "Gingerbread and reindeer"), festive.Characters,
                delegate(bool value) { festive.Characters = value; }));
            var moreSurprises = new ToolStripMenuItem(T("更多节日彩蛋", "More surprises"));
            AddSurprise(moreSurprises, T("可擦霜花", "Wipeable frost"), WinterSurprise.Frost);
            AddSurprise(moreSurprises, T("北极光", "Northern lights"), WinterSurprise.Aurora);
            AddSurprise(moreSurprises, T("流星", "Shooting star"), WinterSurprise.Meteor);
            AddSurprise(moreSurprises, T("一阵狂风", "Gust of wind"), WinterSurprise.Gust);
            AddSurprise(moreSurprises, T("雪人打招呼", "Waving snowman"), WinterSurprise.Snowman);
            AddSurprise(moreSurprises, T("雪球砸向玻璃", "Snowball to the glass"), WinterSurprise.Snowball);
            AddSurprise(moreSurprises, T("新年烟火", "New Year fireworks"), WinterSurprise.Fireworks);
            AddSurprise(moreSurprises, T("高速雪橇（三趟）", "Greased sled (three passes)"), WinterSurprise.Sled);
            effects.DropDownItems.Add(moreSurprises);
            menu.Items.Add(effects);
            var backgrounds = new ToolStripMenuItem(T("雪景壁纸", "Snow wallpapers"));
            backgrounds.DropDownItems.Add(new ToolStripMenuItem(T("预览、更换或恢复壁纸…", "Preview, apply or restore…"), null,
                delegate { ShowWallpapers(); }));
            backgrounds.DropDownItems.Add(EffectToggle(T("壁纸景深飘雪", "Snow inside the wallpaper"), wallpaperDepth,
                delegate(bool value) { wallpaperDepth = value; wallpaperRefresh = 0; }));
            menu.Items.Add(backgrounds);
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

        private void ShowWallpapers()
        {
            galleryOpen = true;
            try
            {
                foreach (Display display in displays.Values)
                    display.Layer.Hide();
                wallpapers.ShowDialog();
            }
            finally
            {
                galleryOpen = false;
                wallpaperRefresh = 0;
            }
        }

        private ToolStripMenuItem EffectToggle(string title, bool initial, Action<bool> update)
        {
            var item = new ToolStripMenuItem(title) { CheckOnClick = true, Checked = initial };
            item.CheckedChanged += delegate { update(item.Checked); SaveSettings(); };
            return item;
        }

        private void TogglePlay()
        {
            if (playingLayer != null)
            {
                playingLayer.EndPlay();
                return;
            }
            if (paused) SetPaused(false);
            RenderFrame(this, EventArgs.Empty);
            Point cursor = Cursor.Position;
            Display target = null;
            foreach (Display display in displays.Values)
            {
                if (display.Fullscreen) continue;
                if (target == null) target = display;
                if (!display.Bounds.Contains(cursor)) continue;
                target = display;
                break;
            }
            if (target != null && target.Layer.BeginPlay())
            {
                playingLayer = target.Layer;
                UpdateMenu();
            }
        }

        private void RunEffect(Action<FestiveScene> request)
        {
            if (paused) SetPaused(false);
            if (displays.Count == 0) RefreshDisplays();
            foreach (Display display in displays.Values)
                request(display.Layer.Festive);
        }

        private void AddSurprise(ToolStripMenuItem parent, string title, WinterSurprise effect)
        {
            parent.DropDownItems.Add(new ToolStripMenuItem(title, null, delegate { RunSurprise(effect); }));
        }

        private void RunSurprise(WinterSurprise effect)
        {
            if (paused) SetPaused(false);
            if (displays.Count == 0) RefreshDisplays();
            Display target = null;
            Point cursor = Cursor.Position;
            foreach (Display display in displays.Values)
            {
                if (display.Fullscreen) continue;
                if (target == null) target = display;
                if (!display.Bounds.Contains(cursor)) continue;
                target = display;
                break;
            }
            if (target != null) target.Layer.RequestSurprise(effect);
        }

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
            playItem.Text = playingLayer == null ? T("开始玩雪", "Play in the snow") : T("结束玩雪", "End snow play");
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
            if (galleryOpen)
                return;
            long now = clock.ElapsedMilliseconds;
            float elapsed = Math.Min(0.08f, (now - previousFrame) / 1000f);
            previousFrame = now;
            if (now >= desktopRefresh)
            {
                RefreshDisplays();
                desktopRefresh = now + 120;
            }
            if (now >= fullscreenRefresh)
            {
                foreach (Display display in displays.Values)
                    display.Fullscreen = DesktopWindows.IsFullscreen(display.Bounds, processId);
                fullscreenRefresh = now + 160;
            }
            if (now >= wallpaperRefresh)
            {
                int interval = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline
                    ? BatteryFrameInterval : AcFrameInterval;
                if (timer.Interval != interval) timer.Interval = interval;
                if (wallpaperDepth) wallpapers.Refresh();
                wallpaperRefresh = now + 2200;
            }

            Point cursor = Cursor.Position;
            DateTime localTime = DateTime.Now;
            foreach (Display display in displays.Values)
            {
                if (display.Fullscreen)
                {
                    display.Layer.Hide();
                    continue;
                }

                try
                {
                    int photoIndex = wallpaperDepth ? wallpapers.PhotoIndexFor(display.Bounds) : -1;
                    display.Layer.Render(cursor, elapsed, density, decorations, festive, photoIndex, localTime);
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
                    display = new Display(bounds, chinese);
                    display.Fullscreen = DesktopWindows.IsFullscreen(bounds, processId);
                    display.Layer.PlayEnded += delegate {
                        playingLayer = null;
                        UpdateMenu();
                    };
                    displays.Add(screen.DeviceName, display);
                }
                Rectangle workArea = Rectangle.Intersect(bounds, screen.WorkingArea);
                workArea.Offset(-bounds.X, -bounds.Y);
                display.Layer.SetDesktop(DesktopWindows.GetWindowLedges(bounds, processId, display.Layer.Occlusions), workArea);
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
                festive.Lights = ReadFlag(lines, 2, festive.Lights);
                festive.Pet = ReadFlag(lines, 3, festive.Pet);
                festive.Surprises = ReadFlag(lines, 4, festive.Surprises);
                festive.AutoPlow = ReadFlag(lines, 5, festive.AutoPlow);
                wallpaperDepth = ReadFlag(lines, 6, wallpaperDepth);
                festive.WarmLights = ReadFlag(lines, 7, festive.WarmLights);
                festive.Characters = ReadFlag(lines, 8, festive.Characters);
                festive.BehindWindows = ReadFlag(lines, 9, festive.BehindWindows);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static bool ReadFlag(string[] lines, int index, bool fallback)
        {
            bool value;
            return index < lines.Length && bool.TryParse(lines[index], out value) ? value : fallback;
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                string temporary = settingsPath + ".tmp";
                File.WriteAllLines(temporary, new string[] {
                    density.ToString(CultureInfo.InvariantCulture), decorations.ToString(),
                    festive.Lights.ToString(), festive.Pet.ToString(), festive.Surprises.ToString(),
                    festive.AutoPlow.ToString(), wallpaperDepth.ToString(), festive.WarmLights.ToString(),
                    festive.Characters.ToString(), festive.BehindWindows.ToString()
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
                if (playingLayer != null) playingLayer.EndPlay();
                wallpapers.Dispose();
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
