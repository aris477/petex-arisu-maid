'use strict';
const path=require('node:path');
const fs=require('node:fs');
const {spawn}=require('node:child_process');
const {createInterface}=require('node:readline');

const keys='activity size turnMs jogSpeed focus marks headPat greet patrol drop cheer akimboPercent rest look doze jog personality duty canLook canDoze canRest canJog canAkimbo canSalute canTap'.split(' ');
const actions=new Set('center stop left right turn tap salute look doze rest clean showtime cheer akimbo chatline greeting'.split(' '));
class DualMode {
  constructor(root,data,events) {
    this.root=path.join(root,'stage');
    this.file=path.join(data,'mode.json');
    this.events=events;
    this.current=null;
    this.error='';
    this.busy=false;
    this.exiting=false;
    this.profile={};
    this.notifications=0;
    this.body=null;
    this.idle=false;
    this.status='';
    this.stage=false;
    this.visible=true;
    try{
      const saved=JSON.parse(fs.readFileSync(this.file,'utf8'));
      this.restore=saved.mode==='stage';
      this.visible=saved.stageVisible!==false;
      if([1,2].includes(saved.notifications))this.notifications=saved.notifications;
    }catch{this.restore=false;}
    this.suspend=this.restore;
  }
  state(){
    return {notifications:this.notifications,idle:this.idle,status:this.status,mode:this.stage?'stage':'classic',busy:this.busy,visible:this.visible,profile:this.profile,error:this.error};
  }
  changed(){
    if(!this.exiting)this.events.update(this.state());
  }
  save(){
    try{
      fs.writeFileSync(this.file+'.tmp',JSON.stringify({mode:this.stage?'stage':'classic',stageVisible:this.visible,notifications:this.notifications}));
      fs.renameSync(this.file+'.tmp',this.file);
    }catch{this.error='无法保存模式，请检查目录是否可写。';}
  }
  send(message){
    const child=this.current;
    if(!child?.stdin.writable||child.exitCode!==null)return false;
    child.stdin.write(message+'\n');
    return true;
  }
  panelUpdate(){
    if(!this.exiting)this.events.panel(this.state());
  }
  async prepare(){
    this.body=null;this.idle=false;this.status='';
    const exe=path.join(this.root,'ArisStage.exe');
    for(const file of [exe,path.join(this.root,'Aris25.pak')])fs.accessSync(file,fs.constants.R_OK);
    const c=spawn(exe,['--hosted'],{cwd:this.root,windowsHide:true,stdio:['pipe','pipe','ignore']});
    this.current=c;
    c.stdin.on('error',()=>{}); // Close callback owns recovery on broken pipes.
    const reader=createInterface({input:c.stdout});
    return new Promise((resolve,reject)=>{
      let active=false;
      const timer=setTimeout(()=>reject(new Error('stage startup timeout')),8000);
      const fail=()=>{clearTimeout(timer);reject(new Error('stage unavailable'));};
      c.once('error',fail);
      c.once('close',()=>{
        reader.close();
        if(!active)fail();
        if(this.current!==c)return;
        this.current=null;
        if(active&&!this.exiting){
          this.error='立体模式已停止，已恢复经典 2D。';
          this.stage=false;this.suspend=false;
          this.events.classic(true);this.save();this.changed();
        }
      });
      reader.on('line',row=>{
        if(this.current!==c||this.exiting)return;
        if(row.startsWith('body ')){
          const [x,y,width,height]=row.slice(5).split(' ').map(Number);
          if(![x,y,width,height].every(Number.isInteger)||width<=0||height<=0)return;
          this.body={x,y,width,height};
          if(active&&this.visible)this.events.move();
        }else if(row.startsWith('status ')){
          this.status=Buffer.from(row.slice(7),'base64').toString('utf8');
          if(active)this.panelUpdate();
        }else if(row.startsWith('idle ')){
          this.idle=row==='idle 1';
          if(active)this.panelUpdate();
        }else if(row.startsWith('state ')){
          const vals=row.slice(6).split(' ').map(Number);
          if(vals.length!==keys.length||!vals.every(Number.isInteger))return;
          this.profile=Object.fromEntries(keys.map((k,i)=>[k,vals[i]]));
          if(active)this.changed();
        }else if(row==='ready'){
          this.suspend=true;this.events.classic(false);
          this.send(this.visible?'show':'hide');
        }else if((row==='shown'||row==='hidden')&&!active){
          clearTimeout(timer);active=true;resolve();
        }else if(row==='save-failed'){
          this.error='设置未能写入，请检查目录权限。';this.changed();
        }else if(active&&['wheel','settings','quit'].includes(row))this.events[row]();
      });
    });
  }
  async stop(){
    const c=this.current;
    if(!c)return;
    this.current=null;
    if(c.exitCode!==null||!c.pid)return;
    await new Promise(resolve=>{
      const timer=setTimeout(()=>{if(c.exitCode===null)c.kill();},2500);
      c.once('close',()=>{clearTimeout(timer);resolve();});
      if(c.stdin.writable)c.stdin.end('close\n');
    });
  }
  async select(mode){
    if(this.busy||this.exiting||!['stage','classic'].includes(mode))return this.state();
    const want=mode==='stage';
    if(want===this.stage)return this.state();
    this.busy=true;this.error='';this.changed();
    try{
      if(want){
        await this.prepare();
        if(this.exiting||!this.current)throw new Error('stage stopped');
        this.stage=true;
      }else{
        await this.stop();
        this.stage=false;this.suspend=false;
        if(!this.exiting)this.events.classic(true);
      }
    }catch{
      await this.stop();
      this.error='立体模式启动失败，请检查程序和图包。已恢复经典 2D。';
      this.stage=false;this.suspend=false;
      if(!this.exiting)this.events.classic(true);
    }finally{
      this.busy=false;
      if(!this.exiting){this.save();this.changed();}
    }
    return this.state();
  }
  command(action,value){
    if(action==='notifications'&&[0,1,2].includes(value)){
      this.notifications=value;
      if(!value)this.send('clear-task');
      this.save();this.changed();return true;
    }
    if(!this.stage||this.busy||this.exiting||typeof action!=='string')return false;
    if(action==='visible'){
      this.visible=!!value;
      if(!this.visible)this.body=null;
      this.send(this.visible?'show':'hide');this.save();this.changed();return true;
    }
    if(Number.isInteger(value)&&value>=0&&value<=500&&keys.slice(0,keys.indexOf('duty')).includes(action))
      return this.send('set '+action+' '+value);
    if(this.visible&&(actions.has(action)||/^(walk|face)[0-7]$/.test(action)))return this.send(action);
    return false;
  }
  shutdown(){
    this.exiting=true;
    return this.stop();
  }
}
module.exports={DualMode};
