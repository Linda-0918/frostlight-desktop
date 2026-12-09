using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;

namespace Frostlight
{
    internal sealed class WallpaperGallery : IDisposable
    {
        internal static readonly string[] PhotoFiles = { "alaska-cabin.jpg", "finland-dusk.jpg", "alpine-cabin.jpg" };
        private static readonly string[] ChineseTitles = { "雪夜木屋", "芬兰雪林晚霞", "阿尔卑斯雪中木屋" };
        private static readonly string[] EnglishTitles = { "Snowy Cabin at Night", "Finnish Forest at Dusk", "Alpine Snow Cabin" };
        private static readonly string[] Credits = {
            "Lisa Hupp / USFWS  ·  Public domain", "yrjö jyske  ·  CC BY 4.0", "larsjuh  ·  CC BY 2.0"
        };
        private readonly string photoDirectory;
        private readonly string storage;
        private readonly string backupFile;
        private readonly bool chinese;
        private readonly Func<IWallpaperDesktop> open;
        private readonly Dictionary<Rectangle, int> active = new Dictionary<Rectangle, int>();

        internal WallpaperGallery(bool chinese) : this(chinese,
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "wallpapers"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Frostlight Desktop", "Wallpapers"),
            delegate { return new WindowsWallpaperDesktop(); })
        {
        }

        // The alternate backend lets the apply/restore flow be tested without changing Windows settings.
        internal WallpaperGallery(bool chinese, string photoDirectory, string storage, Func<IWallpaperDesktop> open)
        {
            this.chinese = chinese;
            this.photoDirectory = photoDirectory;
            this.storage = storage;
            this.open = open;
            backupFile = Path.Combine(storage, "previous-wallpaper.bin");
        }

        private string T(string zh, string en) { return chinese ? zh : en; }
        private string Title(int index) { return (chinese ? ChineseTitles : EnglishTitles)[index]; }

        internal int PhotoIndexFor(Rectangle screenBounds)
        {
            int photo;
            return active.TryGetValue(screenBounds, out photo) ? photo : -1;
        }

