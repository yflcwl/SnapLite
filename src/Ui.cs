using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SnapLite
{
    internal static class TrayIcons
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr LoadIcon(IntPtr module,IntPtr name);
        // /win32icon embeds the application icon under ID 32512. Windows owns the shared handle.
        public static readonly Icon Icon=Icon.FromHandle(LoadIcon(NativeMethods.GetModuleHandle(null),new IntPtr(32512)));
        static readonly Icon[,] icons=new Icon[3,2];
        public static Icon Get(bool active)
        {
            string style=Settings.Get("trayIcon","app");
            int i=style=="ring"?1:style=="solid"?2:0,j=active?1:0;
            if(i==0 && !active)return Icon;
            if(icons[i,j]!=null)return icons[i,j];
            using(var b=new Bitmap(32,32))
            using(var g=Graphics.FromImage(b)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                if(i==0)g.DrawIcon(Icon,new Rectangle(0,0,32,32));
                else{
                    if(i==2)g.FillEllipse(Brushes.RoyalBlue,1,1,30,30);
                    using(var pen=new Pen(i==2?Color.White:Color.DodgerBlue,4)){
                        g.DrawRectangle(pen,8,8,16,16);
                        g.DrawLine(pen,13,19,19,13);
                    }
                }
                if(active){
                    g.FillEllipse(Brushes.White,16,16,16,16);
                    g.FillEllipse(Brushes.DeepSkyBlue,18,18,12,12);
                }
                var h=b.GetHicon();
                try{return icons[i,j]=(Icon)Icon.FromHandle(h).Clone();}finally{NativeMethods.DestroyIcon(h);}
            }
        }
    }

    internal static class Ui
    {
        public static readonly Icon Icon=TrayIcons.Icon;
        public static readonly string[] Fonts={"Microsoft YaHei UI","Segoe UI","SimSun","DengXian"};
        static readonly Font[][] fontSets=new Font[Fonts.Length][];
        public static Font Text,Small,Title,Bold;
        public static readonly Font Glyph=new Font("Segoe Fluent Icons",12);
        public static readonly int[] Colors={0x1961D6,0x0369B5,0x0657B7,0x294FBB,0x173E88};
        public static Color Accent,Ink,Bg,Surface,Muted,Line,Tint;
        public static bool Dark;
        public static Color Highlight { get { return Dark ? Rgb(0x87C2FF) : Accent; } }
        static Ui(){Refresh();}
        public static void Refresh()
        {
            int index=Math.Max(0,Array.IndexOf(Fonts,Settings.Get("font",Fonts[0])));
            string name=Fonts[index];
            var fonts=fontSets[index] ?? (fontSets[index]=new[]{new Font(name,9.5f),new Font(name,8.5f),
                new Font(name,16,FontStyle.Bold),new Font(name,10,FontStyle.Bold)});
            Text=fonts[0];Small=fonts[1];Title=fonts[2];Bold=fonts[3];
            string theme=Settings.Get("theme","system");
            Dark=theme=="dark" || (theme=="system" && Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0);
            Accent=Rgb(Colors[Settings.Number("accent",0,0,Colors.Length-1)]);
            Ink=Rgb(Dark?0xEDF4FF:0x172B49);
            Bg=Rgb(Dark?0x101926:0xF3F7FD);
            Surface=Rgb(Dark?0x19273B:0xFFFFFF);
            Muted=Rgb(Dark?0xAFBED7:0x526987);
            Line=Rgb(Dark?0x314969:0xD5E1F1);
            Tint=Rgb(Dark?0x203F6A:0xDFEDFF);
        }
        public static Color Rgb(int c){return Color.FromArgb(unchecked((int)0xff000000)|c);}
        public static Button Button(string text,bool primary=false)
        {
            var b=new Button{Text=text,AutoEllipsis=true,FlatStyle=FlatStyle.Flat,Font=Text,Height=34,Width=104,
                BackColor=primary?Accent:Surface,ForeColor=primary?Color.White:Ink,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderColor=primary?Accent:Line;
            b.FlatAppearance.MouseOverBackColor=primary?ControlPaint.Dark(Accent,0.1f):Tint;
            return b;
        }
        public static ContextMenuStrip Menu()
        {
            return new ContextMenuStrip{Font=Text,BackColor=Surface,ForeColor=Ink,ShowImageMargin=false,
                Padding=new Padding(4,6,4,6),Renderer=new MenuRenderer()};
        }
        sealed class MenuRenderer : ToolStripProfessionalRenderer
        {
            public MenuRenderer(){RoundedEdges=false;}
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using(var b=new SolidBrush(Surface))e.Graphics.FillRectangle(b,e.AffectedBounds);
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor=e.Item.Enabled?Ink:Muted;
                base.OnRenderItemText(e);
            }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                var mi=e.Item as ToolStripMenuItem;
                if(e.Item.Selected || (mi!=null && mi.Checked)){
                    using(var b=new SolidBrush(Tint))e.Graphics.FillRectangle(b,new Rectangle(Point.Empty,e.Item.Size));
                    if(mi!=null && mi.Checked)using(var b=new SolidBrush(Accent))e.Graphics.FillRectangle(b,1,4,3,e.Item.Height-8);
                }
            }
            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){e.ArrowColor=Muted;base.OnRenderArrow(e);}
        }
        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr handle,int attr,ref int value,int length);
        public static void Style(Form f)
        {
            f.Font=Text; f.BackColor=Bg; f.ForeColor=Ink; f.Icon=Icon;
            f.StartPosition=FormStartPosition.CenterScreen;
            f.HandleCreated+=delegate{int dark=Dark?1:0;DwmSetWindowAttribute(f.Handle,20,ref dark,4);};
        }
        public static OpenFileDialog ImageDialog(bool multi)
        {
            return new OpenFileDialog{Filter="图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico;*.tif;*.tiff|所有文件|*.*",Multiselect=multi};
        }
        public static void Error(Exception e)
        {
            MessageBox.Show(e.Message,"SnapLite · 操作未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        public static void Clear(Control parent)
        {
            while(parent.Controls.Count>0)parent.Controls[0].Dispose();
        }
    }

    internal sealed class ToggleSwitch : CheckBox
    {
        public ToggleSwitch()
        {
            Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int h=Height-4,w=Width-4;
            using(var path=new GraphicsPath())
            using(var b=new SolidBrush(Checked?Ui.Accent:Ui.Muted)){
                path.AddArc(2,2,h,h,90,180);path.AddArc(2+w-h,2,h,h,270,180);
                path.CloseFigure();g.FillPath(b,path);
            }
            int pad=Math.Max(3,h/6);
            g.FillEllipse(Brushes.White,2+pad+(Checked?w-h:0),2+pad,h-pad*2,h-pad*2);
            if(Focused)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
        }
    }
}
