using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using ZXing;

namespace SnapLite
{
    internal static partial class Recognition
    {
        const string LeftRadicals = "亻扌氵彳忄讠纟犭钅礻衤阝饣冫";
        const string WindowsError = "Windows 识别引擎不可用。请检查系统 OCR 语言包，或在首选项切换至本地 PaddleOCR。";
        const string PaddleError = "缺少本地 PaddleOCR 组件或模型。请按说明在 models\\paddle 放置 RapidOCR 环境，或切回 Windows。";

        internal static OcrPage ReadWindows(MemoryStream image, string language)
        {
            var languages = OcrEngine.AvailableRecognizerLanguages;
            var selected = language == "auto"
                ? languages.FirstOrDefault(l => l.LanguageTag.StartsWith("zh-Hans")) ?? languages.FirstOrDefault()
                : languages.FirstOrDefault(l => l.LanguageTag.Equals(language, StringComparison.OrdinalIgnoreCase))
                  ?? languages.FirstOrDefault(l => l.LanguageTag.Split('-')[0] == language.Split('-')[0]);
            if (selected == null)
                return new OcrPage { Error = "未安装所选 OCR 语言包。请在 Windows 的语言选项中安装，或在首选项中改选自动。" };
            image.Position = 0;
            using (var original = new Bitmap(image))
            {
                int width = original.Width, height = original.Height;
                if (Math.Max(width, height) > OcrEngine.MaxImageDimension)
                    return new OcrPage { Error = "图片过大，请将选区长边缩小到 " + OcrEngine.MaxImageDimension + " 像素以内。" };
                var english = language == "auto" && selected.LanguageTag.StartsWith("zh")
                    ? languages.FirstOrDefault(l => l.LanguageTag.StartsWith("en-")) : null;
                var panels = english == null ? null : new List<Rectangle>();
                double lineHeight = EstimateLineHeight(original, panels);
                int maxSide = (int)OcrEngine.MaxImageDimension;
                double zoom = lineHeight <= 0 ? 2 : lineHeight >= 24 ? 1 : Math.Min(2, Math.Round(28 / lineHeight * 4) / 4);
                zoom = Math.Min(zoom, (double)maxSide / Math.Max(width, height));
                int scaledWidth = Math.Min(maxSide, Math.Max(1, (int)Math.Round(width * zoom)));
                int scaledHeight = Math.Min(maxSide, Math.Max(1, (int)Math.Round(height * zoom)));
                double scaleX = (double)scaledWidth / width, scaleY = (double)scaledHeight / height;
                // Leave a quiet margin so the first and last lines aren't dropped against the crop edge.
                int margin = zoom>1 ? Math.Min(20, (maxSide - Math.Max(scaledWidth, scaledHeight)) / 2) : 0;
                var engine = OcrEngine.TryCreateFromLanguage(selected);
                if (engine == null) return new OcrPage { Error = WindowsError };
                OcrResult result;
                using (var pixels = Prepare(original,scaledWidth,scaledHeight,margin))
                {
                    result = engine.RecognizeAsync(pixels).AsTask().GetAwaiter().GetResult();
                    if (english != null && !Regex.IsMatch(result.Text, @"[\u3400-\u9fff]") && Regex.IsMatch(result.Text, "[a-zA-Z]"))
                    {
                        var second = OcrEngine.TryCreateFromLanguage(english);
                        if (second != null)
                        {
                            var alternative = second.RecognizeAsync(pixels).AsTask().GetAwaiter().GetResult();
                            if (!string.IsNullOrWhiteSpace(alternative.Text)) { result = alternative; selected = english; }
                        }
                    }
                }
                var page = new OcrPage { Source = "Windows  ·  " + selected.LanguageTag };
                foreach (var line in result.Lines)
                    foreach (var word in line.Words)
                    {
                        var box = word.BoundingRect;
                        double x=Math.Max(0,(box.Left-margin)/scaleX), y=Math.Max(0,(box.Top-margin)/scaleY);
                        double right=Math.Min(width,(box.Right-margin)/scaleX), bottom=Math.Min(height,(box.Bottom-margin)/scaleY);
                        if (right>x && bottom>y && !string.IsNullOrWhiteSpace(word.Text))
                            page.Words.Add(new OcrBox(x,y,right-x,bottom-y,word.Text));
                    }
                if (selected.LanguageTag.StartsWith("zh"))
                {
                    try
                    {
                        if (scaledWidth*scaledHeight<=3000000 && page.Words.Any(w=>w.Text.Length==1 && LeftRadicals.Contains(w.Text)))
                            JoinSplitGlyphs(original,page,engine,Math.Max(1,scaledWidth*3/4),scaledHeight,margin);
                        if (english != null && panels.Count>0 && Regex.IsMatch(result.Text,"[A-Za-z]{2}"))
                            ReadInlineCode(original,panels,page,english);
                    }
                    catch (System.Runtime.InteropServices.COMException) { } // Keep the first pass if refinement fails.
                }
                return page;
            }
        }

