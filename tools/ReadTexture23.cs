using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using AssetRipper.TextureDecoder.Bc;
using AssetRipper.TextureDecoder.Rgb.Formats;
public sealed class SourceTexture {
    public byte[] Bgra;
    public int Width,Height;
    public string Format;
    public SourceTexture(string file) {
        var data=File.ReadAllBytes(file);
        foreach(Match hit in Regex.Matches(Encoding.ASCII.GetString(data,0,Math.Min(data.Length,12000)), @"PF_(B8G8R8A8|BC7|DXT1|DXT5)\x00")){
            int pos=hit.Index, mip=pos+hit.Length+12;
            if(pos<16||mip+20>data.Length||BitConverter.ToInt32(data,pos-4)!=hit.Length)continue;
            int w=BitConverter.ToInt32(data,pos-16),h=BitConverter.ToInt32(data,pos-12);
            if(w<4||h<4||w>8192||h>8192)continue;
            int len=BitConverter.ToInt32(data,mip+4);
            string fmt=hit.Groups[1].Value;
            int wanted=fmt=="B8G8R8A8"?w*h*4:(w+3)/4*((h+3)/4)*(fmt=="DXT1"?8:16);
            if(len!=wanted||len!=BitConverter.ToInt32(data,mip+8))continue;
            bool external=(BitConverter.ToInt32(data,mip)&256)!=0;
            int start=external?checked((int)BitConverter.ToInt64(data,mip+12)):mip+20;
            if(external)data=File.ReadAllBytes(Path.ChangeExtension(file,".ubulk"));
            if(start<0||start>data.Length-len)throw new InvalidDataException(file);
            var input=new ReadOnlySpan<byte>(data,start,len);
            if(fmt=="BC7")Bc7.Decompress<ColorBGRA<byte>,byte>(input,w,h,out Bgra);
            else if(fmt=="DXT1")Bc1.Decompress<ColorBGRA<byte>,byte>(input,w,h,out Bgra);
            else if(fmt=="DXT5")Bc3.Decompress<ColorBGRA<byte>,byte>(input,w,h,out Bgra);
            else Bgra=input.ToArray();
            Format=fmt;Width=w;Height=h;
            return;
        }
        throw new InvalidDataException("No supported 2D texture in "+file);
    }
    public int[] Bounds(int threshold=10){
        int a=Width,b=Height,c=-1,d=-1;
        for(int y=0,i=3;y<Height;y++)
        for(int x=0;x<Width;x++,i+=4){
            if(Bgra[i]<threshold)continue;
            if(x<a)a=x;if(y<b)b=y;if(x>c)c=x;if(y>d)d=y;
        }
        return new int[]{a,b,c-a+1,d-b+1};
    }


    // The portrait material treats mid-alpha as solid. The moving facial sprites
    // in the original pack share the same screen-space coordinate system.
    public void PortraitLayer(string file,int x,int y) {
        var p=new SourceTexture(file);
        if(p.Width!=512||p.Height!=256||x+p.Width>Width||y+p.Height>Height)return;
        for(int j=0;j<p.Height;j++)for(int i=0;i<p.Width;i++){
            int dst=((y+j)*Width+x+i)*4,src=(j*p.Width+i)*4;
            int a=Math.Min(255,2*p.Bgra[src+3]);
            if(a==0)continue;
            for(int k=0;k<3;k++)Bgra[dst+k]=(byte)((p.Bgra[src+k]*a+Bgra[dst+k]*(255-a)+127)/255);
            Bgra[dst+3]=Math.Max(Bgra[dst+3],p.Bgra[src+3]);
        }
    }
    public void PortraitOpacity(){
        for(int i=3;i<Bgra.Length;i+=4)Bgra[i]=(byte)Math.Min(255,Bgra[i]*2);
    }
}