        internal void Refresh()
        {
            active.Clear();
            try
            {
                using (IWallpaperDesktop desktop = open())
                {
                    if (desktop.Position != WallpaperPosition.Fill || desktop.Mode != WallpaperMode.Picture) return;
                    foreach (WallpaperMonitor monitor in desktop.ReadMonitors())
                        for (int i = 0; i < PhotoFiles.Length; i++)
                            if (string.Equals(monitor.Path, Path.Combine(storage, PhotoFiles[i]), StringComparison.OrdinalIgnoreCase)
                                || string.Equals(monitor.Path, Path.Combine(photoDirectory, PhotoFiles[i]), StringComparison.OrdinalIgnoreCase))
                                active[monitor.Bounds] = i;
                }
            }
            catch (ExternalException) { }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void Apply(int photoIndex)
        {
            string image = Path.Combine(storage, PhotoFiles[photoIndex]);
            using (IWallpaperDesktop desktop = open())
            {
                Snapshot current = Capture(desktop);
                bool newBackup = !File.Exists(backupFile);
                Directory.CreateDirectory(storage);
                // The active image must survive moving or removing the portable folder.
                if (!File.Exists(image))
                    CopyNewFile(Path.Combine(photoDirectory, PhotoFiles[photoIndex]), image);
                if (newBackup)
                    WriteSnapshot(current);
                else
                    ReadSnapshot();

                try
                {
                    desktop.Position = WallpaperPosition.Fill;
                    desktop.SetImage(null, image);
                }
                catch
                {
                    // Restore the live state after a partial change; retain the backup if rollback fails.
                    RestoreSnapshot(desktop, current);
                    if (newBackup) File.Delete(backupFile);
                    throw;
                }
            }
            Refresh();
        }

        internal void Restore()
        {
            Snapshot original = ReadSnapshot();
            using (IWallpaperDesktop desktop = open())
            {
                Snapshot current = Capture(desktop);
                var attached = new HashSet<string>(current.Paths.Keys, StringComparer.OrdinalIgnoreCase);
                if (!original.SolidColor && !attached.SetEquals(original.Paths.Keys))
                    throw new InvalidOperationException(T("请重新连接应用壁纸时的显示器，再恢复原壁纸。",
                        "Reconnect the displays that were present when you applied the wallpaper, then restore it."));
                if (!original.SolidColor)
                    foreach (string path in original.Paths.Values)
                        if (!File.Exists(path))
                            throw new InvalidOperationException(T("原壁纸文件找不到。备份已保留。",
                                "An original wallpaper file is missing. The saved backup is still available."));
                try { RestoreSnapshot(desktop, original); }
                catch
                {
                    RestoreSnapshot(desktop, current);
                    throw;
                }
                File.Delete(backupFile);
            }
            Refresh();
        }

        private Snapshot Capture(IWallpaperDesktop desktop)
        {
            WallpaperMode mode = desktop.Mode;
            if (mode == WallpaperMode.Unsupported)
                throw new InvalidOperationException(T(
                    "当前背景使用聚焦或幻灯片。请先在 Windows 个性化中选择「图片」或「纯色」。",
                    "Your current background uses Spotlight or a slideshow. Choose Picture or Solid Color in Windows Personalization first."));

            List<WallpaperMonitor> monitors = desktop.ReadMonitors();
            if (monitors.Count == 0)
                throw new InvalidOperationException(T("Windows 没有报告可用的显示器。", "Windows reported no active displays."));
            var snapshot = new Snapshot {
                Position = desktop.Position,
                Color = desktop.BackgroundColor,
                SolidColor = mode == WallpaperMode.SolidColor || monitors.TrueForAll(
                    delegate(WallpaperMonitor monitor) { return string.IsNullOrEmpty(monitor.Path); })
            };
            foreach (WallpaperMonitor monitor in monitors)
            {
                if (!snapshot.SolidColor && !File.Exists(monitor.Path))
                    throw new InvalidOperationException(T("至少有一台显示器的原壁纸无法备份。请先在 Windows 个性化中选择图片。",
                        "At least one original wallpaper could not be saved. Choose a picture in Windows Personalization first."));
                snapshot.Paths.Add(monitor.Id, snapshot.SolidColor ? string.Empty : monitor.Path);
            }
            return snapshot;
        }

        private static void RestoreSnapshot(IWallpaperDesktop desktop, Snapshot snapshot)
        {
            if (!snapshot.SolidColor)
                foreach (KeyValuePair<string, string> photo in snapshot.Paths)
                    desktop.SetImage(photo.Key, photo.Value);
            desktop.Position = snapshot.Position;
            desktop.BackgroundColor = snapshot.Color;
            if (snapshot.SolidColor)
                desktop.ShowSolidColor();
        }

        private static void CopyNewFile(string source, string destination)
        {
            string temporary = destination + ".tmp";
            try
            {
                File.Copy(source, temporary, true);
                File.Move(temporary, destination);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private sealed class Snapshot
        {
            internal WallpaperPosition Position;
            internal uint Color;
            internal bool SolidColor;
            internal readonly Dictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private void WriteSnapshot(Snapshot snapshot)
        {
            string temporary = backupFile + ".tmp";
            try
            {
                using (var writer = new BinaryWriter(File.Create(temporary)))
                {
                    writer.Write(2);
                    writer.Write((int)snapshot.Position);
                    writer.Write(snapshot.Color);
                    writer.Write(snapshot.SolidColor);
                    writer.Write(snapshot.Paths.Count);
                    foreach (KeyValuePair<string, string> path in snapshot.Paths)
                    {
                        writer.Write(path.Key);
                        writer.Write(path.Value);
                    }
                    writer.Flush();
                    ((FileStream)writer.BaseStream).Flush(true);
                }
                File.Move(temporary, backupFile);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private Snapshot ReadSnapshot()
        {
            using (var reader = new BinaryReader(File.OpenRead(backupFile)))
            {
                int format = reader.ReadInt32();
                int position = reader.ReadInt32();
                uint color = reader.ReadUInt32();
                bool solidColor = reader.ReadBoolean();
                int count = reader.ReadInt32();
                if (format != 2 || position < 0 || position > (int)WallpaperPosition.Span
                    || count < 1 || count > 128 || reader.BaseStream.Length > 1024 * 1024)
                    throw new InvalidDataException(T("壁纸备份格式不受支持。", "The wallpaper backup format is not supported."));
                var snapshot = new Snapshot { Position = (WallpaperPosition)position, Color = color, SolidColor = solidColor };
                for (int i = 0; i < count; i++)
                {
                    string id = reader.ReadString();
                    string path = reader.ReadString();
                    if (string.IsNullOrEmpty(id) || (!solidColor && !Path.IsPathRooted(path)) || snapshot.Paths.ContainsKey(id))
                        throw new InvalidDataException(T("壁纸备份包含无效的记录。", "The wallpaper backup contains an invalid record."));
                    snapshot.Paths.Add(id, path);
                }
                return snapshot;
            }
        }

        internal void ShowDialog()
        {
            try
            {
                using (var form = new GalleryWindow(this))
                    form.ShowDialog();
            }
            catch (ArgumentException) { ShowError(T("无法读取壁纸照片。请确认便携版已完整解压。",
                "The wallpaper photos could not be opened. Make sure the portable archive was fully extracted.")); }
            catch (IOException error) { ShowError(error.Message); }
            catch (UnauthorizedAccessException error) { ShowError(error.Message); }
        }

        private void ShowError(string message)
        {
            MessageBox.Show(message, T("Frostlight 壁纸", "Frostlight Wallpapers"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public void Dispose() { active.Clear(); }

        private sealed class GalleryWindow : Form
        {
            private static readonly Color Surface = Color.FromArgb(18, 33, 75);
            private static readonly Color PanelColor = Color.FromArgb(31, 69, 116);
            private static readonly Color Sky = Color.FromArgb(109, 189, 248);
            private static readonly Color Mint = Color.FromArgb(163, 242, 221);
            private static readonly Color Gold = Color.FromArgb(255, 211, 130);
            private static readonly Color Berry = Color.FromArgb(113, 53, 99);
            private static readonly Color Ink = Color.FromArgb(242, 249, 255);
            private static readonly Color Dim = Color.FromArgb(191, 218, 248);
            private static readonly Color DarkInk = Color.FromArgb(12, 31, 60);
            private readonly WallpaperGallery gallery;
            private readonly Bitmap[] photos = new Bitmap[PhotoFiles.Length];
            private readonly Button[] picks = new Button[PhotoFiles.Length];
            private readonly PictureBox preview = new PictureBox();
            private readonly Label credit = new Label();
            private readonly Label status = new Label();
            private readonly Font interfaceFont;
            private Button restore;
            private int selected;

            internal GalleryWindow(WallpaperGallery gallery)
            {
                this.gallery = gallery;
                Text = gallery.T("Frostlight 雪景壁纸", "Frostlight Winter Wallpapers");
                StartPosition = FormStartPosition.CenterScreen;
                FormBorderStyle = FormBorderStyle.Sizable;
                AutoScaleMode = AutoScaleMode.Dpi;
                interfaceFont = new Font(gallery.T("Microsoft YaHei UI", "Segoe UI"), 10f, FontStyle.Regular);
                Font = interfaceFont;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowIcon = false;
                ShowInTaskbar = false;
                ClientSize = new Size(780, 550);
                MinimumSize = new Size(590, 390);
                BackColor = Surface;
                ForeColor = Ink;
                DoubleBuffered = true;
                try
                {
                    Build();
                    int current = gallery.PhotoIndexFor(Screen.PrimaryScreen.Bounds);
                    SelectPhoto(current < 0 ? 0 : current);
                    UpdateRestoreButton();
                }
                catch { Dispose(); throw; }
            }

            private void Build()
            {
                var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 5, Dock = DockStyle.Fill,
                    Padding = new Padding(18), GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
                    BackColor = Color.Transparent };
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
                Controls.Add(layout);

                preview.Dock = DockStyle.Fill;
                preview.SizeMode = PictureBoxSizeMode.Zoom;
                preview.BackColor = Color.FromArgb(8, 23, 54);
                preview.Margin = new Padding(0, 0, 0, 8);
                preview.Paint += delegate(object sender, PaintEventArgs e) {
                    using (var frame = new Pen(Sky))
                        e.Graphics.DrawRectangle(frame, 0, 0, preview.Width - 1, preview.Height - 1);
                };
                layout.Controls.Add(preview, 0, 0);

                var choices = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill,
                    Margin = Padding.Empty, BackColor = Color.Transparent };
                layout.Controls.Add(choices, 0, 1);
                for (int i = 0; i < photos.Length; i++)
                {
                    int index = i;
                    choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / photos.Length));
                    photos[i] = LoadPreview(Path.Combine(gallery.photoDirectory, PhotoFiles[i]));
                    picks[i] = ActionButton(gallery.Title(i), delegate { SelectPhoto(index); });
                    picks[i].Dock = DockStyle.Fill;
                    choices.Controls.Add(picks[i], i, 0);
                }

                credit.Dock = DockStyle.Fill;
                credit.TextAlign = ContentAlignment.MiddleLeft;
                credit.ForeColor = Dim;
                layout.Controls.Add(credit, 0, 2);
                status.Dock = DockStyle.Fill;
                status.TextAlign = ContentAlignment.MiddleLeft;
                status.ForeColor = Dim;
                status.Text = gallery.T("应用到所有显示器。可随时恢复原壁纸。", "Applies to all displays. You can restore your previous wallpaper.");
                layout.Controls.Add(status, 0, 3);

                var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
                    Margin = Padding.Empty, WrapContents = false, BackColor = Color.Transparent };
                var close = ActionButton(gallery.T("关闭", "Close"), delegate { Close(); });
                close.DialogResult = DialogResult.Cancel;
                CancelButton = close;
                actions.Controls.Add(close);
                var apply = ActionButton(gallery.T("应用壁纸", "Apply Wallpaper"), ApplySelected);
                SetButtonColors(apply, Gold, DarkInk, Color.FromArgb(255, 228, 174), Color.FromArgb(255, 232, 181));
                actions.Controls.Add(apply);
                restore = ActionButton(gallery.T("恢复原壁纸", "Restore Previous"), RestorePrevious);
                actions.Controls.Add(restore);
                layout.Controls.Add(actions, 0, 4);
            }

            private void ApplySelected()
            {
                RunWallpaperChange(delegate { gallery.Apply(selected); },
                    gallery.T("已应用壁纸。", "Wallpaper applied."));
            }

            private void RestorePrevious()
            {
                RunWallpaperChange(gallery.Restore, gallery.T("已恢复原壁纸。", "Previous wallpaper restored."));
            }

            private void RunWallpaperChange(Action change, string success)
            {
                try
                {
                    change();
                    status.Text = success;
                }
                catch (IOException error) { gallery.ShowError(error.Message); }
                catch (UnauthorizedAccessException error) { gallery.ShowError(error.Message); }
                catch (ExternalException error) { gallery.ShowError(error.Message); }
                catch (SecurityException error) { gallery.ShowError(error.Message); }
                catch (InvalidOperationException error) { gallery.ShowError(error.Message); }
                finally { UpdateRestoreButton(); }
            }

            private void UpdateRestoreButton()
            {
                restore.Enabled = File.Exists(gallery.backupFile);
                SetButtonColors(restore, restore.Enabled ? Berry : Color.FromArgb(143, 123, 160),
                    Ink, Color.FromArgb(225, 143, 191), Color.FromArgb(142, 66, 122));
            }

            private static Button ActionButton(string text, Action action)
            {
                var button = new Button { Text = text, AutoSize = true, Height = 35, MinimumSize = new Size(100, 34),
                    UseVisualStyleBackColor = false, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
                SetButtonColors(button, PanelColor, Ink, Sky, Color.FromArgb(42, 90, 147));
                button.Click += delegate { action(); };
                button.Enter += delegate { button.FlatAppearance.BorderSize = 2; };
                button.Leave += delegate { button.FlatAppearance.BorderSize = 1; };
                return button;
            }

            private static void SetButtonColors(Button button, Color fill, Color text, Color border, Color hover)
            {
                button.BackColor = fill;
                button.ForeColor = text;
                button.FlatAppearance.BorderColor = border;
                button.FlatAppearance.MouseOverBackColor = hover;
                button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(hover, .08f);
            }

            private void SelectPhoto(int index)
            {
                selected = index;
                preview.Image = photos[index];
                credit.Text = Credits[index];
                for (int i = 0; i < picks.Length; i++)
                {
                    if (i == index)
                        SetButtonColors(picks[i], Mint, DarkInk, Color.FromArgb(224, 255, 248), Color.FromArgb(198, 255, 243));
                    else
                        SetButtonColors(picks[i], PanelColor, Ink, Sky, Color.FromArgb(42, 90, 147));
                }
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                if (ClientRectangle.Width < 1 || ClientRectangle.Height < 1) return;
                using (var gradient = new LinearGradientBrush(ClientRectangle,
                    Color.FromArgb(42, 73, 150), Surface, 76f))
                    e.Graphics.FillRectangle(gradient, ClientRectangle);
            }

            private static Bitmap LoadPreview(string path)
            {
                using (var photo = Image.FromFile(path))
                {
                    return new Bitmap(photo, new Size(960, (int)Math.Round(960.0 * photo.Height / photo.Width)));
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && photos != null)
                {
                    preview.Image = null;
                    foreach (Bitmap photo in photos)
                        if (photo != null) photo.Dispose();
                }
                base.Dispose(disposing);
                if (disposing && interfaceFont != null) interfaceFont.Dispose();
            }
        }
    }
}
