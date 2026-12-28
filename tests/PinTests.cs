using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class PinTests
    {
        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr window, int index);

        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("贴图测试失败，" + message);
        }

        public static void Run()
        {
            Bitmap result = null;
            string operation = null;
            using (var pins = new Pins((action, image) => {
                if (result != null) result.Dispose();
                operation = action;
                result = image;
            }, message => { throw new Exception(message); }))
            {
                int fullWidth=Math.Min(8192,SystemInformation.MaxWindowTrackSize.Width);
                var offscreen=new Point(-16000,-16000);
                using(var wide=new Pin(pins,new Bitmap(fullWidth,48),origin:offscreen)){
                    wide.Show();
                    Check(wide.RectangleToScreen(wide.Picture)==new Rectangle(offscreen,new Size(fullWidth,48)),
                        "阴影不能挤占全屏贴图的原图像素");
                    wide.Zoom(.8);
                    wide.Execute("thumbnail");
                    wide.Execute("thumbnail");
                    Check(wide.Picture.Width==(int)Math.Round(fullWidth*.8),"退出缩略图后应恢复缩放比例");
                    wide.Execute("actual");
                    Check(wide.Picture.Width==fullWidth,"恢复原始尺寸时不能受系统窗口拖动上限影响");
                    wide.Close();
                }
                var origin=new Point(-1350,175);
                var chart=new Bitmap(320,120);
                using(var g=Graphics.FromImage(chart)){
                    g.Clear(Color.White);
                    for(int x=10;x<310;x+=5)g.DrawLine(Pens.Black,x,5,x,110);
                }
                using(var aligned=new Pin(pins,chart,origin:origin)){
                    Check(aligned.Left+aligned.Picture.Left==origin.X && aligned.Top+aligned.Picture.Top==origin.Y &&
                        aligned.Picture.Size==chart.Size,"贴图应保持虚拟桌面选区位置与原始尺寸");
                    foreach(double zoom in new[]{.9,1.12,1.0}){
                        aligned.Zoom(zoom);
                        var r=aligned.Picture;
                        using(var layer=new Bitmap(aligned.Width,aligned.Height))
                        using(var g=Graphics.FromImage(layer)){
                            aligned.PaintSurface(layer);
                            int contrast=0,sharp=0;
                            for(int x=10;x<r.Width-10;x++){
                                int value=layer.GetPixel(x+r.Left,50+r.Top).R;
                                if(value<120)contrast++;
                                if(value<75)sharp++;
                                if(zoom==1.0)Check(value==chart.GetPixel(x,50).R,"恢复原始比例必须逐像素一致");
                            }
                            Console.WriteLine("contrast "+zoom+" "+contrast+" sharp "+sharp);
                            Check(contrast>=40 && sharp>=40,"小幅缩放时文字细线仍应有清晰对比度");
                        }
                    }
                }
                var source = new Bitmap(60, 40);
                source.SetPixel(0, 0, Color.Red);
                source.SetPixel(5, 3, Color.FromArgb(128,255,0,0));
                var data = new DataObject();
                data.SetImage(source);
                data.SetData("PNG",new MemoryStream(new byte[]{0,1,2}));
                pins.Paste(data);
                var pin = Application.OpenForms.OfType<Pin>().SingleOrDefault();
                Check(pin != null && pin.Visible && pin.TopMost, "贴图未显示或未置顶");
                Check(pin.Width>60 && pin.Height>40,"屏幕贴图应留出阴影区域");
                using(var surface=new Bitmap(pin.Width,pin.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
                    pin.PaintSurface(surface);
                    Rectangle r=pin.Picture;
                    Check(surface.GetPixel(r.Left,r.Top).ToArgb()==Color.Red.ToArgb(),"边框不能覆盖原图边缘像素");
                    Check(surface.GetPixel(r.Left+5,r.Top+3).ToArgb()==source.GetPixel(5,3).ToArgb(),
                        "贴图显示须保留半透明像素与颜色");
                    int mid=r.Left+r.Width/2;
                    int below=surface.GetPixel(mid,r.Bottom+2).A;
                    Check(r.Size==source.Size && below>0 && below<85 && below>surface.GetPixel(mid,r.Top-3).A,"柔和阴影应向下偏移，图片尺寸保持不变");
                    Check(surface.GetPixel(mid,r.Top+10).A==0 && surface.GetPixel(0,0).A==0,"阴影不得污染透明像素");
                    var work=Screen.FromPoint(Cursor.Position).WorkingArea;
                    var snapped=pins.Snap(pin,new Point(work.Left-r.Left+2,work.Top-r.Top+2));
                    Check(snapped.X+r.Left==work.Left && snapped.Y+r.Top==work.Top,"按图片边缘吸附");
                }
                pin.Selected=true;
                using(var surface=new Bitmap(pin.Width,pin.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
                    pin.PaintSurface(surface);
                    Rectangle r=pin.Picture;
                    Check(surface.GetPixel(r.Right-1,r.Bottom-1).A==0 && surface.GetPixel(r.Right,r.Top+10).B==Ui.Accent.B,
                        "多选蓝框应在图片外侧，不覆盖右下角的透明像素");
                }
                pin.Selected=false;
                Console.WriteLine("PASS light pin shadow outside original pixels, snap excludes margins");
                pin.Execute("right");
                pin.Execute("copy");
                Check(operation == "copy" && result.Size == new Size(40, 60) &&
                    result.GetPixel(39, 0).ToArgb() == Color.Red.ToArgb(), "旋转后的导出像素错误");
                pin.Execute("invert");
                pin.Execute("table");
                Check(operation == "table" && result.GetPixel(39, 0).ToArgb() == Color.Cyan.ToArgb()
                    && result.GetPixel(0, 0).A == 0, "识别内容未应用反色或丢失透明度");
                Check(source.GetPixel(0, 0).ToArgb() == Color.Red.ToArgb(), "直接修改了原始图片");
                source.Dispose();
                pin.Pass(true);
                pin.Pass(true);
                Check((GetWindowLong(pin.Handle, -20) & 0x80020) == 0x80020, "穿透样式未启用");
                pins.HideAll();
                Check(!pin.Visible, "隐藏失败");
                pins.RestoreMouse();
                pins.Toggle();
                Check(pin.Visible && (GetWindowLong(pin.Handle, -20) & 32) == 0, "无法恢复鼠标");
                using (var menu = new ToolStripMenuItem())
                {
                    pins.FillMenu(menu);
                    Check(menu.DropDownItems.Cast<ToolStripItem>().Any(item => item.Text == "全部移到当前桌面"), "缺少批量找回其他桌面贴图的入口");
                    int count = menu.DropDownItems.Count;
                    pins.Add(new Bitmap(40, 20));
                    pins.FillMenu(menu);
                    Check(menu.DropDownItems.Count == count + 1, "托盘清单未跟随贴图变化");
                }
                pins.Toggle();
                Check(Application.OpenForms.OfType<Pin>().All(p => !p.Visible), "未隐藏全部贴图");
                pins.Toggle();
                Check(Application.OpenForms.OfType<Pin>().Count(p => p.Visible) == 2, "恢复时丢失贴图");
                const string gif = "R0lGODlhAQABAIAAAP8AAAAA/yH5BABkAAAALAAAAAABAAEAAAICRAEAIfkEAGQAAAAsAAAAAAEAAQAAAgJMAQA7";
                pins.Paste(new DataObject("image/gif",Convert.FromBase64String(gif)),offscreen);
                using(var encoded=pins.Items.Last()){
                    Check(encoded.Description.Contains("GIF") && encoded.RectangleToScreen(encoded.Picture).Location==offscreen,
                        "字节格式的动图应保留原始位置");
                    encoded.Close();
                }
                data = new DataObject("GIF", new MemoryStream(Convert.FromBase64String(gif)));
                pins.Paste(data);
                var animation = Application.OpenForms.OfType<Pin>().Last();
                animation.Execute("next");
                animation.Execute("copy");
                Check(result.GetPixel(0, 0).B == 255, "动图下一帧应为蓝色");
                animation.Execute("prev");
                animation.Execute("copy");
                Check(result.GetPixel(0, 0).R == 255, "动图上一帧应为红色");
                pins.Paste(new DataObject(DataFormats.UnicodeText, "#1A3760"));
                Application.OpenForms.OfType<Pin>().Last().Execute("copy");
                Check(result.GetPixel(8, 8).ToArgb() == Color.FromArgb(26, 55, 96).ToArgb(), "颜色卡片颜色错误");
                string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".gif");
                try
                {
                    File.WriteAllBytes(file, Convert.FromBase64String(gif));
                    pins.Paste(new DataObject(DataFormats.FileDrop, new[] { file }));
                    File.Delete(file);
                    var fromFile = Application.OpenForms.OfType<Pin>().Last();
                    fromFile.Execute("next");
                    fromFile.Execute("save");
                    Check(operation == "save" && result.GetPixel(0, 0).B == 255, "文件关闭后无法导出下一帧");
                    pins.Select(fromFile, true);
                    pins.Select(pin, true);
                    Check(pins.Targets(pin).Count() == 2, "多选未保留");
                    pins.Select(pin, false);
                    Check(pins.Targets(pin).Contains(fromFile), "开始拖动时丢失多选");
                    pins.Select(fromFile, true);
                    Check(pins.Targets(pin).Count() == 1, "取消多选失败");
                }
                finally { if (File.Exists(file)) File.Delete(file); }
                pins.Paste(new DataObject(DataFormats.Html, "<p>文字<b>便签</b></p>"));
                Check(Application.OpenForms.OfType<Pin>().Last().Description.Contains("便签"), "HTML 未转换为可编辑便签");
                pins.Paste(new DataObject(DataFormats.Html, "<p><strong style='color:#ff0000'>RED</strong> <i style='color:#0000ff'>BLUE</i></p>"));
                pins.Items.Last().Execute("copy");
                bool red = false, blue = false;
                for (int y = 0; y < result.Height; y++)
                    for (int x = 15; x < result.Width; x++)
                    {
                        var pixel = result.GetPixel(x, y);
                        red |= pixel.R - pixel.B > 160;
                        blue |= pixel.B - pixel.R > 160;
                    }
                Check(red && blue, "HTML 便签丢失局部文字颜色");
                pins.Paste(new DataObject(DataFormats.Html, "<img src='data:image/gif;base64,AAAA'><!--StartFragment-->" +
                    "<img src='data:image/gif;base64," + gif + "'><!--EndFragment-->"));
                Check(pins.Items.Last().Description.Contains("GIF"), "未使用选中片段内嵌动图");
                pins.Items.Last().Execute("next");
                pins.Items.Last().Execute("copy");
                Check(result.GetPixel(0, 0).B == 255, "HTML 内嵌动图不可逐帧查看");
                pin.Execute("gray");
                pin.Execute("copy");
                Check(result.GetPixel(39, 0).R == result.GetPixel(39, 0).B, "灰度失败");
                pin.Execute("gray");
                pin.Execute("copy");
                Check(result.GetPixel(39, 0).ToArgb() == Color.Cyan.ToArgb(), "取消灰度后未恢复原色");
                pin.Execute("horizontal");
                pin.Execute("vertical");
                pin.Execute("copy");
                Check(result.GetPixel(0, 59).ToArgb() == Color.Cyan.ToArgb(), "水平或垂直镜像失败");
                pin.Execute("thumbnail");
                pin.Execute("crop");
                Check(operation == "copy", "缩略图操作错误转发到输出");
                pin.Execute("thumbnail");
                pin.Execute("top");
                Check(!pin.TopMost, "独立取消置顶失败");
                pin.Execute("selectAll");
                Check(pins.Items.All(p => p.Selected), "未选中全部贴图");
                foreach(var target in pins.Targets(pin))target.Pass(true);
                Check(pins.Items.All(p=>!p.Selected && (GetWindowLong(p.Handle,-20)&32)!=0),"批量穿透须操作每张选中的贴图");
                pins.RestoreMouse();
            }
            if (result != null) result.Dispose();
            Check(!Application.OpenForms.OfType<Pin>().Any(), "未关闭全部贴图");
            Color color;
            Check(PinNote.TryColor("hsl(120, 100%, 50%)", out color) && color.G == 255 && color.R == 0, "HSL 识别失败");
            Check(PinNote.TryColor("hsv(240, 100%, 100%)", out color) && color.B == 255 && color.G == 0, "HSV 识别失败");
            Check(!PinNote.TryColor("rgb(256, 0, 0)", out color), "非法颜色误判");
            Check(PinNote.HtmlText("Version:1<!--StartFragment--><b>甲&amp;乙</b><br><script>隐私</script>丙<!--EndFragment-->")
                == "甲&乙\r\n丙", "HTML 引入脚本或丢失换行");
            string address;
            using (var note = PinNote.FromHtml("<!--StartFragment--><script><img src='evil'></script>" +
                "<img alt=' src=wrong' src='https://example.invalid/img?x=1&amp;y=2'><!--EndFragment-->", out address))
                Check(note == null && address == "https://example.invalid/img?x=1&y=2", "图片地址解析错误");
            string header = "Version:1\r\nStartFragment:0000000000\r\nEndFragment:0000000000\r\n<html>前文";
            int offset = System.Text.Encoding.UTF8.GetByteCount(header);
            header = header.Replace("StartFragment:0000000000", "StartFragment:" + offset.ToString("D10"))
                .Replace("EndFragment:0000000000", "EndFragment:" + (offset + 6).ToString("D10"));
            Check(PinNote.HtmlText(header + "测试后文</html>") == "测试", "未按 UTF-8 字节读取 HTML 选区");
            Console.WriteLine("PASS desktop pin lifecycle, transforms, GIF frames, selection, text and color");
        }
    }
}
