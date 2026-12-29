using System;
using System.Drawing;
using System.IO;

sealed partial class Library {
    public const int JogRight=60200,JogLeft=60600,JogFrames=89,JogLast=128;
    public const int MirrorOffset=1600,MirrorIdle=12400+MirrorOffset;
    public readonly Step[] jog=new Step[JogLast+1];
    public RectangleF mirrorIdleBox,jogRightBox,jogLeftBox;
    BinaryReader jogFile;
    public bool HasJog{get{return jogFile!=null;}}
    void OpenJog(string path){
        try{
            jogFile=new BinaryReader(File.OpenRead(path));
            if(jogFile.ReadInt32()!=0x3230474a||jogFile.ReadInt32()!=JogFrames)
                throw new InvalidDataException();
            for(int i=0;i<JogFrames;i++){
                if(jogFile.ReadInt32()!=JogRight+i)throw new InvalidDataException();
                var f=new Frame(jogFile);
                if(!(f.x>-.84f&&f.y>-1.39f&&f.w>0&&f.h>0&&f.x+f.w<.84f&&f.y+f.h<.18f))
                    throw new InvalidDataException();
                duties.Add(JogRight+i,f);
                duties.Add(JogLeft+i,new Frame(f));
            }
            for(int i=0;i<=JogLast;i++){
                jog[i].key=jogFile.ReadInt32();
                jog[i].x=jogFile.ReadSingle();
                int expected=i<64?i:i-40;
                float prev=i==0?0:jog[i-1].x;
                if(jog[i].key!=expected||!(jog[i].x>=prev&&jog[i].x<=prev+.03f))
                    throw new InvalidDataException();
            }
            if(jog[0].x!=0||Math.Abs(jog[JogLast].x-2.684f)>.001f||
               jogFile.BaseStream.Position!=jogFile.BaseStream.Length)throw new InvalidDataException();
            // Dedicated aliases leave ordinary eight-way walking and turns untouched.
            for(int i=0;i<120;i++)index.Add(MirrorIdle+i,new Frame(index[10800+i]));
            for(int i=0;i<209;i++){
                var a=paths[2,i];var b=paths[6,i];
                if(a.key+MirrorOffset!=b.key||a.x!=-b.x||a.y!=b.y)throw new InvalidDataException();
                int key=b.key+MirrorOffset;
                if(!index.ContainsKey(key))index.Add(key,new Frame(index[a.key]));
            }
            mirrorIdleBox=UnionFrames(MirrorIdle,120);
            jogRightBox=UnionFrames(JogRight,JogFrames);jogLeftBox=UnionFrames(JogLeft,JogFrames);
        }catch(IOException){DisableJog();}
         catch(InvalidDataException){DisableJog();}
         catch(UnauthorizedAccessException){DisableJog();}
    }
    public void DisableJog(){
        if(jogFile==null)return;
        CloseAction(ref jogFile,JogRight,JogFrames);
        for(int i=0;i<JogFrames;i++)duties.Remove(JogLeft+i);
        for(int i=0;i<120;i++)index.Remove(MirrorIdle+i);
        for(int i=0;i<209;i++)index.Remove(paths[6,i].key+MirrorOffset);
    }
}

sealed partial class Pet {
    bool shortJog,mirrorRest;
    // Latch a single clock for both pose and displacement. A slider change
    // must not re-interpret elapsed time half way through a run.
    int jogHz;
    static int JogRate(int percent){return 60*percent/100;}
    int IdleKey{get{return mirrorRest&&dir==6?Library.MirrorIdle:10000+dir*400;}}
    int JogKey(int d,int i){return (d==2?Library.JogRight:Library.JogLeft)+lib.jog[i].key;}
    float SkippedDistance{get{return lib.jog[64].x-lib.jog[24].x;}}
    // Allow clearance at the launch edge, but never back up to make a run fit.
    bool PlanJog(int d,bool one,out PointF from){
        int sign=d==2?1:-1;
        var landing=RangeFor(d==2?lib.idleBox[2]:lib.mirrorIdleBox);
        from=Constrain(foot,landing);
        float skip=one?SkippedDistance:0;
        float low=landing.Left,high=landing.Right;
        for(int i=0;i<=Library.JogLast;i++){
            if(one&&i==24)i=64;
            var limits=i==Library.JogLast?landing:RangeFor(lib.Metadata(JogKey(d,i)).Bounds);
            float dx=sign*z*(lib.jog[i].x-(i>=64?skip:0));
            low=Math.Max(low,limits.Left-dx);high=Math.Min(high,limits.Right-dx);
        }
        if(low>high||(d==2?from.X>high+.01f:from.X<low-.01f))return false;
        from.X=Limit(from.X,low,high);
        return true;
    }
    bool BeginJog(int d,double now,bool byItself){
        if(pressing||!lib.HasJog)return false;
        PointF from;
        bool one=!PlanJog(d,false,out from);
        if(one&&!PlanJog(d,true,out from)){
            // Auto selection tries the other side before falling back to a varied walk.
            if(byItself||!BeginRoute(d,false,now))return false;
            if(d==6){
                mirrorRest=true;
                sprite+=Library.MirrorOffset;
            }
            automatic=byItself;
            Say("这边有点窄，改成走一段");
            return true;
        }
        ResetPose();shortJog=one;mode=Mode.Jog;start=now;origin=foot=from;
        jogHz=JogRate(prefs.jogSpeed);
        dir=d;mirrorRest=d==6;automatic=byItself;
        JogTick(now,0);Speak(Cue.Jog,now);
        Say(d==6?"向左小跑中":"向右小跑中");
        return true;
    }
    void JogTick(double now,double t){
        int i=Math.Min(shortJog?88:Library.JogLast,(int)(t*jogHz+1e-6));
        float skip=0;
        if(shortJog&&i>=24){i+=40;skip=SkippedDistance;}
        sprite=JogKey(dir,i);
        foot=new PointF(origin.X+(dir==2?1:-1)*z*(lib.jog[i].x-skip),origin.Y);
        dirty=true;
        if(i==Library.JogLast){Stand(now,true,true);Say("小跑结束，休息一下");}
    }
    void RunJog(int d){
        Interact(Now);
        if(pressing)return;
        if(!lib.HasJog){Say("小跑素材不可用，仍可正常散步");return;}
        if(!BeginJog(d,Now,false))SpaceHint();
    }
    bool TryAutoJog(double now){
        if(!prefs.free||prefs.focus||JogWeight==0)return false;
        int d=foot.X<area.Left+area.Width*.5f?2:6;
        return BeginJog(d,now,true)||BeginJog(8-d,now,true);
    }
}
