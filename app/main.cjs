const { app, BrowserWindow, ipcMain, dialog, Menu, Tray, nativeImage, nativeTheme, screen, protocol, net, shell, globalShortcut, powerMonitor, utilityProcess } = require('electron');
const path = require('node:path');
const os = require('node:os');
const fs = require('node:fs/promises');
const { pathToFileURL } = require('node:url');
const { Library, normalizeSettings } = require('./library.cjs');
const {findArchive, readBuiltins} = require('./codex-builtins.cjs');
const {DesktopPets}=require('./desktop.cjs');
const {MAX_PETS,newCompanion}=require('./preferences.cjs');
const {FullscreenMonitor} = require('./fullscreen.cjs');
const {resolveLocale,translate,localizeError} = require('./locales.js');
const {PetWheel}=require('./wheel.cjs');
const {createChatService,createChatWindow}=require('./wheel-chat.cjs');
const {seedBundledArisu, upgradeBundledMop}=require('./bundled-arisu.cjs');
const {HEART_DURATION,HEART_FILENAME}=require('./renderer/heart-action.mjs');
const {PLAY_GAME_DURATION,PLAY_GAME_FILENAME}=require('./renderer/play-game-action.mjs');
const {availableAnimations,CLICK_ACTIONS}=require('./renderer/random-action-weights.mjs');

const macPreview=process.platform==='darwin'&&app.isPackaged;
const portable=process.platform==='win32'&&app.isPackaged;
const appRoot=portable?path.dirname(process.execPath):path.resolve(__dirname,'..');
const defaultProfile=portable?path.join(appRoot,'data'):path.join(app.getPath('appData'),macPreview?'Arisu Maid Trial':'Arisu Maid');
app.setPath('userData',defaultProfile);
app.setName('BluePet');
if(process.platform==='win32')app.setAppUserModelId('BluePet.Arisu.Dual');
// Anonymous image loads need a CORS-enabled scheme to preserve canvas alpha reads.
protocol.registerSchemesAsPrivileged([{scheme: 'pet-asset', privileges: {standard: true, secure: true, supportFetchAPI: true, corsEnabled: true}}]);
const locked = app.requestSingleInstanceLock();
if (!locked) app.quit();
let library, settings, pets = [], petWindow, settingsWindow, areaWindow, desktop, tray, quitting = false;
let queue = Promise.resolve();
let screenAwake=true, fullscreenHidden=false, fullscreenMonitor, fullscreenTimer=null, shortcutAvailable=false, shortcutEnabled=null,activityReady=false,fullscreenQuery=null,fullscreenIndex=0;
const fullscreenDisplays=new Set();
let displayGeometry;
const geometry=()=>screen.getAllDisplays().map(d=>({id:d.id,bounds:d.bounds,workArea:d.workArea,scaleFactor:d.scaleFactor,rotation:d.rotation})).sort((a,b)=>a.id-b.id);
const {DualMode}=require('./dual-mode.cjs');
let linkedStage=false,waitingNotice=null;
function linkChat(){
  const live=dual.stage&&dual.visible;
  if(live!==linkedStage){
    linkedStage=live;
    if(live)dual.send(chat.isOpen()?'chat-on':'chat-off');
    chat.followNow(true);
  }
}
const dual=new DualMode(appRoot,app.getPath('userData'),{
  classic(visible){
    wheel.close();
    if(!visible)areaWindow?.close();
    desktop?.refresh();
    broadcast();
  },
  move(){if(linkedStage&&chat.isOpen())chat.followNow();},
  update(data){
    if(!data.busy){
      linkChat();
      if(waitingNotice){
        const {payload,expires}=waitingNotice;
        waitingNotice=null;
        if(Date.now()<expires)taskNotice(desktop.primary,payload);
      }
    }
    this.panel(data);
    updateTray();
  },
  panel(data){
    if(settingsWindow&&!settingsWindow.isDestroyed())settingsWindow.webContents.send('dual:state',data);
  },
  settings:showSettings,quit:()=>app.quit(),wheel:()=>stageWheel().catch(()=>showSettings())
});
function switchMode(mode){
  wheel.close();
  return dual.select(mode);
}
async function stageWheel(){
  if(!dual.stage||dual.busy||!dual.visible)return;
  const actions=[
    ['tap','开心回应','heart','canTap'],['salute','致意','hand','canSalute'],
    ['look','张望','scan-eye','canLook'],['doze','犯困','hourglass','canDoze'],
    ['rest','坐下休息','hand-heart','canRest'],['clean','巡逻打扫','brush','duty'],
    ['showtime','小表演','sparkles','duty'],['cheer','庆祝','move-up','duty'],
    ['akimbo','叉腰','gamepad-2','canAkimbo'],['left','向左跑','arrow-left','canJog'],
    ['right','向右跑','arrow-right','canJog'],['turn','来回掉头','arrow-right'],
  ].filter(row=>!row[3]||dual.profile[row[3]]).map(([id,label,icon])=>({id,label,icon,run:()=>dual.command(id)}));
  const controls=[{id:'settings',run:showSettings},{id:'chat',run:()=>showChat()},
    {id:'quit',run:()=>app.quit()},{id:'hide',run:()=>dual.command('visible',false)}];
  await wheel.show({actions,labels:{character:'女仆爱丽丝 · 2.5D'},commands:new Map([...actions,...controls].map(cmd=>[cmd.id,cmd]))});
}
function modeTray(){
  return {label:'桌宠模式',enabled:!dual.busy,submenu:[{label:'经典 2D',type:'radio',checked:!dual.stage,click:()=>switchMode('classic')},
    {label:'立体 2.5D',type:'radio',checked:dual.stage,click:()=>switchMode('stage')}]};
}

