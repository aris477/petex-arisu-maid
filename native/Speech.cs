using System;
using System.Windows.Forms;

sealed partial class Pet {
    // Same order as the 15 scene groups compiled from the preview.
    enum Cue { Hold, Pat, Tap, Salute, Look, Doze, Wake, Rest, Jog, Clean, Show, Cheer, Akimbo, Chat, Greeting, Walk, Turn, Task, None }
    readonly Random speechRandom=new Random(Guid.NewGuid().GetHashCode());
    readonly int[] previousLine=new int[phrases.Length]; // 1-based, zero means not yet used
    Cue cue=Cue.None;
    string line;
    bool speaking {get{return line!=null;}}
    double cueStart,endsAt,nextAutoLine;
    float bubbleOpacity=1;
    void Fade(double t,double length){
        float alpha=Math.Min(Ease(t/.17),Unit((length-t)/.18));
        if(alpha!=bubbleOpacity){bubbleOpacity=alpha;dirty=true;}
    }
    // Draw without replacement. Only count a line once it appears, so an
    // interruption during the lead-in cannot consume the next performance.
    readonly int[] showOrder={0,1,2,3,4};
    int showRemaining,lastShow=-1;
    int NextShowLine(){
        if(showRemaining==0){
            showRemaining=showOrder.Length;
            for(int i=showRemaining-1;i>0;i--){
                int j=speechRandom.Next(i+1);
                int tmp=showOrder[i];showOrder[i]=showOrder[j];showOrder[j]=tmp;
            }
            if(showOrder[showRemaining-1]==lastShow){
                int other=speechRandom.Next(showRemaining-1);
                showOrder[showRemaining-1]=showOrder[other];showOrder[other]=lastShow;
            }
        }
        return showOrder[showRemaining-1];
    }
    double IdleDelay(){
        switch(prefs.personality){
            case Temperament.Quiet:return 18+rng.NextDouble()*12;
            case Temperament.Playful:return 5+rng.NextDouble()*3;
            default:return 7+rng.NextDouble()*6;
        }
    }
    void SetPersonality(Temperament next){
        if(prefs.personality==next)return;
        prefs.personality=next;
        nextAutoLine=0;
        if(mode==Mode.Idle)autoAt=Math.Max(Now+IdleDelay(),speaking?endsAt+.5:0);
        Commit("性格已保存，下一次自动活动生效");
    }
    bool holdChecked;
    bool CanSpeak {get{return prefs.marks&&!prefs.focus;}}
    static int GreetingAt(int hour){
        return hour<6||hour>=22?4:hour<11?0:hour<14?1:hour<18?2:3;
    }
    int PickLine(Cue kind){
        int group=(int)kind, count=phrases[group].Length;
        if(count==1)return 0;
        if(kind==Cue.Greeting)return GreetingAt(DateTime.Now.Hour);
        int lastLine=previousLine[group]-1;
        int pick=speechRandom.Next(lastLine<0?count:count-1);
        if(lastLine>=0&&pick>=lastLine)pick++;
        previousLine[group]=pick+1;
        return pick;
    }
    void ShowLine(string value){
        if(line!=value){line=value;dirty=true;}
    }
    void Silence(){
        cue=Cue.None;ShowLine(null);
    }
    void SpeechOff(){
        ClearTask();Silence();
        if(mode==Mode.Up)holdChecked=true;
        mark=0;dirty=true;
    }
    void Speak(Cue kind,double now){
        Silence();
        if(!CanSpeak||kind==Cue.None)return;
        // Only spontaneous speech consumes a cooldown. A tap to wake a
        // dozing pet is user input even when the doze was automatic.
        bool spontaneous=automatic&&kind!=Cue.Wake;
        if(spontaneous&&(prefs.personality==Temperament.Quiet||now<nextAutoLine))return;
        if(!Entry.Testing&&QuietDesktop())return;
        if(spontaneous)nextAutoLine=now+(prefs.personality==Temperament.Playful?0:12+speechRandom.NextDouble()*6);
        cue=kind;cueStart=now;
        if(kind==Cue.Show){
            // Four lead-in frames precede the clip. Keep the wave synced
            // to the gesture, and give the closing lines a full reading window.
            int index=NextShowLine();
            cueStart+=4.0/30+(index<2?0:index==2?1.92:4.10);
            endsAt=cueStart+4.5;
        }else{
            bubbleOpacity=0;
            ShowLine(phrases[(int)kind][PickLine(kind)]);
            endsAt=now+(kind==Cue.Hold?3:Math.Min(5,Math.Max(3,1.8+line.Length*.125)));
        }
    }
    void UpdateSpeech(double now){
        if(cue==Cue.None)return;
        if(!CanSpeak){Silence();return;}
        if(now>=endsAt){Silence();return;}
        if(now<cueStart)return;
        if(cue==Cue.Show&&!speaking){
            lastShow=showOrder[--showRemaining];
            ShowLine(phrases[(int)Cue.Show][lastShow]);
        }
        Fade(now-cueStart,endsAt-cueStart);
    }
    void WorkSpeech(Job action,double now,bool launch){
        switch(action){
            case Job.Salute:Speak(launch?Cue.Greeting:Cue.Salute,now);break;
            case Job.Look:Speak(Cue.Look,now);break;
            case Job.Doze:Speak(Cue.Doze,now);break;
            case Job.Rest:Speak(pettingRest?Cue.Pat:Cue.Rest,now);break;
            case Job.Clean:
                // One automatic patrol line; do not consume it before the finale.
                if(!automatic||afterClean==Job.None)Speak(Cue.Clean,now);
                break;
            case Job.Drop:Speak(Cue.Show,now);break;
            case Job.Akimbo:Speak(Cue.Akimbo,now);break;
            case Job.Cheer:Speak(Cue.Cheer,now);break;
        }
    }
    void Chat(Cue kind){
        if(mode!=Mode.Idle||pressing||!CanSpeak)return;
        double now=Now;
        Interact(now);Speak(kind,now);
        autoAt=Math.Max(autoAt,now+5);
    }
}
