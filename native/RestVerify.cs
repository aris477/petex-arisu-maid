using System;
using System.Drawing;
using System.IO;

sealed partial class Pet {
    void CheckFrontFinish(int d,PointF home,bool roaming){
        int expected=roaming?(d==8?6:d):0;
        bool mirrored=roaming&&d==8;
        int first=mirrored?Library.MirrorIdle:10000+expected*400;
        Check(mode==Mode.Idle&&sprite==first&&dir==expected&&mirrorRest==mirrored,"final facing "+d);
        Check(foot==home,"unchanged position away from edge");
        var saved=new Preferences(prefs.path);
        Check(saved.direction==expected&&saved.auto==roaming,"saved facing and auto");
        Advance(start+.51);
        Check(sprite==first+15,"idle holds facing");
    }
    bool VerifyRest(Action<string> log,Action<string> shot){
        var home=foot;
        var point=Point.Round(foot);
        int prior=prefs.rest;
        bool present=lib.HasRest;
        if(present){
            restItem.PerformClick();
            Check(job==Job.Rest&&!automatic,"manual rest menu");
            Advance(start+92/30.0);
            Render();
        }
        if(!lib.HasRest){
            Check(!headPatBox.Enabled&&!CanStroke()&&!restButton.Enabled&&!restItem.Enabled&&!restWeight.Enabled,"rest controls disabled");
            Check(!lib.Has(Library.RestKey)&&!lib.workBox.ContainsKey(Library.RestKey),"bad index cleared");
            Manual(Job.Rest);
            Check(mode==Mode.Idle&&job==Job.None&&lib.HasReply&&lib.HasJog&&lib.HasSalute&&lib.Ready,"bad rest isolated");
            prefs.activity=ActivityMode.Free;prefs.rest=10;
            ChooseActivity(0);
            Check(job!=Job.Rest&&RestWeight==0,"missing rest excluded");
            Stand(0,false);Manual(Job.Clean);Check(onDuty,"patrol still works");
            log("PASS missing "+(present?"Rest.png":"Rest.pak")+": isolated, auto excluded, menu disabled");
            return false;
        }
        Advance(start+7);
        Check(mode==Mode.Idle&&dir==0&&home==foot,"rest independent of duty");
        if(!lib.Ready||!lib.HasAkimbo)return true;
        restWeight.Value=10;
        restWeight.Value=0;
        Check(new Preferences(prefs.path).rest==0,"persist rest 0");
        modeButtons[2].PerformClick();
        for(int i=0;i<10+prefs.jog+prefs.patrol;i++){
            Stand(0,false);ChooseActivity(0);
            Check(job!=Job.Rest,"zero excludes auto rest");
        }
        Stand(0,false);restButton.PerformClick();
        Check(job==Job.Rest&&!automatic,"manual button at zero");
        stopButton.PerformClick();Check(mode==Mode.Idle&&!prefs.auto,"stop rest");
        restWeight.Value=10;
        Check(new Preferences(prefs.path).rest==10,"persist rest 10");
        ChooseActivity(0);Check(mode==Mode.Idle,"auto off");
        modeButtons[2].PerformClick();
        int rests=0;
        for(int i=0;i<10+prefs.jog+prefs.patrol+prefs.rest;i++){
            foot=home;dir=0;Stand(0,false);ChooseActivity(0);
            if(job==Job.Rest&&automatic)rests++;
        }
        Check(rests==10,"weighted rest distribution");
        for(int i=0;i<10+prefs.jog+prefs.patrol+prefs.rest;i++){
            foot=home;dir=0;Stand(0,false);ChooseActivity(0);
            if(job==Job.Rest)break;
        }
        Advance(3.0);
        Check(job==Job.Rest&&automatic&&sprite==Library.RestKey+86,"auto seated");
        focusBox.Checked=true;
        Check(mode==Mode.Idle,"focus cancels automatic rest");
        ChooseActivity(0);Check(mode==Mode.Idle,"no automatic rest during focus");
        restButton.PerformClick();Check(job==Job.Rest&&!automatic,"focused manual rest");
        Stand(0,false);focusBox.Checked=false;modeButtons[0].PerformClick();restWeight.Value=prior;
        log("PASS rest 0/10 persisted, distribution, right-click, manual at zero, focus, auto disabled");
        foreach(bool roaming in new[]{true,false})for(int d=0;d<=8;d++){
            prefs.activity=roaming?ActivityMode.Free:ActivityMode.Off;
            dir=d==8?6:d;mirrorRest=d==8;
            foot=home;Stand(0,false);
            if(d==6)restItem.PerformClick();else restButton.PerformClick();
            var begin=start;
            for(int i=0;i<Library.RestLength;i++){
                Advance(begin+(i+4)/30.0);
                Check(sprite==Library.RestKey+i&&foot==home,"rest order and site");
                CheckVisible("rest");
                if(d==0&&!roaming){
                    if(i==31||i==88||i==145)shot("rest-"+i);
                    else lib.Get(sprite);
                    Check(lib.Loaded<=144,"bounded cache");
                }
            }
            Advance(begin+6.5);
            CheckFrontFinish(d,home,roaming);
            if(!roaming&&d==6)shot("rest-front");
        }
        dir=6;mirrorRest=true;Stand(0,false);Work(Job.Rest,0);Advance(3);
        Press(point,3);Release(3.02,true);Advance(6);
        CheckFrontFinish(8,home,false);
        log("PASS rest facing: auto off -> front, auto on -> previous, 8 facings + mirror, early wake, saved direction");
        dir=0;Stand(0,false);
        for(int i=0;i<Library.RestLength;i++){
            foot=home;Stand(0,false);Work(Job.Rest,0);
            double t=(i+4)/30.0;
            Advance(t);Press(point,t);
            int dx=i%2==0?-40:40;
            Drag(new Point(point.X+dx,point.Y-25),t+.02);
            Check(mode==Mode.Up&&job==Job.None&&foot.X==home.X+dx&&foot.Y==home.Y-25,"interrupt rest");
            var dest=foot;Release(t+.03,true);Advance(t+1);
            Check(mode==Mode.Idle&&foot==dest,"land without resuming rest");
        }
        foot=home;Stand(0,false);Work(Job.Rest,0);Advance(3);
        Press(point,3);Drag(point,3.31);Check(mode==Mode.Up,"hold lifts seated pet");
        Release(3.35,true);Advance(4.5);
        for(int i=0;i<187;i++){
            Stand(0,false);Work(Job.Rest,0);double t=(i+4)/30.0;
            Advance(t);Press(point,t);Release(t+.01,true);
            int previous=i;
            for(int k=i+1;k<196&&mode==Mode.Work;k++){
                Advance((k+4)/30.0);
                if(sprite==10000)break;
                int j=sprite-Library.RestKey;
                Check(j>=previous&&j-previous<=(previous>=52&&previous<119?3:1),"tap retains transitions");
                previous=j;
            }
            Check(previous==186,"full rise on tap");
            // Even a tap at frame 72 must finish at least 0.9 s early.
            Advance(i<72?5.5:6.5);Check(mode==Mode.Idle&&foot==home,"tap end "+i);
        }
        log("PASS rest: 187 poses, 8 directions + mirrored idle, 187 drags, long press, 187 taps, original foot and bounded cache");
        return true;
    }
}