function displaysChanged(){
  if(quitting)return;
  const next=geometry();if(JSON.stringify(next)===JSON.stringify(displayGeometry))return;
  const structural=value=>value.map(({workArea,...rest})=>rest);
  const workAreaOnly=displayGeometry&&JSON.stringify(structural(next))===JSON.stringify(structural(displayGeometry));
  displayGeometry=next;wheel.close();
  if(workAreaOnly)desktop.constrain();else applySettings(true);
}
const SHORTCUT='CommandOrControl+Shift+P';
const arisuIcon=path.join(__dirname,'assets','arisu-app.png');
const wheel=new PetWheel(secure,bounds=>desktop?.setWheelBounds(bounds));
const chatService=createChatService({utilityProcess,root:appRoot,port:59589,profile:app.getPath('userData')});
const chat=createChatWindow({BrowserWindow,Menu,service:chatService,secure,icon:arisuIcon,pasteLabel:()=>t('paste'),onActivityChange:()=>{
  if(dual.stage)dual.send(chat.isOpen()?'chat-on':'chat-off');
  desktop?.schedule();broadcast();
}});
const wheelArt=name=>path.join(__dirname,'assets','wheel',name+'.png');
const locale=()=>resolveLocale(settings?.language==='auto'?app.getLocale():settings?.language);
const t=(key,values)=>translate(locale(),key,values);
const errorText=error=>localizeError(locale(),error);
const petActive=()=>desktop?desktop.active(desktop.primary):!!settings?.visible&&screenAwake&&!(settings.hideFullscreen&&fullscreenHidden);
const enqueue = action => { const result = queue.then(action); queue = result.catch(() => {}); return result; };
const rendererPath = name => path.join(__dirname, 'renderer', name);
const selectedPet = () => pets.find(p => p.id === settings.petId) || pets[0];
function snapshot(win) {
  const instance=desktop?.fromWindow(win);
  const instances=desktop?[...desktop.instances.values()].map(p=>({id:p.id,petId:desktop.config(p).petId,size:desktop.config(p).size,behaviour:desktop.config(p).behaviour,visible:desktop.config(p).visible,active:desktop.active(p),activity:p.activity,bounds:p.win.getBounds()})):[];
  return {settings:instance?desktop.config(instance):settings,displaySize:instance?desktop.displaySize(instance):undefined,pets,instanceId:instance?.id,instances,displays:screen.getAllDisplays().map(d=>({id:String(d.id),name:d.label||String(d.id),workArea:d.workArea})),platform:process.platform,version:app.getVersion(),locale:locale(),petActive:instance?desktop.active(instance):petActive(),movementLocked:chat.isOpenFor(instance),focusMode:desktop?.focusMode??'off',screenAwake,activityReady,fullscreenHidden,resting:desktop?.routineResting||false,shortcutAvailable,fullscreenAvailable:!!fullscreenMonitor?.available,codexImports:!process.mas,loginAvailable:false};
}
function broadcast() {
  if(quitting)return;
  for(const win of [...(desktop?.windows||[]),settingsWindow,areaWindow])if(win&&!win.isDestroyed())win.webContents.send('state:changed',snapshot(win));
  updateTray();
}
async function reloadPets(){pets=(await library.list(settings)).map(p=>({...p,displayName:settings.petNames[p.id]||p.displayName}));}
function secure(win) {
  win.webContents.setWindowOpenHandler(() => ({action: 'deny'}));
  win.webContents.on('will-navigate', event => event.preventDefault());
  win.webContents.on('will-attach-webview', event => event.preventDefault());
  win.webContents.session.setPermissionRequestHandler((_webContents, _permission, callback) => callback(false));
}
function windowOptions() { return {preload: path.join(__dirname, 'preload.cjs'), contextIsolation: true, nodeIntegration: false, sandbox: true, webSecurity: true, backgroundThrottling: true}; }
function resetPosition(){desktop.reset();}
function refreshActivity(){desktop?.refresh();}
function configureShortcut() {
  if(shortcutEnabled===settings.shortcut)return;
  globalShortcut.unregister(SHORTCUT);shortcutEnabled=settings.shortcut;shortcutAvailable=false;
  if(settings.shortcut)shortcutAvailable=globalShortcut.register(SHORTCUT,()=>toggleVisible());
}
function checkFullscreen(initial=false) {
  if(quitting||!desktop||fullscreenMonitor.pending||(!initial&&(!settings.hideFullscreen||!settings.visible||!screenAwake)))return;
  const displays=[...new Map(desktop.windows.map(win=>{const d=screen.getDisplayMatching(win.getBounds());return [String(d.id),d];})).values()];
  const display=displays[fullscreenIndex++%displays.length];fullscreenQuery=String(display.id);
  fullscreenMonitor.check(process.platform==='win32'?screen.dipToScreenRect(null,display.bounds):display.bounds);
}
function configureFullscreen() {
  clearInterval(fullscreenTimer);fullscreenTimer=null;
  if(settings.hideFullscreen&&settings.visible&&screenAwake&&fullscreenMonitor.available){checkFullscreen();fullscreenTimer=setInterval(()=>checkFullscreen(),1500);}
  else{
    fullscreenMonitor.stop();fullscreenDisplays.clear();fullscreenHidden=false;
    // A display change may interrupt the one-time startup lock check.
    if(!activityReady&&fullscreenMonitor.available&&!quitting)checkFullscreen(true);
  }
}
function applySettings(reflow=false) {
  if(quitting||!desktop)return;
  if(!settings.features.roaming&&areaWindow&&!areaWindow.isDestroyed())areaWindow.close();
  desktop.apply(reflow);configureShortcut();configureFullscreen();updateApplicationMenu();broadcast();
}
function toggleVisible() {
  if(dual.stage)return dual.command('visible',!dual.visible);
  return enqueue(async()=>{settings.visible=!settings.visible;applySettings();await library.saveSettings(settings);});
}
function selectPet(id) {
  return enqueue(async()=>{if(!pets.some(p=>p.id===id))return;settings.petId=id;settings.visible=true;applySettings();await library.saveSettings(settings);});
}
function updateApplicationMenu() {
  Menu.setApplicationMenu(Menu.buildFromTemplate([{label:'BluePet',submenu:[{label:t('settings'),accelerator:'CommandOrControl+,',click:showSettings},{label:t('quit'),accelerator:'CommandOrControl+Q',click:()=>app.quit()}]},{label:t('edit'),submenu:[{role:'undo',label:t('undo')},{role:'redo',label:t('redo')},{type:'separator'},{role:'cut',label:t('cut')},{role:'copy',label:t('copy')},{role:'paste',label:t('paste')},{role:'selectAll',label:t('selectAll')}]}]));
}
function showSettings() {
  if(quitting)return;
  if (settingsWindow && !settingsWindow.isDestroyed()) { settingsWindow.show(); settingsWindow.focus(); return; }
  settingsWindow = new BrowserWindow({width: 700, height: 740, minWidth: 420, minHeight: 540, title: 'BluePet · 爱丽丝桌宠', backgroundColor: '#edf7ff', titleBarStyle: 'hidden', ...(process.platform === 'darwin' ? {trafficLightPosition: {x: 20, y: 21}} : {icon: arisuIcon, titleBarOverlay: {color: '#e5f4ff', symbolColor: '#173e74', height: 42}}), autoHideMenuBar: true, show: false, webPreferences: windowOptions()});
  secure(settingsWindow);
  settingsWindow.loadFile(rendererPath('settings.html'));
  settingsWindow.once('ready-to-show', () => {settingsWindow.show(); settingsWindow.focus();});
  settingsWindow.on('closed', () => {settingsWindow = null;});
}
const zh=()=>locale().startsWith('zh');
const chatLabel=()=>zh()?'打开桃信':'Open MomoTalk';
function chatError(error){if(!quitting)dialog.showErrorBox(chatLabel(),error.message);}
async function showChat(p=desktop?.primary){
  if(quitting)return;
  const fallbackArea=screen.getDisplayNearestPoint(screen.getCursorScreenPoint()).workArea;
  const getPlacement=()=>{
    if(dual.stage){
      if(!dual.visible||!dual.body)return {anchor:null,area:fallbackArea};
      const anchor=screen.screenToDipRect(null,dual.body);
      return {anchor,area:screen.getDisplayMatching(anchor).workArea};
    }
    if(!p||p.win.isDestroyed()||!p.win.isVisible())return {anchor:null,area:fallbackArea};
    const b=p.win.getBounds();
    const body=p.cling?null:desktop.bodyBox(p);
    const anchor=body?{x:b.x+body.left,y:b.y+body.top,width:body.right-body.left,height:body.bottom-body.top}:b;
    return {anchor,area:screen.getDisplayMatching(b).workArea};
  };
  try{await chat.open(p,getPlacement);}catch(error){chatError(error);}
}
function showChatInBrowser(){
  return chatService.getURL().then(url=>shell.openExternal(url)).catch(chatError);
}
function trayImage(name){
  if(process.platform!=='win32')return undefined;
  const image=nativeImage.createFromPath(wheelArt(name));
  return image.isEmpty()?undefined:image;
}
function updateTray() {
  if(!tray||!settings)return;
  if(dual.stage){
    tray.setToolTip('BluePet · 爱丽丝桌宠 · 立体 2.5D · v3.0.0');
    tray.setContextMenu(Menu.buildFromTemplate([
      modeTray(),{label:'设置',click:showSettings},{label:'打开桃信',click:()=>showChat()},
      {label:dual.visible?'隐藏爱丽丝':'显示爱丽丝',click:toggleVisible},
      {label:'回到屏幕中间',enabled:dual.visible,click:()=>dual.command('center')},
      {type:'separator'},{label:t('quit'),click:()=>app.quit()}
    ]));return;
  }
  tray.setToolTip(zh()?'BluePet · 爱丽丝桌宠 · 经典 2D · v3.0.0':'BluePet · Arisu · Classic 2D · v3.0.0');
  const primaryHidden=settings.features.multiPet&&!settings.primaryVisible;
  tray.setContextMenu(Menu.buildFromTemplate([
    {label:zh()?'游戏开发部 · '+selectedPet().displayName:'Game Development Dept. · '+selectedPet().displayName,icon:trayImage('club'),enabled:false},
    {type:'separator'},
    {label:chatLabel(),icon:trayImage('message-circle-more'),click:()=>showChat()},
    {label:zh()?'在浏览器中打开桃信':'Open MomoTalk in Browser',click:showChatInBrowser},
    modeTray(),{label:t('selectPet'),submenu:pets.map(p=>({label:p.displayName,type:'radio',checked:p.id===settings.petId,click:()=>selectPet(p.id)}))},
    ...(settings.features.multiPet?[{label:t('companions'),submenu:settings.companions.filter(c=>pets.some(p=>p.id===c.petId)).map(c=>({label:pets.find(p=>p.id===c.petId).displayName,type:'checkbox',checked:c.visible,click:()=>enqueue(async()=>{c.visible=!c.visible;applySettings();await library.saveSettings(settings);})}))}]:[]),
    ...(settings.features.toys?[{label:t('throwBall'),enabled:settings.motion&&settings.visible,click:()=>desktop.throwBall()}]:[]),
    ...(selectedPet().mopLeftUrl?[{label:t('mopLeft'),enabled:settings.motion&&settings.visible,click:()=>desktop.requestMop(desktop.primary,'left')}]:[]),
    ...(selectedPet().mopRightUrl?[{label:t('mopRight'),enabled:settings.motion&&settings.visible,click:()=>desktop.requestMop(desktop.primary,'right')}]:[]),
    {label:t('settings'),icon:trayImage('settings'),click:showSettings},
    {type:'separator'},
    {label:t(settings.visible&&!primaryHidden?'hidePet':'showPet'),icon:trayImage(settings.visible&&!primaryHidden?'eye-off':'eye'),click:()=>primaryHidden
      ?enqueue(async()=>{settings.primaryVisible=true;settings.visible=true;applySettings();await library.saveSettings(settings);})
      :toggleVisible()},
    {label:t(settings.motion?'pauseTray':'resumeTray'),click:()=>enqueue(async()=>{settings.motion=!settings.motion;applySettings();await library.saveSettings(settings);})},
    {label:t('resetTray'),click:()=>enqueue(async()=>{settings.visible=true;resetPosition();applySettings();await library.saveSettings(settings);})},
    {label:t('export'),submenu:[{label:t('exportPet'),enabled:!selectedPet().builtin,click:()=>exportFromMenu('pet')},{label:t('backup'),enabled:pets.some(p=>!p.builtin),click:()=>exportFromMenu('library')}]},
    {type:'separator'},
    {label:t('quit'),icon:trayImage('power'),accelerator:'CommandOrControl+Q',click:()=>app.quit()},
  ]));
}
// All task sources pick one recipient at dispatch time. Never replay a hidden
// or focused notification when a user switches modes.
function taskNotice(p,payload,test=false){
  if(!screenAwake||quitting)return false;
  if(dual.busy){
    if(!test&&payload.kind==='done')waitingNotice={payload,expires:Date.now()+10000};
    return false;
  }
  const kind=payload.kind;
  if(!test&&(!dual.notifications||dual.notifications===1&&kind!=='done'))return false;
  if(!dual.stage){
    if(!p||!desktop.active(p)||desktop.focusing)return false;
    desktop.speech(p,payload);
    return true;
  }
  if(!dual.visible||dual.profile.focus||!dual.profile.marks)return false;
  const title=kind==='info'?'收到委托！':kind==='warn'?'任务已中止。':'任务完成！';
  const detail=payload.summary||payload.text||'';
  const words=Array.from(String(detail).replace(/\s+/gu,' ').trim());
  if(words.length>30)words.splice(29,words.length-29,'…');
  const rows=[title+(kind==='done'&&payload.meta?' '+Array.from(String(payload.meta)).slice(0,12).join(''):'')];
  while(words.length)rows.push(words.splice(0,15).join(''));
  return dual.send('notice '+Buffer.from(rows.join('\n'),'utf8').toString('base64'));
}
function triggerTaskDoneNotice(p=desktop?.primary, metaText='', summaryText='', test=false) {
  if(!desktop||!p)return;
  const doneLines=[
    '“邦邦咔邦～！老师的委托任务已经顺利完成啦！请老师验收成果～”',
    '“报告老师！当前回合任务已圆满通关，经验值 +999！”',
    '“作战大成功！女仆爱丽丝已完成全部指令，特来向老师报喜～！”',
    '“叮咚～！任务顺利完成！爱丽丝今天的表现还不错吧，老师？”'
  ];
  const baseLine=doneLines[Math.floor(Math.random()*doneLines.length)];
  const text=summaryText?`${baseLine}
（${summaryText}）`:baseLine;
  return taskNotice(p,{kind:'done',badge:'✦ 任务完成',meta:metaText,text,summary:summaryText,action:'jumping',duration:8000},test);
}
function menuActions(p){
  const asset=desktop.pet(p), motion=desktop.config(p).motion;
  const playable=motion&&!p.cling;
  const row=(id,label,icon,run,enabled=true)=>({id,label,icon,run,enabled});
  const action=(key,id,icon)=>row(id,t(key),icon,()=>desktop.action(p,id),playable);
  return [
    ...(asset?.pettingV4?[row('petting',zh()?'摸头':t('petting'),'hand-heart',()=>desktop.petting(p),motion)]:[]),
    action('wave','waving','hand'),
    ...(asset?.heartUrl?[row('heart',t('makeHeart'),'heart',()=>desktop.action(p,'heart',false,HEART_DURATION),playable)]:[]),
    ...(asset?.playGameUrl?[row('play-game',t('playGame'),'gamepad-2',()=>desktop.action(p,'play-game',false,PLAY_GAME_DURATION),playable)]:[]),
    action('look','review','scan-eye'),
    ...(asset?.cleaningUrl?[row('clean',t('cleanScreen'),'spray-can',()=>desktop.action(p,'cleaning10',false,6700),playable)]:[]),
    ...(asset?.mopLeftUrl?[row('mop-left',t('mopLeft'),'brush',()=>desktop.requestMop(p,'left'),playable&&!p.walking?.mopping)]:[]),
    ...(asset?.mopRightUrl?[row('mop-right',t('mopRight'),'brush',()=>desktop.requestMop(p,'right'),playable&&!p.walking?.mopping)]:[]),
    action('wait','waiting','hourglass'),
    action('work','running','gamepad-2'),
    action('sad','failed','frown'),
    action('left','running-left','arrow-left'),
    action('right','running-right','arrow-right'),
    action('jump','jumping','move-up'),
    ...(settings.features.toys?[row('ball',t('throwBall'),'volleyball',()=>desktop.throwBall(),settings.motion)]:[]),
    row('random',zh()?'随机台词':'Random line','dice-5',()=>{const pool=['waving','jumping','review','waiting','running'];desktop.action(p,pool[Math.floor(Math.random()*pool.length)]);},playable),
    row('notice',zh()?'测试通知':'Test notice','bell-ring',()=>triggerTaskDoneNotice(p,'耗时 12s','老师，测试通知已送达！',true)),
  ];
}
async function petMenu(p=desktop.primary,classic=false) {
  if(!p||p.win.isDestroyed())return;
  const actions=menuActions(p);
  if(!classic) {
    const labels=zh()?{}:
      {chat:'MomoTalk',actions:'Actions',settings:'Settings',hide:'Hide',quit:'Quit',
        quitQuestion:'Quit desktop pet?',cancel:'Cancel',back:'Back to wheel',close:'Close wheel',character:'Tendou Arisu',wheel:'Wheel menu'};
    const controls=[
      {id:'chat',run:()=>showChat(p)},{id:'settings',run:showSettings},
      {id:'hide',run:()=>desktop.hide(p)},{id:'quit',run:()=>app.quit()},
    ];
    try{
      await wheel.show({actions,labels,commands:new Map([...actions,...controls].map(item=>[item.id,item]))});
      return;
    }catch(error){console.warn('Unable to open the action wheel:',error);wheel.close();}
  }
  if(p.win.isDestroyed())return;
  wheel.close();
  Menu.buildFromTemplate([
    {label:chatLabel(),click:()=>showChat(p)},
    {type:'separator'},
    ...actions.map(({label,enabled,run})=>({label,enabled,click:run})),
    {type:'separator'},
    {label:t('settings'),click:showSettings},
    {label:t('hidePet'),click:()=>desktop.hide(p)},
    {type:'separator'},
    {label:t('quit'),click:()=>app.quit()},
  ]).popup({window:p.win});
}
function exportFromMenu(kind){exportLibrary(kind).catch(error=>dialog.showErrorBox(t('export'),errorText(error)));}
async function exportLibrary(kind) {
  if(!['pet','library'].includes(kind))throw new Error(t('exportKind'));
  const pet=selectedPet(),id=kind==='pet'?pet.id:null;
  if(id&&pet.builtin)throw new Error(t('builtinExport'));
  const name=id?pet.displayName:'BluePet-library';
  const fileName=name.replace(/[<>:"/\\|?*\x00-\x1f]/g,'-').replace(/[. ]+$/,'').slice(0,70)||'BluePet-pet';
  const result=await dialog.showSaveDialog(settingsWindow||petWindow,{title:t(id?'exportTitle':'backupTitle',{name:pet.displayName}),defaultPath:fileName+'.zip',filters:[{name:t('zipFiles'),extensions:['zip']}]});
  if(result.canceled||!result.filePath)return false;
  const actualParent=await fs.realpath(path.dirname(result.filePath));
  const actualLibrary=await fs.realpath(library.petsPath);
  const relative=path.relative(actualLibrary,actualParent);
  if(relative===''||(relative!=='..'&&!relative.startsWith('..'+path.sep)&&!path.isAbsolute(relative)))throw new Error(t('exportInside'));
  return enqueue(async()=>{await fs.writeFile(result.filePath,await library.exportBytes(id));return true;});
}
function handler(channel, allowed, action) {
  ipcMain.handle(channel, async (event, ...args) => {
    const win = BrowserWindow.fromWebContents(event.sender);
    if (!allowed().includes(win) || event.senderFrame !== event.sender.mainFrame) throw new Error('Untrusted request.');
    try { return {ok: true, value: await action.apply(win,args)}; } catch (error) { return {ok: false, error: errorText(error)}; }
  });
}
function configureIPC() {
  const petWindows=()=>desktop.windows;
  const both=()=>[...desktop.windows,settingsWindow,areaWindow].filter(Boolean);
  const settingsOnly = () => [settingsWindow].filter(Boolean);
  handler('dual:get',settingsOnly,()=>dual.state());
  handler('dual:select',settingsOnly,mode=>switchMode(mode));
  handler('dual:command',settingsOnly,async(action,value)=>{
    if(action==='testNotice')return triggerTaskDoneNotice(desktop.primary,'耗时 12s','老师，测试通知已送达！',true);
    if(action==='momotalk'){await showChat();return chat.isOpen();}
    return dual.command(action,value);
  });
  handler('state:get',both,function(){return snapshot(this);});
  handler('settings:focus-mode',settingsOnly,mode=>desktop.setFocusMode(mode));
  handler('pet:cling-failed',petWindows,function(){desktop.detachCling(desktop.fromWindow(this));return true;});
  handler('settings:update', settingsOnly, patch => enqueue(async () => {
    if (!patch || typeof patch !== 'object') throw new Error('Invalid settings.');
    const permitted = ['petId', 'clickAction', 'size', 'alwaysOnTop', 'motion', 'randomAnimations', 'randomActionBubbles', 'randomActionWeights', 'followCursor', 'launchAtLogin', 'visible', 'behaviour', 'hideFullscreen', 'snapEdges', 'edgeCling', 'edgeAutoPeek', 'edgePeekEvery', 'edgeStayEvery', 'shortcut', 'language','features','primaryVisible','companions','routine','roamArea','favourites','petNames'];
    const clean = Object.fromEntries(Object.entries(patch).filter(([key]) => permitted.includes(key)));
    if (clean.petId && !pets.some(p => p.id === clean.petId)) throw new Error('That pet is no longer in your collection.');
    if(Object.hasOwn(clean,'behaviour'))clean.randomAnimations=clean.behaviour!=='quiet';
    if(Object.hasOwn(clean,'randomActionWeights'))clean.randomActionWeights={...settings.randomActionWeights,...clean.randomActionWeights};
    const next = normalizeSettings({...settings, ...clean});
    if (next.launchAtLogin !== settings.launchAtLogin) {
      if (!snapshot().loginAvailable) throw new Error('Launch at login is available in the installed app.');
      app.setLoginItemSettings({openAtLogin: next.launchAtLogin, ...(process.platform === 'win32' ? {args: ['--hidden']} : {})});
      next.launchAtLogin = app.getLoginItemSettings().openAtLogin;
    }
    settings=next;await reloadPets();
    applySettings(); await library.saveSettings(settings); return snapshot();
  }));
  async function importPaths(paths) {
    const results = [];
    for (const file of paths.slice(0, 30)) {
      try { for(const result of await library.importMany(file))results.push({...result,source:path.basename(file)}); }
      catch (error) { results.push({error:errorText(error), source: path.basename(file)}); }
    }
    await reloadPets();
    const first = results.find(r => r.pet);
    if (first) {settings.petId = first.pet.id; settings.visible = true;}
    applySettings(); await library.saveSettings(settings); return results;
  }
  handler('pets:import-dialog', settingsOnly, async kind => {
    const result = await dialog.showOpenDialog(settingsWindow, kind === 'folder' ? {title:t('folderPicker'), properties: ['openDirectory']} : {title:t('filePicker'), properties: ['openFile', 'multiSelections'], filters: [{name:t('petFiles'), extensions: ['zip', 'json', 'png', 'webp']}]});
    if (result.canceled) return [];
    return enqueue(() => importPaths(result.filePaths));
  });
  handler('pets:import-dropped', settingsOnly, paths => {
    if (!Array.isArray(paths) || paths.some(p => typeof p !== 'string')) throw new Error('Drop a pet folder or file.');
    return enqueue(() => importPaths(paths));
  });
  handler('pets:import-builtins', settingsOnly, async () => {
    if(process.mas)throw new Error('Codex imports are available in the GitHub build.');
    let archive = await findArchive(process.env.PEDEX_CODEX_APP);
    if (!archive) {
      const result = await dialog.showOpenDialog(settingsWindow, {title:t('appPicker'), properties:['openFile','openDirectory'], defaultPath:process.platform === 'darwin' ? '/Applications' : undefined});
      if(result.canceled)return [];
      archive = await findArchive(result.filePaths[0]);
      if(!archive)throw new Error('Choose the ChatGPT or Codex app, its installation folder, or app.asar.');
    }
    const builtins = await readBuiltins(archive);
    return enqueue(async () => {
      const results=[];
      for(const {manifest,bytes} of builtins)results.push({...await library.importSprite(manifest,bytes),source:manifest.displayName});
      await reloadPets();
      const added=results.find(r=>!r.duplicate);
      if(added){settings.petId=added.pet.id;settings.visible=true;}
      applySettings();await library.saveSettings(settings);return results;
    });
  });
  handler('pets:discover', settingsOnly, () => enqueue(async () => {
    if(process.mas)throw new Error('Codex imports are available in the GitHub build.');
    const home = process.env.PEDEX_CODEX_HOME || process.env.CODEX_HOME || path.join(os.homedir(), '.codex');
    const found = await library.discover(home);
    return {found: found.length, results: await importPaths(found.map(p => p.source))};
  }));
  handler('pets:remove', settingsOnly, id => enqueue(async () => {
    const pet = pets.find(p => p.id === id && !p.builtin);
    if (!pet) throw new Error('This pet cannot be removed.');
    const answer = await dialog.showMessageBox(settingsWindow, {type: 'question', message:t('removeTitle',{name:pet.displayName}),detail:t('removeDetail'),buttons:[t('keep'),t('remove')], defaultId: 0, cancelId: 0});
    if (answer.response !== 1) return false;
    await library.remove(id); await reloadPets();
    if (settings.petId === id) settings.petId = pets[0].id;
    settings.companions=settings.companions.filter(c=>c.petId!==id);delete settings.petNames[id];settings.favourites=settings.favourites.filter(value=>value!==id);
    applySettings(); await library.saveSettings(settings); return true;
  }));
  handler('pet:home', settingsOnly, () => enqueue(async () => {settings.visible = true; resetPosition(); applySettings(); await library.saveSettings(settings);}));
  handler('pet:play', settingsOnly, name => {
    if(!CLICK_ACTIONS.includes(name)||!availableAnimations(selectedPet()).includes(name))throw new Error('Unsupported animation.');
    desktop.action(desktop.primary,name,false,name==='cleaning10'?6700:name==='heart'?HEART_DURATION:name==='play-game'?PLAY_GAME_DURATION:undefined);
  });
  handler('pets:export', settingsOnly, exportLibrary);
  handler('pet:wander',petWindows,function(name,duration){desktop.wander(desktop.fromWindow(this),name,duration);});
  handler('pet:mop-ready',petWindows,function(token){return desktop.startMop(desktop.fromWindow(this),token);});
  handler('pet:mop-auto',petWindows,function(direction){return desktop.requestMop(desktop.fromWindow(this),direction,true);});
  handler('settings:close',settingsOnly,()=>settingsWindow.close());
  handler('repository:open',settingsOnly,()=>shell.openExternal('https://github.com/aris477/petex-arisu-maid'));
  handler('pets:open-folder',settingsOnly,async()=>{const error=await shell.openPath(library.petsPath);if(error)throw new Error(error);});
  handler('pet:menu',petWindows,function(classic){return petMenu(desktop.fromWindow(this),classic===true);});
  handler('wheel:choose',()=>[wheel.win].filter(Boolean),id=>wheel.choose(id));
  handler('wheel:close',()=>[wheel.win].filter(Boolean),()=>wheel.close());
  handler('pet:press-start',petWindows,function(){desktop.pressStart(desktop.fromWindow(this));});
  handler('pet:press-end',petWindows,function(){desktop.pressEnd(desktop.fromWindow(this));});
  handler('pet:hit',petWindows,function(hit){desktop.hit(desktop.fromWindow(this),hit);});
  handler('pet:bubble',petWindows,function(payload){return desktop.showBubble(desktop.fromWindow(this),payload);});
  handler('pet:edge-settled',petWindows,function(payload){return desktop.edgeSettled(desktop.fromWindow(this),payload);});
  handler('pet:edge-frame',petWindows,function(payload){return desktop.edgeFrame(desktop.fromWindow(this),payload);});
  handler('pet:bubble-ready',()=>[...desktop.instances.values()].flatMap(p=>p.bubble&&!p.bubble.destroyed?[p.bubble.win]:[]),function(){desktop.bubbleReady(this);});
  handler('pet:stroke',petWindows,function(){return desktop.petting(desktop.fromWindow(this));});
  handler('companions:add',settingsOnly,id=>enqueue(async()=>{
    if(!settings.features.multiPet||settings.companions.length>=MAX_PETS-1||!pets.some(p=>p.id===id))throw Object.assign(new Error(),{key:'petLimit'});
    const companion=newCompanion(id,settings);settings.companions.push(companion);applySettings();await desktop.instances.get(companion.id).ready;await library.saveSettings(settings);return snapshot();
  }));
  handler('companions:remove',settingsOnly,id=>enqueue(async()=>{settings.companions=settings.companions.filter(c=>c.id!==id);delete settings.placements[id];applySettings();await library.saveSettings(settings);}));
  handler('companions:update',settingsOnly,(id,patch)=>enqueue(async()=>{
    const item=settings.companions.find(c=>c.id===id);if(!item||!patch||typeof patch!=='object')throw new Error('Invalid settings.');
    const allowed=['petId','size','behaviour','followCursor','visible'];
    if(patch.petId&&!pets.some(p=>p.id===patch.petId))throw new Error('That pet is no longer in your collection.');
    Object.assign(item,Object.fromEntries(Object.entries(patch).filter(([key])=>allowed.includes(key))));settings=normalizeSettings(settings);applySettings();await library.saveSettings(settings);
  }));
  handler('pets:interact',settingsOnly,()=>desktop.socialPlan('greet',true));
  handler('toy:show',settingsOnly,()=>desktop.throwBall());
  handler('toy:press',()=>desktop.toy?[desktop.toy.win]:[],pressed=>{if(typeof pressed==='boolean')desktop.toyPress(pressed);});
  handler('area:open',settingsOnly,showAreaPicker);
  handler('area:save',()=>[areaWindow].filter(Boolean),value=>enqueue(async()=>{
    const candidate=normalizeSettings({...settings,roamArea:value}).roamArea;if(!candidate)throw new Error('Invalid settings.');
    settings.roamArea=candidate;areaWindow.close();applySettings();await library.saveSettings(settings);
  }));
  handler('area:close',()=>[areaWindow].filter(Boolean),()=>areaWindow.close());
  handler('layouts:save',settingsOnly,name=>enqueue(async()=>{
    if(!settings.features.layouts||typeof name!=='string'||!name.trim()||settings.layouts.length>=20)throw Object.assign(new Error(),{key:'layoutLimit'});
    for(const p of desktop.instances.values())desktop.remember(p);
    settings.layouts.push({id:require('node:crypto').randomUUID(),name:name.trim().slice(0,50),primary:{petId:settings.petId,size:settings.size,behaviour:settings.behaviour,followCursor:settings.followCursor,primaryVisible:settings.primaryVisible,position:{...settings.position}},companions:structuredClone(settings.companions),placements:structuredClone(settings.placements),multiPet:settings.features.multiPet,personalities:settings.features.personalities});
    await library.saveSettings(settings);broadcast();
  }));
  handler('layouts:restore',settingsOnly,id=>enqueue(async()=>{
    const layout=settings.features.layouts&&settings.layouts.find(p=>p.id===id);if(!layout)throw new Error('Invalid settings.');
    Object.assign(settings,layout.primary);if(!pets.some(p=>p.id===settings.petId))settings.petId=pets[0].id;
    settings.companions=structuredClone(layout.companions).filter(c=>pets.some(p=>p.id===c.petId));settings.placements=structuredClone(layout.placements);settings.features.multiPet=layout.multiPet;settings.features.personalities=layout.personalities;settings.randomAnimations=settings.behaviour!=='quiet';applySettings(true);await library.saveSettings(settings);
  }));
  handler('layouts:remove',settingsOnly,id=>enqueue(async()=>{settings.layouts=settings.layouts.filter(p=>p.id!==id);await library.saveSettings(settings);broadcast();}));
}
async function showAreaPicker(){
  if(!settings.features.roaming)return;
  if(areaWindow&&!areaWindow.isDestroyed()){areaWindow.focus();return;}
  const display=screen.getAllDisplays().find(d=>String(d.id)===settings.roamArea?.displayId)||screen.getDisplayMatching(petWindow.getBounds());
  const win=areaWindow=new BrowserWindow({...display.workArea,frame:false,transparent:true,hasShadow:false,resizable:false,skipTaskbar:true,alwaysOnTop:true,show:false,webPreferences:windowOptions()});secure(win);
  win.on('closed',()=>{if(areaWindow===win)areaWindow=null;});
  try{await win.loadFile(rendererPath('area.html'),{query:{displayId:String(display.id)}});}catch(error){if(win.isDestroyed())return;throw error;}
  if(!quitting&&!win.isDestroyed()){win.show();win.focus();}
}
app.on('second-instance', (_event,args)=>{if(!args.includes('--hidden')&&desktop)showSettings();});
app.on('activate', () => {if (library) showSettings();});
app.on('window-all-closed', () => {});
let stageStopping=false;
app.on('before-quit',event=>{
  if(dual.current||stageStopping){
    event.preventDefault();
    if(!stageStopping){
      stageStopping=true;
      dual.shutdown().finally(()=>{stageStopping=false;app.quit();});
    }
    return;
  }
  quitting=true;wheel.close();chat.stop();desktop?.dispose();clearInterval(fullscreenTimer);fullscreenMonitor?.stop();globalShortcut.unregisterAll();});
if (locked) app.whenReady().then(async () => {
  library = new Library(app.getPath('userData')); await library.init();
  if(macPreview){
    const bundled=path.join(process.resourcesPath,'arisu-maid-hd-2x');
    await seedBundledArisu(library,bundled);
    await upgradeBundledMop(library,bundled);
  }
  settings = await library.settings(); await reloadPets();
  fullscreenMonitor=new FullscreenMonitor();
  fullscreenMonitor.on('change',({fullscreen,locked})=>{
    const changed=!activityReady||fullscreenDisplays.has(fullscreenQuery)!==fullscreen;activityReady=true;
    if(fullscreen)fullscreenDisplays.add(fullscreenQuery);else fullscreenDisplays.delete(fullscreenQuery);
    fullscreenHidden=desktop?fullscreenDisplays.has(String(screen.getDisplayMatching(petWindow.getBounds()).id)):false;
    if(locked)screenAwake=false;if(!settings.hideFullscreen||locked||!fullscreenMonitor.available)configureFullscreen();
    if(changed||locked||!fullscreenMonitor.available)refreshActivity();
  });
  activityReady=!fullscreenMonitor.available;
  const awake=value=>{screenAwake=value;configureFullscreen();refreshActivity();};
  powerMonitor.on('suspend',()=>awake(false));powerMonitor.on('lock-screen',()=>awake(false));
  powerMonitor.on('resume',()=>awake(powerMonitor.getSystemIdleState(60)!=='locked'));powerMonitor.on('unlock-screen',()=>awake(true));
  screenAwake=powerMonitor.getSystemIdleState(60)!=='locked';
  if (!pets.some(p => p.id === settings.petId)) settings.petId = pets[0].id;
  if (snapshot().loginAvailable) settings.launchAtLogin = app.getLoginItemSettings().openAtLogin;
  protocol.handle('pet-asset', async request => {
    const url = new URL(request.url);
    const match = /^\/([a-f0-9-]{36})\/((?:spritesheet|edge)\.(?:png|webp)|sad-v15\.webp|look-v4\.webp|waving\.webp|petting-v4\.webp|cleaning10\.webp|heart\.webp|play-game\.webp|mop-(?:left|right)\.webp)$/.exec(url.pathname);
    if (url.hostname !== 'library' || !match || !pets.some(p => p.id === match[1] &&
      (match[2] !== 'sad-v15.webp' || p.sadUrl === url.href) &&
      (match[2] !== 'look-v4.webp' || p.lookUrl === url.href) &&
      (match[2] !== 'waving.webp' || p.waveUrl === url.href) &&
      (match[2] !== HEART_FILENAME || p.heartUrl === url.href) &&
      (match[2] !== PLAY_GAME_FILENAME || p.playGameUrl === url.href) &&
      (match[2] !== 'petting-v4.webp' || p.pettingUrl === url.href) &&
      (match[2] !== 'cleaning10.webp' || p.cleaningUrl === url.href) &&
      (match[2] !== 'mop-left.webp' || p.mopLeftUrl === url.href) &&
      (match[2] !== 'mop-right.webp' || p.mopRightUrl === url.href))) return new Response('Not found', {status: 404});
    const file = path.join(library.petsPath, match[1], match[2]);
    try {
      const actual = await fs.realpath(file);
      if (path.dirname(actual) !== await fs.realpath(path.dirname(file))) return new Response('Forbidden', {status: 403});
      const response = await net.fetch(pathToFileURL(actual).href);
      const headers = new Headers(response.headers);
      headers.set('Access-Control-Allow-Origin', '*');
      return new Response(response.body, {status: response.status, headers});
    } catch { return new Response('Not found', {status: 404}); }
  });
  desktop=new DesktopPets({getState:()=>({settings,pets,screenAwake:screenAwake&&!dual.suspend,fullscreenDisplays}),secure,windowOptions,onChange:broadcast,onMotion:()=>chat.follow(),movementLocked:p=>chat.isOpenFor(p),dragPartner:p=>chat.dragPartner(p),onSave:()=>enqueue(()=>library.saveSettings(settings))});
  petWindow=desktop.primary.win;configureIPC();await desktop.primary.ready;applySettings();
  if(dual.restore)await switchMode('stage');
  function trayIcon() {
    if(process.platform==='win32')return trayImage('tray-arisu')||nativeImage.createFromPath(arisuIcon);
    const file = process.platform === 'darwin' ? 'trayTemplate.png' : nativeTheme.shouldUseDarkColorsForSystemIntegratedUI ? 'trayLight.png' : 'tray.png';
    const icon = nativeImage.createFromPath(path.join(__dirname, 'assets', file));
    if (process.platform === 'darwin') icon.setTemplateImage(true);
    return icon;
  }
  tray = new Tray(trayIcon());
  nativeTheme.on('updated', () => {if (tray && !tray.isDestroyed()) tray.setImage(trayIcon());});
  tray.on('double-click', showSettings);
  updateTray();
  if (process.platform === 'darwin') app.dock.hide();
  updateApplicationMenu();desktop.schedule();
  if(fullscreenMonitor.available)checkFullscreen(true);
  displayGeometry=geometry();
  screen.on('display-removed',displaysChanged);
  screen.on('display-added',displaysChanged);
  screen.on('display-metrics-changed',displaysChanged);
  
  // Monitor Codex session rollout JSONL files & data/notify.json for task completion alerts
  const codexHome = process.env.PEDEX_CODEX_HOME || process.env.CODEX_HOME || path.join(os.homedir(),'.codex');
  const sessionsDir = path.join(codexHome, 'sessions');
  const notifyFile = path.join(app.getPath('userData'), 'notify.json');
  const rolloutOffsets = new Map();
  const completedTurns = new Set();
  const startedTurns = new Set();
  let watcherInitialized = false, watchSince=0;
  let lastNotifyMtime = 0;

  async function listRecentRollouts() {
    const out = [];
    try {
      const years = (await fs.readdir(sessionsDir)).filter(x => /^\d{4}$/.test(x)).sort().slice(-2);
      for (const y of years) {
        const yPath = path.join(sessionsDir, y);
        const months = (await fs.readdir(yPath)).filter(x => /^\d{2}$/.test(x)).sort().slice(-2);
        for (const m of months) {
          const mPath = path.join(yPath, m);
          const days = (await fs.readdir(mPath)).filter(x => /^\d{2}$/.test(x)).sort().slice(-3);
          for (const d of days) {
            const dPath = path.join(mPath, d);
            const files = (await fs.readdir(dPath)).filter(x => x.endsWith('.jsonl'));
            for (const f of files) {
              const full = path.join(dPath, f);
              try {
                const st = await fs.stat(full);
                if (Date.now() - st.mtimeMs < 36 * 3600 * 1000) out.push({full, size: st.size, mtimeMs: st.mtimeMs});
              } catch {}
            }
          }
        }
      }
    } catch {}
    return out;
  }

  function cleanSummary(raw) {
    if (!raw || typeof raw !== 'string') return '';
    const firstLine = raw.replace(/```[\s\S]*?```/g, '').replace(/\[([^\]]+)\]\([^)]+\)/g, '$1').replace(/[*#>`~_]/g, '').split(/\r?\n/).map(s => s.trim()).find(Boolean) || '';
    return firstLine.length > 34 ? firstLine.slice(0, 34) + '…' : firstLine;
  }

  async function pollCodexTasks() {
    if (quitting || !desktop) return;
    if(!dual.notifications){
      watcherInitialized=false;rolloutOffsets.clear();
      return;
    }
    try {
      const st = await fs.stat(notifyFile).catch(() => null);
      if (st && st.mtimeMs > lastNotifyMtime) {
        lastNotifyMtime = st.mtimeMs;
        if (watcherInitialized) {
          const raw = await fs.readFile(notifyFile, 'utf8').catch(() => '');
          if (raw.trim()) {
            const data = JSON.parse(raw);
            taskNotice(desktop.primary, {
              kind: data.kind || 'done',
              badge: data.badge || '✦ 任务完成',
              meta: data.meta || '',
              text: data.text || '“邦邦咔邦～！老师的委托任务已经顺利完成啦！”',
              action: data.action || 'jumping',
              duration: data.duration || 7500,
            });
          }
        }
      }
    } catch {}

    const files = await listRecentRollouts();
    if (!watcherInitialized) {
      for (const item of files) rolloutOffsets.set(item.full, item.size);
      try {
        const st = await fs.stat(notifyFile).catch(() => null);
        if (st) lastNotifyMtime = st.mtimeMs;
      } catch {}
      watchSince=Date.now();watcherInitialized = true;
      return;
    }

    for (const item of files) {
      const prevOff = rolloutOffsets.get(item.full)??0;
      if (item.size <= prevOff) {
        rolloutOffsets.set(item.full, item.size);
        continue;
      }
      let fh;
      try {
        const readLen = Math.min(item.size - prevOff, 512 * 1024);
        const startOff = item.size - readLen;
        fh = await fs.open(item.full, 'r');
        const buf = Buffer.alloc(readLen);
        const {bytesRead} = await fh.read(buf, 0, readLen, startOff);
        const lastNl = buf.lastIndexOf(0x0a, bytesRead - 1);
        if (lastNl < 0) continue;
        rolloutOffsets.set(item.full, startOff + lastNl + 1);
        const chunk = buf.subarray(0, lastNl + 1).toString('utf8');
        for (const line of chunk.split(/\r?\n/)) {
          if (!line.trim()) continue;
          let obj;
          try { obj = JSON.parse(line); } catch { continue; }
          if (obj?.type !== 'event_msg' || !obj.payload) continue;
          if(obj.timestamp&&Date.parse(obj.timestamp)<watchSince)continue;
          const p = obj.payload;
          const turnId = p.turn_id || p.root_turn_id || '';
          if (p.type === 'task_started' && turnId && !startedTurns.has(turnId)&&!completedTurns.has(turnId)) {
            startedTurns.add(turnId);
            taskNotice(desktop.primary, {
              kind: 'info',
              badge: '✦ 收到委托',
              text: '“收到新指令！女仆爱丽丝正在陪老师一起攻略任务～”',
              action: 'running',
              duration: 4000,
            });
          } else if (p.type === 'task_complete' && turnId && !completedTurns.has(turnId)) {
            completedTurns.add(turnId);
            const sec = p.duration_ms ? Math.max(1, Math.round(p.duration_ms / 1000)) : 0;
            const meta = sec ? (sec >= 60 ? `耗时 ${Math.floor(sec / 60)}m ${sec % 60}s` : `耗时 ${sec}s`) : '';
            const summary = cleanSummary(p.last_agent_message);
            triggerTaskDoneNotice(desktop.primary, meta, summary);
          } else if (p.type === 'turn_aborted' && turnId && !completedTurns.has(turnId)) {
            completedTurns.add(turnId);
            taskNotice(desktop.primary, {
              kind: 'warn',
              badge: '✦ 任务中止',
              text: '“唔……当前回合已中止，爱丽丝随时待命准备重新出发！”',
              action: 'waiting',
              duration: 5000,
            });
          }
        }
      } catch {} finally {
        if (fh) await fh.close().catch(() => {});
      }
    }
  }
  let running=false;
  async function poll(){
    if(running)return;
    running=true;
    try{await pollCodexTasks();}catch{}finally{running=false;}
  }
  setInterval(poll,1200);
  poll();

  if (!process.argv.includes('--hidden') && !app.getLoginItemSettings().wasOpenedAtLogin) showSettings();
}).catch(error => {dialog.showErrorBox(t('startError'),errorText(error)); app.quit();});
