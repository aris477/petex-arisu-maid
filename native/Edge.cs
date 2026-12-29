using System;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

sealed partial class Library {
    // Coordinates in the sprite files already exclude transparent padding and
    // are relative to the planted feet. Read the index only, never decode here.
    public readonly RectangleF[] idleBox=new RectangleF[8];
    public readonly Dictionary<int,RectangleF> workBox=new Dictionary<int,RectangleF>();
    public RectangleF heldBox,turnBox;
    public readonly RectangleF[] walkBox=new RectangleF[8];
    RectangleF UnionFrames(int first,int count){
        var box=Metadata(first).Bounds;
        for(int j=1;j<count;j++)box=RectangleF.Union(box,Metadata(first+j).Bounds);
        return box;
    }
    void IndexEdges(){
        for(int d=0;d<8;d++)idleBox[d]=UnionFrames(10000+400*d,120);
        for(int d=0;d<8;d++){
            walkBox[d]=idleBox[d];
            for(int j=0;j<209;j++)walkBox[d]=RectangleF.Union(walkBox[d],Metadata(paths[d,j].key).Bounds);
        }
        turnBox=RectangleF.Union(walkBox[2],walkBox[6]);
        foreach(var pose in loops)turnBox=RectangleF.Union(turnBox,Metadata(pose.key).Bounds);
        heldBox=UnionFrames(30012,270);
        if(HasReply)workBox[ReplyKey]=UnionFrames(ReplyKey,ReplyLength);
        if(HasSalute)workBox[SaluteKey]=UnionFrames(SaluteKey,SaluteLength);
        if(HasLook)for(int d=0;d<=8;d++)workBox[LookStart(d)]=UnionFrames(LookStart(d),LookLength);
        if(HasDoze)for(int d=0;d<=8;d++)workBox[DozeStart(d)]=UnionFrames(DozeStart(d),DozeLength);
        if(HasRest)workBox[RestKey]=UnionFrames(RestKey,RestLength);
        if(!Ready)return;
        workBox[CleanKey]=UnionFrames(CleanKey,CleanLength);
        workBox[DropKey]=UnionFrames(DropKey,DropLength);
        workBox[CheerKey]=UnionFrames(CheerKey,CheerLength);
        if(HasAkimbo)workBox[AkimboKey]=UnionFrames(AkimboKey,AkimboLength);
    }
}

