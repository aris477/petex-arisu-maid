using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

sealed partial class Pet {
    enum Placement { Above, Below, Left, Right }
    Placement sideOfPet;
    int tailAt;
    Bitmap bandArt, bubbleArt;
    string cachedText;
    Placement cachedSide;
    int cachedTail;
    Rectangle speechHit;
    void DisposeSpeech(){
        if(bubbleArt!=null)bubbleArt.Dispose();
        if(bandArt!=null)bandArt.Dispose();
        bubbleArt=bandArt=null;
    }
    // Logical pixels at 96 DPI. Include the whole -30 degree band, badge and tail.
    static Size PanelSize(string words){
        int maximum=0,width=0,rows=1;
        foreach(char c in words){
            if(c=='\n'){rows++;width=0;continue;}
            width+=c<128?9:16;
            maximum=Math.Max(maximum,width);
        }
        return new Size(Math.Max(78,maximum+28),18+22*rows);
    }
    RectangleF SpeechEnvelope(){
        if(mode==Mode.Up){
            var held=lib.heldBox;
            held.Offset(0,-.146f*1.56f);
            held.Inflate(.025f,.025f);
            return held;
        }
        if(mode==Mode.Walk)return lib.walkBox[routeDir];
        if(mode==Mode.Turn)return lib.turnBox;
        if(mode==Mode.Jog)return dir==2?lib.jogRightBox:lib.jogLeftBox;
        if(mode==Mode.Work)return WorkEnvelope();
        if(mode==Mode.Reply)return lib.workBox[Library.ReplyKey];
        return mirrorRest&&dir==6?lib.mirrorIdleBox:lib.idleBox[dir];
    }
    Rectangle BubbleBounds(PointF anchor){
        var shape=PanelSize(line??phrases[0][0]);
        var body=SpeechEnvelope();
        int gap=Math.Max(2,Round(5*dpi));
        int top=(int)Math.Floor(anchor.Y+body.Top*z)-gap;
        int bottom=(int)Math.Ceiling(anchor.Y+body.Bottom*z)+gap;
        int left=(int)Math.Floor(anchor.X+body.Left*z)-gap;
        int right=(int)Math.Ceiling(anchor.X+body.Right*z)+gap;
        var room=Rectangle.Inflate(area,-5,-5);
        float w=shape.Width+32,h=shape.Height+32;
        float above=(top-room.Top)/h,below=(room.Bottom-bottom)/h;
        float west=(left-room.Left)/w,east=(room.Right-right)/w;
        float vertical=Math.Max(above,below),horizontal=Math.Max(west,east);
        float requested=Math.Min(dpi,Math.Min(room.Width/w,room.Height/h));
        float factor=Math.Min(requested,Math.Max(vertical,horizontal));
        if(factor<.45f)return Rectangle.Empty;
        int width=Round(w*factor),height=Round(h*factor);
        int x=Round(anchor.X-(shape.Width*.5f+21)*factor);
        int y=Round(anchor.Y+(body.Top+body.Height*.35f)*z-height*.5f);
        if(above>=factor){y=top-height;sideOfPet=Placement.Above;}
        else if(below>=factor){y=bottom;sideOfPet=Placement.Below;}
        else if(east>=west){x=right;sideOfPet=Placement.Right;}
        else {x=left-width;sideOfPet=Placement.Left;}
        x=(int)Limit(x,room.Left,room.Right-width);
        y=(int)Limit(y,room.Top,room.Bottom-height);
        tailAt=sideOfPet==Placement.Right||sideOfPet==Placement.Left?0:(int)Limit(Round((anchor.X-x)/factor)-21,16,shape.Width-16);
        return new Rectangle(x,y,width,height);
    }
    static readonly Color edgeInk=Color.FromArgb(16,36,66),trim=Color.FromArgb(128,231,218),fill=Color.FromArgb(23,45,80);
    static void StepRect(Graphics g,Brush brush,int x,int y,int w,int h){
        g.FillRectangle(brush,x+6,y,w-12,h);
        g.FillRectangle(brush,x+2,y+2,w-4,h-4);
        g.FillRectangle(brush,x,y+6,w,h-12);
    }
    static void PaintHeart(Graphics g,int x,int y){
        string[] rows={".###...###.","#ooo#.#ooo#","#owwo#oooo#","#ooooooooo#","#ooooooooo#",".#ooooooo#.","..#ooooo#..","...#ooo#...","....###...."};
        using(var dark=new SolidBrush(Color.FromArgb(20,40,71)))
        using(var red=new SolidBrush(Color.FromArgb(255,153,167))){
            for(int j=0;j<rows.Length;j++)for(int i=0;i<11;i++){
                char c=rows[j][i];
                if(c!='.')g.FillRectangle(c=='#'?dark:c=='o'?red:Brushes.White,
                    x+18f*i/11,y+15f*j/9,18f/11,15f/9);
            }
        }
    }
    void PaintTail(Graphics g,int x,int y,Size body,Brush edge,Brush mint,Brush blue){
        var state=g.Save();
        switch(sideOfPet){
            case Placement.Above:g.TranslateTransform(x+tailAt,y+body.Height-4);break;
            case Placement.Below:g.TranslateTransform(x+Math.Max(32,tailAt),y+4);g.RotateTransform(180);break;
            case Placement.Left:g.TranslateTransform(x+body.Width-4,y+body.Height/2);g.RotateTransform(-90);break;
            case Placement.Right:g.TranslateTransform(x+4,y+body.Height/2+6);g.RotateTransform(90);break;
        }
        g.FillRectangle(edge,-9,0,18,8);
        g.FillRectangle(edge,-5,8,10,2);
        g.FillRectangle(edge,-3,10,6,2);
        g.FillRectangle(edge,-1,12,2,2);
        g.FillRectangle(mint,-9,0,18,4);
        g.FillRectangle(mint,-7,4,14,2);
        g.FillRectangle(mint,-3,6,6,2);
        g.FillRectangle(mint,-1,8,2,2);
        g.FillRectangle(blue,-7,0,14,2);
        g.FillRectangle(blue,-5,2,10,2);
        g.FillRectangle(blue,-1,4,2,2);
        g.Restore(state);
    }
    void PaintBubble(Graphics target,Rectangle dest){
        if(dest.IsEmpty)return;
        if(bubbleArt==null||bubbleArt.Size!=dest.Size||line!=cachedText||sideOfPet!=cachedSide||tailAt!=cachedTail){
            if(bubbleArt!=null)bubbleArt.Dispose();
            bubbleArt=new Bitmap(dest.Width,dest.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(bubbleArt))DrawSpeech(g,dest.Size);
            cachedSide=sideOfPet;cachedTail=tailAt;cachedText=line;
        }
        if(bubbleOpacity>=1)target.DrawImageUnscaled(bubbleArt,dest.Location);
        else if(bubbleOpacity>0){
            int insetX=Round(dest.Width*.035*(1-bubbleOpacity));
            int insetY=Round(dest.Height*.035*(1-bubbleOpacity));
            dest.Inflate(-insetX,-insetY);
            using(var attrs=new ImageAttributes()){
                attrs.SetColorMatrix(new ColorMatrix{Matrix33=bubbleOpacity});
                target.DrawImage(bubbleArt,dest,0,0,bubbleArt.Width,bubbleArt.Height,GraphicsUnit.Pixel,attrs);
            }
        }
    }
    void DrawSpeech(Graphics g,Size output){
        if(bandArt==null){
            using(var stream=typeof(Pet).Assembly.GetManifestResourceStream("Band.png"))
            using(var image=Image.FromStream(stream))bandArt=new Bitmap(image);
        }
        Size body=PanelSize(line);
        int x=21,y=20,w=body.Width,h=body.Height;
        g.ScaleTransform(output.Width/(w+32f),output.Height/(h+32f));
        g.SmoothingMode=SmoothingMode.None;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        using(var edge=new SolidBrush(edgeInk))
        using(var mint=new SolidBrush(trim))
        using(var blueFill=new SolidBrush(fill)){
            StepRect(g,edge,x,y,w,h);
            StepRect(g,mint,x+2,y+2,w-4,h-4);
            StepRect(g,blueFill,x+4,y+4,w-8,h-8);
            PaintTail(g,x,y,body,edge,mint,blueFill);
        }
        PaintHeart(g,x+w-15,y-8);
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.DrawImage(bandArt,x-27,y-28,60,60);
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using(var font=new Font("Microsoft YaHei UI",16,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var ink=new SolidBrush(Color.FromArgb(245,251,255)))
        using(var fmt=new StringFormat(StringFormat.GenericTypographic)){
            fmt.Alignment=StringAlignment.Center;fmt.LineAlignment=StringAlignment.Center;
            fmt.FormatFlags|=StringFormatFlags.NoWrap;
            int row=0;
            foreach(string part in line.Split('\n')){
                float width=g.MeasureString(part,font,1000,fmt).Width;
                var saved=g.Save();
                g.TranslateTransform(x+w*.5f,y+21+22*row++);
                if(width>w-24)g.ScaleTransform((w-24)/width,1f);
                g.DrawString(part,font,ink,PointF.Empty,fmt);
                g.Restore(saved);
            }
        }
    }
}
