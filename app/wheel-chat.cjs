const path = require('node:path');

function createChatService({utilityProcess,root,profile,port=59569}) {
  const url = 'http://127.0.0.1:'+port+'/';
  let child, opening;
  async function ready() {
    try {
      const response = await fetch(url,{redirect:'error',signal:AbortSignal.timeout(750)});
      if(!response.ok || !response.headers.get('content-type')?.includes('text/html')){
        await response.body?.cancel();
        return false;
      }
      return (await response.text()).includes('id="task-memory"');
    } catch { return false; }
  }
  async function start() {
    if(await ready())return;
    if(!child){
      const service = child = utilityProcess.fork(path.join(root,'chat','model-server.cjs'),[],{
        env:{...process.env,ARISU_CHAT_PORT:String(port),
          ...(profile&&process.platform==='win32'?{ARISU_CHAT_PROFILE:profile}:{})},
        stdio:'pipe',serviceName:'Arisu MomoTalk',
      });
      service.stdout.resume();
      service.stderr.resume();
      service.once('exit',()=>{if(child===service)child=null;});
    }
    for(let i=0;i<12;i++){
      await new Promise(resolve=>setTimeout(resolve,150));
      if(await ready())return;
      if(!child)break;
    }
    throw new Error('无法打开桃信。请检查本机 '+port+' 端口，或重新解压应用。');
  }
  return {
    getURL(){
      opening ??= start().then(()=>url).finally(()=>{opening=null;});
      return opening;
    },
    stop(){child?.kill();}
  };
}

function chatBounds(anchor,area,{size,side,offset}={}){
  const margin=4,gap=14;
  const left=area.x+margin,top=area.y+margin,right=area.x+area.width-margin,bottom=area.y+area.height-margin;
  const width=Math.max(1,Math.min(size?.width??448,right-left)),height=Math.max(1,Math.min(size?.height??600,bottom-top));
  const clamp=(n,a,b)=>Math.round(Math.max(a,Math.min(b,n)));
  if(!anchor)return {x:clamp((left+right-width)/2,left,right-width),y:clamp((top+bottom-height)/2,top,bottom-height),width,height};
  if(offset)return {x:clamp(anchor.x+offset.x,left,right-width),y:clamp(anchor.y+offset.y,top,bottom-height),width,height};
  const petLeft=Math.max(left,anchor.x),petRight=Math.min(right,anchor.x+anchor.width);
  const petTop=Math.max(top,anchor.y),petBottom=Math.min(bottom,anchor.y+anchor.height);
  const roomRight=right-petRight-gap,roomLeft=petLeft-left-gap;
  const y=clamp(petTop-50,top,bottom-height);
  // Keep the current side until it runs out of room to avoid flipping twice near an edge.
  const dockLeft=side==='left'&&roomLeft>=width||roomRight<width&&roomLeft>roomRight;
  const x=dockLeft?petLeft-gap-width:petRight+gap;
  if(Math.max(roomRight,roomLeft)<width){
    const centered=clamp((petLeft+petRight-width)/2,left,right-width);
    if(bottom-petBottom-gap>=height)return {x:centered,y:Math.round(petBottom+gap),width,height};
    if(petTop-top-gap>=height)return {x:centered,y:Math.round(petTop-gap-height),width,height};
  }
  return {x:clamp(x,left,right-width),y,width,height};
}

