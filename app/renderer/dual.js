const $=id=>document.getElementById(id);
const all=selector=>Array.from(document.querySelectorAll(selector));
const names=['正面','右前','向右','右后','背面','左后','向左','左前'];
const actions=[
  ['tap','开心回应','canTap'],['salute','抬手致意','canSalute'],['showtime','小表演','duty'],
  ['look','左右张望','canLook'],['doze','站着犯困','canDoze'],['rest','坐下休息','canRest'],
  ['clean','巡逻打扫','duty'],['cheer','举杆庆祝','duty'],['akimbo','叉腰待机','canAkimbo'],
  ['chatline','闲聊一句','speak'],['greeting','时间问候','speak'],['stop','停止动作']
];
const weights=[
  ['patrol','巡逻','duty'],['jog','小跑','canJog'],['rest','休息','canRest'],
  ['look','张望','canLook'],['doze','犯困','canDoze'],['drop','小表演','duty'],
  ['cheer','庆祝','duty'],['akimboPercent','叉腰概率 %','canAkimbo']
];
function buttons(items){
  return items.map(([id,label,flag])=>'<button type="button" data-run="'+id+'" data-need="'+(flag||'')+'">'+label+'</button>').join('');
}
function toggles(items){
  return items.map(([id,label,flag])=>'<label class="setting toggle-setting"><span>'+label+'</span><input type="checkbox" role="switch" data-pref="'+id+'" data-need="'+(flag||'')+'"></label>').join('');
}
function slider(id,label,low,high,step){
  return '<label class="setting stage-slider"><span>'+label+'</span><input type="range" min="'+low+'" max="'+high+'" step="'+step+'" data-pref="'+id+'"><output></output></label>';
}
function numberLabel(input){
  const n=Number(input.value);
  input.nextElementSibling.textContent=input.dataset.pref==='turnMs'?n+' ms':(input.dataset.pref==='size'?Math.round(n*100/166):n)+'%';
}
export function initDual(api,stopPreview){
  const panel=$('stage-pane'),body=$('stage-body');
  let tab='daily',model=null;
  const notices='<div class="notice-prefs"><label class="setting">Codex 任务通知<select data-notices aria-label="Codex 任务通知"><option value="0">关闭</option><option value="1">仅完成</option><option value="2">全部</option></select></label><button data-test-notice>测试通知</button></div>';
  $('classic-notifications').innerHTML=notices;
  const panes={
    daily:'<div class="activity-title"><h2 class="room-heading" id="activity-label">自动活动</h2><p class="muted" id="activity-note" aria-live="polite"></p></div>'+
      '<div class="stage-three" role="group" aria-labelledby="activity-label" aria-describedby="activity-note">'+['关闭','仅原地','自由活动'].map((label,i)=>'<button data-activity="'+i+'">'+label+'</button>').join('')+'</div>'+
      '<div class="activity-title"><h2 class="room-heading" id="personality-label">角色性格</h2><p class="muted" id="personality-note" aria-live="polite"></p></div>'+
      '<div class="stage-three" role="group" aria-labelledby="personality-label" aria-describedby="personality-note">'+['安静','温和','活泼'].map((label,i)=>'<button data-personality="'+i+'">'+label+'</button>').join('')+'</div>'+
      slider('size','角色大小',110,498,1)+
      '<div class="preferences-grid daily-options">'+toggles([['visible','显示爱丽丝']])+
      '<label class="setting toggle-setting"><span><span id="focus-label">专注模式</span><span class="setting-description" id="focus-note"></span></span>'+
      '<input type="checkbox" role="switch" data-pref="focus" aria-labelledby="focus-label" aria-describedby="focus-note"></label>'+
      toggles([['headPat','摸头休息','canRest'],['greet','启动致意','canSalute']])+
      '<button data-run="center">回到屏幕中间</button><button data-run="momotalk">打开桃信</button></div>',
    play:'<div class="stage-three">'+buttons(actions)+'</div>'+
      '<div class="stage-talk">'+toggles([['marks','动作气泡']])+'<p class="muted" id="speech-note"></p></div>'+notices,
    walk:slider('jogSpeed','小跑速度',50,100,5)+slider('turnMs','掉头时长',120,300,10)+
      '<div class="stage-three">'+[120,160,200].map(n=>'<button data-speed="'+n+'">'+n+' ms'+(n===160?' · 默认':'')+'</button>').join('')+'</div>'+
      '<div class="stage-travel"><div class="stage-commands"><select id="stage-dir" aria-label="方向指令"><option value="walk">走一段</option><option value="face">原地转向</option></select>'+
      buttons([['left','向左跑','canJog'],['right','向右跑','canJog'],['turn','来回掉头']])+'</div>'+
      '<div class="stage-three">'+buttons([5,4,3,6,-1,2,7,0,1].map(i=>i===-1?['stop','停下']:['dir'+i,names[i]]))+'</div></div>',
    weights:'<p class="muted">设为 0 只允许手动播放。打扫结束先判断叉腰，再选待机、小表演或庆祝。</p>'+
      '<div class="preferences-grid">'+weights.map(([id,label,need])=>'<label class="setting">'+label+'<input type="number" min="0" max="'+(id==='akimboPercent'?100:10)+'" data-pref="'+id+'" data-need="'+need+'"></label>').join('')+'</div>'+
      '<p class="muted">张望、犯困和休息适用于「仅原地」及「自由活动」，其他项用于自由活动。</p>'
  };
  let dismiss;
  function message(text){
    const box=$('mode-status');
    box.textContent=text;box.hidden=!text;
    clearTimeout(dismiss);
    dismiss=setTimeout(()=>{if(box.textContent===text)box.hidden=true;},3500);
  }
  function bindNotices(){
    for(const select of all('[data-notices]')){
      select.value=model.notifications;
      select.title='开启后在本机读取 Codex 任务事件，完成时显示简短摘要。';
      select.onchange=()=>api.stageCommand('notifications',Number(select.value));
    }
    for(const b of all('[data-test-notice]')){
      b.disabled=model.busy;
      b.onclick=async()=>message(await api.stageCommand('testNotice')?'测试通知已发送。':model.mode==='classic'?'请先显示角色并退出专注。':'请先显示角色、退出专注并开启动作气泡。');
    }
  }
  function render(data){
    const wasStage=model?.mode==='stage',stage=data.mode==='stage';
    model=data;
    if(wasStage!==stage)stopPreview();
    $('arisu-clubroom').classList.toggle('stage-mode',stage);
    panel.hidden=!stage;
    for(const btn of all('[data-mode]')){
      btn.setAttribute('aria-pressed',String(btn.dataset.mode===data.mode));
      btn.setAttribute('aria-disabled',String(data.busy));
      btn.title=(btn.dataset.mode===data.mode?'当前模式：':'点击切换到')+btn.getAttribute('aria-label');
    }
    $('mode-status').textContent=data.busy?'正在切换…':data.error;
    $('mode-status').hidden=!$('mode-status').textContent;
    if(!stage){bindNotices();return;}
    const p={...data.profile,visible:data.visible,speak:data.profile.marks&&!data.profile.focus};
    for(const item of all('[data-stage-tab]')){
      if(item.dataset.stageTab===tab)item.setAttribute('aria-current','page');
      else item.removeAttribute('aria-current');
    }
    if(body.dataset.tab!==tab){body.innerHTML=panes[tab];body.dataset.tab=tab;}
    bindNotices();
    for(const btn of all('[data-speed]'))btn.setAttribute('aria-pressed',String(Number(btn.dataset.speed)===p.turnMs));
    if($('speech-note'))$('speech-note').textContent=!p.visible?'请先在日常陪伴中显示爱丽丝。':p.focus?'专注中，气泡与通知已暂停。':!p.marks?'气泡与通知已关闭。':data.idle?'闲聊与问好需待机。开启通知后读取本机 Codex 任务状态。':'动作中，待机后可以闲聊或问好。';
    $('stage-feedback').textContent=!p.visible?'角色已隐藏':!data.idle||tab==='play'?data.status||'':'';
    for(const btn of all('[data-activity]'))btn.setAttribute('aria-pressed',String(Number(btn.dataset.activity)===p.activity));
    if(tab==='daily'){
      for(const btn of all('[data-personality]'))btn.setAttribute('aria-pressed',String(Number(btn.dataset.personality)===p.personality));
      const traits=['少走动，自动活动时不说话。','按平常节奏活动，偶尔主动说话。','更常活动，喜欢边走边说话。'];
      const trait=traits[p.personality]+(!p.marks?'（气泡已关闭）':p.focus?'（专注中）':!p.activity?'（自动活动已关闭）':'');
      if($('personality-note').textContent!==trait)$('personality-note').textContent=trait;
      const descriptions=['只待机，仍可手动互动。','留在原地，偶尔张望、犯困或坐下。','在桌面散步、小跑、巡逻打扫，偶尔休息。'];
      const note=(p.focus&&p.activity!==0?'退出专注后，':'')+descriptions[p.activity];
      if($('activity-note').textContent!==note)$('activity-note').textContent=note;
      $('focus-note').textContent=p.focus?'已暂停自动活动、气泡和通知':'开启后暂停自动活动、气泡和通知';
    }
    for(const el of all('[data-pref],[data-run]')){
      el.disabled=data.busy||!!(el.dataset.need&&!p[el.dataset.need])||
        (el.dataset.need==='speak'&&!data.idle)||!!(el.dataset.run&&el.dataset.run!=='momotalk'&&!p.visible)||
        (el.dataset.pref==='jogSpeed'&&!p.canJog);
      const key=el.dataset.pref;
      if(!key)continue;
      if(el.type==='checkbox')el.checked=!!p[key];
      else{
        if(el!==document.activeElement||el.type!=='number')el.value=p[key];
        if(el.type==='range')numberLabel(el);
      }
    }
  }
  for(const btn of all('[data-mode]'))btn.onclick=async()=>{
    if(!model||model.busy||model.mode===btn.dataset.mode)return;
    render(await api.selectMode(btn.dataset.mode));
  };
  panel.onclick=event=>{
    const btn=event.target.closest('button');
    if(!btn||btn.disabled)return;
    if(btn.dataset.stageTab){tab=btn.dataset.stageTab;render(model);}
    if(btn.dataset.speed)api.stageCommand('turnMs',Number(btn.dataset.speed));
    if(btn.dataset.personality!=null)api.stageCommand('personality',Number(btn.dataset.personality));
    if(btn.dataset.activity!=null)api.stageCommand('activity',Number(btn.dataset.activity));
    if(btn.dataset.run){
      const id=btn.dataset.run;
      api.stageCommand(id.startsWith('dir')?$('stage-dir').value+id.slice(3):id);
    }
  };
  body.oninput=({target})=>{if(target.type==='range')numberLabel(target);};
  body.onchange=({target})=>{
    if(!target.dataset.pref)return;
    if(!target.value||!target.checkValidity()){
      target.value=model.profile[target.dataset.pref];
      message('请输入 '+target.min+' 至 '+target.max+' 之间的整数。');
      return;
    }
    api.stageCommand(target.dataset.pref,target.type==='checkbox'?Number(target.checked):Number(target.value));
  };
  api.onDual(render);
  api.getDual().then(render);
}
