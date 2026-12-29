using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

// Optional offline audit. Reuse the actual pack index; no user configuration,
// real input, or foreground windows are involved in the scale sweep.
sealed partial class Library {
    public IEnumerable<int> ScaleKeys(){return index.Keys.Concat(duties.Keys);}
}

sealed partial class Pet {
    long cornerChecks,rangeChecks,pinChecks,replyChecks,bubbleChecks;
    float minGainX=float.MaxValue,minGainY=float.MaxValue;
    struct ScalePose {
        public int key,sign;
        public Frame image;
        public RectangleF bounds;
        public Mode state;
        public Job action;
        public float rise,angle,mix;
    }
    // Check the draw code independently: project each bitmap's four corners
    // using GDI+ once in model units, including worst-case pickup tilts.
    IEnumerable<ScalePose> EnumeratePoses(){
        foreach(int key in lib.ScaleKeys()){
            if(key>=Library.JogRight&&key<Library.LookKey||key>=Library.ReplyKey&&key<Library.RestKey)continue;
            if(key<20000||key>=40000&&key<50000)continue;
            var pose=new ScalePose{key=key,image=lib.Metadata(key),state=Mode.Walk};
            if(key>=50000&&key<53000||key>=55000){
                pose.state=Mode.Work;
                int first=key>=Library.DozeKey?Library.DozeKey:key>=Library.LookKey?Library.LookKey:key/1000*1000;
                int length;
                switch(first){
                    case Library.CleanKey:pose.action=Job.Clean;length=Library.CleanLength;break;
                    case Library.DropKey:pose.action=Job.Drop;length=Library.DropLength;break;
                    case Library.CheerKey:pose.action=Job.Cheer;length=Library.CheerLength;break;
                    case Library.AkimboKey:pose.action=Job.Akimbo;length=Library.AkimboLength;break;
                    case Library.SaluteKey:pose.action=Job.Salute;length=Library.SaluteLength;break;
                    case Library.LookKey:pose.action=Job.Look;length=Library.LookLength;break;
                    case Library.DozeKey:pose.action=Job.Doze;length=Library.DozeLength;break;
                    case Library.RestKey:pose.action=Job.Rest;length=Library.RestLength;break;
                    default:throw new InvalidDataException();
                }
                pose.mix=key>=Library.LookKey?QuietBlend((key-first)%length,length):
                    Ease(Math.Min(key-first+4,length+3-(key-first))/12.0);
            }
            if(key<30000||key>=50000){
                pose.bounds=pose.image.Bounds;
                yield return pose;
                continue;
            }
            int frame=key-30000;
            pose.state=frame>=282?Mode.Down:Mode.Up;
            if(frame>=12&&frame<282&&lib.Has(40000+frame-12))pose.sign=40000+frame-12;
            foreach(float amount in frame>=282?new[]{0f,.5f,1f}:new[]{Ease(frame/12.0)}){
                pose.rise=amount;
                foreach(float angle in new[]{-.022f,.022f}){
                    pose.angle=angle;
                    var rect=pose.image.Bounds;
                    using(var matrix=new Matrix()){
                        matrix.RotateAt(angle*57.29578f,new PointF(-.0511f,-.83656f));
                        var pts=new[]{new PointF(rect.Left,rect.Top),new PointF(rect.Left,rect.Bottom),
                                      new PointF(rect.Right,rect.Top),new PointF(rect.Right,rect.Bottom)};
                        matrix.TransformPoints(pts);
                        rect=RectangleF.FromLTRB(pts.Min(p=>p.X),pts.Min(p=>p.Y),pts.Max(p=>p.X),pts.Max(p=>p.Y));
                    }
                    if(pose.sign!=0)rect=RectangleF.Union(rect,lib.Metadata(pose.sign).Bounds);
                    rect.Offset(0,-amount*.146f*1.56f);
                    pose.bounds=rect;
                    yield return pose;
                }
            }
        }
    }
    static PointF Corner(RectangleF range,int n){
        return new PointF((n&1)==0?range.Left:range.Right,(n&2)==0?range.Top:range.Bottom);
    }
    void VerifyScaleFrame(PointF anchor,RectangleF art){
        float left=anchor.X+art.Left*z,top=anchor.Y+art.Top*z;
        float right=anchor.X+art.Right*z,bottom=anchor.Y+art.Bottom*z;
        if(!(left>=area.Left+1&&top>=area.Top+1&&right<=area.Right-1&&bottom<=area.Bottom-1&&
             art.Left>=-.84f&&art.Right<=.84f&&art.Top>=-1.4f&&art.Bottom<=.18f))
            throw new InvalidOperationException("outside screen or layer: "+sprite+" "+area+" "+prefs.size+" "+anchor+" "+art);
        cornerChecks++;
    }
    int jogFull,jogShort,jogWalk,jogBlocked;
    void CheckJogSize(){
        foreach(int d in new[]{2,6})foreach(float ratio in new[]{0f,.12f,.5f,.88f,1f}){
            dir=d;mirrorRest=false;
            foot=new PointF(safe.Left+ratio*safe.Width,ratio<.5f?safe.Top:safe.Bottom);
            Stand(0,false);
            if(!BeginJog(d,0,false)){jogBlocked++;continue;}
            int ticks;
            if(mode==Mode.Walk){jogWalk++;ticks=LastStep-travelPlan.skip;}
            else if(shortJog){jogShort++;ticks=88;}
            else{jogFull++;ticks=128;}
            // Stop before the persistence call. Real landings run in VerifyJog.
            for(int i=0;i<ticks;i++){
                Advance(i/(mode==Mode.Jog?(double)jogHz:60.0));
                var f=lib.Metadata(sprite);
                var at=DrawAnchor(f);
                VerifyScaleFrame(at,f.Bounds);
                if(mode==Mode.Jog)Check(Math.Abs(at.X-foot.X)<.02f,"uncut stride");
            }
        }
        dir=0;mirrorRest=false;Stand(0,false);
    }
    void VerifyOneSize(ScalePose[] poses){
        CheckJogSize();
        var left=area.Left+.81f*z+2;var right=area.Right-.81f*z-2;
        var top=area.Top+1.37f*z+2;var bottom=area.Bottom-.15f*z-2;
        for(dir=0;dir<8;dir++){
            var range=safe;
            float dx=Math.Min(left-range.Left,range.Right-right);
            float dy=Math.Min(top-range.Top,range.Bottom-bottom);
            Check(dx>0&&dy>0&&range.Width>0&&range.Height>0,"expanded on every side");
            minGainX=Math.Min(minGainX,dx);minGainY=Math.Min(minGainY,dy);rangeChecks++;
            ResetPose();mode=Mode.Idle;
            var tl=Corner(range,0);var br=Corner(range,3);
            float minX=float.MaxValue,minY=minX,maxX=float.MinValue,maxY=maxX;
            for(int j=0;j<120;j++){
                sprite=10000+dir*400+j;
                var f=lib.Metadata(sprite);
                var box=f.Bounds;
                for(int c=0;c<4;c++){
                    foot=Corner(range,c);
                    PointF at=DrawAnchor(f);
                    Check(at==foot,"breathing jitter at edge");
                    VerifyScaleFrame(at,box);
                }
                minX=Math.Min(minX,tl.X+box.Left*z);minY=Math.Min(minY,tl.Y+box.Top*z);
                maxX=Math.Max(maxX,br.X+box.Right*z);maxY=Math.Max(maxY,br.Y+box.Bottom*z);
            }
            Check(minX-area.Left<2.01f&&minY-area.Top<2.01f&&area.Right-maxX<2.01f&&area.Bottom-maxY<2.01f,
                  "all four crop limits reachable within padding");
            for(int corner=0;corner<4;corner++){
                foot=Corner(range,corner);
                var saved=foot;
                mode=Mode.Reply;start=0;
                for(int i=0;i<Library.ReplyLength;i++){
                    Advance(i/30.0);
                    var f=lib.Metadata(sprite);
                    var at=DrawAnchor(f);
                    var box=f.Bounds;
                    float k=1-stretch;
                    VerifyScaleFrame(at,new RectangleF(k*box.X,k*box.Y,k*box.Width,k*box.Height));
                    Check(foot==saved&&lift==0&&dir>=0&&dir<8&&Math.Abs(at.Y-saved.Y)<=.002f*z+.01f,"planted reply");
                    replyChecks++;
                }
                mode=Mode.Idle;ResetPose();
            }
        }
        dir=0;ResetPose();
        var landing=safe;
        foreach(var p in poses){
            sprite=p.key;mode=p.state;job=p.action;mark=p.sign;
            lift=p.rise;lean=p.angle;workBlend=p.mix;
            for(int c=0;c<4;c++){
                foot=Corner(landing,c);
                VerifyScaleFrame(DrawAnchor(p.image),p.bounds);
            }
        }
        for(int i=0;i<5;i++)for(int j=0;j<5;j++){
            foot=new PointF(landing.Left+landing.Width*i/4,landing.Top+landing.Height*j/4);
            ResetPose();mode=Mode.Up;lift=1;
            var anchor=DrawAnchor(lib.Metadata(30150));
            var bubble=BubbleBounds(anchor);
            var body=lib.heldBox;
            body.Offset(0,-.146f*1.56f);
            body.Inflate(.022f,.022f);
            var screenBody=new RectangleF(anchor.X+body.X*z,anchor.Y+body.Y*z,body.Width*z,body.Height*z);
            Check(area.Contains(bubble)&&!screenBody.IntersectsWith(bubble),"long hold bubble overlaps the pet");
            bubbleChecks++;
        }
        for(int c=0;c<4;c++){
            foot=Corner(landing,c);
            ResetPose();mode=Mode.Down;sprite=30000;downPose=11;downLift=1;downLean=.022f;
            start=0;
            for(int j=0;j<20;j++){
                Advance(.37+j/60.0);
                CheckVisible("bounce");
                if(dust<0||dust>=1)continue;
                var at=DrawAnchor(lib.Metadata(sprite));
                foreach(int side in new[]{-1,1}){
                    float end=at.X+side*DustWidth(at.X,side)*(.26f+.1f*dust+.023f+.037f);
                    float rad=Math.Max(1,z*.007f)/2;
                    Check(end-rad>=area.Left+1&&end+rad<=area.Right-1,"dust stroke");
                }
            }
        }
        mode=Mode.Idle;ResetPose();
    }
    void VerifyPins(){
        for(int d=0;d<8;d++){
            dir=d;
            for(int corner=0;corner<4;corner++){
                foot=Corner(safe,corner);
                for(int i=Preferences.MinSize;i<=Preferences.MaxSize;i++){
                    prefs.size=i;
                    ResizeStanding(area,dpi);
                    Check(foot==Corner(safe,corner),"enlarging keeps edge");
                    pinChecks++;
                }
                for(int i=Preferences.MaxSize;i>=Preferences.MinSize;i--){
                    prefs.size=i;
                    ResizeStanding(area,dpi);
                    Check(foot==Corner(safe,corner),"shrinking keeps edge");
                    pinChecks++;
                }
            }
        }
        dir=0;
    }
    void ScalePictures(string output){
        var table=new List<string>{"setting,percent,scale,pose,windowX,windowY,footX,footY,width,height"};
        Action<string> snapshot=delegate(string name){
            CheckVisible(name);
            Render();
            canvas.surface.Save(Path.Combine(output,"size-"+prefs.size+"-"+name+".png"),ImageFormat.Png);
            table.Add(String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5},{6},{7},{8},{9}",
                prefs.size,Round(100.0*prefs.size/Preferences.DefaultSize),z,name,
                canvas.address.X-area.Left,canvas.address.Y-area.Top,foot.X-area.Left,foot.Y-area.Top,area.Width,area.Height));
        };
        dir=0;
        foot=Corner(safe,0);
        foreach(int n in new[]{498,415,332,308,249,166,110}){
            prefs.size=n;ResizeOnMonitor();Stand(0,false);
            Check(foot==Corner(safe,0),"pinned on physical monitor");
            snapshot("idle");
            mode=Mode.Reply;start=0;Advance(.7);snapshot("reply");
            Stand(0,false);Work(Job.Cheer,0);Advance(.6);snapshot("cheer");
            Stand(0,false);Work(Job.Akimbo,0);Advance(49/30.0);snapshot("akimbo");
            Stand(0,false);Work(Job.Salute,0);Advance(47/30.0);snapshot("salute");
            Stand(0,false);Work(Job.Rest,0);Advance(92/30.0);snapshot("rest");
            Stand(0,false);
            mode=Mode.Up;start=0;last=8;previousX=foot.X;Advance(8.4);snapshot("held");
            Stand(0,false);
            mode=Mode.Down;downPose=12;downLift=1;downLean=0;start=0;Advance(.58);
            snapshot("dust");
            Stand(0,false);
        }
        File.WriteAllLines(Path.Combine(output,"size-pictures.csv"),table);
        canvas.Dispose();canvas=null;
    }
    public void VerifyScales(string output){
        Check(lib.Ready&&lib.HasAkimbo&&lib.HasSalute&&lib.HasReply&&lib.HasJog&&lib.HasRest,"complete trial packs");
        var clock2=Stopwatch.StartNew();
        prefs.activity=ActivityMode.Off;prefs.focus=false;
        int layouts=0,cases=0;
        var poses=EnumeratePoses().ToArray();
        ScalePictures(output);
        var physical=area;float actualDpi=dpi;
        var displays=new List<Tuple<Rectangle,float>>{Tuple.Create(area,dpi)};
        foreach(var monitor in new[]{new Rectangle(-1920,0,1920,1040),new Rectangle(0,-1440,2560,1400),
                    new Rectangle(48,0,1024,720),new Rectangle(0,48,720,1232)})
            foreach(float factor in new[]{1f,1.25f,1.5f,1.75f,2f})
                displays.Add(Tuple.Create(monitor,factor));
        using(var file=new StreamWriter(Path.Combine(output,"scale-checks.txt")))
        using(var csv=new StreamWriter(Path.Combine(output,"scale-ranges.csv"))){
            file.AutoFlush=true;
            csv.WriteLine("layout,width,height,dpiScale,setting,percent,actualScale,left,top,right,bottom");
            Action<string> record=s=>file.WriteLine(s);
            record("Version "+Application.ProductVersion+"; actual work area "+physical+" dpi "+actualDpi);
            record("Coverage: "+lib.ScaleKeys().Count()+" pack entries; "+poses.Length+" non-idle test poses; 960 idle frames");
            foreach(var layout in displays){
                area=layout.Item1;dpi=layout.Item2;layouts++;
                for(int value=Preferences.MinSize;value<=Preferences.MaxSize;value++){
                    prefs.size=value;
                    z=SizeAt(area,dpi*value);
                    VerifyOneSize(poses);
                    var range=safe;
                    csv.WriteLine(String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10}",layouts,
                        area.Width,area.Height,dpi,value,Round(100.0*value/166),z,range.Left,range.Top,range.Right,range.Bottom));
                    cases++;
                }
                VerifyPins();
                record("PASS "+layouts+" "+area+" DPI="+dpi+" all sizes, four edges, all directions, both resize sweeps");
            }
            record("Cases="+cases+" directionRanges="+rangeChecks+" poseCorners="+cornerChecks+" resizeChecks="+pinChecks+" replyCorners="+replyChecks+" bubbleChecks="+bubbleChecks);
            record("Minimum extra room at every horizontal/vertical edge vs 0.2.4 (px) = "+minGainX+" / "+minGainY);
            Check(jogFull>0&&jogShort>0&&jogWalk>0&&jogBlocked>0,"route coverage");
            record("Jog: full="+jogFull+" short="+jogShort+" fallback walk="+jogWalk+" no room="+jogBlocked);
            record("PASS in "+clock2.Elapsed.TotalSeconds.ToString("F1")+" seconds");
        }
    }
}
