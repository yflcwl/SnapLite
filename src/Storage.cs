using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;

namespace SnapLite
{
    internal static class Settings
    {
        public static string Root=AppDomain.CurrentDomain.BaseDirectory;
        static string FileName {get{return Path.Combine(Root,"config.ini");}}
        static Dictionary<string,string> config;
        public static void Reload()
        {
            config=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(!File.Exists(FileName))return;
            foreach(string line in File.ReadAllLines(FileName,Encoding.UTF8)){
                int n=line.IndexOf('=');
                if(n>0)config[line.Substring(0,n).Trim()]=line.Substring(n+1);
            }
        }
        public static string Get(string key,string fallback)
        {
            if(config==null)Reload();
            string s;
            return config.TryGetValue(key,out s)?s:fallback;
        }
        public static int Number(string key,int fallback,int min,int max)
        {
            int value;
            return int.TryParse(Get(key,""),out value) && value>=min && value<=max?value:fallback;
        }
        public static bool On(string key,bool fallback=false){return Get(key,fallback?"1":"0")=="1";}
        public static void Set(string key,string value)
        {
            if(config==null)Reload();
            var updated=new Dictionary<string,string>(config,StringComparer.OrdinalIgnoreCase);
            if(key==null)updated.Clear();
            else if(value==null)updated.Remove(key);
            else updated[key]=value.Replace("\n","").Replace("\r","");
            string temp=FileName+"."+Guid.NewGuid().ToString("N");
            try{
                File.WriteAllLines(temp,updated.Select(p=>p.Key+"="+p.Value),new UTF8Encoding(false));
                if(File.Exists(FileName))File.Replace(temp,FileName,null);
                else File.Move(temp,FileName);
                config=updated;
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }

    internal static class History
    {
        public static string Folder { get{return Path.Combine(Settings.Root,"history");} }
        internal static bool IsHistoryName(string path)
        {
            Guid id;
            string stem=Path.GetFileNameWithoutExtension(path);
            return String.Equals(Path.GetExtension(path),".png",StringComparison.OrdinalIgnoreCase) &&
                stem.Length==57 && stem.StartsWith("snap-",StringComparison.OrdinalIgnoreCase) &&
                stem[24]=='-' && stem.Substring(5,19).All(c=>c>='0' && c<='9') &&
                Guid.TryParseExact(stem.Substring(25),"N",out id);
        }
        public static string[] Files()
        {
            if(!Directory.Exists(Folder))return new string[0];
            return Directory.GetFiles(Folder,"snap-*.png").Where(IsHistoryName).OrderByDescending(x=>x,StringComparer.Ordinal).ToArray();
        }
        static long last;
        public static void Store(Bitmap image,MemoryStream png=null)
        {
            if(!Settings.On("history",true))return;
            Directory.CreateDirectory(Folder);
            last=Math.Max(last+1,DateTime.UtcNow.Ticks);
            string path=Path.Combine(Folder,"snap-"+last.ToString("D19")+"-"+Guid.NewGuid().ToString("N")+".png");
            Images.Save(image,path,png,false);
            Trim();
        }
        public static void Trim()
        {
            foreach(string path in Files().Skip(Settings.Number("limit",20,1,500)))File.Delete(path);
        }
        public static void Delete(string path){if(Files().Contains(path))File.Delete(path);}
        public static void Clear(){foreach(string path in Files())File.Delete(path);}
        public static Bitmap Load(int index)
        {
            var files=Files();
            if(index<0 || index>=files.Length)return null;
            return Images.Read(files[index]);
        }
    }

    internal static class Images
    {
        public static Bitmap Read(string path)
        {
            using(var image=Image.FromFile(path))return new Bitmap(image);
        }
        public static void Save(Bitmap image,string path,MemoryStream png=null,bool overwrite=true)
        {
            string ext=Path.GetExtension(path).ToLowerInvariant();
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)){
                    switch(ext){
                        case ".bmp": image.Save(stream,ImageFormat.Bmp); break;
                        case ".jpg": case ".jpeg":
                            using(var args=new EncoderParameters(1)){
                                args.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,(long)Settings.Number("quality",92,1,100));
                                image.Save(stream,ImageCodecInfo.GetImageEncoders().First(x=>x.MimeType=="image/jpeg"),args);
                            }
                            break;
                        case ".ico":
                            using(var icon=new Bitmap(256,256))
                            using(var g=Graphics.FromImage(icon))
                            using(var data=new MemoryStream()){
                                float scale=256f/Math.Max(image.Width,image.Height);
                                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                                g.DrawImage(image,(256-image.Width*scale)/2,(256-image.Height*scale)/2,image.Width*scale,image.Height*scale);
                                icon.Save(data,ImageFormat.Png);
                                var writer=new BinaryWriter(stream);
                                writer.Write(new byte[]{0,0,1,0,1,0,0,0,0,0,1,0,32,0});
                                writer.Write((int)data.Length);
                                writer.Write(22);
                                data.WriteTo(stream);
                            }
                            break;
                        case ".webp": WebP.Encode(image,stream); break;
                        case ".png":
                            if(png==null)image.Save(stream,ImageFormat.Png);
                            else png.WriteTo(stream);
                            break;
                        default: throw new ArgumentException("请使用 PNG、JPG、BMP、WebP 或 ICO 图片扩展名。");
                    }
                }
                if(overwrite && File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }

