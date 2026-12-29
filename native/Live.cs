using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

sealed partial class Pet {
    double began,cpuStart;
    int stage;
    List<double> presents=new List<double>();
    string liveReport;
    Process self;
    void StartTimedJog(){
        // Use the actual timer and layered window with a separate, click-through profile.
        bool one=stage>=2;
        dir=stage%2==0?2:6;
        prefs.jogSpeed=dir==2?100:Preferences.DefaultJogSpeed;
        float from=one?.50f:dir==2?.18f:.82f;
        foot=new PointF(area.Left+from*area.Width,area.Top+.76f*area.Height);
        Stand(Now,false);
        began=Now;
        Check(BeginJog(dir,began,false)&&mode==Mode.Jog&&shortJog==one,"timed route");
        Render();presents.Clear();presents.Add(Now);
    }
    void TimeJogPulse(double now){
        Advance(now);
        if(dirty){Render();presents.Add(Now);}
        if(mode!=Mode.Idle)return;
        double expected=(shortJog?88.0:128.0)/jogHz;
        double actual=now-began;
        File.AppendAllText(liveReport,String.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0},{1},{2},{3:F3},{4:F3},{5:F1},{6}\n",
            shortJog?"short":"full",prefs.jogSpeed,z,expected,actual,Math.Abs(foot.X-origin.X),presents.Count));
        Check(Math.Abs(actual-expected)<.15,"timed jog outside tolerance");
        if(++stage<4)StartTimedJog();else Close();
    }
    void StartLive(){
        if(Entry.TimeJog){
            liveReport=Path.Combine(Entry.Root,"..","work","jog-time.csv");
            File.WriteAllText(liveReport,"route,speed_percent,scale,expected_seconds,actual_seconds,distance_px,draws\n");
            prefs.activity=ActivityMode.Off;prefs.size=344;MonitorAt(Point.Round(foot));
            StartTimedJog();timer=new Pacer(Handle);return;
        }
        liveReport=Path.Combine(Entry.Root,"..","work","live.csv");
        File.WriteAllText(liveReport,"mode,seconds,draws,avg_fps,p50_ms,p95_ms,worst_ms,process_cpu_pct,ws_mib,private_mib\n");
        self=Process.GetCurrentProcess();
        prefs.activity=ActivityMode.Off;prefs.marks=true;prefs.size=Preferences.DefaultSize;Duration(120);CenterPet();
        began=Now;cpuStart=self.TotalProcessorTime.TotalSeconds;
        timer=new Pacer(Handle);
    }
    void LivePulse(double now){
        if(Entry.TimeJog){TimeJogPulse(now);return;}
        if(stage==2)Drag(new Point(pointer.X+Round(130*Math.Sin((now-began)*3)),pointer.Y+Round(48*Math.Sin((now-began)*4))),now);
        else Advance(now);
        if(dirty){Render();presents.Add(Now);}
        double t=now-began;
        if(stage==0?t<5:stage==1?mode!=Mode.Idle:t<5)return;
        if(stage==1)Check(t>=608/60.0,"uninterrupted return trip");
        self.Refresh();
        double cpu=self.TotalProcessorTime.TotalSeconds;
        var steps=presents.Skip(1).Select((a,i)=>(a-presents[i])*1000).OrderBy(a=>a).ToArray();
        File.AppendAllText(liveReport,String.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0},{1:F3},{2},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2},{8:F2},{9:F2}\n",
            new[]{"idle","turn120","drag"}[stage],t,presents.Count,presents.Count/t,steps[steps.Length/2],steps[steps.Length*95/100],
            steps.Last(),(cpu-cpuStart)*100/(t*Environment.ProcessorCount),self.WorkingSet64/1048576.0,self.PrivateMemorySize64/1048576.0));
        presents.Clear();cpuStart=cpu;began=Now;stage++;
        if(stage==1)Check(Turn(began),"live turn");
        else if(stage==2){Press(Point.Round(foot),began-.301);Drag(Point.Round(foot),began);}
        else{Release(Now,false);self.Dispose();Close();}
    }
}
