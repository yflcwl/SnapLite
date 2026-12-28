using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class Preferences : Form
    {
        static readonly string[] Pages={"常规","截图","贴图","标注","文字识别","窗口置顶","快捷键","输出","历史记录","高级设置","关于"};
        const string Icons="\uE713\uE8C8\uE718\uE70F\uE8D2\uE7F4\uE765\uE74E\uE81C\uE9E9\uE946";
        readonly Hotkeys keys;
        readonly AutostartManager startup;
        readonly Panel content=new Panel{AutoScroll=true};
        readonly Panel rail=new Panel();
        int current,y,shortcutGroup;
        internal event Action Updated;
        float scale;
        int U(int n){return (int)Math.Round(scale*n);}
        public Preferences(Hotkeys keys,AutostartManager startup)
        {
            this.keys=keys;this.startup=startup;
            Text="首选项  ·  SnapLite";
            Ui.Style(this);
            AutoScaleMode=AutoScaleMode.None;
            using(var g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((Screen.FromControl(this).WorkingArea.Height-66)/612f,(Screen.FromControl(this).WorkingArea.Width-12)/836f));
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;
            ClientSize=new Size(U(836),U(610));
            Controls.Add(rail);Controls.Add(content);
            rail.SetBounds(0,0,U(196),Height);
            content.SetBounds(U(218),U(77),U(608),U(520));
            KeyPreview=true;
            KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape && !e.Handled) Close();};
            SelectPage(0);
        }

        Label LabelAt(Control parent,string caption,int x,int top,int width,int height,Font font,Color color)
        {
            var l=new Label{Text=caption,Font=font,ForeColor=color,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
            l.SetBounds(U(x),U(top),U(width),U(height));
            parent.Controls.Add(l);
            return l;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            TextRenderer.DrawText(e.Graphics,Pages[current],Ui.Title,new Rectangle(U(225),U(17),U(290),U(50)),Ui.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics,"更改即时保存",Ui.Small,new Rectangle(U(586),U(17),U(210),U(50)),Ui.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.Right);
        }

        internal void RefreshPage()
        {
            int scroll=-content.AutoScrollPosition.Y;
            Font=Ui.Text;
            SelectPage(current);
            content.AutoScrollPosition=new Point(0,scroll);
        }

        internal void SelectPage(int page)
        {
            current=page;
            SuspendLayout();content.SuspendLayout();rail.SuspendLayout();
            Ui.Clear(rail);Ui.Clear(content);
            BackColor=Ui.Bg;ForeColor=Ui.Ink;rail.BackColor=Ui.Surface;
            content.AutoScrollPosition=Point.Empty;
            var logo=new PictureBox{Image=Ui.Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom};
            logo.Disposed+=delegate{logo.Image.Dispose();};
            logo.SetBounds(U(22),U(23),U(32),U(32));rail.Controls.Add(logo);
            LabelAt(rail,"SnapLite",62,15,130,46,Ui.Title,Ui.Ink);
            for(int i=0;i<Pages.Length;i++){
                int p=i;
                var row=Ui.Button("");
                row.SetBounds(U(12),U(81+41*i),U(172),U(38));
                row.AccessibleName=Pages[i];row.FlatAppearance.BorderSize=0;
                row.BackColor=i==page?Ui.Tint:Ui.Surface;
                row.Paint+=(s,e)=>{
                    Color ink=p==current?Ui.Highlight:Ui.Ink;
                    if(p==current)using(var brush=new SolidBrush(Ui.Accent))e.Graphics.FillRectangle(brush,0,U(8),U(3),U(22));
                    TextRenderer.DrawText(e.Graphics,Icons[p].ToString(),Ui.Glyph,new Rectangle(U(14),0,U(26),row.Height),ink,TextFormatFlags.VerticalCenter);
                    TextRenderer.DrawText(e.Graphics,Pages[p],p==current?Ui.Bold:Ui.Text,new Rectangle(U(49),0,U(115),row.Height),ink,TextFormatFlags.VerticalCenter);
                };
                row.Click+=delegate{SelectPage(p);};
                rail.Controls.Add(row);
            }
            var reset=Ui.Button("恢复全部默认");
            reset.SetBounds(U(21),U(551),U(151),U(34));
            reset.Click+=delegate{
                if(MessageBox.Show("恢复偏好和快捷键，并关闭 SnapLite 自启？已保存的图片不会删除。","恢复默认",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                string error;
                if(startup.IsEnabled() && !startup.SetEnabled(false,out error))throw new InvalidOperationException(error);
                Settings.Set(null,null);keys.Load();Ui.Refresh();if(Updated!=null)Updated();SelectPage(0);
            };
            rail.Controls.Add(reset);
            y=0;
            switch(page){
                case 0:
                    Group("启动与交互");
                    Switch("开机启动","登录 Windows 后在托盘运行",null,startup.IsEnabled(),b=>{
                        string error;if(!startup.SetEnabled(b,out error))throw new InvalidOperationException(error);
                    });
                    Switch("操作提示","显示置顶、截图和识别结果通知","tips",true);
                    var actions=Hotkeys.Commands.Concat(new[]{"none"}).ToArray();
                    var names=Hotkeys.Names.Concat(new[]{"不执行操作"}).ToArray();
                    Choice("单击托盘图标","","click",actions,names);
                    Choice("双击托盘图标","", "double",actions,names,Array.IndexOf(actions,"settings"));
                    Group("个性化");
                    Choice("界面主题","设置和工具栏配色","theme",new[]{"system","light","dark"},new[]{"跟随系统","浅色","深色"});
                    var panel=new Panel{Size=new Size(U(198),U(36))};
                    for(int i=0;i<Ui.Colors.Length;i++){
                        int index=i;
                        var chip=Ui.Button(Settings.Number("accent",0,0,4)==i?"✓":"",true);
                        chip.AccessibleName=new[]{"晴空蓝","湖蓝","海蓝","群青蓝","深蓝"}[i];
                        chip.SetBounds(U(i*40),U(2),U(32),U(32));chip.BackColor=Ui.Rgb(Ui.Colors[i]);chip.FlatAppearance.BorderSize=0;
                        chip.Click+=delegate{Settings.Set("accent",index.ToString());Ui.Refresh();SelectPage(0);};panel.Controls.Add(chip);
                    }
                    Row("主题色","用于工具栏、按钮与当前选项",panel,"accent");
                    Choice("界面字体","应用于新打开的窗口","font",Ui.Fonts,Ui.Fonts);
                    Choice("托盘图标","保留置顶状态标记","trayIcon",new[]{"app","ring","solid"},new[]{"默认","蓝色线框","蓝色实心"});
                    break;
                case 1:
                    Group("取景与像素");
                    Switch("显示放大镜","放大光标附近的像素","lens",true);
                    Number("初始放大倍数","截图时按住 Ctrl 滚轮仍可微调","lensZoom",9,3,21);
                    Switch("显示像素网格","放大至 5 倍时开始显示","lensGrid",false);
                    Switch("精简放大镜","隐藏底部按键提示","compactLens",false);
                    Switch("包含鼠标指针","将当前光标绘入截图","cursor",false);
                    Choice("取色格式","截图时按 C 复制颜色","color",new[]{"0","1","2","3"},new[]{"HEX","RGB","HSL","HSV"});
                    Number("延时截图","等待秒数","delay",3,1,60);
                    Switch("超级截屏","按住 Win 键拖动以开始框选","super",false);
                    break;
                case 2:
                    Group("移动与交互");
                    Switch("边缘吸附","拖动时按住 Alt 临时取消","snap",true);
                    Number("穿透时的不透明度","百分比，托盘可解除穿透","passOpacity",45,10,100);
                    Row("显示与隐藏","双击隐藏，Shift + 双击切换缩略图",null);
                    Row("临时贴图","退出时清空所有贴图，不影响截图历史",null);break;
                case 3:
                    Group("编辑操作");
                    var shortcuts=Ui.Button("编辑快捷键");
                    shortcuts.Click+=delegate{shortcutGroup=2;SelectPage(6);};
                    Row("标注快捷键","修改绘图、撤销和克隆操作",shortcuts);
                    Row("工具样式","在标注工具栏调整颜色、线宽及透明度",null);
                    Row("修改标注","选中标注后拖动，双击文字可再次编辑",null);
                    Row("输出","保存或复制时合成图层，历史中不能还原遮挡内容",null);break;
                case 4:
                    Group("本地文字识别");
                    Choice("识别引擎","所有图片均在本机处理","ocrEngine",new[]{"windows","paddle"},new[]{"Windows OCR","PaddleOCR · 可选"});
                    var languages=new System.Collections.Generic.List<string>{"auto"};
                    var titles=new System.Collections.Generic.List<string>{"自动"};
                    try{
                        foreach(var language in Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages){
                            languages.Add(language.LanguageTag);
                            titles.Add(language.DisplayName);
                        }
                    }catch(System.Runtime.InteropServices.COMException){}
                    string saved=Settings.Get("ocrLanguage","auto");
                    if(!languages.Contains(saved)){
                        languages.Add(saved);
                        titles.Add(saved+" · 未安装");
                    }
                    Choice("识别语言","列出已安装的 Windows OCR 语言","ocrLanguage",languages.ToArray(),titles.ToArray());
                    Row("可选引擎",System.IO.File.Exists(Recognition.PaddlePath)?"已找到本地 Python 环境，识别时检查模型":"未找到 models\\paddle 环境，可使用 Windows OCR",null);
                    Row("快速识别","直接框选并复制文字，不保存截图",null);
                    Row("原位识别","在原图上拖选、复制或粘贴，Esc 返回",null);break;
                case 5:
                    Group("普通应用窗口");
                    Switch("标题栏右键菜单","旧置顶工具运行时，由它处理标题栏","caption",true);
                    Switch("置顶边框","为新置顶的窗口添加主题色边框","border",false);
                    Row("窗口透明度","在托盘的已置顶窗口子菜单中调整",null);
                    Row("退出清理","仅撤销本程序设置的置顶和临时外观",null);break;
                case 6:
                    var scope=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=U(185),FlatStyle=FlatStyle.Flat,BackColor=Ui.Bg,ForeColor=Ui.Ink};
                    scope.Items.AddRange(new[]{"全局快捷键","截图与贴图通用","截图和标注","桌面贴图"});
                    scope.SelectedIndex=shortcutGroup;
                    scope.SelectedIndexChanged+=delegate{shortcutGroup=scope.SelectedIndex;BeginInvoke(new Action(()=>SelectPage(6)));};
                    Row("生效范围","点击按键框录入，退格禁用，Delete 恢复默认",scope);
                    if(shortcutGroup!=0){
                        int mask=shortcutGroup==1?3:shortcutGroup-1;
                        foreach(var local in LocalKey.All.Where(x=>x.Scope==mask))
                            Shortcut(local.Label,"默认  "+Hotkeys.Display(local.Default),local.Setting,local.Default,-1);
                        break;
                    }
                    var retry=Ui.Button(keys.Paused?"恢复快捷键":"重试注册");
                    retry.Click+=delegate{keys.Pause(false);SelectPage(6);};
                    Row("全局注册状态","右键按键框可排除指定程序",retry);
                    for(int i=0;i<Hotkeys.Commands.Length;i++){
                        var hint=keys.Paused?"已暂停":keys.Active(i)?"已启用":keys.Bindings[i]==Keys.None?"未设置":keys.Suppressed(i)?"当前程序已排除":"被占用，请重设或重试";
                        Shortcut(Hotkeys.Names[i],hint,"key."+Hotkeys.Commands[i],i<Hotkeys.Defaults.Length?Hotkeys.Defaults[i]:Keys.None,i);
                    }
                    break;
                case 7:
                    Group("图片导出");
                    var path=Ui.Button("选择目录…");
                    path.Click+=delegate{using(var f=new FolderBrowserDialog{SelectedPath=Export.Folder})if(f.ShowDialog()==DialogResult.OK){Settings.Set("folder",f.SelectedPath);SelectPage(7);}};
                    Row("快速保存目录",Export.Folder,path,"folder");
                    Switch("自动导出","完成截图后额外保存一份图片","autoSave",false);
                    Choice("图片格式","快速保存与自动导出","format",Export.Formats,Export.Formats);
                    Number("JPEG 质量","数值越高，文件越大","quality",92,1,100);
                    Input("文件名前缀","替换命名规则里的 {prefix}","prefix","SnapLite");
                    Input("命名规则","{date} {time} {width} {height}","template","{prefix}-{date}-{time}");
                    Switch("导出边框","为保存的文件添加边框","frame",false);
                    Switch("导出阴影","为保存的文件添加柔和阴影","shadow",false);
                    Input("外部应用","填写可执行文件的完整路径","app","");
                    Input("应用参数","使用 {file} 表示图片路径","args","{file}");break;
                case 8:
                    Group("本地记录");
                    Switch("保存截图历史","仅保留最终选区，关闭不会删除已有记录","history",true);
                    Number("最多保存","下次截图后淘汰超额的最早记录","limit",20,1,500);
                    var clear=Ui.Button("清空历史");
                    clear.Click+=delegate{if(MessageBox.Show("永久清空所有截图历史？手动保存的图片不受影响。","清空历史",MessageBoxButtons.OKCancel)==DialogResult.OK){History.Clear();SelectPage(8);}};
                    Row("历史文件  ·  "+History.Files().Length+" 张",History.Folder,clear);
                    break;
                case 9:
                    Group("屏幕触发角");
                    Choice("触发位置","指针停留在指定角落时执行一次","corner",new[]{"off","tl","tr","bl","br"},new[]{"关闭","左上角","右上角","左下角","右下角"});
                    Choice("触发动作","默认开始截图","cornerAction",Hotkeys.Commands,Hotkeys.Names);
                    Switch("所有显示器","关闭时只响应主屏幕","cornerAll",false);
                    Number("停留时间","毫秒，默认 500","cornerDelay",500,200,5000);
                    Row("兼容性","旧工具关闭后，可在快捷键页面重试注册",null);
                    Row("便携模式","配置和历史保存在程序目录，不自动检查更新",null);break;
                case 10:
                    Group("SnapLite  /  轻截");
                    Row("Windows 11  ·  x64","本地便携版   0.3.0",null);
                    Row("窗口置顶","集成自 WindowTopMost",null);
                    Row("第三方组件","本地扫码使用 ZXing.Net，许可说明随程序提供",null);break;
            }
            content.ResumeLayout();rail.ResumeLayout();ResumeLayout();Invalidate(true);
        }

        void Group(string text)
        {
            LabelAt(content,text,8,y,500,32,Ui.Bold,Ui.Muted);y+=36;
        }
        void Row(string title,string hint,Control editor,string setting=null)
        {
            var panel=new Panel{BackColor=Ui.Surface};
            panel.SetBounds(U(4),U(y),U(574),U(62));
            int reserve=setting!=null?U(38):0;
            int width=editor==null?U(538):panel.Width-editor.Width-U(50)-reserve;
            if(hint!="")LabelAt(panel,hint,16,29,530,25,Ui.Small,Ui.Muted).Width=width;
            LabelAt(panel,title,16,hint==""?15:5,500,30,Ui.Text,Ui.Ink).Width=width;
            if(editor!=null){
                editor.AccessibleName=title;
                editor.Location=new Point(panel.Width-editor.Width-U(17)-reserve,(panel.Height-editor.Height)/2);
                panel.Controls.Add(editor);
            }
            if(reserve>0){
                var reset=Ui.Button("↺");
                reset.AccessibleName="恢复默认 "+title;
                reset.SetBounds(panel.Width-U(45),U(16),U(30),U(30));
                reset.FlatAppearance.BorderSize=0;reset.ForeColor=Ui.Highlight;
                reset.Click+=delegate{
                    int scroll=-content.AutoScrollPosition.Y;
                    Settings.Set(setting,null);Ui.Refresh();if(Updated!=null)Updated();
                    SelectPage(current);content.AutoScrollPosition=new Point(0,scroll);
                };
                panel.Controls.Add(reset);
            }
            content.Controls.Add(panel);y+=66;
        }
        void Switch(string title,string hint,string key,bool fallback,Action<bool> apply=null)
        {
            var value=new ToggleSwitch{Size=new Size(U(47),U(26)),Checked=key==null?fallback:Settings.On(key,fallback)};
            value.CheckedChanged+=delegate{if(apply!=null)apply(value.Checked);else Settings.Set(key,value.Checked?"1":"0");if(Updated!=null)Updated();};
            Row(title,hint,value,key);
        }
        void Number(string title,string hint,string key,int def,int min,int max)
        {
            var number=new NumericUpDown{Minimum=min,Maximum=max,Value=Settings.Number(key,def,min,max),Width=U(116),BackColor=Ui.Surface,ForeColor=Ui.Ink};
            number.ValueChanged+=delegate{Settings.Set(key,number.Value.ToString());};
            Row(title,hint,number,key);
        }
        void Input(string title,string hint,string key,string def)
        {
            var field=new TextBox{Text=Settings.Get(key,def),Width=U(258),BackColor=Ui.Surface,ForeColor=Ui.Ink};
            field.TextChanged+=delegate{Settings.Set(key,field.Text);}; Row(title,hint,field,key);
        }
        void Choice(string title,string hint,string key,string[] values,string[] titles,int def=0)
        {
            var box=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=U(185),FlatStyle=FlatStyle.Flat,BackColor=Ui.Bg,ForeColor=Ui.Ink};
            box.Items.AddRange(titles);
            box.SelectedIndex=Math.Max(0,Array.IndexOf(values,Settings.Get(key,values[def])));
            box.SelectedIndexChanged+=delegate{
                Settings.Set(key,values[box.SelectedIndex]);
                if(key=="theme" || key=="font" || key=="trayIcon"){
                    Ui.Refresh();Font=Ui.Text;
                    BeginInvoke(new Action(()=>SelectPage(current)));
                }
                if(Updated!=null)Updated();
            };
            Row(title,hint,box,key);
        }

        void Shortcut(string title,string hint,string key,Keys def,int index)
        {
            var field=new TextBox{Text=Hotkeys.Display(index<0?(Keys)Settings.Number(key,(int)def,0,524287):keys.Bindings[index]),Width=U(194),ReadOnly=true,ShortcutsEnabled=false,BackColor=Ui.Bg,ForeColor=Ui.Ink,TextAlign=HorizontalAlignment.Center};
            field.KeyDown+=(s,e)=>{
                e.SuppressKeyPress=true;
                if(e.KeyCode==Keys.ShiftKey || e.KeyCode==Keys.ControlKey || e.KeyCode==Keys.Menu || e.KeyCode==Keys.LWin || e.KeyCode==Keys.RWin)return;
                var value=e.KeyCode==Keys.Back?Keys.None:e.KeyCode==Keys.Delete?def:e.KeyData;
                Keys previous=index>=0?keys.Bindings[index]:Keys.None;
                bool ok=index>=0 ? (value==Keys.None || !LocalKey.All.Any(a=>a.Value==value)) && keys.Change(index,value)
                    : LocalKey.All.First(a=>a.Setting==key).Allowed(value,keys);
                if(!ok){MessageBox.Show("按键冲突或为保留键，已保留原设置。","SnapLite");return;}
                try{Settings.Set(key,value==def?null:((int)value).ToString());}
                catch{if(index>=0)keys.Change(index,previous);throw;}
                BeginInvoke(new Action(()=>{int scroll=-content.AutoScrollPosition.Y;SelectPage(current);content.AutoScrollPosition=new Point(0,scroll);}));
            };
            if(index>=0){
                string except="except."+Hotkeys.Commands[index];
                var menu=Ui.Menu();
                menu.Items.Add(new ToolStripLabel("排除程序，用逗号分隔"));
                var text=new ToolStripTextBox{Text=Settings.Get(except,""),AutoSize=false,Width=210};
                menu.Items.Add(text);
                menu.Closed+=delegate{
                    if(text.Text==Settings.Get(except,""))return;
                    Settings.Set(except,text.Text);
                    if(!keys.RefreshExclusions())MessageBox.Show("无法监听程序切换，排除的按键仅忽略，仍会被占用。","SnapLite");
                };
                field.ContextMenuStrip=menu;
                field.Disposed+=delegate{menu.Dispose();};
            }
            Row(title,hint,field);
        }
    }
}
