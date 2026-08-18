using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PyIDM
{
    public static class DarkColors
    {
        public static readonly Color Base = Color.FromArgb(17, 17, 27);
        public static readonly Color Mantle = Color.FromArgb(24, 24, 37);
        public static readonly Color Surface0 = Color.FromArgb(30, 30, 46);
        public static readonly Color Surface1 = Color.FromArgb(49, 50, 68);
        public static readonly Color Surface2 = Color.FromArgb(69, 71, 90);
        public static readonly Color Text = Color.FromArgb(205, 214, 244);
        public static readonly Color Subtext0 = Color.FromArgb(166, 173, 200);
        public static readonly Color Overlay0 = Color.FromArgb(108, 112, 134);
        public static readonly Color Green = Color.FromArgb(166, 227, 161);
        public static readonly Color Blue = Color.FromArgb(137, 180, 250);
        public static readonly Color Yellow = Color.FromArgb(249, 226, 175);
        public static readonly Color Red = Color.FromArgb(243, 139, 168);
        public static readonly Color Mauve = Color.FromArgb(203, 166, 247);
        public static readonly Color Teal = Color.FromArgb(148, 226, 213);
    }

    public class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected || e.Item.Pressed)
            {
                using var brush = new SolidBrush(DarkColors.Surface1);
                e.Graphics.FillRectangle(brush, e.Item.ContentRectangle);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? DarkColors.Blue : DarkColors.Text;
            base.OnRenderItemText(e);
        }
    }

    public class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => DarkColors.Surface0;
        public override Color ImageMarginGradientBegin => DarkColors.Surface0;
        public override Color ImageMarginGradientMiddle => DarkColors.Surface0;
        public override Color ImageMarginGradientEnd => DarkColors.Surface0;
        public override Color MenuBorder => DarkColors.Surface1;
        public override Color MenuItemBorder => DarkColors.Blue;
        public override Color MenuItemSelected => DarkColors.Surface1;
        public override Color MenuStripGradientBegin => DarkColors.Surface0;
        public override Color MenuStripGradientEnd => DarkColors.Surface0;
        public override Color SeparatorDark => DarkColors.Surface1;
        public override Color SeparatorLight => DarkColors.Surface1;
        public override Color MenuItemSelectedGradientBegin => DarkColors.Surface1;
        public override Color MenuItemSelectedGradientEnd => DarkColors.Surface1;
        public override Color MenuItemPressedGradientBegin => DarkColors.Surface0;
        public override Color MenuItemPressedGradientEnd => DarkColors.Surface0;
    }

    public class DarkToolStripRenderer : ToolStripProfessionalRenderer
    {
        public DarkToolStripRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(DarkColors.Surface0);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected || e.Item.Pressed)
            {
                using var path = RoundedRect(new Rectangle(Point.Empty, e.Item.Size), 4);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var brush = new SolidBrush(DarkColors.Surface1);
                e.Graphics.FillPath(brush, path);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.ForeColor;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(DarkColors.Surface1);
            int y = e.Item.Height / 2;
            e.Graphics.DrawLine(pen, 4, y, e.Item.Width - 4, y);
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
