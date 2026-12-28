using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class Hotkeys : IDisposable
    {
        public static readonly string[] Commands={"snip","paste","toggle","ocr","top","history","restore","scroll","window","full","repeat","board","pick","join","settings","delay","open",
            "table","code","quick","file","both","pin","copy","save","print","share","send","hide","show","pass","unpin","color","extract"};
        public static readonly string[] Names={"开始截图","贴出选区或剪贴板","显示或隐藏贴图","快速提取文字","切换窗口置顶","截图历史","解除鼠标穿透","长截图","当前窗口","全屏截图","重复上次选区","白板","点选窗口置顶","图片拼接","首选项","延时截图","打开图片",
            "框选复制表格","框选扫码","框选快速保存","框选复制为文件","框选复制图片和文件","框选贴图","框选复制图片","框选另存为","框选打印","框选分享","框选发送到应用","隐藏全部贴图","显示全部贴图","全部贴图穿透","取消全部窗口置顶","取色","框选原位提取文字"};
        public static bool Excluded(string list,string process)
        {
            foreach(string name in list.Split(',', '，',';','；')){
                string item=name.Trim().Trim('"');
                item=item.Substring(Math.Max(item.LastIndexOf('/'),item.LastIndexOf('\\'))+1);
                if(String.Equals(item,process,StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(item,process+".exe",StringComparison.OrdinalIgnoreCase))return true;
            }
            return false;
        }
        public static readonly Keys[] Defaults={Keys.F1,Keys.F3,Keys.Shift|Keys.F3,Keys.Control|Keys.F1,Keys.Control|Keys.Alt|Keys.T,Keys.Control|Keys.Alt|Keys.H};
        public readonly Keys[] Bindings=new Keys[Commands.Length];
        readonly Dictionary<int,int> ids=new Dictionary<int,int>();
        readonly IntPtr handle;
        delegate void ForegroundEvent(IntPtr hook,uint type,IntPtr window,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")]
        static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,ForegroundEvent callback,uint pid,uint thread,uint flags);
        [DllImport("user32.dll")]
        static extern bool UnhookWinEvent(IntPtr hook);
        readonly string[] rules=new string[Commands.Length];
        readonly bool[] excluded=new bool[Commands.Length];
        ForegroundEvent foreground;
        IntPtr watcher;
        public bool Paused {get;private set;}
        public Hotkeys(IntPtr handle){this.handle=handle;}
        public bool Active(int index){return ids.ContainsKey(index);}
        public bool Suppressed(int index){return excluded[index];}
        public bool RefreshExclusions()
        {
            bool needed=false;
            for(int i=0;i<rules.Length;i++){
                rules[i]=Settings.Get("except."+Commands[i],"");
                needed|=rules[i].Length!=0;
            }
            if(needed && watcher==IntPtr.Zero){
                const uint EVENT_SYSTEM_FOREGROUND=3;
                foreground=delegate{if(watcher!=IntPtr.Zero)UpdateForeground();};
                watcher=SetWinEventHook(EVENT_SYSTEM_FOREGROUND,EVENT_SYSTEM_FOREGROUND,IntPtr.Zero,foreground,0,0,0);
            }
            if(!needed && watcher!=IntPtr.Zero){
                UnhookWinEvent(watcher);
                watcher=IntPtr.Zero;
            }
            if(needed || Array.IndexOf(excluded,true)>=0)UpdateForeground();
            if(!needed)foreground=null;
            return !needed || watcher!=IntPtr.Zero;
        }

        void UpdateForeground()
        {
            if(foreground==null)return;
            uint pid;
            NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(),out pid);
            string name=null;
            if(pid!=0){
                try{using(var p=Process.GetProcessById((int)pid))name=p.ProcessName;}
                catch(ArgumentException){}
                catch(InvalidOperationException){}
                catch(System.ComponentModel.Win32Exception){}
            }
            for(int i=0;i<rules.Length;i++){
                bool block=rules[i].Length>0 && name!=null && Excluded(rules[i],name);
                if(block==excluded[i] && (block || Paused || rules[i].Length==0 || Bindings[i]==Keys.None || Active(i)))continue;
                excluded[i]=block;
                Change(i,Bindings[i]);
            }
        }
        public static string Display(Keys k){return k==Keys.None?"未设置":new KeysConverter().ConvertToInvariantString(k);}
        public string Load()
        {
            bool paused=Paused;
            Pause(true);
            Array.Clear(Bindings,0,Bindings.Length);
            bool watching=RefreshExclusions();
            Paused=paused;
            var failed=new List<string>();
            if(!watching)failed.Add("无法监听程序切换，排除的按键仅忽略，仍会被占用");
            for(int i=0;i<Commands.Length;i++)
            {
                var key=(Keys)Settings.Number("key."+Commands[i],(int)(i<Defaults.Length?Defaults[i]:0),0,524287);
                if(!Change(i,key)){Bindings[i]=key;failed.Add(Display(key)+" "+Names[i]);}
            }
            return String.Join("、",failed);
        }

        public bool Change(int i,Keys key)
        {
            if(key!=Keys.None)
            {
                for(int j=0;j<Bindings.Length;j++) if(j!=i && Bindings[j]==key)return false;
                if(Active(i) && (!excluded[i] || watcher==IntPtr.Zero) && key==Bindings[i])return true;
            }
            int previous;
            bool has=ids.TryGetValue(i,out previous);
            if(key!=Keys.None && !Paused && (!excluded[i] || watcher==IntPtr.Zero))
            {
                int candidate=previous==i+100?i+200:i+100;
                uint mods=(uint)(((key&Keys.Control)!=0?2:0)|((key&Keys.Alt)!=0?1:0)|((key&Keys.Shift)!=0?4:0));
                if(!NativeMethods.RegisterHotKey(handle,candidate,mods|NativeMethods.MOD_NOREPEAT,(uint)(key&Keys.KeyCode)))return false;
                ids[i]=candidate;
            }
            else ids.Remove(i);
            if(has)NativeMethods.UnregisterHotKey(handle,previous);
            Bindings[i]=key;
            return true;
        }

        public string Match(int id)
        {
            if(foreground!=null)UpdateForeground();
            foreach(var pair in ids)if(pair.Value==id && !excluded[pair.Key])return Commands[pair.Key];
            return null;
        }

        public void Pause(bool pause)
        {
            Paused=pause;
            if(pause){
                foreach(int id in ids.Values) NativeMethods.UnregisterHotKey(handle,id);
                ids.Clear();
            }
            else for(int i=0;i<Bindings.Length;i++)Change(i,Bindings[i]);
        }
        public void Dispose(){
            if(watcher!=IntPtr.Zero)UnhookWinEvent(watcher);
            watcher=IntPtr.Zero;
            Pause(true);
        }
    }
}
