using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace SnapLite
{
    internal partial class CaptureForm
    {
        // A provider may stall inside a single COM call. Never queue more probes behind it.
        static void QueryControls(WeakReference owner, IntPtr window, Point cursor, Rectangle screen, Rectangle parent, int request)
        {
            if (Interlocked.CompareExchange(ref queryingControls, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var timer = Stopwatch.StartNew();
                    var levels = new List<Rectangle>();
                    var cache = new CacheRequest();
                    cache.Add(AutomationElement.BoundingRectangleProperty);
                    var walker = TreeWalker.RawViewWalker;
                    var current = AutomationElement.FromHandle(window);
                    int remaining = 96;
                    const int deadline = 4000;
                    Func<bool> active = delegate
                    {
                        var capture = owner.Target as CaptureForm;
                        return capture != null && capture.controlRequest == request && timer.ElapsedMilliseconds < deadline;
                    };
                    for (int depth = 0; current != null && depth < 12 && remaining > 0 && active(); depth++)
                    {
                        var child = walker.GetFirstChild(current, cache);
                        current = null;
                        while (child != null && remaining-- > 0 && active())
                        {
                            var r = child.Cached.BoundingRectangle;
                            if (!r.IsEmpty)
                            {
                                Rectangle bounds = Rectangle.FromLTRB((int)Math.Floor(r.Left), (int)Math.Floor(r.Top),
                                    (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom));
                                bounds = Rectangle.Intersect(parent, LocalArea(bounds, screen));
                                if (bounds.Contains(cursor))
                                {
                                    if (bounds != parent) levels.Add(bounds);
                                    parent = bounds;
                                    current = child;
                                    break;
                                }
                            }
                            if (remaining > 0) child = walker.GetNextSibling(child, cache);
                        }
                    }
                    var form = owner.Target as CaptureForm;
                    if (form == null || !form.IsHandleCreated || !active()) return;
                    form.BeginInvoke((MethodInvoker)delegate
                    {
                        if (form.IsDisposed || form.controlRequest != request || !form.live || form.picking ||
                            form.area != Rectangle.Empty || form.drag != "" || form.mouse != cursor || form.controlWindow != window) return;
                        form.controlWindow = IntPtr.Zero;
                        if (levels.Count == 0) return;
                        form.windows.AddRange(levels);
                        form.level++;
                        form.Invalidate();
                    });
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
                catch (COMException) { }
                catch (UnauthorizedAccessException) { }
                catch (TimeoutException) { }
                catch (NotSupportedException) { }
                finally { Interlocked.Exchange(ref queryingControls, 0); }
            });
        }
    }
}
