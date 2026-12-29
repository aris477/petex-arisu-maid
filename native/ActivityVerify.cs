using System;
using System.Drawing;

sealed partial class Pet {
    void VerifyActivities(Action<string> log){
        int draws=0;
        for(int seed=0;seed<32;seed++){
            var random=new Random(seed);
            var bag=new ActivityBag();
            var prev=Activity.None;
            foreach(var weights in new[]{new[]{6,2,2},new[]{10,0,0},new[]{0,10,0},
                    new[]{0,0,10},new[]{0,0,0},new[]{1,0,1},new[]{10,10,10}}){
                int count=10+weights[0]+weights[1]+weights[2];
                for(int round=0;round<20;round++){
                    var hits=new int[5];
                    for(int j=0;j<count;j++){
                        var next=bag.Draw(random,prev,weights[0],weights[1],weights[2]);
                        Check(next!=prev||(count<14&&next==Activity.Walk),"adjacent "+next+" across draws");
                        hits[(int)next]++;prev=next;draws++;
                    }
                    Check(hits[0]+hits[1]==10&&(hits[1]==3||hits[1]==4)&&hits[2]==weights[0]&&
                        hits[3]==weights[1]&&hits[4]==weights[2],"exact activity weights");
                }
            }
        }
        log("PASS "+draws+" draws: 32 seeds x 7 weight combinations x 20 rounds; no adjacent specials, exact quotas");

        var screen=area;var scaleBefore=z;var home=foot;
        int patrol=prefs.patrol,jog=prefs.jog,rest=prefs.rest;
        prefs.activity=ActivityMode.Free;
        area=new Rectangle(0,0,4000,2400);z=210;
        prefs.patrol=prefs.jog=prefs.rest=10;
        dir=0;Stand(0,false);ChooseActivity(0);
        prefs.patrol=prefs.jog=prefs.rest=0;
        for(int i=0;i<20;i++){
            foot=new PointF(2000,1200);Stand(0,false);
            int oldDirection=routeDir;
            bool walking=lastAuto==Activity.Walk;
            ChooseActivity(0);
            Check(mode==Mode.Walk||mode==Mode.Turn,"mid-round zero stops all optional actions");
            if(walking&&mode==Mode.Walk)Check(routeDir!=oldDirection&&routeDir!=(oldDirection+4)%8,"vary consecutive walks");
        }
        prefs.patrol=6;prefs.jog=2;prefs.rest=2;
        int[] totals=new int[5];
        for(int i=0;i<60;i++){
            foot=new PointF(2000,1200);dir=0;Stand(0,false);
            var prior=lastAuto;
            ChooseActivity(0);
            Check(automatic&&mode!=Mode.Idle&&lastAuto!=prior,"different automatic action");
            totals[(int)lastAuto]++;
            for(int j=0;j<3&&mode!=Mode.Idle;j++)Advance(start+12);
            Check(mode==Mode.Idle&&autoAt-start>=7&&autoAt-start<=13,"returns to normal idle delay");
        }
        Check(totals[0]+totals[1]==30&&totals[2]==18&&totals[3]==6&&totals[4]==6,"default mix over three rounds");
        log("PASS immediate 10 -> 0, varied walks, default 60 starts: walk/turn/patrol/jog/rest="+String.Join("/",totals));
        foreach(int size in new[]{344,498}){
            area=new Rectangle(0,0,2560,1528);z=SizeAt(area,1.5f*size);
            foot=new PointF(1948,1045);dir=0;Stand(0,false);
            var previous=Mode.Idle;
            var actual=new int[5];
            for(int i=0;i<100;i++){
                ChooseActivity(autoAt+.1);
                Check(automatic&&mode!=Mode.Idle,"desktop always has a route");
                Check(previous!=mode||mode==Mode.Walk,"no repeated special at "+size);
                previous=mode;
                int n=mode==Mode.Approach?2:mode==Mode.Jog?3:mode==Mode.Work?4:mode==Mode.Turn?1:0;
                actual[n]++;
                Check(n==(int)lastAuto,"track actual action");
                for(int j=0;j<3&&mode!=Mode.Idle;j++)Advance(start+12);
                Check(mode==Mode.Idle,"back to idle");
            }
            log("PASS 100 moving starts at "+size+" (1.5x DPI): walk/turn/patrol/jog/rest="+String.Join("/",actual)+"; adjacent specials=0");
        }
        area=new Rectangle(0,0,720,1280);z=SizeAt(area,498*1.5f);
        prefs.rest=0;prefs.jog=prefs.patrol=10;
        for(int i=0;i<30;i++){
            foot=new PointF(360,safe.Bottom);dir=0;Stand(0,false);ChooseActivity(0);
            Check(mode==Mode.Walk&&lastAuto==Activity.Walk||mode==Mode.Idle&&autoAt==10,"blocked routes walk or retry");
        }
        prefs.activity=ActivityMode.Off;prefs.patrol=patrol;prefs.jog=jog;prefs.rest=rest;
        area=screen;z=scaleBefore;foot=home;dir=0;Stand(0,false);
        log("PASS narrow work area: 30 blocked choices, bounded fallback; no automatic stationary sweep");
    }
}
