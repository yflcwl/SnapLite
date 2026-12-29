using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapLite
{
    internal partial class CaptureForm
    {
        readonly List<Color> palette = new List<Color>
        {
            Ui.Accent, Color.FromArgb(233,67,70), Color.Orange, Color.Gold, Color.DodgerBlue, Color.MediumPurple, Color.Black, Color.White
        };

        bool Prompt(string title, Control input)
        {
            using (Form dialog = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual, MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(352, 202),
                BackColor = Ui.Surface, ForeColor = Ui.Ink, TopMost = true })
            {
                Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
                dialog.Location = new Point(Math.Max(screen.Left, Math.Min(screen.Right - dialog.Width, Cursor.Position.X)),
                    Math.Max(screen.Top, Math.Min(screen.Bottom - dialog.Height, Cursor.Position.Y)));
                input.SetBounds(16, 16, 320, 124);
                input.BackColor = Ui.Bg;
                input.ForeColor = Ui.Ink;
                Button cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(154, 153, 86, 32) };
                Button confirm = new Button { Text = "确定", DialogResult = DialogResult.OK, Bounds = new Rectangle(250, 153, 86, 32),
                    BackColor = Ui.Accent, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
                dialog.Controls.AddRange(new Control[] { input, cancel, confirm });
                dialog.CancelButton = cancel;
                dialog.AcceptButton = confirm;
                bool ok = dialog.ShowDialog(this) == DialogResult.OK;
                dialog.Controls.Remove(input);
                return ok;
            }
        }

        internal static void ChangeUnit(NumericUpDown input, int maximum, decimal dpi, bool dip)
        {
            decimal factor = dip ? 1m / dpi : dpi;
            int digits = dip ? 2 : 0;
            decimal value = Math.Round(input.Value * factor, digits, MidpointRounding.AwayFromZero);
            input.DecimalPlaces = digits;
            input.Minimum = dip ? Math.Round(1m / dpi, digits) : 1;
            input.Maximum = dip ? Math.Round(maximum / dpi, digits) : maximum;
            input.Value = Math.Max(input.Minimum, Math.Min(input.Maximum, value));
        }

        void SetSize()
        {
            using (Panel panel = new Panel())
            {
                NumericUpDown w = new NumericUpDown { Maximum = source.Width, Minimum = 1, Value = area.Width, Bounds = new Rectangle(15, 42, 90, 28) };
                NumericUpDown h = new NumericUpDown { Maximum = source.Height, Minimum = 1, Value = area.Height, Bounds = new Rectangle(120, 42, 90, 28) };
                ComboBox unit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(227, 42, 75, 28) };
                unit.Items.AddRange(new [] {"px","DIP"});
                unit.SelectedIndex = 0;
                decimal dpi = MonitorScale(View(area).Location);
                unit.SelectedIndexChanged += delegate
                {
                    ChangeUnit(w, source.Width, dpi, unit.SelectedIndex == 1);
                    ChangeUnit(h, source.Height, dpi, unit.SelectedIndex == 1);
                };
                CheckBox keep = new CheckBox { Text = "锁定输入的宽高比", Checked = ratio > 0, Bounds = new Rectangle(15, 82, 235, 28) };
                panel.Controls.AddRange(new Control[] { w, h, unit, keep,
                    new Label { Text = "宽度", Location = new Point(15, 15) }, new Label { Text = "高度", Location = new Point(120, 15) } });
                if (!Prompt("选区尺寸 · 左上角屏幕缩放 " + Math.Round(dpi * 100) + "%", panel)) return;
                decimal factor = unit.SelectedIndex == 0 ? 1 : dpi;
                int width = Math.Max(1, (int)Math.Round(w.Value * factor, MidpointRounding.AwayFromZero));
                int height = Math.Max(1, (int)Math.Round(h.Value * factor, MidpointRounding.AwayFromZero));
                ratio = keep.Checked ? (float)width / height : 0;
                ResizeArea(area.X, area.Y, width, height);
                Rebuild();
            }
        }

        void ChangeStyle(Action<Mark> change)
        {
            if (selected.Count > 0)
            {
                layer.Record();
                selected.ForEach(change);
                Rebuild();
            }
            else
            {
                Mark latest = RecentMark();
                if (latest != null) layer.Record();
                Mark style = StyleForTool();
                change(style);
                if (draft != null) change(draft);
                if (latest != null) change(latest);
                changed.Add(tool == "letter" ? "letter" : style.Kind);
                if (latest != null) Rebuild();
                else Invalidate();
            }
        }

        void RotateSelection(int degrees)
        {
            if (selected.Count == 0 || Math.Abs(degrees) != 90 && !selected.Exists(m => m.CanRotate)) return;
            layer.Record();
            foreach (Mark m in selected)
            {
                if (m.CanRotate) m.Angle = degrees == 0 ? 0 : (m.Angle + degrees + 360) % 360;
                else if (Math.Abs(degrees) == 90)
                {
                    Rectangle r = m.Bounds;
                    int x = r.X + r.Width / 2, y = r.Y + r.Height / 2, direction = Math.Sign(degrees);
                    for (int i = 0; i < m.Points.Count; i++)
                    {
                        Point p = m.Points[i];
                        m.Points[i] = new Point(x - direction * (p.Y - y), y + direction * (p.X - x));
                    }
                }
            }
            Rebuild();
        }

        void OrderColors()
        {
            using (ListBox list = new ListBox { DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 25, BorderStyle = BorderStyle.None })
            {
                foreach (Color c in palette) list.Items.Add(c);
                list.DrawItem += delegate(object sender, DrawItemEventArgs e)
                {
                    if (e.Index < 0) return;
                    e.DrawBackground();
                    Color c = (Color)list.Items[e.Index];
                    Panel(e.Graphics, new Rectangle(6, e.Bounds.Y + 4, 34, 17), c, 4);
                    TextRenderer.DrawText(e.Graphics, FormatColor(c, 0), list.Font, new Point(50, e.Bounds.Y + 4), e.ForeColor);
                };
                int from = -1;
                list.MouseDown += (s, e) => from = list.IndexFromPoint(e.Location);
                list.MouseMove += (s, e) =>
                {
                    if (from < 0 || e.Button != MouseButtons.Left) return;
                    int to = list.IndexFromPoint(e.Location);
                    if (to < 0 || to == from) return;
                    object color = list.Items[from];
                    list.Items.RemoveAt(from);
                    list.Items.Insert(to, color);
                    list.SelectedIndex = from = to;
                };
                if (!Prompt("拖动色块调整顺序", list)) return;
                palette.Clear();
                foreach (Color c in list.Items) palette.Add(c);
                changed.Add("palette");
            }
        }

        void ColorPicker(Color old, Action<Color> apply)
        {
            using (ColorDialog picker = new ColorDialog { Color = old, FullOpen = true })
                if (picker.ShowDialog(this) == DialogResult.OK) apply(picker.Color);
        }

        void Background(Color color)
        {
            using (Graphics g = Graphics.FromImage(source)) g.Clear(color);
            Rebuild();
        }

        void ShowMenu(string id)
        {
            if (popup != null) popup.Dispose();
            popup = new ContextMenuStrip { BackColor = Ui.Surface, ForeColor = Ui.Ink, ShowImageMargin = false };
            ToolStripItemCollection menu = popup.Items;
            if (id == "tools")
            {
                foreach (var entry in extras) menu.Add(entry.Value, null, delegate { Choose(entry.Key); });
            }
            else if (id == "more")
            {
                ToolStripMenuItem sizes = new ToolStripMenuItem("尺寸与比例");
                sizes.DropDownItems.Add("输入宽高…", null, delegate { SetSize(); });
                foreach (Size preset in new [] { new Size(256,256), new Size(640,480), new Size(800,600),
                    new Size(1280,720), new Size(1920,1080), new Size(2560,1440), new Size(3840,2160) })
                {
                    if (preset.Width > source.Width || preset.Height > source.Height) continue;
                    sizes.DropDownItems.Add(preset.Width + " × " + preset.Height + " px", null, delegate
                    {
                        ratio = 0;
                        ResizeArea(area.X, area.Y, preset.Width, preset.Height);
                        Rebuild();
                    });
                }
                sizes.DropDownItems.Add(new ToolStripSeparator());
                foreach (string pair in new [] { "自由", "16:9", "4:3", "1:1" })
                {
                    sizes.DropDownItems.Add(pair, null, delegate
                    {
                        ratio = pair == "自由" ? 0 : pair == "16:9" ? 16f / 9 : pair == "4:3" ? 4f / 3 : 1;
                        ResizeArea(area.X, area.Y, area.Width, area.Height);
                        Rebuild();
                    });
                }
                sizes.DropDownItems.Add(radius == 0 ? "圆角裁切" : "取消圆角", null, delegate { radius = radius == 0 ? 16 : 0; Rebuild(); });
                sizes.DropDownItems.Add("选取全部", null, delegate { ratio = 0; area = new Rectangle(Point.Empty, source.Size); Rebuild(); });
                menu.Add(sizes);
                if (live) menu.Add("刷新画面    F5", null, delegate { Hide(); try { DwmFlush(); Freeze(); Rebuild(); } finally { Show(); Activate(); } });
                if (board)
                {
                    menu.Add("白板底色…", null, delegate { ColorPicker(Color.White, Background); });
                    menu.Add("透明白板", null, delegate { Background(Color.FromArgb(0)); });
                }
                menu.Add("取色    I", null, delegate { picking = true; Invalidate(); });
                menu.Add(new ToolStripSeparator());
                foreach (var output in new Dictionary<string, string>
                {
                    {"table","复制表格"}, {"code","识别二维码 / 条码"}, {"quick","快速保存"}, {"file","复制为文件"},
                    {"both","同时复制图片和文件"}, {"send","发送到应用"}, {"share","系统分享"}, {"print","打印"}
                }) menu.Add(output.Value, null, delegate { Complete(output.Key); });
            }
            else
            {
                Mark current = StyleForTool();
                ToolStripMenuItem colors = new ToolStripMenuItem("颜色");
                foreach (Color color in palette)
                {
                    ToolStripItem choice = colors.DropDownItems.Add(FormatColor(color,0), null, delegate { ChangeStyle(m => m.Color = color); });
                    choice.BackColor = color;
                    choice.ForeColor = color.GetBrightness() > 0.55 ? Color.Black : Color.White;
                }
                colors.DropDownItems.Add("自定义…", null, delegate
                {
                    ColorPicker(current.Color, c =>
                    {
                        if (!palette.Exists(old => old.ToArgb() == c.ToArgb())) { palette.Add(c); changed.Add("palette"); }
                        ChangeStyle(m => m.Color = c);
                    });
                });
                colors.DropDownItems.Add("拖动排序…", null, delegate { OrderColors(); });
                colors.DropDownItems.Add("复制色板", null, delegate
                {
                    try { Clipboard.SetText(string.Join(Environment.NewLine, palette.ConvertAll(c => FormatColor(c, 0)))); }
                    catch (System.Runtime.InteropServices.ExternalException) { MessageBox.Show(this, "剪贴板被占用，请稍后重试。", "轻截"); }
                });
                colors.DropDownItems.Add("编辑或导入色板…", null, delegate
                {
                    using (TextBox text = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical,
                        Lines = palette.ConvertAll(c => FormatColor(c, 0)).ToArray() })
                    {
                        if (!Prompt("色板 · 每行一个 HEX 值，可全选复制分享", text)) return;
                        List<Color> next = new List<Color>();
                        foreach (string entry in text.Text.Split('\r', '\n', ' ', '\t', ',', ';', '，', '；'))
                        {
                            int rgb;
                            string hex = entry.Trim().TrimStart('#');
                            if (hex == "") continue;
                            if (hex.Length != 6 || !int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out rgb))
                            { MessageBox.Show(this, "请输入六位 HEX 值。", "轻截"); return; }
                            next.Add(Color.FromArgb(255, Color.FromArgb(rgb)));
                        }
                        if (next.Count > 0) { palette.Clear(); palette.AddRange(next); changed.Add("palette"); }
                    }
                });
                menu.Add(colors);
                ToolStripMenuItem widths = new ToolStripMenuItem("线宽与效果强度");
                foreach (int width in new [] {1, 2, 3, 5, 8, 12, 16, 24, 36})
                    widths.DropDownItems.Add(width + " px", null, delegate { ChangeStyle(m => m.Width = width); });
                menu.Add(widths);
                ToolStripMenuItem line = new ToolStripMenuItem("线型");
                line.DropDownItems.Add("实线", null, delegate { ChangeStyle(m => m.Dash = DashStyle.Solid); });
                line.DropDownItems.Add("虚线", null, delegate { ChangeStyle(m => m.Dash = DashStyle.Dash); });
                line.DropDownItems.Add("点线", null, delegate { ChangeStyle(m => m.Dash = DashStyle.Dot); });
                menu.Add(line);
                if (current.BrushTool)
                {
                    ToolStripMenuItem tips = new ToolStripMenuItem("笔尖数量");
                    foreach (int count in new [] {1,2,3,4,5})
                        tips.DropDownItems.Add(new ToolStripMenuItem(count.ToString(), null, delegate
                        { ChangeStyle(m => { if (m.BrushTool) m.Tips = count; }); }) { Checked = count == current.Tips });
                    menu.Add(tips);
                }
                if (current.BrushTool || current.Kind == "cover" || current.Kind == "blur" || current.Kind == "mosaic")
                {
                    ToolStripMenuItem range = new ToolStripMenuItem(current.BrushTool ? "画笔范围" : "遮挡范围");
                    foreach (int shape in current.BrushTool ? new [] {0,3,1,2} : new [] {0,1,2})
                    {
                        string title = shape == 0 && current.BrushTool ? "自由绘制" : shape == 1 ? "椭圆" : shape == 2 ? "正圆" : "矩形";
                        range.DropDownItems.Add(new ToolStripMenuItem(title, null, delegate
                        {
                            ChangeStyle(m =>
                            {
                                if (m.BrushTool != current.BrushTool || !m.BrushTool && m.Kind != "cover" && m.Kind != "blur" && m.Kind != "mosaic") return;
                                m.Shape = shape;
                                if (shape == 2 && m.Points.Count > 1)
                                {
                                    Rectangle r = m.LocalBounds;
                                    int side = Math.Min(r.Width, r.Height - (m.BrushTool ? (m.Tips - 1) * (m.Width + 2) : 0));
                                    m.Points = new List<Point> { r.Location, new Point(r.Left + side, r.Top + side) };
                                }
                            });
                        }) { Checked = shape == current.Shape });
                    }
                    menu.Add(range);
                }
                ToolStripMenuItem opacity = new ToolStripMenuItem("不透明度  " + Math.Round(current.Opacity / 2.55) + "%");
                foreach (int percent in new [] {20, 40, 60, 80, 100})
                    opacity.DropDownItems.Add(percent + "%", null, delegate { ChangeStyle(m => m.Opacity = percent * 255 / 100); });
                menu.Add(opacity);
                menu.Add(new ToolStripSeparator());
                menu.Add("字体与字号…", null, delegate
                {
                    using (Font font = new Font(current.Family, current.FontSize, current.FontStyle, GraphicsUnit.Pixel))
                    using (FontDialog dialog = new FontDialog { Font = font, ShowEffects = false, MaxSize = 170, MinSize = 6 })
                        if (dialog.ShowDialog(this) == DialogResult.OK)
                            ChangeStyle(m => { m.Family = dialog.Font.Name; m.FontSize = (int)Math.Round(dialog.Font.SizeInPoints * 96 / 72); m.FontStyle = dialog.Font.Style; });
                });
                menu.Add("文字底色…", null, delegate { ColorPicker(Color.White, c => ChangeStyle(m => m.Background = c)); });
                menu.Add("透明底色", null, delegate { ChangeStyle(m => m.Background = Color.Transparent); });
                ToolStripMenuItem stroke = new ToolStripMenuItem("文字描边");
                stroke.DropDownItems.Add("描边颜色…", null, delegate { ColorPicker(current.Outline, c => ChangeStyle(m => m.Outline = c)); });
                foreach (int width in new [] {0, 1, 2, 3, 4, 6})
                    stroke.DropDownItems.Add(width + " px", null, delegate { ChangeStyle(m => m.Stroke = width); });
                menu.Add(stroke);
                if (selected.Count > 0)
                {
                    ToolStripMenuItem rotate = new ToolStripMenuItem("旋转标注");
                    bool free = selected.Exists(m => m.CanRotate);
                    rotate.DropDownItems.Add("逆时针 15°", null, delegate { RotateSelection(-15); }).Enabled = free;
                    rotate.DropDownItems.Add("顺时针 15°", null, delegate { RotateSelection(15); }).Enabled = free;
                    rotate.DropDownItems.Add("逆时针 90°", null, delegate { RotateSelection(-90); });
                    rotate.DropDownItems.Add("顺时针 90°", null, delegate { RotateSelection(90); });
                    rotate.DropDownItems.Add("输入角度…", null, delegate
                    {
                        using (NumericUpDown angle = new NumericUpDown { Minimum = -359, Maximum = 359, Value = 45 })
                            if (Prompt("旋转度数 · 正数顺时针，负数逆时针", angle) && angle.Value != 0)
                                RotateSelection((int)angle.Value);
                    }).Enabled = free;
                    rotate.DropDownItems.Add("恢复原角度", null, delegate { RotateSelection(0); }).Enabled = free;
                    menu.Add(rotate);
                }
            }
            foreach (ToolStripItem item in menu) item.Padding = new Padding(5, 4, 5, 4);
            popup.Show(this, new Point(buttons[id].Left, buttons[id].Bottom + 6));
        }
    }
}
