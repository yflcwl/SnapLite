using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
                double zoom;
                using (var probe = original.Clone(new Rectangle(0, 0, width, height), PixelFormat.Format32bppArgb))
                {
                    // Small UI text is unreliable at native resolution; Windows OCR peaks near
                    // 28 px glyph ink height, so upscale small text and leave large text alone.
                    double lineHeight = EstimateLineHeight(probe);
                    zoom = lineHeight <= 0 ? 2.0 : lineHeight >= 24 ? 1.0 : Math.Max(1.0, Math.Min(2.0, 28.0 / lineHeight));
                }
                zoom = Math.Min(zoom, (double)OcrEngine.MaxImageDimension / Math.Max(width, height));
                int maxSide = (int)OcrEngine.MaxImageDimension;
                int scaledWidth = Math.Min(maxSide, Math.Max(1, (int)Math.Round(width * zoom)));
                int scaledHeight = Math.Min(maxSide, Math.Max(1, (int)Math.Round(height * zoom)));
                double scaleX = (double)scaledWidth / width, scaleY = (double)scaledHeight / height;
                using (var prepared = new MemoryStream())
                {
                    if (scaledWidth == width && scaledHeight == height)
                        original.Save(prepared, ImageFormat.Png);
                    else
                    {
                        using (var scaled = new Bitmap(scaledWidth, scaledHeight, PixelFormat.Format24bppRgb))
                        {
                            using (var g = Graphics.FromImage(scaled))
                            {
                                g.Clear(Color.White);
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.CompositingQuality = CompositingQuality.HighQuality;
                                using (var attributes = new ImageAttributes())
                                {
                                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                                    g.DrawImage(original, new Rectangle(0, 0, scaledWidth, scaledHeight),
                                        0, 0, width, height, GraphicsUnit.Pixel, attributes);
                                }
                            }
                            scaled.Save(prepared, ImageFormat.Png);
                        }
                    }
                    prepared.Position = 0;
                    using (var input = prepared.AsRandomAccessStream())
                    {
                        var decoder = BitmapDecoder.CreateAsync(input).AsTask().GetAwaiter().GetResult();
                        using (var pixels = decoder.GetSoftwareBitmapAsync().AsTask().GetAwaiter().GetResult())
                        {
                            var engine = OcrEngine.TryCreateFromLanguage(selected);
                            if (engine == null) return new OcrPage { Error = WindowsError };
                            var result = engine.RecognizeAsync(pixels).AsTask().GetAwaiter().GetResult();
                            if (language == "auto" && selected.LanguageTag.StartsWith("zh") &&
                                !Regex.IsMatch(result.Text, @"[\u3400-\u9fff]") && Regex.IsMatch(result.Text, "[a-zA-Z]"))
                            {
                                var english = languages.FirstOrDefault(l => l.LanguageTag.StartsWith("en-"));
                                var second = english == null ? null : OcrEngine.TryCreateFromLanguage(english);
                                if (second != null)
                                {
                                    var alternative = second.RecognizeAsync(pixels).AsTask().GetAwaiter().GetResult();
                                    if (!string.IsNullOrWhiteSpace(alternative.Text)) { result = alternative; selected = english; }
                                }
                            }
                            var page = new OcrPage { Source = "Windows  ·  " + selected.LanguageTag };
                            foreach (var line in result.Lines)
                                foreach (var word in line.Words)
                                {
                                    var box = word.BoundingRect;
                                    if (!string.IsNullOrWhiteSpace(word.Text))
                                        page.Words.Add(new OcrBox(box.X / scaleX, box.Y / scaleY,
                                            box.Width / scaleX, box.Height / scaleY, word.Text));
                                }
                            return page;
                        }
                    }
                }
            }
        }

        static double EstimateLineHeight(Bitmap image)
        {
            int width = image.Width, height = image.Height;
            var data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] pixels = new byte[stride * height];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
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
