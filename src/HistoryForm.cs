using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class HistoryForm : Form
    {
        readonly ListBox list=new ListBox();
        readonly PictureBox preview=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};
        readonly Label details=new Label{TextAlign=ContentAlignment.MiddleLeft};
        readonly Action<string,Bitmap> send;
        readonly Dictionary<int,Bitmap> thumbnails=new Dictionary<int,Bitmap>();
        string[] files;
        InlineText inline;
        int generation;
        Button extract;
        Rectangle PictureArea()
        {
            var image=preview.Image;
            float k=Math.Min((float)preview.ClientSize.Width/image.Width,(float)preview.ClientSize.Height/image.Height);
            var size=new Size((int)(image.Width*k),(int)(image.Height*k));
            return new Rectangle((preview.Width-size.Width)/2,(preview.Height-size.Height)/2,size.Width,size.Height);
        }
        void StopText()
        {
            generation++;inline=null;extract.Text="提取文字";
            preview.Cursor=Cursors.Default;preview.Invalidate();
        }
        async void ReadText()
        {
            int request=++generation;
            extract.Text="返回";details.Text="正在本机识别…";
            var result=await InlineText.Read(new Bitmap(preview.Image));
            if(IsDisposed || generation!=request)return;
            inline=result;preview.Cursor=Cursors.IBeam;details.Text=result.Status;preview.Invalidate();
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            if(inline!=null || extract!=null && extract.Text=="返回"){
                if(key==Keys.Escape){ShowItem();return true;}
                if(inline!=null && inline.Key(key)){details.Text=inline.Status;preview.Invalidate();return true;}
            }
            return base.ProcessCmdKey(ref msg,key);
        }
        public HistoryForm(Action<string,Bitmap> send)
        {
            this.send=send;
            Ui.Style(this);Text="截图历史  ·  SnapLite";
            ClientSize=new Size(810,500);MinimumSize=new Size(826,410);
            var heading=new Label{Text="截图历史",Font=Ui.Title,Location=new Point(20,16),Size=new Size(160,40)};
            details.SetBounds(220,13,410,40);details.ForeColor=Ui.Muted;
            var clear=Ui.Button("清空历史");clear.SetBounds(686,16,102,34);clear.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            clear.Click+=delegate{
                if(MessageBox.Show("清空全部截图历史？已导出的图片不受影响。","SnapLite",MessageBoxButtons.OKCancel)==DialogResult.OK){
                    try{History.Clear();}catch(Exception ex){Ui.Error(ex);}
                    Reload();
                }
            };
            list.SetBounds(20,68,184,410);list.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Bottom;
            list.BorderStyle=BorderStyle.None;list.BackColor=Ui.Surface;list.ForeColor=Ui.Ink;
            list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=56;list.IntegralHeight=false;
            list.DrawItem+=(s,e)=>{
                if(e.Index<0 || e.Index>=files.Length)return;
                bool selected=(e.State&DrawItemState.Selected)!=0;
                using(var brush=new SolidBrush(selected?Ui.Tint:Ui.Surface))e.Graphics.FillRectangle(brush,e.Bounds);
                if(selected)using(var brush=new SolidBrush(Ui.Accent))e.Graphics.FillRectangle(brush,0,e.Bounds.Y+6,3,e.Bounds.Height-12);
                Bitmap thumb;
                if(!thumbnails.TryGetValue(e.Index,out thumb)){
                    if(thumbnails.Count>2*(1+list.ClientSize.Height/list.ItemHeight))ClearThumbnails();
                    try{
                        using(var image=Image.FromFile(files[e.Index])){
                            float k=44f/Math.Max(image.Width,image.Height);
                            thumb=new Bitmap(image,Math.Max(1,(int)(image.Width*k)),Math.Max(1,(int)(image.Height*k)));
                        }
                    }catch(Exception){thumb=null;}
                    thumbnails.Add(e.Index,thumb);
                }
                if(thumb!=null)e.Graphics.DrawImageUnscaled(thumb,32-thumb.Width/2,e.Bounds.Y+28-thumb.Height/2);
                TextRenderer.DrawText(e.Graphics,(string)list.Items[e.Index],Ui.Small,new Point(62,e.Bounds.Y+8),Ui.Ink);
            };
            list.SelectedIndexChanged+=delegate{ShowItem();};
            list.DoubleClick+=delegate{Send("edit");};
            preview.Paint+=(s,e)=>{if(inline!=null)inline.Draw(e.Graphics,PictureArea());};
            preview.MouseDown+=(s,e)=>{
                if(inline==null)return;
                if(e.Button==MouseButtons.Right)inline.Menu(preview,e.Location,preview.Invalidate,ShowItem,ReadText);
                else{inline.Select(PictureArea(),e.Location,false,e.Clicks==2);preview.Invalidate();}
            };
            preview.MouseMove+=(s,e)=>{
                if(inline!=null && e.Button==MouseButtons.Left){
                    inline.Select(PictureArea(),e.Location,true);preview.Invalidate();
                }
            };
            preview.SetBounds(220,68,568,357);preview.BackColor=Ui.Surface;
            preview.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom;
            Controls.AddRange(new Control[]{heading,details,clear,list,preview});
            var actions=new[]{"copy","pin","edit","save","text","join","delete"};
            var labels=new[]{"复制","贴图","编辑","另存为","提取文字","加入拼接","删除"};
            int x=220;
            for(int i=0;i<actions.Length;i++){
                string a=actions[i];var b=Ui.Button(labels[i],i==0);
                if(a=="text")extract=b;
                b.SetBounds(x,442,38+labels[i].Length*14,36);x+=b.Width+7;
                b.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
                b.Click+=delegate{Send(a);};Controls.Add(b);
            }
            KeyPreview=true;KeyDown+=(s,e)=>{
                if(e.KeyCode==Keys.Escape)Close();
                else if(e.KeyCode==Keys.Delete)Send("delete");
                else if(e.Control && e.KeyCode==Keys.C)Send("copy");
            };
            Reload();
        }

        void ClearThumbnails()
        {
            foreach(var b in thumbnails.Values)if(b!=null)b.Dispose();
            thumbnails.Clear();
        }
        void Reload()
        {
            ClearThumbnails();
            list.BeginUpdate();
            try{
                list.Items.Clear();
                files=History.Files();
                foreach(string path in files)list.Items.Add(File.GetLastWriteTime(path).ToString("yyyy-MM-dd\nHH:mm:ss"));
                if(files.Length>0)list.SelectedIndex=0;else ShowItem();
            }catch(Exception ex){ShowItem();details.Text="读取历史失败，"+ex.Message;}
            finally{list.EndUpdate();}
        }
        void ShowItem()
        {
            StopText();
            var last=preview.Image;preview.Image=null;if(last!=null)last.Dispose();
            int i=list.SelectedIndex;
            if(i<0 || i>=files.Length){details.Text="暂无截图。完成截图后可在此处回看。";return;}
            try{
                preview.Image=Images.Read(files[i]);
                details.Text=String.Format("{0} / {1}     ·     {2} × {3} px     ·     {4:yyyy-MM-dd HH:mm}",i+1,files.Length,preview.Image.Width,preview.Image.Height,File.GetLastWriteTime(files[i]));
            }catch(Exception){details.Text="图片无法读取，可删除这条记录。";}
        }
        void Send(string action)
        {
            if(list.SelectedIndex<0)return;
            if(action=="delete"){
                if(MessageBox.Show("删除这张历史截图？","SnapLite",MessageBoxButtons.OKCancel)==DialogResult.OK){
                    try{History.Delete(files[list.SelectedIndex]);}catch(Exception ex){Ui.Error(ex);}
                    Reload();
                }
                return;
            }
            if(preview.Image==null)return;
            if(action=="text"){if(extract.Text=="返回")ShowItem();else ReadText();return;}
            if(inline!=null && action=="copy"){inline.Copy();details.Text=inline.Status;return;}
            var b=new Bitmap(preview.Image);
            if(action=="edit")Close();
            send(action,b);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){
                ClearThumbnails();
                if(preview.Image!=null){preview.Image.Dispose();preview.Image=null;}
            }
            base.Dispose(disposing);
        }
    }
}
