using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Runtime.InteropServices;

sealed partial class Pet {
    enum Job { None, Clean, Drop, Cheer, Akimbo, Salute, Rest, Look, Doze }
    double wakeFrame=double.PositiveInfinity;
    Job job,afterClean;
    int side;
    bool automatic;
    float workBlend;
    double nextQuietCheck;
    bool onDuty{get{return mode==Mode.Approach||mode==Mode.Work;}}
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    static bool QuietDesktop(){
        int state;
        // Busy, full-screen, presentation, locked or system quiet time.
        return SHQueryUserNotificationState(out state)==0&&state>=1&&state<=6&&state!=5;
    }
    void CheckQuiet(double now){
        if((!automatic&&cue==Cue.None&&mode!=Mode.Up)||now<nextQuietCheck)return;
        nextQuietCheck=now+.75;
        bool quiet=QuietDesktop();
        if(quiet)SpeechOff();
        if(!pressing)PauseAutomatic(now,quiet);
    }
    void PauseAutomatic(double now,bool quiet){
        if(automatic&&(!prefs.auto||prefs.focus||quiet)){
            Stand(now,true);
            Say("已暂停自动活动");
        }
    }
    void ClearJob(){
        if(onDuty)Say(job==Job.Rest?"已结束休息":"已停止本次值日");
        automatic=false;job=afterClean=Job.None;
    }
    WalkPlan FindPatrol(ref int lane){
        // Prefer either full route, then the short route with the least
        // stride compression. Probe without changing the current activity.
        var plan=PlanWalk(lib.approach,lane,0,true);
        if(plan.sx>0)return plan;
        plan=PlanWalk(lib.approach,1-lane,0,true);
        if(plan.sx>0){lane=1-lane;return plan;}
        plan=PlanWalk(lib.approach,lane,RepeatTicks,true);
        var other=PlanWalk(lib.approach,1-lane,RepeatTicks,true);
        if(other.sx>plan.sx){lane=1-lane;return other;}
        return plan;
    }
    Job PickEnding(int percentRoll,int roll){
        if(!lib.Ready)return Job.None;
        // Absolute probability; changing the other weights never dilutes it.
        if(lib.HasAkimbo&&percentRoll<prefs.akimboPercent)return Job.Akimbo;
        if(roll<prefs.drop)return Job.Drop;
        if(roll<prefs.drop+prefs.cheer)return Job.Cheer;
        return Job.None;
    }
    bool Patrol(double now,bool byItself){
        if(pressing||!lib.Ready)return false;
        int lane=rng.Next(2);
        var plan=FindPatrol(ref lane);
        bool approach=plan.sx>0;
        if(!approach&&byItself)return false;
        ResetPose();
        side=lane;origin=foot;start=now;
        automatic=byItself;
        if(prefs.free&&!prefs.focus)afterClean=PickEnding(rng.Next(100),rng.Next(10+prefs.drop+prefs.cheer));
        if(approach){
            travelPlan=plan;
            origin=foot=plan.from;
            mode=Mode.Approach;dir=side==0?6:2;
            sprite=lib.approach[side,0].key;
            Say("巡逻中  ·  走到前面再打扫");
        }else{
            Work(Job.Clean,now);
            Say("附近空间有限，就在这里打扫吧");
        }
        return true;
    }
    // A one-shot launch greeting, independent of roaming and cleaning outcomes.
    void LaunchGreeting(){
        if(prefs.greet&&lib.HasSalute)Manual(Job.Salute,true);
    }
    void Manual(Job action,bool launch=false){
        if(pressing)return;
        Interact(Now);
        if(action==Job.Look||action==Job.Doze){
            if(action==Job.Look?!lib.HasLook:!lib.HasDoze){Say("动作素材不可用");return;}
            if(job==action)return;
        }else if(action==Job.Rest){
            if(!lib.HasRest){Say("休息素材不可用");return;}
            if(job==Job.Rest)return;
        }else if(action==Job.Salute){
            if(!lib.HasSalute){Say("致意素材不可用");return;}
        }else if(!lib.Ready){Say("值日素材不可用，仍可正常散步");return;}
        if(action==Job.Akimbo&&!lib.HasAkimbo){Say("叉腰素材不可用");return;}
        if(action==Job.Clean){Patrol(Now,false);return;}
        ResetPose();Work(action,Now,launch);
    }
    void Work(Job action,double now,bool launch=false){
        job=action;mode=Mode.Work;start=now;dirty=true;
        sprite=action==Job.Look?LookFirst:action==Job.Doze?DozeFirst:10000;
        // Keep the original direction until the frontal clip finishes.
        if(action==Job.Rest||action==Job.Look||action==Job.Doze)RememberQuiet(action,now);
        else if(action!=Job.Salute)dir=0;
        wakeFrame=double.PositiveInfinity;
        workBlend=0;
        foot=Constrain(foot,safe);
        WorkSpeech(action,now,launch);
        if(action==Job.Look){Say("左右张望  ·  轻点和她打招呼");return;}
        if(action==Job.Doze){Say("站着犯困  ·  轻点叫醒她");return;}
        if(action==Job.Rest){Say("休息一下  ·  轻点可提前起身");return;}
        Say(job==Job.Salute?"老师，爱丽丝来报到啦！":job==Job.Clean?"正在打扫  ·  也可以随时拎起她":
            job==Job.Drop?"小表演  ·  老师，快看这边！":job==Job.Akimbo?"叉腰休息  ·  今天的值日完成啦！":"值日完成！");
    }
    void WakeFromRest(double now){
        // Shorten only the seated breathing beat, never skip from a bent knee
        // straight to a standing reaction. The rise still plays at 30 fps.
        double here=(now-start)*30-4;
        if(here>=119||!double.IsInfinity(wakeFrame))return;
        wakeFrame=Math.Max(52,here);Silence();
        Say("爱丽丝这就起来！");
    }
    void DutyTick(double now,double elapsed){
        if(job==Job.Look&&ReturningToFront(now))return;
        if(job==Job.Look?!lib.HasLook:job==Job.Doze?!lib.HasDoze:job==Job.Rest?!lib.HasRest:job==Job.Salute?!lib.HasSalute:!lib.Ready){Stand(now,false);return;}
        if(mode==Mode.Approach){
            int j=travelPlan.Index((int)(elapsed*60+1e-7));
            Step s=travelPlan.At(lib.approach,side,j);
            foot=Constrain(new PointF(origin.X+z*s.x,origin.Y+z*s.y),travelPlan.range);
            sprite=s.key;dirty=true;
            if(j>=178)dir=0;else if(j>=170)dir=side==0?7:1;
            if(j==LastStep)Work(Job.Clean,now);
            return;
        }
        int first,count;
        switch(job){
            case Job.Clean:first=Library.CleanKey;count=Library.CleanLength;break;
            case Job.Drop:first=Library.DropKey;count=Library.DropLength;break;
            case Job.Cheer:first=Library.CheerKey;count=Library.CheerLength;break;
            case Job.Akimbo:first=Library.AkimboKey;count=Library.AkimboLength;break;
            case Job.Salute:first=Library.SaluteKey;count=Library.SaluteLength;break;
            case Job.Look:first=LookFirst;count=Library.LookLength;break;
            case Job.Doze:first=DozeFirst;count=Library.DozeLength;break;
            case Job.Rest:first=Library.RestKey;count=Library.RestLength;break;
            default:Stand(now,false);return;
        }
        bool quietClip=job==Job.Look||job==Job.Doze;
        double phase=elapsed*30-(quietClip?0:4);
        if(job==Job.Rest&&phase>wakeFrame)
            phase+=Math.Min((phase-wakeFrame)*2,(119-wakeFrame)*2/3);
        int frame=(int)Math.Floor(phase+1e-7);
        float blend=quietClip?QuietBlend(frame,count):Ease(Math.Min(frame+4,count+3-frame)/12.0);
        dirty|=workBlend!=blend;workBlend=blend;
        sprite=frame<0||frame>=count?10000:first+frame;
        if(frame<count+(quietClip?0:3))return;
        Job next=afterClean;
        afterClean=Job.None;
        if(job==Job.Clean&&next!=Job.None&&prefs.free&&!prefs.focus){
            automatic=true;
            Work(next,now);return;
        }
        Job done=job;
        FinishAction(now);
        if(done==Job.Look||done==Job.Doze){Say("回到待机");return;}
        if(done==Job.Rest){Say("休息好了，回到待机");return;}
        Say(done==Job.Salute?"致意完毕，回到待机":done==Job.Drop?"小表演结束，回到待机":done==Job.Cheer?"庆祝完毕，休息一下":
            done==Job.Akimbo?"休息好啦！":"打扫完毕，休息一下");
    }
    void DutyUnavailable(){
        if(job==Job.Look||job==Job.Doze){
            if(job==Job.Look)lib.DisableLook();else lib.DisableDoze();
            Stand(Now,false);SyncUI();Say("动作素材无法读取，已回到待机");return;
        }
        if(job==Job.Rest){
            lib.DisableRest();Stand(Now,false);
            SyncUI();Say("休息素材无法读取，已回到待机");return;
        }
        if(job==Job.Salute){
            lib.DisableSalute();Stand(Now,false);
            SyncUI();Say("致意素材无法读取，已回到待机");return;
        }
        if(job==Job.Akimbo){
            lib.DisableAkimbo();dir=0;Stand(Now,false);
            SyncUI();Say("叉腰素材无法读取，其他值日动作仍可用");return;
        }
        lib.DisableDuty();dir=0;Stand(Now,false);
        SyncUI();Say("值日素材无法读取，已回到待机");
    }
}
