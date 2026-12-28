using System.Collections.Specialized;
using System.Drawing;
using System.Windows.Forms;

namespace SnapLite
{
    // Test builds use an in-memory WinForms data object to leave the desktop clipboard untouched.
    internal static class Clipboard
    {
        static DataObject data=new DataObject();
        public static void SetText(string value){data=new DataObject();data.SetText(value);}
        public static bool ContainsText(){return data.ContainsText();}
        public static string GetText(){return data.GetText();}
        public static Image GetImage(){return data.GetImage();}
        public static bool ContainsFileDropList(){return data.ContainsFileDropList();}
        public static StringCollection GetFileDropList(){return data.GetFileDropList();}
        public static IDataObject GetDataObject(){return data;}
        public static void SetDataObject(DataObject value,bool copy,int retries,int delay){data=value;}
    }
}