        public static Bitmap Join(IList<Bitmap> images,bool horizontal,int gap,Color color,int alignment,bool fit)
        {
            int cross=images.Max(b=>horizontal?b.Height:b.Width);
            var sizes=images.Select(b=>{
                float k=fit?(float)cross/(horizontal?b.Height:b.Width):1;
                return new Size(Math.Max(1,(int)Math.Round(b.Width*k)),Math.Max(1,(int)Math.Round(b.Height*k)));
            }).ToArray();
            int length=checked(sizes.Sum(s=>horizontal?s.Width:s.Height)+gap*(images.Count-1));
            if((long)length*cross>64000000)throw new InvalidOperationException("拼接结果过大，请减少图片数量。");
            var result=new Bitmap(horizontal?length:cross,horizontal?cross:length);
            using(var g=Graphics.FromImage(result)){
                g.Clear(color);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                int pos=0;
                for(int i=0;i<images.Count;i++){
                    var s=sizes[i];
                    int delta=(cross-(horizontal?s.Height:s.Width))*alignment/2;
                    var dest=new Rectangle(horizontal?pos:delta,horizontal?delta:pos,s.Width,s.Height);
                    if(images[i].Size==s)g.DrawImageUnscaled(images[i],dest.Location); else g.DrawImage(images[i],dest);
                    pos+=(horizontal?s.Width:s.Height)+gap;
                }
            }
            return result;
        }

        public static int Overlap(Bitmap a,Bitmap b)
        {
            int header=-1,footer=0;
            return Overlap(a,b,ref header,ref footer);
        }

        // Try the full page before excluding stationary rows, which may simply be whitespace.
        public static unsafe int Overlap(Bitmap a,Bitmap b,ref int header,ref int footer)
        {
            if(a.Width!=b.Width || a.Height!=b.Height)return 0;
            int h=a.Height,w=a.Width;
            var rect=new Rectangle(0,0,w,h);
            if(Object.ReferenceEquals(a,b))return h;
            var left=a.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                var right=b.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{
                    int dx=Math.Max(1,w/80),first=h,end=0;
                    for(int y=0;y<h;y++){
                        int* l=(int*)((byte*)left.Scan0+y*left.Stride);
                        int* r=(int*)((byte*)right.Scan0+y*right.Stride);
                        for(int x=w/20;x<w-w/20;x+=dx){
                            if(l[x]==r[x])continue;
                            first=Math.Min(first,y);end=y+1;break;
                        }
                    }
                    if(end==0)return h;
                    int chosen=0,top=Math.Max(header,0),bottom=footer;
                    double best=0.075;
                    for(int pass=0;pass<2;pass++){
                        if(pass==1){
                            if(header>=0 || first==0 && end==h)break;
                            top=first;bottom=h-end;
                        }
                        int body=h-top-bottom;
                        int* origin=(int*)((byte*)right.Scan0+top*right.Stride);
                        int cols=(w-2*(w/20)+dx-1)/dx;
                        for(int shift=1;shift<=body-Math.Max(8,body/8);shift++){
                            int diff=0,signal=0;
                            int step=Math.Max(1,(body-shift)/80);
                            int total=cols*((body-shift+step-1)/step);
                            for(int y=top;y<h-bottom-shift;y+=step){
                                int* l=(int*)((byte*)left.Scan0+(y+shift)*left.Stride);
                                int* r=(int*)((byte*)right.Scan0+y*right.Stride);
                                for(int x=w/20;x<w-w/20;x+=dx){
                                    if(l[x]!=r[x])diff++;
                                    if(r[x]!=origin[x])signal++;
                                }
                                if(diff>=best*total)break;
                            }
                            if(signal<2 || diff*3>signal)continue;
                            double score=(double)diff/total;
                            if(score>=best)continue;
                            best=score;chosen=h-shift;
                            if(pass==1){header=top;footer=bottom;}
                            if(diff==0)return chosen;
                        }
                    }
                    return chosen;
                }finally{b.UnlockBits(right);}
            }finally{a.UnlockBits(left);}
        }
    }
}
