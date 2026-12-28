using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed partial class Pin
    {
        const int ExtendedStyle = -20, Transparent = 0x20, Layered = 0x80000, ToolWindow = 0x80;

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int style);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [StructLayout(LayoutKind.Sequential, Size = 40)]
        struct BitmapInfoHeader
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ColorsUsed, ColorsImportant;
        }
        [DllImport("gdi32.dll", SetLastError = true)]
        static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader info, uint usage,
            out IntPtr bits, IntPtr section, uint offset);
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, IntPtr target, ref Size size,
            IntPtr source, ref Point origin, uint key, ref int blend, int mode);

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B")]
        interface IVirtualDesktopManager
        {
            [return: MarshalAs(UnmanagedType.Bool)]
            bool IsWindowOnCurrentVirtualDesktop(IntPtr hwnd);
            Guid GetWindowDesktopId(IntPtr hwnd);
            void MoveWindowToDesktop(IntPtr hwnd, ref Guid id);
        }

        internal void MoveHere(IntPtr reference, bool locate)
        {
            try
            {
                var desktop = (IVirtualDesktopManager)Activator.CreateInstance(Type.GetTypeFromCLSID(
                    new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")));
                try
                {
                    if (!desktop.IsWindowOnCurrentVirtualDesktop(Handle))
                    {
                        Guid id = desktop.GetWindowDesktopId(reference);
                        if (id == Guid.Empty || !desktop.IsWindowOnCurrentVirtualDesktop(reference))
                        {
                            pins.Notify("无法判断当前桌面，请在目标桌面打开一个普通窗口后重试");
                            return;
                        }
                        desktop.MoveWindowToDesktop(Handle, ref id);
                    }
                }
                finally { Marshal.ReleaseComObject(desktop); }
                Show();
                if (locate)
                {
                    CenterAtCursor();
                    Activate();
                }
            }
            catch (COMException) { pins.Notify("无法切换桌面，请在目标桌面打开一个普通窗口后重试"); }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Layered | ToolWindow;
                if (through) cp.ExStyle |= Transparent;
                return cp;
            }
        }

        internal void Pass(bool value)
        {
            if (value == through) return;
            through = value;
            if (through)
            {
                selected = false;
                opacityBeforePass = opacity;
                opacity = Settings.Number("passOpacity", 45, 10, 100);
            }
            else opacity = opacityBeforePass;
            int styles = GetWindowLong(Handle, ExtendedStyle);
            SetWindowLong(Handle, ExtendedStyle, through ? styles | Transparent : styles & ~Transparent);
            Render();
        }

        internal const int MarginSize=12;
        internal Rectangle Picture { get { return Rectangle.Inflate(ClientRectangle,-MarginSize,-MarginSize); } }

        protected override void WndProc(ref Message m)
        {
            if(m.Msg==NativeMethods.WM_NCHITTEST){
                long xy=m.LParam.ToInt64();
                if(!Picture.Contains(PointToClient(new Point((short)xy,(short)(xy>>16))))){
                    m.Result=new IntPtr(-1);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        internal void PaintSurface(Bitmap layer)
        {
            var r=Picture;
            using(var g=Graphics.FromImage(layer))
            {
                DrawSurface(g,r);
            }
            if(gif==null && inline==null && scale>=.7 && scale<1.75 && r.Size!=view.Size && r.Width>2 && r.Height>2)
                Sharpen(layer,r);
        }

        // Keep one original scanline. Never alter transparent boundaries or the source bitmap.
        static unsafe void Sharpen(Bitmap layer,Rectangle r)
        {
            var data=layer.LockBits(r,ImageLockMode.ReadWrite,layer.PixelFormat);
            try{
                var previous=new int[r.Width];
                Marshal.Copy(data.Scan0,previous,0,r.Width);
                for(int y=1;y<r.Height-1;y++){
                    int* row=(int*)((byte*)data.Scan0+y*data.Stride);
                    int* below=(int*)((byte*)row+data.Stride);
                    int left=row[0];
                    for(int x=1;x<r.Width-1;x++){
                        int center=row[x],up=previous[x],right=row[x+1],down=below[x];
                        previous[x]=center;
                        if(((left & right & center & up & down)>>24)==-1 &&
                           (center!=left || center!=right || center!=up || center!=down)){
                            int pixel=unchecked((int)0xff000000);
                            for(int shift=0;shift<24;shift+=8){
                                int c=(center>>shift)&255;
                                int sum=((left>>shift)&255)+((right>>shift)&255)+((up>>shift)&255)+((down>>shift)&255);
                                pixel|=Math.Min(255,Math.Max(0,c+(4*c-sum)/5))<<shift;
                            }
                            row[x]=pixel;
                        }
                        left=center;
                    }
                }
            }finally{layer.UnlockBits(data);}
        }

        void DrawSurface(Graphics g,Rectangle r)
        {
            var saved=g.Save();
            g.ExcludeClip(r);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            for(int i=9;i>=1;i--){
                var shadow=Rectangle.Inflate(r,i,i);
                shadow.Offset(0,Math.Min(3,i));
                using(var path=Mark.Rounded(shadow,i))
                using(var brush=new SolidBrush(Color.FromArgb(12-i,10,31,65)))g.FillPath(brush,path);
            }
            g.Restore(saved);
            g.SetClip(r);
            if(backdrop==1){
                using(var brush=new SolidBrush(Color.FromArgb(150,Ui.Surface)))g.FillRectangle(brush,r);
            }else if(backdrop==2 || backdrop==3){
                using(var brush=new HatchBrush(HatchStyle.LargeCheckerBoard,
                    backdrop==2?Color.White:Color.FromArgb(59,67,74),
                    backdrop==2?Color.FromArgb(231,234,238):Color.FromArgb(37,43,48)))g.FillRectangle(brush,r);
            }
            if(r.Size==view.Size){
                g.DrawImageUnscaled(image,r.X-view.X,r.Y-view.Y);
            }else{
                bool integer=r.Width%view.Width==0 && r.Height%view.Height==0;
                g.InterpolationMode=integer?InterpolationMode.NearestNeighbor:InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                using(var attrs=new ImageAttributes()){
                    attrs.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(image,r,view.X,view.Y,view.Width,view.Height,GraphicsUnit.Pixel,attrs);
                }
            }
            if(inline!=null)inline.Draw(g,r);
            using(var pen=new Pen(selected?Ui.Accent:Color.FromArgb(105,Ui.Line),selected?4:1)){
                g.ResetClip();
                var outline=Rectangle.Inflate(r,selected?2:1,selected?2:1);
                if(!selected)outline.Size=new Size(outline.Width-1,outline.Height-1);
                if(r.Width>4 && r.Height>4)g.DrawRectangle(pen,outline);
                g.SetClip(r);
                if(selecting){
                    pen.Color=Ui.Accent;pen.Width=2;
                    g.DrawRectangle(pen,selection);
                }
            }
            if(sample!=null){
                var s=TextRenderer.MeasureText(sample,Font);
                var badge=new Rectangle(r.X+4,r.Y+4,s.Width+12,s.Height+8);
                g.FillRectangle(Brushes.Black,badge);
                g.DrawString(sample,Font,Brushes.White,r.X+10,r.Y+8);
            }
        }

        void Render()
        {
            if (!IsHandleCreated || !Visible || IsDisposed || Width <= 0 || Height <= 0) return;
            var size = Size;
            // A top-down DIB lets GDI+ paint directly into the premultiplied pixels Windows consumes.
            var info = new BitmapInfoHeader {
                Size = 40, Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32
            };
            IntPtr bits;
            IntPtr surface = CreateDIBSection(IntPtr.Zero, ref info, 0, out bits, IntPtr.Zero, 0);
            if (surface == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            IntPtr dc = IntPtr.Zero, previous = IntPtr.Zero;
            try
            {
                using (var layer = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits))
                    PaintSurface(layer);
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                previous = SelectObject(dc, surface);
                if (previous == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                var origin = Point.Empty;
                // BLENDFUNCTION: AC_SRC_OVER, reserved, window opacity, AC_SRC_ALPHA.
                int blend = (1 << 24) | ((opacity * 255 / 100) << 16);
                if (!UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, dc, ref origin, 0, ref blend, 2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                if (previous != IntPtr.Zero) SelectObject(dc, previous);
                if (dc != IntPtr.Zero) DeleteDC(dc);
                DeleteObject(surface);
            }
        }
    }
}
