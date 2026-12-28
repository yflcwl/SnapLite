using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class Montage : Form
    {
        readonly List<Bitmap> images=new List<Bitmap>();
        readonly ListBox list=new ListBox{BorderStyle=BorderStyle.None,IntegralHeight=false,AllowDrop=true};
        readonly PictureBox preview=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};
        readonly Button finish=Ui.Button("继续编辑",true);
        readonly ComboBox direction=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
        readonly ComboBox align=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
        readonly CheckBox fit=new CheckBox{Text="统一宽度"};
        readonly NumericUpDown gap=new NumericUpDown{Maximum=1000};
        readonly Label details=new Label{TextAlign=ContentAlignment.MiddleLeft};
        readonly Action<Bitmap> done;
        Color background=Color.White;

        public Montage(Action<Bitmap> done)
        {
            this.done=done;
            Ui.Style(this);Text="图片拼接  ·  SnapLite";
            ClientSize=new Size(840,510);MinimumSize=new Size(852,432);
            var title=new Label{Text="图片拼接",Font=Ui.Title,Location=new Point(20,16),Size=new Size(170,40)};
            var open=Ui.Button("添加文件…");var paste=Ui.Button("粘贴图片");var history=Ui.Button("截图历史");
            open.SetBounds(204,16,110,34);paste.SetBounds(322,16,100,34);history.SetBounds(430,16,100,34);
            var remove=Ui.Button("移除");remove.SetBounds(744,16,76,34);remove.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            list.SetBounds(20,66,236,366);list.BackColor=Ui.Surface;list.ForeColor=Ui.Ink;
            list.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Bottom;
            list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=56;
            list.DrawItem+=(s,e)=>{
                if(e.Index<0 || e.Index>=images.Count)return;
                var image=images[e.Index];int y=e.Bounds.Top;
                using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0?Ui.Tint:Ui.Surface))e.Graphics.FillRectangle(brush,e.Bounds);
                float k=40f/Math.Max(image.Width,image.Height);
                int w=Math.Max(1,(int)(image.Width*k)),h=Math.Max(1,(int)(image.Height*k));
                e.Graphics.DrawImage(image,28-w/2,y+28-h/2,w,h);
                TextRenderer.DrawText(e.Graphics,(string)list.Items[e.Index],Ui.Text,new Rectangle(56,y+7,e.Bounds.Width-64,22),
                    Ui.Ink,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
                TextRenderer.DrawText(e.Graphics,image.Width+" × "+image.Height+" px",Ui.Small,new Point(56,y+29),Ui.Muted);
            };
            int drag=-1;Point start=Point.Empty;
            list.MouseDown+=(s,e)=>{drag=list.IndexFromPoint(e.Location);start=e.Location;};
            list.MouseMove+=(s,e)=>{
                if(e.Button!=MouseButtons.Left || drag<0 || Math.Abs(e.Y-start.Y)<SystemInformation.DragSize.Height)return;
                try{list.DoDragDrop(list,DragDropEffects.Move);}finally{drag=-1;}
            };
            list.MouseUp+=delegate{drag=-1;};
            list.DragOver+=(s,e)=>{
                if(drag>=0)e.Effect=DragDropEffects.Move;
                else if(e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Bitmap))e.Effect=DragDropEffects.Copy;
            };
            list.DragDrop+=(s,e)=>{
                if(drag>=0){
                    int index=list.IndexFromPoint(list.PointToClient(new Point(e.X,e.Y)));
                    MoveItem(drag,index<0?images.Count-1:index);
                }else if(e.Data.GetDataPresent(DataFormats.FileDrop))LoadFiles((string[])e.Data.GetData(DataFormats.FileDrop));
                else if(e.Data.GetDataPresent(DataFormats.Bitmap)){
                    var image=e.Data.GetData(DataFormats.Bitmap) as Image;
                    if(image!=null)AddImage(new Bitmap(image),"拖入的图片");
                }
            };
            preview.SetBounds(270,66,550,328);preview.BackColor=Ui.Surface;
            preview.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom;
            details.SetBounds(270,398,550,34);details.ForeColor=Ui.Muted;details.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
            var hint=new Label{Text="拖动图片调整顺序",ForeColor=Ui.Muted,Location=new Point(20,436),Size=new Size(200,24)};
            hint.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
            direction.Items.AddRange(new[]{"竖排","横排"});direction.SelectedIndex=0;
            direction.SetBounds(20,464,84,30);align.SetBounds(114,464,100,30);
            fit.SetBounds(228,461,106,32);
            var spacing=new Label{Text="间距 (px)",Location=new Point(340,466),Size=new Size(76,24)};
            gap.SetBounds(420,464,78,30);
            var color=Ui.Button("背景颜色");color.SetBounds(514,459,102,34);
            foreach(Control c in new Control[]{direction,align,fit,spacing,gap,color})c.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
            finish.SetBounds(692,459,128,34);finish.Anchor=AnchorStyles.Right|AnchorStyles.Bottom;
            Controls.AddRange(new Control[]{title,open,paste,history,remove,list,preview,details,hint,direction,align,fit,spacing,gap,color,finish});
            open.Click+=delegate{using(var d=Ui.ImageDialog(true))if(d.ShowDialog(this)==DialogResult.OK)LoadFiles(d.FileNames);};
            paste.Click+=delegate{
                try{
                    using(var image=Clipboard.GetImage()){
                        if(image!=null)AddImage(new Bitmap(image),"剪贴板图片");
                        else if(Clipboard.ContainsFileDropList()){
                            var paths=Clipboard.GetFileDropList();
                            var files=new string[paths.Count];paths.CopyTo(files,0);LoadFiles(files);
                        }else details.Text="剪贴板中没有图片";
                    }
                }catch(Exception ex){Ui.Error(ex);}
            };
            history.Click+=delegate{
                var menu=Ui.Menu();
                foreach(string path in History.Files()){
                    string file=path;
                    menu.Items.Add(File.GetLastWriteTime(file).ToString("MM-dd   HH:mm:ss"),null,delegate{LoadFiles(new[]{file});});
                }
                if(menu.Items.Count==0)menu.Items.Add("暂无历史截图").Enabled=false;
                menu.Closed+=delegate{menu.Dispose();};
                menu.Show(history,new Point(0,history.Height));
            };
            remove.Click+=delegate{
                int i=list.SelectedIndex;if(i<0)return;
                images[i].Dispose();images.RemoveAt(i);list.Items.RemoveAt(i);
                list.SelectedIndex=Math.Min(i,images.Count-1);UpdatePreview();
            };
            direction.SelectedIndexChanged+=delegate{
                int index=align.SelectedIndex;
                bool row=direction.SelectedIndex==1;
                fit.Text=row?"统一高度":"统一宽度";
                align.Items.Clear();align.Items.AddRange(row?new[]{"顶部对齐","居中","底部对齐"}:new[]{"左对齐","居中","右对齐"});
                align.SelectedIndex=index;
            };
            align.Items.AddRange(new[]{"左对齐","居中","右对齐"});align.SelectedIndex=1;
            align.SelectedIndexChanged+=delegate{if(align.SelectedIndex>=0)UpdatePreview();};
            gap.ValueChanged+=delegate{UpdatePreview();};
            fit.CheckedChanged+=delegate{align.Enabled=!fit.Checked;UpdatePreview();};
            color.Click+=delegate{
                using(var d=new ColorDialog{Color=background,FullOpen=true})
                    if(d.ShowDialog(this)==DialogResult.OK){background=d.Color;UpdatePreview();}
            };
            finish.Click+=delegate{Finish();};
            KeyPreview=true;KeyDown+=(s,e)=>{
                if(e.KeyCode==Keys.Escape)Close();
                else if(e.KeyCode==Keys.Delete && list.Focused)remove.PerformClick();
                else if(e.Control && e.KeyCode==Keys.V && !gap.Focused){paste.PerformClick();e.SuppressKeyPress=true;}
            };
            UpdatePreview();
        }

        void LoadFiles(string[] files)
        {
            foreach(string path in files){
                try{AddImage(Images.Read(path),Path.GetFileName(path),false);}
                catch(Exception ex){Ui.Error(ex);break;}
            }
            UpdatePreview();
        }
        internal void AddImage(Bitmap image,string title,bool refresh=true)
        {
            images.Add(image);list.SelectedIndex=list.Items.Add(title);
            if(refresh)UpdatePreview();
        }
        internal void MoveItem(int from,int to)
        {
            if(from==to)return;
            var image=images[from];var title=list.Items[from];
            images.RemoveAt(from);list.Items.RemoveAt(from);
            images.Insert(to,image);list.Items.Insert(to,title);list.SelectedIndex=to;
            UpdatePreview();
        }
        void UpdatePreview()
        {
            var old=preview.Image;preview.Image=null;if(old!=null)old.Dispose();
            finish.Enabled=false;
            if(images.Count==0){details.Text="添加本地文件、剪贴板图片或历史截图";return;}
            try{
                preview.Image=Images.Join(images,direction.SelectedIndex==1,(int)gap.Value,background,align.SelectedIndex,fit.Checked);
                details.Text=String.Format("{0} 张图片    ·    {1} × {2} px",images.Count,preview.Image.Width,preview.Image.Height);
                finish.Enabled=true;
            }catch(Exception ex){details.Text=ex.Message;}
        }
        internal void Finish()
        {
            var image=(Bitmap)preview.Image;
            if(image==null)return;
            preview.Image=null;
            Close();
            done(image);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){
                if(preview.Image!=null){preview.Image.Dispose();preview.Image=null;}
                foreach(var b in images)b.Dispose();
                images.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
