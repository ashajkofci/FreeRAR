using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace FreeRAR;

internal static class Artwork
{
    public static Bitmap Draw(string kind, int size)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / 40f, size / 40f);

        static Color C(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
        void Shape(int color, params int[] coords)
        {
            var points = Enumerable.Range(0, coords.Length / 2)
                .Select(i => new Point(coords[i * 2], coords[i * 2 + 1])).ToArray();
            using var brush = new SolidBrush(C(color));
            g.FillPolygon(brush, points);
        }
        void Box(int x, int y, int w, int h, int radius, int top, int bottom)
        {
            using var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            using var b = new LinearGradientBrush(new Rectangle(x,y,w,h+1), C(top), C(bottom), 90f);
            g.FillPath(b, path);
        }
        void Stroke(int rgb, float width, params Point[] points)
        {
            using var p = new Pen(C(rgb), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(p, points);
        }
        void Circle(int x, int y, int d, int top, int bottom)
        {
            using var b = new LinearGradientBrush(new Rectangle(x, y, d, d+1), C(top), C(bottom), 90f);
            g.FillEllipse(b, x, y, d, d);
        }
        void Folder()
        {
            Box(2, 7, 16, 15, 3, 0xFCB939, 0xE39116);
            Box(2, 11, 35, 24, 3, 0xE89B1B, 0xCF7B0B);
            Box(5, 13, 29, 12, 2, 0xFFFFFF, 0xFFF1BD);
            Box(2, 16, 36, 18, 3, 0xFFE189, 0xFFB928);
        }
        void Parcel()
        {
            Box(4, 7, 32, 30, 5, 0x18B5A9, 0x006E77);
            Box(2, 4, 36, 11, 3, 0x39D5BD, 0x0DA99C);
            Stroke(0x006564, 1.5f, new(5,15), new(35,15));
            Box(16, 4, 8, 24, 2, 0x10545C, 0x063F50);
            for (int i = 0; i < 5; i++)
                Box(17 + i % 2 * 2, 5 + 3*i, 4, 2, 1, 0xFFFFFF, 0xCBF7F1);
            Box(16, 20, 8, 10, 2, 0xFFDC73, 0xFFA537);
            Box(18, 25, 4, 3, 1, 0x905926, 0x794519);
        }
        switch (kind)
        {
            case "Archive": Parcel(); break;
            case "Add":
                Parcel();
                Circle(18, 18, 22, 0xFFFFFF, 0xFFFFFF);
                Circle(20, 20, 18, 0x539AFF, 0x185CD2);
                Stroke(0xFFFFFF, 2.8f, new(24,29), new(34,29));
                Stroke(0xFFFFFF, 2.8f, new(29,24), new(29,34));
                break;
            case "Folder": Folder(); break;
            case "Extract To":
                Folder();
                Shape(0xFFFFFF, 15,1, 25,1, 25,13, 36,13, 20,30, 4,13, 15,13);
                Shape(0x1479DE, 17,2, 23,2, 23,15, 31,15, 20,27, 9,15, 17,15);
                break;
            case "Test":
                Box(6,5,28,32,4,0x758BA1,0x384C65);
                Box(9,8,22,26,2,0xFFFFFF,0xEAEEF5);
                Box(13,2,14,8,3,0xBDCAD9,0x879AAF);
                Stroke(0x089A61,4,new(13,21),new(18,26),new(28,15));
                break;
            case "View":
                Shape(0x306CB3, 2,6, 19,9, 21,9, 38,6, 38,34, 21,37, 19,37, 2,34);
                Shape(0xEDF6FD, 5,4, 19,7, 19,33, 5,30);
                Shape(0xD4E4F9, 21,7, 35,4, 35,30, 21,33);
                Shape(0xE75E47, 26,5, 31,4, 31,19, 29,17, 26,20);
                for (int y=12; y<=24; y+=6) Stroke(0x7897B4,1.7f,new(8,y),new(16,y+2));
                break;
            case "Delete":
                Shape(0xDE4144, 7,11, 33,11, 30,37, 10,37);
                Box(14,3,12,6,2,0xB82B35,0xD84B53);
                Box(4,7,32,5,2,0xFF8177,0xE74848);
                for (int x=14; x<=26; x+=6) Stroke(0xFFBBBB,2,new(x,17),new(x,31));
                break;
            case "Find":
                Stroke(0x263D60,7,new(25,25),new(35,35));
                Circle(2,2,29,0x6496D8,0x214F95);
                Circle(6,6,21,0xEDF8FF,0x78C9FC);
                Stroke(0xFFFFFF,2.5f,new(10,15),new(12,11),new(16,10));
                break;
            case "Wizard":
                Stroke(0x513797,6,new(5,35),new(26,14));
                Stroke(0xBA99FF,6,new(20,20),new(26,14));
                Shape(0xFFAC20, 13,2, 15,9, 22,11, 15,13, 13,20, 11,13, 4,11, 11,9);
                Shape(0xE78A12, 32,17, 34,23, 39,25, 34,27, 32,33, 30,27, 25,25, 30,23);
                Circle(28,2,6,0x47DAC6,0x07A594);
                break;
            case "Info":
                Circle(3,3,34,0x5EA6FC,0x1853BE);
                Circle(18,9,5,0xFFFFFF,0xFFFFFF);
                Stroke(0xFFFFFF,4,new(18,19),new(21,19),new(21,29));
                Stroke(0xFFFFFF,3,new(17,29),new(25,29));
                break;
            case "Repair":
                Box(3,7,28,29,4,0x46BD9E,0x08816C);
                Box(6,10,22,3,1,0xBBF3DD,0xBBF3DD);
                Stroke(0x334960,8,new(14,32),new(30,16));
                Circle(22,4,16,0xADC1CF,0x5B748A);
                Shape(0xFFFFFF, 28,2, 40,2, 40,14, 31,14, 28,11);
                Circle(12,30,4,0xFFFFFF,0xFFFFFF);
                break;
            case "Up":
                Stroke(0x416585,4,new(6,19),new(20,5),new(34,19));
                Stroke(0x416585,4,new(20,6),new(20,35));
                break;
            default:
                Box(6,2,28,36,3,0xBCCBDB,0x8199B0);
                Box(8,4,24,32,2,0xFFFFFF,0xE5EEF6);
                for (int y=13; y<31; y+=7) Stroke(0x6992B8,2,new(13,y),new(27,y));
                break;
        }
        return bitmap;
    }
}
