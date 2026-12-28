using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class ScrollForm : Form
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr wParam,IntPtr lParam);

        readonly List<Bitmap> strips=new List<Bitmap>();
        readonly Action<Bitmap> done;
        readonly Timer timer=new Timer{Interval=450};
        readonly Label status=new Label{TextAlign=ContentAlignment.MiddleLeft};
        readonly PictureBox preview=new PictureBox{BackColor=Ui.Surface};
        readonly Button pause=Ui.Button("停止"),auto=Ui.Button("自动滚动"),undo=Ui.Button("撤回一段");
        readonly Rectangle area;
        Bitmap last;
        int height,unchanged,header=-1,footer;
        bool excluded;
        IntPtr target;

        public ScrollForm(Bitmap owned,Rectangle screenArea,Action<Bitmap> done)
        {
            this.done=done;area=screenArea;
            strips.Add(owned);height=owned.Height;
            last=new Bitmap(owned);
            Ui.Style(this);Text="滚动长截图  ·  SnapLite";
            ClientSize=new Size(310,400);FormBorderStyle=FormBorderStyle.FixedToolWindow;
            StartPosition=FormStartPosition.Manual;TopMost=true;
            var work=Screen.FromRectangle(area).WorkingArea;
            int x=area.Right+10+Width<=work.Right?area.Right+10:area.Left-10-Width;
            Location=new Point(Math.Max(work.Left,x),Math.Max(work.Top,Math.Min(work.Bottom-Height,area.Top)));
            preview.SetBounds(14,14,282,234);
            preview.Paint+=(s,e)=>{
                float scale=Math.Min((float)preview.Width/area.Width,(float)preview.Height/height);
                DrawParts(e.Graphics,scale,(preview.Width-(int)(scale*area.Width))/2);
            };
            status.SetBounds(14,252,282,48);
            var cancel=Ui.Button("取消");var finish=Ui.Button("完成并编辑",true);
            auto.SetBounds(14,306,96,34);pause.SetBounds(118,306,70,34);undo.SetBounds(196,306,100,34);
            cancel.SetBounds(14,350,96,34);finish.SetBounds(118,350,178,34);
            Controls.AddRange(new Control[]{preview,status,auto,pause,undo,cancel,finish});
            cancel.Click+=delegate{Close();};CancelButton=cancel;
            finish.Click+=delegate{Finish();};
            undo.Click+=delegate{Undo();};
            pause.Click+=delegate{Mode(!timer.Enabled,false,timer.Enabled?"已停止，保留当前内容":"请缓慢向下滚动选区内容");};
            auto.Click+=delegate{Mode(true,target==IntPtr.Zero,target==IntPtr.Zero?"自动滚动中":"请缓慢向下滚动选区内容");};
            timer.Tick+=delegate{Sample();};
            Shown+=delegate{
                excluded=SetWindowDisplayAffinity(Handle,0x11);
                Mode(true,false,"手动模式，请缓慢向下滚动");
            };
        }

        void Mode(bool running,bool automatic,string text)
        {
            target=automatic?WindowFromPoint(new Point(area.Left+area.Width/2,area.Top+area.Height/2)):IntPtr.Zero;
            if(automatic && (target==IntPtr.Zero || Bounds.IntersectsWith(area) && Bounds.Contains(area.Left+area.Width/2,area.Top+area.Height/2))){
                text="请将此面板移出选区中心";running=false;target=IntPtr.Zero;
            }
            timer.Enabled=running;unchanged=0;
            auto.Text=target==IntPtr.Zero?"自动滚动":"切换手动";
            pause.Text=running?"停止":"继续";
            status.Text=String.Format("{0} 段    ·    {1} × {2} px\n{3}",strips.Count,area.Width,height,text);
            undo.Enabled=strips.Count>1;
            preview.Invalidate();
        }

        void Sample()
        {
            if(!excluded && Bounds.IntersectsWith(area)){Mode(false,false,"请将此面板移出选区后继续");return;}
            try{
                int added;
                using(var frame=new Bitmap(area.Width,area.Height)){
                    using(var g=Graphics.FromImage(frame))g.CopyFromScreen(area.Location,Point.Empty,area.Size);
                    added=Append(frame);
                }
                if(added<0){Mode(false,false,"未匹配，请向上回滚少许后继续");return;}
                if(added>0){
                    unchanged=0;
                    status.Text=String.Format("{0} 段    ·    {1} × {2} px\n{3}",strips.Count,area.Width,height,
                        target==IntPtr.Zero?"手动模式，请缓慢向下滚动":"自动滚动中");
                    undo.Enabled=true;
                    preview.Invalidate();
                }
                if(target==IntPtr.Zero)return;
                if(added==0 && ++unchanged>=4){Mode(false,false,"画面未变化，已停止自动滚动");return;}
                var center=new Point(area.Left+area.Width/2,area.Top+area.Height/2);
                if(WindowFromPoint(center)!=target ||
                    !PostMessage(target,0x020A,new IntPtr(-120<<16),new IntPtr((center.Y<<16)|(center.X&65535))))
                    Mode(false,false,"无法自动滚动，可点击继续手动滚动");
            }catch(Exception ex){Mode(false,false,"已停止，保留当前内容");Ui.Error(ex);}
        }

        internal int Append(Bitmap frame)
        {
            int top=header,bottom=footer;
            int overlap=Images.Overlap(last,frame,ref top,ref bottom);
            if(overlap==0)return -1;
            int added=frame.Height-overlap;
            if(added==0)return 0;
            if((long)(height+added)*frame.Width>64000000)throw new InvalidOperationException("长图过大，请先完成当前部分。");
            var strip=frame.Clone(new Rectangle(0,overlap-bottom,frame.Width,added),frame.PixelFormat);
            header=Math.Max(0,top);footer=bottom;
            strips.Add(strip);height+=added;
            using(var g=Graphics.FromImage(last))g.DrawImageUnscaled(frame,0,0);
            return added;
        }

        internal void Undo()
        {
            if(strips.Count<2)return;
            int i=strips.Count-1;
            height-=strips[i].Height;strips[i].Dispose();strips.RemoveAt(i);
            using(var g=Graphics.FromImage(last)){
                g.SetClip(new Rectangle(0,header,last.Width,last.Height-header-footer));
                int y=last.Height-footer;
                for(int n=strips.Count-1;n>=0 && y>header;n--){
                    int rows=strips[n].Height-(n==0?footer:0);
                    y-=rows;
                    g.DrawImage(strips[n],new Rectangle(0,y,last.Width,rows),0,0,last.Width,rows,GraphicsUnit.Pixel);
                }
            }
            if(strips.Count==1){header=-1;footer=0;}
            Mode(false,false,"已撤回，可调整页面后继续");
        }

        void DrawParts(Graphics g,float scale,int x)
        {
            int y=0,w=Math.Max(1,(int)(area.Width*scale));
            for(int i=0;i<strips.Count+(footer>0?1:0);i++){
                bool tail=i==strips.Count;
                Bitmap part=tail?strips[0]:strips[i];
                int rows=tail?footer:part.Height-(i==0?footer:0);
                int top=(int)(y*scale);
                y+=rows;
                int h=(int)(y*scale)-top;
                if(h>0)g.DrawImage(part,new Rectangle(x,top,w,h),0,tail?part.Height-footer:0,part.Width,rows,GraphicsUnit.Pixel);
            }
        }

        internal void Finish()
        {
            timer.Stop();
            Bitmap image=null;
            try{
                image=new Bitmap(area.Width,height);
                using(var g=Graphics.FromImage(image))DrawParts(g,1,0);
            }catch(Exception ex){if(image!=null)image.Dispose();Mode(false,false,"可撤回一段后重试");Ui.Error(ex);return;}
            Close();
            done(image);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){
                timer.Dispose();
                if(last!=null){last.Dispose();last=null;}
                foreach(var b in strips)b.Dispose();
                strips.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
