using System;
using System.Drawing;

sealed partial class Pet {
    void VerifyLookViews(Action<string> log, Action<string> shot){
        var home=foot;
        int taps=0,frames=0;
        foreach(ActivityMode option in new[]{ActivityMode.Off,ActivityMode.Still,ActivityMode.Free}){
            SetActivity(option);
            for(int view=0;view<=8;view++){
                int facing=view==8?6:view;
                int first=Library.LookStart(view);
                dir=facing;mirrorRest=view==8;foot=home;Stand(0,false);
                var idle=lib.Metadata(sprite);
                lookButton.PerformClick();
                double began=start;
                Check(job==Job.Look&&sprite==first&&!automatic,"first frame follows current idle");
                var beginFrame=lib.Metadata(sprite);
                Check(beginFrame.Bounds==idle.Bounds&&beginFrame.flipped==idle.flipped,"native idle join");
                for(int i=0;i<132;i++){
                    Advance(began+i/30.0);
                    Check(job==Job.Look&&sprite==first+i&&foot==home&&dir==facing,"retained view");
                    if(option!=ActivityMode.Off)continue;
                    CheckVisible("look view");
                    if(i==26||i==81)shot("view-"+view+"-"+i);
                    else lib.Get(sprite);
                    Check(lib.Loaded<=144,"bounded frame cache");
                    frames++;
                }
                Advance(began+4.41);
                Check(mode==Mode.Idle&&dir==facing&&mirrorRest==(view==8)&&foot==home&&
                    sprite==IdleKey&&new Preferences(prefs.path).direction==facing,"saved look return");
                if(option!=ActivityMode.Still)continue;
                for(int i=0;i<132;i++){
                    Stand(0,false);Work(Job.Look,0);
                    double now=i/30.0;
                    Advance(now);
                    var pt=Point.Round(foot);
                    Press(pt,now);Release(now+.01,true);
                    int prev=view==8?2:Math.Min(facing,8-facing);
                    for(int j=0;j<=8;j++){
                        Advance(now+.01+j/30.0);
                        if(mode==Mode.Reply)break;
                        int v=(sprite-Library.LookKey)/132;
                        int dist=v==8?2:Math.Min(v,8-v);
                        Check(v>=0&&v<=8&&dist<=prev&&prev-dist<=1&&foot==home,"shortest reply turn");
                        prev=dist;
                        CheckVisible("look tap");
                    }
                    Check(mode==Mode.Reply&&job==Job.None,"tap reaches response");
                    taps++;
                    if(i%22==0){
                        Advance(now+2);
                        Check(mode==Mode.Idle&&dir==0&&!mirrorRest,"manual fist returns to front");
                        dir=facing;mirrorRest=view==8;
                    }
                }
            }
        }
        // Only the look action is enabled. Check actual dispatch and both
        // corners of every edge without relying on the desktop notification state.
        modeButtons[1].PerformClick();
        lookWeight.Value=10;
        int autoStarts=0;float maxDelta=0;
        for(int view=0;view<9;view++){
            dir=view==8?6:view;mirrorRest=view==8;
            for(int corner=0;corner<4;corner++){
                foot=Corner(safe,corner);Stand(0,false);
                var initial=foot;
                lookAt=0;
                for(int n=0;n<100&&mode==Mode.Idle;n++)ScheduleIdle(autoAt+.01,12,false);
                Check(job==Job.Look&&automatic&&sprite==Library.LookStart(view),"automatic look matches idle");
                autoStarts++;
                for(int i=0;i<132;i++){
                    Advance(start+i/30.0);
                    CheckVisible("corner look "+view);
                    Check(foot==initial&&sprite==Library.LookStart(view)+i,"still mode: no slide");
                    if(i==0||i==131){
                        var drawn=DrawAnchor(lib.Metadata(sprite));
                        float err=Math.Max(Math.Abs(drawn.X-foot.X),Math.Abs(drawn.Y-foot.Y));
                        maxDelta=Math.Max(err,maxDelta);
                        Check(Point.Round(drawn)==Point.Round(foot)&&err<.001f,"planted contact "+view+" "+corner+" "+i+" "+err);
                    }
                }
                Advance(start+4.41);
                Check(foot==initial&&mode==Mode.Idle&&sprite==IdleKey&&QuietView==view,"automatic return");
            }
            foot=home;Stand(0,false);Manual(Job.Look);
            var point=Point.Round(home);
            double tap=start+2.3;
            Advance(tap);Press(point,tap);Release(tap+.01,true);
            Advance(tap+.05);
            Press(point,tap+.06);Drag(new Point(point.X+41,point.Y-27),tap+.09);
            Check(mode==Mode.Up&&job==Job.None&&lookReturn<0,"take over mid-turn");
            var site=foot;Release(tap+.10,true);Advance(tap+1);
            Check(foot==site&&mode==Mode.Idle,"no stale turn after drop");
        }
        lookWeight.Value=0;
        log("PASS "+autoStarts+" directional starts on corners; 9 mid-turn drags; max join error (px) "+maxDelta);
        foot=home;dir=0;Stand(0,false);
        log("PASS directional looks: "+frames+" decoded, "+taps+" taps, 8 facings + mirrored left, manual in 3 modes");
    }
}
