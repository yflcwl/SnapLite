using System;
using System.Linq;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class LocalKey
    {
        public readonly string Id,Label,Setting;
        public readonly Keys Default;
        public readonly int Scope;
        public Keys Value { get { return (Keys)Settings.Number(Setting,(int)Default,0,524287); } }

        LocalKey(string id,string label,Keys key=Keys.None,int scope=1)
        {
            Id=id;Label=label;Default=key;Scope=scope;
            Setting=id=="save"?"saveKey":"local."+id;
        }

        // Scope bits: 1 capture editor, 2 desktop pin. Text entry has its own shortcuts.
        public static readonly LocalKey[] All={
            new LocalKey("save","另存为",Keys.Control|Keys.S,3),new LocalKey("copy","复制",Keys.Control|Keys.C,3),
            new LocalKey("extract","原位提取文字",Keys.None,3),new LocalKey("table","复制表格",Keys.None,3),
            new LocalKey("code","识别二维码或条码",Keys.None,3),new LocalKey("quick","快速保存",Keys.None,3),
            new LocalKey("file","复制为文件",Keys.None,3),new LocalKey("both","复制图片和文件",Keys.None,3),
            new LocalKey("print","打印",Keys.None,3),new LocalKey("send","发送到应用",Keys.None,3),
            new LocalKey("share","系统分享",Keys.None,3),
            new LocalKey("pin","贴到桌面",Keys.Control|Keys.T),new LocalKey("scroll","滚动长截图"),
            new LocalKey("prevHistory","上一张历史",Keys.Oemcomma),new LocalKey("nextHistory","下一张历史",Keys.OemPeriod),
            new LocalKey("refresh","刷新画面",Keys.F5),new LocalKey("pickColor","取色",Keys.I),
            new LocalKey("color","复制像素颜色",Keys.C),new LocalKey("format","切换颜色格式",Keys.F),
            new LocalKey("lens","显示或隐藏放大镜",Keys.L),new LocalKey("select","选择标注",Keys.V),
            new LocalKey("undo","撤销",Keys.Control|Keys.Z),new LocalKey("redo","重做",Keys.Control|Keys.Y),
            new LocalKey("pasteMark","粘贴标注",Keys.Control|Keys.V),new LocalKey("selectAll","全选标注",Keys.Control|Keys.A),
            new LocalKey("duplicate","克隆标注",Keys.Control|Keys.D),new LocalKey("rect","矩形",Keys.R),
            new LocalKey("ellipse","椭圆",Keys.E),new LocalKey("arrow","箭头",Keys.A),new LocalKey("pen","铅笔",Keys.P),
            new LocalKey("text","文字",Keys.T),new LocalKey("number","序号",Keys.N),new LocalKey("mosaic","马赛克",Keys.M),
            new LocalKey("round","圆角矩形"),new LocalKey("line","直线"),new LocalKey("poly","折线"),
            new LocalKey("double","双向箭头"),new LocalKey("reverse","反向箭头"),new LocalKey("marker","马克笔"),
            new LocalKey("highlight","荧光笔"),new LocalKey("eraser","橡皮擦"),new LocalKey("cover","不透明遮挡"),
            new LocalKey("blur","高斯模糊"),new LocalKey("letter","字母序号"),new LocalKey("zoom","放大镜标注"),
            new LocalKey("lasso","自由选中"),new LocalKey("edit","标注或裁剪",Keys.Space,2),
            new LocalKey("note","编辑便签或颜色卡片",Keys.F2,2),new LocalKey("left","向左旋转",Keys.D1,2),
            new LocalKey("right","向右旋转",Keys.D2,2),new LocalKey("horizontal","水平镜像",Keys.D3,2),
            new LocalKey("vertical","垂直镜像",Keys.D4,2),new LocalKey("gray","灰度",Keys.D5,2),
            new LocalKey("invert","反色",Keys.D6,2),new LocalKey("thumbnail","切换缩略图",Keys.None,2),
            new LocalKey("top","切换贴图置顶",Keys.None,2),new LocalKey("lock","锁定贴图位置",Keys.None,2),
            new LocalKey("hide","隐藏当前贴图",Keys.None,2),new LocalKey("pass","鼠标穿透",Keys.None,2),
            new LocalKey("actual","恢复原始尺寸",Keys.None,2),new LocalKey("allPins","选择全部贴图",Keys.Control|Keys.A,2)
        };

        public bool Allowed(Keys key,Hotkeys hot)
        {
            if(key==Keys.None)return true;
            if(key==Keys.Escape || key==Keys.Enter || key==Keys.Apps || key==Keys.Delete ||
               key==Keys.OemOpenBrackets || key==Keys.OemCloseBrackets || key==(Keys.Control|Keys.Shift|Keys.Z) ||
               (Scope==1 && key==Keys.Space) || ((int)(key&Keys.KeyCode)>=(int)Keys.Left && (int)(key&Keys.KeyCode)<=(int)Keys.Down))return false;
            return !hot.Bindings.Contains(key) && !All.Any(x=>x!=this && (x.Scope&Scope)!=0 && x.Value==key);
        }

        public static LocalKey Find(Keys key,int scope)
        {
            if(key!=Keys.None)foreach(var action in All)if((action.Scope&scope)!=0 && action.Value==key)return action;
            return null;
        }

        public static string Hint(string id)
        {
            var action=Array.Find(All,x=>x.Id==id);
            return action==null || action.Value==Keys.None?"":Hotkeys.Display(action.Value);
        }
    }
}
