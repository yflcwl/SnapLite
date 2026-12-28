using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace SnapLite
{
    internal static class CoreTests
    {
        static void Check(bool ok,string what)
        {
            if(!ok) throw new Exception(what);
            Console.WriteLine("PASS "+what);
        }

        [STAThread]
        static int Main()
        {
#if !CORE
            if(Environment.GetCommandLineArgs().Length==2 && Environment.GetCommandLineArgs()[1]=="--test-window"){DesktopTests.WindowTarget();return 0;}
            if(Environment.GetCommandLineArgs().Length==2 && Environment.GetCommandLineArgs()[1]=="--ocr-worker") { Recognition.Worker();return 0; }
#endif
            string dir=Path.Combine(Path.GetTempPath(),"SnapLite-tests-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Settings.Root=dir;
#if !CORE
                if(Environment.GetCommandLineArgs().Length==2 && Environment.GetCommandLineArgs()[1]=="--measure-response"){
                    DesktopTests.MeasureResponse();
                    return 0;
                }
#endif
                Check(Settings.Get("empty","auto")=="auto","missing config defaults");
                Settings.Set("name","案例=一");
                Settings.Reload();
                Check(Settings.Get("name","")=="案例=一","UTF8 config");
                using(var window=new MessageWindow())
                using(var hot=new Hotkeys(window.Handle))
                {
                    Keys k=Keys.Control|Keys.Alt|Keys.Shift|Keys.F8;
                    Check(hot.Change(0,k) && !hot.Change(1,k),"duplicate rejected");
                    Check(hot.Change(1,(Keys)((int)k+1)) && !hot.Change(0,(Keys)((int)k+1)) && hot.Active(0),"failed rebind keeps original");
                    hot.Pause(true);
                    Check(!hot.Active(0),"pause");
                    hot.Pause(false);
                    Check(hot.Active(0),"resume");
                    foreach(string command in Hotkeys.Commands)Settings.Set("key."+command,"0");
                    Settings.Set("key.snip",((int)k+1).ToString());
                    Settings.Set("key.paste",((int)k).ToString());
                    Check(hot.Load()=="" && hot.Active(0) && hot.Active(1) && hot.Bindings[1]==k,"reload swapped shortcuts");
                    foreach(string command in Hotkeys.Commands)Settings.Set("key."+command,null);
                }
                using(var b=new Bitmap(48,42))
                {
                    for(int i=0;i<=20;i++){b.SetPixel(0,0,Color.FromArgb(i,0,0)); History.Store(b);}
                    using(var first=History.Load(0))
                    using(var last=History.Load(19))
                    Check(History.Files().Length==20 && first.GetPixel(0,0).R==20 && last.GetPixel(0,0).R==1,"history evicts oldest");
                    Settings.Set("history","0");
                    History.Store(b);
                    Check(History.Files().Length==20,"history disabled");
                    string exported=Path.Combine(dir,"history","export.png");
                    b.Save(exported,System.Drawing.Imaging.ImageFormat.Png);
                    var custom=Path.Combine(dir,"history","snap-"+new string('x',19)+"-"+Guid.NewGuid().ToString("N")+".png");
                    b.Save(custom,System.Drawing.Imaging.ImageFormat.Png);
                    History.Clear();
                    Check(File.Exists(exported) && File.Exists(custom) && History.Files().Length==0,"clear excludes manual export");
                    using(var source=new Bitmap(48,80))
                    {
                        var rand=new Random(1);
                        for(int y=0;y<80;y++) for(int x=0;x<48;x++) source.SetPixel(x,y,Color.FromArgb(255,Color.FromArgb(rand.Next(16777216))));
                        using(var top=source.Clone(new Rectangle(0,0,48,50),source.PixelFormat))
                        using(var bottom=source.Clone(new Rectangle(0,20,48,50),source.PixelFormat))
                        {
                            Check(Images.Overlap(top,bottom)==30,"scroll overlap");
                            Check(Images.Overlap(top,top)==50,"no movement");
                            using(var merged=Images.Join(new[]{top,bottom},false,2,Color.Black,1,true))
                                Check(merged.Size==new Size(48,102) && merged.GetPixel(0,52)==source.GetPixel(0,20),"stitched dimensions & seam");
                        }
                    }
                    foreach(string ext in new[]{"png","bmp","jpg","ico","webp"}){
                        string file=Path.Combine(dir,"image."+ext);
                        Images.Save(b,file);
                        Check(new FileInfo(file).Length>20,ext+" encoder");
                    }
                }
#if !CORE
                foreach(var theme in new[]{"light","dark"}){
                    Settings.Set("theme",theme);
                    for(int i=0;i<Ui.Colors.Length;i++){
                        Settings.Set("accent",i.ToString());Ui.Refresh();
                        Check(Ui.Accent.B>Ui.Accent.G && Ui.Accent.G>Ui.Accent.R && Ui.Tint.B>Ui.Tint.G &&
                            new Mark("rect",Point.Empty).Color==Ui.Accent,theme+" blue theme "+i);
                    }
                }
                Settings.Set("accent","0");Settings.Set("theme","light");Ui.Refresh();
                using(var window=new MessageWindow())
                using(var keys=new Hotkeys(window.Handle))
                using(var prefs=new Preferences(keys,new AutostartManager(Application.ExecutablePath))){
                    for(int page=0;page<11;page++)prefs.SelectPage(page);
                    Check(prefs.Controls.Count>0,"all preferences sections");
                    prefs.SelectPage(9);
                    var choices=prefs.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Panel>())
                        .SelectMany(p=>p.Controls.OfType<ComboBox>()).ToArray();
                    var action=choices.FirstOrDefault(c=>c.Items.Contains("快速提取文字"));
                    Check(action!=null && action.Text=="开始截图","corner action defaults to capture");
                    action.SelectedItem="快速提取文字";
                    Check(Settings.Get("cornerAction","")=="ocr","corner can trigger quick OCR");
                    Settings.Set("cornerAction",null);
                    Settings.Set("ocrLanguage","xx-ZZ");
                    prefs.SelectPage(4);
                    Check(prefs.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Panel>())
                        .SelectMany(p=>p.Controls.OfType<ComboBox>()).Any(c=>c.Text.Contains("xx-ZZ") && c.Text.Contains("未安装")),
                        "missing OCR languages remain visible");
                    Settings.Set("ocrLanguage",null);
                }
                DesktopTests.Run();
                CaptureTests.Run();
                JoinTests.Run();
                PinTests.Run();
                RecognitionTests.Run();InlineTests.Run();
#endif
                return 0;
            }
            catch(Exception ex){ Console.Error.WriteLine(ex);return 1; }
            finally{Directory.Delete(dir,true);}
        }
    }
}
