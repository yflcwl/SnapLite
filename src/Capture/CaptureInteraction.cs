using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapLite
{
    internal partial class CaptureForm
    {
        readonly Dictionary<string, Mark> styles = new Dictionary<string, Mark>();
        readonly HashSet<string> changed = new HashSet<string>();
        bool moving;
        List<Mark> scaleStart;
        Rectangle scaleBounds;
        int sequence = 1, letters;
        Mark StyleForTool()
        {
            if (selected.Count > 0) return selected[0];
            string id = tool == "" || tool == "select" || tool == "lasso" ? "rect" : tool;
            if (!styles.ContainsKey(id))
            {
                Mark mark = new Mark(id == "letter" ? "number" : id, Point.Empty);
                string[] raw = Settings.Get("draw." + id, "").Split('|');
                if (raw.Length == 12)
                {
                    int[] n = new int[11];
                    bool valid = true;
                    for (int i = 0; i < n.Length; i++) valid &= int.TryParse(raw[i], out n[i]);
                    if (valid && n[3] >= 1 && n[3] <= 36 && n[4] >= 15 && n[4] <= 255 &&
                        n[5] >= 6 && n[5] <= 256 && n[6] >= 0 && n[6] <= 6 && n[7] >= 1 && n[7] <= 5 &&
                        n[8] >= 0 && n[8] <= 3 && n[9] >= 0 && n[9] <= 3 && n[10] >= 0 && n[10] <= 2)
                    {
                        mark.Color = Color.FromArgb(n[0]);
                        mark.Background = Color.FromArgb(n[1]);
                        mark.Outline = Color.FromArgb(n[2]);
                        mark.Width = n[3];
                        mark.Opacity = n[4];
                        mark.FontSize = n[5];
                        mark.Stroke = n[6];
                        mark.Tips = n[7];
                        mark.Shape = n[8];
                        mark.FontStyle = (FontStyle)n[9];
                        mark.Dash = (DashStyle)n[10];
                        mark.Family = raw[11];
                    }
                }
                styles[id] = mark;
            }
            return styles[id];
        }

        void Choose(string id)
        {
            draft = null;
            selected.Clear();
            tool = id == tool ? "" : id;
            Invalidate();
        }

        void RunCommand(string id)
        {
            switch (id)
            {
                case "close": Close(); break;
                case "undo": case "redo":
                    selected.Clear();
                    draft = null;
                    layer.Undo(id == "redo");
                    Rebuild();
                    break;
                case "tools": case "more": case "style": ShowMenu(id); break;
                case "extract": ReadText(); break;
                case "copy": case "save": case "apply": case "pin": case "scroll": Complete(id); break;
                default: Choose(id); break;
            }
        }

        int GripAt(Point p)
        {
            if (area.IsEmpty) return -1;
            Point[] grips = Grips(View(area));
            for (int i = 0; i < grips.Length; i++)
                if (Math.Abs(grips[i].X - p.X) <= 6 && Math.Abs(grips[i].Y - p.Y) <= 6) return i;
            return -1;
        }

        Mark Hit(Point p)
        {
            return layer.Items.FindLast(item => item.Contains(p));
        }

        Rectangle SelectionBounds()
        {
            Rectangle bounds = selected[0].Bounds;
            for (int i = 1; i < selected.Count; i++) bounds = Rectangle.Union(bounds, selected[i].Bounds);
            return bounds;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            mouse = e.Location;
            if(reading || inline!=null){
                if(ButtonAt(mouse)=="back"){StopText();return;}
                if(inline==null)return;
                if(ButtonAt(mouse)=="copy"){inline.Copy();Invalidate();return;}
                if(e.Button==MouseButtons.Right)inline.Menu(this,mouse,Invalidate,StopText,ReadText);
                else if(e.Button==MouseButtons.Left && View(area).Contains(mouse)){
                    Capture=true;
                    inline.Select(View(area),mouse,(ModifierKeys&Keys.Shift)!=0,e.Clicks==2);Invalidate();
                }
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                if (draft != null) draft = null;
                else if (picking) picking = false;
                else if (selected.Count > 0) selected.Clear();
                else if (tool != "") tool = "";
                else if (!area.IsEmpty) { area = Rectangle.Empty; Rebuild(); if (live) Detect(); }
                else { Close(); return; }
                drag = "";
                scaleStart = null;
                lasso.Clear();
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            controlRequest++;
            string button = ButtonAt(mouse);
            if (button != null) { RunCommand(button); return; }
            if (picking) { CopyColor(); return; }
            anchor = last = Pixel(mouse);
            previous = area;
            handle = GripAt(mouse);
            moving = false;
            if (handle >= 0) drag = "size";
            else if (!View(area).Contains(mouse) || area.IsEmpty)
            {
                if (!canvas.Contains(mouse)) return;
                drag = "crop";
                area = Rectangle.Empty;
                selected.Clear();
                draft = null;
                Rebuild();
            }
            else if (tool == "select" || tool == "lasso")
            {
                if (selected.Count > 0)
                {
                    scaleBounds = SelectionBounds();
                    Rectangle bounds = View(scaleBounds);
                    if (Math.Abs(bounds.Right + 4 - mouse.X) <= 6 && Math.Abs(bounds.Bottom + 4 - mouse.Y) <= 6)
                    {
                        drag = "scale";
                        return;
                    }
                }
                Mark hit = Hit(anchor);
                if (hit == null)
                {
                    if ((ModifierKeys & Keys.Control) == 0) selected.Clear();
                    lasso.Clear();
                    lasso.Add(anchor);
                    drag = "lasso";
                }
                else
                {
                    if (e.Clicks == 2 && hit.Kind == "text") { EditText(hit, false); return; }
                    if ((ModifierKeys & Keys.Control) == 0 && !selected.Contains(hit)) selected.Clear();
                    if (!selected.Contains(hit)) selected.Add(hit);
                    else if ((ModifierKeys & Keys.Control) != 0) selected.Remove(hit);
                    drag = "object";
                }
            }
            else if (tool == "")
            {
                if (e.Clicks == 2)
                {
                    Mark hit = Hit(anchor);
                    if (hit != null && hit.Kind == "text") EditText(hit, false);
                    else Complete("copy");
                    return;
                }
                drag = "move";
            }
            else
            {
                if (tool == "poly" && draft != null)
                {
                    draft.Points.Add(anchor);
                    if (e.Clicks == 2) CommitMark();
                    return;
                }
                draft = StyleForTool().Copy();
                draft.Points = new List<Point> { anchor };
                if (tool == "text") { EditText(draft, true); return; }
                if (tool == "number" || tool == "letter")
                {
                    draft.Text = tool == "letter" ? ((char)('A' + letters++ % 26)).ToString() : (sequence++).ToString();
                    CommitMark();
                }
                else if (tool == "poly") draft.Points.Add(anchor);
                else drag = "draw";
            }
            Invalidate();
        }

        void CommitMark()
        {
            layer.Record();
            layer.Items.Add(draft);
            recent = draft;
            recentTool = tool;
            draft = null;
            Rebuild();
        }

        Mark RecentMark()
        {
            if (recent == null || !layer.Items.Contains(recent) || draft != null) return null;
            if (tool != "" && tool != "select" && tool != "lasso" && recentTool != tool) return null;
            return recent;
        }

        void EditText(Mark item, bool add)
        {
            draft = null;
            using (TextBox input = new TextBox { Multiline = true, Text = item.Text, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical })
            {
                if (!Prompt(add ? "添加文字" : "修改文字", input) || string.IsNullOrWhiteSpace(input.Text)) return;
                layer.Record();
                item.Text = input.Text;
                if (add)
                {
                    layer.Items.Add(item);
                    recent = item;
                    recentTool = tool;
                }
                Rebuild();
            }
        }

        void ResizeArea(int x, int y, int width, int height, bool byHeight = false, bool moving = false)
        {
            width = Math.Min(source.Width, Math.Max(1, width));
            height = Math.Min(source.Height, Math.Max(1, height));
            if (ratio > 0 && !moving)
            {
                if (byHeight) width = Math.Max(1,(int)Math.Round(height * ratio));
                if (!byHeight || width > source.Width)
                {
                    width = Math.Min(width, source.Width);
                    height = Math.Max(1,(int)Math.Round(width / ratio));
                    if (height > source.Height)
                    {
                        height = source.Height;
                        width = Math.Max(1,(int)Math.Round(height * ratio));
                    }
                }
            }
            area = new Rectangle(Math.Max(0, Math.Min(source.Width - width, x)), Math.Max(0, Math.Min(source.Height - height, y)), width, height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if(reading || inline!=null){
                Cursor=ButtonAt(mouse)!=null?Cursors.Hand:reading?Cursors.WaitCursor:Cursors.IBeam;
                if(inline!=null && e.Button==MouseButtons.Left && Capture && ButtonAt(mouse)==null){
                    inline.Select(View(area),mouse,true);Invalidate();
                }
                return;
            }
            Point p = Pixel(mouse);
            int dx = p.X - anchor.X, dy = p.Y - anchor.Y;
            if (drag == "")
            {
                string id = ButtonAt(mouse);
                if (hover != id)
                {
                    hover = id;
                    if (tip == null) tip = new ToolTip { InitialDelay = 320, ReshowDelay = 120 };
                    tip.SetToolTip(this, id == null ? "" : (labels[id]+"  "+LocalKey.Hint(id)).TrimEnd());
                    Invalidate();
                }
                int grip = GripAt(mouse);
                Cursor = id != null ? Cursors.Hand : grip >= 0 ?
                    new [] { Cursors.SizeNWSE, Cursors.SizeNS, Cursors.SizeNESW, Cursors.SizeWE }[grip % 4] :
                    !area.IsEmpty && tool == "" && View(area).Contains(mouse) ? Cursors.SizeAll : Cursors.Cross;
                if (area.IsEmpty && live) Detect();
                if (draft != null && tool == "poly") draft.Points[draft.Points.Count - 1] = p;
                if (area.IsEmpty || picking || draft != null) Invalidate();
                return;
            }
            if (p == last) return;
            if (drag == "crop" || drag == "size" || drag == "move")
            {
                if (drag == "crop") ResizeArea(Math.Min(p.X, anchor.X), Math.Min(p.Y, anchor.Y), Math.Abs(dx), Math.Abs(dy));
                else if (drag == "move") ResizeArea(previous.X + dx, previous.Y + dy, previous.Width, previous.Height, moving:true);
                else
                {
                    int left = previous.Left, top = previous.Top, right = previous.Right, bottom = previous.Bottom;
                    if (handle == 0 || handle >= 6) left = Math.Min(right - 1, p.X);
                    if (handle <= 2) top = Math.Min(bottom - 1, p.Y);
                    if (handle >= 2 && handle <= 4) right = Math.Max(left + 1, p.X);
                    if (handle >= 4 && handle <= 6) bottom = Math.Max(top + 1, p.Y);
                    ResizeArea(left, top, right - left, bottom - top, handle == 1 || handle == 5);
                }
                Rebuild();
            }
            else if (drag == "draw" && draft != null)
            {
                if (draft.Shape == 2 || (ModifierKeys & Keys.Shift) != 0 && !draft.Freehand)
                {
                    int side = Math.Min(Math.Abs(dx), Math.Abs(dy));
                    p = new Point(anchor.X + Math.Sign(dx) * side, anchor.Y + Math.Sign(dy) * side);
                }
                if (draft.Freehand || draft.Points.Count == 1)
                    draft.Points.Add(p);
                else draft.Points[1] = p;
            }
            else if (drag == "lasso") lasso.Add(p);
            else if (drag == "object" || drag == "scale")
            {
                if (!moving)
                {
                    layer.Record();
                    if (drag == "scale") scaleStart = selected.ConvertAll(m => m.Copy());
                    else if ((ModifierKeys & Keys.Alt) != 0)
                    {
                        List<Mark> clones = selected.ConvertAll(m => m.Copy());
                        layer.Items.AddRange(clones);
                        selected.Clear();
                        selected.AddRange(clones);
                    }
                }
                for (int n = 0; n < selected.Count; n++)
                {
                    Mark m = selected[n];
                    if (drag == "object") m.Move(p.X - last.X, p.Y - last.Y);
                    else
                    {
                        Mark initial = scaleStart[n];
                        Rectangle before = initial.Bounds;
                        float sx = Math.Max(1f, scaleBounds.Width + dx) / scaleBounds.Width;
                        float sy = Math.Max(1f, scaleBounds.Height + dy) / scaleBounds.Height;
                        int left = scaleBounds.Left + (int)Math.Round((before.Left - scaleBounds.Left) * sx);
                        int top = scaleBounds.Top + (int)Math.Round((before.Top - scaleBounds.Top) * sy);
                        if (initial.Angle % 180 != 0 || initial.Shape == 2 || m.Kind == "number" || m.Kind == "text")
                            sx = sy = Math.Abs(dx) >= Math.Abs(dy) ? sx : sy;
                        m.FontSize = Math.Min(256, Math.Max(6, (int)Math.Round(initial.FontSize * sy)));
                        for (int i = 0; i < m.Points.Count; i++)
                            m.Points[i] = new Point((int)Math.Round((initial.Points[i].X - before.Left) * sx),
                                (int)Math.Round((initial.Points[i].Y - before.Top) * sy));
                        Rectangle after = m.Bounds;
                        m.Move(left - after.Left, top - after.Top);
                    }
                }
                Rebuild();
            }
            moving = true;
            last = p;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(inline!=null){Capture=false;return;}
            if (e.Button != MouseButtons.Left || drag == "") return;
            if (Pixel(e.Location) != last) OnMouseMove(e);
            string operation = drag;
            drag = "";
            scaleStart = null;
            if (operation == "crop")
            {
                if (!moving && live && windows.Count > 0) area = windows[level];
                if (area.Width <= 0 || area.Height <= 0) { area = previous; Rebuild(); return; }
                if(live){
                    switch(mode){
                        case "extract":ReadText();return;
                        case "ocr":case "scroll":case "table":case "code":case "quick":case "pin":
                        case "copy":case "file":case "both":case "print":case "share":case "save":case "send":
                            Complete(mode);return;
                    }
                }
                Rebuild();
            }
            if (operation == "draw" && draft != null) CommitMark();
            if (operation == "lasso" && lasso.Count > 2)
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddPolygon(lasso.ToArray());
                    foreach (Mark m in layer.Items)
                    {
                        Rectangle r = m.Bounds;
                        if (path.IsVisible(r.X + r.Width / 2, r.Y + r.Height / 2) && !selected.Contains(m)) selected.Add(m);
                    }
                }
            }
            lasso.Clear();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(reading || inline!=null)return;
            int step = Math.Sign(e.Delta);
            if (picking || (ModifierKeys & Keys.Control) != 0 && area.IsEmpty)
                lensZoom = Math.Max(3, Math.Min(21, lensZoom + 2 * step));
            else if (area.IsEmpty && windows.Count > 0)
            {
                if (step < 0 && level == windows.Count - 1 && controlWindow != IntPtr.Zero && drag == "")
                    QueryControls(new WeakReference(this), controlWindow, mouse, desktop, windows[level], controlRequest);
                else
                {
                    controlRequest++;
                    level = Math.Max(0, Math.Min(windows.Count - 1, level - step));
                }
            }
            else if (selected.Count>0 || (tool!="" && tool!="select" && tool!="lasso") || RecentMark()!=null)
            {
                int clicks=step*Math.Max(1,Math.Abs(e.Delta)/SystemInformation.MouseWheelScrollDelta);
                bool opacity=(ModifierKeys & Keys.Shift)!=0;
                ChangeStyle(m=>{
                    if(opacity)m.Opacity=Math.Max(15,Math.Min(255,m.Opacity+clicks*15));
                    else if(m.Kind=="text" || m.Kind=="number")m.FontSize=Math.Max(6,Math.Min(256,m.FontSize+clicks));
                    else m.Width=Math.Max(1,Math.Min(36,m.Width+clicks));
                });
            }
            Invalidate();
        }

        void CopyColor()
        {
            if (!canvas.Contains(mouse)) return;
            try { Clipboard.SetText(FormatColor(Sample(), ColorMode)); Close(); }
            catch (System.Runtime.InteropServices.ExternalException) { MessageBox.Show(this, "剪贴板被占用，请稍后重试。", "轻截"); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if(reading || inline!=null){
                if(key==Keys.Escape){StopText();return true;}
                if(inline!=null && inline.Key(key)){Invalidate();return true;}
                return base.ProcessCmdKey(ref msg,key);
            }
            if (key == Keys.Escape) { Close(); return true; }
            if (drag != "") return true;
            var action=LocalKey.Find(key,1);
            if(action!=null){
                if(action.Default==Keys.None || action.Id=="pin" || action.Id=="save"){
                    if(area.IsEmpty)return true;
                    switch(action.Id){
                        case "table":case "code":case "file":case "both":case "quick":
                        case "print":case "send":case "share": Complete(action.Id);break;
                        case "scroll":if(live)Complete("scroll");break;
                        default:RunCommand(action.Id);break;
                    }
                    return true;
                }
                key=action.Default;
            }else if(Array.Exists(LocalKey.All,x=>(x.Scope&1)!=0 && x.Default==key))return true;
            if (key == Keys.C) { CopyColor(); return true; }
            if (key == Keys.F) { ColorMode = (ColorMode + 1) % 4; Invalidate(); return true; }
            if (key == Keys.L) { ShowLens = !ShowLens; Invalidate(); return true; }
            if (key == Keys.I) { picking = !picking; Invalidate(); return true; }
            if (key == Keys.F5 && live)
            {
                Hide();
                try { DwmFlush(); Freeze(); Rebuild(); }
                finally { Show(); Activate(); }
                return true;
            }
            if (key == Keys.Oemcomma || key == Keys.OemPeriod)
            {
                if(mode!="snip" || (!live && frozen==null))return true;
                int next = historyIndex + (key == Keys.Oemcomma ? 1 : -1);
                if(next==-1 && frozen!=null){
                    source.Dispose();source=frozen;frozen=null;
                    layer=frozenLayer;frozenLayer=null;
                    historyIndex=-1;live=true;radius=frozenRadius;ratio=frozenRatio;
                    Choose("");LayoutImage();area=frozenArea;Rebuild();return true;
                }
                if (next < 0) return true;
                Bitmap image = History.Load(next);
                if (image == null) return true;
                if(live){
                    frozen=source;frozenLayer=layer;frozenArea=area;frozenRadius=radius;frozenRatio=ratio;
                }else source.Dispose();
                source = image;
                live = board = false;
                layer = new DrawingLayer();
                historyIndex = next;
                radius = 0;
                ratio = 0;
                Choose("");
                LayoutImage();
                Rebuild();
                return true;
            }
            Keys code = key & Keys.KeyCode;
            if (code == Keys.Left || code == Keys.Right || code == Keys.Up || code == Keys.Down)
            {
                int x = code == Keys.Left ? -1 : code == Keys.Right ? 1 : 0;
                int y = code == Keys.Up ? -1 : code == Keys.Down ? 1 : 0;
                if (picking || area.IsEmpty)
                {
                    mouse.Offset(x, y);
                    Cursor.Position = PointToScreen(mouse);
                }
                else if (selected.Count != 0)
                {
                    layer.Record();
                    foreach (Mark m in selected) m.Move(x, y);
                }
                else if ((key & Keys.Shift) != 0) ResizeArea(area.X, area.Y, area.Width + x, area.Height + y, y != 0);
                else ResizeArea(area.X + x, area.Y + y, area.Width, area.Height, moving:true);
                Rebuild();
                return true;
            }
            if (area.IsEmpty) return base.ProcessCmdKey(ref msg, key);
            switch (key)
            {
                case Keys.Enter:
                    if (draft != null && tool == "poly") CommitMark(); else Complete("copy");
                    break;
                case Keys.Control | Keys.C:
                    Complete("copy");
                    break;
                case Keys.Control | Keys.Shift | Keys.C:
                    copies.Clear();
                    copies.AddRange(selected.ConvertAll(m => m.Copy()));
                    break;
                case Keys.Control | Keys.A:
                    draft = null;
                    tool = "select";
                    selected.Clear();
                    selected.AddRange(layer.Items);
                    Invalidate();
                    break;
                case Keys.Control | Keys.D:
                case Keys.Control | Keys.V:
                case Keys.Control | Keys.Shift | Keys.V:
                    List<Mark> originals = key == (Keys.Control | Keys.D) ? selected : copies;
                    if (originals.Count == 0) break;
                    List<Mark> clones = originals.ConvertAll(m => m.Copy());
                    draft = null;
                    layer.Record();
                    selected.Clear();
                    foreach (Mark clone in clones) { clone.Move(12,12); layer.Items.Add(clone); selected.Add(clone); }
                    tool = "select";
                    Rebuild();
                    break;
                case Keys.OemOpenBrackets: RotateSelection(-15); break;
                case Keys.OemCloseBrackets: RotateSelection(15); break;
                case Keys.Delete:
                    if (selected.Count == 0) break;
                    layer.Record();
                    layer.Items.RemoveAll(m => selected.Contains(m));
                    selected.Clear();
                    Rebuild();
                    break;
                case Keys.Control | Keys.Z: RunCommand("undo"); break;
                case Keys.Control | Keys.Shift | Keys.Z:
                case Keys.Control | Keys.Y: RunCommand("redo"); break;
                case Keys.R: Choose("rect"); break;
                case Keys.E: Choose("ellipse"); break;
                case Keys.A: Choose("arrow"); break;
                case Keys.P: Choose("pen"); break;
                case Keys.T: Choose("text"); break;
                case Keys.N: Choose("number"); break;
                case Keys.M: Choose("mosaic"); break;
                case Keys.V: Choose("select"); break;
                case Keys.Space: Choose(""); break;
                default: return base.ProcessCmdKey(ref msg, key);
            }
            return true;
        }
    }
}
