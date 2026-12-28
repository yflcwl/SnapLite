using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Drawing;

namespace SnapLite
{
    internal sealed partial class WindowService
    {
        [DllImport("user32",EntryPoint="SetWindowLongPtrW",SetLastError=true)] static extern IntPtr SetStyle(IntPtr h,int index,IntPtr style);
        [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte alpha,uint flags);
        [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte alpha,out uint flags);
        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int len);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int len);
        const int Layered=0x80000;
        readonly Dictionary<IntPtr,int> borders=new Dictionary<IntPtr,int>();
        readonly HashSet<IntPtr> transparent=new HashSet<IntPtr>();

        void Decorate(IntPtr h)
        {
            if(!Settings.On("border"))return;
            int previous,color=ColorTranslator.ToWin32(Ui.Accent);
            if(DwmGetWindowAttribute(h,34,out previous,4)==0 && DwmSetWindowAttribute(h,34,ref color,4)==0)borders[h]=previous;
        }

        public bool Opacity(IntPtr h,int percent)
        {
            if(!Owns(h))return false;
            long style=NativeMethods.GetWindowLongPtr(h,-20).ToInt64();
            if((style&Layered)!=0 && !transparent.Contains(h))return false;
            if(percent==100){
                if(transparent.Contains(h) && SetStyle(h,-20,new IntPtr(style&~Layered))==IntPtr.Zero)return false;
                transparent.Remove(h);
                return true;
            }
            if((style&Layered)==0 && SetStyle(h,-20,new IntPtr(style|Layered))==IntPtr.Zero)return false;
            transparent.Add(h);
            if(SetLayeredWindowAttributes(h,0,(byte)(255*percent/100),2))return true;
            Opacity(h,100);
            return false;
        }

        void Restore(IntPtr h)
        {
            if(Owns(h)){
                int color;
                if(borders.TryGetValue(h,out color))DwmSetWindowAttribute(h,34,ref color,4);
                if(transparent.Contains(h))Opacity(h,100);
            }
            borders.Remove(h);
            transparent.Remove(h);
        }
    }
}
