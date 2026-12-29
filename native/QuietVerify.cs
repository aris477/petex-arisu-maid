using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;

sealed partial class Pet {
    bool VerifyQuiet(Action<string> log,Action<string> shot,string output){
        var home=foot;
        var point=Point.Round(foot);
        foreach(var action in new[]{Job.Look,Job.Doze}){
            bool look=action==Job.Look;
            bool available=look?lib.HasLook:lib.HasDoze;
            if(available){
                Manual(action);Advance(start+21/30.0);Render();
                if(look?lib.HasLook:lib.HasDoze){Stand(0,false);continue;}
            }
            Check(look?!lookButton.Enabled&&!lookWeight.Enabled&&!lookItem.Enabled&&LookWeight==0:
                       !dozeButton.Enabled&&!dozeWeight.Enabled&&!dozeItem.Enabled&&DozeWeight==0,"missing quiet disabled");
            Manual(action);Check(mode==Mode.Idle,"missing manual ignored");
            modeButtons[1].PerformClick();
            restWeight.Value=0;
            if(look)dozeWeight.Value=0;else lookWeight.Value=0;
            for(int i=1;i<=60;i++)ScheduleIdle(500*i,23,false);
            Check(mode==Mode.Idle,"no unavailable starts");
            Manual(look?Job.Doze:Job.Look);Advance(start+1);Render();
            Check(job==(look?Job.Doze:Job.Look)&&lib.HasRest&&lib.Ready,"other packs retained");
            log("PASS missing "+(look?"Look":"Doze")+(available?".png":".pak")+": isolated, zero auto, other clip works");
            return false;
        }
        var legacy=Path.Combine(output,"legacy.ini");
        foreach(int old in new[]{0,1}){
            File.WriteAllText(legacy,"auto="+old+"\nsize=344\njogSpeed=70\nrest=2\n");
            var migrated=new Preferences(legacy);
            Check(migrated.activity==(old==0?ActivityMode.Off:ActivityMode.Free)&&migrated.look==5&&
                migrated.doze==2&&migrated.size==344&&migrated.jogSpeed==70&&migrated.rest==2,"legacy mapping");
        }
        foreach(int i in new[]{1,2,0}){
            modeItems[i].PerformClick();
            Check(new Preferences(prefs.path).activity==(ActivityMode)i&&modeItems[i].Checked&&
                modeButtons[i].BackColor==blue,"saved mode and synchronized UI");
        }
        log("PASS both legacy modes; 3 modes persisted via tray and panel");
        lookWeight.Value=0;dozeWeight.Value=0;restWeight.Value=0;
        modeButtons[1].PerformClick();
        var saved=new Preferences(prefs.path);
        Check(saved.look==0&&saved.doze==0&&saved.rest==0,"zero persisted");
        for(int i=1;i<=100;i++){ScheduleIdle(500*i,23,false);Check(mode==Mode.Idle,"manual only");}
        foreach(var action in new[]{Job.Look,Job.Doze}){
            bool look=action==Job.Look;
            int first=look?Library.LookStart(8):Library.DozeStart(8),count=look?132:174;
            dir=6;mirrorRest=true;Stand(0,false);
            (look?lookItem:dozeItem).PerformClick();
            Check(!automatic&&job==action,"manual menu at zero");
            double begin=start;
            for(int j=0;j<count;j++){
                Advance(begin+j/30.0);
                Check(sprite==first+j&&foot==home,"ordered stationary clip");
                CheckVisible("quiet");lib.Get(sprite);
                if(look&&j==69)shot("look");
                if(!look&&j==113)shot("doze");
                if(!look&&j==127)shot("wake");
            }
            Advance(begin+count/30.0);
            var after=new Preferences(prefs.path);
            Check(mode==Mode.Idle&&dir==6&&mirrorRest&&sprite==Library.MirrorIdle&&foot==home&&after.direction==dir&&
                after.activity==ActivityMode.Still,"manual look and doze keep facing");
            for(int j=0;j<count;j++){
                dir=6;mirrorRest=true;Stand(0,false);Work(action,0);
                double t=j/30.0;
                Advance(t);Press(point,t);Release(t+.01,true);Advance(t+.27);
                Check(look?mode==Mode.Reply:job==Job.Doze&&sprite>=first+119&&sprite<first+count||mode==Mode.Idle,"tap outcome "+j);
                if(mode!=Mode.Idle){
                    var original=start;
                    Press(point,t+.28);Release(t+.29,true);
                    Check(original==start,"no tap rewind");
                }
                Advance(t+2.4);Check(mode==Mode.Idle&&foot==home,"tap finished");
                dir=6;mirrorRest=true;Stand(0,false);Work(action,0);Advance(t);Press(point,t);
                Drag(new Point(point.X-41,point.Y+9),t+.02);
                Check(mode==Mode.Up&&job==Job.None&&foot.X==home.X-41,"drag interrupts");
                var end=foot;Release(t+.03,true);Advance(t+1);
                Check(mode==Mode.Idle&&foot==end,"lands at new site");
                foot=home;
            }
        }
        VerifyLookViews(log,shot);
        VerifyDozeViews(log,shot);
        log("PASS 306 ordered frames, 306 tap responses and 306 drag/drop interruptions, manual at zero");
        lookWeight.Value=10;dozeWeight.Value=10;
        saved=new Preferences(prefs.path);
        Check(saved.look==10&&saved.doze==10,"increased weights persist");
        lookAt=dozeAt=restAt=0;lastQuiet=Job.None;
        Interact(1000);
        Check(SleepWeight(1179.999,23)==0&&SleepWeight(1180,22)==20&&SleepWeight(1180,5)==20&&
            SleepWeight(1180,6)==10&&SleepWeight(1180,21)==10,"three minutes, local night boundaries");
        Press(point,1181);Release(1181.03,true);
        Check(SleepWeight(1182,22)==0,"touch resets time");
        Stand(1200,false);Manual(Job.Look);
        Check(SleepWeight(lastInteraction+179,12)==0&&lastInteraction<1200,"manual resets time");
        Stand(0,false);ScheduleIdle(9000,22,true);
        Check(mode==Mode.Idle&&autoAt==9006,"quiet desktop prevents scheduled starts");
        for(int i=1;i<=100&&mode==Mode.Idle;i++)ScheduleIdle(9000+30*i,22,false);
        Check(automatic&&onDuty,"scheduled stationary action");
        PauseAutomatic(13000,true);
        Check(mode==Mode.Idle&&!automatic,"full screen interrupts");
        focusBox.Checked=true;
        ScheduleIdle(14000,2,false);Check(mode==Mode.Idle,"focus suppresses schedule");
        dozeButton.PerformClick();Check(job==Job.Doze&&!automatic,"manual in focus");
        Stand(0,false);focusBox.Checked=false;
        log("PASS 180 s since touch or manual action; night 22:00-06:00 x2; focus and simulated fullscreen");
        restWeight.Value=2;
        foreach(bool free in new[]{false,true}){
            modeButtons[free?2:1].PerformClick();
            int looks=0,sleeps=0,sits=0,routes=0,previous=0;
            dir=6;mirrorRest=true;foot=Corner(safe,0);
            var site=foot;
            Stand(0,false);lookAt=dozeAt=restAt=lastInteraction=0;lastQuiet=Job.None;
            double now=0;
            for(int i=0;i<500;i++){
                now=autoAt+.01;
                ScheduleIdle(now,i%24,false);
                Check(!automatic||!prefs.focus,"no spontaneous start in focus");
                if(mode==Mode.Idle){Check(!free&&autoAt>now,"valid idle gap");continue;}
                bool here=job==Job.Look||job==Job.Doze||job==Job.Rest;
                Check(automatic&&(free||here),"only stationary actions");
                if(job==Job.Look){
                    Check(lookAt-now>=45&&lookAt-now<=90,"look cooldown");
                    looks++;previous=1;
                }else if(job==Job.Doze){
                    Check(now>=180&&dozeAt-now>=300&&dozeAt-now<=480&&previous!=3,"sleep spacing");
                    sleeps++;previous=2;
                }else if(job==Job.Rest){
                    Check(previous!=2,"rest after sleep");sits++;previous=3;
                }else{routes++;previous=4;}
                for(int j=0;j<4&&mode!=Mode.Idle;j++)Advance(start+12);
                Check(mode==Mode.Idle&&(free||foot==site&&dir==6&&mirrorRest),"stationary anchor at edge");
            }
            Check(looks>0&&sleeps>0&&sits>0&&(free?routes>0:routes==0),"weighted stationary actions selected");
            log("PASS 500 simulated idle opportunities, "+prefs.activity+" look/doze/rest/routes="+looks+"/"+sleeps+"/"+sits+"/"+routes);
        }
        modeButtons[0].PerformClick();
        Stand(0,false);ScheduleIdle(30000,22,false);
        Check(mode==Mode.Idle,"disabled mode never starts");
        lookWeight.Value=5;dozeWeight.Value=2;
        modeButtons[1].PerformClick();
        using(var img=new Bitmap(panel.Width,panel.Height)){
            panel.DrawToBitmap(img,new Rectangle(Point.Empty,panel.Size));
            img.Save(Path.Combine(output,"still-panel.png"),ImageFormat.Png);
        }
        modeButtons[0].PerformClick();
        foot=home;dir=0;Stand(0,false);
        return true;
    }
}
