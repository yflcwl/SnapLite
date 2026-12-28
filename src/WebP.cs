using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace SnapLite
{
    // VP8L literal-only stream. One fixed prefix table per channel, no prediction or dictionary.
    internal static class WebP
    {
        public static unsafe void Encode(Bitmap bitmap,Stream stream)
        {
            int w=bitmap.Width,h=bitmap.Height;
            if(w>16384 || h>16384) throw new ArgumentException("WebP 单边不能超过 16384 像素。");
            var writer=new BinaryWriter(stream);
            writer.Write(0x46464952); writer.Write(0);
            writer.Write(0x50424557); writer.Write(0x4c385056); writer.Write(0);
            writer.Write((byte)0x2f);
            writer.Write((w-1)|((h-1)<<14)|(1<<28));
            int bits=0,n=0;
            Action<int,int> put=(int v,int length)=>{
                bits|=v<<n;
                n+=length;
                while(n>=8){writer.Write((byte)bits);bits>>=8;n-=8;}
            };
            put(0,3);
            for(int channel=0;channel<4;channel++){
                put(0,1); put(8,4);
                for(int i=0;i<12;i++)put(i==2 || i==11?1:0,3);
                put(0,1);
                for(int i=0;i<256;i++)put(1,1);
                if(channel==0)put(0,24);
            }
            put(1,4);
            var reversed=new int[256];
            for(int i=0;i<256;i++) for(int j=0;j<8;j++)
                reversed[i]|=((i>>j)&1)<<(7-j);
            var data=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                for(int y=0;y<h;y++){
                    byte* p=(byte*)data.Scan0+y*data.Stride;
                    for(int x=0;x<w;x++,p+=4){
                        put(reversed[p[1]],8);put(reversed[p[2]],8);
                        put(reversed[p[0]],8);put(reversed[p[3]],8);
                    }
                }
            }finally{bitmap.UnlockBits(data);}
            if(n>0)put(0,8-n);
            int size=(int)stream.Position-20;
            if((size&1)!=0)writer.Write((byte)0);
            stream.Position=4; writer.Write((int)stream.Length-8);
            stream.Position=16; writer.Write(size);
        }
    }
}