sealed partial class Pet {
    // Keep a constant landing range for the full breathing cycle. Do not use
    // the dimensions of the transparent Win32 layer as the collision shape.
    RectangleF safe {get{return mirrorRest&&dir==6?RangeFor(lib.mirrorIdleBox):StandingRange(dir);}}
    RectangleF StandingRange(int d){return RangeFor(lib.idleBox[d]);}
    // Integer coordinates in settings.ini can differ by half a device pixel
    // from the exact standing limit. Preserve deliberate edge placement only.
    static float ResizeAxis(float value,float oldMin,float oldMax,float low,float high){
        if(Math.Abs(value-oldMin)<=1)return low;
        if(Math.Abs(value-oldMax)<=1)return high;
        return Limit(value,low,high);
    }
    void ResizeStanding(Rectangle monitor,float factor){
        var before=safe;
        area=monitor;dpi=factor;
        z=SizeAt(area,prefs.size*dpi);
        var after=safe;
        foot=new PointF(ResizeAxis(foot.X,before.Left,before.Right,after.Left,after.Right),
                        ResizeAxis(foot.Y,before.Top,before.Bottom,after.Top,after.Bottom));
    }
    void ResizeOnMonitor(){
        var p=Point.Round(foot);
        ResizeStanding(Screen.FromPoint(p).WorkingArea,Layer.Scale(p));
    }
    // Keep the original anchor throughout the response. FinishAction chooses the next idle.
    // When the halo nears the top, scale uniformly around the planted feet.
    void ReplyFrame(double elapsed){
        int frame=Math.Min(Library.ReplyLength-1,(int)(elapsed*30+1e-7));
        sprite=Library.ReplyKey+frame;
        workBlend=Ease(Math.Min(elapsed,Library.ReplyLength/30.0-elapsed)/.24);
        float room=(foot.Y-area.Top-2)/z;
        float reserve=Math.Max(0,1-room/(-lib.workBox[Library.ReplyKey].Top));
        stretch=Math.Max(reserve*workBlend,Math.Max(0,1-room/(-lib.Metadata(sprite).y)));
        dirty=true;
    }
    float StretchX {get{return mode==Mode.Reply?1-stretch:1+stretch*.53f;}}
    // Dust radiates from the planted shoes, not the edge of the window.
    // Fit each side independently so that all four strokes stay visible.
    float DustWidth(float x,int side){
        float room=side<0?x-area.Left:area.Right-x;
        return Math.Min(z,Math.Max(0,room-2-Math.Max(1,z*.007f)/2)/.42f);
    }
    RectangleF RangeFor(RectangleF box){
        const int pad=2;
        return RectangleF.FromLTRB(area.Left+pad-box.Left*z,area.Top+pad-box.Top*z,
            area.Right-pad-box.Right*z,area.Bottom-pad-box.Bottom*z);
    }
    RectangleF WorkEnvelope(){
        switch(job){
            case Job.Clean:return lib.workBox[Library.CleanKey];
            case Job.Drop:return lib.workBox[Library.DropKey];
            case Job.Cheer:return lib.workBox[Library.CheerKey];
            case Job.Akimbo:return lib.workBox[Library.AkimboKey];
            case Job.Salute:return lib.workBox[Library.SaluteKey];
            case Job.Look:return lib.workBox[Library.LookBase(sprite)];
            case Job.Doze:return lib.workBox[Library.DozeBase(sprite)];
            case Job.Rest:return lib.workBox[Library.RestKey];
            default:throw new InvalidOperationException("No active action");
        }
    }
    // Reproduce the draw transform in foot space, including the rotation
    // about the pickup pivot, not about the centre of the cropped bitmap.
    RectangleF ArtworkBounds(Frame f){
        float rise=lift*.146f*1.56f;
        float x=f.x+f.w*.5f,y=f.y+f.h*.5f;
        float w=f.w,h=f.h;
        if(stretch!=0){
            x*=StretchX;w*=StretchX;
            y*=1-stretch;h*=1-stretch;rise*=1-stretch;
        }else if(lean!=0){
            float c=(float)Math.Cos(lean),s=(float)Math.Sin(lean);
            float dx=x+.0511f,dy=y+.83656f;
            x=-.0511f+c*dx-s*dy;
            y=-.83656f+s*dx+c*dy;
            w=c*f.w+Math.Abs(s)*f.h;
            h=c*f.h+Math.Abs(s)*f.w;
        }
        var box=new RectangleF(x-w*.5f,y-h*.5f-rise,w,h);
        if(mark!=0){
            var sign=lib.Metadata(mark).Bounds;
            sign.Offset(0,-rise);
            box=RectangleF.Union(box,sign);
        }
        return box;
    }
    // Wide poses may need extra room. Offset the drawing, never the saved
    // drop target or route. Ease into a fixed margin during sustained actions.
    PointF DrawAnchor(Frame frame){
        if(mode==Mode.Idle)return foot;
        RectangleF actual=ArtworkBounds(frame);
        PointF anchor=foot;
        if(mode==Mode.Reply){
            // Some lateral resting poses have less room below the feet than
            // the frontal one. Use one bottom limit for the entire response.
            var range=RangeFor(lib.workBox[Library.ReplyKey]);
            anchor.Y=Math.Min(anchor.Y,range.Bottom);
            anchor.X+=workBlend*(Limit(foot.X,range.Left,range.Right)-foot.X);
        }else if(mode==Mode.Work||mode==Mode.Up||mode==Mode.Down){
            var envelope=mode==Mode.Work?WorkEnvelope():lib.heldBox;
            if(mode!=Mode.Work)envelope.Offset(0,-lift*.146f*1.56f);
            var goal=Constrain(foot,RangeFor(envelope));
            float mix=mode==Mode.Work?workBlend:lift;
            anchor.X+=mix*(goal.X-foot.X);anchor.Y+=mix*(goal.Y-foot.Y);
        }
        return Constrain(anchor,RangeFor(actual));
    }
}
