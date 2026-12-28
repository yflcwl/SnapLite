using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class InlineTests
    {
        sealed class Snapshot : CaptureForm
        {
            public Snapshot(Bitmap source):base(source,"snip",(a,b)=>{b.Dispose();throw new Exception("OCR unexpectedly completed capture");}){}
            public void Press(Keys key){Message m=new Message();ProcessCmdKey(ref m,key);}
            public void ClickAt(int x,int y){OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,x,y,0));}
            public void DragTo(int x,int y){
                var args=new MouseEventArgs(MouseButtons.Left,1,x,y,0);
                OnMouseMove(args);OnMouseUp(args);
            }
            public void Type(char c){OnKeyPress(new KeyPressEventArgs(c));}
        }
        static void Save(Form f,string label,Rectangle rect)
        {
            if(Environment.GetEnvironmentVariable("SNAPLITE_PREVIEW")!="1")return;
            using(var canvas=new Bitmap(f.Width,f.Height)){
                f.DrawToBitmap(canvas,new Rectangle(Point.Empty,canvas.Size));
                using(var crop=canvas.Clone(Rectangle.Intersect(rect,new Rectangle(Point.Empty,canvas.Size)),PixelFormat.Format32bppArgb))
                    crop.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,label+".png"),ImageFormat.Png);
            }
        }
        public static void Run()
        {
            using(var window=new MessageWindow())
            using(var keys=new Hotkeys(window.Handle))
            using(var prefs=new Preferences(keys,new AutostartManager(Application.ExecutablePath))){
                prefs.StartPosition=FormStartPosition.Manual; prefs.Location=new Point(-16000,-16000);prefs.ShowInTaskbar=false; prefs.Show(); Application.DoEvents();
                Save(prefs,"preferences",new Rectangle(Point.Empty,prefs.Size));
                prefs.SelectPage(6);
                Save(prefs,"shortcuts",new Rectangle(Point.Empty,prefs.Size));
                Settings.Set("theme","dark");Ui.Refresh();prefs.SelectPage(0);
                Save(prefs,"dark",new Rectangle(Point.Empty,prefs.Size));
                Settings.Set("theme","light");Ui.Refresh();
            }
            var src=new Bitmap(720,254);
            using(var g=Graphics.FromImage(src))
            using(var font=new Font("Microsoft YaHei UI",23))
            using(var small=new Font("Microsoft YaHei UI",16))
            using(var blue=new SolidBrush(Ui.Accent))
            using(var ink=new SolidBrush(Ui.Ink)){
                g.Clear(Color.White);
                g.DrawString("SnapLite    /    轻截",small,blue,32,25);
                g.DrawLine(Pens.LightSteelBlue,36,77,681,77);
                g.DrawString("在截图原位置选择文字",font,ink,30,99);
                g.DrawString("Select text directly on the image.",font,ink,30,160);
                Images.Save(src,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"format.webp"));
            }
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;
            Settings.Set("history","1");
            using(var editor=new Snapshot(new Bitmap(src))){
                var initialForms=Application.OpenForms.Count;
                var field=typeof(CaptureForm).GetField("inline",flags);
                var r=(Rectangle)typeof(CaptureForm).GetField("canvas",flags).GetValue(editor);
                var clip=Rectangle.Inflate(r,48,75);
                Save(editor,"toolbar",clip);
                typeof(CaptureForm).GetMethod("RunCommand",flags).Invoke(editor,new object[]{"extract"});
                var clock=Stopwatch.StartNew();
                while(field.GetValue(editor)==null && clock.ElapsedMilliseconds<15000){
                    Application.DoEvents();Thread.Sleep(10);
                }
                var text=field.GetValue(editor) as InlineText;
                if(text==null || !text.Text.Contains("Select") || Application.OpenForms.Count!=initialForms || editor.IsDisposed)throw new Exception("Inline OCR failed or opened a separate form");
                editor.ClickAt(r.Left+30,r.Top+180);
                editor.DragTo(r.Left+204,r.Top+180);
                if(!text.Selected.StartsWith("Select"))throw new Exception("word position mismatch: "+text.Selected);
                Save(editor,"inline",clip);
                editor.Press(Keys.Control|Keys.C);
                if(Clipboard.GetText()!=text.Selected)throw new Exception("copy includes unselected text");
                Clipboard.SetText("替换");
                editor.Press(Keys.Control|Keys.V);
                if(!text.Text.Contains("替换") || text.Text.Contains("Select"))throw new Exception("paste failed");
                editor.Press(Keys.Control|Keys.Z);
                editor.Press(Keys.Control|Keys.A);editor.Type('X');
                if(text.Text!="X")throw new Exception("editing not in capture");
                editor.Press(Keys.Escape);
                if(field.GetValue(editor)!=null || editor.IsDisposed || History.Files().Length!=0)throw new Exception("Escape must only end selection");
                Console.WriteLine("PASS actual inline OCR, coordinates, no result form, typing, return and no history");
            }
            string status=null;
            int before=Application.OpenForms.Count;
            Clipboard.SetText("existing");
            Recognition.Start(new Bitmap(src),"ocr",m=>status=m);
            var elapsed=Stopwatch.StartNew();
            while(status==null && elapsed.ElapsedMilliseconds<15000){Application.DoEvents();Thread.Sleep(10);}
            if(!Clipboard.GetText().Contains("Select") || before!=Application.OpenForms.Count || History.Files().Length!=0)
                throw new Exception("quick OCR did not copy directly: "+status);
            Console.WriteLine("PASS quick OCR copies directly, no extra form or history");
            if(Environment.GetEnvironmentVariable("SNAPLITE_PREVIEW")=="1"){
                using(var sample=new Pin(null,new Bitmap(src),origin:new Point(36,20)))
                using(var chart=new Bitmap(880,880)){
                    using(var page=Graphics.FromImage(chart)){
                        page.Clear(Ui.Bg);
                        int top=4;
                        foreach(double zoom in new[]{1,.9,1.12}){
                            sample.Zoom(zoom);
                            using(var layer=new Bitmap(sample.Width,sample.Height)){
                                sample.PaintSurface(layer);
                                page.DrawImageUnscaled(layer,(chart.Width-layer.Width)/2,top);
                            }
                            top+=sample.Height+7;
                        }
                    }
                    chart.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pin-preview.png"),ImageFormat.Png);
                }
            }
            using(src)
            using(var pins=new Pins((a,b)=>{b.Dispose();throw new Exception("unexpected image export");},m=>{throw new Exception(m);})){
                using(var pin=new Pin(pins,new Bitmap(src))){
                    pin.Location=new Point(-16000,-16000);pin.Show();
                    int count=Application.OpenForms.Count;
                    pin.Execute("text");
                    var field=typeof(Pin).GetField("inline",flags);
                    var clock=Stopwatch.StartNew();
                    while(field.GetValue(pin)==null && clock.ElapsedMilliseconds<15000){Application.DoEvents();Thread.Sleep(10);}
                    var text=field.GetValue(pin) as InlineText;
                    if(text==null || Application.OpenForms.Count!=count || !text.Text.Contains("Select"))throw new Exception("pin OCR failed");
                    Console.WriteLine("PASS pin OCR stays on the same form");
                }
                History.Store(src);
                using(var history=new HistoryForm((a,b)=>{b.Dispose();throw new Exception("unexpected history export");})){
                    history.StartPosition=FormStartPosition.Manual;history.Location=new Point(-16000,-16000);history.Show();
                    int count=Application.OpenForms.Count;
                    typeof(HistoryForm).GetMethod("Send",flags).Invoke(history,new object[]{"text"});
                    var field=typeof(HistoryForm).GetField("inline",flags);
                    var clock=Stopwatch.StartNew();
                    while(field.GetValue(history)==null && clock.ElapsedMilliseconds<15000){Application.DoEvents();Thread.Sleep(10);}
                    var text=field.GetValue(history) as InlineText;
                    if(text==null || Application.OpenForms.Count!=count || !text.Text.Contains("Select") || History.Files().Length!=1)
                        throw new Exception("history OCR failed");
                    Console.WriteLine("PASS history preview inline OCR without duplication");
                }
            }
        }
    }
}
