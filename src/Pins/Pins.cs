using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class Pins : IDisposable
    {
        internal readonly List<Pin> Items = new List<Pin>();
        internal readonly Action<string, Bitmap> Output;
        internal readonly Action<string> Notify;
        bool disposed;
        int serial;
        [System.Runtime.InteropServices.DllImport("user32")] static extern uint GetClipboardSequenceNumber();
        uint copySequence;
        Point? copyOrigin;
        internal void RememberCopy(Point? origin)
        {
            copySequence=GetClipboardSequenceNumber();
            copyOrigin=origin;
        }

        public Pins(Action<string, Bitmap> output, Action<string> notify)
        {
            Output = output;
            Notify = notify;
        }

        public void Add(Bitmap owned,Point? origin=null) { Show(new Pin(this,owned,origin:origin)); }

        public void Note(string content)
        {
            var note = new PinNote(content);
            Show(new Pin(this, note.Render(), note));
        }

        void Show(Pin pin)
        {
            if (disposed) { pin.Dispose(); return; }
            pin.Text = "贴图 " + (++serial);
            Items.Add(pin);
            pin.FormClosed += delegate { Items.Remove(pin); };
            pin.Show();
        }

        public void Paste()
        {
            try {
                var data=Clipboard.GetDataObject();
                Paste(data,copySequence!=0 && copySequence==GetClipboardSequenceNumber()?copyOrigin:null);
            }
            catch (System.Runtime.InteropServices.ExternalException) { Notify("剪贴板正忙，请重试"); }
        }

        internal void Paste(IDataObject data,Point? origin=null)
        {
            try
            {
                if (data == null) { Notify("剪贴板为空"); return; }
                var files = data.GetData(DataFormats.FileDrop, false) as string[];
                if (files != null && files.Length > 0)
                {
                    foreach (var file in files)
                    {
                        try
                        {
                            if (new Uri(file).IsUnc || new DriveInfo(Path.GetPathRoot(file)).DriveType == DriveType.Network)
                            {
                                Notify("请先将网络图片保存到本地");
                                continue;
                            }
                            using (var stream = File.OpenRead(file)) ReadImage(stream,origin);
                        }
                        catch (Exception) { Notify("无法读取图片 " + Path.GetFileName(file)); }
                    }
                    return;
                }
                foreach (string format in new[] { "GIF", "image/gif", "PNG", "image/png", "image/jpeg" })
                {
                    var value = data.GetData(format, false);
                    var stream = value as Stream;
                    if (stream == null && !(value is byte[])) continue;
                    try
                    {
                        if (stream != null)
                        {
                            if (stream.CanSeek) stream.Position = 0;
                            ReadImage(stream, origin);
                        }
                        else using (var bytes = new MemoryStream((byte[])value, false)) ReadImage(bytes, origin);
                        return;
                    }
                    catch (ArgumentException) { continue; }
                    catch (IOException) { continue; }
                }
                var image = data.GetData(DataFormats.Bitmap) as Bitmap;
                if (image != null) { Add((Bitmap)image.Clone(),origin); return; }
                var html = data.GetData(DataFormats.Html, false) as string;
                var text = data.GetData(DataFormats.UnicodeText) as string ?? data.GetData(DataFormats.Text) as string;
                if (!string.IsNullOrWhiteSpace(html))
                {
                    string address;
                    var note = PinNote.FromHtml(html, out address);
                    if (note != null) { Show(new Pin(this, note.Render(), note)); return; }
                    if (address.Length > 0)
                    {
                        Uri uri;
                        if (Uri.TryCreate(address, UriKind.Absolute, out uri) && uri.UserInfo.Length == 0 && (uri.Scheme == "https" || uri.Scheme == "http"))
                        {
                            if (MessageBox.Show("此图片需要联网读取。是否向以下地址请求图片？\r\n\r\n" +
                                uri.AbsoluteUri, "加载网页图片", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                                MessageBoxDefaultButton.Button2) == DialogResult.Yes) Download(uri);
                            return;
                        }
                        if (Regex.IsMatch(address, @"(?i)^data:image/(gif|png|jpe?g|bmp);base64,") && address.Length <= 45 * 1024 * 1024)
                        {
                            using (var bytes = new MemoryStream(Convert.FromBase64String(address.Substring(address.IndexOf(',') + 1))))
                                ReadImage(bytes,origin);
                            return;
                        }
                    }
                }
                if (!string.IsNullOrWhiteSpace(text)) Note(text);
                else Notify("请复制图片、图片文件、文字或颜色值后再贴图");
            }
            catch (Exception) { Notify("无法读取贴图，内容格式不支持或数据已损坏"); }
        }

        async void Download(Uri uri)
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.AllowAutoRedirect = false;
                using (var response = (HttpWebResponse)await request.GetResponseAsync())
                using (var stream = response.GetResponseStream())
                using (var memory = new MemoryStream())
                {
                    byte[] buffer = new byte[32768];
                    int read;
                    while (!disposed && (read = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        if (memory.Length + read > 32 * 1024 * 1024) { Notify("图片超过 32 MB，请先下载到本地"); return; }
                        memory.Write(buffer, 0, read);
                    }
                    if (!disposed) { memory.Position = 0; ReadImage(memory); }
                }
            }
            catch (Exception) { if (!disposed) Notify("网页图片读取失败，请复制图片本身或本地文件"); }
        }

        void ReadImage(Stream stream,Point? origin=null)
        {
            var bytes = new MemoryStream();
            try
            {
                stream.CopyTo(bytes);
                bytes.Position = 0;
                var bitmap = (Bitmap)Image.FromStream(bytes, false, true);
                if (ImageAnimator.CanAnimate(bitmap))
                {
                    Show(new Pin(this, bitmap, null, bytes, origin));
                    bytes = null;
                }
                else using (bitmap) Add(new Bitmap(bitmap),origin);
            }
            finally { if (bytes != null) bytes.Dispose(); }
        }

        public void Toggle()
        {
            if (Items.Any(p => p.Visible)) HideAll();
            else foreach (var p in Items) p.Show();
        }

        public void HideAll() { foreach (var p in Items) p.Hide(); }
        public void RestoreMouse() { foreach (var p in Items) p.Pass(false); }

        public void FillMenu(ToolStripMenuItem parent)
        {
            var menu = parent.DropDownItems;
            while (menu.Count > 0) menu[0].Dispose();
            menu.Add("显示全部", null, delegate { foreach (var p in Items) p.Show(); });
            menu.Add("隐藏全部", null, delegate { HideAll(); });
            menu.Add("全部移到当前桌面", null, delegate {
                var reference = Pin.GetForegroundWindow();
                foreach (var p in Items) p.MoveHere(reference, false);
            });
            menu.Add("全部鼠标穿透", null, delegate { foreach (var p in Items) p.Pass(true); });
            menu.Add("恢复鼠标操作", null, delegate { RestoreMouse(); });
            menu.Add(new ToolStripSeparator());
            foreach (var pin in Items)
            {
                var item = new ToolStripMenuItem(pin.Text + "   " + pin.Description) { Checked = pin.Visible };
                item.DropDownItems.Add(pin.Visible ? "隐藏" : "显示", null, delegate { pin.Visible = !pin.Visible; });
                item.DropDownItems.Add("移到当前桌面", null, delegate { pin.MoveHere(Pin.GetForegroundWindow(), false); });
                item.DropDownItems.Add("恢复交互并定位", null, delegate { pin.Pass(false); pin.MoveHere(Pin.GetForegroundWindow(), true); });
                item.DropDownItems.Add("关闭", null, delegate { pin.Close(); });
                menu.Add(item);
            }
            menu.Add("关闭全部贴图", null, delegate {
                if (Items.Count > 0 && MessageBox.Show("关闭后无法恢复，确定关闭全部贴图？", "关闭贴图",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK)
                    foreach (var p in Items.ToArray()) p.Close();
            });
        }

        internal void Select(Pin current, bool control)
        {
            if (control) current.Selected = !current.Selected;
            else if (!current.Selected) foreach (var p in Items) p.Selected = false;
        }

        internal IEnumerable<Pin> Targets(Pin current)
        {
            bool multi=current.Selected;
            return Items.Where(p => p == current || (multi && p.Selected && p.Visible));
        }

        internal Point Snap(Pin current, Point proposed)
        {
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int x = proposed.X+Pin.MarginSize, y = proposed.Y+Pin.MarginSize;
            var size=current.Picture.Size;
            if (Settings.Get("snap", "1") != "1" || (Control.ModifierKeys & Keys.Alt) != 0) return proposed;
            if (Math.Abs(x - area.Left) <= 8) x = area.Left;
            if (Math.Abs(y - area.Top) <= 8) y = area.Top;
            if (Math.Abs(x + size.Width - area.Right) <= 8) x = area.Right - size.Width;
            if (Math.Abs(y + size.Height - area.Bottom) <= 8) y = area.Bottom - size.Height;
            foreach (var p in Items)
            {
                if (!p.Visible || p == current || (current.Selected && p.Selected)) continue;
                var bounds=p.Picture;
                bounds.Offset(p.Location);
                if (y + size.Height >= bounds.Top - 8 && y <= bounds.Bottom + 8)
                {
                    if (Math.Abs(bounds.Left - x - size.Width) <= 8) x = bounds.Left - size.Width;
                    if (Math.Abs(bounds.Right - x) <= 8) x = bounds.Right;
                }
                if (x + size.Width >= bounds.Left - 8 && x <= bounds.Right + 8)
                {
                    if (Math.Abs(bounds.Top - y - size.Height) <= 8) y = bounds.Top - size.Height;
                    if (Math.Abs(bounds.Bottom - y) <= 8) y = bounds.Bottom;
                }
            }
            return new Point(x-Pin.MarginSize, y-Pin.MarginSize);
        }

        public void Dispose()
        {
            disposed = true;
            foreach (var p in Items.ToArray()) p.Close();
        }
    }
}
