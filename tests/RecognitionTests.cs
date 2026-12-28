using System;
using System.Drawing;
using System.IO;
using System.Linq;
using Windows.Media.Ocr;
using ZXing;

namespace SnapLite
{
    internal static class RecognitionTests
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception(what);
            Console.WriteLine("PASS " + what);
        }

        public static void Run()
        {
            var layout = new OcrPage();
            layout.Words.Add(new OcrBox(3, 2, 20, 20, "地"));
            layout.Words.Add(new OcrBox(24, 3, 20, 20, "区"));
            layout.Words.Add(new OcrBox(125, 4, 48, 20, "价格"));
            layout.Words.Add(new OcrBox(250, 2, 65, 20, "Total"));
            layout.Words.Add(new OcrBox(249, 43, 40, 20, "124"));
            layout.Words.Add(new OcrBox(4, 41, 42, 20, "华东"));
            Check(layout.Format(true) == "地区\t价格\tTotal\r\n华东\t\t124", "table aligns rows, CJK and empty cells");
            Check(!layout.Format(false).Contains("\t"), "plain text independent from TSV");
            Check(Recognition.Clean("  你 好  世 界  \r\n  Hello    world  ", false) == "你好世界\r\nHello world", "whitespace cleanup keeps newlines");
            Check(Recognition.Clean("今天\r\n晴\r\n\r\nHello\r\nWorld", true) == "今天晴\r\n\r\nHello World", "join lines, keep paragraph boundary");
            Check(!Recognition.IsWebLink("file:///C:/test") && Recognition.IsWebLink("https://example.org/path"), "web links only");
            foreach (var type in new[] { BarcodeFormat.QR_CODE, BarcodeFormat.CODE_128 })
            {
                var writer = new BarcodeWriter { Format = type, Options = new ZXing.Common.EncodingOptions { Width = 600, Height = 250 } };
                string content = type == BarcodeFormat.QR_CODE ? "https://example.org/path" : "SNAP-12789";
                using (var image = writer.Write(content))
                    Check(Recognition.Scan(image) == content, "decode " + type);
            }
            var layer=new InlineText(layout, new Size(320,80));
            var bounds=new Rectangle(45,70,640,160);
            layer.Select(bounds,new Point(51,89),false);
            layer.Select(bounds,new Point(131,90),true);
            Check(layer.Selected=="地区","scaled OCR aligns to original characters");
            layer.Select(bounds,new Point(131,165),true);
            Check(layer.Selected.EndsWith("华东") && layer.Selected.Contains("\r\n"),"cross-line selection");
            layer.Select(bounds,new Point(51,89),true);
            Check(layer.Selected=="","collapsed selection");
            layer.Select(bounds,new Point(131,90),false);
            layer.Select(bounds,new Point(51,89),true);
            layer.Replace("区域");
            Check(layer.Text.StartsWith("区域") && !layer.Text.Contains("地区") && layout.Format(false).StartsWith("地区"),"paste edits only the original selection, not source image");
            using(var image=new Bitmap(320,80))
            using(var g=Graphics.FromImage(image)){
                g.Clear(Color.Navy);
                layer.Draw(g,new Rectangle(0,0,320,80));
                Check(image.GetPixel(151,50).ToArgb()==Color.Navy.ToArgb(),"editing one row leaves other pixels intact");
            }
            layer.Select(bounds,new Point(565,172),false,true);
            Check(layer.Selected=="124","untouched words keep their coordinates after paste");
            layer.Key(System.Windows.Forms.Keys.Control|System.Windows.Forms.Keys.Z);
            layer.Select(bounds,new Point(330,90),false,true);
            Check(layer.Selected=="价格","undo restores original word positions");
            using (var panel = new RecognitionPanel("   abc   ", "二维码"))
            {
                panel.PerformLayout();
                Check(panel.Controls.Cast<System.Windows.Forms.Control>().All(c => panel.ClientRectangle.Contains(c.Bounds)), "panel actions fit");
                panel.Editor.Text = "可编辑文本";
                Check(!panel.Editor.ReadOnly && panel.Editor.Text == "可编辑文本" && !panel.TopMost, "editable result panel");
            }
            using (var img = new Bitmap(700, 190))
            using (var g = Graphics.FromImage(img))
            using (var f = new Font("Microsoft YaHei UI", 28))
            {
                g.Clear(Color.White);
                Check(string.IsNullOrEmpty(Recognition.Scan(img)), "blank barcode");
                if (Environment.GetEnvironmentVariable("SNAPLITE_LANGUAGE") != null) throw new Exception("Missing OCR worker dispatch");
                if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"models\paddle\Scripts\python.exe")))
                    Check(!string.IsNullOrEmpty(Recognition.Extract(img, "auto", true).Error), "absent optional local engine");
                var blank = Recognition.Extract(img, "auto", false);
                Check(string.IsNullOrEmpty(blank.Error) && string.IsNullOrEmpty(blank.Format(false)), "blank result");
                Check(!string.IsNullOrEmpty(Recognition.Extract(img, "xx-ZZ", false).Error), "unavailable language");
                if (!OcrEngine.AvailableRecognizerLanguages.Any(x => x.LanguageTag.StartsWith("zh-Hans")))
                {
                    Console.WriteLine("SKIP mixed OCR requires Simplified Chinese Windows OCR");
                    return;
                }
                g.DrawString("你好世界", f, Brushes.Black, 20, 10);
                g.DrawString("Hello World 456", f, Brushes.Black, 20, 70);
                g.DrawString("本地 OCR Test 789", f, Brushes.Black, 20, 130);
                var page = Recognition.Extract(img, "auto", false);
                string text = page.Format(false);
                Check(text.Contains("你好世界") && text.Contains("Hello World 456") && text.Contains("本地 OCR Test 789"), "Windows local mixed OCR");
                g.Clear(Color.White);
                string[,] table = { { "Name", "Price" }, { "Milk", "100" }, { "Tea", "200" } };
                for (int row = 0; row < 3; row++)
                    for (int col = 0; col < 2; col++)
                        g.DrawString(table[row, col], f, Brushes.Black, 20 + 350 * col, 10 + 60 * row);
                string cells=Recognition.Extract(img, "auto", false).Format(true);
                Check(cells == "Name\tPrice\r\nMilk\t100\r\nTea\t200", "Windows OCR real table to TSV");
                using (var small = new Bitmap(760, 120))
                using (var sg = Graphics.FromImage(small))
                using (var sf = new Font("Microsoft YaHei UI", 16, GraphicsUnit.Pixel))
                {
                    sg.Clear(Color.White);
                    sg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    sg.DrawString("负责加载核心类库 jre/lib/rt.jar 及 C++ 代码", sf, Brushes.Black, 12, 10);
                    sg.DrawString("通过 getClassLoader 获取，Java 9 已移除 rt.jar", sf, Brushes.Black, 12, 52);
                    var smallPage = Recognition.Extract(small, "auto", false);
                    string smallText = smallPage.Format(false);
                    Check(smallText.Contains("jre/lib/rt.jar") && smallText.Contains("C++") && smallText.Contains("rt.jar") &&
                        smallPage.Words.All(w => w.X >= -1 && w.Y >= -1 && w.X + w.Width <= small.Width + 1 && w.Y + w.Height <= small.Height + 1),
                        "small mixed text OCR keeps code tokens and original pixel boxes: " + smallText);
                }
                if(Environment.GetEnvironmentVariable("SNAPLITE_PREVIEW")=="1")
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sample.tsv"),cells);
            }
        }
    }
}
