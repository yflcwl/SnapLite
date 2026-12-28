using System;
using System.Drawing;
using System.Windows.Forms;

namespace SnapLite
{
    internal partial class CaptureForm
    {
        InlineText inline;
        bool reading;
        int generation;

        async void ReadText()
        {
            if(reading || area.IsEmpty)return;
            int request=++generation;
            selected.Clear();draft=null;drag=tool="";picking=false;
            inline=null;reading=true;
            if(tip!=null)tip.SetToolTip(this,"");
            Cursor=Cursors.WaitCursor;
            Invalidate();
            try{
                var text=await InlineText.Read(layer.Render(source,area,radius));
                if(IsDisposed || request!=generation)return;
                inline=text;
                Cursor=Cursors.IBeam;
            }finally{
                if(!IsDisposed && request==generation){reading=false;Invalidate();}
            }
        }

        void StopText()
        {
            generation++;
            buttons.Clear();hover=null;
            inline=null;reading=false;Capture=false;Cursor=Cursors.Cross;
            Invalidate();
        }

        void TextBar(Graphics g,Rectangle r)
        {
            string caption=reading?"正在本机识别…   Esc 返回":inline.Status;
            Rectangle monitor=LocalArea(Screen.FromPoint(PointToScreen(r.Location)).Bounds,desktop);
            int height=38,w=Math.Min(monitor.Width-12,Math.Max(260,TextRenderer.MeasureText(caption,Ui.Small).Width+164));
            int left=Math.Max(monitor.Left+5,Math.Min(monitor.Right-w-6,r.Left));
            int top=r.Bottom+10;
            if(top+height>monitor.Bottom)top=Math.Max(monitor.Top+3,r.Top-height-9);
            if(inline!=null && inline.Text.Length>0 && top<r.Bottom && top+height>r.Top)return;
            var bar=new Rectangle(left,top,w,height);
            Panel(g,Rectangle.Inflate(bar,1,1),Ui.Line,9);
            Panel(g,bar,Ui.Surface,9);
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g,caption,Ui.Small,new Rectangle(left+10,top,w-162,height),Ui.Ink,flags);
            var back=new Rectangle(bar.Right-53,top,52,height);
            buttons["back"]=back;
            TextRenderer.DrawText(g,"返回",Ui.Text,back,Ui.Highlight,flags|TextFormatFlags.HorizontalCenter);
            if(inline==null)return;
            var copy=new Rectangle(bar.Right-148,top+4,94,height-8);
            buttons["copy"]=copy;
            Panel(g,copy,Ui.Accent,6);
            TextRenderer.DrawText(g,inline.Selected.Length==0?"复制全部":"复制选中",Ui.Text,copy,Color.White,flags|TextFormatFlags.HorizontalCenter);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if(inline!=null && !char.IsControl(e.KeyChar)){
                inline.Replace(e.KeyChar.ToString());e.Handled=true;Invalidate();return;
            }
            base.OnKeyPress(e);
        }
    }
}