function createChatWindow({BrowserWindow,Menu,service,secure,icon,pasteLabel,onActivityChange}){
  let win,opening,deferredFollow;
  let stopped=false,opened=false,wasWalking=false;
  let owner,getPlacement,side,offset,lastPlacement,preferredSize,manualMoveUntil=0;
  function move(window,x,y){
    // On Windows, setPosition can round-trip the native size and grow at fractional DPI.
    const b=window.getBounds();
    if(b.x!==x||b.y!==y)window.setBounds({x,y,...preferredSize});
  }
  function position(window,{anchor,area},centerWhenAbsent=false){
    if(!anchor&&!centerWhenAbsent)return;
    const {width,height}=preferredSize;
    const key=JSON.stringify({anchor,area,width,height});
    if(key===lastPlacement)return;
    lastPlacement=key;
    const next=chatBounds(anchor,area,{size:{width,height},side,offset});
    if(anchor&&!offset){
      if(next.x+next.width<=anchor.x)side='left';
      else if(next.x>=anchor.x+anchor.width)side='right';
    }
    move(window,next.x,next.y);
  }
  const show=window=>{
    if(window.isDestroyed())return;
    if(window.isMinimized())window.restore();
    position(window,getPlacement(),!window.isVisible());
    window.show();window.focus();
  };
  return {
    open(p,placement){
      if(stopped)return;
      const changed=owner!==p||!opened;
      if(changed){
        owner=p;side=null;offset=null;lastPlacement=null;manualMoveUntil=0;
        opened=true;wasWalking=!!p?.walking;
        onActivityChange();
      }
      getPlacement=placement;
      if(opening)return opening;
      if(win&&!win.isDestroyed()){
        show(win);
        return;
      }
      opening=(async()=>{
        const url=await service.getURL();
        if(stopped)return;
        const {anchor,area}=getPlacement(),bounds=chatBounds(anchor,area);
        preferredSize={width:bounds.width,height:bounds.height};
        const window=win=new BrowserWindow({
          ...bounds,show:false,alwaysOnTop:true,autoHideMenuBar:true,skipTaskbar:true,
          minWidth:Math.min(340,bounds.width),minHeight:Math.min(400,bounds.height),
          maximizable:false,fullscreenable:false,title:'桃信 · 爱丽丝',icon,backgroundColor:'#f398aa',
          webPreferences:{partition:'persist:momotalk',contextIsolation:true,nodeIntegration:false,sandbox:true},
        });
        secure(window);
        lastPlacement=null;
        window.removeMenu();
        window.webContents.on('will-redirect',event=>event.preventDefault());
        window.webContents.on('context-menu',(_event,{isEditable,x,y})=>{
          if(!isEditable)return;
          Menu.buildFromTemplate([{label:pasteLabel(),click:()=>window.webContents.paste()}]).popup({window,x,y});
        });
        window.on('will-resize',(_event,{width,height})=>{
          preferredSize={width,height};lastPlacement=null;
        });
        // Electron only emits will-move for user moves, not our setPosition calls.
        window.on('will-move',(_event,bounds)=>{
          const {anchor}=getPlacement();
          if(!anchor)return;
          offset={x:bounds.x-anchor.x,y:bounds.y-anchor.y};
          manualMoveUntil=performance.now()+180;
          lastPlacement=null;
        });
        window.on('close',event=>{
          event.preventDefault();window.hide();opened=false;wasWalking=false;onActivityChange();
        });
        window.on('closed',()=>{if(win===window)win=null;});
        try{
          await window.loadURL(url);
          if(stopped||window.isDestroyed())return;
          await window.webContents.insertCSS(
            'html body{padding:0}body .window{width:100%;height:100dvh;border-radius:0;box-shadow:none}'
          );
          // Normalize the native frame after the first layout. Otherwise
          // Windows can add non-client rounding on the initial show only.
          window.setBounds(bounds);
          show(window);
        }catch(error){
          if(!window.isDestroyed())window.destroy();
          if(!stopped)throw error;
        }
      })().catch(error=>{
        opened=false;wasWalking=false;onActivityChange();throw error;
      }).finally(()=>{opening=null;});
      return opening;
    },
    isOpenFor(p){return !!p&&opened&&owner===p;},
    dragPartner(p){
      if(!opened||owner!==p||!win||win.isDestroyed()||!win.isVisible()||win.isMinimized())return null;
      const window=win;
      const bounds=window.getBounds();
      return {bounds,move(x,y){
        if(!opened||owner!==p||window.isDestroyed()||!window.isVisible())return;
        move(window,x,y);
      }};
    },
    isOpen(){return opened;},
    followNow(reset=false){
      if(reset){side=null;offset=null;lastPlacement=null;manualMoveUntil=0;}
      if(!opened||!win||win.isDestroyed()||!win.isVisible()||win.isMinimized())return;
      if(performance.now()<manualMoveUntil){
        clearTimeout(deferredFollow);
        deferredFollow=setTimeout(()=>this.followNow(),190);
        return;
      }
      position(win,getPlacement());
    },
    follow(){
      if(!win||win.isDestroyed()||!win.isVisible()||win.isMinimized()||performance.now()<manualMoveUntil)return;
      const walking=!!owner?.walking;
      if(!owner?.drag&&(walking||wasWalking))position(win,getPlacement());
      wasWalking=walking;
    },
    stop(){
      stopped=true;clearTimeout(deferredFollow);
      opened=false;
      if(win&&!win.isDestroyed())win.destroy();
      service.stop();
    }
  };
}
module.exports={createChatService,createChatWindow,chatBounds};
