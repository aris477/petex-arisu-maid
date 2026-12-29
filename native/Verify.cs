using System;
using System.Windows.Forms;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;

sealed partial class Pet {
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    static void Check(bool condition,string test){
        if(!condition)throw new InvalidOperationException("Check failed: "+test);
    }
    void Verify(){
        string output=Path.GetFullPath(Path.Combine(Entry.Root,"..","work"));
        string report=Path.Combine(output,"checks.txt");
        File.WriteAllText(report,"Aris 2.5D "+Application.ProductVersion+Environment.NewLine);
        Action<string> log=delegate(string line){File.AppendAllText(report,line+Environment.NewLine);};
        Action<string> shot=delegate(string name){
            Render();
            canvas.surface.Save(Path.Combine(output,name+".png"),ImageFormat.Png);
        };
        log("Displays="+Screen.AllScreens.Length+" area="+area+" scale="+dpi+" assets="+lib.Count);
        var resting=foot;
        int facing=dir;
        Check((job==Job.Salute)==(lib.HasSalute&&prefs.greet),"launch follows greeting switch and pack");
        if(job==Job.Salute){
            double shown=start;
            for(int i=0;i<Library.SaluteLength;i++){
                Advance(shown+(i+4)/30.0);
                Check(sprite==Library.SaluteKey+i&&foot==resting,"greeting order and origin");
                CheckVisible("startup salute");
                if(i==43)shot("welcome");
                else lib.Get(sprite);
            }
            Advance(shown+3.3);
            Check(mode==Mode.Idle&&dir==facing&&foot==resting,"restore saved facing and position");
            log("PASS launch once: 91 frames, auto="+prefs.auto+", restored "+dir+" "+foot);
        }else log("PASS launch idle: pack="+lib.HasSalute+" greet="+prefs.greet);
        prefs.focus=false;prefs.size=Preferences.DefaultSize;MonitorAt(Point.Round(foot));CenterPet();prefs.activity=ActivityMode.Off;prefs.marks=true;
        shot("idle");
        Point hit=Point.Empty;
        for(int y=1;y<canvas.surface.Height&&hit.IsEmpty;y+=3)
            for(int x=1;x<canvas.surface.Width;x+=3)if(canvas.surface.GetPixel(x,y).A>230){
                hit=new Point(canvas.address.X+x,canvas.address.Y+y);break;
            }
        Check(WindowFromPoint(hit)==Handle,"opaque hit");
        Check(WindowFromPoint(canvas.address)!=Handle,"transparent corner");
        log("PASS layered window: opaque hit / transparent pass through");
        BuildPanel();
        panel.Location=new Point(-30000,-30000);
        panel.Show();
        foreach(Control c in panel.Controls)
            Check(panel.ClientRectangle.Contains(c.Bounds),"setting fits panel: "+c.Text);
        Check(mode==Mode.Idle&&job==Job.None,"settings do not restart greeting");
        if(!lib.HasJog){
            Check(!jogLeft.Enabled&&!jogRight.Enabled&&!jogMenu.Enabled&&!jogWeight.Enabled&&!jogSpeedBar.Enabled,"disabled jog controls");
            prefs.activity=ActivityMode.Free;prefs.jog=10;
            Check(JogWeight==0&&!TryAutoJog(0)&&!BeginJog(6,0,false)&&mode==Mode.Idle,"skip missing jog");
            Check(BeginRoute(6,false,0),"walk without jog");Advance(4);
            log("PASS missing Jog.pak: manual and random disabled; normal walk available");
            Close();return;
        }
        Check(BeginJog(6,0,false)&&mode==Mode.Jog,"left jog probe");
        Advance(28/(double)jogHz);Render();
        if(!lib.HasJog){
            Check(mode==Mode.Idle&&!jogMenu.Enabled&&lib.HasReply&&lib.Ready,"disable corrupt jog only");
            log("PASS missing Jog.png: bad run frame isolated; click and duty retained");
            Close();return;
        }
        dir=0;Stand(0,false);
        var tapAt=Point.Round(foot);
        Press(tapAt,0);Release(.04,true);
        if(!lib.HasReply){
            Check(mode==Mode.Idle&&job==Job.None&&lib.HasSalute&&lib.Ready,"reply fallback");
            Press(tapAt,1);Drag(tapAt,1.31);Check(mode==Mode.Up,"grab without reply");
            Release(1.32,true);Advance(2.3);
            log("PASS missing Reply.pak: idle without jump, drag and greeting retained");
            Close();return;
        }
        Check(mode==Mode.Reply,"reply independent of other packs");
        Advance(.74);Render();
        if(!lib.HasReply){
            Check(mode==Mode.Idle&&lib.HasSalute&&lib.Ready&&lib.HasAkimbo,"decode failure isolation");
            log("PASS missing Reply.png: corrupt frame disabled only the reply");
            Close();return;
        }
        Check(sprite==Library.ReplyKey+21&&mode==Mode.Reply,"smile frame");
        Stand(2,false);
        if(!lib.HasSalute){
            Check(!saluteItem.Enabled&&!saluteButton.Enabled&&!greetBox.Enabled,"unavailable greeting");
            Manual(Job.Salute);Check(mode==Mode.Idle,"missing manual ignored");
            if(lib.HasAkimbo){
                akimboButton.PerformClick();Advance(start+1.2);
                Check(job==Job.Akimbo&&lib.Get(sprite)!=null,"akimbo independent");
            }
            log("PASS missing Salute.pak: startup and replay skipped; remaining packs available");
            Close();return;
        }
        Check(greetBox.Checked==prefs.greet,"saved launch checkbox");
        greetBox.Checked=false;
        Check(!new Preferences(prefs.path).greet,"persist off");
        LaunchGreeting();
        Check(mode==Mode.Idle,"off skips launch");
        saluteItem.PerformClick();Check(job==Job.Salute,"right click manual greeting when off");
        var pointAt=Point.Round(foot);
        Press(pointAt,Now);Release(Now,true);Check(mode==Mode.Reply&&job==Job.None,"tap interrupts salute");
        Stand(Now,false);
        greetBox.Checked=true;
        Check(new Preferences(prefs.path).greet&&mode==Mode.Idle,"persist on without immediate greeting");
        saluteButton.PerformClick();Check(job==Job.Salute,"button manual");
        stopButton.PerformClick();Check(mode==Mode.Idle,"stop greeting");
        log("PASS saved launch switch, no replay on settings, manual menu and button, tap and stop");
        if(!VerifyRest(log,shot)){Close();return;}
        if(!lib.Ready){
            Check(!cleanButton.Enabled&&!dropButton.Enabled&&!cheerButton.Enabled&&PatrolWeight==0,"no duty pack");
            Manual(Job.Drop);Check(mode==Mode.Idle,"manual fallback");
            Check(BeginRoute(2,false,0),"base available");Advance(4);
            Check(mode==Mode.Idle,"walk fallback");
            log("PASS missing duty pack: idle, controls disabled, no random task, walk intact");
            Close();return;
        }
        if(!lib.HasAkimbo){
            Check(!akimboButton.Enabled&&!akimboItem.Enabled&&!akimboChance.Enabled,"disable missing akimbo only");
            Manual(Job.Akimbo);Check(mode==Mode.Idle,"missing manual ignored");
            prefs.akimboPercent=100;
            for(int i=0;i<100;i++)Check(PickEnding(i,0)!=Job.Akimbo,"skip missing ending");
            Check(Patrol(0,false),"patrol available");
            Advance(4);Advance(5);Check(job==Job.Clean&&lib.Get(sprite)!=null,"sweep available");
            log("PASS missing Akimbo.pak: buttons disabled, never selected, patrol and sweep retained");
            Close();return;
        }
        if(!VerifyQuiet(log,shot,output)){Close();return;}
        VerifySpeech(log,shot,output);
        VerifyHeadPat(log,shot);
        VerifyActivities(log);
        VerifyJog(log,output);
        VerifyReply(log,shot);
        VerifyDuty(log,shot);
        range.Value=25;
        Check(new Preferences(prefs.path).duration==250,"custom saved");
        foreach(int j in new[]{0,1,2}){
            presets[j].PerformClick();
            Check(new Preferences(prefs.path).duration==choices[j],"preset "+j);
        }
        range.Value=30;
        foreach(Control control in panel.Controls)if(control.Text=="恢复默认")((Button)control).PerformClick();
        Check(prefs.duration==160&&new Preferences(prefs.path).duration==160,"reset");
        string invalid=Path.Combine(output,"invalid.ini");
        File.WriteAllText(invalid,"turnMs=123");
        Check(new Preferences(invalid).duration==160,"invalid");
        turnButton.PerformClick();Check(mode==Mode.Turn,"turn button");
        stopButton.PerformClick();Check(mode==Mode.Idle&&!prefs.auto,"stop");
        using(var pic=new Bitmap(panel.ClientSize.Width,panel.ClientSize.Height)){
            using(var full=new Bitmap(panel.Width,panel.Height)){
                panel.DrawToBitmap(full,panel.ClientRectangle.Size==panel.Size?panel.ClientRectangle:new Rectangle(Point.Empty,panel.Size));
                full.Save(Path.Combine(output,"panel.png"),ImageFormat.Png);
            }
        }
        sizeBar.Value=sizeBar.Maximum;
        Check(scaleLabel.Text=="300%"&&new Preferences(prefs.path).size==498,"300% shown and persisted");
        Check(Math.Abs(z-SizeAt(area,498*dpi))<.01f,"maximum rendered scale");
        using(var maxPanel=new Bitmap(panel.Width,panel.Height)){
            panel.DrawToBitmap(maxPanel,new Rectangle(Point.Empty,panel.Size));
            maxPanel.Save(Path.Combine(output,"panel-300.png"),ImageFormat.Png);
        }
        dir=0;Stand(0,false);shot("idle-300");
        cleanButton.PerformClick();
        if(mode==Mode.Approach){
            double arrival=start;
            Advance(arrival+1);
            shot("patrol-300");
            Advance(arrival+208/60.0);
        }
        Check(mode==Mode.Work&&job==Job.Clean,"large patrol or stationary cleaning");
        for(int i=0;i<Library.CleanLength;i++){
            Advance(start+(i+4)/30.0);
            Check(sprite==Library.CleanKey+i,"large cleaning frame");
            var f=lib.Get(sprite);
            CheckVisible("large cleaning fits");
            if(i==65)shot("sweep-300");
        }
        log("PASS size 300%: slider, persisted value, all cleaning bounds, rendered scale="+z);
        Manual(Job.Akimbo);
        for(int i=0;i<Library.AkimboLength;i++){
            Advance(start+(i+4)/30.0);
            var f=lib.Get(sprite);
            Check(sprite==Library.AkimboKey+i,"large akimbo order");
            CheckVisible("large akimbo fits");
        }
        log("PASS size 300%: 109 akimbo bounds");
        for(int d=0;d<8;d++){
            dir=d;foot=Corner(safe,d%4);Stand(0,false);
            var fixedPoint=foot;
            Manual(Job.Salute);double began=start;
            for(int i=0;i<Library.SaluteLength;i++){
                Advance(began+(i+4)/30.0);
                CheckVisible("large edge greeting");
                Check(sprite==Library.SaluteKey+i&&foot==fixedPoint,"stable greeting anchor");
                if(i==43&&d==0)shot("salute-300");
            }
            Advance(began+3.3);
            Check(mode==Mode.Idle&&dir==d&&foot==fixedPoint,"return to original edge");
        }
        log("PASS size 300%: 91 greeting frames from all eight resting directions and corners");
        sizeBar.Value=Preferences.DefaultSize;CenterPet();
        panel.Close();Check(!panel.Visible&&!panel.IsDisposed,"hide settings");
        log("PASS settings: presets, 250ms, reset, invalid fallback, turn and stand");
        PointF center=foot;
        for(int d=0;d<8;d++){
            foot=center;
            Check(BeginRoute(d,false,0),"walk "+d);
            for(int j=0;j<=208;j++){
                Advance(j/60.0);
                Check(sprite==lib.paths[d,j].key,"walk frame "+d+" "+j);
                if(j==95)shot("walk"+d);
            }
            Check(mode==Mode.Idle&&dir==d,"idle "+d);
        }
        log("PASS 8 full routes and facing idle");
        for(int ms=120;ms<=300;ms+=10){
            foreach(int c in new[]{119,357}){
                int span=Library.Span(ms),l=c-span/2;
                Check(Math.Abs(Library.Time(l+span,ms)-Library.Time(l,ms)-ms)<.00001,"turn length");
            }
            for(int j=0;j<476;j++){
                Check(Library.Tick(Library.Time(j,ms)+.001,ms)==j,"tick "+j);
                if(Math.Abs(j-119)>12&&Math.Abs(j-357)>12){
                    var a=lib.loops[0,j];var b=lib.loops[(ms-120)/10,j];
                    Check(a.key==b.key&&a.x==b.x&&a.y==b.y,"straight velocity");
                }
            }
        }
        foreach(int d in new[]{2,6}){
            foot=center;prefs.duration=120;
            Check(BeginRoute(d,true,0),"turn");
            for(int j=0;j<=608;j++){
                Advance((j+.001)/60.0);
                if(j==202)Duration(300);
                if(j==206)Check(turnMs==120,"current turn frozen");
                if(j==438)Check(turnMs==300,"next turn updated");
                if(j==203||j==441)shot("turn"+d+"-"+j);
                if(j>=84&&j<560){
                    int k=(j-84+(d==2?238:0))%476;
                    var s=lib.loops[(turnMs-120)/10,Library.Tick(k*1000.0/60+.02,turnMs)];
                    Check(sprite==s.key,"timeline "+j);
                }
            }
            Check(mode==Mode.Idle&&dir==d,"turn stop");
        }
        foot=center;Duration(160);Check(BeginRoute(6,true,0),"phase 84");
        Advance((84+106.1)/60);Render();
        int heldPose=sprite;
        Advance((84+107.1)/60);
        Check(heldPose==sprite&&dirty,"same pose, different foot position");
        log("PASS repeated sprite still updates foot position");
        log("PASS 19 durations, unchanged straight frames, both directions, mid-turn change");
        foot=center;
        Check(BeginRoute(4,false,0),"walk backwards");
        Advance(1.25);
        var here=foot;var point=Point.Round(foot);
        Press(point,1.25);Drag(new Point(point.X+48,point.Y+87),1.27);
        Check(mode==Mode.Up&&foot.Y-here.Y==87,"reverse drag");
        Release(1.27,true);
        var target=foot;
        Advance(1.52);Advance(2.1);Advance(6.0);
        Check(foot==target&&mode==Mode.Idle&&dir==0,"no sliding");
        Press(point,7);Release(7.1,true);Advance(7.3);
        Check(mode==Mode.Reply&&sprite==Library.ReplyKey+6&&lift==0,"tap");
        Advance(7.6);Press(point,8);Drag(point,8.301);
        Check(mode==Mode.Up,"hold");
        bool seen=false;
        for(int i=0;i<270;i++){
            Drag(point,8.701+i/30.0);
            if(!seen&&mark!=0){shot("mark");seen=true;}
            if(i==241){Check(speaking,"bubble");shot("bubble");}
            Check(foot==target,"held drift");
        }
        Check(seen,"mark");
        Drag(point,19.4);Check(!speaking,"hide bubble");
        var cancel=Message.Create(Handle,0x1f,IntPtr.Zero,IntPtr.Zero);
        WndProc(ref cancel);Check(mode==Mode.Down&&!pressing,"cancel");
        Advance(Now+1);Check(mode==Mode.Idle&&foot==target,"cancel lands");
        for(int i=0;i<270;i++){
            Press(point,0);Drag(point,.31);Drag(point,.71+i/30.0);
            Release(10,false);
            for(int j=0;j<=23;j++){
                Advance(10+j/60.0);
                Check(lib.Has(sprite)&&foot==target,"drop phase "+i);
            }
        }
        log("PASS reverse grab / immediate release / click / long press / marks / timed speech / cancel / 270 releases");
        foot=center;Stand(0,false);
        Press(point,0);
        foreach(var offset in new[]{new Point(48,0),new Point(80,-35),new Point(155,24),new Point(-125,8),new Point(-45,-24),new Point(115,35)}){
            Drag(new Point(point.X+offset.X,point.Y+offset.Y),.5);
            Render();
            Check(foot.X==center.X+offset.X&&foot.Y==center.Y+offset.Y,"pointer delta");
            Check(Math.Abs(canvas.address.X+(canvas.surface.Width/2)-foot.X)<=.51,"rendered x position");
        }
        Release(.6,true);Advance(1.6);
        Check(foot.X==center.X+115&&foot.Y==center.Y+35,"released point");
        log("PASS six preview pointer deltas including first 48px and landing");
        VerifyEdges(log,output);
        foot=center;MonitorAt(Point.Round(foot));dir=0;Stand(0,false);Duration(160);
        Bench(log);
        log("OK");Close();
    }
    void VerifyReply(Action<string> log,Action<string> shot){
        var center=foot;
        var p=Point.Round(center);
        foreach(bool roaming in new[]{true,false})for(int d=0;d<=8;d++){
            prefs.activity=roaming?ActivityMode.Free:ActivityMode.Off;
            dir=d==8?6:d;mirrorRest=d==8;foot=center;Stand(0,false);
            int previous=dir;
            if(!roaming&&d==6)shot("left-before");
            prefs.focus=d==4;
            Press(p,0);Release(.04,true);
            for(int n=0;n<Library.ReplyLength;n++){
                Advance(.04+n/30.0);
                Check(sprite==Library.ReplyKey+n&&foot==center&&dir==previous&&lift==0&&stretch==0,"reply sequence");
                if(d==0&&!roaming){
                    Render();
                    if(n==21)shot("reply");
                    if(n==10){Press(p,.38);Release(.40,true);Check(start==.04,"no restart on repeated tap");}
                }
            }
            Advance(1.54);
            CheckFrontFinish(d,center,roaming);
            if(!roaming&&d==6)shot("reply-front");
        }
        log("PASS reply facing: auto off -> front, auto on -> previous, 8 facings + mirror, saved direction");
        prefs.focus=false;
        for(int n=0;n<Library.ReplyLength;n++){
            dir=0;foot=center;Stand(0,false);
            Press(p,0);Release(.01,true);Advance(.01+n/30.0);
            var q=new Point(p.X+37,p.Y-31);
            Press(p,2);Drag(q,2.02);
            Check(mode==Mode.Up&&foot.X==center.X+37&&foot.Y==center.Y-31,"reply drag");
            var dest=foot;Release(2.03,true);Advance(3.0);
            Check(mode==Mode.Idle&&foot==dest,"reply drag landing");
        }
        foot=center;Stand(0,false);
        log("PASS reply V5: 45 frames, no jump, repeat taps, 8 directions, focus, 45 drag interruptions");
    }
    void Bench(Action<string> log){
        var process=Process.GetCurrentProcess();
        for(int run=0;run<4;run++){
            double cpu=process.TotalProcessorTime.TotalMilliseconds;
            var timer2=new Stopwatch();var times=new List<double>();
            if(run==1||run==2)BeginRoute(2,true,0);
            if(run==3){Press(Point.Round(foot),0);Drag(Point.Round(foot),.31);}
            int n=run==0?240:run==3?282:608;
            for(int j=0;j<n;j++){
                timer2.Restart();
                Advance(run==0?j/30.0:run==3?.31+j/30.0:j/60.0);
                Render();
                times.Add(timer2.Elapsed.TotalMilliseconds);
            }
            times.Sort();process.Refresh();
            log(String.Format("{0} x{1} p50={2:F2} p95={3:F2} max={4:F2} ms cpu_ms/frame={5:F2} WS={6:F1} MiB private={7:F1} MiB cache={8}",
                new[]{"idle","turn","repeat","held"}[run],n,times[n/2],times[n*95/100],times[n-1],
                (process.TotalProcessorTime.TotalMilliseconds-cpu)/n,process.WorkingSet64/1048576.0,process.PrivateMemorySize64/1048576.0,lib.Loaded));
        }
    }
}
