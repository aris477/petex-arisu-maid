using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
sealed partial class Pet {
    void VerifySpeech(Action<string> log,Action<string> shot,string output){
        var home=foot;
        var original=prefs.activity;
        int originalSize=prefs.size;
        prefs.focus=false;prefs.marks=true;prefs.activity=ActivityMode.Off;
        prefs.size=344;MonitorAt(Point.Round(home));dir=0;Stand(0,false);
        // The preceding schedule sweep runs the simulated clock for hours.
        showRemaining=0;nextAutoLine=0;
        int prior=-1,roundMask=0;
        var showLines=phrases[(int)Cue.Show];
        for(int run=0;run<15;run++){
            if(run%5==0)roundMask=0;
            if(run<5)dropButton.PerformClick();
            else{
                Stand(200*run,false);automatic=true;
                Work(Job.Drop,200*run);
            }
            Check(job==Job.Drop&&cue==Cue.Show,"manual or automatic performance");
            double at=start;
            int seen=-1,frames=0,blocks=0;
            bool visible=false;
            for(int step=0;step<=270;step++){
                Advance(at+step/30.0);
                if(speaking){
                    if(!visible)blocks++;
                    int id=Array.IndexOf(showLines,line);
                    Check(id>=0&&(seen==-1||seen==id),"no mid-performance replacement");
                    if(frames==0){
                        double offset=(step-4)/30.0;
                        Check(Math.Abs(offset-(id<2?0:id==2?1.92:4.10))<.034,"cue matches pose");
                    }
                    seen=id;
                    if(run<5&&step==(id<2?29:id==2?71:201))shot("show-"+id);
                    frames++;
                }
                visible=speaking;
            }
            Check(mode==Mode.Idle&&!speaking&&blocks==1&&frames>=134&&frames<=136,"one 4.5 s bubble");
            Check(seen!=prior,"no repeat at round boundary");
            prior=seen;roundMask|=1<<seen;
            if(run%5==4)Check(roundMask==31,"all five before reuse");
        }
        log("PASS 15 shows: 5 manual, 10 automatic, one 4.5s line each; 3 complete shuffled rounds, no repeats across boundaries");
        dropButton.PerformClick();
        double begin=start;
        Advance(begin+4.4);Check(speaking,"show active before drag");
        var mouse=Point.Round(foot);
        Press(mouse,begin+4.4);Drag(mouse,begin+4.71);
        Check(mode==Mode.Up&&!speaking,"interrupt show");
        Drag(mouse,begin+11);Check(!speaking,"no late cue");
        Drag(mouse,begin+13.2);
        Check(line.Replace("\n","")=="唔啊，爱丽丝还没有习惯这身新皮肤......","exact hold");
        shot("held-207");
        Release(begin+15.6,true);Check(!speaking,"release clears");
        Stand(30,false);
        SweepTest(Point.Round(Crown()),Round(.075*z),30,MouseButtons.None);
        Advance(32);
        Check(cue==Cue.Pat&&pettingRest,"pat-specific speech");
        shot("pat-207");
        Stand(33,false);Work(Job.Rest,33);
        Check(cue==Cue.Rest,"ordinary rest");
        WakeFromRest(34);Check(!speaking,"early rise");
        Stand(40,false);Work(Job.Doze,40);
        Check(cue==Cue.Doze,"dozing");
        WakeFromDoze(43);Check(cue==Cue.Wake,"tap wake");
        Advance(45);Check(speaking&&mode==Mode.Idle,"read wake past short clip");
        Advance(48);Check(!speaking,"wake expires");
        Stand(50,false);Work(Job.Look,50);Check(cue==Cue.Look,"look");
        BeginReply(51);Check(cue==Cue.Tap,"tap replaces look");
        string first=line;
        BeginReply(51.3);Check(line==first,"no repeated tap");
        Advance(52.6);Check(speaking&&mode==Mode.Idle,"tap readable");
        BeginReply(52.7);Check(first!=line,"tap no duplicate");
        SetFocusMode(true);Check(!speaking,"focus clears");
        Stand(53,false);Work(Job.Drop,53);Advance(55);
        Check(!speaking,"focus suppresses");
        SetFocusMode(false);Advance(59);Check(!speaking,"no replay");
        Stand(60,false);Work(Job.Drop,60);
        Marks(false);Advance(62);Check(!speaking&&!new Preferences(prefs.path).marks,"disable and save");
        Marks(true);Advance(66);Check(!speaking,"no stale show after enabling");
        Stand(70,false);Work(Job.Salute,70,true);
        Check(cue==Cue.Greeting&&line==phrases[14][GreetingAt(DateTime.Now.Hour)],"local greeting");
        Stand(75,false);Chat(Cue.Chat);Check(cue==Cue.Chat,"idle chat");
        Check(nextAutoLine==0,"manual response doesn't delay first automatic line");
        Stand(80,false);automatic=true;Work(Job.Look,80);
        Check(cue==Cue.Look&&nextAutoLine>=92&&nextAutoLine<=98,"calm first cue and cooldown");
        double until=nextAutoLine;
        Stand(85,false);automatic=true;Work(Job.Rest,85);Check(!speaking,"automatic cooldown");
        Stand(86,false);BeginReply(86);
        Check(cue==Cue.Tap&&nextAutoLine==until,"manual neither gated nor delaying automatic speech");
        Stand(99,false);automatic=true;Work(Job.Look,99);Check(cue==Cue.Look,"automatic resumes");
        foreach(var trait in new[]{Temperament.Quiet,Temperament.Playful,Temperament.Calm}){
            SetPersonality(trait);
            Check(new Preferences(prefs.path).personality==trait,"saved personality");
            for(int i=0;i<100;i++){
                Stand(100,false);double delay=autoAt-start;
                Check(trait==Temperament.Calm?delay>=7&&delay<=13:trait==Temperament.Quiet?delay>=18&&delay<=30:delay>=5&&delay<=8,"idle cadence");
            }
            Stand(102,false);automatic=true;Work(Job.Rest,102);
            Check(speaking==(trait!=Temperament.Quiet),"activity speech gate");
            Stand(108,false);automatic=true;Work(Job.Look,108);
            Check(speaking==(trait==Temperament.Playful),"successive autonomous speech");
            Stand(111,false);Work(Job.Salute,111);
            Check(cue==Cue.Salute&&speaking,"manual salute in all personalities");
            Stand(114,false);prefs.focus=true;Work(Job.Rest,114);
            Check(!speaking,"focus overrides personality");prefs.focus=false;
            Stand(118,false);prefs.marks=false;BeginReply(118);
            Check(!speaking,"disabled speech overrides personality");prefs.marks=true;
            Stand(120,false);ScheduleIdle(200,12,false);
            Check(mode==Mode.Idle,"activity off overrides personality");
        }
        prefs.size=166;MonitorAt(Point.Round(home));CenterPet();
        Stand(210,false);Check(BeginRoute(6,false,210)&&cue==Cue.Walk,"walk speech");
        Advance(211);shot("walk-bubble");
        CenterPet();Stand(220,false);Check(Turn(220)&&cue==Cue.Turn,"turn speech");
        Advance(222);shot("turn-bubble");
        Stand(230,false);automatic=true;afterClean=Job.Cheer;Work(Job.Clean,230);
        Check(!speaking,"automatic patrol leaves room for finale");
        prefs.activity=ActivityMode.Free;
        Advance(234);Check(cue==Cue.Cheer&&speaking,"patrol ending is audible");
        prefs.activity=ActivityMode.Off;
        log("PASS personality: all three saved, 300 idle intervals, manual and spontaneous speech, focus, marks, activity off, walk, turn and patrol finale");
        Stand(240,false);
        int count=0;bubbleOpacity=1;
        foreach(var group in phrases)foreach(var phrase in group){
            ShowLine(phrase);
            var r=BubbleBounds(foot);
            Check(area.Contains(r)&&!r.IsEmpty,"visible on primary");
            Render();
            Check(bubbleArt.GetPixel(0,0).A==0,"clear corners");
            bubbleArt.Save(Path.Combine(output,"dialog-"+count+".png"),ImageFormat.Png);
            count++;
        }
        Check(count==81,"all lines");
        log("PASS C2: 17 scenes / 81 lines rendered, pat vs rest, wake, tap, no repeat, hold, startup time, chat, single show line, drag, focus, persisted disable, cooldown");
        prefs.size=originalSize;prefs.activity=original;MonitorAt(Point.Round(home));foot=home;dir=0;Stand(Now,false);
    }
}
