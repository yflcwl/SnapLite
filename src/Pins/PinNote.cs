using System;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed partial class PinNote : IDisposable
    {
        public string Content;
        public Font Font;
        public Color Ink = Ui.Ink, Paper = Ui.Surface;
        public bool Swatch;

        public PinNote(string text)
        {
            Content = text;
            Color value;
            Swatch = TryColor(text, out value);
            Font = new Font(Swatch ? "Consolas" : "Microsoft YaHei UI", Swatch ? 16 : 12);
            if (Swatch) SetSwatch(value);
        }

        void SetSwatch(Color value)
        {
            Paper = value;
            Ink = value.R * 299 + value.G * 587 + value.B * 114 > 145000 ? Color.Black : Color.White;
        }

        public static bool TryColor(string text, out Color value)
        {
            value = Color.Empty;
            text = text.Trim();
            if (Regex.IsMatch(text, "^#([a-fA-F0-9]{6}|[a-fA-F0-9]{3})$"))
            {
                value = ColorTranslator.FromHtml(text);
                return true;
            }
            var match = Regex.Match(text, @"^(rgb|hsl|hsv)\(\s*([0-9]{1,3})\s*,\s*([0-9]{1,3})(%?)\s*,\s*([0-9]{1,3})(%?)\s*\)$", RegexOptions.IgnoreCase);
            if (!match.Success) return false;
            string model = match.Groups[1].Value.ToLowerInvariant();
            int a = int.Parse(match.Groups[2].Value), b = int.Parse(match.Groups[3].Value), c = int.Parse(match.Groups[5].Value);
            if (model == "rgb")
            {
                if (a > 255 || b > 255 || c > 255 || text.Contains("%")) return false;
                value = Color.FromArgb(a, b, c);
                return true;
            }
            if (a > 360 || b > 100 || c > 100 || text.Count(ch => ch == '%') != 2) return false;
            double h = a % 360 / 60.0, s = b / 100.0, l = c / 100.0;
            double chroma = model == "hsl" ? (1 - Math.Abs(2 * l - 1)) * s : l * s;
            double offset = model == "hsl" ? l - chroma / 2 : l - chroma;
            int hi = (int)Math.Round((chroma + offset) * 255), lo = (int)Math.Round(offset * 255);
            int mid = (int)Math.Round((chroma * (1 - Math.Abs(h % 2 - 1)) + offset) * 255);
            switch ((int)h)
            {
                case 0: value = Color.FromArgb(hi, mid, lo); break;
                case 1: value = Color.FromArgb(mid, hi, lo); break;
                case 2: value = Color.FromArgb(lo, hi, mid); break;
                case 3: value = Color.FromArgb(lo, mid, hi); break;
                case 4: value = Color.FromArgb(mid, lo, hi); break;
                default: value = Color.FromArgb(hi, lo, mid); break;
            }
            return true;
        }

        public static string HtmlText(string html)
        {
            string address;
            using (var note = FromHtml(html, out address)) return note == null ? "" : note.Content;
        }

        public Bitmap Render()
        {
            const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
            Size s;
            if (runs != null)
            {
                using (var measure = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(measure)) s = Layout(g, false);
            }
            else s = TextRenderer.MeasureText(Content, Font, new Size(640, 8192), flags);
            var image = new Bitmap(Math.Max(212, Math.Min(640, s.Width) + 40), Math.Max(Swatch ? 116 : 80, Math.Min(8192, s.Height) + 36));
            using (var g = Graphics.FromImage(image))
            {
                g.Clear(Paper);
                using (var edge = new SolidBrush(Ui.Accent))
                    if (!Swatch) g.FillRectangle(edge, 0, 0, 4, image.Height);
                if (runs != null) Layout(g, true);
                else TextRenderer.DrawText(g, Content, Font, new Rectangle(20, Swatch ? (image.Height - s.Height) / 2 : 18, image.Width - 40, image.Height - 18), Ink, flags);
            }
            return image;
        }

        public bool Edit(Form owner)
        {
            using (var dialog = new Form { Text = Swatch ? "编辑颜色卡片" : "编辑便签", TopMost = true, ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false, MinimizeBox = false })
            {
                Ui.Style(dialog);
                dialog.ClientSize = new Size(460, 290);
                var input = new TextBox { Multiline = true, AcceptsReturn = true, Font = Font, Text = Content,
                    ForeColor = Ink, BackColor = Paper, ScrollBars = ScrollBars.Vertical, Bounds = new Rectangle(16, 16, 428, 204) };
                dialog.Controls.Add(input);
                bool swatch = Swatch;
                var font = Ui.Button("字体");
                font.Click += delegate {
                    using (var picker = new FontDialog { Font = input.Font, MaxSize = 120, MinSize = 6 })
                        if (picker.ShowDialog(dialog) == DialogResult.OK) input.Font = picker.Font;
                };
                var ink = Ui.Button("文字颜色");
                var paper = Ui.Button(Swatch ? "色值" : "背景");
                foreach (Button button in new[] { ink, paper })
                    button.Click += delegate {
                        using (var picker = new ColorDialog { Color = button == ink ? input.ForeColor : input.BackColor, FullOpen = true })
                        {
                            if (picker.ShowDialog(dialog) != DialogResult.OK) return;
                            if (button == ink) input.ForeColor = picker.Color;
                            else
                            {
                                input.BackColor = picker.Color;
                                if (swatch) input.Text = "#" + (picker.Color.ToArgb() & 0xffffff).ToString("X6");
                            }
                        }
                    };
                var done = Ui.Button("完成", true);
                done.DialogResult = DialogResult.OK;
                var cancel = Ui.Button("取消");
                cancel.DialogResult = DialogResult.Cancel;
                dialog.CancelButton = cancel;
                int x = 16;
                foreach (Button button in new[] { font, ink, paper, cancel, done })
                {
                    button.Bounds = new Rectangle(x, 236, 80, 36);
                    x += 87;
                    dialog.Controls.Add(button);
                }
                if (dialog.ShowDialog(owner) != DialogResult.OK || string.IsNullOrWhiteSpace(input.Text)) return false;
                if (input.Text != Content || input.ForeColor != Ink || !input.Font.Equals(Font)) runs = null;
                Content = input.Text;
                var replacement = (Font)input.Font.Clone();
                Font.Dispose();
                Font = replacement;
                Ink = input.ForeColor;
                Paper = input.BackColor;
                Color value;
                Swatch = TryColor(Content, out value);
                if (Swatch && value.ToArgb() != Paper.ToArgb()) SetSwatch(value);
                return true;
            }
        }

        public void Dispose() { Font.Dispose(); }
    }
}