        static SoftwareBitmap Prepare(Bitmap source,int width,int height,int margin)
        {
            if (margin==0 && width==source.Width && height==source.Height) return Decode(source);
            using (var scaled = new Bitmap(width+2*margin,height+2*margin,PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(scaled))
                using (var attributes = new ImageAttributes())
                {
                    var edge=source.GetPixel(0,0);
                    g.Clear(edge.GetBrightness()<0.4f && edge.A>128 ? Color.Black : Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(source, new Rectangle(margin,margin,width,height),
                        0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
                }
                return Decode(scaled);
            }
        }

        // A narrower pass can reunite left and right components. Require agreement on both edges.
        static void JoinSplitGlyphs(Bitmap image,OcrPage page,OcrEngine engine,int width,int height,int margin)
        {
            double sx=(double)width/image.Width, sy=(double)height/image.Height;
            using (var pixels=Prepare(image,width,height,margin))
            {
                var candidates=engine.RecognizeAsync(pixels).AsTask().GetAwaiter().GetResult().Lines
                    .SelectMany(l=>l.Words).Where(w=>Regex.IsMatch(w.Text,@"^[\u3400-\u9fff]$")).ToArray();
                for(int i=page.Words.Count-2;i>=0;i--)
                {
                    var left=page.Words[i];
                    var right=page.Words[i+1];
                    if(left.Text.Length!=1 || !LeftRadicals.Contains(left.Text) ||
                        !Regex.IsMatch(right.Text,@"^[\u3400-\u9fff]$") || Math.Abs(left.Y-right.Y)>left.Height*.35)continue;
                    double span=right.X+right.Width-left.X;
                    if(span<left.Height*.65 || span>left.Height*1.4 || left.Width>span*.52)continue;
                    var joined=candidates.FirstOrDefault(w=>{
                        var b=w.BoundingRect;
                        return Math.Abs((b.Left-margin)/sx-left.X)<span*.2 &&
                            Math.Abs((b.Right-margin)/sx-left.X-span)<span*.2 &&
                            Math.Abs((b.Top-margin)/sy-left.Y)<left.Height*.25 &&
                            Math.Abs((b.Bottom-margin)/sy-left.Y-left.Height)<left.Height*.25;
                    });
                    if(joined==null || joined.Text==left.Text || joined.Text==right.Text)continue;
                    left.Text=joined.Text;
                    left.Width=span;
                    page.Words.RemoveAt(i+1);
                }
            }
        }

        static SoftwareBitmap Decode(Bitmap bitmap)
        {
            using (var prepared = new MemoryStream())
            {
                bitmap.Save(prepared, ImageFormat.Png);
                prepared.Position = 0;
                using (var input = prepared.AsRandomAccessStream())
                {
                    var decoder = BitmapDecoder.CreateAsync(input).AsTask().GetAwaiter().GetResult();
                    return decoder.GetSoftwareBitmapAsync().AsTask().GetAwaiter().GetResult();
                }
            }
        }

        // Stack just the small highlighted ranges, keeping a single optional English pass.
        static void ReadInlineCode(Bitmap image,List<Rectangle> panels,OcrPage page,Windows.Globalization.Language english)
        {
            var engine=OcrEngine.TryCreateFromLanguage(english);
            if(engine==null)return;
            // Increase ink height more than width to help distinguish lowercase l from the digit 1.
            const double stretchX=1.1, stretchY=1.75;
            int step=panels.Max(r=>r.Height)*2+16;
            var targets=panels.Select((r,i)=>new Rectangle(16,i*step+8,(int)(r.Width*stretchX),(int)(r.Height*stretchY))).ToArray();
            using(var strip=new Bitmap(targets.Max(r=>r.Right)+16,step*panels.Count,PixelFormat.Format24bppRgb)){
                using(var g=Graphics.FromImage(strip)){
                    g.Clear(Color.White);
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    for(int i=0;i<panels.Count;i++)g.DrawImage(image,targets[i],panels[i],GraphicsUnit.Pixel);
                }
                using(var pixels=Decode(strip)){
                    var result=engine.RecognizeAsync(pixels).AsTask().GetAwaiter().GetResult();
                    foreach(var line in result.Lines){
                        if(line.Words.Count==0)continue;
                        var first=line.Words[0].BoundingRect;
                        int index=(int)(first.Y+first.Height/2)/step;
                        if(index<0 || index>=panels.Count)continue;
                        var r=panels[index];
                        var dest=targets[index];
                        if(line.Words.Any(w=>w.BoundingRect.Top<dest.Top || w.BoundingRect.Bottom>dest.Bottom ||
                            w.BoundingRect.Left<dest.Left || w.BoundingRect.Right>dest.Right))continue;
                        string text=string.Concat(line.Words.Select(w=>w.Text));
                        if(!Regex.IsMatch(text,@"^[A-Za-z0-9_$/\\.:()+\-]+$") || !Regex.IsMatch(text,@"[A-Za-z]{2}"))continue;
                        var current=page.Words.Where(w=>r.Contains((int)(w.X+w.Width/2),(int)(w.Y+w.Height/2))).ToList();
                        if(current.Any(w=>w.X<r.X-2 || w.X+w.Width>r.Right+2))continue;
                        string prior=string.Concat(current.Select(w=>w.Text));
                        if(prior==text || !Regex.IsMatch(text,@"[._$/\\()]") || text.Length<prior.Length-1)continue;
                        if(Regex.IsMatch(prior,@"[\u3400-\u9fff]{3,}"))continue;
                        if(Regex.IsMatch(prior,@"^[a-zA-Z0-9_./\\$()+\-]+$") &&
                            !(text.Length>prior.Length && text.EndsWith(prior,StringComparison.Ordinal)) &&
                            !Regex.IsMatch(prior,@"[a-zA-Z]1[a-zA-Z]|[/\\]1[a-zA-Z]|[a-z]I[a-z]") &&
                            !(prior.Contains("-") && text.Contains("_")))continue;
                        double sx=dest.Width/(double)r.Width, sy=dest.Height/(double)r.Height;
                        double x=r.X+(first.X-dest.X)/sx,y=r.Y+(first.Y-dest.Y)/sy;
                        double right=r.X+(line.Words.Last().BoundingRect.Right-dest.X)/sx;
                        foreach(var w in current)page.Words.Remove(w);
                        page.Words.Add(new OcrBox(x,y,right-x,first.Height/sy,text));
                    }
                }
            }
        }
        static unsafe double EstimateLineHeight(Bitmap image, List<Rectangle> panels)
        {
            int width = image.Width, height = image.Height;
            var data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte* pixels = (byte*)data.Scan0;

                int[] histogram = new int[256];
                for (int y = 0; y < height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < width; x++)
                    {
                        int i = row + x * 4;
                        int lum = (pixels[i + 2] * 77 + pixels[i + 1] * 150 + pixels[i] * 29) >> 8;
                        histogram[lum]++;
                    }
                }
                int background = 0;
                for (int i = 1; i < 256; i++) if (histogram[i] > histogram[background]) background = i;
                // A short, flat tinted rectangle can hold an inline identifier missed by the Chinese engine.
                for(int y=1;panels!=null && y<height-10 && panels.Count<24;y++){
                    int* row=(int*)(pixels+y*stride);
                    int* above=(int*)(pixels+(y-1)*stride);
                    for(int x=0;x<width-23 && panels.Count<24;){
                        int left=x, color=row[x++];
                        int contrast=Math.Abs(((color>>8)&255)-background);
                        if(color==above[left] || contrast<5 || contrast>50)continue;
                        while(x<width && row[x]==color)x++;
                        if(x-left<24 || x-left>720 || above[(left+x)/2]==color)continue;
                        int bottom=y+1;
                        for(;bottom<height && bottom-y<=64;bottom++){
                            int* edge=(int*)(pixels+bottom*stride);
                            if(edge[left]!=color || edge[x-1]!=color)break;
                        }
                        if(bottom-y<12 || bottom-y>64 || x-left<bottom-y)continue;
                        var rect=Rectangle.FromLTRB(left,y,x,bottom);
                        if(!panels.Any(r=>r.IntersectsWith(rect)))panels.Add(rect);
                    }
                }
                int minimum = Math.Max(2, width / 400);
                var runs = new List<int>();
                int start = -1;
                for (int y = 0; y < height; y++)
                {
                    int row = y * stride, ink = 0;
                    for (int x = 0; x < width; x++)
                    {
                        int i = row + x * 4;
                        int lum = (pixels[i + 2] * 77 + pixels[i + 1] * 150 + pixels[i] * 29) >> 8;
                        if (Math.Abs(lum - background) > 48 && ++ink >= minimum) break;
                    }
                    if (ink >= minimum)
                    {
                        if (start < 0) start = y;
                    }
                    else if (start >= 0)
                    {
                        runs.Add(y - start);
                        start = -1;
                    }
                }
                if (start >= 0) runs.Add(height - start);
                var candidates = runs.Where(r => r >= 5 && r <= 160).OrderBy(r => r).ToList();
                return candidates.Count == 0 ? 0 : candidates[candidates.Count / 2];
            }
            finally { image.UnlockBits(data); }
        }

