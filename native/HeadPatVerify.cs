using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;

sealed partial class Pet {
    void SweepTest(Point p,int span,double t,MouseButtons buttons){
        Stroke(new Point(p.X-span,p.Y),buttons,t);
        Stroke(new Point(p.X+span,p.Y),buttons,t+.16);
        Stroke(new Point(p.X-span,p.Y),buttons,t+.33);
    }
    void VerifyHeadPat(Action<string> log,Action<string> shot){
        var home=foot;
        int weight=prefs.rest;
        restWeight.Value=0;
        Check(headPatBox.Enabled&&headPatBox.Checked&&prefs.headPat,"head pat default");
        headPatBox.Checked=false;
        var center=Point.Round(Crown());
        int dx=Round(.075*z);
        SweepTest(center,dx,1,MouseButtons.None);
        Check(!new Preferences(prefs.path).headPat&&mode==Mode.Idle,"head pat off persisted");
        headPatBox.Checked=true;
        Check(new Preferences(prefs.path).headPat,"head pat on persisted");
        SweepTest(center,dx,2,MouseButtons.Left);
        SweepTest(center,dx,3,MouseButtons.Right);
        SweepTest(center,2,4,MouseButtons.None);
        SweepTest(new Point(center.X,center.Y+Round(.4*z)),dx,5,MouseButtons.None);
        Stroke(new Point(center.X-dx,center.Y),MouseButtons.None,6);
        Stroke(new Point(center.X+dx,center.Y),MouseButtons.None,6.2);
        Check(mode==Mode.Idle,"ignore transit, tremor, buttons and body");
        OnMouseLeave(EventArgs.Empty);
        Stroke(new Point(center.X-dx,center.Y),MouseButtons.None,6.3);
        Stroke(new Point(center.X+dx,center.Y),MouseButtons.None,6.5);
        Stroke(new Point(center.X-dx,center.Y),MouseButtons.None,7.5);
        Check(mode==Mode.Idle,"leave and timeout break gesture");
        // Drive WinForms' client-to-screen path without moving the user's mouse.
        Stand(Now,false);Render();
        var c=PointToClient(Point.Round(Crown()));
        foreach(int x in new[]{c.X-dx,c.X+dx,c.X-dx}){
            Message move=Message.Create(Handle,0x200,IntPtr.Zero,(IntPtr)((c.Y<<16)|(x&65535)));
            WndProc(ref move);
            Thread.Sleep(78);
        }
        Check(pettingRest&&job==Job.Rest,"window hover delivery");
        Stand(Now,false);
        int count=0;
        foreach(var opt in new[]{ActivityMode.Off,ActivityMode.Still,ActivityMode.Free}){
            SetActivity(opt);
            for(int view=0;view<9;view++)foreach(Job during in new[]{Job.None,Job.Look,Job.Doze}){
                dir=view==8?6:view;mirrorRest=view==8;foot=home;Stand(10,false);
                if(during!=Job.None)Work(during,10);
                double t=10+(during==Job.Look?2.7:during==Job.Doze?3.76:1.1);
                Advance(t);Render();
                var p=Point.Round(Crown());
                int span=view%2==0?dx:-dx;
                for(int x=-dx;x<=dx;x++){
                    int u=p.X+x-canvas.address.X,v=p.Y-canvas.address.Y;
                    Check(canvas.surface.GetPixel(u,v).A>100,"visible crown "+view+" "+during);
                }
                SweepTest(p,span,t,MouseButtons.None);
                Check(job==Job.Rest&&pettingRest&&!automatic&&lastInteraction==t+.33,"pat while "+during);
                double begin=start;
                SweepTest(p,span,begin+.2,MouseButtons.None);
                Check(start==begin,"no repeat while seated");
                Advance(begin+3);
                if(view==4&&during==Job.Doze&&opt==ActivityMode.Free)shot("petting");
                if(during==Job.Look){
                    Press(p,begin+3);Release(begin+3.03,true);
                    Check(!double.IsInfinity(wakeFrame),"sit tap shortens rest");
                }
                Advance(begin+6.6);
                var saved=new Preferences(prefs.path);
                Check(mode==Mode.Idle&&!pettingRest&&foot==home&&dir==0&&sprite==10000&&
                    saved.direction==0&&saved.activity==opt&&saved.rest==0,"pat returns to front");
                count++;
            }
        }
        dir=4;Stand(0,false);Manual(Job.Rest);Advance(start+7);
        Check(dir==4&&!pettingRest,"ordinary free rest keeps saved direction");
        dir=0;Stand(0,false);
        SweepTest(center,dx,1,MouseButtons.None);
        Advance(4);Press(center,4);Drag(new Point(center.X+32,center.Y+22),4.02);
        Check(mode==Mode.Up&&!pettingRest,"grab cancels pat");
        var target=foot;Release(4.05,true);Advance(5);
        Check(foot==target&&mode==Mode.Idle,"no stale rest after landing");
        modeButtons[0].PerformClick();restWeight.Value=weight;
        foot=home;dir=0;Stand(0,false);
        log("PASS head pat: "+count+" triggers across 3 modes, 9 views, idle/look/doze; visible strokes, early rise, save, negative cases, grab");
    }
}
