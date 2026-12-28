using System;

namespace SnapLite
{
    internal sealed class WindowMenu
    {
        private const int ToggleCommandId = 0x1F01;
        private const int FallbackToggleId = 1;

        private readonly WindowService _windows;
        private readonly Action<IntPtr> _toggleTopMost;

        public WindowMenu(WindowService windows, Action<IntPtr> toggleTopMost)
        {
            _windows = windows;
            _toggleTopMost = toggleTopMost;
        }

        public void ShowForWindow(IntPtr target, NativeMethods.POINT point, IntPtr ownerHandle)
        {
            if (!_windows.IsSelectableWindow(target))
            {
                return;
            }
            if (TryShowNativeSystemMenu(target, point, ownerHandle))
            {
                return;
            }
            ShowFallbackMenu(target, point, ownerHandle);
        }

        private bool TryShowNativeSystemMenu(IntPtr target, NativeMethods.POINT point, IntPtr ownerHandle)
        {
            long style = NativeMethods.GetWindowLongPtr(target, NativeMethods.GWL_STYLE).ToInt64();
            if ((style & NativeMethods.WS_SYSMENU) == 0)
            {
                return false;
            }
            IntPtr menu = NativeMethods.GetSystemMenu(target, false);
            if (menu == IntPtr.Zero)
            {
                return false;
            }
            string label = WindowService.IsTopMost(target) ? "取消窗口置顶" : "窗口置顶";
            UIntPtr toggleId = new UIntPtr((uint)ToggleCommandId);
            if (!NativeMethods.InsertMenu(menu, 0, NativeMethods.MF_BYPOSITION | NativeMethods.MF_STRING, toggleId, label))
            {
                return false;
            }
            bool separatorInserted = NativeMethods.InsertMenu(menu, 1, NativeMethods.MF_BYPOSITION | NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);
            int command = NativeMethods.TrackPopupMenuEx(
                menu,
                NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_RIGHTBUTTON,
                point.X,
                point.Y,
                ownerHandle,
                IntPtr.Zero);
            NativeMethods.DeleteMenu(menu, (uint)ToggleCommandId, NativeMethods.MF_BYCOMMAND);
            if (separatorInserted)
            {
                NativeMethods.DeleteMenu(menu, 0, NativeMethods.MF_BYPOSITION);
            }
            if (command != 0)
            {
                DispatchCommand(target, command);
            }
            return true;
        }

        private void ShowFallbackMenu(IntPtr target, NativeMethods.POINT point, IntPtr ownerHandle)
        {
            IntPtr menu = NativeMethods.CreatePopupMenu();
            if (menu == IntPtr.Zero)
            {
                return;
            }
            try
            {
                bool topMost = WindowService.IsTopMost(target);
                NativeMethods.AppendMenu(
                    menu,
                    NativeMethods.MF_STRING,
                    new UIntPtr((uint)FallbackToggleId),
                    topMost ? "取消窗口置顶" : "窗口置顶");
                NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);

                bool iconic = NativeMethods.IsIconic(target);
                bool zoomed = NativeMethods.IsZoomed(target);
                AppendCommand(menu, NativeMethods.SC_RESTORE, "还原", iconic || zoomed);
                AppendCommand(menu, NativeMethods.SC_MOVE, "移动", !iconic && !zoomed);
                AppendCommand(menu, NativeMethods.SC_SIZE, "大小", !iconic && !zoomed);
                AppendCommand(menu, NativeMethods.SC_MINIMIZE, "最小化", !iconic);
                AppendCommand(menu, NativeMethods.SC_MAXIMIZE, "最大化", !iconic && !zoomed);
                NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);
                AppendCommand(menu, NativeMethods.SC_CLOSE, "关闭", true);

                int command = NativeMethods.TrackPopupMenuEx(
                    menu,
                    NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_RIGHTBUTTON,
                    point.X,
                    point.Y,
                    ownerHandle,
                    IntPtr.Zero);
                if (command == FallbackToggleId)
                {
                    _toggleTopMost(target);
                }
                else if (command != 0)
                {
                    PostSystemCommand(target, command);
                }
            }
            finally
            {
                NativeMethods.DestroyMenu(menu);
            }
        }

        private static void AppendCommand(IntPtr menu, int commandId, string text, bool enabled)
        {
            uint flags = NativeMethods.MF_STRING;
            if (!enabled)
            {
                flags |= NativeMethods.MF_GRAYED;
            }
            NativeMethods.AppendMenu(menu, flags, new UIntPtr((uint)commandId), text);
        }

        private void DispatchCommand(IntPtr target, int command)
        {
            if (command == ToggleCommandId)
            {
                _toggleTopMost(target);
            }
            else
            {
                PostSystemCommand(target, command);
            }
        }

        private static void PostSystemCommand(IntPtr target, int command)
        {
            NativeMethods.PostMessage(target, NativeMethods.WM_SYSCOMMAND, new IntPtr(command), IntPtr.Zero);
        }
    }
}
