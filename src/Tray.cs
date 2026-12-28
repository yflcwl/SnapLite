using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed partial class TrayApplicationContext
    {
        readonly Pins pins;
        readonly Hotkeys keys;
        readonly Timer click=new Timer(), pending=new Timer();
        ToolStripMenuItem manage,pause;
        string planned;
        bool doubleClicked;
        Point? superStart;
        int cornerSince;
        Point cornerPosition;
        bool cornerLatched;
        readonly Timer cornerTimer=new Timer{Interval=180};

        public TrayApplicationContext()
        {
            _windows=new WindowService();
            _autostart=new AutostartManager(Application.ExecutablePath);
            _messageWindow=new MessageWindow();
            _messageWindow.MessageReceived+=OnMessageReceived;
            keys=new Hotkeys(_messageWindow.Handle);
            pins=new Pins((a,b)=>Output(a,b,false),Notify);
            Recognition.PinText=pins.Note;
            _mouseHook=new MouseHook();
            _mouseHook.LeftButtonDown+=OnLeftButtonDown;
            _mouseHook.LeftButtonUp+=OnLeftButtonUp;
            _mouseHook.RightButtonDown+=OnRightButtonDown;
            _mouseHook.RightButtonUp+=OnRightButtonUp;
            _windowMenu=new WindowMenu(_windows,ToggleTopMostAndReport);
            _pickTimer=new Timer{Interval=80};
            _pickTimer.Tick+=PickTimer_Tick;
            cornerTimer.Tick+=CheckCorner;
            cornerTimer.Enabled=Settings.Get("corner","off")!="off";
            pending.Tick+=delegate{pending.Stop();Dispatch(planned);};
            click.Interval=SystemInformation.DoubleClickTime;
            click.Tick+=delegate{click.Stop();Dispatch(Settings.Get("click","snip"));};

            _notifyIcon=new NotifyIcon{Icon=TrayIcons.Get(false),Text="SnapLite · 轻截",Visible=true};
            _notifyIcon.MouseDown+=(s,e)=>{
                if(e.Button==MouseButtons.Right && _trayMenu==null)BuildTrayMenu();
            };
            _notifyIcon.MouseDoubleClick+=(s,e)=>{
                if(e.Button!=MouseButtons.Left)return;
                click.Stop();doubleClicked=true;Dispatch(Settings.Get("double","settings"));
            };
            _notifyIcon.MouseUp+=(s,e)=>{
                if(e.Button!=MouseButtons.Left){click.Stop();return;}
                if(doubleClicked){doubleClicked=false;return;}
                click.Start();
            };
            UpdateHook();
            var failed=keys.Load();
            if(failed!="")Notify("按键被占用，可从托盘使用或在首选项重新设置。\n"+failed);
        }

        void BuildTrayMenu()
        {
            _trayMenu=Ui.Menu();
            var items=_trayMenu.Items;
            Add(items,"开始截图","snip");
            Add(items,"剪贴板贴图","paste");
            Add(items,"快速提取文字","ocr");
            var recognize=new ToolStripMenuItem("识别与取色");
            items.Add(recognize);
            foreach(string c in new[]{"extract","table","code","color"})Add(recognize.DropDownItems,Hotkeys.Names[Array.IndexOf(Hotkeys.Commands,c)],c);
            Add(items,"滚动长截图","scroll");
            var more=new ToolStripMenuItem("更多截图方式");
            items.Add(more);
            foreach(string c in new[]{"delay","window","full","repeat","board"})Add(more.DropDownItems,Hotkeys.Names[Array.IndexOf(Hotkeys.Commands,c)],c);
            Add(items,"打开本地图片…","open");
            Add(items,"图片拼接…","join");
            items.Add(new ToolStripSeparator());
            Add(items,"显示 / 隐藏贴图","toggle");
            manage=new ToolStripMenuItem("贴图管理");
            items.Add(manage);
            Add(items,"截图历史","history");
            items.Add(new ToolStripSeparator());
            _pickModeItem=Add(items,"点选窗口置顶","pick");
            _pinnedListMenu=new ToolStripMenuItem("已置顶窗口");
            items.Add(_pinnedListMenu);
            _unpinAllItem=new ToolStripMenuItem("取消全部窗口置顶",null,delegate{
                _windows.ClearAll(); UpdateTrayVisual();
                if(_windows.PinnedCount>0)Notify("部分窗口未能解除置顶。");
            });
            items.Add(_unpinAllItem);
            items.Add(new ToolStripSeparator());
            Add(items,"首选项…","settings");
            pause=new ToolStripMenuItem("暂停全局快捷键",null,delegate{keys.Pause(!keys.Paused);});
            items.Add(pause);
            _autostartItem=new ToolStripMenuItem("开机启动",null,AutostartItem_Click);
            _adminItem=new ToolStripMenuItem("以管理员身份重启",null,AdminItem_Click);
            items.Add(_autostartItem);items.Add(_adminItem);
            items.Add(new ToolStripSeparator());
            items.Add("退出 SnapLite",null,delegate{RequestExit();});
            _trayMenu.Opening+=Opening;
            _notifyIcon.ContextMenuStrip=_trayMenu;
        }

        ToolStripMenuItem Add(ToolStripItemCollection list,string text,string command)
        {
            var item=new ToolStripMenuItem(text,null,delegate{Schedule(command,100);}){Tag=command};
            list.Add(item);
            return item;
        }
        public void Schedule(string command,int ms)
        {
            pending.Stop();planned=command;pending.Interval=ms;pending.Start();
        }
        void Notify(string message)
        {
            if(Settings.On("tips",true))ShowBalloon("SnapLite · 轻截",message,ToolTipIcon.Info);
        }
        void Opening(object sender,CancelEventArgs e)
        {
            _trayMenu.BackColor=Ui.Surface; _trayMenu.ForeColor=Ui.Ink;
            foreach(ToolStripMenuItem m in _trayMenu.Items.OfType<ToolStripMenuItem>()){
                int i=Array.IndexOf(Hotkeys.Commands,m.Tag as string);
                if(i>=0)m.ShortcutKeyDisplayString=keys.Active(i)?Hotkeys.Display(keys.Bindings[i]):"";
            }
            pause.Checked=keys.Paused;
            _autostartItem.Checked=_autostart.IsEnabled();
            _adminItem.Enabled=!IsAdministrator();
            _pickModeItem.Text=_pickMode?"取消点选":"点选窗口置顶";
            pins.FillMenu(manage);
            var list=_pinnedListMenu.DropDownItems;
            while(list.Count>0)list[0].Dispose();
            var windows=_windows.GetPinnedWindows();
            _pinnedListMenu.Text="已置顶窗口  ·  "+windows.Count;
            _unpinAllItem.Enabled=_pinnedListMenu.Enabled=windows.Count!=0;
            foreach(var win in windows){
                var item=new ToolStripMenuItem(Truncate(win.Title.Replace("&","&&"),MaxMenuItemTitleLength));
                item.DropDownItems.Add("取消置顶",null,delegate{if(_windows.Owns(win.Handle)&&WindowService.IsTopMost(win.Handle))ToggleTopMostAndReport(win.Handle);});
                foreach(int pct in new[]{100,85,70,50,30}){
                    item.DropDownItems.Add("不透明度  "+pct+"%",null,delegate{
                        if(!_windows.Opacity(win.Handle,pct))Notify("该窗口无法安全调整透明度。");
                    });
                }
                list.Add(item);
            }
            UpdateTrayVisual();
        }
        void CheckCorner(object sender,EventArgs args)
        {
            string corner=Settings.Get("corner","off");
            var position=Cursor.Position;
            var r=(Settings.On("cornerAll")?Screen.FromPoint(position):Screen.PrimaryScreen).Bounds;
            var target=new Point(corner.EndsWith("l")?r.Left:r.Right-1,corner.StartsWith("t")?r.Top:r.Bottom-1);
            if(position!=target || keys.Paused || _pickMode || Control.MouseButtons!=MouseButtons.None){
                cornerSince=0;cornerLatched=false;return;
            }
            if(cornerPosition!=position){cornerPosition=position;cornerSince=0;cornerLatched=false;}
            if(cornerLatched)return;
            if(cornerSince==0)cornerSince=Environment.TickCount;
            if(unchecked(Environment.TickCount-cornerSince)>=Settings.Number("cornerDelay",500,200,5000)){
                cornerLatched=true;
                string action=Settings.Get("cornerAction","snip");
                if(Array.IndexOf(Hotkeys.Commands,action)>=0)Dispatch(action);
            }
        }

        void Dispatch(string command)
        {
            if(command=="quit"){RequestExit();return;}
            if(command=="none" || _cleanedUp)return;
            var editor=Application.OpenForms.OfType<CaptureForm>().FirstOrDefault();
            if(editor!=null){
                if((command=="paste" || command=="pin") && editor.Visible && editor.Enabled)
                    editor.PinSelection();
                return;
            }
            if(_pickMode && command!="pick")CancelPickMode();
            switch(command){
                case "top":
                    var foreground=NativeMethods.GetForegroundWindow();
                    if(_windows.IsSelectableWindow(foreground))ToggleTopMostAndReport(foreground);
                    return;
                case "pick": PickModeItem_Click(this,EventArgs.Empty);return;
                case "paste":pins.Paste();return;
                case "hide":pins.HideAll();return;
                case "show":foreach(var pin in pins.Items)pin.Show();return;
                case "pass":foreach(var pin in pins.Items)pin.Pass(true);return;
                case "unpin":_windows.ClearAll();UpdateTrayVisual();return;
                case "toggle":pins.Toggle();return;
                case "restore":pins.RestoreMouse();return;
                case "delay":Schedule("snip",Settings.Number("delay",3,1,60)*1000);return;
                case "settings":
                    var prefs=Application.OpenForms.OfType<Preferences>().FirstOrDefault();
                    if(prefs==null){
                        prefs=new Preferences(keys,_autostart);
                        prefs.Updated+=delegate{
                            cornerTimer.Enabled=Settings.Get("corner","off")!="off";
                            if(_trayMenu!=null)_trayMenu.Font=Ui.Text;
                            UpdateTrayVisual();
                            UpdateHook();
                        };
                        prefs.Show();
                    }else{prefs.WindowState=FormWindowState.Normal;prefs.Activate();}
                    return;
                case "history":new HistoryForm((a,b)=>Output(a,b,false)).Show();return;
                case "join":new Montage(b=>Edit(b,"snip",false)).Show();return;
                case "open":
                    using(var dialog=Ui.ImageDialog(false))
                        if(dialog.ShowDialog()==DialogResult.OK)Edit(Images.Read(dialog.FileName),"snip",false);
                    return;
                default:Edit(null,command,true);return;
            }
        }

        void Edit(Bitmap image,string mode,bool capture)
        {
            if(Application.OpenForms.OfType<CaptureForm>().Any()){
                if(image!=null)image.Dispose();
                return;
            }
            CaptureForm.ShowLens=Settings.On("lens",true);
            CaptureForm.IncludeCursor=Settings.On("cursor");
            CaptureForm.ColorMode=Settings.Number("color",0,0,3);
            CaptureForm editor=null;
            editor=new CaptureForm(image,mode,(a,b)=>Output(a,b,capture && !editor.FromHistory,editor.CaptureOrigin));
            editor.Show();
        }
    }
}
