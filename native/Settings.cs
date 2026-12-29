using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Globalization;

sealed partial class Pet {
    NotifyIcon tray;
    ContextMenuStrip menu;
    ToolStripMenuItem roam,marks;
    Form panel;
    Label status,value,scaleLabel;
    TrackBar range,sizeBar;
    TrackBar jogSpeedBar;
    Label jogSpeedLabel;
    CheckBox markBox;
    static readonly string[] modeNames={"关闭","仅原地","自由活动"};
    readonly ToolStripMenuItem[] modeItems=new ToolStripMenuItem[3];
    readonly Button[] modeButtons=new Button[3];
    Label activityHint;
    Button[] presets;
    Button turnButton,stopButton;
    static readonly int[] choices={120,160,200};
    static readonly Color navy=Color.FromArgb(32,55,90),blue=Color.FromArgb(36,106,190),
                          muted=Color.FromArgb(80,103,135),mist=Color.FromArgb(231,242,255);
    bool updating;
    void InitMenu(){
        menu=new ContextMenuStrip{Font=new Font("Microsoft YaHei UI",10)};
        menu.Items.Add("双模式设置…",null,delegate {SendHost("settings");});
        menu.Opening+=delegate {ClearStroke();};
        InitDutyMenu();
        jogMenu=new ToolStripMenuItem("持杆小跑");
        jogMenu.DropDownItems.Add("向左跑",null,delegate{RunJog(6);});
        jogMenu.DropDownItems.Add("向右跑",null,delegate{RunJog(2);});
        menu.Items.Add(jogMenu);
        menu.Items.Add("试试来回掉头",null,delegate {RunTurn();});
        var run=new ToolStripMenuItem("走一段");
        var pose=new ToolStripMenuItem("原地转向");
        for(int i=0;i<8;i++){
            int d=i;
            run.DropDownItems.Add(Entry.Names[i],null,delegate {RunWalk(d);});
            pose.DropDownItems.Add(Entry.Names[i],null,delegate {Face(d);});
        }
        menu.Items.Add(run);menu.Items.Add(pose);
        menu.Items.Add("停止当前动作",null,delegate {StopAction();});
        menu.Items.Add("回到屏幕中央",null,delegate {CenterPet();});
        menu.Items.Add(new ToolStripSeparator());
        roam=new ToolStripMenuItem("活动模式");
        for(int i=0;i<modeNames.Length;i++){
            int index=i;
            modeItems[i]=new ToolStripMenuItem(modeNames[i],null,delegate{SetActivity((ActivityMode)index);});
            roam.DropDownItems.Add(modeItems[i]);
        }
        marks=new ToolStripMenuItem("动作气泡与拎起表情",null,delegate {Marks(!prefs.marks);});
        menu.Items.Add(roam);
        var chat=new ToolStripMenuItem("和爱丽丝说话");
        chat.DropDownItems.Add("闲聊一句",null,delegate{Chat(Cue.Chat);});
        chat.DropDownItems.Add("时间问候",null,delegate{Chat(Cue.Greeting);});
        menu.Opening+=delegate{chat.Enabled=CanSpeak&&!pressing&&mode==Mode.Idle;};
        menu.Items.Add(chat);menu.Items.Add(marks);menu.Items.Add(focusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出 BluePet",null,delegate {SendHost("quit");});
        tray=new NotifyIcon{Icon=Icon,ContextMenuStrip=menu,Text="BluePet · 立体 2.5D"};
        tray.MouseClick+=delegate(object o,MouseEventArgs e){if(e.Button==MouseButtons.Left)OpenSettings();};
        SyncUI();
    }
    void Say(string text){
        if(status!=null)status.Text=text;
        if(!Entry.Testing&&IsHandleCreated)SendHost("status "+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text)));
    }
    void Commit(string text){
        SyncUI();if(Save())Say(text);else SendHost("save-failed");
        SendProfile();
    }
    void SetActivity(ActivityMode next){
        if(pressing||prefs.activity==next)return;
        if(automatic)Stand(Now,false);
        prefs.activity=next;
        if(!prefs.free)afterClean=Job.None;
        autoAt=Now+IdleDelay();
        Commit("活动模式  ·  "+modeNames[(int)next]+(prefs.focus?"（专注中，自动活动已暂停）":""));
    }
    void Marks(bool on){
        prefs.marks=on;if(!on)SpeechOff();else nextAutoLine=0;
        Commit(on?"动作气泡已开启":"动作气泡已关闭");
    }
    void Pause(){
        if(pressing)return;
        prefs.activity=ActivityMode.Off;Stand(Now,false);Commit("已站定，自动活动已关闭");
    }
    void Face(int d){
        if(pressing)return;
        Interact(Now);mirrorRest=false;dir=d;Stand(Now,true);
    }
    void CenterPet(){
        if(pressing)return;
        Interact(Now);
        foot=Constrain(new PointF(area.Left+area.Width*.55f,area.Top+area.Height*.62f),safe);
        dir=0;Stand(Now,false);Commit("已回到屏幕中部");
    }
    void SpaceHint(){
        const string hint="这边空间不够，先把爱丽丝拖远一点吧";
        Say(hint);
        if(!Entry.Testing&&(panel==null||!panel.Visible))
            tray.ShowBalloonTip(2000,"BluePet · 立体 2.5D",hint,ToolTipIcon.Info);
    }
    void RunWalk(int d){
        Interact(Now);
        if(!BeginRoute(d,false,Now))SpaceHint();
        else Say(Entry.Names[d]+"  ·  行走中可以直接拎起");
    }
    void RunTurn(){
        Interact(Now);
        if(!Turn(Now))SpaceHint();else Say("来回走一趟，左右各掉头一次");
    }
    void Duration(int ms){
        prefs.duration=ms;Commit("已保存，下次掉头生效");
    }
    static string Seconds(int ms){return (ms*.001).ToString("0.00",CultureInfo.InvariantCulture);}
    void SyncUI(){
        updating=true;
        SyncDutyUI();
        marks.Checked=prefs.marks;
        roam.Text="活动模式  ·  "+modeNames[(int)prefs.activity];
        for(int i=0;i<modeNames.Length;i++){
            bool selected=(int)prefs.activity==i;
            modeItems[i].Checked=selected;
            if(panel==null)continue;
            modeButtons[i].BackColor=selected?blue:mist;
            modeButtons[i].ForeColor=selected?Color.White:blue;
        }
        if(panel!=null){
            jogSpeedBar.Enabled=lib.HasJog;
            jogSpeedBar.Value=prefs.jogSpeed/5;
            jogSpeedLabel.Text=prefs.jogSpeed+"%";
            markBox.Checked=prefs.marks;
            activityHint.Text=prefs.focus?"专注中  ·  暂停自动活动和气泡，仍可手动播放":
                !prefs.auto?"只保留普通待机，可随时手动播放动作":
                prefs.free?"散步、巡逻和小跑之间，偶尔停下来歇一歇":"留在原地，偶尔张望、犯困或坐下休息";
            range.Value=prefs.duration/10;sizeBar.Value=prefs.size;
            value.Text=Seconds(prefs.duration)+" 秒";scaleLabel.Text=Round(100.0*prefs.size/Preferences.DefaultSize)+"%";
            for(int i=0;i<3;i++){
                bool active=choices[i]==prefs.duration;
                presets[i].BackColor=active?blue:mist;presets[i].ForeColor=active?Color.White:blue;
            }
        }
        updating=false;
    }
    float scale;
    int U(int n){return Round(n*scale);}
    T Put<T>(T c,int x,int y,int w,int h,string text,float px,bool bold) where T:Control{
        c.Text=text;c.Font=new Font("Microsoft YaHei UI",px*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        c.AutoSize=false;c.SetBounds(U(x),U(y),U(w),U(h));c.ForeColor=navy;
        panel.Controls.Add(c);return c;
    }
    Label LabelAt(int x,int y,int w,int h,string text,int px,bool bold){
        return Put(new Label{TextAlign=ContentAlignment.MiddleLeft},x,y,w,h,text,px,bold);
    }
    Button Btn(int x,int y,int w,int h,string text,Action act){
        var b=Put(new Button{FlatStyle=FlatStyle.Flat,BackColor=mist,Cursor=Cursors.Hand},x,y,w,h,text,13,false);
        b.FlatAppearance.BorderSize=0;b.ForeColor=blue;b.Click+=delegate {act();};return b;
    }
    TrackBar Slider(int x,int y,int w,int low,int high){
        return Put(new TrackBar{Minimum=low,Maximum=high,TickStyle=TickStyle.None,LargeChange=1},x,y,w,31,"",12,false);
    }
    void BuildPanel(){
        scale=Math.Min(dpi,Math.Min((area.Height-60)/963f,(area.Width-18)/372f));
        panel=new Form{Text="BluePet · 立体 2.5D",Icon=Icon,BackColor=Color.White,
            FormBorderStyle=FormBorderStyle.FixedSingle,MaximizeBox=false,StartPosition=FormStartPosition.Manual,
            AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(U(372),U(963))};
        panel.SuspendLayout();
        panel.FormClosing+=delegate(object o,FormClosingEventArgs e){
            if(!ending&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;panel.Hide();}
        };
        LabelAt(22,13,190,35,"动作与气泡",21,true);
        LabelAt(224,17,143,26,"2.5D   /   0.2.22",12,true).ForeColor=blue;
        LabelAt(23,52,335,24,"轻点开心回应  ·  左右摸头休息  ·  长按或拖动拎起",13,false).ForeColor=muted;
        DutyPanel();
        LabelAt(22,456,140,26,"掉头时长",15,true);
        value=LabelAt(245,454,105,30,"",18,true);
        value.ForeColor=blue;value.TextAlign=ContentAlignment.MiddleRight;
        range=Slider(15,488,342,12,30);
        range.ValueChanged+=delegate {if(!updating)Duration(range.Value*10);};
        presets=new Button[3];
        for(int j=0;j<3;j++){
            int ms=choices[j];
            presets[j]=Btn(23+j*83,522,76,32,Seconds(ms)+" 秒",delegate {Duration(ms);});
        }
        Btn(272,522,78,32,"恢复默认",delegate {Duration(160);});
        LabelAt(22,570,100,29,"角色大小",14,true);
        sizeBar=Slider(101,572,191,Preferences.MinSize,Preferences.MaxSize);
        scaleLabel=LabelAt(288,569,62,28,"",14,true);
        scaleLabel.TextAlign=ContentAlignment.MiddleRight;
        sizeBar.ValueChanged+=delegate {
            if(updating||pressing)return;
            prefs.size=sizeBar.Value;
            ResizeOnMonitor();Stand(Now,false);
            Commit(z<prefs.size*dpi?"已保存所选大小，当前屏幕已自动缩小以完整显示":"大小已保存");
        };
        markBox.CheckedChanged+=delegate {if(!updating)Marks(markBox.Checked);};
        LabelAt(22,615,160,29,"移动",15,true);
        int[] order={5,4,3,6,-1,2,7,0,1};
        for(int j=0;j<9;j++){
            int d=order[j];
            var b=Btn(23+j%3*70,652+j/3*40,64,34,d<0?"站定":Entry.Names[d],delegate {
                if(d<0)Pause();else RunWalk(d);
            });
            if(d<0){b.BackColor=Color.FromArgb(233,247,245);b.ForeColor=Color.Teal;stopButton=b;}
        }
        turnButton=Btn(241,652,109,54,"来回掉头",RunTurn);
        turnButton.BackColor=blue;turnButton.ForeColor=Color.White;
        Btn(241,712,109,54,"回到中间",CenterPet);
        jogLeft=Btn(23,774,99,32,"向左跑",delegate{RunJog(6);});
        jogRight=Btn(129,774,99,32,"向右跑",delegate{RunJog(2);});
        LabelAt(241,777,62,26,"小跑权重",13,false).ForeColor=muted;
        jogWeight=Put(new NumericUpDown{Minimum=0,Maximum=10,Value=prefs.jog,
            TextAlign=HorizontalAlignment.Center,BorderStyle=BorderStyle.FixedSingle},
            302,777,48,26,prefs.jog.ToString(),13,false);
        jogWeight.ValueChanged+=delegate{
            if(updating)return;
            prefs.jog=(int)jogWeight.Value;
            Commit(prefs.jog==0?"小跑仅手动播放":"已保存小跑权重，自由活动时生效");
        };
        LabelAt(23,816,76,26,"小跑速度",13,false);
        jogSpeedBar=Slider(101,816,191,10,20);
        jogSpeedBar.LargeChange=1;
        jogSpeedLabel=LabelAt(288,814,62,28,"",14,true);
        jogSpeedLabel.TextAlign=ContentAlignment.MiddleRight;
        jogSpeedBar.ValueChanged+=delegate {
            if(updating)return;
            prefs.jogSpeed=jogSpeedBar.Value*5;
            int rate=JogRate(prefs.jogSpeed);
            Commit(String.Format("下次小跑  ·  全程约 {0:F1} 秒，短程约 {1:F1} 秒",Library.JogLast/(double)rate,88.0/rate));
        };
        status=LabelAt(23,855,330,31,"权重设为 0 时仍可手动播放",13,false);
        status.ForeColor=muted;
        Btn(23,903,153,37,"退出 BluePet",delegate {Close();}).BackColor=Color.FromArgb(242,245,250);
        Btn(184,903,166,37,"收起设置",delegate {panel.Hide();});
        panel.ResumeLayout(false);SyncUI();
    }
    void OpenSettings(){
        if(ending)return;
        if(panel==null)BuildPanel();
        if(!panel.Visible){
            bool left=foot.X>area.Left+area.Width/2;
            panel.Location=new Point(left?area.Left+U(30):area.Right-panel.Width-U(30),area.Top+(area.Height-panel.Height)/2);
            panel.Show();
        }
        panel.WindowState=FormWindowState.Normal;panel.Activate();
    }
}
