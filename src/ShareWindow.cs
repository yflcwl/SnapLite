using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Forms;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;

namespace SnapLite
{
    internal sealed class ShareWindow : Form
    {
        [ComImport,Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShare
        {
            IntPtr GetForWindow(IntPtr hwnd,ref Guid iid);
            void ShowShareUIForWindow(IntPtr hwnd);
        }

        DataTransferManager manager;
        IRandomAccessStream data;

        public static void Open(Bitmap image)
        {
            var f=new ShareWindow();
            Ui.Style(f);
            f.Text="系统分享 · SnapLite";
            f.ClientSize=new Size(480,320);
            var preview=new PictureBox{Dock=DockStyle.Fill,Image=new Bitmap(image),SizeMode=PictureBoxSizeMode.Zoom};
            var button=Ui.Button("选择分享目标",true);
            button.Dock=DockStyle.Bottom;
            button.Click+=delegate{f.Send(preview.Image);};
            f.Controls.Add(preview);
            f.Controls.Add(button);
            f.FormClosed+=delegate{
                if(f.manager!=null)f.manager.DataRequested-=f.Request;
                if(f.data!=null)f.data.Dispose();
                preview.Image.Dispose();
            };
            f.Show();
        }

        void Request(DataTransferManager sender,DataRequestedEventArgs args)
        {
            args.Request.Data.Properties.Title="SnapLite";
            args.Request.Data.SetBitmap(RandomAccessStreamReference.CreateFromStream(data));
        }
        internal static IRandomAccessStream Encode(Image image)
        {
            var stream=new InMemoryRandomAccessStream();
            try{
                using(var output=stream.GetOutputStreamAt(0).AsStreamForWrite())
                    image.Save(output,System.Drawing.Imaging.ImageFormat.Png);
                return stream;
            }catch{stream.Dispose();throw;}
        }
        void Send(Image image)
        {
            try{
                var factory=(IShare)WindowsRuntimeMarshal.GetActivationFactory(typeof(DataTransferManager));
                if(manager==null){
                    Guid id=new Guid("A5CAEE9B-8708-49D1-8D36-67D25A8DA00C");
                    var pointer=factory.GetForWindow(Handle,ref id);
                    try{manager=(DataTransferManager)Marshal.GetObjectForIUnknown(pointer);}
                    finally{Marshal.Release(pointer);}
                    manager.DataRequested+=Request;
                }
                if(data==null)data=Encode(image);
                data.Seek(0);
                factory.ShowShareUIForWindow(Handle);
            }catch(Exception ex){if(!IsDisposed)Ui.Error(ex);}
        }
    }
}
