using System;
using System.Drawing;

sealed partial class Pet {
    void VerifyDozeViews(Action<string> log, Action<string> shot){
        var home=foot;
        int wakes=0,corners=0;
        foreach(ActivityMode option in new[]{ActivityMode.Off,ActivityMode.Still,ActivityMode.Free}){
            SetActivity(option);
            for(int v=0;v<9;v++){
                int facing=v==8?6:v;
                dir=facing;mirrorRest=v==8;foot=home;Stand(0,false);
                int idle=sprite,first=Library.DozeStart(v);
                dozeButton.PerformClick();
                double t=start;
                Check(!automatic&&job==Job.Doze&&sprite==first,"doze manual at zero");
                for(int i=0;i<174;i++){
                    Advance(t+i/30.0);
                    Check(sprite==first+i&&QuietView==v&&foot==home,"doze view retained");
                    if(option!=ActivityMode.Off)continue;
                    CheckVisible("doze view");
                    if(i==113||i==127)shot("doze-"+v+"-"+i);
                    else lib.Get(sprite);
                    Check(lib.Loaded<=144,"bounded doze cache");
                }
                Advance(t+5.81);
                Check(mode==Mode.Idle&&sprite==idle&&foot==home&&dir==facing&&
                    new Preferences(prefs.path).direction==facing,"doze return and save");
                if(option!=ActivityMode.Still)continue;
                var pt=Point.Round(home);
                for(int i=0;i<174;i++){
                    Stand(0,false);Work(Job.Doze,0);
                    double now=i/30.0;
                    Advance(now);
                    Press(pt,now);Release(now+.01,true);
                    Check(job==Job.Doze&&sprite>=first+Math.Max(i,119)&&sprite<first+174,"wake same view");
                    var wake=start;
                    Press(pt,now+.015);Release(now+.02,true);
                    Check(start==wake&&job==Job.Doze,"wake not restarted");
                    Advance(now+2);
                    Check(mode==Mode.Idle&&sprite==idle&&foot==home,"wake returns to idle");
                    wakes++;
                }
            }
        }
        SetActivity(ActivityMode.Still);
        dozeWeight.Value=10;
        for(int view=0;view<9;view++){
            dir=view==8?6:view;mirrorRest=view==8;
            for(int c=0;c<4;c++){
                foot=Corner(safe,c);Stand(0,false);
                var site=foot;
                var idle=sprite;
                dozeAt=lastInteraction=0;lastQuiet=Job.None;
                autoAt=181;
                for(int n=0;n<100&&mode==Mode.Idle;n++)ScheduleIdle(autoAt+.01,23,false);
                Check(automatic&&job==Job.Doze&&sprite==Library.DozeStart(view),"automatic doze direction");
                double t=start;
                for(int i=0;i<174;i++){
                    Advance(t+i/30.0);
                    CheckVisible("edge doze");
                    Check(foot==site&&sprite==Library.DozeStart(view)+i,"doze corner no drift");
                    if(i==0||i==173)Check(Point.Round(DrawAnchor(lib.Metadata(sprite)))==Point.Round(site),"doze join");
                }
                Advance(t+5.81);
                Check(foot==site&&mode==Mode.Idle&&sprite==idle,"doze landing");
                corners++;
            }
            foot=home;Stand(0,false);Manual(Job.Doze);
            var point=Point.Round(home);
            double tap=start+3.75;
            Advance(tap);Press(point,tap);Release(tap+.01,true);
            Advance(tap+.08);
            Press(point,tap+.09);Drag(new Point(point.X+44,point.Y-16),tap+.11);
            Check(mode==Mode.Up&&job==Job.None,"doze grab during wake");
            var dest=foot;Release(tap+.14,true);Advance(tap+1);
            Check(mode==Mode.Idle&&foot==dest,"doze no resume after drop");
        }
        dozeWeight.Value=0;
        foot=home;dir=0;Stand(0,false);
        log("PASS directional doze: "+wakes+" wake and repeat taps, "+corners+" automatic corner starts, 9 wake drags, all three modes");
    }
}
