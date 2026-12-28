using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnapLite
{
    internal static partial class Recognition
    {
        public static Action<string> PinText;

        public static async void Start(Bitmap image, string mode, Action<string> notify)
        {
            bool paddle = Settings.Get("ocrEngine", "windows") == "paddle";
            string language = Settings.Get("ocrLanguage", "auto");
            try
            {
                string text;
                string source;
                if (mode == "code")
                {
                    text = await Task.Run(() => Scan(image));
                    source = "二维码与条形码";
                }
                else
                {
                    var page = await Task.Run(() => Extract(image, language, paddle));
                    if (!string.IsNullOrEmpty(page.Error)) { notify(page.Error); return; }
                    text = page.Format(mode == "table");
                    source = page.Source;
                }
                if (string.IsNullOrWhiteSpace(text))
                {
                    notify(mode == "code" ? "未发现可读的码，请框入完整边缘。" : "未发现文字。请放大选区，或检查识别语言。");
                    return;
                }
                if (mode == "ocr" || mode == "table")
                {
                    if (mode == "table" && !text.Contains("\t"))
                    {
                        notify("未找到分列，请框选对齐的表格，或使用提取文字。");
                        return;
                    }
                    CopyText(text, mode == "table", notify);
                    return;
                }
                var panel = new RecognitionPanel(text, source);
                Bitmap original = image;
                panel.FormClosed += delegate { original.Dispose(); };
                panel.Retry.Click += delegate {
                    Start(new Bitmap(original), mode, notify);
                    panel.Close();
                };
                panel.Copy.Click += delegate { CopyText(panel.Editor.Text, false, notify); };
                panel.Note.Click += delegate {
                    if (!string.IsNullOrWhiteSpace(panel.Editor.Text)) PinText(panel.Editor.Text);
                };
                panel.Show();
                image = null;
            }
            catch (Exception) { notify(mode == "code" ? "无法扫码，请检查 zxing.dll。" : paddle ? PaddleError : WindowsError); }
            finally { if (image != null) image.Dispose(); }
        }

        static void CopyText(string text, bool table, Action<string> notify)
        {
            if (string.IsNullOrWhiteSpace(text)) { notify("没有可复制的内容。"); return; }
            try
            {
                Clipboard.SetText(text);
                notify(table ? "表格已复制，可粘贴到 Excel。" : "文字已复制。");
            }
            catch (System.Runtime.InteropServices.ExternalException) { notify("剪贴板正在使用，请稍后重试。"); }
        }
    }

    internal sealed class RecognitionPanel : Form
    {
        public readonly TextBox Editor;
        public readonly Button Copy, Note, Retry;

        public RecognitionPanel(string text, string source)
        {
            Ui.Style(this);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "扫码结果  ·  轻截";

            ClientSize = new Size(540, 245);
            MinimumSize = new Size(556, 282);
            int bottom = ClientSize.Height;
            var label = new Label { Text = source, ForeColor = Ui.Highlight, TextAlign = ContentAlignment.MiddleLeft };
            label.SetBounds(18, 10, 208, 34);
            var stay = new CheckBox { Text = "置顶", Anchor = AnchorStyles.Right | AnchorStyles.Top };
            stay.SetBounds(457, 10, 66, 34);
            stay.CheckedChanged += delegate { TopMost = stay.Checked; };

            var border = new Panel { BackColor = Ui.Line, Padding = new Padding(1), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            border.SetBounds(16, 54, 508, bottom - 120);
            var paper = new Panel { BackColor = Ui.Surface, Dock = DockStyle.Fill, Padding = new Padding(12) };
            Editor = new TextBox {
                Multiline = true, AcceptsTab = true, AcceptsReturn = true, MaxLength = 0, ScrollBars = ScrollBars.Vertical,
                BackColor = Ui.Surface, ForeColor = Ui.Ink, BorderStyle = BorderStyle.None, Text = text,
                AccessibleName = "识别结果", Dock = DockStyle.Fill, Font = new Font(Font.FontFamily, 11)
            };
            Editor.Disposed += delegate { Editor.Font.Dispose(); };
            Editor.Enter += delegate { border.BackColor = Ui.Accent; };
            Editor.Leave += delegate { border.BackColor = Ui.Line; };
            Editor.KeyDown += (s,e) => {
                if (e.Control && e.KeyCode == Keys.A) { Editor.SelectAll(); e.SuppressKeyPress = true; }
            };
            paper.Controls.Add(Editor);
            border.Controls.Add(paper);
            Controls.AddRange(new Control[] { border, label, stay });

            {
                var open = Ui.Button("打开网址");
                open.SetBounds(338, 10, 98, 34);
                open.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                open.Visible = Recognition.IsWebLink(text);
                Editor.TextChanged += delegate { open.Visible = Recognition.IsWebLink(Editor.Text); };
                open.Click += delegate {
                    if (!Recognition.IsWebLink(Editor.Text)) return;
                    try { Process.Start(new ProcessStartInfo(new Uri(Editor.Text).AbsoluteUri) { UseShellExecute = true }); }
                    catch (Exception) { MessageBox.Show(this, "无法打开浏览器，请复制网址。", Text); }
                };
                Controls.Add(open);
            }
            Retry = Ui.Button("重新扫码");
            Copy = Ui.Button("复制全部", true);
            Note = Ui.Button("转为便签");
            Retry.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            Note.Anchor = Copy.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            Retry.SetBounds(16, bottom - 52, 96, 36);
            Note.SetBounds(305, bottom - 52, 98, 36);
            Copy.SetBounds(412, bottom - 52, 112, 36);
            var count = new Label { TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ui.Muted, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            count.SetBounds(126, bottom - 52, 165, 36);
            count.Text = Editor.TextLength + " 字";
            Editor.TextChanged += delegate { count.Text = Editor.TextLength + " 字"; };
            Controls.AddRange(new Control[] { Retry, Note, Copy, count });
            Shown += delegate { Editor.Focus(); Editor.Select(0, 0); };
            KeyPreview = true;
            KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

    }
}
