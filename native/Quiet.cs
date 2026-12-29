using System;

// Both stationary and roaming modes use a single idle opportunity. Only
// roaming draws movement tickets. Cooldowns use monotonic time; local time
// is consulted solely for the night preference.
sealed partial class Pet {
    double lastInteraction,lookAt,dozeAt,restAt,lastQuietAt;
    Job lastQuiet;
    int QuietView {get{return mirrorRest&&dir==6?8:dir;}}
    int LookFirst {get{return Library.LookStart(QuietView);}}
    int DozeFirst {get{return Library.DozeStart(QuietView);}}
    static float QuietBlend(int frame,int length){
        return Ease(Math.Min(frame,length-1-frame)/12.0);
    }
    int lookReturn=-1,lookTarget,turnSteps;
    double replyDelay;
    double returnAt;

    void Interact(double now){lastInteraction=now;}
    int LookWeight{get{return lib.HasLook?prefs.look:0;}}
    int DozeWeight{get{return lib.HasDoze?prefs.doze:0;}}
    bool SeparateRests(double now){
        // In still mode wait for a different action between sitting and
        // dozing. If looking is disabled, allow a long ordinary idle instead.
        return (!prefs.free&&LookWeight>0)||now-lastQuietAt<90;
    }
    int SleepWeight(double now,int hour){
        if(now-lastInteraction<180||now<dozeAt||lastQuiet==Job.Rest&&SeparateRests(now))return 0;
        return DozeWeight*(hour>=22||hour<6?2:1);
    }
    void RememberQuiet(Job action,double now){
        lastQuiet=action;lastQuietAt=now;
        if(action==Job.Look)lookAt=now+45+rng.NextDouble()*45;
        if(action==Job.Doze)dozeAt=now+300+rng.NextDouble()*180;
        if(action==Job.Rest)restAt=now+45+rng.NextDouble()*45;
    }
    void ScheduleIdle(double now,int hour,bool quiet){
        if(!prefs.auto||prefs.focus||pressing||mode!=Mode.Idle||menu.Visible||now<autoAt)return;
        if(quiet){autoAt=now+6;return;}
        int look=now>=lookAt?LookWeight:0;
        int sleep=SleepWeight(now,hour);
        int sit=!prefs.free&&now>=restAt&&!(lastQuiet==Job.Doze&&SeparateRests(now))?RestWeight:0;
        // A quiet turn may just be ordinary breathing, even if only one
        // action is enabled. Zero therefore really means manual only.
        int roll=rng.Next(10+look+sleep+sit);
        Job chosen=roll<look?Job.Look:roll<look+sleep?Job.Doze:roll<look+sleep+sit?Job.Rest:Job.None;
        if(chosen==Job.Doze&&prefs.free&&PlannedActivity()==Activity.Rest)chosen=Job.None;
        if(chosen!=Job.None){
            ResetPose();automatic=true;Work(chosen,now);
        }else if(prefs.free)ChooseActivity(now);
        else autoAt=now+IdleDelay();
    }

    void BeginReply(double now){
        if(mode==Mode.Reply)return;
        if(!lib.HasReply){Stand(now,true);Say("回应素材不可用，已回到待机");return;}
        ResetPose();mode=Mode.Reply;start=now;
        ReplyFrame(0);Speak(Cue.Tap,now);
    }
    void FaceForReply(double now){
        if(lookReturn>=0)return;
        int frame=sprite-LookFirst;
        bool forward=frame<11||frame>=114||Math.Abs(frame-46)<=1;
        if(dir==0&&forward){BeginReply(now);return;}
        // Turn through the closest profile(s) while the gaze returns to centre.
        // Only change the drawing; the pre-tap idle still owns the feet.
        automatic=false;
        Silence();lookReturn=frame;
        lookTarget=forward?frame:frame<29?10:frame<80?46:114;
        turnSteps=dir>4?dir-8:dir;
        if(dir==4&&frame>=47&&frame<106)turnSteps=-4;
        replyDelay=Math.Min(.23,Math.Max(Math.Abs(lookTarget-frame)/30.0,Math.Abs(turnSteps)*.065));
        returnAt=now;
    }
    bool ReturningToFront(double now){
        if(lookReturn<0)return false;
        float progress=Unit((now-returnAt)/replyDelay);
        if(progress>=1)BeginReply(now);
        else{
            int view=(8+Round(turnSteps*(1-progress)))%8;
            if(view==dir)view=QuietView;
            int pose=Round(lookReturn+(lookTarget-lookReturn)*Ease(progress));
            sprite=Library.LookStart(view)+pose;
            workBlend=QuietBlend(pose,Library.LookLength)*(1-progress);
            dirty=true;
        }
        return true;
    }
    // The authored wake starts at frame 119 with a deep nod. Enter further
    // into the same head lift for shallow nods so a tap never forces a dip.
    void WakeFromDoze(double now){
        double frame=(now-start)*30;
        if(frame>=119)return;
        int entry=frame<30?124:frame<44?123:frame<63?122:frame<81?123:
                  frame<95?122:frame<106?121:119;
        start=now-entry/30.0;
        DutyTick(now,now-start);
        Speak(Cue.Wake,now);
        Say("爱丽丝醒啦！");
    }
}
