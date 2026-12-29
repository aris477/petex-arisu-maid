using System;
using System.IO;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

sealed partial class Pet {
    // No global handles or ports: only the pipes inherited from this copy of BluePet.
    void SendHost(string message){
        if(Entry.Testing||ending)return;
        try{Console.WriteLine(message);Console.Out.Flush();}catch(IOException){}
    }
    static int Bit(bool flag){return flag?1:0;}
    void SendProfile(){
        SendHost("state "+String.Join(" ",new int[]{
            (int)prefs.activity,prefs.size,prefs.duration,prefs.jogSpeed,Bit(prefs.focus),
            Bit(prefs.marks),Bit(prefs.headPat),Bit(prefs.greet),prefs.patrol,prefs.drop,
            prefs.cheer,prefs.akimboPercent,prefs.rest,prefs.look,prefs.doze,prefs.jog,(int)prefs.personality,
            Bit(lib.Ready),Bit(lib.HasLook),Bit(lib.HasDoze),Bit(lib.HasRest),
            Bit(lib.HasJog),Bit(lib.HasAkimbo),Bit(lib.HasSalute),Bit(lib.HasReply)
        }));
    }
    public void RunHosted(){
        // Confirm that at least the active pose decodes before hiding the classic pet.
        lib.Get(sprite);
        var hwnd=Handle;
        FormClosed+=delegate{Application.ExitThread();};
        var input=new Thread(delegate(){
            try{
                string row;
                while((row=Console.ReadLine())!=null){
                    string cmd=row;
                    BeginInvoke(new Action(delegate{HostCommand(cmd);}));
                    if(row=="close")return;
                }
            }catch(IOException){}catch(InvalidOperationException){return;}
            try{BeginInvoke(new Action(Close));}catch(InvalidOperationException){}
        });
        input.IsBackground=true;input.Start();
        SendProfile();SendHost("ready");
        Application.Run();
    }
    // Track the planted feet in physical pixels, not the transparent form or bubble.
    Rectangle reportedBody;
    bool? lastAvailable;
    bool chatAttached;
    bool Available {get{return Visible&&!pressing&&mode==Mode.Idle;}}
    void PublishBody(){
        if(Entry.Testing||ending)return;
        var body=new Rectangle(Round(foot.X-.34*z),Round(foot.Y-1.08*z),
                               Round(.68*z),Round(1.11*z));
        if(body!=reportedBody){
            reportedBody=body;
            SendHost("body "+body.X+" "+body.Y+" "+body.Width+" "+body.Height);
        }
        if(lastAvailable!=Available){
            lastAvailable=Available;
            SendHost(Available?"idle 1":"idle 0");
        }
    }
    void StopAction(){
        if(pressing)return;
        Interact(Now);Stand(Now,true);Say("已停下，活动模式不变");
    }
    string pendingTask;
    double taskUntil;
    void ClearTask(){
        pendingTask=null;
        if(cue==Cue.Task)Silence();
    }
    void ReceiveTask(string data){
        if(!Visible||!CanSpeak||QuietDesktop()||data.Length>512)return;
        try{
            var message=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(data));
            if(message.Length>90||String.IsNullOrWhiteSpace(message))return;
            pendingTask=message;
            taskUntil=Now+20;
            DeliverTask(Now);
        }catch(FormatException){}
    }
    void DeliverTask(double now){
        if(pendingTask==null)return;
        if(now>taskUntil||!Visible||!CanSpeak){pendingTask=null;return;}
        if(!Available||menu.Visible||StrokeInProgress(now)||cue!=Cue.None&&cue!=Cue.Task)return;
        if(QuietDesktop()){pendingTask=null;return;}
        cue=Cue.Task;cueStart=now;endsAt=now+6;
        autoAt=Math.Max(autoAt,endsAt+1);
        bubbleOpacity=0;ShowLine(pendingTask);pendingTask=null;
        SendHost("notice shown");
    }
    void HostCommand(string cmd){
        if(ending)return;
        if(cmd=="close"){Close();return;}
        if(cmd=="chat-on"||cmd=="chat-off"){
            chatAttached=cmd=="chat-on";
            if(!chatAttached)autoAt=Now+IdleDelay();
            return;
        }
        if(cmd=="clear-task"){ClearTask();return;}
        if(cmd.StartsWith("notice ")){ReceiveTask(cmd.Substring(7));return;}
        if(cmd=="hide"){
            if(pressing)Release(Now,false);
            ClearTask();Stand(Now,false);Hide();PublishBody();SendHost("hidden");return;
        }
        if(cmd=="show"){
            if(!Visible){
                reportedBody=Rectangle.Empty;
                Show();
                if(timer!=null){Stand(Now,false);Render();timer.Schedule(.001);}
            }
            PublishBody();SendHost("shown");return;
        }
        if(cmd.StartsWith("set ")){
            string[] fields=cmd.Split(' ');
            int value;
            if(fields.Length==3&&Int32.TryParse(fields[2],out value))SetNative(fields[1],value);
            SendProfile();return;
        }
        if(!Visible||pressing)return;
        switch(cmd){
            case "center":CenterPet();break;
            case "stop":StopAction();break;
            case "left":RunJog(6);break;
            case "right":RunJog(2);break;
            case "turn":RunTurn();break;
            case "tap":Interact(Now);BeginReply(Now);break;
            case "salute":Manual(Job.Salute);break;
            case "look":Manual(Job.Look);break;
            case "doze":Manual(Job.Doze);break;
            case "rest":Manual(Job.Rest);break;
            case "clean":Manual(Job.Clean);break;
            case "showtime":Manual(Job.Drop);break;
            case "cheer":Manual(Job.Cheer);break;
            case "akimbo":Manual(Job.Akimbo);break;
            case "chatline":Chat(Cue.Chat);break;
            case "greeting":Chat(Cue.Greeting);break;
            default:
                if(cmd.Length==5&&cmd[4]>='0'&&cmd[4]<='7'){
                    if(cmd.StartsWith("face"))Face(cmd[4]-'0');
                    if(cmd.StartsWith("walk"))RunWalk(cmd[4]-'0');
                }
                break;
        }
        PublishBody();SendHost("pose "+mode+" "+job);
    }
    void SetNative(string name,int n){
        if(pressing||n<0)return;
        switch(name){
            case "activity":if(n<=2)SetActivity((ActivityMode)n);return;
            case "personality":if(n<=2)SetPersonality((Temperament)n);return;
            case "focus":SetFocusMode(n==1);return;
            case "marks":Marks(n==1);return;
            case "headPat":prefs.headPat=n==1;ClearStroke();break;
            case "greet":prefs.greet=n==1;break;
            case "size":
                if(n<Preferences.MinSize||n>Preferences.MaxSize)return;
                prefs.size=n;ResizeOnMonitor();Stand(Now,false);break;
            case "turnMs":if(n<120||n>300||n%10!=0)return;Duration(n);return;
            case "jogSpeed":if(n<50||n>100||n%5!=0)return;prefs.jogSpeed=n;break;
            case "akimboPercent":
                prefs.akimboPercent=Math.Min(100,n);
                if(n==0&&afterClean==Job.Akimbo)afterClean=Job.None;
                break;
            case "drop":
                prefs.drop=Math.Min(10,n);
                if(n==0&&afterClean==Job.Drop)afterClean=Job.None;
                break;
            case "cheer":
                prefs.cheer=Math.Min(10,n);
                if(n==0&&afterClean==Job.Cheer)afterClean=Job.None;
                break;
            case "look":prefs.look=Math.Min(10,n);break;
            case "doze":prefs.doze=Math.Min(10,n);break;
            case "rest":prefs.rest=Math.Min(10,n);break;
            case "jog":prefs.jog=Math.Min(10,n);break;
            case "patrol":prefs.patrol=Math.Min(10,n);break;
            default:return;
        }
        if(!Save())SendHost("save-failed");
        SyncUI();
    }
}
