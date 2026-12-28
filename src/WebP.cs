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
            int bits=0,n=0;
            Action<int,int> put=(int v,int length)=>{
                bits|=v<<n;
                n+=length;
                while(n>=8){writer.Write((byte)bits);bits>>=8;n-=8;}
            };
            var reversed=new int[256];
            for(int i=0;i<256;i++) for(int j=0;j<8;j++)
                reversed[i]|=((i>>j)&1)<<(7-j);
            var data=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                bool opaque=true;
                for(int y=0;y<h && opaque;y++){
                    byte* p=(byte*)data.Scan0+y*data.Stride;
                    for(int x=0;x<w;x++,p+=4)if(p[3]!=255){opaque=false;break;}
                }
                writer.Write((w-1)|((h-1)<<14)|(opaque?0:1<<28));
                put(0,3);
                int channels=opaque?3:4;
                for(int channel=0;channel<channels;channel++){
                    put(0,1); put(8,4);
                    for(int i=0;i<12;i++)put(i==2 || i==11?1:0,3);
                    put(0,1);
                    for(int i=0;i<256;i++)put(1,1);
                    if(channel==0)put(0,24);
                }
                if(opaque){put(5,3);put(255,8);} // Single alpha symbol, no pixel bits.
                put(1,4);
                var row=new byte[w*channels];
                for(int y=0;y<h;y++){
                    byte* p=(byte*)data.Scan0+y*data.Stride;
                    for(int i=0;i<row.Length;p+=4){
                        // All literal codes are eight bits. Carry the remaining header offset across rows.
                        int rgb=reversed[p[1]] | reversed[p[2]]<<8 | reversed[p[0]]<<16;
                        int packed=bits | rgb<<n;
                        row[i++]=(byte)packed;
                        row[i++]=(byte)(packed>>8);
                        row[i++]=(byte)(packed>>16);
                        bits=packed>>24;
                        if(!opaque){
                            bits|=reversed[p[3]]<<n;
                            row[i++]=(byte)bits;
                            bits>>=8;
                        }
                    }
                    writer.Write(row);
                }
            }finally{bitmap.UnlockBits(data);}
            if(n>0)put(0,8-n);
            int size=(int)stream.Position-20;
            if((size&1)!=0)writer.Write((byte)0);
            stream.Position=4; writer.Write((int)stream.Length-8);
            stream.Position=16; writer.Write(size);
            stream.Position=stream.Length;
        }
    }
}
