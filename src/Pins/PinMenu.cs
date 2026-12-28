using System;
using System.Drawing;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed partial class Pin
    {
        void ShowMenu(Point position)
        {
            if (menu != null) menu.Dispose();
            menu = Ui.Menu();
            var items = menu.Items;
            if (note != null)
            {
                items.Add(new ToolStripMenuItem(note.Swatch ? "编辑颜色卡片" : "编辑便签", null, delegate { Execute("note"); }) { ShortcutKeyDisplayString = LocalKey.Hint("note") });
                items.Add("复制文字", null, delegate {
                    try { Clipboard.SetText(note.Content); }
                    catch (System.Runtime.InteropServices.ExternalException) { pins.Notify("剪贴板正忙，请重试"); }
                });
            }
            items.Add(new ToolStripMenuItem("标注或裁剪", null, delegate { Execute("edit"); }) { ShortcutKeyDisplayString = LocalKey.Hint("edit") });
            items.Add(new ToolStripMenuItem("复制图片", null, delegate { Execute("copy"); }) { ShortcutKeyDisplayString = LocalKey.Hint("copy") });
            items.Add(new ToolStripMenuItem("另存为…", null, delegate { Execute("save"); }) {
                ShortcutKeyDisplayString = LocalKey.Hint("save")
            });
            var output = new ToolStripMenuItem("更多输出");
            output.DropDownItems.Add("快速保存", null, delegate { Execute("quick"); });
            output.DropDownItems.Add("复制为文件", null, delegate { Execute("file"); });
            output.DropDownItems.Add("同时复制图片和文件", null, delegate { Execute("both"); });
            output.DropDownItems.Add("发送到应用", null, delegate { Execute("send"); });
            output.DropDownItems.Add("系统分享", null, delegate { Execute("share"); });
            output.DropDownItems.Add("打印", null, delegate { Execute("print"); });
            items.Add(output);
            items.Add(new ToolStripSeparator());
            items.Add("提取文字", null, delegate { Execute("text"); });
            items.Add("复制表格", null, delegate { Execute("table"); });
            items.Add("识别二维码或条形码", null, delegate { Execute("code"); });
            items.Add(new ToolStripSeparator());
            if (timer != null)
            {
                var animation = new ToolStripMenuItem("动图   " + (frame + 1) + " / " + delays.Length);
                animation.DropDownItems.Add(paused ? "播放" : "暂停", null, delegate { paused = !paused; timer.Enabled = !paused; });
                animation.DropDownItems.Add("上一帧   ←", null, delegate { Execute("prev"); });
                animation.DropDownItems.Add("下一帧   →", null, delegate { Execute("next"); });
                animation.DropDownItems.Add(new ToolStripSeparator());
                foreach (var rate in new[] { .25, .5, 1, 1.5, 2, 4 })
                    animation.DropDownItems.Add(new ToolStripMenuItem(rate + " 倍速", null, delegate { speed = rate; Step(0); }) { Checked = speed == rate });
                items.Add(animation);
            }
            else
            {
                var transform = new ToolStripMenuItem("变换");
                string[] labels = { "向左旋转", "向右旋转", "水平镜像", "垂直镜像", "灰度", "反色" };
                string[] operations = { "left", "right", "horizontal", "vertical", "gray", "invert" };
                for (int i = 0; i < labels.Length; i++)
                {
                    string action = operations[i];
                    transform.DropDownItems.Add(new ToolStripMenuItem(labels[i], null, delegate { Execute(action); }) {
                        Checked = action == "gray" ? grayscale : action == "invert" && inverted,
                        ShortcutKeyDisplayString = LocalKey.Hint(action)
                    });
                }
                if (miniature && view.Size != image.Size)
                    transform.DropDownItems.Add("裁剪为当前缩略范围", null, delegate { Execute("crop"); });
                items.Add(transform);
            }
            var size = new ToolStripMenuItem("显示尺寸   " + Picture.Width + " × " + Picture.Height + "   " + Math.Round(scale * 100) + "%");
            size.DropDownItems.Add("输入尺寸或比例…", null, delegate { ResizeDialog(); });
            foreach (int percent in new[] { 25, 50, 75, 100, 150, 200 })
                size.DropDownItems.Add(percent + "%", null, delegate { Zoom(percent / 100.0); });
            size.DropDownItems.Add(miniature ? "恢复原视图" : "缩略图   Shift + 双击", null, delegate { Execute("thumbnail"); });
            items.Add(size);
            var opacityMenu = new ToolStripMenuItem("不透明度   " + opacity + "%");
            foreach (int percent in new[] { 10, 25, 50, 75, 90, 100 })
                opacityMenu.DropDownItems.Add(new ToolStripMenuItem(percent + "%", null, delegate {
                    foreach (var p in pins.Targets(this)) { p.opacity = percent; p.Render(); }
                }) { Checked = opacity == percent });
            items.Add(opacityMenu);
            var background = new ToolStripMenuItem("透明区域背景");
            string[] modes = { "透明", "伪透明", "浅色棋盘", "深色棋盘" };
            for (int i = 0; i < modes.Length; i++)
            {
                int index = i;
                background.DropDownItems.Add(new ToolStripMenuItem(modes[i], null, delegate { backdrop = index; Render(); }) { Checked = backdrop == index });
            }
            items.Add(background);
            items.Add(new ToolStripMenuItem("始终置顶", null, delegate { Execute("top"); }) { Checked = TopMost });
            items.Add(new ToolStripMenuItem("锁定位置", null, delegate { Execute("lock"); }) { Checked = locked });
            items.Add("鼠标穿透", null, delegate { Execute("pass"); });
            var manage = new ToolStripMenuItem("多张贴图");
            manage.DropDownItems.Add("选中全部可操作贴图", null, delegate { Execute("selectAll"); });
            manage.DropDownItems.Add("取消多选", null, delegate { foreach (var p in pins.Items) p.Selected = false; });
            manage.DropDownItems.Add("隐藏选中贴图", null, delegate { foreach (var p in pins.Targets(this)) p.Hide(); });
            manage.DropDownItems.Add("选中贴图穿透", null, delegate { foreach (var p in pins.Targets(this)) p.Pass(true); });
            items.Add(manage);
            items.Add(new ToolStripSeparator());
            items.Add("隐藏", null, delegate { Execute("hide"); });
            items.Add(new ToolStripMenuItem("关闭", null, delegate { Close(); }) { ShortcutKeyDisplayString = "Esc" });
            menu.Show(this, position);
        }

        void ResizeDialog()
        {
            using (var dialog = new Form { Text = "等比调整显示尺寸", ShowInTaskbar = false, TopMost = true,
                FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false, MinimizeBox = false })
            {
                Ui.Style(dialog);
                dialog.ClientSize = new Size(338, 134);
                var unit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(18, 22, 136, 34) };
                unit.Items.AddRange(new object[] { "缩放比例 (%)", "宽度 (px)", "高度 (px)" });
                var value = new NumericUpDown { Minimum = 1, Maximum = 8192, Bounds = new Rectangle(166, 22, 154, 34) };
                unit.SelectedIndexChanged += delegate {
                    value.Value = Math.Max(1, Math.Min(8192, unit.SelectedIndex == 0 ? (int)Math.Round(scale * 100) : unit.SelectedIndex == 1 ? Picture.Width : Picture.Height));
                };
                unit.SelectedIndex = 0;
                var done = Ui.Button("应用", true);
                var cancel = Ui.Button("取消");
                done.Bounds = new Rectangle(232, 75, 88, 38);
                cancel.Bounds = new Rectangle(132, 75, 88, 38);
                done.DialogResult = DialogResult.OK;
                cancel.DialogResult = DialogResult.Cancel;
                dialog.AcceptButton = done;
                dialog.CancelButton = cancel;
                dialog.Controls.AddRange(new Control[] { unit, value, done, cancel });
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    Zoom((double)value.Value / (unit.SelectedIndex == 0 ? 100 : unit.SelectedIndex == 1 ? view.Width : view.Height));
            }
        }
    }
}
