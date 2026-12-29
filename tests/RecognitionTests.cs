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
            var mixed = new OcrPage();
            mixed.Words.AddRange(new[]{
                new OcrBox(0,0,18,18,"类"),new OcrBox(23,0,9,18,"（"),
                new OcrBox(35,0,70,18,"Bootstra"),new OcrBox(107,2,10,16,"p"),
                new OcrBox(123,0,42,18,"Class"),new OcrBox(172,0,62,18,"Loader)"),
                new OcrBox(237,0,6,18,"："),new OcrBox(250,0,18,18,"用"),
                new OcrBox(274,0,48,18,"Java"),new OcrBox(328,0,8,18,"8")
            });
            var positions=new System.Collections.Generic.List<OcrBox>();
            var starts=new System.Collections.Generic.List<int>();
            string formatted=mixed.Format(false,positions,starts);
            Check(formatted=="类（Bootstrap Class Loader)：用 Java 8" &&
                starts.Select((at,i)=>formatted.Substring(at,positions[i].Text.Length)==positions[i].Text).All(ok=>ok),
                "mixed words, punctuation and inline offsets");
            var shortMarks = new OcrPage();
            shortMarks.Words.AddRange(new[]{
                new OcrBox(0,4,16,18,"第"),new OcrBox(20,10,17,2,"一"),new OcrBox(40,4,16,18,"项"),
                new OcrBox(62,15,4,7,"，"),new OcrBox(75,4,17,18,"完"),new OcrBox(93,4,17,18,"成"),
                new OcrBox(0,37,17,18,"下"),new OcrBox(19,37,17,18,"行")
            });
            Check(shortMarks.Format(false)=="第一项，完成\r\n下行","short glyph and low comma stay in the same row");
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
                if (!File.Exists(Recognition.PaddlePath))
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
                if(OcrEngine.AvailableRecognizerLanguages.Any(l=>l.LanguageTag.StartsWith("en-")))
                using(var article=new Bitmap(790,108))
                using(var context=Graphics.FromImage(article))
                using(var body=new Font("Microsoft YaHei UI",18,GraphicsUnit.Pixel))
                using(var mono=new Font("Consolas",16,GraphicsUnit.Pixel))
                using(var background=new SolidBrush(Color.FromArgb(243,244,244))){
                    context.Clear(Color.White);
                    context.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    context.DrawString("检查路径",body,Brushes.Black,8,4);
                    context.DrawString("和函数",body,Brushes.Black,339,4);
                    context.DrawString("是否正确。",body,Brushes.Black,610,4);
                    context.DrawString("使用 Java 8 之前的版本，示例文件",body,Brushes.Black,8,39);
                    context.DrawString("位于目录",body,Brushes.Black,409,39);
                    context.DrawString("无法被程序直接引用。",body,Brushes.Black,8,82);
                    Action<int,int,int,string> code=(x,y,width,value)=>{
                        context.FillRectangle(background,x,y,width,29);
                        context.DrawString(value,mono,Brushes.DarkSlateGray,x+6,y+5);
                    };
                    code(95,2,240,"$APP_HOME/lib/modules");code(405,2,202,"getClassLoader()");
                    code(304,37,94,"rt.jar");code(496,37,198,"jre/lib/rt.jar");
                    var actual=Recognition.Extract(article,"auto",false);
                    var full=actual.Format(false);
                    Check(full.Contains("$APP_HOME/lib/modules") && full.Contains("getClassLoader()") &&
                        full.Contains("rt.jar 位于目录 jre/lib/rt.jar") && full.EndsWith("无法被程序直接引用。"),
                        "mixed Chinese and highlighted code with a tight last line");
                    Check(full.StartsWith("检查路径") && full.Contains("示例文件"),"rejoin split Chinese glyphs");
                    var inline=new InlineText(actual,article.Size);
                    inline.Select(new Rectangle(Point.Empty,article.Size),new Point(467,18),false,true);
                    Check(inline.Selected=="getClassLoader()","refined identifier remains selectable at its original position");
                    inline.Key(System.Windows.Forms.Keys.Control|System.Windows.Forms.Keys.C);
                    Check(Clipboard.GetText()=="getClassLoader()","copy refined selection without extra spaces");
                    inline.All();inline.Copy();
                    Check(Clipboard.GetText()==full && full.Split('\n').Length==3,"copy complete mixed paragraph without extra rows");
                    if(File.Exists(Recognition.PaddlePath)){
                        const string expected="检查路径 $APP_HOME/lib/modules 和函数 getClassLoader() 是否正确。\r\n"+
                            "使用 Java 8 之前的版本，示例文件 rt.jar 位于目录 jre/lib/rt.jar\r\n无法被程序直接引用。";
                        var enhanced=Recognition.Extract(article,"auto",true);
                        var textLayer=new InlineText(enhanced,article.Size);
                        textLayer.All();textLayer.Copy();
                        Check(enhanced.Error==null && Clipboard.GetText()==expected,"offline engine copies the complete mixed paragraph");
                        textLayer.Select(new Rectangle(Point.Empty,article.Size),new Point(467,18),false,true);
                        Check(textLayer.Selected=="getClassLoader()","offline engine selects the original identifier");
                        Check(Recognition.Extract(img,"auto",true).Format(true)==cells,"offline engine preserves table columns");
                        context.Clear(Color.White);
                        context.DrawString("○ Java 8 示例 Platform Class Loader",body,Brushes.Blue,8,6);
                        context.DrawString("getParent() 返回 null",body,Brushes.Black,8,40);
                        context.DrawString("/usr/lib/ext",mono,Brushes.Black,8,78);
                        context.DrawString("readIO",mono,Brushes.Black,320,78);
                        using(var rule=new SolidBrush(Color.FromArgb(170,255,0,0)))
                            context.FillRectangle(rule,183,0,6,article.Height);
                        string ruledText=Recognition.Extract(article,"auto",true).Format(false);
                        Check(ruledText.Contains("Java 8 示例 Platform Class Loader") && ruledText.Contains("getParent() 返回 null")
                            && ruledText.Contains("/usr/lib/ext") && ruledText.EndsWith("readIO"),
                            "offline engine preserves identifiers and paths under a translucent rule: "+ruledText);
                    }
                }
            }
        }
    }
}
