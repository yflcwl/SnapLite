using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class CaptureTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("截图测试失败：" + message);
        }

        sealed class Editor : CaptureForm
        {
            public Editor(Action<string, Bitmap> callback) : base(new Bitmap(160, 120), "edit", callback) { }
            public void DragImage(int x, int y, int dx, int dy,Action during=null)
            {
                Rectangle monitor = Screen.FromPoint(Cursor.Position).Bounds;
                int left = monitor.Left - Left + (monitor.Width - 160) / 2;
                int top = monitor.Top - Top + (monitor.Height - 120) / 2;
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x+left, y+top, 0));
                OnMouseMove(new MouseEventArgs(MouseButtons.Left, 1, x+left+dx, y+top+dy, 0));
                if(during!=null)during();
                OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x+left+dx, y+top+dy, 0));
            }
            public void Wheel(int delta)
            {
                OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 0, 0, delta));
            }
            public void Press(Keys key)
            {
                Message msg = new Message();
                ProcessCmdKey(ref msg, key);
            }
        }
        public static void Run()
        {
            Check(CaptureForm.LocalArea(new Rectangle(-45, 12, 100, 70), new Rectangle(-1920, 0, 3840, 1080)) ==
                new Rectangle(1875, 12, 100, 70), "跨屏区域偏移");
            Check(CaptureForm.LocalArea(new Rectangle(-50, -10, 100, 30), new Rectangle(0, 0, 1920, 1080)) ==
                new Rectangle(0, 0, 50, 20), "重复截取须裁掉屏外部分");
            Check(CaptureForm.FormatColor(Color.FromArgb(8, 127, 114), 0) == "#087F72", "取色补零");
            Check(CaptureForm.FormatColor(Color.Blue, 1) == "rgb(0, 0, 255)", "RGB");
            Check(CaptureForm.FormatColor(Color.Blue, 2) == "hsl(240, 100%, 50%)", "HSL");
            Check(CaptureForm.FormatColor(Color.Gray, 3) == "hsv(0, 0%, 50%)", "HSV 灰度");
            int calls = 0;
            Settings.Set("local.cover",((int)Keys.F8).ToString());
            using(var e=new Editor((a,b)=>{b.Dispose();calls++;})){
                int saves=0;
                e.SaveImage=(image,quick)=>{saves++;Check(image.GetPixel(20,20).A==255,"只允许保存遮挡后像素");return false;};
                e.Press(Keys.F8);
                e.DragImage(15,15,30,30,()=>e.Press(Keys.Control|Keys.S));
                Check(calls==0 && saves==0 && !e.IsDisposed,"遮挡未完成时不能输出原图");
                e.Press(Keys.Control|Keys.S);
                Check(saves==1 && !e.IsDisposed && calls==0,"取消保存时保留编辑器");
                e.Press(Keys.Control|Keys.S);
                Check(saves==2,"取消保存后可重试");
            }
            Settings.Set("local.cover",null);
            using (Editor e = new Editor((action, image) => { image.Dispose(); calls++; }))
            {
                e.Press(Keys.Escape);
                Check(calls == 0 && e.IsDisposed, "取消不应产生输出");
            }
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(action == "copy" && image.Size == new Size(159,120), "选区键盘缩放后复制");
                calls++;
            }))
            {
                e.Press(Keys.Shift | Keys.Left);
                e.Press(Keys.Enter);
                Check(calls == 1 && e.IsDisposed, "完成仅回调一次");
            }
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(image.GetPixel(20, 24).A == 0 && image.GetPixel(90, 24).A > 0, "移动标注并重做后应恢复其最终位置");
                calls++;
            }))
            {
                e.Press(Keys.R);
                e.DragImage(20, 20, 30, 30);
                e.Press(Keys.V);
                e.DragImage(20, 24, 70, 0);
                e.Press(Keys.Control | Keys.Z);
                e.Press(Keys.Control | Keys.Y);
                e.Press(Keys.Enter);
                Check(calls == 2, "标注后复制");
            }
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(image.GetPixel(20, 24).A > 0, "空格应退出绘图，按回车复制时保留已有标注");
                calls++;
            }))
            {
                e.Press(Keys.R);
                e.DragImage(20, 20, 30, 30);
                e.Press(Keys.Space);
                e.Press(Keys.Enter);
                Check(calls == 3, "退出绘图");
            }
            using (Editor e = new Editor((action, image) => image.Dispose()))
            {
                e.Press(Keys.R);
                e.Wheel(240);
                e.Wheel(-120);
                e.Press(Keys.Escape);
            }
            Settings.Reload();
            var style=Settings.Get("draw.rect","").Split('|');
            Check(style[3]=="4" && style[4]=="255","普通滚轮每格调整一像素线宽，保留透明度");
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(image.GetPixel(20, 24).A == 255 && image.GetPixel(17,30).A>0, "重开后选中标注可滚动加粗");
                calls++;
            }))
            {
                e.Press(Keys.R);
                e.DragImage(20, 20, 30, 30);
                e.Press(Keys.Control|Keys.A);
                e.Wheel(480);
                e.Press(Keys.Enter);
                Check(calls == 4, "工具样式恢复");
            }
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(image.GetPixel(20, 25).A > 0 && image.GetPixel(32, 37).A > 0 &&
                    image.GetPixel(95, 25).A > 0 && image.GetPixel(107, 37).A > 0, "全选复制标注与重做");
                calls++;
            }))
            {
                e.Press(Keys.R);
                e.DragImage(20, 20, 25, 30);
                e.DragImage(95, 20, 25, 30);
                e.Press(Keys.Control | Keys.A);
                e.Press(Keys.Control | Keys.D);
                e.Press(Keys.Control | Keys.Z);
                e.Press(Keys.Control | Keys.Shift | Keys.Z);
                e.Press(Keys.Enter);
                Check(calls == 5, "复制多选不应提前完成截图");
            }
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(image.GetPixel(60, 30).A > 0 && image.GetPixel(40, 50).A == 0, "围绕中心旋转矩形");
                calls++;
            }))
            {
                e.Press(Keys.R);
                e.DragImage(40, 50, 60, 20);
                e.Press(Keys.V);
                e.DragImage(40, 50, 0, 0);
                for (int i = 0; i < 6; i++) e.Press(Keys.OemCloseBrackets);
                e.Press(Keys.Enter);
                Check(calls == 6, "旋转后完成");
            }
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(image.GetPixel(20, 25).A > 0 && image.GetPixel(100, 25).A > 0 &&
                    image.GetPixel(60, 25).A == 0, "从右下角缩放多个标注，保持相对位置");
                calls++;
            }))
            {
                e.Press(Keys.R);
                e.DragImage(20, 20, 10, 20);
                e.DragImage(60, 20, 10, 20);
                e.Press(Keys.Control | Keys.A);
                e.DragImage(74, 44, 50, 20);
                e.Press(Keys.Enter);
                Check(calls == 7, "多选缩放");
            }
            using (Bitmap source = new Bitmap(100, 80))
            {
                using (Graphics g = Graphics.FromImage(source)) g.Clear(Color.White);
                source.SetPixel(15, 20, Color.Red);
                source.SetPixel(0, 0, Color.Blue);
                Rectangle crop = new Rectangle(10, 10, 60, 50);
                DrawingLayer layer = new DrawingLayer();
                Mark cover = new Mark("cover", new Point(12, 15)) { Color = Color.Black };
                cover.Points.Add(new Point(35, 35));
                layer.Record();
                layer.Items.Add(cover);
                using (Bitmap image = layer.Render(source, crop, 0))
                {
                    Check(image.Size == crop.Size && image.GetPixel(0, 0).ToArgb() == Color.White.ToArgb(), "仅输出选区");
                    Check(image.GetPixel(5, 10).ToArgb() == Color.Black.ToArgb(), "实色覆盖位置");
                    using (Bitmap reopened = new DrawingLayer().Render(image, new Rectangle(Point.Empty, image.Size), 0))
                        Check(reopened.GetPixel(5, 10).ToArgb() == Color.Black.ToArgb(), "历史重开不可恢复遮挡原图");
                }
                layer.Record();
                cover.Move(40, 0);
                using (Bitmap image = layer.Render(source, crop, 0))
                    Check(image.GetPixel(5, 10).ToArgb() == Color.Red.ToArgb(), "移动恢复原像素");
                layer.Undo(false);
                Check(layer.Items[0].Points[0].X == 12, "撤销不能共享点列表");
                layer.Undo(true);
                Check(layer.Items[0].Points[0].X == 52, "重做");
                layer.Undo(false);
                layer.Record();
                layer.Items.Clear();
                layer.Undo(true);
                Check(layer.Items.Count == 0, "新操作清空重做");
                using (Bitmap image = layer.Render(source, crop, 12))
                    Check(image.GetPixel(0, 0).ToArgb() == 0, "圆角透明像素不能携带原图");
                foreach (string tool in new [] { "rect", "round", "ellipse", "line", "poly", "arrow", "double", "reverse",
                    "pen", "marker", "highlight", "mosaic", "blur", "text", "number", "zoom" })
                {
                    Mark item = new Mark(tool, new Point(11, 12)) { Color = Color.Black, Text = "A" };
                    item.Points.Add(new Point(43, 39));
                    layer.Items.Clear();
                    layer.Items.Add(item);
                    using (Bitmap image = layer.Render(source, crop, 0))
                    {
                        int changed = 0;
                        for (int y = 0; y < image.Height; y++)
                            for (int x = 0; x < image.Width; x++)
                                if (image.GetPixel(x,y) != source.GetPixel(x+10,y+10)) changed++;
                        Check(changed > 0, tool + " 未渲染");
                    }
                }
                layer.Items.Clear();
                Mark edge = new Mark("mosaic", new Point(70, 20));
                edge.Points.Add(new Point(80, 30));
                layer.Items.Add(edge);
                using (Bitmap image = layer.Render(source, crop, 0))
                    Check(image.GetPixel(59, 10) == source.GetPixel(69, 20), "遮挡刚好触及裁切边缘时不应处理空区域");
                layer.Items.Clear();
                layer.Items.Add(cover);
                cover.Move(-40, 0);
                Mark eraser = new Mark("eraser", new Point(12, 20));
                eraser.Points.Add(new Point(28, 20));
                layer.Items.Add(eraser);
                using (Bitmap image = layer.Render(source, crop, 0))
                    Check(image.GetPixel(5, 10).ToArgb() == Color.Red.ToArgb(), "橡皮恢复对应原图像素");
                Check(source.GetPixel(15, 20).ToArgb() == Color.Red.ToArgb(), "不得修改来源");
                layer.Items.Clear();
                Mark pen = new Mark("pen", new Point(15, 20)) { Color = Color.Black, Tips = 3, Width = 4 };
                layer.Items.Add(pen);
                using (Bitmap image = layer.Render(source, crop, 0))
                    Check(image.GetPixel(5, 22).R == 0 && pen.Bounds.Contains(15, 32), "多笔尖单击及选中范围");
                pen.Shape = 1;
                pen.Tips = 1;
                pen.Points.Add(new Point(45, 40));
                using (Bitmap image = layer.Render(source, crop, 0))
                    Check(image.GetPixel(20, 10).R == 0 && image.GetPixel(20, 20).R == 255, "画笔椭圆范围");
                layer.Items.Clear();
                layer.Items.Add(new Mark("cover", new Point(11, 11)) { Points = { new Point(60, 50) } });
                layer.Items.Add(new Mark("eraser", new Point(15, 20)) { Shape = 3, Width = 4, Points = { new Point(45, 40) } });
                using (Bitmap image = layer.Render(source, crop, 0))
                    Check(image.GetPixel(8, 27).R == 255 && image.GetPixel(4, 30).R == 0, "橡皮矩形范围");
                layer.Items.Clear();
                Mark outlined = new Mark("openArrow", new Point(15, 20)) { Width = 2, Color = Color.Black };
                outlined.Points.Add(new Point(50, 20));
                layer.Items.Add(outlined);
                using (Bitmap image = layer.Render(source, crop, 0))
                    Check(image.GetPixel(32, 7).R < 150 && image.GetPixel(32, 10).R < 150, "开放式箭头和线段");
                layer.Items.Clear();
                Mark label = new Mark("text", new Point(22, 30)) { Text = "abcdef", FontSize = 12, Background = Color.Green, Opacity = 125 };
                layer.Items.Add(label);
                using (Bitmap blank = new Bitmap(100, 80))
                {
                    using (Bitmap before = layer.Render(blank, new Rectangle(0, 0, 100, 80), 0))
                        Check(before.GetPixel(23, 31).A == 125, "文字底色跟随透明度");
                    Rectangle initial = label.Bounds;
                    label.Angle = 90;
                    using (Bitmap after = layer.Render(blank, new Rectangle(0, 0, 100, 80), 0))
                    {
                        Rectangle turned = label.Bounds;
                        Point p = new Point(turned.Left + 3, turned.Top + 3);
                        Check(turned.Width == initial.Height && turned.Height == initial.Width &&
                            after.GetPixel(p.X, p.Y).A > 0 && label.Contains(p) && !label.Contains(initial.Location), "文字旋转后的输出及命中区域");
                    }
                }
            }
            Console.WriteLine("PASS capture editor selection, rotation, undo, brush and eraser scopes");
        }
    }
}
