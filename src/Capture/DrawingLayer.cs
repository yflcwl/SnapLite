using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SnapLite
{
    internal sealed class Mark
    {
        public string Kind, Text = "", Family = "Microsoft YaHei UI";
        public Color Color = Ui.Accent, Outline = Color.White, Background = Color.Transparent;
        public int Width = 3, Opacity = 255, FontSize = 22, Stroke, Tips = 1, Shape;
        public int Angle;
        public bool BrushTool { get { return Kind == "pen" || Kind == "marker" || Kind == "highlight" || Kind == "eraser"; } }
        public bool Freehand { get { return BrushTool && Shape == 0; } }
        public bool CanRotate { get { return Kind != "mosaic" && Kind != "blur" && Kind != "zoom" && Kind != "eraser"; } }
        public FontStyle FontStyle;
        public DashStyle Dash;
        public List<Point> Points = new List<Point>();

        public Mark(string kind, Point start)
        {
            Kind = kind;
            Points.Add(start);
            if (kind == "marker" || kind == "highlight") Width = 16;
            if (kind == "highlight") { Color = Color.LightSkyBlue; Opacity = 110; }
            if (kind == "cover") Color = Color.Black;
            if (kind == "blur" || kind == "mosaic") Width = 12;
            if (kind == "eraser") Width = 20;
        }

        public Mark Copy()
        {
            Mark copy = (Mark)MemberwiseClone();
            copy.Points = new List<Point>(Points);
            return copy;
        }

        public void Move(int x, int y)
        {
            for (int i = 0; i < Points.Count; i++) Points[i] = new Point(Points[i].X + x, Points[i].Y + y);
        }

        public Rectangle LocalBounds
        {
            get
            {
                int left = Points[0].X, right = left, top = Points[0].Y, bottom = top;
                foreach (Point p in Points)
                {
                    left = Math.Min(left, p.X);
                    top = Math.Min(top, p.Y);
                    right = Math.Max(right, p.X);
                    bottom = Math.Max(bottom, p.Y);
                }
                if (Kind == "number") return new Rectangle(left, top, FontSize + 12, FontSize + 12);
                if (BrushTool) bottom = Math.Max(top + 1, bottom) + (Tips - 1) * (Width + 2);
                return Rectangle.FromLTRB(left, top, Math.Max(left + 1, right), Math.Max(top + 1, bottom));
            }
        }

        public Rectangle Bounds
        {
            get
            {
                Rectangle r = LocalBounds;
                if (Angle % 180 == 0) return r;
                double radians = Angle * Math.PI / 180;
                double c = Math.Abs(Math.Cos(radians)), s = Math.Abs(Math.Sin(radians));
                int w = (int)Math.Ceiling(r.Width * c + r.Height * s - 1e-8);
                int h = (int)Math.Ceiling(r.Width * s + r.Height * c - 1e-8);
                return new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
            }
        }

        public bool Contains(Point p)
        {
            Rectangle r = LocalBounds;
            if (Angle != 0)
            {
                using (Matrix inverse = new Matrix())
                {
                    inverse.RotateAt(-Angle, new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f));
                    Point[] point = { p };
                    inverse.TransformPoints(point);
                    p = point[0];
                }
            }
            int margin = Math.Max(5, Width / 2);
            if (!Rectangle.Inflate(r, margin, margin).Contains(p)) return false;
            if (Points.Count < 2 || !(Freehand || Kind == "poly" || Kind == "line" || Kind == "arrow" || Kind == "openArrow" || Kind == "reverse" || Kind == "double")) return true;
            using (GraphicsPath path = new GraphicsPath())
            using (Pen pen = new Pen(Color.Black, Width + 10) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                path.AddLines(Points.ToArray());
                for (int i = 0; i < (Freehand ? Tips : 1); i++, p.Y -= Width + 2)
                    if (path.IsOutlineVisible(p, pen)) return true;
                return false;
            }
        }

        public void Draw(Graphics g, Brush original = null)
        {
            Point a = Points[0], b = Points[Points.Count - 1];
            if (Kind == "text")
            {
                using (Font font = new Font(Family, FontSize, FontStyle, GraphicsUnit.Pixel))
                {
                    Size size = Size.Ceiling(g.MeasureString(Text, font));
                    if (Points.Count == 1) Points.Add(a);
                    Points[1] = a + size;
                }
            }
            Rectangle r = LocalBounds;
            GraphicsState saved = g.Save();
            if (Angle != 0)
            {
                float x = r.X + r.Width / 2f, y = r.Y + r.Height / 2f;
                g.TranslateTransform(x, y);
                g.RotateTransform(Angle);
                g.TranslateTransform(-x, -y);
            }
            Color ink = Color.FromArgb(Kind == "cover" ? 255 : Opacity, Color);
            using (SolidBrush brush = new SolidBrush(ink))
            using (Pen pen = new Pen(original ?? brush, Width))
            {
                pen.DashStyle = Dash;
                pen.LineJoin = LineJoin.Round;
                switch (Kind)
                {
                    case "rect": g.DrawRectangle(pen, r); break;
                    case "round": using (GraphicsPath path = Rounded(r, 12)) g.DrawPath(pen, path); break;
                    case "ellipse": g.DrawEllipse(pen, r); break;
                    case "cover":
                        if (Shape == 0) g.FillRectangle(brush, r);
                        else g.FillEllipse(brush, r);
                        break;
                    case "line": case "arrow": case "openArrow": case "reverse": case "double":
                        using (AdjustableArrowCap head = new AdjustableArrowCap(4, 5, Kind != "openArrow"))
                        {
                            if (Kind == "arrow" || Kind == "openArrow" || Kind == "double") pen.CustomEndCap = head;
                            if (Kind == "reverse" || Kind == "double") pen.CustomStartCap = head;
                            g.DrawLine(pen, a, b);
                        }
                        break;
                    case "text": case "number":
                        bool badge = Kind == "number";
                        using (Font font = new Font(Family, FontSize, FontStyle, GraphicsUnit.Pixel))
                        using (GraphicsPath path = new GraphicsPath())
                        using (StringFormat format = new StringFormat())
                        {
                            if (badge)
                            {
                                g.FillEllipse(brush, r);
                                format.Alignment = format.LineAlignment = StringAlignment.Center;
                            }
                            else
                            {
                                using (SolidBrush fill = new SolidBrush(Color.FromArgb(Background.A * Opacity / 255, Background))) g.FillRectangle(fill, r);
                            }
                            path.AddString(Text, font.FontFamily, (int)FontStyle, FontSize, r, format);
                            if (Stroke > 0)
                                using (Pen border = new Pen(Color.FromArgb(Opacity, Outline), Stroke) { LineJoin = LineJoin.Round }) g.DrawPath(border, path);
                            if (badge) brush.Color = Color.FromArgb(Opacity, Color.White);
                            g.FillPath(brush, path);
                        }
                        break;
                    default:
                        if (Kind != "marker") pen.StartCap = pen.EndCap = LineCap.Round;
                        int count = BrushTool ? Tips : 1;
                        r.Height -= (count - 1) * (Width + 2);
                        Point[] points = Points.ToArray();
                        for (int i = 0; i < count; i++)
                        {
                            if (Points.Count == 1) g.FillEllipse(original ?? brush, a.X - Width / 2, a.Y - Width / 2, Width, Width);
                            else if (BrushTool && Shape != 0)
                            {
                                if (Kind == "eraser")
                                {
                                    if (Shape == 3) g.FillRectangle(original ?? brush, r);
                                    else g.FillEllipse(original ?? brush, r);
                                }
                                else if (Shape == 3) g.DrawRectangle(pen, r);
                                else g.DrawEllipse(pen, r);
                            }
                            else g.DrawLines(pen, points);
                            if (i + 1 == count) break;
                            a.Y += Width + 2;
                            r.Y += Width + 2;
                            for (int j = 0; j < points.Length; j++) points[j].Y += Width + 2;
                        }
                        break;
                }
            }
            g.Restore(saved);
        }

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Min(Math.Min(r.Width, r.Height), 2 * radius);
            if (d < 2) path.AddRectangle(r);
            else
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
            }
            return path;
        }
    }

    internal sealed class DrawingLayer
    {
        public List<Mark> Items = new List<Mark>();
        readonly List<List<Mark>> undo = new List<List<Mark>>(), redo = new List<List<Mark>>();

        public void Record()
        {
            undo.Add(Items.ConvertAll(m => m.Copy()));
            if (undo.Count > 60) undo.RemoveAt(0);
            redo.Clear();
        }

        public void Undo(bool forward)
        {
            List<List<Mark>> from = forward ? redo : undo;
            if (from.Count == 0) return;
            (forward ? undo : redo).Add(Items);
            Items = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
        }

        public Bitmap Render(Bitmap source, Rectangle crop, int radius)
        {
            Bitmap image = new Bitmap(crop.Width, crop.Height, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(image))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(image: source, destRect: new Rectangle(Point.Empty, crop.Size), srcRect: crop, srcUnit: GraphicsUnit.Pixel);
                }
                foreach (Mark item in Items)
                {
                    Rectangle area = Rectangle.Intersect(item.Bounds, crop);
                    bool effect = item.Kind == "mosaic" || item.Kind == "blur" || item.Kind == "zoom";
                    if (effect && (area.Width <= 0 || area.Height <= 0)) continue;
                    area.Offset(-crop.X, -crop.Y);
                    using (Bitmap patch = effect ? image.Clone(area, PixelFormat.Format32bppArgb) : null)
                    using (Graphics g = Graphics.FromImage(image))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TranslateTransform(-crop.X, -crop.Y);
                        if (item.Kind == "eraser")
                        {
                            using (TextureBrush original = new TextureBrush(source))
                            {
                                g.CompositingMode = CompositingMode.SourceCopy;
                                item.Draw(g, original);
                            }
                        }
                        else if (!effect) item.Draw(g);
                        else
                        {
                            area.Offset(crop.Location);
                            if (item.Shape != 0 || item.Kind == "zoom")
                            {
                                using (GraphicsPath path = new GraphicsPath())
                                {
                                    path.AddEllipse(item.Bounds);
                                    g.SetClip(path);
                                }
                            }
                            if (item.Kind == "blur")
                            {
                                Blur(patch, Math.Min(18, item.Width));
                                g.DrawImageUnscaled(patch, area.Location);
                            }
                            else if (item.Kind == "mosaic")
                            {
                                using (Bitmap small = new Bitmap(patch, Math.Max(1, area.Width / item.Width), Math.Max(1, area.Height / item.Width)))
                                {
                                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                                    g.PixelOffsetMode = PixelOffsetMode.Half;
                                    g.DrawImage(small, area);
                                }
                            }
                            else
                            {
                                g.DrawImage(patch, area, new Rectangle(area.Width / 4, area.Height / 4, Math.Max(1, area.Width / 2),
                                    Math.Max(1, area.Height / 2)), GraphicsUnit.Pixel);
                                g.ResetClip();
                                using (Pen border = new Pen(item.Color, item.Width)) g.DrawEllipse(border, item.Bounds);
                            }
                        }
                    }
                }
                if (radius > 0)
                    using (Graphics g = Graphics.FromImage(image))
                    using (GraphicsPath path = Mark.Rounded(new Rectangle(Point.Empty, crop.Size), radius))
                    {
                        g.SetClip(path, CombineMode.Exclude);
                        g.CompositingMode = CompositingMode.SourceCopy;
                        using (SolidBrush clear = new SolidBrush(Color.FromArgb(0))) g.FillRectangle(clear, 0, 0, image.Width, image.Height);
                    }
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        static void Blur(Bitmap patch, int radius)
        {
            int w = patch.Width, h = patch.Height;
            double[] weights = new double[2 * radius + 1];
            double sum = 0;
            for (int i = -radius; i <= radius; i++) sum += weights[i + radius] = Math.Exp(-3.0 * i * i / (radius * radius));
            for (int i = 0; i < weights.Length; i++) weights[i] /= sum;
            BitmapData data = patch.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                byte[] pixels = new byte[data.Stride * h], temp = new byte[pixels.Length];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                for (int pass = 0; pass < 2; pass++)
                {
                    int step = pass == 0 ? 4 : data.Stride;
                    int length = pass == 0 ? w : h;
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            int index = y * data.Stride + x * 4;
                            int pos = pass == 0 ? x : y;
                            double b = 0, g = 0, r = 0;
                            for (int i = -radius; i <= radius; i++)
                            {
                                int src = index + (Math.Max(0, Math.Min(length - 1, pos + i)) - pos) * step;
                                double k = weights[i + radius];
                                b += k * pixels[src];
                                g += k * pixels[src + 1];
                                r += k * pixels[src + 2];
                            }
                            temp[index] = (byte)Math.Round(b);
                            temp[index + 1] = (byte)Math.Round(g);
                            temp[index + 2] = (byte)Math.Round(r);
                            temp[index + 3] = pixels[index + 3];
                        }
                    byte[] old = pixels;
                    pixels = temp;
                    temp = old;
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { patch.UnlockBits(data); }
        }
    }
}
