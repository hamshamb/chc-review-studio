using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

internal static class IconGenerator
{
    public static int Main(string[] args)
    {
        if (args.Length != 1) return 1;
        using (Bitmap bitmap = new Bitmap(64, 64))
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using (SolidBrush ink = new SolidBrush(Color.FromArgb(20, 42, 51))) graphics.FillRoundedRectangle(ink, new Rectangle(2, 2, 60, 60), 8);
            Point[] page = { new Point(17, 10), new Point(39, 10), new Point(49, 20), new Point(49, 54), new Point(17, 54) };
            using (SolidBrush paper = new SolidBrush(Color.FromArgb(252, 251, 247))) graphics.FillPolygon(paper, page);
            using (SolidBrush fold = new SolidBrush(Color.FromArgb(216, 222, 217))) graphics.FillPolygon(fold, new[] { new Point(39, 10), new Point(39, 20), new Point(49, 20) });
            using (SolidBrush copper = new SolidBrush(Color.FromArgb(143, 70, 31))) graphics.FillRectangle(copper, 23, 23, 3, 22);
            using (SolidBrush muted = new SolidBrush(Color.FromArgb(142, 154, 159)))
            {
                graphics.FillRectangle(muted, 30, 26, 12, 3);
                graphics.FillRectangle(muted, 30, 33, 10, 3);
            }
            using (Pen moss = new Pen(Color.FromArgb(52, 107, 82), 4))
            {
                moss.StartCap = LineCap.Square;
                moss.EndCap = LineCap.Square;
                moss.LineJoin = LineJoin.Miter;
                graphics.DrawLines(moss, new[] { new Point(30, 43), new Point(34, 47), new Point(43, 38) });
            }
            IntPtr handle = bitmap.GetHicon();
            using (Icon icon = Icon.FromHandle(handle))
            using (FileStream stream = File.Create(args[0])) icon.Save(stream);
        }
        return 0;
    }

    private static void FillRoundedRectangle(this Graphics graphics, Brush brush, Rectangle bounds, int radius)
    {
        int diameter = radius * 2;
        using (GraphicsPath path = new GraphicsPath())
        {
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            graphics.FillPath(brush, path);
        }
    }
}
