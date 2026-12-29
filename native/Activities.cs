using System;

// Only spontaneous starts draw from the bag. A clean-up ending, manual
// action or pause neither draws a ticket nor resets the previous activity.
enum Activity { Walk, Turn, Patrol, Jog, Rest, None }

sealed class ActivityBag {
    readonly int[] left=new int[(int)Activity.None];
    int total,patrolWeight,jogWeight,restWeight;

    public Activity Draw(Random random,Activity previous,int patrol,int jog,int rest){
        if(total==0||patrol!=patrolWeight||jog!=jogWeight||rest!=restWeight){
            // The ten walking tickets include the old one-in-three turn chance.
            int turns=random.Next(3)==0?4:3;
            left[(int)Activity.Walk]=10-turns;
            left[(int)Activity.Turn]=turns;
            left[(int)Activity.Patrol]=patrolWeight=patrol;
            left[(int)Activity.Jog]=jogWeight=jog;
            left[(int)Activity.Rest]=restWeight=rest;
            total=10+patrol+jog+rest;
        }
        int exclude=(int)previous;
        int available=total-(previous==Activity.None?0:left[exclude]);
        // With optional weights off, only ordinary walking can outnumber
        // all alternatives. Spend those tickets rather than inventing actions.
        if(available==0){exclude=-1;available=total;}
        int pick=random.Next(available);
        int chosen=-1;
        for(int i=0;i<left.Length;i++){
            if(i==exclude)continue;
            // Place a majority now so it can't be stranded at the end.
            if(left[i]*2>total){chosen=i;break;}
            pick-=left[i];
            if(chosen<0&&pick<0)chosen=i;
        }
        left[chosen]--;total--;
        return (Activity)chosen;
    }
}

sealed partial class Pet {
    readonly ActivityBag activities=new ActivityBag();
    Activity lastAuto=Activity.None;
    int lastWalkDir;
    int PatrolWeight{get{return lib.Ready?prefs.patrol:0;}}
    int JogWeight{get{return lib.HasJog?prefs.jog:0;}}
    int RestWeight{get{return lib.HasRest?prefs.rest:0;}}

    // Peek before a spontaneous doze: the action immediately after it must
    // not be another rest. Preserve both the ticket and the old round counts.
    Activity pending=Activity.None;
    int pendingPatrol,pendingJog,pendingRest;
    Activity PlannedActivity(){
        if(pending==Activity.None||pendingPatrol!=PatrolWeight||pendingJog!=JogWeight||pendingRest!=RestWeight){
            pendingPatrol=PatrolWeight;pendingJog=JogWeight;pendingRest=RestWeight;
            pending=activities.Draw(rng,lastAuto,pendingPatrol,pendingJog,pendingRest);
        }
        return pending;
    }
    void NextWalk(double now){
        ScheduleIdle(now,DateTime.Now.Hour,QuietDesktop());
    }
    bool AutoWalk(double now){
        int first=rng.Next(8);
        for(int i=0;i<8;i++){
            int d=(first+i)%8;
            if(lastAuto==Activity.Walk&&(d==lastWalkDir||d==(lastWalkDir+4)%8))continue;
            if(BeginRoute(d,false,now,true))return true;
        }
        return lastAuto==Activity.Walk&&(BeginRoute(lastWalkDir,false,now,true)||
            BeginRoute((lastWalkDir+4)%8,false,now,true));
    }
    void ChooseActivity(double now){
        if(!prefs.free||prefs.focus||pressing||mode!=Mode.Idle)return;
        Activity next=PlannedActivity();
        pending=Activity.None;
        bool started;
        switch(next){
            case Activity.Rest:ResetPose();automatic=true;Work(Job.Rest,now);started=true;break;
            case Activity.Jog:started=TryAutoJog(now);break;
            case Activity.Patrol:started=Patrol(now,true);break;
            case Activity.Turn:started=Turn(now,true);break;
            default:started=false;break;
        }
        // Consume a blocked route once. Remember the action actually seen,
        // including short walks substituted for a jog, patrol or reversal.
        if(!started&&!AutoWalk(now)){autoAt=now+10;return;}
        automatic=true;
        lastAuto=mode==Mode.Walk?Activity.Walk:next;
        if(lastAuto!=Activity.Rest)lastQuiet=Job.None;
        if(lastAuto==Activity.Walk)lastWalkDir=routeDir;
    }
}
