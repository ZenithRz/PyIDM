using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PyIDM
{
    public static class DarkColors
    {
        // ── Catppuccin Mocha ───────────────────────────────────────────
        public static readonly Color Rosewater = Color.FromArgb(245, 224, 220);
        public static readonly Color Flamingo  = Color.FromArgb(242, 205, 205);
        public static readonly Color Pink      = Color.FromArgb(245, 194, 231);
        public static readonly Color Mauve     = Color.FromArgb(203, 166, 247);
        public static readonly Color Red       = Color.FromArgb(243, 139, 168);
        public static readonly Color Maroon    = Color.FromArgb(235, 160, 172);
        public static readonly Color Peach     = Color.FromArgb(250, 179, 135);
        public static readonly Color Yellow    = Color.FromArgb(249, 226, 175);
        public static readonly Color Green     = Color.FromArgb(166, 227, 161);
        public static readonly Color Teal      = Color.FromArgb(148, 226, 213);
        public static readonly Color Sky       = Color.FromArgb(137, 220, 235);
        public static readonly Color Sapphire  = Color.FromArgb(116, 199, 236);
        public static readonly Color Blue      = Color.FromArgb(137, 180, 250);
        public static readonly Color Lavender  = Color.FromArgb(180, 190, 254);

        public static readonly Color Crust     = Color.FromArgb(11, 11, 19);
        public static readonly Color Mantle    = Color.FromArgb(18, 18, 28);
        public static readonly Color Base      = Color.FromArgb(24, 24, 37);
        public static readonly Color Surface0  = Color.FromArgb(30, 30, 46);
        public static readonly Color Surface1  = Color.FromArgb(39, 40, 56);
        public static readonly Color Surface2  = Color.FromArgb(49, 50, 68);
        public static readonly Color Overlay0  = Color.FromArgb(69, 71, 90);
        public static readonly Color Overlay1  = Color.FromArgb(88, 91, 112);
        public static readonly Color Overlay2  = Color.FromArgb(108, 112, 134);
        public static readonly Color Subtext0  = Color.FromArgb(147, 153, 178);
        public static readonly Color Subtext1  = Color.FromArgb(166, 173, 200);
        public static readonly Color Text      = Color.FromArgb(205, 214, 244);
    }

    // ── Animated easing helpers ────────────────────────────────────────
    public static class Anim
    {
        public static float EaseOutCubic(float t) => 1f - MathF.Pow(1f - t, 3f);
        public static float EaseOutQuad(float t) => 1f - (1f - t) * (1f - t);
        public static float EaseInOutCubic(float t) =>
            t < 0.5f ? 4f * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 3f) / 2f;

        public static Color Lerp(Color a, Color b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    // ── Custom menu renderer ───────────────────────────────────────────
    public class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var rect = e.Item.ContentRectangle;
            if (e.Item.Selected || e.Item.Pressed)
            {
                using var path = RoundedRect(rect, 4);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var brush = new SolidBrush(DarkColors.Surface1);
                e.Graphics.FillPath(brush, path);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? DarkColors.Lavender : DarkColors.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(DarkColors.Mantle);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(DarkColors.Surface1);
            int y = e.Item.Height / 2;
            e.Graphics.DrawLine(pen, 4, y, e.Item.Width - 4, y);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(DarkColors.Surface1);
            e.Graphics.DrawLine(pen, 0, e.AffectedBounds.Bottom - 1, e.AffectedBounds.Right, e.AffectedBounds.Bottom - 1);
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
    }

    // ── Tool strip renderer ───────────────────────────────────────────
    public class DarkToolStripRenderer : ToolStripProfessionalRenderer
    {
        public DarkToolStripRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(DarkColors.Mantle);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            var rect = new Rectangle(Point.Empty, e.Item.Size);
            if (e.Item.Selected || e.Item.Pressed)
            {
                using var path = RoundedRect(rect, 5);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color fill = e.Item.Pressed ? DarkColors.Surface2 : DarkColors.Surface1;
                using var brush = new SolidBrush(fill);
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

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }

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
    }

    // ── Status strip renderer ──────────────────────────────────────────
    public class DarkStatusRenderer : ToolStripProfessionalRenderer
    {
        public DarkStatusRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(DarkColors.Crust);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(DarkColors.Surface0);
            e.Graphics.DrawLine(pen, 0, 0, e.AffectedBounds.Right, 0);
        }
    }

    // ── Color table ───────────────────────────────────────────────────
    public class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => DarkColors.Surface0;
        public override Color ImageMarginGradientBegin => DarkColors.Surface0;
        public override Color ImageMarginGradientMiddle => DarkColors.Surface0;
        public override Color ImageMarginGradientEnd => DarkColors.Surface0;
        public override Color MenuBorder => DarkColors.Surface1;
        public override Color MenuItemBorder => DarkColors.Blue;
        public override Color MenuItemSelected => DarkColors.Surface1;
        public override Color MenuStripGradientBegin => DarkColors.Mantle;
        public override Color MenuStripGradientEnd => DarkColors.Mantle;
        public override Color SeparatorDark => DarkColors.Surface1;
        public override Color SeparatorLight => DarkColors.Surface1;
        public override Color MenuItemSelectedGradientBegin => DarkColors.Surface1;
        public override Color MenuItemSelectedGradientEnd => DarkColors.Surface1;
        public override Color MenuItemPressedGradientBegin => DarkColors.Surface0;
        public override Color MenuItemPressedGradientEnd => DarkColors.Surface0;
    }
}
