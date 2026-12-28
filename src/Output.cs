using System;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Specialized;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class Export
    {
        public static readonly string[] Formats={"PNG","JPG","BMP","WebP","ICO"};
        public static string Folder{get{return Settings.Get("folder",Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));}}
        public static string FileName(int width,int height)
        {
            DateTime now=DateTime.Now;
            string prefix=Settings.Get("prefix","SnapLite");
            string name=Settings.Get("template","{prefix}-{date}-{time}").Replace("{date}",now.ToString("yyyyMMdd"))
                .Replace("{time}",now.ToString("HHmmss-fff")).Replace("{width}",width.ToString()).Replace("{height}",height.ToString()).Replace("{prefix}",prefix);
            string device=name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if(String.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())!=-1 || name.TrimEnd(' ','.')!=name ||
                device=="CON" || device=="PRN" || device=="AUX" || device=="NUL" ||
                device.Length==4 && (device.StartsWith("COM") || device.StartsWith("LPT")) && "123456789¹²³".Contains(device[3]))
                throw new ArgumentException("请检查首选项中的文件名前缀与命名规则。");
            return name+"."+Formats[Math.Max(0,Array.IndexOf(Formats,Settings.Get("format","PNG")))].ToLowerInvariant();
        }

        public static bool Save(Bitmap image,bool quick)
        {
            string filename=FileName(image.Width,image.Height);
            string path=Path.Combine(Folder,filename);
            if(!quick){
                using(var dialog=new SaveFileDialog{InitialDirectory=Folder,FileName=Path.GetFileNameWithoutExtension(filename),
                    Filter="PNG 图片|*.png|JPEG 图片|*.jpg|BMP 图片|*.bmp|WebP 图片|*.webp|图标|*.ico",
                    FilterIndex=Math.Max(1,Array.IndexOf(Formats,Settings.Get("format","PNG"))+1),AddExtension=true,OverwritePrompt=true}){
                    if(dialog.ShowDialog()!=DialogResult.OK)return false;
                    path=dialog.FileName;
                }
            }
            else for(int i=2;File.Exists(path);i++)
                path=Path.Combine(Folder,Path.GetFileNameWithoutExtension(filename)+" ("+i+")"+Path.GetExtension(filename));
            if(History.IsHistoryName(path) && String.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),Path.GetFullPath(History.Folder),StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("文件名与截图历史冲突，请更改名称或选择其他目录。");
            int border=Settings.On("frame")?1:0;
            int shadow=Settings.On("shadow")?14:0;
            int inset=border+shadow;
            if(inset==0)Images.Save(image,path,overwrite:!quick);
            else using(var export=new Bitmap(image.Width+inset*2,image.Height+inset*2)){
                using(var g=Graphics.FromImage(export)){
                    for(int i=shadow;i>0;i--){
                        using(var b=new SolidBrush(Color.FromArgb(4,0,0,0)))g.FillRectangle(b,inset-i,inset-i+3,image.Width+i*2,image.Height+i*2);
                    }
                    if(border>0)g.DrawRectangle(Pens.Gray,inset-1,inset-1,image.Width+1,image.Height+1);
                    g.DrawImageUnscaled(image,inset,inset);
                }
                Images.Save(export,path,overwrite:!quick);
            }
            return true;
        }

        public static bool Print(Bitmap image)
        {
            using(var doc=new PrintDocument())
            using(var dialog=new PrintDialog{Document=doc,UseEXDialog=true}){
                if(dialog.ShowDialog()!=DialogResult.OK)return false;
                doc.PrintPage+=(sender,e)=>{
                    var r=e.MarginBounds;
                    float k=Math.Min((float)r.Width/image.Width,(float)r.Height/image.Height);
                    e.Graphics.DrawImage(image,r.X,r.Y,image.Width*k,image.Height*k);
                };
                doc.Print();
                return true;
            }
        }

        internal static ProcessStartInfo SendInfo(string file)
        {
            string app=Settings.Get("app","").Trim().Trim('"');
            if(!Path.IsPathRooted(app) || Path.GetFullPath(app)!=app || !File.Exists(app) || !String.Equals(Path.GetExtension(app),".exe",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("请在「首选项 → 输出」中指定接收图片的程序 (.exe)。");
            string args=Settings.Get("args","{file}").Replace("\"{file}\"","{file}");
            if(!args.Contains("{file}"))args=(args+" {file}").TrimStart();
            return new ProcessStartInfo(app,args.Replace("{file}","\""+file+"\"")){UseShellExecute=false};
        }

        internal static DataObject ClipboardData(Bitmap image,MemoryStream png,string file)
        {
            var data=new DataObject();
            if(png!=null){
                image.Save(png,System.Drawing.Imaging.ImageFormat.Png);
                png.Position=0;data.SetData("PNG",false,png);data.SetImage(image);
            }
            if(file!=null){
                data.SetFileDropList(new StringCollection{file});
                Images.Save(image,file,png,false);
            }
            return data;
        }

        public static void Transfer(string action,Bitmap image,MemoryStream png=null)
        {
            string file=action=="copy"?null:Path.Combine(Path.GetTempPath(),"SnapLite-"+Guid.NewGuid().ToString("N")+".png");
            if(action=="send"){
                var info=SendInfo(file);
                Images.Save(image,file,overwrite:false);
                try{Process.Start(info).Dispose();}
                catch{File.Delete(file);throw;}
                return;
            }
            using(var buffer=png==null && action!="file"?new MemoryStream():null){
                var data=ClipboardData(image,png??buffer,file);
                try{Clipboard.SetDataObject(data,true,5,40);}
                catch{if(file!=null)File.Delete(file);throw;}
            }
        }
    }

    internal sealed partial class TrayApplicationContext
    {
        void Output(string action,Bitmap image,bool capture,Point? origin=null)
        {
            if(action=="ocr" || action=="table" || action=="code"){
                Recognition.Start(image,action,Notify);return;
            }
            if(action=="edit"){Edit(image,"snip",false);return;}
            if(action=="join"){
                var montage=Application.OpenForms.OfType<Montage>().FirstOrDefault() ?? new Montage(b=>Edit(b,"snip",false));
                montage.AddImage(image,"历史截图");
                if(!montage.Visible)montage.Show();
                if(montage.WindowState==FormWindowState.Minimized)montage.WindowState=FormWindowState.Normal;
                montage.Activate();return;
            }
            if(action=="scroll"){new ScrollForm(image,CaptureForm.LastArea,b=>Edit(b,"snip",true)).Show();return;}
            using(image)
            using(var png=action=="copy" || action=="both"?new MemoryStream():null){
                switch(action){
                    case "copy":case "file":case "both":case "send":
                        Export.Transfer(action,image,png);
                        if(action!="send")pins.RememberCopy(origin);
                        break;
                    case "save":case "quick":
                        if(!Export.Save(image,action=="quick"))return;
                        goto case "saved";
                    case "saved":Notify("图片已保存");break;
                    case "printed":break;
                    case "print":if(!Export.Print(image))return;break;
                    case "share":ShareWindow.Open(image);return;
                    case "pin":pins.Add(new Bitmap(image),origin);break;
                    default:throw new InvalidOperationException("未知的图片操作。");
                }
                if(!capture)return;
                try{History.Store(image,png);}
                catch(Exception ex){Ui.Error(new IOException("截图已完成，历史记录写入失败。"+ex.Message));}
                if(action!="saved" && action!="save" && action!="quick" && Settings.On("autoSave")){
                    try{Export.Save(image,true);}
                    catch(Exception ex){Ui.Error(new IOException("截图已完成，自动导出失败。"+ex.Message));}
                }
            }
        }
    }
}
