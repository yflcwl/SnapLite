using System;
using System.Runtime.InteropServices;

namespace SnapLite
{
    internal sealed class MouseHookEventArgs
    {
        public NativeMethods.POINT Point;
        public UIntPtr ExtraInfo;
        public bool Handled;

        public MouseHookEventArgs(NativeMethods.POINT point, UIntPtr extraInfo)
        {
            Point = point;
            ExtraInfo = extraInfo;
        }
    }

    internal sealed class MouseHook : IDisposable
    {
        private readonly NativeMethods.LowLevelMouseProc _procedure;
        private IntPtr _handle;

        public event Action<MouseHookEventArgs> LeftButtonDown;
        public event Action<MouseHookEventArgs> LeftButtonUp;
        public event Action<MouseHookEventArgs> RightButtonDown;
        public event Action<MouseHookEventArgs> RightButtonUp;

        public MouseHook()
        {
            _procedure = HookProcedure;
        }

        public bool IsInstalled
        {
            get { return _handle != IntPtr.Zero; }
        }

        public bool Install()
        {
            if (_handle != IntPtr.Zero)
            {
                return true;
            }
            IntPtr module = NativeMethods.GetModuleHandle(null);
            _handle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _procedure, module, 0);
            return _handle != IntPtr.Zero;
        }

        private IntPtr HookProcedure(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int message = wParam.ToInt32();
                Action<MouseHookEventArgs> handler = null;
                if (message == NativeMethods.WM_LBUTTONDOWN)
                {
                    handler = LeftButtonDown;
                }
                else if (message == NativeMethods.WM_LBUTTONUP)
                {
                    handler = LeftButtonUp;
                }
                else if (message == NativeMethods.WM_RBUTTONDOWN)
                {
                    handler = RightButtonDown;
                }
                else if (message == NativeMethods.WM_RBUTTONUP)
                {
                    handler = RightButtonUp;
                }
                if (handler != null)
                {
                    NativeMethods.MSLLHOOKSTRUCT info = (NativeMethods.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.MSLLHOOKSTRUCT));
                    MouseHookEventArgs args = new MouseHookEventArgs(info.pt, info.dwExtraInfo);
                    handler(args);
                    if (args.Handled)
                    {
                        return new IntPtr(1);
                    }
                }
            }
            return NativeMethods.CallNextHookEx(_handle, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_handle);
                _handle = IntPtr.Zero;
            }
        }
    }
}
