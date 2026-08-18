using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PyIDM
{
    public class MainForm : Form
    {
        // ── Engine & State ──────────────────────────────────────────────
        private readonly DownloadEngine _engine = new();
        private readonly System.Windows.Forms.Timer _refreshTimer;
        private readonly List<ListViewItem> _allItems = new();
        private string _activeCategory = "All";

        // ── Controls ────────────────────────────────────────────────────
        private MenuStrip _menuStrip = null!;
        private ToolStrip _toolStrip = null!;
        private SplitContainer _splitContainer = null!;
        private TreeView _categoryTree = null!;
        private ListView _downloadList = null!;
        private StatusStrip _statusStrip = null!;
        private ToolStripStatusLabel _lblActive = null!;
        private ToolStripStatusLabel _lblPaused = null!;
        private ToolStripStatusLabel _lblCompleted = null!;
        private ToolStripStatusLabel _lblFailed = null!;
        private ToolStripStatusLabel _lblSpeed = null!;
        private ContextMenuStrip _contextMenu = null!;

        // ── Construction ────────────────────────────────────────────────
        public MainForm()
        {
            InitializeComponent();
            WireEngine();
            _refreshTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _refreshTimer.Tick += (_, _) => RefreshList();
            _refreshTimer.Start();
        }

        // ── Component Setup ─────────────────────────────────────────────
        private void InitializeComponent()
        {
            SuspendLayout();

            // Form
            Text = "PyIDM";
            Size = new Size(1050, 680);
            MinimumSize = new Size(850, 500);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = DarkColors.Base;
            ForeColor = DarkColors.Text;
            Font = new Font("Segoe UI", 9f);
            KeyPreview = true;
            KeyDown += MainForm_KeyDown;

            BuildMenuStrip();
            BuildToolStrip();
            BuildContextMenu();
            BuildSplitContainer();
            BuildStatusStrip();

            Controls.Add(_downloadList);
            Controls.Add(_splitContainer);
            Controls.Add(_toolStrip);
            Controls.Add(_menuStrip);
            Controls.Add(_statusStrip);

            MainMenuStrip = _menuStrip;
            ResumeLayout();
        }

        // ── Menu Strip ──────────────────────────────────────────────────
        private void BuildMenuStrip()
        {
            _menuStrip = new MenuStrip
            {
                BackColor = DarkColors.Mantle,
                ForeColor = DarkColors.Text,
                Renderer = new DarkMenuRenderer()
            };

            // File
            var fileMenu = new ToolStripMenuItem("File");
            fileMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                MakeMenuItem("New Download", Keys.Control | Keys.N, (_, _) => ShowAddUrlDialog()),
                MakeMenuItem("Paste URL", Keys.Control | Keys.V, (_, _) => PasteUrlFromClipboard()),
                MakeMenuItem("Import URLs…", Keys.None, (_, _) => ImportUrlsFromFile()),
                new ToolStripSeparator(),
                MakeMenuItem("Exit", Keys.Alt | Keys.F4, (_, _) => Close())
            });

            // Edit
            var editMenu = new ToolStripMenuItem("Edit");
            editMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                MakeMenuItem("Select All", Keys.Control | Keys.A, (_, _) => SelectAllItems()),
                MakeMenuItem("Delete", Keys.Delete, (_, _) => DeleteSelected())
            });

            // Downloads
            var dlMenu = new ToolStripMenuItem("Downloads");
            dlMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                MakeMenuItem("Resume All", Keys.None, (_, _) => ResumeAll()),
                MakeMenuItem("Pause All", Keys.None, (_, _) => PauseAll()),
                MakeMenuItem("Clear Completed", Keys.None, (_, _) => ClearCompleted())
            });

            // Help
            var helpMenu = new ToolStripMenuItem("Help");
            helpMenu.DropDownItems.Add(MakeMenuItem("About", Keys.None, (_, _) => ShowAbout()));

            _menuStrip.Items.AddRange(new ToolStripItem[] { fileMenu, editMenu, dlMenu, helpMenu });
        }

        private static ToolStripMenuItem MakeMenuItem(string text, Keys shortcut, EventHandler handler)
        {
            var item = new ToolStripMenuItem(text);
            if (shortcut != Keys.None) item.ShortcutKeys = shortcut;
            item.Click += handler;
            return item;
        }

        // ── Tool Strip ──────────────────────────────────────────────────
        private void BuildToolStrip()
        {
            _toolStrip = new ToolStrip
            {
                BackColor = DarkColors.Mantle,
                ForeColor = DarkColors.Text,
                Renderer = new DarkToolStripRenderer(),
                GripStyle = ToolStripGripStyle.Hidden,
                Padding = new Padding(6, 2, 6, 2),
                ImageScalingSize = new Size(20, 20)
            };

            _toolStrip.Items.AddRange(new ToolStripItem[]
            {
                MakeToolStripButton("New Download", "＋", (_, _) => ShowAddUrlDialog()),
                MakeToolStripButton("Paste URL", "📋", (_, _) => PasteUrlFromClipboard()),
                new ToolStripSeparator(),
                MakeToolStripButton("Resume", "▶", (_, _) => ResumeSelected()),
                MakeToolStripButton("Pause", "⏸", (_, _) => PauseSelected()),
                MakeToolStripButton("Cancel", "⏹", (_, _) => CancelSelected()),
                MakeToolStripButton("Delete", "✕", (_, _) => DeleteSelected()),
                new ToolStripSeparator(),
                MakeToolStripButton("Settings", "⚙", (_, _) => ShowSettings())
            });
        }

        private static ToolStripButton MakeToolStripButton(string text, string glyph, EventHandler handler)
        {
            var btn = new ToolStripButton(text)
            {
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Font = new Font("Segoe UI", 14f),
                ForeColor = DarkColors.Subtext0,
                Text = glyph,
                ToolTipText = text,
                Padding = new Padding(4, 0, 4, 0)
            };
            btn.Click += handler;
            return btn;
        }

        // ── Context Menu ────────────────────────────────────────────────
        private void BuildContextMenu()
        {
            _contextMenu = new ContextMenuStrip
            {
                Renderer = new DarkMenuRenderer(),
                BackColor = DarkColors.Surface0,
                ForeColor = DarkColors.Text
            };
            _contextMenu.Items.AddRange(new ToolStripItem[]
            {
                MakeMenuItem("Resume", Keys.None, (_, _) => ResumeSelected()),
                MakeMenuItem("Pause", Keys.None, (_, _) => PauseSelected()),
                MakeMenuItem("Cancel", Keys.None, (_, _) => CancelSelected()),
                new ToolStripSeparator(),
                MakeMenuItem("Copy URL", Keys.None, (_, _) => CopySelectedUrl()),
                MakeMenuItem("Open Folder", Keys.None, (_, _) => OpenSelectedFolder()),
                new ToolStripSeparator(),
                MakeMenuItem("Delete", Keys.None, (_, _) => DeleteSelected())
            });
        }

        // ── Split Container (Categories + List) ─────────────────────────
        private void BuildSplitContainer()
        {
            _splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                BackColor = DarkColors.Base,
                SplitterDistance = 170,
                SplitterWidth = 3,
                FixedPanel = FixedPanel.Panel1
            };
            _splitContainer.Panel1.BackColor = DarkColors.Mantle;
            _splitContainer.Panel2.BackColor = DarkColors.Base;

            BuildCategoryTree();
            BuildDownloadList();

            _splitContainer.Panel1.Controls.Add(_categoryTree);
            _splitContainer.Panel2.Controls.Add(_downloadList);
        }

        private void BuildCategoryTree()
        {
            _categoryTree = new TreeView
            {
                Dock = DockStyle.Fill,
                BackColor = DarkColors.Mantle,
                ForeColor = DarkColors.Text,
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 10f),
                ShowLines = false,
                ShowPlusMinus = false,
                ShowRootLines = false,
                FullRowSelect = true,
                HideSelection = false,
                ItemHeight = 36,
                Padding = new Padding(4, 8, 0, 8),
                ShowNodeToolTips = true
            };
            _categoryTree.DrawMode = TreeViewDrawMode.OwnerDrawText;
            _categoryTree.DrawNode += CategoryTree_DrawNode;

            string[] categories = { "All", "General", "Documents", "Music", "Videos", "Images", "Software", "Archives" };
            string[] icons = { "📁", "📄", "📝", "🎵", "🎬", "🖼", "💿", "📦" };

            for (int i = 0; i < categories.Length; i++)
            {
                var node = new TreeNode($"  {icons[i]}  {categories[i]}") { Tag = categories[i] };
                _categoryTree.Nodes.Add(node);
            }

            _categoryTree.SelectedNode = _categoryTree.Nodes[0];
            _categoryTree.AfterSelect += (_, e) =>
            {
                if (e.Node?.Tag is string cat)
                {
                    _activeCategory = cat;
                    RefreshList();
                }
            };
        }

        private void CategoryTree_DrawNode(object? sender, DrawTreeNodeEventArgs e)
        {
            var tree = (TreeView)sender!;
            bool isSelected = (e.Node == tree.SelectedNode);

            var bgColor = isSelected ? DarkColors.Surface0 : DarkColors.Mantle;
            var fgColor = isSelected ? DarkColors.Text : DarkColors.Subtext0;

            using var bgBrush = new SolidBrush(bgColor);
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

            if (isSelected)
            {
                using var borderPen = new Pen(DarkColors.Blue, 2);
                e.Graphics.DrawRectangle(borderPen, 0, e.Bounds.Y, tree.Width - 1, e.Bounds.Height - 1);
            }

            TextRenderer.DrawText(e.Graphics, e.Node.Text, tree.Font, e.Bounds, fgColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }

        // ── Download List View ──────────────────────────────────────────
        private void BuildDownloadList()
        {
            _downloadList = new ListView
            {
                Dock = DockStyle.Fill,
                BackColor = DarkColors.Base,
                ForeColor = DarkColors.Text,
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 9.5f),
                View = View.Details,
                FullRowSelect = true,
                OwnerDraw = true,
                MultiSelect = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                GridLines = false,
                ContextMenuStrip = _contextMenu
            };

            _downloadList.Columns.AddRange(new[]
            {
                new ColumnHeader { Text = "File Name", Width = 320 },
                new ColumnHeader { Text = "Size", Width = 90, TextAlign = HorizontalAlignment.Right },
                new ColumnHeader { Text = "Progress", Width = 140, TextAlign = HorizontalAlignment.Center },
                new ColumnHeader { Text = "Speed", Width = 90, TextAlign = HorizontalAlignment.Right },
                new ColumnHeader { Text = "ETA", Width = 80, TextAlign = HorizontalAlignment.Center },
                new ColumnHeader { Text = "Status", Width = 100, TextAlign = HorizontalAlignment.Center }
            });

            _downloadList.DrawColumnHeader += DownloadList_DrawColumnHeader;
            _downloadList.DrawSubItem += DownloadList_DrawSubItem;
            _downloadList.DoubleClick += (_, _) => OpenSelectedFolder();
        }

        private void DownloadList_DrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            using var bg = new SolidBrush(DarkColors.Mantle);
            e.Graphics.FillRectangle(bg, e.Bounds);

            e.Graphics.DrawLine(new Pen(DarkColors.Surface1), e.Bounds.Left, e.Bounds.Bottom - 1,
                e.Bounds.Right, e.Bounds.Bottom - 1);

            var rect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, _downloadList.Font, rect,
                DarkColors.Subtext0, TextFormatFlags.VerticalCenter | e.Header.TextAlign switch
                {
                    HorizontalAlignment.Right => TextFormatFlags.Right,
                    HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
                    _ => TextFormatFlags.Left
                });
        }

        private void DownloadList_DrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            if (e.Item.Tag is not DownloadInfo info) return;

            bool isSelected = (e.Item.Selected);
            var bgColor = isSelected ? DarkColors.Surface1 : (e.ItemIndex % 2 == 0 ? DarkColors.Base : DarkColors.Mantle);
            var fgColor = DarkColors.Text;

            using var bgBrush = new SolidBrush(bgColor);
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

            var cellRect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height);

            switch (e.ColumnIndex)
            {
                case 0: // File Name
                    var statusIcon = info.Status switch
                    {
                        DownloadStatus.Downloading => "⬇",
                        DownloadStatus.Paused => "⏸",
                        DownloadStatus.Completed => "✓",
                        DownloadStatus.Failed => "✗",
                        DownloadStatus.Pending => "◎",
                        DownloadStatus.Queued => "⋯",
                        _ => ""
                    };
                    var iconColor = info.Status switch
                    {
                        DownloadStatus.Downloading => DarkColors.Blue,
                        DownloadStatus.Completed => DarkColors.Green,
                        DownloadStatus.Failed => DarkColors.Red,
                        DownloadStatus.Paused => DarkColors.Yellow,
                        _ => DarkColors.Subtext0
                    };
                    using (var iconBrush = new SolidBrush(iconColor))
                    {
                        var iconRect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + 2, 24, e.Bounds.Height - 4);
                        TextRenderer.DrawText(e.Graphics, statusIcon, new Font("Segoe UI", 12f), iconRect,
                            iconColor, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    }
                    var textRect = new Rectangle(e.Bounds.X + 30, e.Bounds.Y, e.Bounds.Width - 36, e.Bounds.Height);
                    TextRenderer.DrawText(e.Graphics, info.FileName, _downloadList.Font, textRect,
                        fgColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                    break;

                case 1: // Size
                    var sizeText = info.FileSize > 0 ? FormatBytes(info.FileSize) : "—";
                    TextRenderer.DrawText(e.Graphics, sizeText, _downloadList.Font, cellRect,
                        DarkColors.Subtext0,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                    break;

                case 2: // Progress
                    DrawProgressBar(e.Graphics, e.Bounds, info);
                    break;

                case 3: // Speed
                    var speedText = info.Status == DownloadStatus.Downloading ? FormatBytes(info.Speed) + "/s" : "—";
                    TextRenderer.DrawText(e.Graphics, speedText, _downloadList.Font, cellRect,
                        info.Status == DownloadStatus.Downloading ? DarkColors.Teal : DarkColors.Subtext0,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                    break;

                case 4: // ETA
                    var etaText = info.Status == DownloadStatus.Downloading && !string.IsNullOrEmpty(info.ETA) && info.ETA != "∞"
                        ? info.ETA
                        : "—";
                    TextRenderer.DrawText(e.Graphics, etaText, _downloadList.Font, cellRect,
                        DarkColors.Subtext0,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    break;

                case 5: // Status
                    var statusText = info.Status.ToString();
                    var statusColor = info.Status switch
                    {
                        DownloadStatus.Downloading => DarkColors.Blue,
                        DownloadStatus.Completed => DarkColors.Green,
                        DownloadStatus.Failed => DarkColors.Red,
                        DownloadStatus.Paused => DarkColors.Yellow,
                        _ => DarkColors.Subtext0
                    };
                    TextRenderer.DrawText(e.Graphics, statusText, _downloadList.Font, cellRect,
                        statusColor,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    break;
            }

            if (isSelected)
            {
                using var selPen = new Pen(DarkColors.Blue, 1);
                e.Graphics.DrawRectangle(selPen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
            }
        }

        private void DrawProgressBar(Graphics g, Rectangle bounds, DownloadInfo info)
        {
            int barH = 18;
            int barY = bounds.Y + (bounds.Height - barH) / 2;
            var barRect = new Rectangle(bounds.X + 8, barY, bounds.Width - 16, barH);

            // Track
            using (var trackBrush = new SolidBrush(DarkColors.Surface0))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                FillRoundedRect(g, trackBrush, barRect, 4);
            }

            // Fill
            float pct = (float)Math.Clamp(info.Progress, 0.0, 100.0);
            if (pct > 0)
            {
                int fillW = (int)((barRect.Width - 4) * (pct / 100f));
                if (fillW > 0)
                {
                    var fillRect = new Rectangle(barRect.X + 2, barRect.Y + 2, fillW, barRect.Height - 4);
                    var barColor = info.Status switch
                    {
                        DownloadStatus.Completed => DarkColors.Green,
                        DownloadStatus.Failed => DarkColors.Red,
                        _ => DarkColors.Mauve
                    };
                    using var fillBrush = new SolidBrush(barColor);
                    FillRoundedRect(g, fillBrush, fillRect, 3);
                }
            }

            // Text
            var pctText = $"{pct:F1}%";
            TextRenderer.DrawText(g, pctText, new Font("Segoe UI", 8f, FontStyle.Bold), barRect,
                DarkColors.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

            g.SmoothingMode = SmoothingMode.Default;
        }

        private static void FillRoundedRect(Graphics g, Brush brush, Rectangle rect, int radius)
        {
            int d = radius * 2;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(brush, path);
        }

        // ── Status Strip ────────────────────────────────────────────────
        private void BuildStatusStrip()
        {
            _statusStrip = new StatusStrip
            {
                BackColor = DarkColors.Mantle,
                SizingGrip = false,
                Renderer = new DarkToolStripRenderer()
            };

            _lblActive = new ToolStripStatusLabel("Active: 0") { ForeColor = DarkColors.Blue };
            _lblPaused = new ToolStripStatusLabel("Paused: 0") { ForeColor = DarkColors.Yellow };
            _lblCompleted = new ToolStripStatusLabel("Completed: 0") { ForeColor = DarkColors.Green };
            _lblFailed = new ToolStripStatusLabel("Failed: 0") { ForeColor = DarkColors.Red };

            var spacer = new ToolStripStatusLabel { Spring = true };

            _lblSpeed = new ToolStripStatusLabel("Total: 0 B/s") { ForeColor = DarkColors.Teal };

            _statusStrip.Items.AddRange(new ToolStripItem[]
            {
                _lblActive, CreateSep(),
                _lblPaused, CreateSep(),
                _lblCompleted, CreateSep(),
                _lblFailed, spacer,
                _lblSpeed
            });
        }

        private static ToolStripStatusLabel CreateSep()
            => new("│") { ForeColor = DarkColors.Surface2 };

        // ── Engine Wiring ───────────────────────────────────────────────
        private void WireEngine()
        {
            _engine.OnUpdate += info =>
            {
                // OnUpdate fires from a background thread; marshal to UI
                if (InvokeRequired)
                    BeginInvoke(() => ApplyUpdate(info));
                else
                    ApplyUpdate(info);
            };
        }

        private void ApplyUpdate(DownloadInfo info)
        {
            // Find existing item or add new
            ListViewItem? item = null;
            foreach (ListViewItem li in _downloadList.Items)
            {
                if (li.Tag is DownloadInfo existing && existing.Url == info.Url)
                {
                    item = li;
                    break;
                }
            }

            if (item != null)
            {
                item.Tag = info;
                item.Text = info.FileName;
                _downloadList.Invalidate();
            }
            else
            {
                var newItem = new ListViewItem { Tag = info, Text = info.FileName };
                _downloadList.Items.Add(newItem);
                _allItems.Add(newItem);
            }

            UpdateStatusBar();
        }

        // ── Refresh Loop ────────────────────────────────────────────────
        private void RefreshList()
        {
            UpdateStatusBar();

            // Sync items from engine state if needed
            foreach (ListViewItem li in _downloadList.Items)
            {
                if (li.Tag is DownloadInfo info)
                    _downloadList.Invalidate(li.Bounds);
            }
        }

        private void UpdateStatusBar()
        {
            int active = 0, paused = 0, completed = 0, failed = 0;
            double totalSpeed = 0;

            foreach (ListViewItem li in _downloadList.Items)
            {
                if (li.Tag is not DownloadInfo info) continue;
                switch (info.Status)
                {
                    case DownloadStatus.Downloading:
                        active++;
                        totalSpeed += info.Speed;
                        break;
                    case DownloadStatus.Paused: paused++; break;
                    case DownloadStatus.Completed: completed++; break;
                    case DownloadStatus.Failed: failed++; break;
                }
            }

            _lblActive.Text = $"Active: {active}";
            _lblPaused.Text = $"Paused: {paused}";
            _lblCompleted.Text = $"Completed: {completed}";
            _lblFailed.Text = $"Failed: {failed}";
            _lblSpeed.Text = $"Total: {FormatBytes(totalSpeed)}/s";
        }

        // ── Actions ─────────────────────────────────────────────────────
        private void ShowAddUrlDialog()
        {
            using var dlg = new Form
            {
                Text = "Add Download",
                Size = new Size(520, 260),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = DarkColors.Base,
                ForeColor = DarkColors.Text,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false
            };

            var lblUrl = new Label { Text = "URL:", AutoSize = true, Location = new Point(16, 20), ForeColor = DarkColors.Subtext0 };
            var txtUrl = new TextBox
            {
                Location = new Point(16, 44),
                Width = 470,
                BackColor = DarkColors.Surface0,
                ForeColor = DarkColors.Text,
                BorderStyle = BorderStyle.FixedSingle
            };

            var lblCat = new Label { Text = "Category:", AutoSize = true, Location = new Point(16, 82), ForeColor = DarkColors.Subtext0 };
            var cmbCat = new ComboBox
            {
                Location = new Point(16, 106),
                Width = 200,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = DarkColors.Surface0,
                ForeColor = DarkColors.Text,
                FlatStyle = FlatStyle.Flat
            };
            cmbCat.Items.AddRange(new object[] { "General", "Documents", "Music", "Videos", "Images", "Software", "Archives" });
            cmbCat.SelectedIndex = 0;

            var btnOk = new Button
            {
                Text = "Download",
                Location = new Point(280, 150),
                Width = 100,
                Height = 32,
                BackColor = DarkColors.Mauve,
                ForeColor = DarkColors.Base,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK
            };
            var btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(390, 150),
                Width = 100,
                Height = 32,
                BackColor = DarkColors.Surface2,
                ForeColor = DarkColors.Text,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel
            };

            dlg.Controls.AddRange(new Control[] { lblUrl, txtUrl, lblCat, cmbCat, btnOk, btnCancel });
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;

            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(txtUrl.Text))
            {
                StartNewDownload(txtUrl.Text.Trim(), cmbCat.SelectedItem?.ToString() ?? "General");
            }
        }

        private void StartNewDownload(string url, string category)
        {
            string fileName = Path.GetFileName(new Uri(url).AbsolutePath);
            if (string.IsNullOrEmpty(fileName)) fileName = "download";

            var info = new DownloadInfo
            {
                Url = url,
                FileName = fileName,
                FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", fileName),
                Category = category,
                CreatedAt = DateTime.Now
            };

            string id = _engine.StartDownload(info);

            var item = new ListViewItem { Tag = info, Text = info.FileName };
            _downloadList.Items.Add(item);
            _allItems.Add(item);
            UpdateStatusBar();
        }

        private void PasteUrlFromClipboard()
        {
            string? text = Clipboard.GetText(TextDataFormat.Text);
            if (!string.IsNullOrWhiteSpace(text) && Uri.TryCreate(text.Trim(), UriKind.Absolute, out _))
            {
                StartNewDownload(text.Trim(), "General");
            }
        }

        private void ImportUrlsFromFile()
        {
            using var ofd = new OpenFileDialog
            {
                Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
                Title = "Import URLs from file"
            };
            if (ofd.ShowDialog() == DialogResult.OK)
            {
                var urls = File.ReadAllLines(ofd.FileName)
                    .Select(l => l.Trim())
                    .Where(l => !string.IsNullOrEmpty(l) && Uri.TryCreate(l, UriKind.Absolute, out _));

                foreach (string url in urls)
                    StartNewDownload(url, "General");
            }
        }

        private void ResumeSelected()
        {
            foreach (ListViewItem item in _downloadList.SelectedItems)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Paused)
                {
                    info.Status = DownloadStatus.Pending;
                    _engine.ResumeDownload(info.Url, info);
                    _downloadList.Invalidate(item.Bounds);
                }
            }
            UpdateStatusBar();
        }

        private void PauseSelected()
        {
            foreach (ListViewItem item in _downloadList.SelectedItems)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Downloading)
                {
                    _engine.PauseDownload(info.Url);
                    _downloadList.Invalidate(item.Bounds);
                }
            }
            UpdateStatusBar();
        }

        private void CancelSelected()
        {
            foreach (ListViewItem item in _downloadList.SelectedItems)
            {
                if (item.Tag is DownloadInfo info)
                {
                    _engine.CancelDownload(info.Url);
                    _downloadList.Invalidate(item.Bounds);
                }
            }
            UpdateStatusBar();
        }

        private void DeleteSelected()
        {
            if (_downloadList.SelectedItems.Count == 0) return;

            var confirm = MessageBox.Show(
                $"Delete {_downloadList.SelectedItems.Count} item(s)?",
                "Confirm Delete",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes) return;

            var toRemove = new List<ListViewItem>();
            foreach (ListViewItem item in _downloadList.SelectedItems)
            {
                if (item.Tag is DownloadInfo info)
                {
                    _engine.CancelDownload(info.Url);
                    _allItems.Remove(item);
                }
                toRemove.Add(item);
            }

            foreach (var item in toRemove)
                _downloadList.Items.Remove(item);

            UpdateStatusBar();
        }

        private void ResumeAll()
        {
            foreach (ListViewItem item in _downloadList.Items)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Paused)
                {
                    info.Status = DownloadStatus.Pending;
                    _engine.ResumeDownload(info.Url, info);
                    _downloadList.Invalidate(item.Bounds);
                }
            }
            UpdateStatusBar();
        }

        private void PauseAll()
        {
            foreach (ListViewItem item in _downloadList.Items)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Downloading)
                {
                    _engine.PauseDownload(info.Url);
                    _downloadList.Invalidate(item.Bounds);
                }
            }
            UpdateStatusBar();
        }

        private void ClearCompleted()
        {
            var toRemove = new List<ListViewItem>();
            foreach (ListViewItem item in _downloadList.Items)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Completed)
                {
                    _allItems.Remove(item);
                    toRemove.Add(item);
                }
            }
            foreach (var item in toRemove)
                _downloadList.Items.Remove(item);

            UpdateStatusBar();
        }

        private void CopySelectedUrl()
        {
            if (_downloadList.SelectedItems.Count > 0 &&
                _downloadList.SelectedItems[0].Tag is DownloadInfo info)
            {
                Clipboard.SetText(info.Url);
            }
        }

        private void OpenSelectedFolder()
        {
            if (_downloadList.SelectedItems.Count > 0 &&
                _downloadList.SelectedItems[0].Tag is DownloadInfo info)
            {
                string dir = Path.GetDirectoryName(info.FilePath) ?? info.FilePath;
                if (Directory.Exists(dir))
                    System.Diagnostics.Process.Start("explorer.exe", dir);
            }
        }

        private void SelectAllItems()
        {
            _downloadList.BeginUpdate();
            foreach (ListViewItem item in _downloadList.Items)
                item.Selected = true;
            _downloadList.EndUpdate();
        }

        private void ShowSettings()
        {
            MessageBox.Show("Settings dialog coming soon.", "Settings",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void ShowAbout()
        {
            MessageBox.Show(
                "PyIDM — Python Internet Download Manager\n\nA lightweight, fast download manager built with C#.\n\n© 2026 PyIDM Team",
                "About PyIDM",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        // ── Keyboard ────────────────────────────────────────────────────
        private void MainForm_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.N) { ShowAddUrlDialog(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.V) { PasteUrlFromClipboard(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.A) { SelectAllItems(); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.Handled = true; }
        }

        // ── Formatting Helpers ──────────────────────────────────────────
        private static string FormatBytes(double bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double val = bytes;
            int unitIdx = 0;
            while (val >= 1024 && unitIdx < units.Length - 1)
            {
                val /= 1024;
                unitIdx++;
            }
            return $"{val:F1} {units[unitIdx]}";
        }

        private static string FormatTimeSpan(TimeSpan ts)
        {
            if (ts.TotalHours >= 1)
                return $"{(int)ts.TotalHours}h {ts.Minutes:D2}m";
            if (ts.TotalMinutes >= 1)
                return $"{(int)ts.TotalMinutes}m {ts.Seconds:D2}s";
            return $"{(int)ts.TotalSeconds}s";
        }

        // ── Cleanup ─────────────────────────────────────────────────────
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _refreshTimer.Stop();
                _refreshTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
