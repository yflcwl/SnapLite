using System;
using System.Drawing;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class Program
    {
        [DllImport("user32",CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindow(string cls,string name);
        [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        internal const int CommandMessage=0x8000+84;
        internal static readonly string[] Commands={"settings","snip","paste","ocr","hide","quit","history","scroll","join","window","full","repeat","board","open","pick","restore","toggle","delay","top","show","pass","unpin","color","extract","code","table","copy","pin","file","both","save","quick","send","print","share"};

        [STAThread]
        static void Main(string[] args)
        {
            if(args.Length==1 && args[0]=="--ocr-worker"){Recognition.Worker();return;}
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            string command=args.Length>0?args[0].ToLowerInvariant():"";
            int index=Array.IndexOf(Commands,command);
            if(index<0 && command!="" && command!="--replace")return;
            using(var mutex=new Mutex(false,@"Local\SnapLite.Desktop.1")){
                bool acquired;
                try{acquired=mutex.WaitOne(command=="--replace"?5000:0);}
                catch(AbandonedMutexException){acquired=true;}
                if(!acquired){
                    if(command=="--replace")return;
                    for(int retry=0;retry<40;retry++){
                        var target=FindWindow(null,"SnapLite.MessageWindow");
                        if(target!=IntPtr.Zero && NativeMethods.PostMessage(target,CommandMessage,new IntPtr(Math.Max(0,index)),IntPtr.Zero))return;
                        Thread.Sleep(25);
                    }
                    return;
                }
                try{
                    if(command=="quit" || command=="hide")return;
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.ThreadException+=(s,e)=>Ui.Error(e.Exception);
                    using(var context=new TrayApplicationContext()){
                        if(index>=0)context.Schedule(command,50);
                        Application.Run(context);
                    }
                }catch(Exception e){Ui.Error(e);}
                finally{mutex.ReleaseMutex();}
            }
        }
    }
}
