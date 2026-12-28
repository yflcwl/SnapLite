using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class OutputTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok)throw new Exception(message);
            Console.WriteLine("PASS "+message);
        }

        internal static void Run()
        {
            string folder=Path.Combine(Settings.Root,"本地 输出");
            Directory.CreateDirectory(folder);
            Settings.Set("folder",folder);
            Settings.Set("template","source");
            string original=Path.Combine(folder,"source.png");
            using(var source=new Bitmap(120,80)){
                using(var g=Graphics.FromImage(source)){
                    g.Clear(Color.Blue);
                    g.FillRectangle(Brushes.White,20,10,80,60);
                    g.FillRectangle(Brushes.Red,30,20,20,10);
                }
                Images.Save(source,original);
            }
            byte[] before=File.ReadAllBytes(original);
            var layer=new DrawingLayer();
            var cover=new Mark("cover",new Point(26,16));
            cover.Points.Add(new Point(54,34));
            layer.Items.Add(cover);
            using(var source=Images.Read(original))
            using(var final=layer.Render(source,new Rectangle(20,10,80,60),0)){
                Export.Save(final,true);
                string exported=Path.Combine(folder,"source (2).png");
                Check(File.Exists(exported) && File.ReadAllBytes(original).SequenceEqual(before),"quick save protects original file");
                string file=Path.Combine(folder,"选择 文件.png");
                using(var png=new MemoryStream()){
                    var copy=Export.ClipboardData(final,png,null);
                    Check(copy.ContainsImage() && !copy.ContainsFileDropList() && copy.GetDataPresent("PNG") && !File.Exists(file),"copy provides bitmap and PNG without file");
                }
                var drop=Export.ClipboardData(final,null,file);
                Check(!drop.ContainsImage() && drop.GetFileDropList()[0]==file && File.Exists(file),"file only delivers real PNG");
                File.Delete(file);
                using(var png=new MemoryStream()){
                    var both=Export.ClipboardData(final,png,file);
                    Check(both.ContainsImage() && both.GetFileDropList()[0]==file && png.Position==0 &&
                        File.ReadAllBytes(file).SequenceEqual(png.ToArray()),"combined file and image share PNG payload");
                    png.Position=png.Length;
                    History.Store(final,png);
                    Check(File.ReadAllBytes(History.Files().Single()).SequenceEqual(png.ToArray()),"history accepts consumed clipboard stream");
                }
                Settings.Set("app",Application.ExecutablePath);
                Settings.Set("args","--open \"{file}\" --safe");
                var info=Export.SendInfo(file);
                Check(!info.UseShellExecute && info.FileName==Application.ExecutablePath && info.Arguments=="--open \""+file+"\" --safe",
                    "external application receives quoted path once");
                Settings.Set("args","--new");
                Check(Export.SendInfo(file).Arguments=="--new \""+file+"\"","missing placeholder still passes selected file");
                Settings.Set("app",file);
                bool invalidApp=false;
                try{Export.SendInfo(file);}catch(InvalidOperationException){invalidApp=true;}
                Check(invalidApp,"non-executable rejected before sending");
                Settings.Reload();
                using(var replay=History.Load(0)){
                    Check(replay.Size==new Size(80,60) && replay.GetPixel(12,12).ToArgb()==Color.Black.ToArgb(),"history reload retains crop and opaque mask");
                    for(int y=0;y<60;y++)for(int x=0;x<80;x++){
                        var pixel=replay.GetPixel(x,y);
                        if(pixel.R!=pixel.G || pixel.G!=pixel.B)throw new Exception("original red or blue leaked");
                    }
                }
                History.Clear();
                Check(File.Exists(exported) && History.Files().Length==0,"history clear preserves cropped export");
                Settings.Set("folder",History.Folder);
                Settings.Set("template","snap-0639000000000000000-"+Guid.NewGuid().ToString("N"));
                bool reserved=false;
                try{Export.Save(final,true);}catch(ArgumentException){reserved=true;}
                Check(reserved && History.Files().Length==0,"exports cannot masquerade as managed history");
                Settings.Set("folder",folder);
                using(var share=ShareWindow.Encode(final))
                using(var clone=Windows.Storage.Streams.RandomAccessStreamReference.CreateFromStream(share).OpenReadAsync().AsTask().GetAwaiter().GetResult())
                using(var stream=clone.AsStreamForRead())
                using(var read=new Bitmap(stream))
                    Check(read.Size==final.Size && read.GetPixel(12,12).ToArgb()==Color.Black.ToArgb(),"share stream contains masked selection only");
                string unsupported=Path.Combine(folder,"existing.txt");
                File.WriteAllText(unsupported,"keep");
                bool rejected=false;
                try{Images.Save(final,unsupported);}catch(ArgumentException){rejected=true;}
                Check(rejected && File.ReadAllText(unsupported)=="keep","unsupported extension cannot replace another file");
                foreach(string invalid in new[]{"../escape","CON","nul.txt","com1","name. "}){
                    Settings.Set("template",invalid);
                    rejected=false;
                    try{Export.FileName(80,60);}catch(ArgumentException){rejected=true;}
                    Check(rejected,"invalid filename rejected "+invalid);
                }
                string icon=Path.Combine(folder,"icon.ico");
                Images.Save(final,icon);
                using(var stream=File.OpenRead(icon)){
                    stream.Position=22;
                    using(var data=new MemoryStream()){
                        stream.CopyTo(data);data.Position=0;
                        using(var read=new Bitmap(data))Check(read.Size==new Size(256,256) && read.GetPixel(0,0).A==0 &&
                            read.GetPixel(65,80).R==0,"ICO embeds masked PNG and transparent padding");
                    }
                }
                foreach(string format in new[]{"png","bmp","jpg","jpeg"}){
                    string path=Path.Combine(folder,"image."+format);
                    Images.Save(final,path);
                    using(var read=Image.FromFile(path))
                        Check(read.Size==final.Size && read.RawFormat.Guid==(format=="png"?ImageFormat.Png:format=="bmp"?ImageFormat.Bmp:ImageFormat.Jpeg).Guid,
                            format+" real decoder and dimensions");
                }
                string webp=Path.Combine(folder,"opaque.webp");
                Images.Save(final,webp);
                Check(new FileInfo(webp).Length<80*60*4,"opaque WebP avoids per-pixel alpha");
                string jpg=Path.Combine(folder,"quality.jpg");
                Settings.Set("quality","1");Images.Save(final,jpg);
                long low=new FileInfo(jpg).Length;
                Settings.Set("quality","100");Images.Save(final,jpg);
                Check(new FileInfo(jpg).Length>low,"JPEG quality affects encoded result");
            }
            foreach(string key in new[]{"quality","folder","template","app","args"})Settings.Set(key,null);
        }
    }
}
