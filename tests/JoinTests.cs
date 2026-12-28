using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class JoinTests
    {
#if JOINTEST
        [STAThread] static int Main()
        {
            try {Run();return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
#endif
        static void Check(bool ok,string message)
        {
            if(!ok)throw new Exception(message);
            Console.WriteLine("PASS "+message);
        }
        public static void Run()
        {
            Bitmap result=null;
            using(var sample=new Bitmap(48,130)){
                for(int y=0;y<130;y++)for(int x=0;x<48;x++)sample.SetPixel(x,y,Color.FromArgb(y,x,110));
                Func<int,Bitmap> slice=y=>sample.Clone(new Rectangle(0,y,48,50),sample.PixelFormat);
                using(var scroll=new ScrollForm(slice(0),new Rectangle(0,0,48,50),b=>result=b))
                using(var second=slice(20))
                using(var third=slice(45))
                using(var unrelated=slice(80)){
                    Check(scroll.Append(second)==20 && scroll.Append(second)==0,"scroll trims overlap and ignores duplicate");
                    Check(scroll.Append(unrelated)<0 && scroll.Append(third)==25,"scroll preserves good segments after failure");
                    scroll.Undo();
                    scroll.Finish();
                }
                using(result){
                    Check(result.Size==new Size(48,70),"scroll undo last strip");
                    for(int y=0;y<70;y++)if(result.GetPixel(12,y)!=sample.GetPixel(12,y))throw new Exception("scroll seam at row "+y);
                }
                result=null;
                using(var scroll=new ScrollForm(slice(0),new Rectangle(0,0,48,50),b=>result=b))
                using(var second=slice(20))
                using(var third=slice(40)){
                    scroll.Append(second);
                    scroll.Undo();
                    Check(scroll.Append(third)==40,"retry after undo uses restored frame");
                }
                Check(result==null,"cancel leaves editor closed");
                Func<int,Bitmap> page=y=>{
                    var b=slice(y);
                    using(var g=Graphics.FromImage(b)){
                        g.FillRectangle(Brushes.SkyBlue,0,0,48,10);
                        g.FillRectangle(Brushes.Navy,0,42,48,8);
                    }
                    return b;
                };
                using(var scroll=new ScrollForm(page(0),new Rectangle(0,0,48,50),b=>result=b))
                using(var second=page(17))
                using(var third=page(34)){
                    Check(scroll.Append(second)==17 && scroll.Append(third)==17,"scroll ignores fixed header and footer");
                    scroll.Undo();
                    Check(scroll.Append(third)==17,"undo restores previous body between fixed bars");
                    scroll.Finish();
                }
                using(result){
                    Check(result.Height==84 && result.GetPixel(10,9).ToArgb()==Color.SkyBlue.ToArgb() &&
                        result.GetPixel(10,76).ToArgb()==Color.Navy.ToArgb(),"fixed bars appear once");
                    for(int y=10;y<76;y++)if(result.GetPixel(10,y)!=sample.GetPixel(10,y))throw new Exception("fixed seam "+y);
                }
            }
            using(var page=new Bitmap(120,140)){
                using(var g=Graphics.FromImage(page)){
                    g.Clear(Color.White);
                    for(int y=8;y<130;y+=13)g.FillRectangle(Brushes.Black,10+y/3,y,9,3);
                }
                using(var first=page.Clone(new Rectangle(0,0,120,100),page.PixelFormat))
                using(var second=page.Clone(new Rectangle(0,27,120,100),page.PixelFormat)){
                    Check(Images.Overlap(first,second)==73,"sparse page matches content instead of white margins");
                    using(var g=Graphics.FromImage(second))g.Clear(Color.White);
                    Check(Images.Overlap(first,second)==0,"blank replacement cannot confirm scroll offset");
                }
            }
            using(var montage=new Montage(b=>result=b)){
                var a=new Bitmap(4,2);
                var b2=new Bitmap(3,4);
                using(var g=Graphics.FromImage(a))g.Clear(Color.Red);
                using(var g=Graphics.FromImage(b2))g.Clear(Color.Blue);
                montage.AddImage(a,"A");
                montage.AddImage(b2,"B");
                montage.MoveItem(1,0);
                montage.Finish();
            }
            using(result)Check(result.Size==new Size(4,6) && result.GetPixel(0,0).B==255 && result.GetPixel(0,5).G==0,
                "vertical order follows drag");
            using(var montage=new Montage(b=>result=b)){
                var a=new Bitmap(4,2);
                var b2=new Bitmap(3,4);
                using(var g=Graphics.FromImage(a))g.Clear(Color.Red);
                using(var g=Graphics.FromImage(b2))g.Clear(Color.Blue);
                montage.AddImage(a,"A");
                montage.AddImage(b2,"B");
                montage.Controls.OfType<NumericUpDown>().Single().Value=2;
                montage.Controls.OfType<ComboBox>().Single(c=>c.Items.Count==2).SelectedIndex=1;
                montage.Controls.OfType<ComboBox>().Single(c=>c.Items.Count==3).SelectedIndex=2;
                var preview=(Bitmap)montage.Controls.OfType<PictureBox>().Single().Image;
                Check(preview.Size==new Size(9,4) && preview.GetPixel(0,1).G==255 && preview.GetPixel(0,2).G==0 &&
                    preview.GetPixel(4,2).G==255 && preview.GetPixel(6,2).B==255,"horizontal preview alignment and gap");
                montage.Controls.OfType<CheckBox>().Single().Checked=true;
                montage.Finish();
            }
            using(result)Check(result.Size==new Size(13,4),"fit common height before edit");
            string root=Settings.Root;
            string temp=Path.Combine(Path.GetTempPath(),"SnapLiteJoin-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try{
                Settings.Root=temp;Settings.Reload();
                OutputTests.Run();
                using(var image=new Bitmap(4,2))
                using(var montage=new Montage(b=>result=b)){
                    string file=Path.Combine(temp,"local.png");
                    using(var g=Graphics.FromImage(image))g.Clear(Color.Red);
                    Images.Save(image,file);
                    using(var g=Graphics.FromImage(image))g.Clear(Color.Blue);
                    History.Store(image);
                    using(var g=Graphics.FromImage(image))g.Clear(Color.Black);
                    var list=montage.Controls.OfType<ListBox>().Single();
                    var drop=typeof(Control).GetMethod("OnDragDrop",BindingFlags.NonPublic|BindingFlags.Instance);
                    var files=new DataObject(DataFormats.FileDrop,new[]{file,History.Files().Single()});
                    var bitmap=new DataObject(DataFormats.Bitmap,image);
                    foreach(var data in new[]{files,bitmap})
                        drop.Invoke(list,new object[]{new DragEventArgs(data,0,0,0,DragDropEffects.Copy,DragDropEffects.Copy)});
                    montage.Finish();
                }
                using(result)Check(result.Height==6 && result.GetPixel(0,0).R==255 && result.GetPixel(0,2).B==255 &&
                    result.GetPixel(0,4).B==0,"file, history and in-memory bitmap data combine");
                Settings.Reload();
                using(var image=History.Load(0))
                    Check(image.Size==new Size(4,2) && image.GetPixel(0,0).B==255,"history reloads from saved final pixels");
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                string sent=null;
                using(var history=new HistoryForm((a,b)=>{sent=a;result=b;})){
                    var list=history.Controls.OfType<ListBox>().Single();
                    using(var row=new Bitmap(164,list.ItemHeight))
                    using(var g=Graphics.FromImage(row)){
                        var args=new DrawItemEventArgs(g,list.Font,new Rectangle(Point.Empty,row.Size),0,DrawItemState.Default);
                        typeof(ListBox).GetMethod("OnDrawItem",flags).Invoke(list,new object[]{args});
                        Check(row.GetPixel(28,row.Height/2).ToArgb()==Color.Blue.ToArgb(),"history paints visible thumbnail on demand");
                    }
                    Check(history.Controls.OfType<Button>().Any(b=>b.Text=="加入拼接"),"history offers direct montage action");
                    typeof(HistoryForm).GetMethod("Send",flags).Invoke(history,new object[]{"join"});
                    using(result)Check(sent=="join" && result.GetPixel(0,0).B==255 && History.Files().Length==1,
                        "montage receives detached image without creating duplicate history");
                }
                string path=History.Files().Single();
                string exported=path+"x";
                File.Copy(path,exported);
                using(var b=new Bitmap(2,2))History.Store(b);
                History.Delete(exported);
                History.Delete(History.Files()[0]);
                Check(File.Exists(exported) && History.Files().Single()==path,"single deletion only accepts managed files");
                File.WriteAllText(path,"invalid");
                using(var history=new HistoryForm(null))
                    Check(history.Controls.OfType<PictureBox>().Single().Image==null,"corrupt entry does not crash preview");
                History.Clear();
                Check(File.Exists(exported) && History.Files().Length==0,"history ignores lookalike extension");
                File.Delete(exported);
                Directory.Delete(History.Folder);
                File.WriteAllText(History.Folder,"blocked");
                bool failed=false;
                using(var b=new Bitmap(1,1)){
                    try{History.Store(b);}catch(IOException){failed=true;}
                    Check(failed && File.ReadAllText(History.Folder)=="blocked" && b.Width==1,"blocked history reports failure and preserves caller image");
                }
            }finally{
                Settings.Root=root;Settings.Reload();Directory.Delete(temp,true);
            }
        }
    }
}
