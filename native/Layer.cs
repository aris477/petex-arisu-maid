using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.ComponentModel;

sealed partial class Layer : IDisposable {
    [StructLayout(LayoutKind.Sequential, Pack=1)]
    struct Blend { public byte op,flags,alpha,format; }
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public uint bytes;
        public int w,h;
        public ushort planes,bits;
        public uint compression,size;
        public int x,y;
        public uint used,important;
    }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Header info,uint usage,out IntPtr ptr,IntPtr section,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr b);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr b);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,ref Point pt,ref Size size,IntPtr src,ref Point origin,int color,ref Blend blend,uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p,uint flags);
    [DllImport("Shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint dx,out uint dy);
    public static float Scale(Point p){
        uint x,y;
        try{if(GetDpiForMonitor(MonitorFromPoint(p,2),0,out x,out y)==0&&x>0)return x/96f;}catch(DllNotFoundException){}
        return 1;
    }
    IntPtr dc,dib,prev;
    public Bitmap surface;
    public Graphics g;
    public Point address;
    public Layer(int w,int h) {
        dc=CreateCompatibleDC(IntPtr.Zero);
        Header info=new Header{bytes=40,w=w,h=-h,planes=1,bits=32};
        IntPtr ptr;
        dib=CreateDIBSection(dc,ref info,0,out ptr,IntPtr.Zero,0);
        if(dc==IntPtr.Zero||dib==IntPtr.Zero||ptr==IntPtr.Zero)throw new Win32Exception();
        pixels=ptr;
        prev=SelectObject(dc,dib);
        surface=new Bitmap(w,h,w*4,PixelFormat.Format32bppPArgb,ptr);
        g=Graphics.FromImage(surface);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        // GDI+ HighQualityBilinear can shift fractional crop origins sideways
        // by ~1 px between frames. Bilinear keeps the original subpixel anchor.
        g.InterpolationMode=InterpolationMode.Bilinear;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
    }
    public void Present(IntPtr hwnd,Point p){
        g.Flush(FlushIntention.Sync);
        Point o=Point.Empty;
        Size size=surface.Size;
        Blend blend=new Blend{alpha=255,format=1};
        if(!UpdateLayeredWindow(hwnd,IntPtr.Zero,ref p,ref size,dc,ref o,0,ref blend,2))throw new Win32Exception();
        address=p;
    }
    public void Dispose(){
        g.Dispose();surface.Dispose();
        SelectObject(dc,prev);DeleteObject(dib);DeleteDC(dc);
    }
}

sealed partial class Pet {
    Layer canvas;
    static int Round(double v){return (int)Math.Round(v);}
    static float Limit(float val,float min,float max){return Math.Max(min,Math.Min(max,val));}
    static float Unit(double v){return Limit((float)v,0,1);}
    static float Ease(double v){float u=Unit(v);return u*u*(3-2*u);}
    static float SizeAt(Rectangle area,float wanted){
        return Math.Min(wanted,Math.Min((area.Width-12)/1.66f,(area.Height-12)/1.58f));
    }
    static PointF Constrain(PointF pt,RectangleF r){
        return new PointF(Limit(pt.X,r.Left,r.Right),Limit(pt.Y,r.Top,r.Bottom));
    }
    void MonitorAt(Point p){
        area=Screen.FromPoint(p).WorkingArea;
        dpi=Layer.Scale(p);
        z=SizeAt(area,prefs.size*dpi);
        dirty=true;
    }
    void PaintFrame(Graphics g,Frame f,float dx,float dy){
        g.DrawImage(f.bmp,new RectangleF(dx+f.x*z,dy+f.y*z,f.w*z,f.h*z));
    }
    void Render(){
        Frame frame;
        try{frame=lib.Get(sprite);}
        catch(Exception ex){
            if(sprite<50000||!(ex is ArgumentException||ex is System.IO.IOException||
                ex is ExternalException||ex is OutOfMemoryException))throw;
            if(mode==Mode.Jog){
                mirrorRest=false;lib.DisableJog();Stand(Now,false);
                SyncUI();Say("小跑素材无法读取，已回到待机");
            }else if(mode==Mode.Reply){
                lib.DisableReply();Stand(Now,false);
                Say("回应素材无法读取，已回到待机");
            }else DutyUnavailable();
            frame=lib.Get(sprite);
        }
        PointF anchor=DrawAnchor(frame);
        int pad=(int)Math.Ceiling(z*.84)+3,top=(int)Math.Ceiling(z*1.4)+3;
        Point basePt=Point.Round(anchor);
        var bounds=new Rectangle(basePt.X-pad,basePt.Y-top,pad*2,top+Round(z*.18)+4);
        Rectangle say=Rectangle.Empty;
        if(speaking){
            say=BubbleBounds(anchor);
            if(!say.IsEmpty)bounds=Rectangle.Union(bounds,say);
        }
        if(canvas==null||canvas.surface.Width<bounds.Width||canvas.surface.Height<bounds.Height||
           (!speaking&&canvas.surface.Size!=bounds.Size)){
            if(canvas!=null)canvas.Dispose();
            canvas=new Layer(speaking?Math.Max(bounds.Width,pad*2+Round(238*dpi)):bounds.Width,
                             speaking?Math.Max(bounds.Height,top+Round(.18*z+90*dpi)):bounds.Height);
        }
        var g=canvas.g;
        g.ResetTransform();g.Clear(Color.Transparent);
        float ox=anchor.X-bounds.X,oy=anchor.Y-bounds.Y;
        float rise=lift*.146f*1.56f*z;
        float hx=ox-.0511f*z,hy=oy-.83656f*z-rise;
        if(stretch!=0){
            g.TranslateTransform(ox,oy);g.ScaleTransform(StretchX,1-stretch);g.TranslateTransform(-ox,-oy);
        }else if(lean!=0){
            g.TranslateTransform(hx,hy);g.RotateTransform(lean*57.29578f);g.TranslateTransform(-hx,-hy);
        }
        var dst=new RectangleF(ox+frame.x*z,oy-rise+frame.y*z,frame.w*z,frame.h*z);
        if(stretch==0&&lean==0&&dst.Width>=frame.bmp.Width&&dst.Height>=frame.bmp.Height
           &&frame.bmp.Width>=2&&frame.bmp.Height>=2&&frame.bmp.Width<=canvas.surface.Width)
            canvas.Enlarge(frame.bmp,dst);
        else PaintFrame(g,frame,ox,oy-rise);
        g.ResetTransform();
        if(mark!=0)PaintFrame(g,lib.Get(mark),ox,oy-rise);
        if(dust>=0&&dust<1){
            using(var pen=new Pen(Color.FromArgb(Round(200*(1-dust)),105,169,215),Math.Max(1,z*.007f))){
                pen.StartCap=pen.EndCap=LineCap.Round;
                for(int n=-1;n<=1;n+=2)for(int j=0;j<2;j++){
                    float extent=DustWidth(anchor.X,n);
                    float x=ox+n*extent*(.26f+.1f*dust+j*.023f);
                    float y=oy-z*(.04f+.057f*j+.037f*dust);
                    g.DrawLine(pen,x,y,x+n*extent*.037f,y-z*(.01f+.017f*j));
                }
            }
        }
        speechHit=say;
        if(!say.IsEmpty){say.Offset(-bounds.Left,-bounds.Top);PaintBubble(g,say);}
        canvas.Present(Handle,bounds.Location);
        PublishBody();
        lastPaint=Now;
        dirty=false;
    }
}
