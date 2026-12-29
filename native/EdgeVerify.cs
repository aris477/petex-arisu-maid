using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Collections.Generic;

sealed partial class Pet {
    // Project the four corners independently using the same GDI+ transform
    // as the Win32 surface. Check against the monitor, not the window rect.
    void CheckVisible(string reason){
        var f=lib.Metadata(sprite);
        PointF at=DrawAnchor(f);
        float rise=(lift*.146f*1.56f)*z;
        var corners=new PointF[4];
        int index=0;
        foreach(float x in new[]{f.x,f.x+f.w})
            foreach(float y in new[]{f.y,f.y+f.h})
                corners[index++]=new PointF(x*z,y*z-rise);
        if(stretch!=0||lean!=0){
            using(var transform=new Matrix()){
                if(stretch!=0)transform.Scale(mode==Mode.Reply?1-stretch:1+stretch*.53f,1-stretch);
                else transform.RotateAt(lean*57.29578f,new PointF(-.0511f*z,-.83656f*z-rise));
                transform.TransformPoints(corners);
            }
        }
        foreach(var corner in corners){
            float x=at.X+corner.X,y=at.Y+corner.Y;
            if(x<area.Left+1||x>area.Right-1||y<area.Top+1||y>area.Bottom-1)
                throw new Exception(reason+" cut off "+sprite+" "+area+" at "+x+","+y);
        }
        if(mark!=0){
            var m=lib.Metadata(mark);
            Check(area.Contains(Rectangle.Ceiling(new RectangleF(at.X+m.x*z,at.Y+m.y*z-rise,m.w*z,m.h*z))),"mark bounds");
        }
        if(speaking)Check(area.Contains(BubbleBounds(at)),"bubble bounds");
    }
    void VerifyEdges(Action<string> log,string output){
        var oldArea=area;float oldDpi=dpi,oldZ=z;
        var center=foot;
        prefs.activity=ActivityMode.Off;prefs.focus=false;prefs.marks=true;
        dir=0;
        z=SizeAt(area,299*dpi);
        var rows=new List<string>{"name,left,top,width,height,windowX,windowY,footX,footY,scale"};
        Action<string> sample=delegate(string name){
            CheckVisible(name);
            Render();
            canvas.surface.Save(Path.Combine(output,"edge-"+name+".png"),ImageFormat.Png);
            rows.Add(String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5},{6},{7},{8},{9}",name,area.Left,area.Top,area.Width,area.Height,canvas.address.X,canvas.address.Y,foot.X,foot.Y,z));
        };
        foot=new PointF(area.Left+.81f*z+2,area.Top+area.Height*.7f);Stand(0,false);
        sample("old-left");
        var oldLeft=foot.X;
        for(int corner=0;corner<4;corner++){
            bool right=(corner&1)!=0,bottom=(corner&2)!=0;
            foot=center;dir=0;Stand(0,false);
            var edge=new Point(right?area.Right-1:area.Left,bottom?area.Bottom-1:area.Top);
            var grab=Point.Round(foot);
            grab.Y-=Round(z*.61f);
            Press(grab,0);Drag(edge,.04);
            Check(mode==Mode.Up,"grab toward corner");
            var spot=foot;
            Check(Math.Abs(spot.X-(right?safe.Right:safe.Left))<.01f&&Math.Abs(spot.Y-(bottom?safe.Bottom:safe.Top))<.01f,"reached both edges");
            for(int i=0;i<338;i++){
                Drag(edge,.04+i/30.0);
                CheckVisible("pickup");
                if(i==251)sample("hold-"+corner);
            }
            Release(11.32,true);
            for(int j=0;j<52;j++){Advance(11.32+j/60.0);CheckVisible("landing");}
            Check(foot==spot&&mode==Mode.Idle,"land without retreat");
            sample("corner-"+corner);
            var saved=new Preferences(prefs.path);
            Check(Math.Abs(saved.x-foot.X)<=.51f&&Math.Abs(saved.y-foot.Y)<=.51f,"saved corner");
            if(corner==0)Check(oldLeft-foot.X>.45f*z,"reclaim left margin");
            Press(Point.Round(foot),13);Release(13.05,true);
            for(int j=0;j<45;j++){
                Advance(13.05+j/30.0);CheckVisible("reply");
                Check(Math.Abs(DrawAnchor(lib.Metadata(sprite)).Y-spot.Y)<.01f,"planted reply");
            }
            Advance(14.56);
            Check(foot==spot&&mode==Mode.Idle,"reply maintains placement");
        }
        File.WriteAllLines(Path.Combine(output,"edges.csv"),rows);
        log("PASS 180% physical work area: 4 corner drags, held loop, marks, bubble, release, saved landing, planted reply");
        foreach(var display in new[]{new Rectangle(-1920,0,1920,1040),new Rectangle(0,-1440,2560,1400),new Rectangle(0,0,1024,720)}){
            foreach(float factor in new[]{1f,1.25f,1.5f,2f}){
                area=display;dpi=factor;z=SizeAt(area,Preferences.MaxSize*dpi);
                foreach(int x in new[]{area.Left,area.Right})foreach(int y in new[]{area.Top,area.Bottom}){
                    var edge=new Point(x,y);
                    for(int d=0;d<8;d++){
                        dir=d;foot=edge;Stand(0,false);var still=foot;
                        for(int j=0;j<120;j++){
                            Advance(j/30.0);
                            CheckVisible("idle");
                            Check(foot==still&&DrawAnchor(lib.Metadata(sprite))==still,"idle drift");
                        }
                    }
                    dir=0;foot=edge;Stand(0,false);
                    var anchor=foot;
                    Check(area.Contains(BubbleBounds(foot)),"corner bubble");
                    foreach(var action in new[]{Job.Clean,Job.Drop,Job.Cheer,Job.Akimbo,Job.Salute,Job.Rest,Job.Look,Job.Doze}){
                        Work(action,0);
                        for(int j=0;j<271&&onDuty;j++){
                            Advance(j/30.0);CheckVisible("work");
                            Check(foot==anchor,"temporary offset persisted");
                        }
                        Check(mode==Mode.Idle&&foot==anchor,"job returns to corner");
                    }
                    if(Patrol(0,false)){
                        for(int j=0;j<209&&mode==Mode.Approach;j++){
                            Advance(j/60.0);CheckVisible("inward patrol");
                        }
                        Check(job==Job.Clean,"corner sweep");
                    }
                }
            }
        }
        log("PASS 12 synthetic layouts at 100/125/150/200%, negative origins: 8 x 120 idle frames x 4 corners, jobs, patrol, bubble");
        area=oldArea;dpi=oldDpi;z=SizeAt(area,299*dpi);
        for(int d=0;d<8;d++){
            int sign=d<4?1:-1;
            var range=StandingRange(d);
            dir=d;
            foot=new PointF(sign>0?range.Left:range.Right,d<2||d==7?range.Top:range.Bottom);
            Stand(0,false);var startHere=foot;
            Check(BeginRoute(d,false,0),"edge departure "+d);
            for(int j=0;j<=208;j++){
                Advance(j/60.0);CheckVisible("edge walk");
            }
            Check(mode==Mode.Idle&&dir==d&&foot!=startHere,"edge route ends");
        }
        foreach(int d in new[]{2,6}){
            dir=d;
            var r=StandingRange(d);
            float target=d==2?r.Right:r.Left;
            foot=new PointF(target-lib.paths[d,208].x*z,r.Bottom);
            Stand(0,false);
            Check(BeginRoute(d,false,0),"arrival from one walk away "+d);
            for(int j=0;j<=208;j++){Advance(j/60.0);CheckVisible("arrival");}
            Check(Math.Abs(foot.X-target)<1,"arrival reaches edge "+d);
            foreach(bool tiny in new[]{false,true}){
                float room=tiny ? .20f : .81f;
                float x=tiny?target+(d==2?-1:1)*room*z:
                    (d==2?area.Right-room*z-2:area.Left+room*z+2);
                dir=0;foot=new PointF(x,area.Top+area.Height*.7f);Stand(0,false);
                Check(BeginRoute(d,false,0),"short walk into previously excluded strip");
                Check(travelPlan.skip==(tiny?2:1)*RepeatTicks,"near-edge route length");
                var prev=foot;
                int lastTick=LastStep-travelPlan.skip;
                for(int j=0;j<=lastTick;j++){
                    Advance(j/60.0);CheckVisible("last steps");
                    Check(Math.Abs(foot.X-prev.X)<.012f*z,"continuous last steps");
                    prev=foot;
                }
                Check(mode==Mode.Idle&&Math.Abs(foot.X-target)<1,"old limit to new limit");
                Check(!BeginRoute(d,false,6),"no walking in place against wall");
            }
        }
        log("PASS 8 inward or wall-parallel walks; 208/132/56-tick arrivals on both sides including old 180% stop");
        // A grab at an intermediate angle can have a much wider footprint
        // than the eventual landing. Check all 270 release phases at each corner.
        for(int c=0;c<4;c++){
            dir=0;
            foot=new PointF((c&1)==0?safe.Left:safe.Right,(c&2)==0?safe.Top:safe.Bottom);
            var anchor=foot;
            for(int i=0;i<270;i++){
                mode=Mode.Up;start=0;lift=1;lean=(i%2==0 ? .022f : -.022f);sprite=30012+i;
                pressing=true;Release(10,false);
                for(int j=0;j<42;j++){
                    Advance(10+j/60.0);CheckVisible("corner release");
                    Check(foot==anchor,"stable target over every phase");
                }
            }
        }
        log("PASS 270 pickup phases x 4 corners with both lean directions through landing");
        dir=0;area=oldArea;z=oldZ;dpi=oldDpi;foot=center;Stand(0,false);
    }
}
