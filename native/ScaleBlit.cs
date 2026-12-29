using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

// The layered window already owns a top-down, premultiplied BGRA DIB.
// For unrotated enlargements sample directly into it, retaining the fractional
// destination anchor. GDI+ still handles minification, tilt and effects.
sealed partial class Layer {
    readonly IntPtr pixels;
    int[] sourceRow, resultRow, xIndex, xWeight;
    ulong[] rowA,rowB;
    const ulong Mask=0x00ff00ff00ff00ffUL;
    const ulong Half=0x0080008000800080UL;

    // Each of the four 16-bit lanes stays below 65536 even at full opacity.
    static ulong Expand(int pixel){
        ulong v=(uint)pixel;
        return (v|(v<<24))&Mask;
    }
    static ulong Mix(ulong a,ulong b,int weight){
        return ((a*(uint)(256-weight)+b*(uint)weight+Half)>>8)&Mask;
    }
    void SampleRow(BitmapData bits,int sourceY,int count,ulong[] output){
        Marshal.Copy(IntPtr.Add(bits.Scan0,sourceY*bits.Stride),sourceRow,0,bits.Width);
        for(int x=0;x<count;x++){
            int k=xIndex[x];
            int a=sourceRow[k],b=sourceRow[k+1];
            output[x]=a==b?Expand(a):Mix(Expand(a),Expand(b),xWeight[x]);
        }
    }
    public void Enlarge(Bitmap bmp,RectangleF dst){
        int w=bmp.Width,h=bmp.Height,sw=surface.Width,sh=surface.Height;
        int left=Math.Max(0,(int)Math.Floor(dst.Left)),right=Math.Min(sw,(int)Math.Ceiling(dst.Right));
        int top=Math.Max(0,(int)Math.Floor(dst.Top)),bottom=Math.Min(sh,(int)Math.Ceiling(dst.Bottom));
        int count=right-left;
        if(count<=0||bottom<=top)return;
        if(resultRow==null){
            sourceRow=new int[sw];resultRow=new int[sw];xIndex=new int[sw];xWeight=new int[sw];
            rowA=new ulong[sw];rowB=new ulong[sw];
        }
        double sx=w/(double)dst.Width,sy=h/(double)dst.Height;
        for(int i=0;i<count;i++){
            double fx=Math.Max(0,Math.Min(w-1,(left+i+.5-dst.Left)*sx-.5));
            xIndex[i]=Math.Min((int)fx,w-2);
            xWeight[i]=(int)((fx-xIndex[i])*256+.5);
        }
        g.Flush(FlushIntention.Sync);
        var bits=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try{
            int previous=-2;
            for(int y=top;y<bottom;y++){
                double fy=Math.Max(0,Math.Min(h-1,(y+.5-dst.Top)*sy-.5));
                int sourceY=Math.Min((int)fy,h-2);
                if(sourceY!=previous){
                    if(sourceY==previous+1){
                        var tmp=rowA;rowA=rowB;rowB=tmp;
                    }else SampleRow(bits,sourceY,count,rowA);
                    SampleRow(bits,sourceY+1,count,rowB);
                    previous=sourceY;
                }
                int weight=(int)((fy-sourceY)*256+.5);
                for(int x=0;x<count;x++){
                    ulong color=Mix(rowA[x],rowB[x],weight);
                    resultRow[x]=unchecked((int)(color|(color>>24)));
                }
                Marshal.Copy(resultRow,0,IntPtr.Add(pixels,(y*sw+left)*4),count);
            }
        }finally{bmp.UnlockBits(bits);}
    }
}
