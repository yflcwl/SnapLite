using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed partial class Pin : Form
    {
        readonly Pins pins;
        Bitmap image;
        Bitmap unfiltered;
        bool inverted, grayscale;
        PinNote note;
        MemoryStream gif;
        Timer timer;
        int[] delays;
        int frame;
        double speed = 1;
        bool paused;
        bool locked, selected, through, miniature, selecting, dragging;
        int opacity = 100, opacityBeforePass, backdrop;
        Rectangle view, selection;
        Point start;
        double scale = 1, previousScale;
        string sample;
        ContextMenuStrip menu;
        InlineText inline;
        bool reading;
        int generation;

        internal string Description
        {
            get { return (note != null ? (note.Swatch ? "颜色" : "便签") : gif != null ? "GIF" : "图片") +
                "   " + image.Width + " × " + image.Height + (through ? "   穿透" : ""); }
        }

        internal bool Selected
        {
            get { return selected; }
            set { if (value != selected) { selected = value; Render(); } }
        }

        internal Pin(Pins owner, Bitmap owned, PinNote sticky = null, MemoryStream encoded = null,Point? origin=null)
        {
            pins = owner;
            image = owned;
            note = sticky;
            gif = encoded;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            MaximumSize = new Size(8192 + 2 * MarginSize, 8192 + 2 * MarginSize);
            ShowInTaskbar = false;
            TopMost = true;
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e) { e.Effect = e.AllowedEffect & DragDropEffects.Copy; };
            DragDrop += delegate(object sender, DragEventArgs e) { pins.Paste(e.Data); };
            if (gif != null)
            {
                int count = image.GetFrameCount(FrameDimension.Time);
                delays = new int[count];
                var data = image.PropertyIdList.Contains(0x5100) ? image.GetPropertyItem(0x5100).Value : new byte[0];
                for (int i = 0; i < count; i++)
                {
                    int delay = i * 4 + 4 <= data.Length ? BitConverter.ToInt32(data, i * 4) * 10 : 100;
                    delays[i] = delay < 20 ? 100 : delay;
                }
                timer = new Timer { Interval = delays[0] };
                timer.Tick += delegate { Step(1); };
            }
            view = new Rectangle(Point.Empty, image.Size);
            if(origin.HasValue){
                Zoom(1);
                Location=new Point(origin.Value.X-MarginSize,origin.Value.Y-MarginSize);
                return;
            }
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Zoom(Math.Min(1, Math.Min(area.Width * .85 / image.Width, area.Height * .85 / image.Height)));
            CenterAtCursor();
        }

        void CenterAtCursor()
        {
            var cursor = Cursor.Position;
            var area = Screen.FromPoint(cursor).WorkingArea;
            Location = new Point(Math.Max(area.Left, Math.Min(area.Right - Width, cursor.X - Width / 2)),
                Math.Max(area.Top, Math.Min(area.Bottom - Height, cursor.Y - Height / 2)));
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (timer != null) timer.Enabled = Visible && !paused && inline==null && !reading;
            if (!Visible) { StopPicking(); selecting = dragging = false; }
            else Render();
        }

        void Step(int direction)
        {
            frame = (frame + delays.Length + direction) % delays.Length;
            image.SelectActiveFrame(FrameDimension.Time, frame);
            timer.Interval = Math.Max(15, (int)(delays[frame] / speed));
            Render();
        }

        void ReleaseImage()
        {
            if (timer != null) { timer.Dispose(); timer = null; }
            if (unfiltered != null) { unfiltered.Dispose(); unfiltered = null; }
            grayscale = inverted = false;
            image.Dispose();
            if (gif != null) { gif.Dispose(); gif = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                if (menu != null) menu.Dispose();
                if (note != null) note.Dispose();
                ReleaseImage();
            }
            base.Dispose(disposing);
        }

        void Replace(Bitmap next, bool retainNote)
        {
            ReleaseImage();
            if (!retainNote && note != null) { note.Dispose(); note = null; }
            image = next;
            view = new Rectangle(Point.Empty, next.Size);
            miniature = false;
            Zoom(scale);
        }

        internal void Zoom(double value)
        {
            scale = Math.Min(Math.Min(8192.0 / view.Width, 8192.0 / view.Height),
                Math.Min(16, Math.Max(.01, value)));
            if (view.Width * scale * view.Height * scale > 16000000)
                scale = Math.Sqrt(16000000.0 / view.Width / view.Height);
            int width = 2 * MarginSize + Math.Max(1, (int)Math.Round(view.Width * scale));
            int height = 2 * MarginSize + Math.Max(1, (int)Math.Round(view.Height * scale));
            // Form.Size clamps even borderless windows to MaxWindowTrackSize, including the shadow.
            var limit = SystemInformation.MaxWindowTrackSize;
            if (width > limit.Width || height > limit.Height)
            {
                const uint noZOrder = 4;
                if (!NativeMethods.SetWindowPos(Handle, IntPtr.Zero, 0, 0, width, height,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOACTIVATE | noZOrder))
                    throw new System.ComponentModel.Win32Exception();
            }
            else Size = new Size(width, height);
            Render();
        }

        void Thumbnail(Rectangle region)
        {
            if (miniature)
            {
                miniature = false;
                view = new Rectangle(Point.Empty, image.Size);
                Zoom(previousScale);
                return;
            }
            previousScale = scale;
            miniature = true;
            view = region;
            Zoom(Math.Min(1, 160.0 / Math.Max(region.Width, region.Height)));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(reading || inline!=null)return;
            int direction = Math.Sign(e.Delta);
            if ((ModifierKeys & Keys.Control) != 0)
            {
                foreach (var p in pins.Targets(this))
                {
                    p.opacity = Math.Max(5, Math.Min(100, p.opacity + 5 * direction));
                    p.Render();
                }
                return;
            }
            Size old = Picture.Size;
            Zoom(scale * Math.Pow(1.12, direction));
            if (!locked)
                Location = new Point(Left + (int)Math.Round((e.X-MarginSize)*(1.0-(double)Picture.Width/old.Width)),
                    Top + (int)Math.Round((e.Y-MarginSize)*(1.0-(double)Picture.Height/old.Height)));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(reading)return;
            if(inline!=null){
                if(e.Button==MouseButtons.Right)inline.Menu(this,e.Location,Render,StopText,ReadText);
                else if(e.Button==MouseButtons.Left){
                    Capture=true;
                    inline.Select(Picture,e.Location,(ModifierKeys&Keys.Shift)!=0,e.Clicks==2);Render();
                }
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                start = e.Location;
                selection = Rectangle.Empty;
                selecting = true;
            }
            if (e.Button != MouseButtons.Left) return;
            if (sample != null) { CopySample(); return; }
            if (e.Clicks > 1)
            {
                if ((ModifierKeys & Keys.Shift) == 0) Hide();
                else Execute("thumbnail");
                return;
            }
            pins.Select(this, (ModifierKeys & Keys.Control) != 0);
            start = e.Location;
            dragging = !locked;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(reading)return;
            if(inline!=null){
                if(e.Button==MouseButtons.Left && Capture){inline.Select(Picture,e.Location,true);Render();}
                return;
            }
            if (dragging && e.Button == MouseButtons.Left)
            {
                var cursor = PointToScreen(e.Location);
                var target = pins.Snap(this, new Point(cursor.X - start.X, cursor.Y - start.Y));
                int dx = target.X - Left, dy = target.Y - Top;
                foreach (var p in pins.Targets(this))
                    if (!p.locked) p.Location = new Point(p.Left + dx, p.Top + dy);
            }
            else if (selecting && e.Button == MouseButtons.Right)
            {
                selection = Rectangle.Intersect(Picture, Rectangle.FromLTRB(
                    Math.Min(start.X, e.X), Math.Min(start.Y, e.Y), Math.Max(start.X, e.X), Math.Max(start.Y, e.Y)));
                Render();
            }
            else if ((ModifierKeys & Keys.Alt) != 0) Pick(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(reading || inline!=null){Capture=false;return;}
            dragging = false;
            if (!selecting || e.Button != MouseButtons.Right) return;
            selecting = false;
            Render();
            if (selection.Width < 4 || selection.Height < 4) { ShowMenu(e.Location); return; }
            selection.Offset(-MarginSize,-MarginSize);
            var region = Rectangle.FromLTRB(view.X + selection.Left * view.Width / Picture.Width,
                view.Y + selection.Top * view.Height / Picture.Height,
                view.X + (int)Math.Ceiling((double)selection.Right * view.Width / Picture.Width),
                view.Y + (int)Math.Ceiling((double)selection.Bottom * view.Height / Picture.Height));
            if (miniature) Thumbnail(view);
            Thumbnail(region);
        }

        void Pick(Point local)
        {
            if (dragging || selecting || !Picture.Contains(local)) return;
            Color c = image.GetPixel(view.X + (local.X-MarginSize) * view.Width / Picture.Width, view.Y + (local.Y-MarginSize) * view.Height / Picture.Height);
            sample = "#" + (c.ToArgb() & 0xffffff).ToString("X6");
            Cursor = Cursors.Cross;
            Render();
        }

        void CopySample()
        {
            try { Clipboard.SetText(sample); pins.Notify("已复制 " + sample); }
            catch (System.Runtime.InteropServices.ExternalException) { pins.Notify("剪贴板正忙，请重试"); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(reading || inline!=null)return;
            if (e.KeyCode == Keys.Menu)
            {
                Pick(PointToClient(Cursor.Position));
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Menu) StopPicking();
            base.OnKeyUp(e);
        }

        void StopPicking()
        {
            if (sample == null) return;
            sample = null;
            Cursor = Cursors.Default;
            Render();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            StopPicking();
            base.OnDeactivate(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            StopPicking();
            base.OnMouseLeave(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if(reading || inline!=null){
                if(key==Keys.Escape){StopText();return true;}
                if(inline!=null && inline.Key(key)){Render();return true;}
                return base.ProcessCmdKey(ref msg,key);
            }
            if (sample != null && (key & Keys.KeyCode) == Keys.C) { CopySample(); return true; }
            var action=LocalKey.Find(key,2);
            if(action!=null){
                Execute(action.Id=="extract"?"text":action.Id=="allPins"?"selectAll":action.Id);return true;
            }
            switch (key)
            {
                case Keys.Escape:
                    if (selecting || dragging || sample != null)
                    {
                        dragging = selecting = false;
                        StopPicking();
                        Render();
                    }
                    else Close();
                    break;
                case Keys.Left: Execute("prev"); break;
                case Keys.Right: Execute("next"); break;
                case Keys.Apps: ShowMenu(new Point(Width / 2, Height / 2)); break;
                default: return base.ProcessCmdKey(ref msg, key);
            }
            return true;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if(inline!=null && !char.IsControl(e.KeyChar)){
                inline.Replace(e.KeyChar.ToString());e.Handled=true;Render();return;
            }
            base.OnKeyPress(e);
        }

        void StopText()
        {
            generation++;inline=null;reading=false;Capture=false;Cursor=Cursors.Default;
            if(timer!=null)timer.Enabled=Visible && !paused;
            Render();
        }

        async void ReadText()
        {
            if(reading)return;
            int request=++generation;
            if(timer!=null)timer.Stop();
            Activate();reading=true;Cursor=Cursors.WaitCursor;
            var result=await InlineText.Read(image.Clone(view,PixelFormat.Format32bppArgb));
            if(IsDisposed || generation!=request)return;
            if(result.Text.Length==0){StopText();pins.Notify(result.Status);return;}
            reading=false;inline=result;Cursor=Cursors.IBeam;Render();
        }

        internal void Execute(string action)
        {
            switch (action)
            {
                case "thumbnail": Thumbnail(new Rectangle(Point.Empty, image.Size)); return;
                case "crop":
                    if (miniature && gif == null && view.Size != image.Size)
                    {
                        double retained = previousScale;
                        var region = image.Clone(view, PixelFormat.Format32bppArgb);
                        scale = retained;
                        Replace(region, false);
                    }
                    return;
                case "top": TopMost = !TopMost; return;
                case "lock": locked = !locked; return;
                case "hide": Hide(); return;
                case "pass": Pass(true); pins.Notify("已穿透。在托盘的「贴图管理」中恢复鼠标操作"); return;
                case "actual": Zoom(1); return;
                case "selectAll":
                    foreach (var p in pins.Items) p.Selected = p.Visible && !p.through;
                    return;
                case "text":ReadText();return;
                case "note":
                    if (note != null && note.Edit(this)) Replace(note.Render(), true);
                    return;
                case "prev":
                case "next":
                    if (timer != null)
                    {
                        paused = true;
                        timer.Stop();
                        Step(action == "prev" ? -1 : 1);
                    }
                    return;
                case "edit":
                    if (Application.OpenForms.OfType<CaptureForm>().Any()) { pins.Notify("请先完成当前编辑"); return; }
                    var editor = new CaptureForm(new Bitmap(image), "pinEdit", (command, result) => {
                        if (command == "apply")
                        {
                            if (IsDisposed) result.Dispose();
                            else Replace(result, false);
                        }
                        else pins.Output(command, result);
                    });
                    editor.Show();
                    return;
                case "left":
                case "right":
                case "horizontal":
                case "vertical":
                case "gray":
                case "invert":
                    if (gif != null) return;
                    if (miniature) Thumbnail(view);
                    if (action == "gray" || action == "invert")
                    {
                        if (action == "gray") grayscale = !grayscale;
                        else inverted = !inverted;
                        var source = unfiltered ?? image;
                        Bitmap output = source;
                        if (grayscale || inverted)
                        {
                            var matrix = new ColorMatrix();
                            for (int i = 0; i < 3; i++)
                            {
                                if (grayscale) { matrix[0, i] = .299f; matrix[1, i] = .587f; matrix[2, i] = .114f; }
                                if (inverted)
                                {
                                    for (int j = 0; j < 3; j++) matrix[j, i] = -matrix[j, i];
                                    matrix[4, i] = 1;
                                }
                            }
                            output = new Bitmap(source.Width, source.Height);
                            using (var attrs = new ImageAttributes())
                            using (var g = Graphics.FromImage(output))
                            {
                                attrs.SetColorMatrix(matrix);
                                g.DrawImage(source, view, 0, 0, view.Width, view.Height, GraphicsUnit.Pixel, attrs);
                            }
                        }
                        if (image != source) image.Dispose();
                        unfiltered = output == source ? null : source;
                        image = output;
                        Render();
                    }
                    else
                    {
                        var transform = action == "left" ? RotateFlipType.Rotate270FlipNone :
                            action == "right" ? RotateFlipType.Rotate90FlipNone :
                            action == "horizontal" ? RotateFlipType.RotateNoneFlipX : RotateFlipType.RotateNoneFlipY;
                        image.RotateFlip(transform);
                        if (unfiltered != null) unfiltered.RotateFlip(transform);
                        view = new Rectangle(Point.Empty, image.Size);
                        Zoom(scale);
                    }
                    return;
                default: pins.Output(action, new Bitmap(image)); return;
            }
        }
    }
}
