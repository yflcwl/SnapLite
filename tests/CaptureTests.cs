using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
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
        sealed class Target : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }
        sealed class Reveal : CaptureForm
        {
            public bool Painted;
            public double PaintedOpacity = -1;
            public Reveal(Bitmap image) : base(image, "pinEdit", (a,b) => b.Dispose()) { }
            protected override void OnShown(EventArgs e) { }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (!Painted) { Painted = true; PaintedOpacity = Opacity; }
            }
        }
        static void ControlLevels()
        {
            using (var target = new Target { StartPosition = FormStartPosition.Manual, Location = new Point(-16000,-16000), ShowInTaskbar = false })
            using (var editor = new Editor((a,b) => b.Dispose()))
            {
                var strip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
                strip.Items.Add("One");
                var button = strip.Items.Add("Two");
                target.Controls.Add(strip);
                target.Show();
                Application.DoEvents();
                Rectangle bounds = strip.RectangleToScreen(strip.ClientRectangle);
                Rectangle expected = button.Bounds;
                Point mouse = new Point(expected.Left + 6, expected.Top + 6);
                Func<string,FieldInfo> field = name => typeof(CaptureForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                field("desktop").SetValue(editor,bounds);
                field("mouse").SetValue(editor,mouse);
                field("area").SetValue(editor,Rectangle.Empty);
                field("live").SetValue(editor,true);
                var levels = (System.Collections.Generic.List<Rectangle>)field("windows").GetValue(editor);
                levels.Add(strip.ClientRectangle);
                field("controlWindow").SetValue(editor,strip.Handle);
                IntPtr handle = editor.Handle;
                editor.Wheel(-120);
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (levels.Count == 1 && timer.ElapsedMilliseconds < 5000) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
                Check(levels.Count > 1 && levels[1] == expected && (int)field("level").GetValue(editor) == 1,
                    "向下滚动应命中没有独立 HWND 的第二个按钮");
                editor.Wheel(120);
                Check((int)field("level").GetValue(editor) == 0,"向上滚动返回原生父控件");
                field("nativeLevels").SetValue(editor,1);
                levels.Add(new Rectangle(expected.Left+1,expected.Top+1,4,4));
                field("level").SetValue(editor,1);
                typeof(CaptureForm).GetMethod("Detect",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(editor,null);
                Check(levels.Count<3 || levels[2].Contains(mouse),"移动到兄弟控件后清除旧子控件");
            }
        }
        public static void Run()
        {
            Settings.Set("history","1");
            string[] files=History.Files();
            Clipboard.SetText("unchanged");
            using(var reveal=new Reveal(new Bitmap(160,120))){
                reveal.StartPosition=FormStartPosition.Manual;
                reveal.Location=new Point(-16000,-16000);
                reveal.Show();
                Check(reveal.Painted && reveal.PaintedOpacity==0 && reveal.Opacity==1,"首帧绘制完成前保持透明，完成后一次显示");
                reveal.Painted=false; reveal.PaintedOpacity=-1;
                reveal.Hide(); reveal.Show();
                Check(reveal.Painted && reveal.PaintedOpacity==0 && reveal.Opacity==1,"重新显示时也先绘制后显示");
                reveal.Close();
            }
            Console.WriteLine("PASS first frame painted before overlay is revealed");
            foreach(Keys key in new[]{Keys.Escape,Keys.C}){
                using(var editor=new Editor((a,b)=>{b.Dispose();throw new Exception("意外输出图片");})){
                    Check(typeof(CaptureForm).GetField("tip",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(editor)==null,
                        "打开编辑器时不提前分配工具提示");
                    var canvas=(Rectangle)typeof(CaptureForm).GetField("canvas",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(editor);
                    typeof(CaptureForm).GetField("mouse",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(editor,canvas.Location);
                    editor.Press(key);
                    Check(editor.IsDisposed && string.Join("|",files)==string.Join("|",History.Files()),"取消和取色不保存截图");
                    Check(key==Keys.C?Clipboard.GetText().StartsWith("#"):Clipboard.GetText()=="unchanged","取消不改剪贴板，取色只复制颜色");
                }
            }
            Console.WriteLine("PASS cancel and sample color keep history unchanged");
            Size adjusted = Size.Empty;
            using (var editor = new Editor((action,image) =>
            {
                using (image) adjusted = image.Size;
            }))
            {
                typeof(CaptureForm).GetField("ratio",BindingFlags.Instance | BindingFlags.NonPublic).SetValue(editor,16f/9);
                typeof(CaptureForm).GetField("area",BindingFlags.Instance | BindingFlags.NonPublic).SetValue(editor,new Rectangle(0,0,160,90));
                editor.Press(Keys.Shift | Keys.Up);
                editor.Press(Keys.Enter);
                Check(adjusted == new Size(158,89), "固定 16:9 时仍能按高度逐像素缩放");
            }
            using (var editor = new Editor((action,image) => { using(image) adjusted=image.Size; }))
            {
                typeof(CaptureForm).GetField("ratio",BindingFlags.Instance | BindingFlags.NonPublic).SetValue(editor,1f/3);
                typeof(CaptureForm).GetField("area",BindingFlags.Instance | BindingFlags.NonPublic).SetValue(editor,new Rectangle(0,0,27,81));
                editor.Press(Keys.Shift | Keys.Up);
                editor.Press(Keys.Right);
                editor.Press(Keys.Enter);
                Check(adjusted == new Size(27,80), "平移不改变锁定比例微调后的尺寸");
            }
            ControlLevels();
            using (var dimension = new NumericUpDown { Maximum = 1920, Value = 101 })
            {
                CaptureForm.ChangeUnit(dimension,1920,1.5m,true);
                Check(dimension.Value == 67.33m && dimension.Maximum == 1280, "150% 下保留 DIP 小数和上限");
                CaptureForm.ChangeUnit(dimension,1920,1.5m,false);
                Check(dimension.Value == 101 && dimension.Maximum == 1920, "切回物理像素无损");
            }
            Console.WriteLine("PASS UI Automation child selection, parent wheel, DIP roundtrip and aspect ratio");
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
            string savedRect = Settings.Get("draw.rect", "");
            Settings.Set("draw.rect", null);
            try
            {
                using (Editor e = new Editor((action, image) => image.Dispose()))
                {
                    e.Press(Keys.R);
                    e.DragImage(20, 20, 30, 30);
                    var layer = (DrawingLayer)typeof(CaptureForm).GetField("layer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(e);
                    int initial = layer.Items[0].Width;
                    e.Wheel(120);
                    Check(layer.Items.Count == 1 && layer.Items[0].Width == initial + 1, "未选中标注时滚轮直接调整刚绘制图形粗细");
                    var preview = typeof(CaptureForm).GetField("preview", BindingFlags.Instance | BindingFlags.NonPublic);
                    Func<int> edgeAlpha = () => ((Bitmap)preview.GetValue(e)).GetPixel(17, 35).A;
                    Check(edgeAlpha() == 0, "细框预览不应覆盖外侧像素");
                    e.Wheel(360);
                    Check(edgeAlpha() > 0, "松开鼠标后滚轮加粗应立即更新矩形预览");
                    e.Wheel(-360);
                    Check(edgeAlpha() == 0, "滚轮调细应立即清除旧框线");
                    e.Press(Keys.V);
                    e.Wheel(-120);
                    Check(layer.Items[0].Width == initial, "切换工具后滚轮仍调整上一个图形");
                }
            }
            finally { Settings.Set("draw.rect", savedRect.Length == 0 ? null : savedRect); }
            bool completed = false;
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(action == "copy", "选中标注后 Ctrl+C 应复制截图并结束");
                completed = true;
            }))
            {
                e.Press(Keys.R);
                e.DragImage(20, 20, 30, 30);
                e.Press(Keys.V);
                e.DragImage(25, 25, 0, 0);
                e.Press(Keys.Control | Keys.C);
                Check(completed && e.IsDisposed, "Ctrl+C 完成后关闭截图");
            }
            completed = false;
            using (Editor e = new Editor((action, image) =>
            {
                using (image) Check(action == "pin", "选中标注后应能直接贴图");
                completed = true;
            }))
            {
                e.Press(Keys.R);
                e.DragImage(20, 20, 30, 30);
                e.Press(Keys.V);
                e.DragImage(25, 25, 0, 0);
                e.Press(Keys.Control | Keys.T);
                Check(completed && e.IsDisposed, "选中标注后 Ctrl+T 仍贴到桌面");
            }
            using (Editor e = new Editor((action, image) => image.Dispose()))
            {
                e.Press(Keys.R);
                e.DragImage(20, 20, 30, 30);
                e.Press(Keys.V);
                e.DragImage(25, 25, 0, 0);
                e.Press(Keys.Control | Keys.Shift | Keys.C);
                e.Press(Keys.Control | Keys.Shift | Keys.V);
                var layer = (DrawingLayer)typeof(CaptureForm).GetField("layer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(e);
                Check(layer.Items.Count == 2, "Ctrl+Shift+C/V 复制粘贴选中标注");
                e.Press(Keys.Escape);
            }
            Console.WriteLine("PASS wheel edits recent shape and finish actions work with annotations selected");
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
