using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapLite
{
    internal partial class CaptureForm
    {
        ToolTip tip;
        ContextMenuStrip popup;
        readonly Dictionary<string, Rectangle> buttons = new Dictionary<string, Rectangle>();
        static readonly Dictionary<string, string> labels = new Dictionary<string, string>
        {
            {"select","选择标注 · Ctrl 多选，Ctrl+A 全选，Ctrl+Shift+C/V 复制粘贴，Alt 拖动克隆，[ ] 旋转"}, {"rect","矩形"}, {"ellipse","椭圆"}, {"arrow","箭头"},
            {"pen","铅笔"}, {"text","文字"}, {"number","序号"}, {"mosaic","马赛克"}, {"tools","其他标注工具"},
            {"style","颜色与样式 · 滚轮调粗细，Shift + 滚轮调透明度"}, {"undo","撤销"}, {"redo","重做"},
            {"scroll","长截图"}, {"extract","提取文字"}, {"pin","贴到桌面"}, {"save","另存为"},
            {"more","更多 · 选区尺寸、取色、导出"}, {"close","取消  Esc"}, {"copy","复制  Enter"}, {"apply","应用到原贴图"}
        };
        static readonly Dictionary<string, string> extras = new Dictionary<string, string>
        {
            {"round","圆角矩形"}, {"line","直线"}, {"poly","折线 · 逐点点击，双击结束"}, {"double","双向箭头"},
            {"reverse","反向箭头"}, {"openArrow","开放式箭头"}, {"marker","马克笔"}, {"highlight","荧光笔"}, {"eraser","橡皮擦"},
            {"cover","不透明遮挡"}, {"blur","高斯模糊"}, {"letter","字母序号"}, {"zoom","局部放大镜"}, {"lasso","自由选中"}
        };
        string hover;
        float uiScale = 1;

        static void Panel(Graphics g, Rectangle r, Color fill, int curve)
        {
            using (GraphicsPath path = Mark.Rounded(r, curve))
            using (SolidBrush brush = new SolidBrush(fill)) g.FillPath(brush, path);
        }

        static Point[] Grips(Rectangle r)
        {
            int x = r.Left + r.Width / 2, y = r.Top + r.Height / 2;
            return new [] { new Point(r.Left, r.Top), new Point(x, r.Top), new Point(r.Right, r.Top),
                new Point(r.Right, y), new Point(r.Right, r.Bottom), new Point(x, r.Bottom), new Point(r.Left, r.Bottom), new Point(r.Left, y) };
        }

        string ButtonAt(Point p)
        {
            foreach (var item in buttons) if (item.Value.Contains(p)) return item.Key;
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (!live)
            {
                using (HatchBrush tiles = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(81, 88, 92), Color.FromArgb(65, 71, 76)))
                    g.FillRectangle(tiles, canvas);
                g.DrawImage(source, canvas);
            }
            else g.DrawImageUnscaled(source, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool editing = !area.IsEmpty;
            Rectangle focus = editing ? area : windows.Count == 0 ? Rectangle.Empty : windows[level];
            Rectangle r = View(focus);
            GraphicsState state = g.Save();
            if (!focus.IsEmpty) g.ExcludeClip(r);
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(109, 8, 19, 40))) g.FillRectangle(dim, ClientRectangle);
            g.Restore(state);
            buttons.Clear();
            if (!focus.IsEmpty)
            {
                if (preview != null && editing)
                {
                    using (HatchBrush tiles = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(81, 88, 92), Color.FromArgb(65, 71, 76)))
                        g.FillRectangle(tiles, r);
                    if (scale == 1) g.DrawImageUnscaled(preview, r.Location);
                    else g.DrawImage(preview, r);
                }
                if (draft != null || lasso.Count > 1)
                {
                    state = g.Save();
                    g.SetClip(r);
                    g.TranslateTransform(canvas.X, canvas.Y);
                    g.ScaleTransform(scale, scale);
                    if (draft != null)
                    {
                        if (draft.Kind == "blur" || draft.Kind == "mosaic" || draft.Kind == "zoom")
                        {
                            using (SolidBrush shade = new SolidBrush(Color.FromArgb(150, Ui.Accent)))
                            {
                                if (draft.Kind == "zoom" || draft.Shape != 0)
                                {
                                    g.FillEllipse(shade, draft.Bounds);
                                    g.DrawEllipse(Pens.White, draft.Bounds);
                                }
                                else
                                {
                                    g.FillRectangle(shade, draft.Bounds);
                                    g.DrawRectangle(Pens.White, draft.Bounds);
                                }
                            }
                        }
                        else draft.Draw(g);
                    }
                    if (lasso.Count > 1) g.DrawLines(Pens.DodgerBlue, lasso.ToArray());
                    g.Restore(state);
                }
                using (Pen outline = new Pen(Color.FromArgb(69, 159, 255), 2))
                using (Pen line = new Pen(Ui.Accent, 1.5f))
                {
                    g.DrawRectangle(outline, r);
                    if (editing && drag == "" && inline==null && !reading)
                        foreach (Point p in Grips(r))
                        {
                            g.FillEllipse(Brushes.White, p.X - 4, p.Y - 4, 8, 8);
                            g.DrawEllipse(line, p.X - 4, p.Y - 4, 8, 8);
                        }
                    if (selected.Count > 0)
                    {
                        Rectangle bounds = Rectangle.Inflate(View(SelectionBounds()), 4, 4);
                        if (selected.Count > 1)
                            foreach (Mark item in selected) g.DrawRectangle(line, View(item.Bounds));
                        g.DrawRectangle(Pens.White, bounds);
                        line.DashStyle = DashStyle.Dash;
                        g.DrawRectangle(line, bounds);
                        g.FillRectangle(Brushes.White, bounds.Right - 4, bounds.Bottom - 4, 8, 8);
                        g.DrawRectangle(line, bounds.Right - 4, bounds.Bottom - 4, 8, 8);
                    }
                }
                if(reading || inline!=null){
                    if(inline!=null)inline.Draw(g,r);
                    TextBar(g,r);
                    return;
                }
                string dimensions = focus.Width + " × " + focus.Height + " px";
                if (!editing && !picking) dimensions += "   ·   层级 " + (level + 1);
                if(selected.Count>0 || (tool!="" && tool!="select" && tool!="lasso")){
                    Mark current=StyleForTool();
                    bool font=current.Kind=="text" || current.Kind=="number";
                    dimensions+="   ·   "+(font?"字号 "+current.FontSize:"粗细 "+current.Width)+" px";
                    if(current.Kind!="cover")dimensions+="   "+Math.Round(current.Opacity/2.55)+"%";
                }
                Size size = TextRenderer.MeasureText(dimensions, Font);
                Rectangle badge = new Rectangle(Math.Max(3, Math.Min(Width - size.Width - 20, r.X)), r.Y > size.Height + 16 ? r.Y - size.Height - 14 : r.Y + 8,
                    size.Width + 14, size.Height + 8);
                Panel(g, badge, Color.FromArgb(239, 13, 40, 85), 6);
                TextRenderer.DrawText(g, dimensions, Font, badge, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (editing && drag == "" && !picking) DrawBar(g, r);
            }
            if ((!editing || picking || drag == "crop" || drag == "size") && ShowLens && canvas.Contains(mouse)) DrawLens(g);
        }

        Color Sample()
        {
            Point p = Pixel(mouse);
            p.X = Math.Min(source.Width - 1, p.X);
            p.Y = Math.Min(source.Height - 1, p.Y);
            if (preview != null && area.Contains(p)) return preview.GetPixel(p.X - area.X, p.Y - area.Y);
            return source.GetPixel(p.X, p.Y);
        }

        void DrawLens(Graphics g)
        {
            Rectangle monitor = LocalArea(Screen.FromPoint(PointToScreen(mouse)).Bounds, desktop);
            Color color = Sample();
            string label = FormatColor(color, ColorMode);
            bool compact=Settings.On("compactLens");
            int w = Math.Max(168, TextRenderer.MeasureText(label, Font).Width + 55), h = 116 + (compact?1:2) * Font.Height;
            int x = mouse.X + w + 30 < monitor.Right ? mouse.X + 24 : mouse.X - w - 24;
            int y = mouse.Y + h + 30 < monitor.Bottom ? mouse.Y + 24 : mouse.Y - h - 24;
            Rectangle lens = new Rectangle(x, y, w, h);
            Panel(g, lens, Color.FromArgb(248, 13, 34, 68), 10);
            Point p = Pixel(mouse);
            int count = 85 / lensZoom;
            int cx = x + w / 2, cy = y + 52;
            GraphicsState state = g.Save();
            g.SetClip(new Rectangle(x + 6, y + 6, w - 12, 92));
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            bool usePreview = preview != null && area.Contains(p);
            Rectangle sample = new Rectangle(p.X - count, p.Y - count, count * 2 + 1, count * 2 + 1);
            if (usePreview) sample.Offset(-area.X, -area.Y);
            int side = sample.Width * lensZoom;
            g.DrawImage(usePreview ? preview : source, new Rectangle(cx - side / 2, cy - side / 2, side, side), sample, GraphicsUnit.Pixel);
            if(Settings.On("lensGrid") && lensZoom>=5){
                using(var grid=new Pen(Color.FromArgb(90,105,162,242))){
                    for(int i=-count;i<=count+1;i++){
                        int d=i*lensZoom-lensZoom/2;
                        g.DrawLine(grid,cx+d,y,cx+d,y+99);g.DrawLine(grid,x,cy+d,x+w,cy+d);
                    }
                }
            }
            g.Restore(state);
            using (Pen cross = new Pen(Color.FromArgb(90, 179, 255), 2))
            {
                g.DrawRectangle(Pens.Black, cx - lensZoom / 2 - 2, cy - lensZoom / 2 - 2, lensZoom + 4, lensZoom + 4);
                g.DrawRectangle(cross, cx - lensZoom / 2, cy - lensZoom / 2, lensZoom, lensZoom);
            }
            Panel(g, new Rectangle(x + 12, y + 103, 15, 15), color, 4);
            TextRenderer.DrawText(g, label, Font, new Point(x + 31, y + 102), Color.White);
            if(!compact)TextRenderer.DrawText(g, LocalKey.Hint("color")+" 复制   "+LocalKey.Hint("format")+" 切换   Esc 退出", Font, new Point(x + 9, y + 106 + Font.Height), Color.LightGray);
        }

        void DrawBar(Graphics g, Rectangle r)
        {
            Point corner = new Point(r.Right - 1, r.Bottom - 1);
            Rectangle monitor = LocalArea(Screen.FromPoint(PointToScreen(corner)).Bounds, desktop);
            int n = labels.Count - (mode == "pinEdit" ? 0 : 1) - (live ? 0 : 1);
            uiScale = Math.Min((float)MonitorScale(corner), (monitor.Width - 12f) / (n * 34 + 24));
            int step = (int)(34 * uiScale), gap = (int)(6 * uiScale);
            int width = step * n + gap * 4, height = step + 12;
            int left = Math.Max(monitor.Left + 6, Math.Min(monitor.Right - width - 6, r.Right - width));
            int top = r.Bottom + 12;
            if (top + height > monitor.Bottom - 6) top = r.Top - height - 12;
            if (top < monitor.Top + 6) top = monitor.Bottom - height - 12;
            Rectangle bar = new Rectangle(left, top, width, height);
            Panel(g, Rectangle.Inflate(new Rectangle(left, top + 3, width, height), 3, 3), Color.FromArgb(38, Color.Black), 14);
            Panel(g, Rectangle.Inflate(bar, 1, 1), Ui.Line, 12);
            Panel(g, bar, Ui.Surface, 11);
            int x = left + gap;
            foreach (var pair in labels)
            {
                string id = pair.Key;
                if ((id == "apply" && mode != "pinEdit") || (id == "scroll" && !live)) continue;
                if (id == "undo" || id == "extract")
                {
                    using (Pen divider = new Pen(Ui.Line)) g.DrawLine(divider, x + gap / 2, top + 12, x + gap / 2, top + height - 12);
                    x += gap;
                }
                Rectangle button = new Rectangle(x, top + 6, step, step);
                buttons[id] = button;
                bool active = tool == id || (id == "tools" && extras.ContainsKey(tool));
                bool primary = id == "copy" || id == "apply";
                if (primary || active || hover == id)
                    Panel(g, Rectangle.Inflate(button, -1, -1), primary ? Ui.Accent : active ? Color.FromArgb(55, Ui.Accent) : Ui.Bg, 7);
                GraphicsState state = g.Save();
                g.TranslateTransform(x + step / 2, top + height / 2);
                g.ScaleTransform(uiScale, uiScale);
                using (Pen p = new Pen(primary ? Color.White : active ? Ui.Highlight : Ui.Ink, 1.65f)
                    { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    switch (id)
                    {
                        case "select": g.DrawPolygon(p, new[]{new Point(-7,-8),new Point(8,-2),new Point(1,1),new Point(-2,8)}); break;
                        case "rect": g.DrawRectangle(p,-8,-6,16,12); break;
                        case "ellipse": g.DrawEllipse(p,-8,-7,16,14); break;
                        case "arrow": g.DrawLine(p,-7,7,7,-7); g.DrawLine(p,7,-7,0,-7); g.DrawLine(p,7,-7,7,0); break;
                        case "pen": g.DrawPolygon(p,new[]{new Point(-8,8),new Point(-7,3),new Point(4,-8),new Point(8,-4),new Point(-3,7)}); g.DrawLine(p,1,-5,5,-1); break;
                        case "text": g.DrawLine(p,-7,-7,7,-7); g.DrawLine(p,0,-7,0,7); g.DrawLine(p,-3,7,3,7); break;
                        case "number": g.DrawEllipse(p,-8,-8,16,16); g.DrawLine(p,0,-4,0,4); g.DrawLine(p,-2,-2,0,-4); break;
                        case "mosaic":
                            using (SolidBrush tile = new SolidBrush(p.Color))
                                for(int j=0;j<3;j++) for(int i=0;i<3;i++) if((i+j)%2==0) g.FillRectangle(tile,-8+i*6,-8+j*6,5,5);
                            break;
                        case "tools": g.DrawLine(p,-5,-2,0,3); g.DrawLine(p,0,3,5,-2); break;
                        case "style": using(SolidBrush b=new SolidBrush(StyleForTool().Color)) g.FillEllipse(b,-8,-8,16,16); g.DrawEllipse(Pens.Gray,-8,-8,16,16); break;
                        case "undo": case "redo":
                            if(id=="redo")g.ScaleTransform(-1,1);
                            g.DrawLine(p,-8,-3,2,-3); g.DrawLine(p,-8,-3,-4,-7); g.DrawLine(p,-8,-3,-4,1); g.DrawArc(p,-3,-3,10,10,-90,180); break;
                        case "scroll": g.DrawRectangle(p,-6,-8,12,16); g.DrawLine(p,0,-4,0,4); g.DrawLine(p,-3,1,0,4); g.DrawLine(p,0,4,3,1); break;
                        case "extract":
                            for(int j=0;j<4;j++){g.DrawLine(p,-8,-4,-8,-8);g.DrawLine(p,-8,-8,-4,-8);g.RotateTransform(90);}
                            g.DrawLine(p,-4,-3,4,-3); g.DrawLine(p,0,-3,0,4); break;
                        case "pin": g.RotateTransform(38); g.DrawLine(p,-5,-7,5,-7); g.DrawLine(p,-3,-7,-5,1); g.DrawLine(p,3,-7,5,1); g.DrawLine(p,-6,1,6,1); g.DrawLine(p,0,1,0,9); break;
                        case "save": g.DrawRectangle(p,-7,-7,14,14); g.DrawRectangle(p,-3,1,6,6); g.DrawLine(p,-3,-4,3,-4); break;
                        case "more": for(int j=-1;j<=1;j++)g.DrawEllipse(p,j*6-1,-1,2,2); break;
                        case "close": g.DrawLine(p,-5,-5,5,5);g.DrawLine(p,5,-5,-5,5); break;
                        case "copy": g.DrawLine(p,-7,0,-2,5);g.DrawLine(p,-2,5,7,-5); break;
                        case "apply": g.DrawArc(p,-7,-7,14,14,-90,280); g.DrawLine(p,-7,0,-9,4);g.DrawLine(p,-7,0,-3,3);break;
                    }
                }
                g.Restore(state);
                x += step;
            }
        }
    }
}
