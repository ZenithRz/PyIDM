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
        private float _fadeOpacity = 0f;
        private bool _fadeInActive = true;

        // ── Animated progress bar state ─────────────────────────────────
        private readonly Dictionary<string, float> _animatedProgress = new();
        private readonly Dictionary<string, float> _prevSpeed = new();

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

            // Start HTTP API server for Chrome extension
            _engine.StartApiServer(19530);

            _refreshTimer = new System.Windows.Forms.Timer { Interval = 33 };
            _refreshTimer.Tick += (_, _) => OnTick();
            _refreshTimer.Start();
        }

        // ── Animation Tick ──────────────────────────────────────────────
        private void OnTick()
        {
            bool needsRedraw = false;

            // Fade-in animation
            if (_fadeInActive)
            {
                _fadeOpacity = Math.Min(1f, _fadeOpacity + 0.04f);
                Opacity = Anim.EaseOutCubic(_fadeOpacity);
                if (_fadeOpacity >= 1f) _fadeInActive = false;
                needsRedraw = true;
            }

            // Animate progress bars toward target
            foreach (ListViewItem li in _downloadList.Items)
            {
                if (li.Tag is not DownloadInfo info) continue;
                string key = info.Url;
                float target = (float)info.Progress;

                if (!_animatedProgress.ContainsKey(key))
                    _animatedProgress[key] = 0f;

                float current = _animatedProgress[key];
                float diff = target - current;
                if (MathF.Abs(diff) > 0.1f)
                {
                    _animatedProgress[key] = current + diff * 0.12f;
                    needsRedraw = true;
                }
                else if (MathF.Abs(diff) > 0.01f)
                {
                    _animatedProgress[key] = target;
                    needsRedraw = true;
                }

                // Smooth speed value
                float speedTarget = (float)info.Speed;
                if (!_prevSpeed.ContainsKey(key))
                    _prevSpeed[key] = 0f;
                float prevSpd = _prevSpeed[key];
                if (MathF.Abs(speedTarget - prevSpd) > 1)
                {
                    _prevSpeed[key] = prevSpd + (speedTarget - prevSpd) * 0.15f;
                    needsRedraw = true;
                }
            }

            if (needsRedraw)
                _downloadList.Invalidate();

            UpdateStatusBar();
        }

        // ── Component Setup ─────────────────────────────────────────────
        private void InitializeComponent()
        {
            SuspendLayout();

            Text = "PyIDM";
            Size = new Size(1100, 700);
            MinimumSize = new Size(850, 500);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = DarkColors.Base;
            ForeColor = DarkColors.Text;
            Font = new Font("Segoe UI", 9f);
            KeyPreview = true;
            Opacity = 0;
            KeyDown += MainForm_KeyDown;

            BuildMenuStrip();
            BuildToolStrip();
            BuildContextMenu();
            BuildSplitContainer();
            BuildStatusStrip();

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
                Renderer = new DarkMenuRenderer(),
                Padding = new Padding(4, 2, 0, 2)
            };

            var fileMenu = new ToolStripMenuItem("File");
            fileMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                MakeMenuItem("New Download", Keys.Control | Keys.N, (_, _) => ShowAddUrlDialog()),
                MakeMenuItem("Paste URL", Keys.Control | Keys.V, (_, _) => PasteUrlFromClipboard()),
                MakeMenuItem("Import URLs\u2026", Keys.None, (_, _) => ImportUrlsFromFile()),
                new ToolStripSeparator(),
                MakeMenuItem("Exit", Keys.Alt | Keys.F4, (_, _) => Close())
            });

            var editMenu = new ToolStripMenuItem("Edit");
            editMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                MakeMenuItem("Select All", Keys.Control | Keys.A, (_, _) => SelectAllItems()),
                MakeMenuItem("Delete", Keys.Delete, (_, _) => DeleteSelected())
            });

            var dlMenu = new ToolStripMenuItem("Downloads");
            dlMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                MakeMenuItem("Resume All", Keys.None, (_, _) => ResumeAll()),
                MakeMenuItem("Pause All", Keys.None, (_, _) => PauseAll()),
                MakeMenuItem("Clear Completed", Keys.None, (_, _) => ClearCompleted())
            });

            var helpMenu = new ToolStripMenuItem("Help");
            helpMenu.DropDownItems.Add(MakeMenuItem("About PyIDM", Keys.None, (_, _) => ShowAbout()));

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
                ForeColor = DarkColors.Subtext1,
                Renderer = new DarkToolStripRenderer(),
                GripStyle = ToolStripGripStyle.Hidden,
                Padding = new Padding(8, 2, 8, 2),
                ImageScalingSize = new Size(20, 20),
                CanOverflow = false
            };

            _toolStrip.Items.AddRange(new ToolStripItem[]
            {
                MakeToolStripButton("\u2795", "New Download", DarkColors.Green, (_, _) => ShowAddUrlDialog()),
                MakeToolStripButton("\uD83D\uDCCB", "Paste URL", DarkColors.Lavender, (_, _) => PasteUrlFromClipboard()),
                new ToolStripSeparator(),
                MakeToolStripButton("\u25B6", "Resume", DarkColors.Green, (_, _) => ResumeSelected()),
                MakeToolStripButton("\u23F8", "Pause", DarkColors.Yellow, (_, _) => PauseSelected()),
                MakeToolStripButton("\u23F9", "Cancel", DarkColors.Red, (_, _) => CancelSelected()),
                MakeToolStripButton("\u2715", "Delete", DarkColors.Maroon, (_, _) => DeleteSelected()),
                new ToolStripSeparator(),
                MakeToolStripButton("\u2699", "Settings", DarkColors.Subtext1, (_, _) => ShowSettings())
            });
        }

        private static ToolStripButton MakeToolStripButton(string glyph, string tooltip, Color hoverColor, EventHandler handler)
        {
            var btn = new ToolStripButton
            {
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Font = new Font("Segoe UI", 13f),
                ForeColor = DarkColors.Subtext0,
                Text = glyph,
                ToolTipText = tooltip,
                Padding = new Padding(5, 0, 5, 0),
                Margin = new Padding(1)
            };
            btn.MouseEnter += (_, _) => btn.ForeColor = hoverColor;
            btn.MouseLeave += (_, _) => btn.ForeColor = DarkColors.Subtext0;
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

        // ── Split Container ─────────────────────────────────────────────
        private void BuildSplitContainer()
        {
            _splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                BackColor = DarkColors.Base,
                SplitterDistance = 180,
                SplitterWidth = 2,
                FixedPanel = FixedPanel.Panel1
            };
            _splitContainer.Panel1.BackColor = DarkColors.Mantle;
            _splitContainer.Panel2.BackColor = DarkColors.Base;
            _splitContainer.Paint += (_, e) =>
            {
                using var pen = new Pen(DarkColors.Surface0);
                e.Graphics.DrawLine(pen, _splitContainer.SplitterDistance + 1, 0,
                    _splitContainer.SplitterDistance + 1, _splitContainer.Height);
            };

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
                Font = new Font("Segoe UI Semibold", 9.5f),
                ShowLines = false,
                ShowPlusMinus = false,
                ShowRootLines = false,
                FullRowSelect = true,
                HideSelection = false,
                ItemHeight = 38,
                Padding = new Padding(4, 8, 0, 8),
                ShowNodeToolTips = true
            };
            _categoryTree.DrawMode = TreeViewDrawMode.OwnerDrawText;
            _categoryTree.DrawNode += CategoryTree_DrawNode;

            string[] categories = { "All", "General", "Documents", "Music", "Videos", "Images", "Software", "Archives" };
            string[] icons = { "\uD83D\uDCC1", "\uD83D\uDCC4", "\uD83D\uDCDD", "\uD83C\uDFB5", "\uD83C\uDFAC", "\uD83D\uDDBC\uFE0F", "\uD83D\uDCBF", "\uD83D\uDCE6" };
            Color[] colors = { DarkColors.Lavender, DarkColors.Subtext1, DarkColors.Blue, DarkColors.Pink,
                               DarkColors.Peach, DarkColors.Sky, DarkColors.Teal, DarkColors.Sapphire };

            for (int i = 0; i < categories.Length; i++)
            {
                var node = new TreeNode($"  {icons[i]}  {categories[i]}")
                {
                    Tag = categories[i],
                    ForeColor = colors[i]
                };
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
            bool isSelected = e.Node == tree.SelectedNode;

            var bgColor = isSelected ? DarkColors.Surface0 : DarkColors.Mantle;
            var fgColor = isSelected ? DarkColors.Text : (e.Node?.ForeColor ?? DarkColors.Subtext0);

            using var bgBrush = new SolidBrush(bgColor);
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

            if (isSelected)
            {
                using var leftPen = new Pen(DarkColors.Mauve, 3);
                e.Graphics.DrawLine(leftPen, 0, e.Bounds.Y + 4, 0, e.Bounds.Bottom - 4);

                using var bg2 = new SolidBrush(DarkColors.Surface1);
                var selRect = new Rectangle(2, e.Bounds.Y + 2, tree.Width - 4, e.Bounds.Height - 4);
                using var path = RoundedRect(selRect, 6);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(bg2, path);
            }

            var textRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Node?.Text ?? "", tree.Font, textRect, fgColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }

        // ── Download List ───────────────────────────────────────────────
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
                new ColumnHeader { Text = "File Name", Width = 340 },
                new ColumnHeader { Text = "Size", Width = 90, TextAlign = HorizontalAlignment.Right },
                new ColumnHeader { Text = "Progress", Width = 160, TextAlign = HorizontalAlignment.Center },
                new ColumnHeader { Text = "Speed", Width = 100, TextAlign = HorizontalAlignment.Right },
                new ColumnHeader { Text = "ETA", Width = 80, TextAlign = HorizontalAlignment.Center },
                new ColumnHeader { Text = "Status", Width = 100, TextAlign = HorizontalAlignment.Center }
            });

            _downloadList.DrawColumnHeader += DownloadList_DrawColumnHeader;
            _downloadList.DrawSubItem += DownloadList_DrawSubItem;
            _downloadList.DoubleClick += (_, _) => OpenSelectedFolder();

            // Mouse hover tracking for smooth row highlights
            _downloadList.MouseMove += (_, e) =>
            {
                int oldHover = _hoveredRow;
                var hit = _downloadList.HitTest(e.Location);
                _hoveredRow = hit.Item?.Index ?? -1;
                if (oldHover != _hoveredRow)
                {
                    if (oldHover >= 0 && oldHover < _downloadList.Items.Count)
                        _downloadList.Invalidate(_downloadList.Items[oldHover].Bounds);
                    if (_hoveredRow >= 0 && _hoveredRow < _downloadList.Items.Count)
                        _downloadList.Invalidate(_downloadList.Items[_hoveredRow].Bounds);
                }
            };
            _downloadList.MouseLeave += (_, _) =>
            {
                int old = _hoveredRow;
                _hoveredRow = -1;
                if (old >= 0 && old < _downloadList.Items.Count)
                    _downloadList.Invalidate(_downloadList.Items[old].Bounds);
            };
        }

        private void DownloadList_DrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            using var bg = new LinearGradientBrush(e.Bounds, DarkColors.Mantle, DarkColors.Surface0, 90f);
            e.Graphics.FillRectangle(bg, e.Bounds);

            using var bottomPen = new Pen(DarkColors.Surface1);
            e.Graphics.DrawLine(bottomPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            var rect = new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height);
            var flags = e.Header.TextAlign switch
            {
                HorizontalAlignment.Right => TextFormatFlags.Right,
                HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
                _ => TextFormatFlags.Left
            };
            TextRenderer.DrawText(e.Graphics, e.Header.Text, new Font("Segoe UI Semibold", 9f), rect,
                DarkColors.Subtext0, TextFormatFlags.VerticalCenter | flags);
        }

        private void DownloadList_DrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            if (e.Item.Tag is not DownloadInfo info) return;

            bool isSelected = e.Item.Selected;
            bool isHovered = e.Item.Index == _hoveredRow;

            Color bgColor;
            if (isSelected)
                bgColor = DarkColors.Surface1;
            else if (isHovered)
                bgColor = Color.FromArgb(28, 28, 40);
            else
                bgColor = e.Item.Index % 2 == 0 ? DarkColors.Base : DarkColors.Mantle;

            using var bgBrush = new SolidBrush(bgColor);
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

            var cellRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height);

            switch (e.ColumnIndex)
            {
                case 0: DrawFileNameColumn(e, info, cellRect); break;
                case 1: DrawSizeColumn(e, info, cellRect); break;
                case 2: DrawProgressColumn(e, info); break;
                case 3: DrawSpeedColumn(e, info, cellRect); break;
                case 4: DrawETAColumn(e, info, cellRect); break;
                case 5: DrawStatusColumn(e, info, cellRect); break;
            }

            if (isSelected)
            {
                using var selPen = new Pen(DarkColors.Blue, 2);
                e.Graphics.DrawRectangle(selPen, e.Bounds.X + 1, e.Bounds.Y + 1, e.Bounds.Width - 3, e.Bounds.Height - 3);
            }
        }

        // ── Hovered row tracking ────────────────────────────────────────
        private int _hoveredRow = -1;

        private void DrawFileNameColumn(DrawListViewSubItemEventArgs e, DownloadInfo info, Rectangle cellRect)
        {
            var (icon, iconColor) = info.Status switch
            {
                DownloadStatus.Downloading => ("\u2B07", DarkColors.Blue),
                DownloadStatus.Paused => ("\u23F8", DarkColors.Yellow),
                DownloadStatus.Completed => ("\u2713", DarkColors.Green),
                DownloadStatus.Failed => ("\u2717", DarkColors.Red),
                DownloadStatus.Pending => ("\u25CE", DarkColors.Overlay1),
                DownloadStatus.Queued => ("\u22EF", DarkColors.Overlay0),
                _ => ("", DarkColors.Subtext0)
            };

            var iconRect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + 2, 26, e.Bounds.Height - 4);
            using var iconFont = new Font("Segoe UI", 11f);
            TextRenderer.DrawText(e.Graphics, icon, iconFont, iconRect,
                iconColor, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

            var textRect = new Rectangle(e.Bounds.X + 32, e.Bounds.Y, e.Bounds.Width - 38, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, info.FileName, e.Item.ListView!.Font, textRect,
                DarkColors.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        private static void DrawSizeColumn(DrawListViewSubItemEventArgs e, DownloadInfo info, Rectangle cellRect)
        {
            var sizeText = info.FileSize > 0 ? FormatBytes(info.FileSize) : "\u2014";
            TextRenderer.DrawText(e.Graphics, sizeText, e.Item.ListView!.Font, cellRect,
                DarkColors.Subtext1, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }

        private void DrawProgressColumn(DrawListViewSubItemEventArgs e, DownloadInfo info)
        {
            string key = info.Url;
            float animatedPct = _animatedProgress.TryGetValue(key, out var ap) ? ap : (float)info.Progress;
            animatedPct = Math.Clamp(animatedPct, 0f, 100f);

            int barH = 20;
            int barY = e.Bounds.Y + (e.Bounds.Height - barH) / 2;
            int pad = 10;
            var barRect = new Rectangle(e.Bounds.X + pad, barY, e.Bounds.Width - pad * 2, barH);

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Track background
            using var trackPath = RoundedRect(barRect, 6);
            using var trackBrush = new SolidBrush(DarkColors.Surface0);
            g.FillPath(trackBrush, trackPath);

            // Animated fill
            if (animatedPct > 0.5f)
            {
                int fillW = (int)((barRect.Width - 4) * (animatedPct / 100f));
                fillW = Math.Max(fillW, 12);
                var fillRect = new Rectangle(barRect.X + 2, barRect.Y + 2, fillW, barRect.Height - 4);

                Color barColor = info.Status switch
                {
                    DownloadStatus.Completed => DarkColors.Green,
                    DownloadStatus.Failed => DarkColors.Red,
                    DownloadStatus.Paused => DarkColors.Yellow,
                    _ => DarkColors.Mauve
                };

                // Gradient fill
                Color gradEnd = Anim.Lerp(barColor, DarkColors.Surface0, 0.3f);
                using var fillPath = RoundedRect(fillRect, 4);
                using var gradBrush = new LinearGradientBrush(fillRect, barColor, gradEnd, LinearGradientMode.Horizontal);
                g.FillPath(gradBrush, fillPath);

                // Glow effect at leading edge
                if (info.Status == DownloadStatus.Downloading && fillW > 20)
                {
                    using var glowBrush = new SolidBrush(Color.FromArgb(60, barColor));
                    g.FillRectangle(glowBrush, new Rectangle(fillRect.Right - 8, fillRect.Y, 8, fillRect.Height));
                }
            }

            // Percentage text
            var pctText = $"{animatedPct:F1}%";
            using var textFont = new Font("Segoe UI Semibold", 8f);
            TextRenderer.DrawText(g, pctText, textFont, barRect,
                DarkColors.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

            g.SmoothingMode = SmoothingMode.Default;
        }

        private void DrawSpeedColumn(DrawListViewSubItemEventArgs e, DownloadInfo info, Rectangle cellRect)
        {
            string key = info.Url;
            float speed = _prevSpeed.TryGetValue(key, out var ps) ? ps : (float)info.Speed;
            var speedText = info.Status == DownloadStatus.Downloading ? FormatBytes(speed) + "/s" : "\u2014";
            var speedColor = info.Status == DownloadStatus.Downloading ? DarkColors.Teal : DarkColors.Overlay1;
            TextRenderer.DrawText(e.Graphics, speedText, e.Item.ListView!.Font, cellRect,
                speedColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }

        private static void DrawETAColumn(DrawListViewSubItemEventArgs e, DownloadInfo info, Rectangle cellRect)
        {
            var etaText = info.Status == DownloadStatus.Downloading && !string.IsNullOrEmpty(info.ETA) && info.ETA != "\u221E"
                ? info.ETA : "\u2014";
            TextRenderer.DrawText(e.Graphics, etaText, e.Item.ListView!.Font, cellRect,
                DarkColors.Subtext0, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }

        private static void DrawStatusColumn(DrawListViewSubItemEventArgs e, DownloadInfo info, Rectangle cellRect)
        {
            var statusText = info.Status switch
            {
                DownloadStatus.Downloading => "Downloading",
                DownloadStatus.Paused => "Paused",
                DownloadStatus.Completed => "Done",
                DownloadStatus.Failed => "Failed",
                DownloadStatus.Pending => "Pending",
                DownloadStatus.Queued => "Queued",
                _ => info.Status.ToString()
            };
            var statusColor = info.Status switch
            {
                DownloadStatus.Downloading => DarkColors.Blue,
                DownloadStatus.Completed => DarkColors.Green,
                DownloadStatus.Failed => DarkColors.Red,
                DownloadStatus.Paused => DarkColors.Yellow,
                _ => DarkColors.Subtext0
            };
            TextRenderer.DrawText(e.Graphics, statusText, e.Item.ListView!.Font, cellRect,
                statusColor, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }

        // ── Status Strip ────────────────────────────────────────────────
        private void BuildStatusStrip()
        {
            _statusStrip = new StatusStrip
            {
                BackColor = DarkColors.Crust,
                SizingGrip = false,
                Renderer = new DarkStatusRenderer(),
                Padding = new Padding(10, 2, 10, 2)
            };

            _lblActive = new ToolStripStatusLabel("  \u25B6 Active: 0  ") { ForeColor = DarkColors.Blue };
            _lblPaused = new ToolStripStatusLabel("  \u23F8 Paused: 0  ") { ForeColor = DarkColors.Yellow };
            _lblCompleted = new ToolStripStatusLabel("  \u2713 Done: 0  ") { ForeColor = DarkColors.Green };
            _lblFailed = new ToolStripStatusLabel("  \u2717 Failed: 0  ") { ForeColor = DarkColors.Red };

            var spacer = new ToolStripStatusLabel { Spring = true };
            _lblSpeed = new ToolStripStatusLabel("  \u2193 Total: 0 B/s  ") { ForeColor = DarkColors.Teal };

            _statusStrip.Items.AddRange(new ToolStripItem[]
            {
                _lblActive, _lblPaused, _lblCompleted, _lblFailed, spacer, _lblSpeed
            });
        }

        // ── Engine Wiring ───────────────────────────────────────────────
        private void WireEngine()
        {
            _engine.OnUpdate += info =>
            {
                if (InvokeRequired)
                    BeginInvoke(() => ApplyUpdate(info));
                else
                    ApplyUpdate(info);
            };
        }

        private void ApplyUpdate(DownloadInfo info)
        {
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
            }
            else
            {
                var newItem = new ListViewItem { Tag = info, Text = info.FileName };
                _downloadList.Items.Add(newItem);
                _allItems.Add(newItem);
                if (!_animatedProgress.ContainsKey(info.Url))
                    _animatedProgress[info.Url] = 0f;
            }
        }

        // ── Refresh ─────────────────────────────────────────────────────
        private void RefreshList() { }

        private void UpdateStatusBar()
        {
            int active = 0, paused = 0, completed = 0, failed = 0;
            double totalSpeed = 0;

            foreach (ListViewItem li in _downloadList.Items)
            {
                if (li.Tag is not DownloadInfo info) continue;
                switch (info.Status)
                {
                    case DownloadStatus.Downloading: active++; totalSpeed += info.Speed; break;
                    case DownloadStatus.Paused: paused++; break;
                    case DownloadStatus.Completed: completed++; break;
                    case DownloadStatus.Failed: failed++; break;
                }
            }

            _lblActive.Text = $"  \u25B6 Active: {active}  ";
            _lblPaused.Text = $"  \u23F8 Paused: {paused}  ";
            _lblCompleted.Text = $"  \u2713 Done: {completed}  ";
            _lblFailed.Text = $"  \u2717 Failed: {failed}  ";
            _lblSpeed.Text = $"  \u2193 Total: {FormatBytes(totalSpeed)}/s  ";
        }

        // ── Actions ─────────────────────────────────────────────────────
        private void ShowAddUrlDialog()
        {
            using var dlg = new Form
            {
                Text = "  New Download",
                Size = new Size(540, 280),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = DarkColors.Base,
                ForeColor = DarkColors.Text,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                Font = new Font("Segoe UI", 9f)
            };

            var lblUrl = new Label { Text = "URL:", AutoSize = true, Location = new Point(20, 22), ForeColor = DarkColors.Subtext0 };
            var txtUrl = new TextBox
            {
                Location = new Point(20, 46),
                Width = 480,
                BackColor = DarkColors.Surface0,
                ForeColor = DarkColors.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 10f)
            };

            var lblCat = new Label { Text = "Category:", AutoSize = true, Location = new Point(20, 84), ForeColor = DarkColors.Subtext0 };
            var cmbCat = new ComboBox
            {
                Location = new Point(20, 108),
                Width = 220,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = DarkColors.Surface0,
                ForeColor = DarkColors.Text,
                FlatStyle = FlatStyle.Flat
            };
            cmbCat.Items.AddRange(new object[] { "General", "Documents", "Music", "Videos", "Images", "Software", "Archives" });
            cmbCat.SelectedIndex = 0;

            var btnOk = new Button
            {
                Text = "\u2B07  Download",
                Location = new Point(290, 155),
                Width = 110,
                Height = 36,
                BackColor = DarkColors.Mauve,
                ForeColor = DarkColors.Crust,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK,
                Font = new Font("Segoe UI Semibold", 9.5f)
            };
            btnOk.FlatAppearance.BorderSize = 0;

            var btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(410, 155),
                Width = 90,
                Height = 36,
                BackColor = DarkColors.Surface2,
                ForeColor = DarkColors.Text,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel
            };
            btnCancel.FlatAppearance.BorderSize = 0;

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

            _engine.StartDownload(info);

            var item = new ListViewItem { Tag = info, Text = info.FileName };
            _downloadList.Items.Add(item);
            _allItems.Add(item);
            _animatedProgress[info.Url] = 0f;
        }

        public void StartDownloadFromUrl(string url)
        {
            if (InvokeRequired)
                BeginInvoke(() => StartNewDownload(url, "General"));
            else
                StartNewDownload(url, "General");
        }

        private void PasteUrlFromClipboard()
        {
            string? text = Clipboard.GetText(TextDataFormat.Text);
            if (!string.IsNullOrWhiteSpace(text) && Uri.TryCreate(text.Trim(), UriKind.Absolute, out _))
                StartNewDownload(text.Trim(), "General");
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
                }
            }
        }

        private void PauseSelected()
        {
            foreach (ListViewItem item in _downloadList.SelectedItems)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Downloading)
                    _engine.PauseDownload(info.Url);
            }
        }

        private void CancelSelected()
        {
            foreach (ListViewItem item in _downloadList.SelectedItems)
            {
                if (item.Tag is DownloadInfo info)
                    _engine.CancelDownload(info.Url);
            }
        }

        private void DeleteSelected()
        {
            if (_downloadList.SelectedItems.Count == 0) return;
            var confirm = MessageBox.Show(
                $"Delete {_downloadList.SelectedItems.Count} item(s)?",
                "Confirm Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            var toRemove = new List<ListViewItem>();
            foreach (ListViewItem item in _downloadList.SelectedItems)
            {
                if (item.Tag is DownloadInfo info)
                {
                    _engine.CancelDownload(info.Url);
                    _allItems.Remove(item);
                    _animatedProgress.Remove(info.Url);
                    _prevSpeed.Remove(info.Url);
                }
                toRemove.Add(item);
            }
            foreach (var item in toRemove) _downloadList.Items.Remove(item);
        }

        private void ResumeAll()
        {
            foreach (ListViewItem item in _downloadList.Items)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Paused)
                {
                    info.Status = DownloadStatus.Pending;
                    _engine.ResumeDownload(info.Url, info);
                }
            }
        }

        private void PauseAll()
        {
            foreach (ListViewItem item in _downloadList.Items)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Downloading)
                    _engine.PauseDownload(info.Url);
            }
        }

        private void ClearCompleted()
        {
            var toRemove = new List<ListViewItem>();
            foreach (ListViewItem item in _downloadList.Items)
            {
                if (item.Tag is DownloadInfo info && info.Status == DownloadStatus.Completed)
                {
                    _allItems.Remove(item);
                    _animatedProgress.Remove(info.Url);
                    _prevSpeed.Remove(info.Url);
                    toRemove.Add(item);
                }
            }
            foreach (var item in toRemove) _downloadList.Items.Remove(item);
        }

        private void CopySelectedUrl()
        {
            if (_downloadList.SelectedItems.Count > 0 && _downloadList.SelectedItems[0].Tag is DownloadInfo info)
                Clipboard.SetText(info.Url);
        }

        private void OpenSelectedFolder()
        {
            if (_downloadList.SelectedItems.Count > 0 && _downloadList.SelectedItems[0].Tag is DownloadInfo info)
            {
                string dir = Path.GetDirectoryName(info.FilePath) ?? info.FilePath;
                if (Directory.Exists(dir))
                    System.Diagnostics.Process.Start("explorer.exe", dir);
            }
        }

        private void SelectAllItems()
        {
            _downloadList.BeginUpdate();
            foreach (ListViewItem item in _downloadList.Items) item.Selected = true;
            _downloadList.EndUpdate();
        }

        private void ShowSettings()
        {
            MessageBox.Show("Settings dialog coming soon.", "Settings", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void ShowAbout()
        {
            MessageBox.Show(
                "PyIDM \u2014 Internet Download Manager\n\nA lightweight, fast download manager built with C#.\nFeatures multi-threaded downloads, pause/resume, and Chrome extension support.\n\n\u00A9 2026 PyIDM Team",
                "About PyIDM", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ── Keyboard ────────────────────────────────────────────────────
        private void MainForm_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.N) { ShowAddUrlDialog(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.V) { PasteUrlFromClipboard(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.A) { SelectAllItems(); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.Handled = true; }
        }

        // ── Helpers ─────────────────────────────────────────────────────
        private static string FormatBytes(double bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double val = bytes;
            int i = 0;
            while (val >= 1024 && i < units.Length - 1) { val /= 1024; i++; }
            return $"{val:F1} {units[i]}";
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0) return path;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _refreshTimer.Stop();
                _refreshTimer.Dispose();
                _engine.StopApiServer();
            }
            base.Dispose(disposing);
        }
    }
}
