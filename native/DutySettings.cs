using System;
using System.Drawing;
using System.Windows.Forms;

sealed partial class Pet {
    CheckBox focusBox,greetBox,headPatBox;
    Button jogLeft,jogRight;
    ToolStripMenuItem jogMenu;
    NumericUpDown jogWeight;
    Button saluteButton;
    Button restButton,lookButton,dozeButton;
    NumericUpDown lookWeight,dozeWeight;
    ToolStripMenuItem lookItem,dozeItem;
    ToolStripMenuItem restItem;
    NumericUpDown restWeight;
    ToolStripMenuItem saluteItem;
    ToolStripMenuItem focusItem,dutyMenu,akimboItem;
    NumericUpDown akimboChance;
    Button akimboButton;
    NumericUpDown patrolWeight,dropWeight,cheerWeight;
    Button cleanButton,dropButton,cheerButton;
    void SetFocusMode(bool enabled){
        prefs.focus=enabled;
        if(enabled){afterClean=Job.None;SpeechOff();}
        if(enabled&&automatic&&!pressing)Stand(Now,false);
        autoAt=Now+IdleDelay();
        if(!enabled)nextAutoLine=0;
        Commit(enabled?"专注中：暂停自动活动和气泡，仍可手动试玩":"专注模式已关闭");
    }
    void InitDutyMenu(){
        dutyMenu=new ToolStripMenuItem("女仆值日");
        dutyMenu.DropDownItems.Add("巡逻打扫",null,delegate {Manual(Job.Clean);});
        dutyMenu.DropDownItems.Add("小表演",null,delegate {Manual(Job.Drop);});
        dutyMenu.DropDownItems.Add("举起拖把庆祝",null,delegate {Manual(Job.Cheer);});
        akimboItem=new ToolStripMenuItem("叉腰待机",null,delegate {Manual(Job.Akimbo);});
        dutyMenu.DropDownItems.Add(akimboItem);
        menu.Items.Add(dutyMenu);
        saluteItem=new ToolStripMenuItem("抬手致意",null,delegate {Manual(Job.Salute);});
        menu.Items.Add(saluteItem);
        restItem=new ToolStripMenuItem("坐下休息",null,delegate {Manual(Job.Rest);});
        menu.Items.Add(restItem);
        lookItem=new ToolStripMenuItem("左右张望",null,delegate {Manual(Job.Look);});
        dozeItem=new ToolStripMenuItem("站着犯困",null,delegate {Manual(Job.Doze);});
        menu.Items.Add(lookItem);menu.Items.Add(dozeItem);
        focusItem=new ToolStripMenuItem("专注模式",null,delegate {SetFocusMode(!prefs.focus);});
    }
    NumericUpDown Weight(int x,string title,int initial){
        LabelAt(x,213,47,26,title,12,false).ForeColor=muted;
        var input=Put(new NumericUpDown{Minimum=0,Maximum=10,Value=initial,
            TextAlign=HorizontalAlignment.Center,BorderStyle=BorderStyle.FixedSingle},x+48,214,48,26,initial.ToString(),13,false);
        input.ValueChanged+=delegate {
            if(updating)return;
            prefs.patrol=(int)patrolWeight.Value;
            prefs.drop=(int)dropWeight.Value;
            prefs.cheer=(int)cheerWeight.Value;
            if(afterClean==Job.Drop&&prefs.drop==0||afterClean==Job.Cheer&&prefs.cheer==0)afterClean=Job.None;
            Commit("权重已保存  ·  设为 0 仅保留手动播放");
        };
        return input;
    }
    NumericUpDown IdleWeight(int x,string title,int initial,Action<int> apply){
        LabelAt(x,369,56,26,title+"权重",12,false).ForeColor=muted;
        var input=Put(new NumericUpDown{Minimum=0,Maximum=10,Value=initial,
            TextAlign=HorizontalAlignment.Center,BorderStyle=BorderStyle.FixedSingle},
            x+57,370,48,26,initial.ToString(),13,false);
        input.ValueChanged+=delegate{
            if(updating)return;
            apply((int)input.Value);
            Commit(title+(input.Value==0?"仅手动播放":"权重已保存  ·  仅原地和自由活动时生效"));
        };
        return input;
    }
    void DutyPanel(){
        for(int i=0;i<3;i++){
            int index=i;
            modeButtons[i]=Btn(23+111*i,81,105,32,modeNames[i],delegate{SetActivity((ActivityMode)index);});
        }
        activityHint=LabelAt(23,115,337,24,"",12,false);
        activityHint.ForeColor=muted;
        cleanButton=Btn(23,144,109,43,"巡逻打扫",delegate {Manual(Job.Clean);});
        cleanButton.BackColor=blue;cleanButton.ForeColor=Color.White;
        dropButton=Btn(139,144,109,43,"小表演",delegate {Manual(Job.Drop);});
        cheerButton=Btn(255,144,95,43,"庆祝",delegate {Manual(Job.Cheer);});
        LabelAt(23,189,336,22,"自动权重  ·  0 仅手动，数值越大越常出现",12,false).ForeColor=muted;
        patrolWeight=Weight(23,"巡逻",prefs.patrol);
        dropWeight=Weight(139,"小表演",prefs.drop);
        cheerWeight=Weight(254,"庆祝",prefs.cheer);
        akimboButton=Btn(23,251,109,32,"叉腰待机",delegate {Manual(Job.Akimbo);});
        LabelAt(139,253,116,26,"打扫后叉腰概率",13,false).ForeColor=muted;
        akimboChance=Put(new NumericUpDown{Minimum=0,Maximum=100,Value=prefs.akimboPercent,
            TextAlign=HorizontalAlignment.Center,BorderStyle=BorderStyle.FixedSingle},
            260,254,62,26,prefs.akimboPercent.ToString(),13,false);
        LabelAt(328,253,24,26,"%",13,false);
        akimboChance.ValueChanged+=delegate {
            if(updating)return;
            prefs.akimboPercent=(int)akimboChance.Value;
            if(afterClean==Job.Akimbo&&prefs.akimboPercent==0)afterClean=Job.None;
            Commit("叉腰概率已保存  ·  设为 0 仅保留手动播放");
        };
        saluteButton=Btn(23,291,109,32,"抬手致意",delegate {Manual(Job.Salute);});
        greetBox=Put(new CheckBox(),139,293,212,27,"启动时致意一次",13,false);
        greetBox.CheckedChanged+=delegate {
            if(updating)return;
            prefs.greet=greetBox.Checked;
            Commit(prefs.greet?"下次启动时，爱丽丝会向你致意":"启动致意已关闭，仍可手动播放");
        };
        restButton=Btn(23,331,105,32,"坐下休息",delegate {Manual(Job.Rest);});
        lookButton=Btn(134,331,105,32,"左右张望",delegate {Manual(Job.Look);});
        dozeButton=Btn(245,331,105,32,"站着犯困",delegate {Manual(Job.Doze);});
        restWeight=IdleWeight(23,"休息",prefs.rest,delegate(int n){prefs.rest=n;});
        lookWeight=IdleWeight(134,"张望",prefs.look,delegate(int n){prefs.look=n;});
        dozeWeight=IdleWeight(245,"犯困",prefs.doze,delegate(int n){prefs.doze=n;});
        headPatBox=Put(new CheckBox(),23,408,109,27,"摸头休息",13,false);
        headPatBox.CheckedChanged+=delegate {
            if(updating)return;
            prefs.headPat=headPatBox.Checked;
            ClearStroke();
            Commit(prefs.headPat?"不按键，在头顶左右轻扫一次即可坐下":"已关闭摸头休息，仍可点击和拖动");
        };
        markBox=Put(new CheckBox(),139,408,109,27,"动作气泡",13,false);
        focusBox=Put(new CheckBox(),254,408,104,27,"专注模式",13,false);
        focusBox.CheckedChanged+=delegate {if(!updating)SetFocusMode(focusBox.Checked);};
    }
    void SyncDutyUI(){
        focusItem.Checked=prefs.focus;
        jogMenu.Enabled=lib.HasJog;
        dutyMenu.Enabled=lib.Ready;
        akimboItem.Enabled=lib.HasAkimbo;
        saluteItem.Enabled=lib.HasSalute;
        restItem.Enabled=lib.HasRest;
        lookItem.Enabled=lib.HasLook;dozeItem.Enabled=lib.HasDoze;
        if(panel==null)return;
        jogLeft.Enabled=jogRight.Enabled=jogWeight.Enabled=lib.HasJog;
        jogWeight.Value=prefs.jog;
        restButton.Enabled=restWeight.Enabled=lib.HasRest;
        restWeight.Value=prefs.rest;
        headPatBox.Enabled=lib.HasRest;
        headPatBox.Checked=prefs.headPat;
        lookButton.Enabled=lookWeight.Enabled=lib.HasLook;
        dozeButton.Enabled=dozeWeight.Enabled=lib.HasDoze;
        lookWeight.Value=prefs.look;dozeWeight.Value=prefs.doze;
        greetBox.Checked=prefs.greet;
        saluteButton.Enabled=greetBox.Enabled=lib.HasSalute;
        focusBox.Checked=prefs.focus;
        akimboButton.Enabled=akimboChance.Enabled=lib.HasAkimbo;
        akimboChance.Value=prefs.akimboPercent;
        cleanButton.Enabled=dropButton.Enabled=cheerButton.Enabled=lib.Ready;
        patrolWeight.Enabled=dropWeight.Enabled=cheerWeight.Enabled=lib.Ready;
        if(!lib.HasJog)Say("小跑素材不可用，仍可正常散步");
        else if(!lib.Ready)Say("值日素材不可用，仍可正常散步");
        else if(!lib.HasAkimbo)Say("叉腰素材不可用，其他值日动作仍可用");
        else if(!lib.HasSalute)Say("致意素材不可用，其他值日动作仍可用");
        else if(!lib.HasRest)Say("休息素材不可用，其他动作仍可用");
    }
}