        public static void Worker()
        {
            OcrPage page;
            try
            {
                using (var image = new MemoryStream())
                {
                    Console.OpenStandardInput().CopyTo(image);
                    // Framework may emit a UTF-8 preamble on the redirected input stream.
                    var data = image.GetBuffer();
                    int offset = data[0] == 0xef && data[1] == 0xbb && data[2] == 0xbf ? 3 : 0;
                    using (var png = new MemoryStream(data, offset, (int)image.Length - offset))
                        page = ReadWindows(png, Environment.GetEnvironmentVariable("SNAPLITE_LANGUAGE") ?? "auto");
                }
            }
            catch (Exception) { page = new OcrPage { Error = WindowsError }; }
            using (var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)))
                output.Write(new JavaScriptSerializer().Serialize(page));
        }

        // PP-OCRv4 runs from the user's local environment. Only image bytes enter stdin.
        const string PaddleCommand = @"-I -B -c ""import json,sys
def guard(event,args):
    if event in ('socket.connect','socket.getaddrinfo','socket.sendto'): raise PermissionError()
sys.addaudithook(guard)
from rapidocr_onnxruntime import RapidOCR
items,_=RapidOCR()(sys.stdin.buffer.read().removeprefix(b'\xef\xbb\xbf'))
words=[]
for box,text,score in items or []:
    x,y=zip(*box)
    if text.strip(): words.append(dict(X=float(min(x)),Y=float(min(y)),Width=float(max(x)-min(x)),Height=float(max(y)-min(y)),Text=text))
