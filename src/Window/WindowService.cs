using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SnapLite
{
    internal sealed class ToggleResult
    {
        public bool Success;
        public bool Pinned;
        public string Title;
        public int ErrorCode;
    }

    internal sealed class PinnedWindowInfo
    {
        public IntPtr Handle { get; private set; }
        public string Title { get; private set; }

        public PinnedWindowInfo(IntPtr handle, string title)
        {
            Handle = handle;
            Title = title;
        }
    }

    internal sealed partial class WindowService
    {
        private static readonly string[] ShellWindowClasses = new string[]
        {
            "Progman",
            "WorkerW",
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "ForegroundStaging",
            "MultitaskingViewFrame",
            "NotifyIconOverflowWindow",
            "TopLevelWindowForOverflowXamlIsland"
        };

        private readonly Dictionary<IntPtr, uint> _pinned = new Dictionary<IntPtr, uint>();
        private readonly int _ownProcessId;

        public WindowService()
        {
            _ownProcessId = Process.GetCurrentProcess().Id;
        }

        public static bool IsTopMost(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero)
            {
                return false;
            }
            long exStyle = NativeMethods.GetWindowLongPtr(hWnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            return (exStyle & NativeMethods.WS_EX_TOPMOST) != 0;
        }

        public bool IsSelectableWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd) || !NativeMethods.IsWindowVisible(hWnd))
            {
                return false;
            }
            if (IsOwnProcessWindow(hWnd))
            {
                return false;
            }
            if (IsShellWindow(hWnd))
            {
                return false;
            }
            return true;
        }

        public IntPtr ResolveWindowAt(NativeMethods.POINT point)
        {
            IntPtr hit = NativeMethods.WindowFromPoint(point);
            if (hit == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }
            IntPtr root = NativeMethods.GetAncestor(hit, NativeMethods.GA_ROOT);
            if (root == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }
            return IsSelectableWindow(root) ? root : IntPtr.Zero;
        }

        public bool IsCaptionAt(IntPtr root, NativeMethods.POINT point)
        {
            if (!IsSelectableWindow(root))
            {
                return false;
            }
            IntPtr lParam = MakeLParam(point.X, point.Y);
            IntPtr result;
            IntPtr succeeded = NativeMethods.SendMessageTimeout(
                root,
                NativeMethods.WM_NCHITTEST,
                IntPtr.Zero,
                lParam,
                NativeMethods.SMTO_ABORTIFHUNG,
                80,
                out result);
            if (succeeded == IntPtr.Zero)
            {
                return false;
            }
            return result.ToInt64() == NativeMethods.HTCAPTION;
        }

        public string GetWindowTitle(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero)
            {
                return "";
            }
            int length = NativeMethods.GetWindowTextLength(hWnd);
            if (length > 0)
            {
                StringBuilder builder = new StringBuilder(length + 1);
                NativeMethods.GetWindowText(hWnd, builder, builder.Capacity);
                string title = builder.ToString().Trim();
                if (title.Length > 0)
                {
                    return title;
                }
            }
            string className = GetWindowClassName(hWnd);
            return className.Length > 0 ? className : "未命名窗口";
        }

        public ToggleResult ToggleTopMost(IntPtr hWnd)
        {
            ToggleResult result = new ToggleResult();
            result.Title = GetWindowTitle(hWnd);
            if (!IsSelectableWindow(hWnd))
            {
                result.ErrorCode = NativeMethods.ERROR_INVALID_HANDLE;
                return result;
            }
            bool currentlyTopMost = IsTopMost(hWnd);
            IntPtr insertAfter = currentlyTopMost ? NativeMethods.HWND_NOTOPMOST : NativeMethods.HWND_TOPMOST;
            uint flags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE;
            if (!NativeMethods.SetWindowPos(hWnd, insertAfter, 0, 0, 0, 0, flags))
            {
                result.ErrorCode = Marshal.GetLastWin32Error();
                return result;
            }
            if (IsTopMost(hWnd)==currentlyTopMost)
            {
                result.ErrorCode=NativeMethods.IsWindow(hWnd)?0:NativeMethods.ERROR_INVALID_HANDLE;
                return result;
            }
            result.Success = true;
            result.Pinned = !currentlyTopMost;
            if (result.Pinned)
            {
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd,out pid);
                _pinned[hWnd] = pid;
                Decorate(hWnd);
            }
            else
            {
                Restore(hWnd);
                _pinned.Remove(hWnd);
            }
            return result;
        }

        public List<PinnedWindowInfo> GetPinnedWindows()
        {
            Prune();
            List<PinnedWindowInfo> list = new List<PinnedWindowInfo>();
            foreach (KeyValuePair<IntPtr, uint> pair in _pinned)
            {
                list.Add(new PinnedWindowInfo(pair.Key, GetWindowTitle(pair.Key)));
            }
            return list;
        }

        public int PinnedCount
        {
            get
            {
                Prune();
                return _pinned.Count;
            }
        }

        public int ClearAll()
        {
            int cleared = 0;
            List<IntPtr> handles = new List<IntPtr>(_pinned.Keys);
            Prune();
            uint flags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE;
            foreach (IntPtr hWnd in handles)
            {
                if (!Owns(hWnd) || !IsTopMost(hWnd))
                {
                    continue;
                }
                if (NativeMethods.SetWindowPos(hWnd, NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0, flags) && !IsTopMost(hWnd))
                {
                    Restore(hWnd);
                    _pinned.Remove(hWnd);
                    cleared++;
                }
            }
            return cleared;
        }

        public bool Owns(IntPtr hwnd)
        {
            uint pid,original;
            NativeMethods.GetWindowThreadProcessId(hwnd,out pid);
            return _pinned.TryGetValue(hwnd,out original) && original==pid && pid!=0;
        }

        private void Prune()
        {
            List<IntPtr> dead = null;
            foreach (IntPtr hWnd in _pinned.Keys)
            {
                if (!Owns(hWnd) || !IsTopMost(hWnd))
                {
                    if (dead == null)
                    {
                        dead = new List<IntPtr>();
                    }
                    dead.Add(hWnd);
                }
            }
            if (dead != null)
            {
                foreach (IntPtr hWnd in dead)
                {
                    Restore(hWnd);
                _pinned.Remove(hWnd);
                }
            }
        }

        private bool IsOwnProcessWindow(IntPtr hWnd)
        {
            uint processId;
            NativeMethods.GetWindowThreadProcessId(hWnd, out processId);
            return unchecked((int)processId) == _ownProcessId;
        }

        private static bool IsShellWindow(IntPtr hWnd)
        {
            string className = GetWindowClassName(hWnd);
            for (int i = 0; i < ShellWindowClasses.Length; i++)
            {
                if (string.Equals(className, ShellWindowClasses[i], StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetWindowClassName(IntPtr hWnd)
        {
            StringBuilder builder = new StringBuilder(256);
            int length = NativeMethods.GetClassName(hWnd, builder, builder.Capacity);
            return length > 0 ? builder.ToString(0, length) : "";
        }

        private static IntPtr MakeLParam(int x, int y)
        {
            int packed = unchecked((y << 16) | (x & 0xFFFF));
            return new IntPtr(packed);
        }
    }
}
