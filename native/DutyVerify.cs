using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

sealed partial class Pet {
    void VerifyShortRoutes(Action<string> log){
        var oldArea=area;var oldDpi=dpi;var oldZ=z;var oldFoot=foot;
        area=new Rectangle(0,0,2560,1528);dpi=1.5f;
        z=SizeAt(area,Preferences.MaxSize*dpi);
        foreach(var here in new[]{new PointF(1460,1094),new PointF(1100,1094),new PointF(1280,safe.Bottom)}){
            foreach(bool auto in new[]{false,true}){
                foot=here;Stand(0,false);
                if(auto)Check(Patrol(0,true),"auto short patrol");
                else cleanButton.PerformClick();
                double t=start;
                Check(mode==Mode.Approach,"must walk at 300% before sweeping");
                var previous=foot;
                int turns=0;
                int ticks=LastStep-travelPlan.skip;
                for(int i=0;i<=ticks;i++){
                    Advance(t+i/60.0);
                    Check(foot.X>=travelPlan.range.Left&&foot.X<=travelPlan.range.Right&&foot.Y>=travelPlan.range.Top&&foot.Y<=travelPlan.range.Bottom,"short route bounds");
                    Check(Math.Abs(foot.X-previous.X)<8,"continuous gait at loop join");
                    if(sprite>=53000&&sprite<55000)turns++;
                    previous=foot;
                }
                Check(turns==17&&mode==Mode.Work&&job==Job.Clean&&dir==0,"short turn and clean");
                Check(Math.Abs(foot.X-here.X)>450,"meaningful patrol distance");
                if(here.X==1460)Check(foot.X<here.X,"room on left");
                if(here.X==1100)Check(foot.X>here.X,"room on right");
                PointF site=foot;
                Advance(start+2);
                Check(foot==site&&sprite>=Library.CleanKey&&sprite<Library.CleanKey+Library.CleanLength,"sweep at destination");
                log("PASS 300% "+(auto?"auto":"manual")+" patrol ("+ticks+" ticks) "+here+" -> "+site+"; 17 turn frames");
            }
        }
        foot=new PointF(1280,1094);Stand(0,false);
        Check(BeginRoute(2,false,0),"short ordinary walk");
        Advance(2.21);
        Check(mode==Mode.Idle&&foot.X>1900&&foot.X<=safe.Right,"short walk finishes");
        dir=0;area=new Rectangle(0,0,1920,1040);z=SizeAt(area,Preferences.MaxSize*dpi);
        foot=new PointF(960,safe.Bottom);Stand(0,false);
        Check(Patrol(0,false)&&mode==Mode.Approach&&travelPlan.skip==RepeatTicks,"shorter stride on narrow desktop");
        Advance(2.21);
        Check(mode==Mode.Work&&Math.Abs(foot.X-960)>350&&foot.Y==safe.Bottom,"narrow travel distance");
        area=new Rectangle(0,0,720,1280);z=SizeAt(area,Preferences.MaxSize*dpi);
        foot=new PointF(360,safe.Bottom);Stand(0,false);
        Check(!Patrol(0,true)&&Patrol(0,false)&&job==Job.Clean,"only stationary if no usable room");
        area=oldArea;dpi=oldDpi;z=oldZ;foot=oldFoot;dir=0;Stand(0,false);
        log("PASS short walk, compressed stride, narrow portrait fallback");
    }
    void VerifyDuty(Action<string> log,Action<string> shot){
        if(!lib.Ready)throw new InvalidOperationException("Missing duty pack");
        var center=foot;
        modeButtons[2].PerformClick();
        patrolWeight.Value=0;dropWeight.Value=0;cheerWeight.Value=0;
        akimboChance.Value=0;
        for(int i=0;i<100;i++)Check(PatrolWeight==0&&PickEnding(i,i%10)==Job.None,"disabled weight");
        var zero=new Preferences(prefs.path);
        Check(zero.patrol==0&&zero.drop==0&&zero.cheer==0&&zero.akimboPercent==0,"save zero");
        akimboButton.PerformClick();
        Check(job==Job.Akimbo,"manual even at zero");
        Stand(0,false);
        cleanButton.PerformClick();
        Check(mode==Mode.Approach,"manual when disabled");
        stopButton.PerformClick();
        Check(!prefs.auto&&mode==Mode.Idle,"stop");
        modeButtons[2].PerformClick();patrolWeight.Value=10;dropWeight.Value=7;cheerWeight.Value=5;
        var saved=new Preferences(prefs.path);
        Check(saved.patrol==10&&saved.drop==7&&saved.cheer==5,"custom weights");
        akimboChance.Value=35;
        int[] buckets=new int[6];
        for(int n=0;n<100;n++)for(int i=0;i<22;i++)buckets[(int)PickEnding(n,i)]++;
        Check(buckets[0]==650&&buckets[2]==455&&buckets[3]==325&&buckets[4]==770&&buckets[5]==0&&PatrolWeight==10,"absolute 35 percent and no random greeting");
        Check(new Preferences(prefs.path).akimboPercent==35,"35% saved");
        akimboChance.Value=100;
        Check(Patrol(0,true)&&afterClean==Job.Akimbo,"auto patrol chooses guaranteed ending");
        Advance(4);Check(job==Job.Clean,"first clean");
        Advance(8);Check(job==Job.Akimbo,"after cleaning");
        PointF endFoot=foot;
        for(int k=0;k<Library.AkimboLength;k++){
            Advance(8+(k+4)/30.0);
            Check(sprite==Library.AkimboKey+k&&foot==endFoot,"akimbo track");
            lib.Get(sprite);
            if(k==47)shot("akimbo");
            if(k==68)shot("smile");
        }
        Advance(12);Check(mode==Mode.Idle&&foot==endFoot,"return to idle");
        foot=center;
        Check(Patrol(13,false)&&afterClean==Job.Akimbo,"manual patrol can append");
        akimboChance.Value=0;
        Check(afterClean==Job.None,"cancel pending at 0%");
        akimboChance.Value=35;Stand(14,false);
        log("PASS akimbo: 770/2200 at 35%, 0 and 100%, persisted, manual, 109 decoded, cancel pending, return");
        Check(Patrol(0,true),"auto");
        focusBox.Checked=true;
        ChooseActivity(0);
        Check(mode==Mode.Idle&&new Preferences(prefs.path).focus,"focus pauses");
        Check(Patrol(0,false)&&afterClean==Job.None,"no extra while focused");
        Stand(0,false);
        var p=Point.Round(foot);
        Press(p,0);Drag(p,.4);Drag(p,8.6);
        Check(!speaking&&mark==0,"focused hold");
        Release(8.6,false);Advance(9.6);
        focusBox.Checked=false;
        patrolWeight.Value=6;dropWeight.Value=2;cheerWeight.Value=2;
        modeButtons[2].PerformClick();
        log("PASS duty weights: saved 0, custom values, random ranges, manual override, quiet hold, pause");
        foreach(int lane in new[]{0,1}){
            foot=new PointF(lane==0?safe.Right-1:safe.Left+1,center.Y);
            PointF before=foot;
            Check(Patrol(0,false)&&side==lane,"choose inward lane");
            afterClean=lane==0?Job.Drop:Job.Cheer;
            for(int j=0;j<=208;j++){
                Advance(j/60.0);
                Check(travelPlan.range.Contains(foot)&&lib.Has(sprite),"approach bounds");
                if(j>=165&&j<=181)lib.Get(sprite);
                if(j==173)shot("arrive"+lane);
            }
            Check(mode==Mode.Work&&job==Job.Clean&&dir==0&&Math.Abs(foot.X-before.X)>z,"walk before sweep");
            PointF site=foot;
            for(int j=0;j<535&&onDuty;j++){
                Advance(208/60.0+j/30.0);
                Check(foot==site&&lib.Has(sprite),"stationary work");
                if(sprite>=50000)lib.Get(sprite);
                if(sprite==Library.CleanKey+21)shot("sweep");
                if(sprite==Library.CleanKey+65)shot("grip66");
                if(sprite==Library.DropKey+80)shot("dropped");
                if(sprite==Library.DropKey+199)shot("retrieve");
                if(sprite==Library.CheerKey+14)shot("celebrate");
            }
            Check(mode==Mode.Idle&&sprite==10000&&foot==site,"full duty returns to front idle");
        }
        log("PASS inward choice on both edges -> approach -> clean -> slip or cheer -> idle");
        modeButtons[0].PerformClick();
        foreach(int act in new[]{0,1,2,3,4,5}){
            foot=center;Stand(0,false);
            if(act==0){Check(Patrol(0,false),"approach");Advance(2.87);}
            else{Work((Job)act,0);Advance(act==2?6.51:.69);}
            var anchor=foot;
            Point tap=Point.Round(anchor);
            Press(tap,10);Drag(new Point(tap.X+47,tap.Y-31),10.02);
            Check(mode==Mode.Up&&job==Job.None&&afterClean==Job.None,"cancel on grab");
            Release(10.02,true);Advance(11);Advance(19);
            Check(mode==Mode.Idle&&foot.X==anchor.X+47&&foot.Y==anchor.Y-31,"new landing");
        }
        VerifyShortRoutes(log);
        stopButton.PerformClick();foot=center;Stand(0,false);
        dropButton.PerformClick();Check(job==Job.Drop,"manual drop");
        cheerButton.PerformClick();Check(job==Job.Cheer,"manual cheer");
        stopButton.PerformClick();
        log("PASS 6 drag interruptions incl. salute, release at new spot, bottom edge fallback, 5 manual buttons");
    }
}