print(json.dumps(dict(Source='PaddleOCR / RapidOCR',Words=words)))""";

        internal static string PaddlePath {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"models\paddle\Scripts\python.exe");}}
        internal static OcrPage Extract(Bitmap image, string language, bool paddle)
        {
            var executable = paddle ? PaddlePath : Application.ExecutablePath;
            if (paddle && !File.Exists(executable)) return new OcrPage { Error = PaddleError };
            var start = new ProcessStartInfo(executable, paddle ? PaddleCommand : "--ocr-worker") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, RedirectStandardError = true
            };
            start.EnvironmentVariables["SNAPLITE_LANGUAGE"] = language;
            using (var buffer = new MemoryStream())
            {
                image.Save(buffer, ImageFormat.Png);
                using (var child = Process.Start(start))
                using (var results = child.StandardOutput)
                using (var errors = child.StandardError)
                {
                    var drain = errors.BaseStream.CopyToAsync(Stream.Null, 4096);
                    var output = results.ReadToEndAsync();
                    var write = Task.Run(delegate {
                        using (var input = child.StandardInput.BaseStream) buffer.WriteTo(input);
                    });
                    if (!child.WaitForExit(60000))
                    {
                        child.Kill();
                        return new OcrPage { Error = "本地识别超时，请缩小选区重试。" };
                    }
                    if (child.ExitCode != 0 || write.IsFaulted)
                        return new OcrPage { Error = paddle ? PaddleError : WindowsError };
                    write.GetAwaiter().GetResult();
                    drain.GetAwaiter().GetResult();
                    return new JavaScriptSerializer().Deserialize<OcrPage>(output.GetAwaiter().GetResult().Trim().Split('\n').Last());
                }
            }
        }

        internal static string Scan(Bitmap image)
        {
            var reader = new BarcodeReader { AutoRotate = true };
            reader.Options.TryHarder = true;
            reader.Options.TryInverted = true;
            var result = reader.Decode(image);
            return result == null ? "" : result.Text;
        }

        internal static bool IsWebLink(string text)
        {
            Uri url;
            return Uri.TryCreate(text, UriKind.Absolute, out url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
                && !text.Any(char.IsWhiteSpace) && string.IsNullOrEmpty(url.UserInfo);
        }

        internal static string Clean(string text, bool merge)
        {
            string result = Regex.Replace(text.Trim().Replace("\r\n", "\n"), @"[ \t]*\n[ \t]*", "\n");
            result = merge ? Regex.Replace(result, @"(?<!\n)\n(?!\n)", " ") : Regex.Replace(result, @"[ \t]+", " ");
            return Regex.Replace(result, @"(?<=[\u3040-\u9fff]) +(?=[\u3040-\u9fff])", "").Replace("\n", "\r\n");
        }
    }
}
