using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

sealed partial class Pet : Form {
    enum Mode { Idle,Walk,Turn,Up,Down,Reply,Approach,Work,Jog }
    readonly Library lib;
    readonly Preferences prefs;
    readonly Stopwatch clock=Stopwatch.StartNew();
    Pacer timer;
    double lastPaint;
    readonly Random rng=new Random();
    Mode mode;
    int sprite,dir,routeDir,mark,turnMs,latchedHalf=-1;
    PointF foot,origin,pressAt;
    float dpi,z,lean,lift,stretch,dust=-1;
    Rectangle area;
    bool dirty,pressing,ending;
    Point pointer;
    double start,pressTime,autoAt,last;
    int downPose;
    float downLift,downLean,previousX;
    IntPtr foreground;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr top,int x,int y,int w,int l,uint flags);
    double Now{get{return clock.Elapsed.TotalSeconds;}}
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{
        get{
            var cp=base.CreateParams;cp.ExStyle|=0x80000|0x80|0x08000000;
            if(Entry.Live)cp.ExStyle|=0x20;
            return cp;
        }
    }
    public Pet(Library library,Preferences p){
        lib=library;prefs=p;
        Text=Entry.Title+(Entry.Testing?" · 隔离检查":"");
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);
        Rectangle screen=Screen.PrimaryScreen.WorkingArea;
        Point initial=new Point(screen.Left+screen.Width*2/3,screen.Top+screen.Height*2/3);
        if(p.x!=int.MinValue&&p.y!=int.MinValue){
            var saved=new Point(p.x,p.y);
            if(Screen.FromPoint(saved).Bounds.Contains(saved))initial=saved;
        }
        MonitorAt(initial);foot=initial;
        Bounds=new Rectangle(Point.Round(foot),new Size(1,1));
        dir=p.direction;Stand(Now,false);
        lookAt=Now+45+rng.NextDouble()*45;
        InitMenu();
    }
    protected override void OnShown(EventArgs e){
        base.OnShown(e);
        if(!Entry.Live)LaunchGreeting();
        Render();
        if(Entry.Live){BeginInvoke(new Action(StartLive));return;}
        if(Entry.Testing){BeginInvoke(new Action(Verify));return;}
        // The parent BluePet owns the tray, settings, and visibility.
        // Do not consume any of the greeting while creating a first-run settings window.
        if(job==Job.Salute){
            double begin=Now;
            if(speaking){endsAt+=begin-start;cueStart=begin;}
            start=begin;
        }
        timer=new Pacer(Handle);
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x84&&!speechHit.IsEmpty){
            long xy=m.LParam.ToInt64();
            if(speechHit.Contains((short)xy,(short)(xy>>16))){m.Result=(IntPtr)(-1);return;}
        }
        if(m.Msg==Pacer.FrameMessage){
            if(!ending&&timer!=null&&Visible){
                double frameTime=Now;
                Pulse();
                if(!ending){
                    timer.Schedule(NextFrame(frameTime)-Now+.00012);
                }
            }
            return;
        }
        if(m.Msg==Entry.ShowMessage&&Entry.ShowMessage!=0){
            if(!ending)BeginInvoke(new Action(OpenSettings));return;
        }
        if(m.Msg==0x1f||(m.Msg==0x1c&&m.WParam==IntPtr.Zero)){
            if(pressing)Release(Now,false);
        }
        if((m.Msg==0x7e||(m.Msg==0x1a&&m.WParam==(IntPtr)47))&&IsHandleCreated&&!ending){
            BeginInvoke(new Action(delegate{
                if(ending)return;
                var displayPoint=Point.Round(foot);
                if(Screen.FromPoint(displayPoint).WorkingArea==area&&Layer.Scale(displayPoint)==dpi)return;
                if(pressing)Release(Now,false);
                ResizeOnMonitor();Stand(Now,true);
                SetWindowPos(Handle,(IntPtr)(-1),0,0,0,0,0x13);
            }));
        }
        base.WndProc(ref m);
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        ending=true;pressing=false;
        Save();tray.Visible=false;
        if(panel!=null)panel.Dispose();
        tray.Dispose();menu.Dispose();if(timer!=null)timer.Dispose();
        DisposeSpeech();
        if(canvas!=null){canvas.Dispose();canvas=null;}
        base.OnFormClosing(e);
    }
    bool Save(){
        prefs.x=Round(foot.X);prefs.y=Round(foot.Y);prefs.direction=dir;
        return prefs.Save();
    }
    void ResetPose(){
        ClearJob();lookReturn=-1;
        ClearStroke();pettingRest=false;
        workBlend=stretch=lean=lift=0;dust=-1;mark=0;holdChecked=false;Silence();dirty=true;
    }
    double NextFrame(double now){
        double elapsed=Math.Max(0,now-start);
        if(mode==Mode.Turn&&elapsed>=1.4&&elapsed<560/60.0){
            double loop=476000.0/60,offset=routeDir==2?loop*.5:0;
            double t=((elapsed-1.4)*1000+offset)%loop;
            int ms=latchedHalf==(int)((elapsed*60-84)/238)?turnMs:prefs.duration;
            int next=Library.Tick(t+1e-6,ms)+1;
            return now+(Library.Time(next,ms)-t)/1000;
        }
        int hz=(mode==Mode.Idle||mode==Mode.Work||mode==Mode.Reply)&&!pressing?30:60;
        if(mode==Mode.Jog&&!pressing)hz=jogHz;
        return start+(Math.Floor(elapsed*hz)+1)/hz;
    }
    // Only completed frontal responses change the idle facing. Stand is
    // also used by explicit turns, resizing and cancellation; keep those intact.
    void FinishAction(double now){
        if(pettingRest||(!prefs.free&&!automatic&&(mode==Mode.Reply||job==Job.Rest)))dir=0;
        Stand(now,true,true);
    }
    void Stand(double now,bool save,bool finish=false){
        // A short reaction may end before its line has been readable.
        Cue prior=cue;string priorLine=line;
        ResetPose();mode=Mode.Idle;start=now;
        if(finish&&now<endsAt&&(prior==Cue.Walk||prior==Cue.Tap||prior==Cue.Wake||prior==Cue.Cheer||prior==Cue.Jog||prior==Cue.Greeting)){
            cue=prior;ShowLine(priorLine);
        }
        if(dir!=6)mirrorRest=false;
        foot=Constrain(foot,safe);
        sprite=IdleKey;autoAt=now+IdleDelay();
        if(save)Save();
    }
    // A walk has an entrance, two identical 76-tick gait cycles and an exit.
    // Omit the first cycle as a unit, including its displacement. The exit
    // still uses the original braking and, on patrol, the turn towards us.
    const int RepeatStart=28, RepeatTicks=76, LastStep=208;
    struct WalkPlan {
        public PointF from;
        public RectangleF range;
        public int skip;
        public float dx,dy,sx,sy;
        public int Index(int tick){
            return Math.Min(LastStep,tick<RepeatStart?tick:tick+skip);
        }
        public Step At(Step[,] path,int lane,int index){
            Step s=path[lane,index];
            if(index>=RepeatStart){s.x-=dx;s.y-=dy;}
            s.x*=sx;s.y*=sy;
            return s;
        }
    }
    WalkPlan travelPlan;
    static float FitAxis(float delta,float lower,float upper){
        if(delta<lower)return lower/delta;
        if(delta>upper)return upper/delta;
        return 1;
    }
    WalkPlan PlanWalk(Step[,] path,int lane,int skip,bool patrol){
        var range=StandingRange(patrol?0:lane);
        var from=Constrain(foot,range);
        var plan=new WalkPlan{sx=1,sy=1,from=from,range=range,skip=skip};
        bool horizontal=!patrol&&(lane==2||lane==6);
        if(skip>0){
            var entry=path[lane,RepeatStart];
            var repeat=path[lane,RepeatStart+skip];
            plan.dx=repeat.x-entry.x;
            plan.dy=repeat.y-entry.y;
        }
        float sx=1,sy=1;
        for(int tick=0;tick<=LastStep-plan.skip;tick++){
            var s=plan.At(path,lane,plan.Index(tick));
            // Front/back steps have a small lateral correction. Keep walking
            // along a wall even when that correction, or a diagonal's initial
            // counterstep, falls outside it.
            if(patrol||(lane!=0&&lane!=4&&s.x*path[lane,LastStep].x>0))
                sx=Math.Min(sx,FitAxis(s.x*z,range.Left-from.X,range.Right-from.X));
            sy=Math.Min(sy,FitAxis(s.y*z,range.Top-from.Y,range.Bottom-from.Y));
        }
        // A patrol is horizontal. Flatten only its small forward drift when
        // the last step would go below the desktop. Preserve regular gait first.
        if(patrol)plan.sy=sy;
        else sx=Math.Min(sx,sy);
        if(sx<1){
            if(skip==0||sx<(horizontal ? .60f : .75f))return new WalkPlan();
            plan.sx=sx;
            if(!patrol)plan.sy=sx;
        }
        return plan;
    }
    bool BeginRoute(int d,bool reverse,double now,bool byItself=false){
        if(pressing)return false;
        PointF from;
        if(reverse){
            var range=StandingRange(d);
            from=Constrain(foot,range);
            float center=from.X+lib.paths[d,84].x*z;
            if(center-z<=range.Left||center+z>=range.Right)return false;
        }else{
            var plan=PlanWalk(lib.paths,d,0,false);
            if(plan.sx==0)plan=PlanWalk(lib.paths,d,RepeatTicks,false);
            // Near a side wall the entrance and braking poses also join
            // directly. A patrol must retain the last turn, so never do this there.
            if(plan.sx==0&&(d==2||d==6))plan=PlanWalk(lib.paths,d,2*RepeatTicks,false);
            if(plan.sx==0)return false;
            travelPlan=plan;
            from=plan.from;
        }
        ResetPose();mirrorRest=false;start=now;origin=foot=from;dir=routeDir=d;
        latchedHalf=-1;turnMs=prefs.duration;
        mode=reverse?Mode.Turn:Mode.Walk;sprite=lib.paths[d,0].key;
        automatic=byItself;
        Speak(reverse?Cue.Turn:Cue.Walk,now);
        return true;
    }
    bool Turn(double now,bool byItself=false){
        int d=foot.X<area.Left+area.Width/2?2:6;
        return BeginRoute(d,true,now,byItself)||BeginRoute(8-d,true,now,byItself);
    }
    // Join the reversal route at walk phase 84. The two turns share the
    // original stride; only the selected turn interval uses the new timing.
    void Travel(double now,double elapsed){
        int i=(int)(elapsed*60+1e-7);
        bool reverse=mode==Mode.Turn;
        Step s;
        if(!reverse){
            i=travelPlan.Index(i);
            s=travelPlan.At(lib.paths,routeDir,i);
        }else if(i<84){
            s=lib.paths[routeDir,Math.Min(208,i)];
        }else{
            Step join=lib.paths[routeDir,84];
            if(i<560){
                int half=(i-84)/238;
                double time=(elapsed-1.4)*1000+(routeDir==2?238000.0/60:0);
                time%=476000.0/60;
                if(time<0)time=0;
                if(latchedHalf!=half){
                    turnMs=prefs.duration;
                    int left=(time<238000.0/60?119:357)-Library.Span(turnMs)/2;
                    if(time>=Library.Time(left,turnMs))latchedHalf=half;
                }
                int tick=Library.Tick(time+1e-6,turnMs);
                s=lib.loops[(turnMs-120)/10,tick];
                dir=((s.key-20000+200)/400)%8;
            }else{
                i-=400;
                s=lib.paths[routeDir,Math.Min(208,i)];
                s.x-=lib.paths[routeDir,160].x;s.y-=lib.paths[routeDir,160].y;
                dir=routeDir;
            }
            s.x+=join.x;s.y+=join.y;
        }
        var nextFoot=new PointF(origin.X+s.x*z,origin.Y+s.y*z);
        if(!reverse)nextFoot=Constrain(nextFoot,travelPlan.range);
        dirty|=foot!=nextFoot;
        foot=nextFoot;sprite=s.key;
        if(mirrorRest&&!reverse&&routeDir==6)sprite+=Library.MirrorOffset;
        if(reverse?elapsed*60>=608:i==LastStep){dir=routeDir;Stand(now,true,true);}
    }
    void Press(Point p,double now){
        if(pressing)return;
        Interact(now);
        ClearStroke();
        pressing=true;pressAt=foot;pointer=p;pressTime=now;
        foreground=GetForegroundWindow();
    }
    void Drag(Point p,double now){
        if(!pressing)return;
        float dx=p.X-pointer.X,dy=p.Y-pointer.Y;
        if(mode!=Mode.Up){
            if(now-pressTime<.30&&dx*dx+dy*dy<16*dpi*dpi)return;
            double resume=mode==Mode.Down&&sprite>=30000&&sprite<30012?(sprite-30000)/30.0:0;
            ResetPose();mode=Mode.Up;dir=0;start=now-resume;last=now;
            previousX=foot.X;
        }
        if(!area.Contains(p)&&Screen.FromPoint(p).WorkingArea!=area)MonitorAt(p);
        foot=Constrain(new PointF(pressAt.X+dx,pressAt.Y+dy),safe);
        Advance(now);
    }
    void Release(double now,bool click){
        if(!pressing)return;
        pressing=false;
        if(Capture)Capture=false;
        Interact(now);
        if(mode==Mode.Up){
            mode=Mode.Down;start=now;downPose=sprite-30000;
            downLift=lift;downLean=lean;mark=0;Silence();
        }else if(click){
            if(job==Job.Rest){WakeFromRest(now);return;}
            if(job==Job.Doze){WakeFromDoze(now);return;}
            if(job==Job.Look){FaceForReply(now);return;}
            BeginReply(now);
        }else Stand(now,true);
        dirty=true;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        ClearStroke();
        base.OnMouseDown(e);
        if(e.Button==MouseButtons.Left){
            Capture=true;Press(Cursor.Position,Now);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(pressing){
            Drag(Cursor.Position,Now);
            if(dirty&&mode==Mode.Up&&Now-lastPaint>.007)Render();
        }else if(!Entry.Live)Stroke(PointToScreen(e.Location),e.Button,Now);
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button==MouseButtons.Left&&pressing){
            double now=Now;
            Drag(Cursor.Position,now);Release(now,true);
        }
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Right&&!pressing){
            if(ModifierKeys==Keys.Shift)menu.Show(Cursor.Position);
            else SendHost("wheel");
        }
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(pressing&&!Capture&&!ending)BeginInvoke(new Action(delegate{
            if(!ending&&pressing&&!Capture)Release(Now,false);
        }));
    }
    void Pulse(){
        double now=Now;
        if(Entry.Live){LivePulse(now);return;}
        CheckQuiet(now);
        if(pressing){
            if(!Capture||GetForegroundWindow()!=foreground)
                Release(now,false);
            else if((Control.MouseButtons&MouseButtons.Left)==0){
                Drag(Cursor.Position,now);Release(now,true);
            }
            else Drag(Cursor.Position,now);
        }else Advance(now);
        DeliverTask(now);
        if(dirty)Render();
    }
    void Advance(double now){
        double t=Math.Max(0,now-start);
        int old=sprite;
        switch(mode){
            case Mode.Idle:
                sprite=IdleKey+(int)(t*30%120);
                if(!chatAttached&&prefs.auto&&!prefs.focus&&now>autoAt&&!menu.Visible&&!StrokeInProgress(now))NextWalk(now);
                break;
            case Mode.Approach:case Mode.Work:
                DutyTick(now,t);
                break;
            case Mode.Walk:case Mode.Turn:
                Travel(now,t);break;
            case Mode.Jog:
                JogTick(now,t);break;
            case Mode.Reply:
                if(t>=Library.ReplyLength/30.0)FinishAction(now);
                else ReplyFrame(t);
                break;
            case Mode.Up:
                double dt=Math.Max(.001,Math.Min(.05,now-last));
                float speed=(foot.X-previousX)/(z*1.56f*(float)Math.Max(dt,.004));
                lean+=(Limit(speed*.014f,-.022f,.022f)-lean)*(float)(1-Math.Exp(-22*dt));
                last=now;previousX=foot.X;
                lift=Ease(t/.4);
                int pose=t<.4?Math.Min(11,(int)(t*30)):12+(int)((t-.4)*30+.0001)%270;
                sprite=30000+pose;
                int key=40000+pose-12;
                mark=CanSpeak&&lib.Has(key)?key:0;
                if(!holdChecked&&t>=7.96){
                    holdChecked=true;
                    if(t<10.96)Speak(Cue.Hold,start+7.96);
                }
                dirty=true;break;
            case Mode.Down:
                double duration=.15+.22*downLift;
                float u=Unit(t/duration),v=Ease(u);
                lift=downLift*(1-v);lean=downLean*(1-v);
                if(downPose<12)sprite=30000+Round(downPose*(1-v));
                else{
                    int group=lib.land[downPose-12],k=(int)Math.Floor(u*9+.25);
                    if(group==0)sprite=30000+(u<.085?downPose:Math.Min(11,Round(12*(1-u))));
                    else sprite=30000+(k==0?downPose:k>8?0:282+(group-1)*8+k-1);
                }
                if(u>=1){
                    double b=t-duration;
                    sprite=30000;dust=downLift>.35f?(float)(b/.31):-1;
                    stretch=(float)(.028*downLift*Math.Sin(b*27)*Math.Exp(-10*b));
                    if(b>.33)Stand(now,true);
                }
                dirty=true;break;
        }
        UpdateSpeech(now);
        dirty|=sprite!=old;
    }
}
