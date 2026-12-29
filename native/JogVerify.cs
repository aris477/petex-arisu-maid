using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;

sealed partial class Pet {
    void CheckPair(int first,int second){
        var a=lib.Get(first);var b=lib.Get(second);
        Check(Math.Abs(a.x+b.x+a.w)<.00001f&&a.w==b.w&&a.y==b.y&&a.h==b.h,"mirrored bounds");
        var rect=new Rectangle(Point.Empty,a.bmp.Size);
        var left=b.bmp.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        var right=a.bmp.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try{
            var l=new int[rect.Width];var r=new int[rect.Width];
            for(int y=0;y<rect.Height;y++){
                System.Runtime.InteropServices.Marshal.Copy(left.Scan0+y*left.Stride,l,0,l.Length);
                System.Runtime.InteropServices.Marshal.Copy(right.Scan0+y*right.Stride,r,0,r.Length);
                for(int x=0;x<r.Length;x++)if(l[r.Length-1-x]!=r[x])throw new Exception("mirror mismatch "+first);
            }
        }finally{a.bmp.UnlockBits(right);b.bmp.UnlockBits(left);}
    }
    void CheckJogSpeed(Action<string> log){
        var center=foot;
        int saved=prefs.jogSpeed;
        foreach(int d in new[]{2,6})foreach(bool one in new[]{false,true}){
            float sign=d==2?1:-1;
            var launch=new PointF(area.Left+area.Width*(one?.5f:d==2?.19f:.81f),area.Top+area.Height*.78f);
            int total=one?88:128;
            for(int percent=50;percent<=100;percent+=5){
                dir=d;foot=launch;Stand(0,false);
                jogSpeedBar.Value=percent/5;
                Check(new Preferences(prefs.path).jogSpeed==percent&&jogSpeedLabel.Text==percent+"%","saved speed");
                Check(BeginJog(d,0,false)&&mode==Mode.Jog&&shortJog==one,"same route");
                var here=foot;
                double interval=100.0/(60*percent);
                for(int k=0;k<total;k++){
                    double now=(k+.05)*interval;
                    Advance(now);
                    int slot=one&&k>=24?k+40:k;
                    float offset=lib.jog[slot].x-(slot==k?0:SkippedDistance);
                    Check(sprite==JogKey(d,slot)&&Math.Abs(foot.X-here.X-sign*z*offset)<.01f,"phase and displacement");
                    Check(Math.Abs(NextFrame(now)-(k+1)*interval)<.00001,"timer phase");
                    if(k==32)jogSpeedBar.Value=percent==100?10:20;
                }
                Advance(total*interval-.001);
                Check(mode==Mode.Jog,"no early stop");
                Advance(total*interval+.001);
                Check(mode==Mode.Idle&&Math.Abs(foot.X-here.X-sign*z*(lib.jog[128].x-(one?SkippedDistance:0)))<.01f,"same destination");
            }
        }
        dir=0;foot=center;Stand(0,false);jogSpeedBar.Value=saved/5;
        log("PASS 11 speeds x 2 directions x full/short: persistence, mid-run changes deferred, pose, timer, landing");
    }
    void VerifyJog(Action<string> log,string output){
        var center=foot;
        float oldZ=z;
        z=SizeAt(area,Math.Min(344*dpi,area.Width/5f));
        var prior=prefs.jog;
        CheckJogSpeed(log);
        modeButtons[2].PerformClick();
        jogWeight.Value=0;
        Check(new Preferences(prefs.path).jog==0&&!TryAutoJog(0),"zero jog saved");
        jogLeft.PerformClick();Check(mode==Mode.Jog&&dir==6&&!automatic,"manual left at zero");
        Stand(0,false);
        jogMenu.DropDownItems[1].PerformClick();Check(mode==Mode.Jog&&dir==2&&!automatic,"right menu at zero");
        Stand(0,false);jogWeight.Value=10;
        Check(new Preferences(prefs.path).jog==10&&JogWeight==10&&TryAutoJog(0)&&automatic&&mode==Mode.Jog,"raised jog weight");
        focusBox.Checked=true;
        Check(mode==Mode.Idle&&!TryAutoJog(0),"focus cancels auto jog");
        focusBox.Checked=false;modeButtons[0].PerformClick();jogWeight.Value=prior;
        Check(!TryAutoJog(0),"auto disabled");
        log("PASS jog weight 0/10 persisted, manual at 0, automatic selection, focus and disabled");
        for(int i=0;i<89;i++)CheckPair(60200+i,60600+i);
        for(int i=0;i<120;i++)CheckPair(10800+i,Library.MirrorIdle+i);
        for(int i=0;i<209;i++)CheckPair(lib.paths[2,i].key,lib.paths[6,i].key+Library.MirrorOffset);
        log("PASS exact mirrored bitmap and anchor: 89 run, 120 idle, 209 fallback walk samples");
        foreach(int d in new[]{2,6}){
            dir=d;
            foot=new PointF(area.Left+area.Width*(d==2?.19f:.81f),area.Top+area.Height*.78f);
            Stand(0,false);
            if(!BeginJog(d,0,false)||mode!=Mode.Jog||shortJog)throw new Exception("full route");
            var here=foot;
            for(int i=0;i<=128;i++){
                Advance(i/(double)jogHz);Render();
                if(i==28||i==56)canvas.surface.Save(Path.Combine(output,"jog-"+d+"-"+i+".png"),ImageFormat.Png);
            }
            if(mode!=Mode.Idle||dir!=d||Math.Abs(Math.Abs(foot.X-here.X)-z*lib.jog[128].x)>.01)throw new Exception("landing");
            Check(sprite==(d==6?Library.MirrorIdle:10800),"correct resting side");
            Check(Math.Abs(new Preferences(prefs.path).x-foot.X)<=.51,"saved destination");
            for(int i=0;i<128;i++){
                foot=here;Stand(0,false);BeginJog(d,0,false);Advance(i/(double)jogHz);
                var tap=Point.Round(foot);
                var saved=foot;
                Press(tap,5);Drag(new Point(tap.X+(d==2?-46:46),tap.Y-12),5.02);
                if(mode!=Mode.Up||Math.Abs(Math.Abs(foot.X-saved.X)-46)>.01)throw new Exception("drag");
                var target=foot;Release(5.02,true);Advance(6);Advance(7);
                if(mode!=Mode.Idle||foot!=target)throw new Exception("sliding");
                dir=d;
            }
            foot=here;Stand(0,false);BeginJog(d,0,false);Advance(.4);
            var click=Point.Round(foot);
            Press(click,.4);Release(.44,true);Advance(.74);
            if(mode!=Mode.Reply)throw new Exception("click");
            Stand(0,false);Press(click,1);Drag(click,1.31);
            if(mode!=Mode.Up)throw new Exception("hold");
            Release(1.31,true);Advance(3);
        }
        log("PASS two 129-tick paths, 256 reverse drags with immediate release, click V5, hold");
        z=oldZ;foot=center;dir=0;Stand(0,false);
    }
}
