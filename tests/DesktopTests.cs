using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class DesktopTests
    {
        sealed class Target : Form
        {
            protected override bool ShowWithoutActivation { get{return true;} }
        }
        sealed class Selection : CaptureForm
        {
            public bool Painted;
            internal Selection(Bitmap image,Action<string,Bitmap> output):base(image,"snip",output){}
            protected override void OnShown(EventArgs e){}
            protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);Painted=true;}
            protected override bool ShowWithoutActivation {get{return true;}}
        }

        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int type);

        // Explicit opt-in. Freeze the actual desktop, render offscreen and dispose without any output.
        internal static void MeasureResponse()
        {
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var detect=typeof(CaptureForm).GetMethod("Detect",BindingFlags.NonPublic|BindingFlags.Instance);
            var desktop=SystemInformation.VirtualScreen;
            Console.WriteLine("Displays {0}  desktop {1} x {2}",Screen.AllScreens.Length,desktop.Width,desktop.Height);
            using(var output=new Bitmap(desktop.Width,desktop.Height))
            using(var self=Process.GetCurrentProcess()){
                for(int i=0;i<11;i++){
                    var timer=Stopwatch.StartNew();
                    using(var editor=new Selection(null,(a,b)=>{b.Dispose();throw new Exception("Unexpected output");})){
                        var handle=editor.Handle;
                        detect.Invoke(editor,null);
                        editor.DrawToBitmap(output,editor.ClientRectangle);
                        timer.Stop();
                        if(!editor.Painted)throw new Exception("Missing first paint");
                        editor.Close();
                    }
                    Application.DoEvents();
                    self.Refresh();
                    Console.WriteLine("Frame {0}  {1:F2} ms  GDI {2}  USER {3}  handles {4}",i+1,timer.Elapsed.TotalMilliseconds,
                        GetGuiResources(self.Handle,0),GetGuiResources(self.Handle,1),self.HandleCount);
                }
            }
            Check(History.Files().Length==0 && Application.OpenForms.Count==0,"no history or editors after measurements");
        }

        internal static void WindowTarget()
        {
            using(var target=new Target{StartPosition=FormStartPosition.Manual,Location=new Point(-16000,-16000),FormBorderStyle=FormBorderStyle.FixedSingle,Text="SnapLite test target"})
            using(var timeout=new Timer{Interval=12000}){
                target.Shown+=delegate{Console.WriteLine(target.Handle.ToInt64());};
                timeout.Tick+=delegate{target.Close();};
                timeout.Start();
                Application.Run(target);
            }
        }
        static void Check(bool valid,string title)
        {
            if(!valid)throw new Exception(title);
            Console.WriteLine("PASS "+title);
        }

        internal static void Run()
        {
            Settings.Set("template","{prefix}_{date}_{width}x{height}");
            Settings.Set("prefix","蓝图");
            Check(Export.FileName(800,600)=="蓝图_"+DateTime.Now.ToString("yyyyMMdd")+"_800x600.png","custom file name tokens");
            using(var bitmap=new Bitmap(8,9)){
                Settings.Set("folder",Settings.Root);
                Settings.Set("frame","1");
                Settings.Set("shadow","1");
                Export.Save(bitmap,true);Export.Save(bitmap,true);
                var files=Directory.GetFiles(Settings.Root,"蓝图_*.png");
                using(var read=Images.Read(files[0]))Check(files.Length==2 && read.Size==new Size(38,39),"quick save collision and margins");
                Export.Transfer("both",bitmap);
                string file=Clipboard.GetFileDropList()[0];
                try{Check(File.Exists(file) && Clipboard.GetDataObject().GetDataPresent("PNG"),"image plus file transfer");}
                finally{File.Delete(file);}
            }
            foreach(string key in new[]{"template","prefix","folder","frame","shadow"})Settings.Set(key,null);
            using(var window=new MessageWindow())
            using(var hot=new Hotkeys(window.Handle)){
                var save=LocalKey.All.Single(x=>x.Id=="save");
                var rotate=LocalKey.All.Single(x=>x.Id=="right");
                Check(!save.Allowed(Keys.Control|Keys.C,hot) && !save.Allowed(Keys.D2,hot),"shared shortcut collision in capture and pin");
                Check(rotate.Allowed(Keys.R,hot),"disjoint local contexts");
                Settings.Set("saveKey",((int)Keys.F9).ToString());
                Check(LocalKey.Find(Keys.F9,1)==save && LocalKey.Find(Keys.F9,2)==save && LocalKey.Find(Keys.Control|Keys.S,1)==null,"local shortcut persisted");
                Settings.Set("saveKey",null);
                Check(LocalKey.All.Select(x=>x.Id).Distinct().Count()==LocalKey.All.Length,"unique local actions");
                Check(Hotkeys.Excluded("app.one.exe， test.exe","App.One") && !Hotkeys.Excluded("app.one.exe","app"),"dotted executable exclusions");
                Check(Hotkeys.Commands.Length==Hotkeys.Names.Length && Hotkeys.Commands.Contains("table") && Hotkeys.Commands.Contains("code"),"global OCR actions");
                Check(Hotkeys.Commands.All(c=>Program.Commands.Contains(c)),"registered commands have command-line entry points");
                using(var other=new MessageWindow())
                using(var contender=new Hotkeys(other.Handle)){
                    Keys test=Keys.Control|Keys.Alt|Keys.Shift|Keys.F8;
                    Check(hot.Change(0,test) && contender.Change(0,test+1) && !hot.Change(0,test+1) &&
                        hot.Active(0) && hot.Bindings[0]==test,"Windows registration conflict retains previous key");
                }
            }
            Settings.Set("caption","0");Settings.Set("tips","0");
            foreach(string id in Hotkeys.Commands)Settings.Set("key."+id,"0");
            Settings.Set("key.paste",((int)(Keys.Control|Keys.Shift|Keys.Alt|Keys.F9)).ToString());
            using(var app=new TrayApplicationContext()){
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var window=(MessageWindow)typeof(TrayApplicationContext).GetField("_messageWindow",flags).GetValue(app);
                var hot=(Hotkeys)typeof(TrayApplicationContext).GetField("keys",flags).GetValue(app);
                var tray=(NotifyIcon)typeof(TrayApplicationContext).GetField("_notifyIcon",flags).GetValue(app);
                Check(tray.Visible && tray.Icon!=null && tray.ContextMenuStrip==null && hot.Active(1),"tray ready with hotkeys before menu allocation");
                var mouseDown=typeof(NotifyIcon).GetMethod("OnMouseDown",flags);
                Action<MouseButtons> down=button=>mouseDown.Invoke(tray,new object[]{new MouseEventArgs(button,1,0,0,0)});
                down(MouseButtons.Left);
                Check(tray.ContextMenuStrip==null,"left click keeps tray menu deferred");
                down(MouseButtons.Right);
                var menu=tray.ContextMenuStrip;
                down(MouseButtons.Right);
                Check(menu!=null && menu.Items.Count>15 && tray.ContextMenuStrip==menu,"first right click prepares tray menu once");
                Check(Hotkeys.Defaults[1]==Keys.F3 && hot.Match(101)=="paste","F3 default maps to paste");
                uint pid;
                NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(),out pid);
                using(var current=Process.GetProcessById((int)pid))
                using(var other=new MessageWindow())
                using(var contender=new Hotkeys(other.Handle)){
                    Settings.Set("except.paste",current.ProcessName+".exe");
                    hot.Load();
                    Check(!hot.Active(1) && contender.Change(0,hot.Bindings[1]),"excluded app actually gets its key back");
                    contender.Pause(true);
                    hot.Pause(true);hot.Pause(false);
                    Check(!hot.Active(1),"resume respects foreground exclusions");
                    contender.Change(0,Keys.None);
                    contender.Pause(false);
                    Settings.Set("except.paste",null);
                    hot.Load();
                    Check(hot.Active(1) && !contender.Change(0,hot.Bindings[1]),"removing exclusion restores binding");
                }
                Action press=()=>{
                    IntPtr result;
                    NativeMethods.SendMessageTimeout(window.Handle,NativeMethods.WM_HOTKEY,new IntPtr(101),IntPtr.Zero,2,1500,out result);
                    Application.DoEvents();
                };
                var b=new Bitmap(120,60);
                using(var g=Graphics.FromImage(b))g.Clear(Color.Blue);
                Clipboard.SetText("clipboard untouched");
                int calls=0;
                using(var editor=new Selection(b,(id,image)=>{
                    using(image)Check(id=="pin" && image.GetPixel(50,30).ToArgb()==Color.Blue.ToArgb(),"F3 uses current selection pixels");
                    calls++;
                })){
                    editor.Location=new Point(-16000,-16000);editor.Show();Application.DoEvents();
                    press();
                    Check(calls==1 && editor.IsDisposed && Clipboard.GetText()=="clipboard untouched","F3 pins selection directly without a clipboard copy");
                }
                var imageArea=new Rectangle(53,67,110,53);
                var desktop=SystemInformation.VirtualScreen;
                var capture=new Bitmap(200,150);
                using(var g=Graphics.FromImage(capture))g.Clear(Color.SteelBlue);
                Selection frozen=null;
                var send=typeof(TrayApplicationContext).GetMethod("Output",flags);
                using(frozen=new Selection(capture,(id,image)=>send.Invoke(app,new object[]{id,image,true,frozen.CaptureOrigin}))){
                    typeof(CaptureForm).GetField("live",flags).SetValue(frozen,true);
                    typeof(CaptureForm).GetField("area",flags).SetValue(frozen,imageArea);
                    frozen.Location=new Point(-16000,-16000);frozen.Show();Application.DoEvents();
                    press();
                    using(var pin=Application.OpenForms.OfType<Pin>().Single()){
                        imageArea.Offset(desktop.Location);
                        Check(pin.RectangleToScreen(pin.Picture)==imageArea && WindowService.IsTopMost(pin.Handle),"F3 selection to real pinned window at exact original screen bounds");
                        pin.Close();
                    }
                }
                using(var bmp=new Bitmap(64,48)){
                    var data=new DataObject();data.SetImage(bmp);
                    Clipboard.SetDataObject(data,true,0,0);
                    press();
                    var pin=Application.OpenForms.OfType<Pin>().Single();
                    Check(pin.Visible && WindowService.IsTopMost(pin.Handle),"F3 with no selection creates an OS topmost clipboard pin");
                }
            }
            foreach(string id in Hotkeys.Commands)Settings.Set("key."+id,null);
            Settings.Set("caption",null);Settings.Set("tips",null);
            var manager=new WindowService();
            using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--test-window"){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true})){
                var line=child.StandardOutput.ReadLineAsync();
                Check(line.Wait(6000) && !child.HasExited,"isolated window ready");
                var h=new IntPtr(long.Parse(line.Result));
                uint pid;
                NativeMethods.GetWindowThreadProcessId(h,out pid);
                Check(pid==child.Id && manager.IsSelectableWindow(h),"external window recognized");
                try{
                    var toggle=manager.ToggleTopMost(h);
                    if(!toggle.Success){
                        Check(toggle.ErrorCode==0 && !WindowService.IsTopMost(h) && !manager.Owns(h),"unchanged OS state never reports success");
                        Console.WriteLine("SKIP window opacity and clear on desktop refusing external z-order change");
                    }else{
                        Check(toggle.Pinned && manager.Owns(h) && System.Threading.SpinWait.SpinUntil(()=>WindowService.IsTopMost(h),500),"external window pinned");
                        Check(manager.Opacity(h,70) && (NativeMethods.GetWindowLongPtr(h,-20).ToInt64()&0x80000)!=0,"external opacity");
                        Check(manager.ClearAll()==1 && System.Threading.SpinWait.SpinUntil(()=>!WindowService.IsTopMost(h),500) &&
                            (NativeMethods.GetWindowLongPtr(h,-20).ToInt64()&0x80000)==0,"restore topmost and opacity on cleanup");
                        Check(manager.ToggleTopMost(h).Pinned,"re-pin before closing target");
                    }
                }finally{NativeMethods.PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);}
                Check(child.WaitForExit(5000) && manager.PinnedCount==0 && !manager.ToggleTopMost(h).Success,"dead handles pruned");
            }
        }
    }
}
