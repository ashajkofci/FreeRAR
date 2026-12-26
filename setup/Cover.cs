using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FreeRAR;

// Drawn at the current display scale. The mark and lettering remain left-to-right.
internal sealed class Cover : Control
{
    public Cover() { DoubleBuffered = true; }
    internal static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        var path = new GraphicsPath();
        path.AddArc(x, y, 2*r, 2*r, 180, 90);
        path.AddArc(x+w-2*r, y, 2*r, 2*r, 270, 90);
        path.AddArc(x+w-2*r, y+h-2*r, 2*r, 2*r, 0, 90);
        path.AddArc(x, y+h-2*r, 2*r, 2*r, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(Width / 238f, Height / 558f);
        static Color C(int color) => Color.FromArgb(255, Color.FromArgb(color));
        void Block(int x, int y, int w, int h, int r, int top, int bottom)
        {
            using var shape = Round(x, y, w, h, r);
            using var fill = new LinearGradientBrush(new Rectangle(x-1,y-1,w+2,h+2), C(top), C(bottom), 78f);
            g.FillPath(fill, shape);
        }
        void Spark(int x, int y, int size, int color)
        {
            using var brush = new SolidBrush(C(color));
            int d = size/4;
            g.FillPolygon(brush, new[] {
                new Point(x,y-size),new Point(x+d,y-d),new Point(x+size,y),new Point(x+d,y+d),
                new Point(x,y+size),new Point(x-d,y+d),new Point(x-size,y),new Point(x-d,y-d)
            });
        }
        void Label(string text, float size, int y, int height, int color, bool bold = false)
        {
            using var f = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(C(color));
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, f, brush, new RectangleF(15, y, 208, height), format);
        }
        using var bg = new LinearGradientBrush(new Rectangle(0,0,240,560), C(0x092639), C(0x084f53), 68);
        g.FillRectangle(bg, 0,0,239,560);
        using var glow = new GraphicsPath();
        glow.AddEllipse(-64, 93, 366, 343);
        using var halo = new PathGradientBrush(glow) {
            CenterColor = Color.FromArgb(135, 18, 216, 183), SurroundColors = new[] { Color.Transparent }
        };
        g.FillPath(halo, glow);
        using var lines = new Pen(Color.FromArgb(45, 113, 247, 221), 0.8f);
        for (int i = 0; i < 10; i++)
        {
            g.DrawBezier(lines, -10, 62+i*8, 104, 77+i*8, 139, -49+i*8, 250, -38+i*8);
            g.DrawBezier(lines, -18, 441+i*8, 70, 378+i*8, 132, 545+i*8, 268, 412+i*8);
        }
        Label("FreeRAR", 34, 72, 52, 0xFFFFFF, true);
        Label(L.T("Archive manager for Windows"), 14, 119, 49, 0xBDEDE5);

        g.TranslateTransform(0, 30);
        var state = g.Save();
        g.TranslateTransform(119, 250);
        g.RotateTransform(-7);
        using var shadow = new SolidBrush(Color.FromArgb(65, 0, 27, 33));
        g.FillEllipse(shadow, -75, 63, 156, 24);
        Block(-66, -44, 132, 114, 16, 0x19D6B3, 0x017579);
        void Sheet(int x, int y, int angle, int color, int bottom)
        {
            var original = g.Save();
            g.RotateTransform(angle);
            Block(x,y,78,80,7,color,bottom);
            using var stripe = new Pen(Color.FromArgb(75,0,77,93), 4) { StartCap=LineCap.Round, EndCap=LineCap.Round };
            for (int i=0; i<3; i++) g.DrawLine(stripe, x+13, y+18+i*11, x+56, y+18+i*11);
            g.Restore(original);
        }
        Sheet(-44, -79, -15, 0xFFDE8C, 0xF79C36);
        Sheet(-27, -74, 19, 0xFFFFFF, 0xBFD9E6);
        Block(-66, -13, 132, 80, 13, 0x18D7B2, 0x01868C);
        Block(-72, -30, 144, 32, 9, 0x67F2CF, 0x1CC8AD);
        Block(-13, -30, 26, 72, 4, 0x10676A, 0x083B51);
        for (int i=0; i<7; i++) Block(-10 + (i%2)*8, -26+i*7, 12, 4, 2, 0xFFFFFF, 0xC5E7ED);
        Block(-13, 23, 26, 31, 6, 0xFFE08B, 0xFFAC40);
        Block(-6, 37, 12, 9, 3, 0x92532D, 0x79442A);
        g.Restore(state);
        Spark(42,185,8,0xFFE2A5);
        Spark(192,164,5,0x94F5D7);
        Spark(201,283,10,0xFFFFFF);
        Spark(37,315,5,0x86EBCF);
        Label("v" + typeof(Cover).Assembly.GetName().Version.ToString(3) + "    /    Windows x64", 13, 466, 37, 0xBDEDE5);
    }
}
