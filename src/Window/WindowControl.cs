using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed partial class TrayApplicationContext : ApplicationContext
    {
        private const int BalloonTimeoutMs = 1500;
        private const int MaxTooltipLength = 63;
        private const int MaxBalloonTitleLength = 60;
        private const int MaxBalloonTextLength = 240;
        private const int MaxMenuItemTitleLength = 50;
        private static readonly UIntPtr CompensatingMouseEventMarker = new UIntPtr(0x57544D55u);

        private readonly WindowService _windows;
        private readonly AutostartManager _autostart;
        private readonly MessageWindow _messageWindow;
        private readonly MouseHook _mouseHook;
        private readonly WindowMenu _windowMenu;
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ToolStripMenuItem _pickModeItem;
        private readonly ToolStripMenuItem _pinnedListMenu;
        private readonly ToolStripMenuItem _unpinAllItem;
        private readonly ToolStripMenuItem _autostartItem;
        private readonly ToolStripMenuItem _adminItem;
        private readonly System.Windows.Forms.Timer _pickTimer;
        private MenuActivatorForm _menuActivator;
        private MouseRepairForm _mouseRepairForm;
        private Process captionOwner;

        private void UpdateHook()
        {
            if (_cleanedUp) return;
            bool need=_pickMode || Settings.On("super");
            if (!need && Settings.On("caption",true))
            {
                IntPtr other=Program.FindWindow(null,"WindowTopMost.MessageWindow");
                need=other==IntPtr.Zero;
                if(!need && captionOwner==null){
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(other,out pid);
                    try{
                        captionOwner=Process.GetProcessById((int)pid);
                        IntPtr target=_messageWindow.Handle;
                        captionOwner.Exited+=delegate{NativeMethods.PostMessage(target,NativeMethods.WM_APP+5,IntPtr.Zero,IntPtr.Zero);};
                        captionOwner.EnableRaisingEvents=true;
                    }catch(ArgumentException){need=true;}
                    catch(Win32Exception){need=true;}
                    catch(InvalidOperationException){need=true;}
                }
            }
            if(!need)_mouseHook.Dispose();
            else if(!_mouseHook.Install())Notify("点选及标题栏功能不可用。");
        }

        private PickHintForm _hintForm;
        private bool _pickMode;
        private bool _swallowLeftUp;
        private bool _swallowRightUp;
        private bool _exitRequested;
        private bool _cleanedUp;
        private IntPtr _pendingCaptionWindow;
        private IntPtr _pendingPickWindow;
        private IntPtr _pendingMenuWindow;
        private NativeMethods.POINT _pendingMenuPoint;

        private void OnMessageReceived(int message, IntPtr wParam, IntPtr lParam)
        {
            if(message==NativeMethods.WM_APP+5){
                if(captionOwner!=null){captionOwner.Dispose();captionOwner=null;}
                UpdateHook();
            }
            else if(message==0x001A && Settings.Get("theme","system")=="system"){
                Ui.Refresh();
                foreach(Form f in Application.OpenForms){
                    var prefs=f as Preferences;
                    if(prefs!=null)prefs.RefreshPage();
                    else f.Invalidate();
                }
            }
            else if (message == NativeMethods.WM_HOTKEY)
            {
                var action=keys.Match(wParam.ToInt32());
                if (action!=null && !_pickMode) OnHotkey(action);
            }
            else if (message==Program.CommandMessage)
            {
                int i=wParam.ToInt32();
                if(i>=0 && i<Program.Commands.Length) Dispatch(Program.Commands[i]);
            }
            else if (message == NativeMethods.WM_APP_SHOW_CAPTION_MENU)
            {
                IntPtr target = _pendingMenuWindow;
                NativeMethods.POINT point = _pendingMenuPoint;
                _pendingMenuWindow = IntPtr.Zero;
                if (target != IntPtr.Zero)
                {
                    try
                    {
                        if(_menuActivator==null)_menuActivator=new MenuActivatorForm();
                        _menuActivator.ActivateAt(point);
                        RepairSwallowedMouseButton(true);
                        _windowMenu.ShowForWindow(target, point, _menuActivator.Handle);
                    }
                    finally
                    {
                        _menuActivator.RestoreForeground(target);
                    }
                }
                UpdateTrayVisual();
            }
            else if (message == NativeMethods.WM_APP_PICK_CLICK)
            {
                IntPtr target = _pendingPickWindow;
                _pendingPickWindow = IntPtr.Zero;
                CancelPickMode();
                RepairSwallowedMouseButton(false);
                if (target != IntPtr.Zero)
                {
                    ToggleTopMostAndReport(target);
                }
            }
            else if (message == NativeMethods.WM_APP_CANCEL_PICK)
            {
                CancelPickMode();
                RepairSwallowedMouseButton(true);
            }
            else if (message == NativeMethods.WM_APP_EXIT)
            {
                RequestExit();
            }
        }

        private void ToggleTopMostAndReport(IntPtr target)
        {
            ToggleResult result = _windows.ToggleTopMost(target);
            if (!result.Success)
            {
                if (result.ErrorCode == NativeMethods.ERROR_ACCESS_DENIED)
                {
                    ShowBalloon(
                        "无法操作该窗口",
                        "该窗口以管理员权限运行，请从托盘菜单选择“以管理员身份重启”后再试。",
                        ToolTipIcon.Warning);
                }
                else if(result.ErrorCode==0)
                {
                    ShowBalloon("置顶状态未改变","请先切换到目标窗口，再用窗口置顶快捷键重试。",ToolTipIcon.Warning);
                }
                else if (result.ErrorCode != NativeMethods.ERROR_INVALID_HANDLE)
                {
                    ShowBalloon(
                        "置顶失败",
                        "无法修改窗口“" + result.Title + "”的置顶状态（错误码 " + result.ErrorCode + "）。",
                        ToolTipIcon.Warning);
                }
                return;
            }
            UpdateTrayVisual();
            if (result.Pinned)
            {
                ShowBalloon("窗口已置顶", result.Title, ToolTipIcon.Info);
            }
            else
            {
                ShowBalloon("已取消置顶", result.Title, ToolTipIcon.Info);
            }
        }

        private void UpdateTrayVisual()
        {
            int count = _windows.PinnedCount;
            _notifyIcon.Text = count == 0 ? "SnapLite · 轻截" : "SnapLite · 已置顶 " + count + " 个窗口";
            _notifyIcon.Icon = Ui.TrayIcon(count!=0);
        }

        private void ShowBalloon(string title, string text, ToolTipIcon icon)
        {
            if (_notifyIcon == null || !_notifyIcon.Visible || (!Settings.On("tips",true) && icon==ToolTipIcon.Info))
            {
                return;
            }
            try
            {
                _notifyIcon.ShowBalloonTip(
                    BalloonTimeoutMs,
                    Truncate(title, MaxBalloonTitleLength),
                    Truncate(text, MaxBalloonTextLength),
                    icon);
            }
            catch
            {
                // A failed balloon tip must not break window operations.
            }
        }

        private static string Truncate(string value, int maxLength)
        {
            if (value == null)
            {
                return "";
            }
            if (value.Length <= maxLength)
            {
                return value;
            }
            if (maxLength <= 1)
            {
                return value.Substring(0, maxLength);
            }
            return value.Substring(0, maxLength - 1) + "…";
        }

        private void AutostartItem_Click(object sender, EventArgs e)
        {
            bool currentlyEnabled = _autostart.IsEnabled();
            string error;
            if (!_autostart.SetEnabled(!currentlyEnabled, out error))
            {
                ShowBalloon("设置开机自启失败", error ?? "未知错误", ToolTipIcon.Warning);
                return;
            }
            ShowBalloon(
                "开机自启",
                currentlyEnabled ? "已关闭开机自启。" : "已开启开机自启。",
                ToolTipIcon.Info);
        }

        private void AdminItem_Click(object sender, EventArgs e)
        {
            if (IsAdministrator())
            {
                return;
            }
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo(Application.ExecutablePath, "--replace");
                startInfo.UseShellExecute = true;
                startInfo.Verb = "runas";
                Process.Start(startInfo);
            }
            catch (Win32Exception)
            {
                return;
            }
            catch
            {
                return;
            }
            NativeMethods.PostMessage(_messageWindow.Handle, NativeMethods.WM_APP_EXIT, IntPtr.Zero, IntPtr.Zero);
        }

        private void RequestExit()
        {
            if (_exitRequested)
            {
                return;
            }
            _exitRequested = true;
            Application.Idle += ExitOnIdle;
        }

        private void ExitOnIdle(object sender, EventArgs e)
        {
            Application.Idle -= ExitOnIdle;
            ExitThread();
        }

        private void PickModeItem_Click(object sender, EventArgs e)
        {
            if (_pickMode)
            {
                CancelPickMode();
            }
            else
            {
                EnterPickMode();
            }
        }

        private void EnterPickMode()
        {
            if (_pickMode)
            {
                return;
            }
            _pickMode = true;
            UpdateHook();
            if(!_mouseHook.IsInstalled){_pickMode=false;return;}
            _swallowLeftUp = false;
            _swallowRightUp = false;
            _pendingCaptionWindow = IntPtr.Zero;
            _pendingPickWindow = IntPtr.Zero;
            if (_hintForm == null || _hintForm.IsDisposed)
            {
                _hintForm = new PickHintForm();
            }
            _hintForm.ShowHint();
            _pickTimer.Start();
        }

        private void CancelPickMode()
        {
            if (!_pickMode)
            {
                return;
            }
            _pickMode = false;
            _pickTimer.Stop();
            UpdateHook();
            if (_hintForm != null && !_hintForm.IsDisposed)
            {
                _hintForm.Hide();
            }
        }

        private void PickTimer_Tick(object sender, EventArgs e)
        {
            if (!_pickMode)
            {
                return;
            }
            if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_ESCAPE) & 0x8000) != 0)
            {
                CancelPickMode();
            }
        }

        private void RepairSwallowedMouseButton(bool rightButton)
        {
            NativeMethods.POINT cursorPoint;
            NativeMethods.GetCursorPos(out cursorPoint);
            if(_mouseRepairForm==null)_mouseRepairForm=new MouseRepairForm();
            _mouseRepairForm.CoverAt(cursorPoint);
            try
            {
                uint eventFlag = rightButton ? NativeMethods.MOUSEEVENTF_RIGHTUP : NativeMethods.MOUSEEVENTF_LEFTUP;
                NativeMethods.mouse_event(eventFlag, 0, 0, 0, CompensatingMouseEventMarker);
                int virtualKey = rightButton ? NativeMethods.VK_RBUTTON : NativeMethods.VK_LBUTTON;
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    if ((NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) == 0)
                    {
                        break;
                    }
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(5);
                }
            }
            finally
            {
                _mouseRepairForm.HideCover();
            }
        }

        private void OnLeftButtonDown(MouseHookEventArgs e)
        {
            if (e.ExtraInfo == CompensatingMouseEventMarker)
            {
                return;
            }
            if (!_pickMode)
            {
                if (!keys.Paused && Settings.On("super") &&
                    ((NativeMethods.GetAsyncKeyState(91) | NativeMethods.GetAsyncKeyState(92)) & 0x8000) != 0)
                {
                    superStart = new System.Drawing.Point(e.Point.X,e.Point.Y);
                    e.Handled = true;
                }
                return;
            }
            e.Handled = true;
            _swallowLeftUp = true;
            _pendingPickWindow = _windows.ResolveWindowAt(e.Point);
        }

        private void OnLeftButtonUp(MouseHookEventArgs e)
        {
            if (e.ExtraInfo == CompensatingMouseEventMarker)
            {
                return;
            }
            if (superStart.HasValue)
            {
                var p=superStart.Value;
                superStart=null;
                e.Handled=true;
                var rect=System.Drawing.Rectangle.FromLTRB(Math.Min(p.X,e.Point.X),Math.Min(p.Y,e.Point.Y),
                    Math.Max(p.X,e.Point.X),Math.Max(p.Y,e.Point.Y));
                if(rect.Width>=3 && rect.Height>=3){
                    CaptureForm.Preset=rect;
                    Schedule("super",30);
                }
                return;
            }
            if (_swallowLeftUp)
            {
                _swallowLeftUp = false;
                e.Handled = true;
                NativeMethods.PostMessage(_messageWindow.Handle, NativeMethods.WM_APP_PICK_CLICK, IntPtr.Zero, IntPtr.Zero);
            }
        }

        private void OnRightButtonDown(MouseHookEventArgs e)
        {
            if (e.ExtraInfo == CompensatingMouseEventMarker)
            {
                return;
            }
            if (_pickMode)
            {
                e.Handled = true;
                _swallowRightUp = true;
                _pendingCaptionWindow = IntPtr.Zero;
                return;
            }
            if (!Settings.On("caption",true) || Program.FindWindow(null,"WindowTopMost.MessageWindow")!=IntPtr.Zero) return;
            IntPtr root = _windows.ResolveWindowAt(e.Point);
            if (root != IntPtr.Zero && _windows.IsCaptionAt(root, e.Point))
            {
                _pendingCaptionWindow = root;
            }
            else
            {
                _pendingCaptionWindow = IntPtr.Zero;
            }
        }

        private void OnRightButtonUp(MouseHookEventArgs e)
        {
            if (e.ExtraInfo == CompensatingMouseEventMarker)
            {
                return;
            }
            if (_swallowRightUp)
            {
                _swallowRightUp = false;
                e.Handled = true;
                NativeMethods.PostMessage(_messageWindow.Handle, NativeMethods.WM_APP_CANCEL_PICK, IntPtr.Zero, IntPtr.Zero);
                return;
            }
            if (_pendingCaptionWindow == IntPtr.Zero)
            {
                return;
            }
            IntPtr target = _pendingCaptionWindow;
            _pendingCaptionWindow = IntPtr.Zero;
            IntPtr rootUnderRelease = _windows.ResolveWindowAt(e.Point);
            if (rootUnderRelease != target || !_windows.IsCaptionAt(target, e.Point))
            {
                return;
            }
            e.Handled = true;
            _pendingMenuWindow = target;
            _pendingMenuPoint = e.Point;
            NativeMethods.PostMessage(_messageWindow.Handle, NativeMethods.WM_APP_SHOW_CAPTION_MENU, IntPtr.Zero, IntPtr.Zero);
        }

        private static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        protected override void ExitThreadCore()
        {
            Cleanup();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Cleanup();
            }
            base.Dispose(disposing);
        }

        private void Cleanup()
        {
            if (_cleanedUp)
            {
                return;
            }
            _cleanedUp = true;
            Application.Idle -= ExitOnIdle;
            _pickMode = false;
            _pickTimer.Stop();
            _pickTimer.Dispose();
            if (_hintForm != null)
            {
                _hintForm.Hide();
                _hintForm.Dispose();
                _hintForm = null;
            }
            if (_mouseRepairForm != null)
            {
                _mouseRepairForm.Hide();
                _mouseRepairForm.Dispose();
            }
            if (_menuActivator != null)
            {
                _menuActivator.Hide();
                _menuActivator.Dispose();
            }
            _mouseHook.Dispose();
            if(captionOwner!=null)captionOwner.Dispose();
            keys.Dispose();
            click.Dispose();
            pending.Dispose();
            cornerTimer.Dispose();
            pins.Dispose();
            _windows.ClearAll();
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.ContextMenuStrip = null;
                _notifyIcon.Dispose();
            }
            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
            }
            if (_messageWindow != null)
            {
                _messageWindow.MessageReceived -= OnMessageReceived;
                _messageWindow.Dispose();
            }
        }
    }
}
