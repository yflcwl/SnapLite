using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnapLite
{
    // Coordinates stay in image pixels. Only the final paint and hit test use screen scale.
    internal sealed class InlineText
    {
        readonly Size original;
        readonly List<OcrBox> words;
        readonly List<int> starts=new List<int>();
        readonly List<RectangleF> lines=new List<RectangleF>();
        readonly OcrBox[] originals;
        readonly int[] offsets;
        readonly string[] originalRows;
        readonly HashSet<int> redrawn=new HashSet<int>();
        readonly HashSet<int> covered=new HashSet<int>();
        readonly string source;
        int anchor,caret;
        bool touched;
        public string Text {get;private set;}
        public string Status {get;private set;}
        public string Selected {get{return Text.Substring(Math.Min(anchor,caret),Math.Abs(caret-anchor));}}

        public InlineText(OcrPage page,Size size)
        {
            original=size;
            words=new List<OcrBox>();
            source=Text=page.Format(false,words,starts);
            originals=words.ToArray();
            offsets=starts.ToArray();
            originalRows=source.Split(new[]{"\r\n"},StringSplitOptions.None);
            Status=page.Error ?? (Text.Length==0?"未找到文字，按 Esc 返回":"拖选文字   Ctrl+C 复制   Ctrl+V 粘贴   Esc 返回");
            int previous=-1;
            for(int i=0;i<words.Count;i++){
                OcrBox w=words[i];
                var rect=new RectangleF((float)w.X,(float)w.Y,(float)w.Width,(float)w.Height);
                if(previous<0 || Text.IndexOf('\n',previous,starts[i]-previous)>=0)lines.Add(rect);
                else lines[lines.Count-1]=RectangleF.Union(lines[lines.Count-1],rect);
                previous=starts[i];
            }
        }

        public static async Task<InlineText> Read(Bitmap image)
        {
            var size=image.Size;
            string language=Settings.Get("ocrLanguage","auto");
            bool paddle=Settings.Get("ocrEngine","windows")=="paddle";
            using(image){
                try{
                    var page=await Task.Run(()=>Recognition.Extract(image,language,paddle));
                    return new InlineText(page,size);
                }catch(Exception){return new InlineText(new OcrPage{Error="识别失败，请检查本机引擎或语言包"},size);}
            }
        }

        RectangleF Box(Rectangle bounds,int i)
        {
            var w=words[i];
            float sx=bounds.Width/(float)original.Width,sy=bounds.Height/(float)original.Height;
            return new RectangleF(bounds.X+(float)w.X*sx,bounds.Y+(float)w.Y*sy,
                Math.Max(1,(float)w.Width*sx),Math.Max(1,(float)w.Height*sy));
        }

        public void Select(Rectangle bounds,Point p,bool extend,bool wholeWord=false)
        {
            float nearest=float.MaxValue;
            int index=0,start=0,end=0;
            for(int i=0;i<words.Count;i++){
                var r=Box(bounds,i);
                float dy=Math.Abs(p.Y-(r.Top+r.Height/2));
                float dx=Math.Max(0,Math.Max(r.Left-p.X,p.X-r.Right));
                float distance=dy*dy*16+Math.Min(dx,r.Height*3)*Math.Min(dx,r.Height*3)+dx*.01f;
                if(distance>=nearest)continue;
                nearest=distance;
                start=starts[i];end=start+words[i].Text.Length;
                index=start+(int)Math.Round(Math.Min(1,Math.Max(0,(p.X-r.Left)/r.Width))*(end-start));
            }
            if(!extend)anchor=wholeWord?start:index;
            caret=wholeWord?end:index;
            touched=true;
        }

        public void Replace(string value)
        {
            if(lines.Count==0)return;
            int at=Math.Min(anchor,caret);
            value=value.Replace("\r\n","\n").Replace('\r','\n').Replace("\n","\r\n");
            Text=Text.Remove(at,Math.Abs(caret-anchor)).Insert(at,value);
            anchor=caret=at+value.Length;
            touched=true;
            words.Clear();starts.Clear();redrawn.Clear();covered.Clear();
            string[] rows=Text.Split(new[]{"\r\n"},StringSplitOptions.None);
            int pos=0,oldPos=0,word=0;
            for(int i=0;i<lines.Count;i++){
                if(i>=rows.Length || originalRows[i]!=rows[i] || rows.Length>lines.Count)covered.Add(i);
            }
            for(int i=0;i<rows.Length;i++){
                if(i<lines.Count){
                    int next=oldPos+originalRows[i].Length+2;
                    while(word<originals.Length && offsets[word]<next){
                        if(!covered.Contains(i)){
                            words.Add(originals[word]);starts.Add(pos+offsets[word]-oldPos);
                        }
                        word++;
                    }
                    oldPos=next;
                    if(!covered.Contains(i)){pos+=rows[i].Length+2;continue;}
                }
                var r=lines[Math.Min(i,lines.Count-1)];
                if(i>=lines.Count)r.Y+=(i-lines.Count+1)*r.Height*1.3f;
                double width=Math.Min(original.Width-r.X,Math.Max(2,rows[i].Sum(c=>c<128?.58:1)*r.Height));
                if(rows.Length>lines.Count){r.Height=Math.Min(r.Height,original.Height/(float)rows.Length);r.Y=i*r.Height;}
                starts.Add(pos);
                redrawn.Add(words.Count);
                words.Add(new OcrBox(r.X,r.Y,width,r.Height,rows[i]));
                pos+=rows[i].Length+2;
            }
        }

        public void All(){anchor=0;caret=Text.Length;touched=true;}
        public void Copy()
        {
            string result=anchor==caret?Text:Selected;
            if(result.Length==0)return;
            try{Clipboard.SetText(result);Status="已复制 "+result.Length+" 个字符   ·   Esc 返回";}
            catch(System.Runtime.InteropServices.ExternalException){Status="剪贴板正在使用，请重试";}
        }

        public bool Key(Keys key)
        {
            switch(key){
                case Keys.Control|Keys.A: All();break;
                case Keys.Control|Keys.C: Copy();break;
                case Keys.Control|Keys.V:
                    try{if(Clipboard.ContainsText())Replace(Clipboard.GetText());}
                    catch(System.Runtime.InteropServices.ExternalException){Status="剪贴板正在使用，请重试";}
                    break;
                case Keys.Control|Keys.Z:All();Replace(source);break;
                case Keys.Delete:case Keys.Back:
                    if(anchor==caret){
                        if(key==Keys.Back && caret>0)anchor-=Text[caret-1]=='\n'?2:1;
                        if(key==Keys.Delete && caret<Text.Length)anchor+=Text[caret]=='\r'?2:1;
                    }
                    if(anchor!=caret)Replace("");
                    break;
                case Keys.Left:case Keys.Right:case Keys.Shift|Keys.Left:case Keys.Shift|Keys.Right:
                    int delta=(key&Keys.KeyCode)==Keys.Left?-1:1;
                    caret=Math.Max(0,Math.Min(Text.Length,caret+delta));
                    if(caret<Text.Length && Text[caret]=='\n')caret+=delta;
                    if((key&Keys.Shift)==0)anchor=caret;
                    touched=true;break;
                case Keys.Enter:Replace("\r\n");break;
                default:return false;
            }
            return true;
        }

        public void Menu(Control owner,Point location,Action redraw,Action exit,Action retry)
        {
            var menu=Ui.Menu();
            Action<string,Action> add=(label,fn)=>menu.Items.Add(label,null,delegate{fn();redraw();});
            add("全选    Ctrl+A",All);
            add(anchor==caret?"复制全部    Ctrl+C":"复制选中    Ctrl+C",Copy);
            add("粘贴    Ctrl+V",delegate{Key(Keys.Control|Keys.V);});
            add("还原识别文字    Ctrl+Z",delegate{Key(Keys.Control|Keys.Z);});
            menu.Items.Add(new ToolStripSeparator());
            add("合并段落",delegate{All();Replace(Recognition.Clean(Text,true));});
            add("清理空格",delegate{All();Replace(Recognition.Clean(Text,false));});
            add("转为便签",delegate{
                if(Text.Length==0)return;
                string note=anchor==caret?Text:Selected;
                exit();Recognition.PinText(note);
            });
            add("重新识别",retry);
            add("退出文字选择    Esc",exit);
            menu.Closed+=delegate{menu.Dispose();};
            menu.Show(owner,location);
        }

        public void Draw(Graphics g,Rectangle bounds)
        {
            var state=g.Save();
            g.SetClip(bounds,System.Drawing.Drawing2D.CombineMode.Intersect);
            if(covered.Count!=0){
                using(var paper=new SolidBrush(Ui.Surface))
                    foreach(int index in covered){
                        var line=lines[index];
                        float sx=(float)bounds.Width/original.Width,sy=(float)bounds.Height/original.Height;
                        g.FillRectangle(paper,bounds.Left+line.Left*sx-1,bounds.Top+line.Top*sy-1,line.Width*sx+2,line.Height*sy+2);
                    }
            }
            int first=Math.Min(caret,anchor),last=Math.Max(caret,anchor);
            using(var marked=new SolidBrush(Color.FromArgb(105,45,142,255)))
            using(var hint=new SolidBrush(Color.FromArgb(30,64,152,255)))
            using(var pen=new Pen(Color.FromArgb(88,168,255),1.5f)){
                for(int i=0;i<words.Count;i++){
                    RectangleF r=Box(bounds,i);
                    int count=words[i].Text.Length;
                    float unit=r.Width/Math.Max(1,count);
                    if(redrawn.Contains(i) && count!=0){
                        using(var font=new Font(Ui.Text.FontFamily,Math.Max(1,r.Height*0.96f),GraphicsUnit.Pixel))
                        using(var paper=new SolidBrush(Ui.Surface))
                        using(var ink=new SolidBrush(Ui.Ink)){
                            g.FillRectangle(paper,r);
                            var measure=g.MeasureString(words[i].Text,font,int.MaxValue,StringFormat.GenericTypographic);
                            var old=g.Save();g.TranslateTransform(r.X,r.Y);
                            g.ScaleTransform(r.Width/Math.Max(1,measure.Width),r.Height/Math.Max(1,measure.Height));
                            g.DrawString(words[i].Text,font,ink,0,0,StringFormat.GenericTypographic);
                            g.Restore(old);
                        }
                    }
                    if(!touched)g.FillRectangle(hint,r);
                    int a=Math.Max(0,first-starts[i]),b=Math.Min(count,last-starts[i]);
                    if(b>a)g.FillRectangle(marked,r.Left+a*unit,r.Top-1,(b-a)*unit,r.Height+2);
                    if(touched && first==last && first>=starts[i] && first<=starts[i]+count)
                        g.DrawLine(pen,r.Left+a*unit,r.Top,r.Left+a*unit,r.Bottom);
                }
            }
            g.Restore(state);
        }
    }
}
