using System;
using System.Drawing;
using System.Windows.Forms;

sealed partial class Pet {
    // Distances in sprite units relative to the planted foot, before DPI scaling.
    static readonly float[] crownX={-.025f,-.052f,-.064f,-.027f,.025f,.052f,.064f,.027f,.064f};
    static readonly float[] nodX={-.030f,.036f,.100f,.104f,.030f,-.036f,-.100f,-.104f,-.100f};
    bool pettingRest;
    double sweepStart,sweepLast;
    int sweepSign;
    float sweepEdge,sweepY;
    bool sweeping;
    void ClearStroke(){sweeping=false;sweepSign=0;}
    PointF Crown(){
        int view=QuietView;
        PointF anchor=mode==Mode.Idle?foot:DrawAnchor(lib.Metadata(sprite));
        float bend=0;
        if(job==Job.Doze){
            int i=sprite-DozeFirst;
            bend=.52f*Ease((i-22)/33.0)*(1-Ease((i-55)/15.0))
                +Ease((i-65)/47.0)*(1-Ease((i-119)/9.0));
        }
        return new PointF(anchor.X+z*(crownX[view]+nodX[view]*bend),
            anchor.Y+z*(-.85f+.049f*bend));
    }
    bool TouchingCrown(Point p){
        PointF center=Crown();
        float u=(p.X-center.X)/(.157f*z),v=(p.Y-center.Y)/(.116f*z);
        return u*u+v*v<=1;
    }
    bool CanStroke(){
        return prefs.headPat&&lib.HasRest&&!pressing&&!ending&&!menu.Visible&&
            (mode==Mode.Idle||(mode==Mode.Work&&(job==Job.Doze||job==Job.Look&&lookReturn<0)));
    }
    bool StrokeInProgress(double now){
        return sweeping&&sweepSign!=0&&now-sweepLast<.38&&now-sweepStart<1.4;
    }
    void Stroke(Point p,MouseButtons buttons,double now){
        if(buttons!=MouseButtons.None||!CanStroke()||!TouchingCrown(p)){
            ClearStroke();return;
        }
        if(!sweeping||now-sweepStart>1.4||now-sweepLast>.45||Math.Abs(p.Y-sweepY)>.09f*z){
            sweeping=true;sweepSign=0;sweepStart=sweepLast=now;
            sweepEdge=p.X;sweepY=p.Y;return;
        }
        float delta=p.X-sweepEdge;
        if(delta==0)return;
        sweepLast=now;
        float leg=Math.Max(6,.075f*z);
        if(sweepSign==0){
            if(Math.Abs(delta)>=leg){sweepSign=Math.Sign(delta);sweepEdge=p.X;}
            return;
        }
        if(delta*sweepSign>0){sweepEdge=p.X;return;}
        if(Math.Abs(delta)<leg)return;
        if(now-sweepStart<.12){sweepSign=-sweepSign;sweepEdge=p.X;return;}
        Interact(now);
        ResetPose();
        pettingRest=true;
        Work(Job.Rest,now);
        Say("摸摸头  ·  轻点可提前起身");
    }
    protected override void OnMouseLeave(EventArgs e){
        ClearStroke();
        base.OnMouseLeave(e);
    }
}
