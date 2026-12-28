using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal partial class CaptureForm : Form
    {
        public static Rectangle LastArea, Preset;
        public static int ColorMode;
        public static bool ShowLens = true, IncludeCursor;

        readonly Rectangle desktop = SystemInformation.VirtualScreen;
        readonly string mode;
        readonly Action<string, Bitmap> finish;
        internal Func<Bitmap,bool,bool> SaveImage=Export.Save;
        Bitmap frozen;
        DrawingLayer frozenLayer;
        Rectangle frozenArea;
        int frozenRadius;
        float frozenRatio;
        readonly List<Rectangle> windows = new List<Rectangle>();
        IntPtr controlWindow;
        int nativeLevels;
        volatile int controlRequest;
        static int queryingControls;
        readonly List<Mark> selected = new List<Mark>(), copies = new List<Mark>();
        Mark recent;
        string recentTool = "";
        DrawingLayer layer = new DrawingLayer();
        Bitmap source, preview;
        Rectangle area, canvas, previous;
        Point mouse, anchor, last;
        string tool = "", drag = "";
        int handle, level, radius, historyIndex = -1;
        internal bool FromHistory { get { return historyIndex >= 0; } }
        internal Point? CaptureOrigin { get;private set; }
        float scale = 1, ratio;
        bool live, board, completed, picking;
        Mark draft;
        int lensZoom = Settings.Number("lensZoom",9,3,21);
        readonly List<Point> lasso = new List<Point>();

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct CursorInfo { public int Size, Flags; public IntPtr Handle; public Point Point; }
        [StructLayout(LayoutKind.Sequential)]
        struct IconInfo { public int Icon, X, Y; public IntPtr Mask, Color; }
        [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        decimal MonitorScale(Point local)
        {
            local.Offset(desktop.Location);
            uint x, y;
            return GetDpiForMonitor(MonitorFromPoint(local, 2), 0, out x, out y) == 0 && x > 0 ? x / 96m : 1m;
        }
        [DllImport("user32")] static extern IntPtr GetTopWindow(IntPtr parent);
        [DllImport("user32")] static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32")] static extern bool ScreenToClient(IntPtr hwnd, ref Point point);
        [DllImport("user32")] static extern IntPtr ChildWindowFromPointEx(IntPtr hwnd, Point point, uint flags);
        [DllImport("user32")] static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32")] static extern bool GetIconInfo(IntPtr cursor, out IconInfo info);
        [DllImport("user32")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr cursor, int w, int h, int step, IntPtr brush, int flags);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("dwmapi")] static extern int DwmFlush();
        [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")] static extern int GetFrame(IntPtr hwnd, int attr, out Rect rect, int size);
        [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")] static extern int GetCloaked(IntPtr hwnd, int attr, out int state, int size);

        public static Rectangle LocalArea(Rectangle area, Rectangle desktop)
        {
            area.Intersect(desktop);
            if (area.Width <= 0 || area.Height <= 0) return Rectangle.Empty;
            area.Offset(-desktop.X, -desktop.Y);
            return area;
        }

        public static string FormatColor(Color c, int format)
        {
            int hue = (int)Math.Round(c.GetHue()) % 360;
            if (format == 1) return string.Format("rgb({0}, {1}, {2})", c.R, c.G, c.B);
            if (format == 2) return string.Format("hsl({0}, {1}%, {2}%)", hue, Math.Round(c.GetSaturation() * 100), Math.Round(c.GetBrightness() * 100));
            if (format == 3)
            {
                int max = Math.Max(c.B, Math.Max(c.R, c.G)), min = Math.Min(c.B, Math.Min(c.R, c.G));
                return string.Format("hsv({0}, {1}%, {2}%)", hue, max == 0 ? 0 : Math.Round(100.0 * (max - min) / max), Math.Round(max / 2.55));
            }
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        Rectangle WindowBounds(IntPtr hwnd, bool top)
        {
            Rect r;
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return Rectangle.Empty;
            if (top)
            {
                int state;
                if (GetCloaked(hwnd, 14, out state, 4) == 0 && state != 0) return Rectangle.Empty;
                if (GetFrame(hwnd, 9, out r, 16) == 0) return LocalArea(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), desktop);
            }
            return GetWindowRect(hwnd, out r) ? LocalArea(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), desktop) : Rectangle.Empty;
        }

        void Detect()
        {
            if (nativeLevels > 0 && level >= nativeLevels && windows[windows.Count-1].Contains(mouse)) return;
            controlRequest++;
            controlWindow = IntPtr.Zero;
            windows.Clear();
            IntPtr current = GetTopWindow(IntPtr.Zero);
            for (int i = 0; current != IntPtr.Zero && i < 1024; i++, current = GetWindow(current, 2))
            {
                if (current == Handle) continue;
                Rectangle frame = WindowBounds(current, true);
                if (!frame.Contains(mouse)) continue;
                windows.Add(frame);
                for (int depth = 0; depth < 16; depth++)
                {
                    Point screen = new Point(mouse.X + desktop.X, mouse.Y + desktop.Y);
                    if (!ScreenToClient(current, ref screen)) break;
                    IntPtr child = ChildWindowFromPointEx(current, screen, 5);
                    if (child == current || child == IntPtr.Zero) break;
                    current = child;
                    Rectangle bounds = Rectangle.Intersect(frame, WindowBounds(child, false));
                    if (bounds.Contains(mouse) && !windows.Contains(bounds)) windows.Add(bounds);
                }
                controlWindow = current;
                break;
            }
            if (windows.Count == 0) windows.Add(LocalArea(Screen.FromPoint(Cursor.Position).Bounds, desktop));
            nativeLevels = windows.Count;
            level = Math.Min(level, windows.Count - 1);
        }

        public CaptureForm(Bitmap source, string mode, Action<string, Bitmap> finish)
        {
            this.mode = mode;
            picking = mode=="color";
            this.finish = finish;
            live = source == null && mode != "board";
            board = mode == "board";
            if (board && source == null)
            {
                source = new Bitmap(960, 540);
                using (Graphics g = Graphics.FromImage(source)) g.Clear(Color.White);
            }
            this.source = source ?? new Bitmap(desktop.Width, desktop.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                // Only the worker touches the bitmap until the hidden window is ready.
                var capture = live ? System.Threading.Tasks.Task.Run((Action)Freeze) : null;
                try
                {
                    FormBorderStyle = FormBorderStyle.None;
                    AutoScaleMode = AutoScaleMode.None;
                    StartPosition = FormStartPosition.Manual;
                    Bounds = desktop;
                    ShowInTaskbar = false;
                    TopMost = true;
                    DoubleBuffered = true;
                    BackColor = Ui.Bg;
                    Cursor = Cursors.Cross;
                    if (live && !IsHandleCreated) CreateHandle();
                }
                finally { if (capture != null) capture.GetAwaiter().GetResult(); }
                mouse = new Point(Cursor.Position.X - desktop.X, Cursor.Position.Y - desktop.Y);
                LayoutImage();
                if (mode == "window") area = WindowBounds(GetForegroundWindow(), true);
                if (mode == "repeat") area = LocalArea(LastArea, desktop);
                if (mode == "super") area = LocalArea(Preset, desktop);
                List<Color> savedColors = new List<Color>();
                foreach (string value in Settings.Get("draw.palette", "").Split(','))
                {
                    int rgb;
                    if (int.TryParse(value, out rgb)) savedColors.Add(Color.FromArgb(255, Color.FromArgb(rgb)));
                }
                if (savedColors.Count != 0) { palette.Clear(); palette.AddRange(savedColors); }
            }
            catch { Dispose(); throw; }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (value && !Visible)
            {
                // Present the painted full-screen frame in one step. Showing the form
                // first exposes its blank backdrop and flashes over fullscreen video.
                Opacity = 0;
                try
                {
                    base.SetVisibleCore(true);
                    Refresh();
                }
                finally { Opacity = 1; }
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = desktop;
            Activate();
            if (live && area.IsEmpty) Detect();
        }

        void Freeze()
        {
            using (Graphics g = Graphics.FromImage(source))
            {
                CursorInfo ci = new CursorInfo { Size = Marshal.SizeOf(typeof(CursorInfo)) };
                bool draw = IncludeCursor && GetCursorInfo(ref ci) && ci.Flags == 1;
                g.CopyFromScreen(desktop.Location, Point.Empty, desktop.Size, CopyPixelOperation.SourceCopy);
                IconInfo icon;
                if (draw && GetIconInfo(ci.Handle, out icon))
                {
                    IntPtr dc = g.GetHdc();
                    try { DrawIconEx(dc, ci.Point.X - desktop.X - icon.X, ci.Point.Y - desktop.Y - icon.Y, ci.Handle, 0, 0, 0, IntPtr.Zero, 3); }
                    finally
                    {
                        g.ReleaseHdc(dc);
                        if (icon.Mask != IntPtr.Zero) DeleteObject(icon.Mask);
                        if (icon.Color != IntPtr.Zero) DeleteObject(icon.Color);
                    }
                }
            }
        }

        void LayoutImage()
        {
            Rectangle target = LocalArea(Screen.FromPoint(Cursor.Position).Bounds, desktop);
            scale = live ? 1 : Math.Min(1f, Math.Min((target.Width - 48f) / source.Width, (target.Height - 145f) / source.Height));
            int w = Math.Max(1, (int)Math.Round(scale * source.Width)), h = Math.Max(1, (int)Math.Round(scale * source.Height));
            canvas = live ? new Rectangle(Point.Empty, source.Size) : new Rectangle(target.X + (target.Width - w) / 2, target.Y + (target.Height - h) / 2, w, h);
            area = live && mode != "full" ? Rectangle.Empty : new Rectangle(Point.Empty, source.Size);
        }

        Point Pixel(Point p)
        {
            return new Point(Math.Min(source.Width, Math.Max(0, (int)Math.Round((p.X - canvas.X) / scale))),
                Math.Min(source.Height, Math.Max(0, (int)Math.Round((p.Y - canvas.Y) / scale))));
        }

        Rectangle View(Rectangle r)
        {
            return new Rectangle(canvas.X + (int)Math.Round(r.X * scale), canvas.Y + (int)Math.Round(r.Y * scale),
                Math.Max(1, (int)Math.Round(r.Width * scale)), Math.Max(1, (int)Math.Round(r.Height * scale)));
        }

        void Rebuild()
        {
            if (preview != null) { preview.Dispose(); preview = null; }
            if (area.Width > 0 && area.Height > 0 && (layer.Items.Count > 0 || radius > 0))
                preview = layer.Render(source, area, radius);
            Invalidate();
        }

        internal void PinSelection()
        {
            if(!reading && inline==null && draft==null && !picking)Complete("pin");
        }

        void Complete(string action)
        {
            if (completed || drag!="" || area.Width <= 0 || area.Height <= 0) return;
            Bitmap image = layer.Render(source, area, radius);
            if(action=="save" || action=="quick" || action=="print"){
                bool visible=Visible,ok=false;
                try{
                    if(visible)Hide();
                    ok=action=="print"?Export.Print(image):SaveImage(image,action=="quick");
                    if(!ok)return;
                    action=action=="print"?"printed":"saved";
                }finally{
                    if(!ok){
                        image.Dispose();
                        if(visible && !IsDisposed){Show();Activate();}
                    }
                }
            }
            completed = true;
            if (live)
            {
                LastArea = area;
                LastArea.Offset(desktop.Location);
                CaptureOrigin=LastArea.Location;
            }
            Close();
            finish(action, image);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                controlRequest++;
                if (source != null) source.Dispose();
                if (frozen != null) frozen.Dispose();
                if (preview != null) preview.Dispose();
                if (tip != null) tip.Dispose();
                if (popup != null) popup.Dispose();
                try
                {
                    foreach (string id in changed)
                    {
                        if (id == "palette") Settings.Set("draw.palette", string.Join(",", palette.ConvertAll(c => c.ToArgb().ToString())));
                        else
                        {
                            Mark m = styles[id];
                            Settings.Set("draw." + id, string.Join("|", m.Color.ToArgb(), m.Background.ToArgb(), m.Outline.ToArgb(),
                                m.Width, m.Opacity, m.FontSize, m.Stroke, m.Tips, m.Shape, (int)m.FontStyle, (int)m.Dash, m.Family));
                        }
                    }
                }
                catch (System.IO.IOException) { MessageBox.Show("写入标注偏好失败，请检查程序目录。", "轻截"); }
                catch (UnauthorizedAccessException) { MessageBox.Show("无权写入标注偏好，请检查程序目录权限。", "轻截"); }
                changed.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
