// Test-only hook; this file is not in the user-facing package.
if(locked)app.whenReady().then(async()=>{
  const reports=[];
  const note=async t=>{reports.push(t);await fs.writeFile(path.join(appRoot,process.argv.includes('--resume-test')?'resume.json':'qa.json'),JSON.stringify(reports,null,2));};
  const assert=require('node:assert/strict');
  const wait=async (fn,reason)=>{
    for(let i=0;i<160;i++){if(await fn())return;await new Promise(r=>setTimeout(r,70));}
    throw new Error('timeout '+reason+' '+JSON.stringify(dual.state()));
  };
  const capture=async name=>{
    await new Promise(r=>setTimeout(r,220));
    await fs.writeFile(path.join(appRoot,name+'.png'),(await settingsWindow.webContents.capturePage()).toPNG());
  };
  const evalUI=s=>settingsWindow.webContents.executeJavaScript(s);
  async function clickPortrait(mode){
    const point=await evalUI(`(() => {
      const button=document.querySelector('[data-mode="${mode}"]');
      const r=button.querySelector("img").getBoundingClientRect();
      const x=Math.round(r.left+r.width/2),y=Math.round(r.top+r.height*.45);
      if(document.elementFromPoint(x,y)?.closest('button')!==button)throw new Error('image covered');
      return {x,y};
    })()`);
    for(const type of ['mouseDown','mouseUp'])settingsWindow.webContents.sendInputEvent({type,...point,button:'left',clickCount:1});
  }
  const click=selector=>evalUI('document.querySelector('+JSON.stringify(selector)+').click()');
  try{
    await wait(()=>tray&&!dual.busy,'boot');
    const again=process.argv.includes('--resume-test');
    assert(process.env.PEDEX_CODEX_HOME===path.join(appRoot,'fake-codex'));
    assert(!settingsWindow);
    assert.equal(dual.stage,again);
    assert.equal(desktop.primary.win.isVisible(),!again);
    await note('hidden startup, '+(again?'stage':'classic'));
    showSettings();
    await wait(()=>settingsWindow&&settingsWindow.isVisible()&&!settingsWindow.webContents.isLoading(),'settings');
    await wait(()=>evalUI("!!document.querySelector('[data-mode=stage]')?.onclick"),'script');
    assert.equal(app.getName(),'BluePet');
    assert.equal(app.getVersion(),'3.0.0');
    assert.equal(settingsWindow.getTitle(),'BluePet · 爱丽丝桌宠 · 双模式 v3.0.0');
    assert(await evalUI("document.querySelector('.titlebar .wordmark[alt=BluePet]')?.naturalWidth > 0"),'BluePet wordmark loaded');
    assert.equal(t('quit'),'退出 BluePet');
    await note('BluePet window, version and localized menu');
    if(!again){
      await capture('classic');
      await clickPortrait('stage');
      await wait(()=>dual.stage&&!dual.busy,'switch to stage');
      assert(!desktop.primary.win.isVisible());
      await wait(()=>evalUI("!document.querySelector('#stage-pane').hidden"),'dynamic settings');
      await note('stage ready, classic inactive');
      assert.equal(dual.profile.personality,1);
      await click('[data-personality="0"]');
      await wait(()=>dual.profile.personality===0,'quiet selected');
      await capture('quiet');
      await click('[data-personality="2"]');
      await wait(()=>dual.profile.personality===2,'playful selected');
      await capture('playful');
      await click('[data-personality="1"]');
      await wait(()=>dual.profile.personality===1,'calm selected');
      await click('[data-activity="2"]');
      await wait(()=>dual.profile.activity===2,'free activity');
      await capture('stage');
      await click('[data-activity="0"]');
      await wait(()=>dual.profile.activity===0,'restore disabled activity');
      await click('[data-stage-tab=play]');
      await capture('actions');
      let pose='';
      const stream=createInterfaceQA(dual.current.stdout);
      function createInterfaceQA(input){return require('node:readline').createInterface({input}).on('line',row=>{if(row.startsWith('pose '))pose=row;});}
      await click('[data-run=showtime]');
      await wait(()=>pose==='pose Work Drop','performance');
      await stageWheel();
      assert(wheel.menu.commands.has('showtime')&&!wheel.menu.commands.has('play-game'));
      wheel.close();
      await note('stage action and wheel');
      // Use only generated events inside this disposable profile.
      assert.equal(dual.notifications,0);
      assert.equal(await evalUI("document.querySelectorAll('#stage-body [data-pref=focus]').length"),0);
      await click('[data-run=stop]');
      await wait(()=>dual.idle,'stop');
      assert.equal(dual.profile.activity,0);
      await evalUI("(()=>{const x=document.querySelector('#stage-body [data-notices]');x.value=1;x.dispatchEvent(new Event('change',{bubbles:true}))})()");
      await wait(()=>dual.notifications===1,'set task filter');
      let shown=0;
      stream.on('line',row=>{if(row==='notice shown')shown++;});
      assert(!taskNotice(desktop.primary,{kind:'info',text:'test'}));
      await click('#stage-body [data-test-notice]');
      await wait(()=>shown===1,'test delivered');
      await note('test notification, only-complete filter');
      await new Promise(r=>setTimeout(r,1500));
      const sessions=path.join(process.env.PEDEX_CODEX_HOME,'sessions','2026','12','28');
      await fs.mkdir(sessions,{recursive:true});
      const event={type:'event_msg',payload:{type:'task_complete',turn_id:'example-1',duration_ms:17000,last_agent_message:'第一行测试内容。'}};
      await fs.writeFile(path.join(sessions,'unit.jsonl'),(JSON.stringify(event)+'\n').repeat(2));
      await wait(()=>shown===2,'new session first event');
      await fs.writeFile(path.join(app.getPath('userData'),'notify.json'),JSON.stringify({kind:'done',text:'批量转存完成'}));
      await wait(()=>shown===3,'first notify file event');
      await note('new session, duplicate and notify file');
      await click('[data-stage-tab=walk]');
      await click('[data-speed="200"]');await wait(()=>dual.profile.turnMs===200,'preset');
      await click('[data-speed="160"]');await wait(()=>dual.profile.turnMs===160,'reset');
      await click('[data-stage-tab=daily]');
      await click('[data-activity="1"]');
      await wait(()=>dual.profile.activity===1,'change activity');
      await click('[data-run=momotalk]');
      const getChat=()=>BrowserWindow.getAllWindows().find(w=>w.webContents.getURL().startsWith('http://127.0.0.1:59589/')&&w.isVisible());
      await wait(()=>getChat()&&dual.body,'chat loaded');
      const chatWin=getChat(),original=chatWin.getBounds(),before=dual.body;
      const direction=dual.body.x>1000?'walk6':'walk2';
      dual.command(direction);
      await wait(()=>Math.abs(dual.body.x-before.x)>60&&chatWin.getBounds().x!==original.x,'chat changes with physical body');
      dual.command('stop');await wait(()=>dual.idle,'stop after walking');
      assert.equal(dual.profile.activity,1);
      await new Promise(r=>setTimeout(r,240));
      const dip=screen.screenToDipRect(null,dual.body),pos=chatWin.getBounds();
      assert(pos.x+pos.width<=dip.x+2||pos.x>=dip.x+dip.width-2,'chat on a free side');
      await note({measured:[original,pos]});
      assert(Math.abs(pos.width-original.width)<=1&&Math.abs(pos.height-original.height)<=1,'stable physical frame to rounding');
      assert.equal(shown,3);
      await click('[data-run=center]');
      await wait(()=>Math.abs(chatWin.getBounds().x-pos.x)>5,'centered follow');
      const centered=chatWin.getBounds();
      assert(Math.abs(centered.width-pos.width)<=1&&Math.abs(centered.height-pos.height)<=1,'no size growth after repeated moves');
      await note({chatBefore:original,chatAfter:pos,bodyDIP:dip,activityAfterStop:dual.profile.activity});
      await click('[data-stage-tab=play]');
      await wait(()=>evalUI("document.querySelector('[data-run=chatline]').disabled===false"),'idle chat enabled');
      await click('[data-run=doze]');
      await wait(()=>evalUI("document.querySelector('[data-run=chatline]').disabled===true"),'chat disabled while busy');
      await click('[data-run=stop]');
      await wait(()=>dual.idle,'idle again');
      await note('idle gate on chat, stop retains activity, default turn');
      await click('[data-stage-tab=daily]');
      await click('[data-personality="2"]');
      await wait(()=>dual.profile.personality===2,'playful via settings');
      assert.equal(dual.profile.activity,1);

      await click('[data-stage-tab=weights]');
      await evalUI("(()=>{const box=document.querySelector('[data-pref=drop]');box.value=0;box.dispatchEvent(new Event('change',{bubbles:true}));})()");
      await wait(()=>dual.profile.drop===0,'stage weight zero');
      await capture('weights');
      await click('[data-stage-tab=walk]');
      await capture('walk');
      await click('[data-stage-tab=daily]');
      await click('[data-pref=focus]');
      await wait(()=>dual.profile.focus===1,'focus saved');
      assert.equal(triggerTaskDoneNotice(desktop.primary,'','',true),false);
      await click('[data-pref=visible]');
      await wait(()=>!dual.visible,'hide stage');
      await click('[data-pref=visible]');
      await wait(()=>dual.visible,'show stage');
      await clickPortrait('classic');
      await wait(()=>!dual.busy&&!dual.stage&&desktop.primary.win.isVisible(),'restore classic');
      assert(!dual.current);
      assert.equal(dual.notifications,1);
      assert.equal(getChat(),chatWin);
      assert.equal(await evalUI("document.querySelector('#classic-notifications select').value"),'1');
      const notices=[];
      const wc=desktop.primary.win.webContents;
      const realSend=wc.send.bind(wc);
      wc.send=(event,...args)=>{if(event==='pet:speech')notices.push(args[0]);return realSend(event,...args);};
      if(desktop.active(desktop.primary))assert.equal(triggerTaskDoneNotice(desktop.primary,'','done'),true);
      assert.equal(notices.length,1);
      chatWin.close();
      settingsWindow.focus();
      await note('classic returned, same chat, notice to classic only, stage exited');
      await clickPortrait('stage');
      await wait(()=>dual.stage&&!dual.busy,'repeat stage');
      assert.equal(dual.profile.focus,1);assert.equal(dual.profile.drop,0);assert.equal(dual.profile.personality,2);
      settingsWindow.setSize(422,690);
      await capture('narrow');
      assert(await evalUI("document.querySelector('.preview-label').getBoundingClientRect().right < innerWidth-140"));
      const labels=await evalUI(`Array.from(document.querySelectorAll('.mode-label'),el=>{
        const r=el.getBoundingClientRect(),b=el.closest('button'),x=r.left+r.width/2,y=r.top+r.height/2;
        return r.bottom<=b.getBoundingClientRect().bottom+1 && document.elementFromPoint(x,y)?.closest('button')===b;
      })`);
      assert.deepEqual(labels,[true,true]);
      await click('[data-mode=classic] .mode-label');
      await wait(()=>!dual.busy&&!dual.stage,'narrow classic');
      await capture('narrow-classic');
      await click('[data-mode=stage] .mode-label');
      await wait(()=>!dual.busy&&dual.stage,'narrow stage');
      await note('mode settings persisted, narrow portraits and captions');
      for(const tab of ['play','walk','weights']){
        await click('[data-stage-tab='+tab+']');
        await capture('narrow-'+tab);
        assert(await evalUI("document.documentElement.scrollWidth<=innerWidth && [...document.querySelectorAll('#stage-body button,#stage-body input,#stage-body select')].every(el=>el.getBoundingClientRect().right<=innerWidth)"));
      }
      await note('narrow actions, movement and weights within viewport');
    }else{
      assert.equal(dual.profile.focus,1);assert.equal(dual.profile.drop,0);assert.equal(dual.profile.personality,2);
      dual.current.kill();
      await wait(()=>!dual.stage&&!dual.current&&desktop.primary.win.isVisible(),'crash recovery');
      await note('crash recovered automatically');
      const exe=path.join(appRoot,'stage','ArisStage.exe');
      await fs.rename(exe,exe+'.test');
      try{
        await switchMode('stage');
        assert(!dual.stage&&dual.error&&desktop.primary.win.isVisible());
        await note('missing stage fallback');
      }finally{await fs.rename(exe+'.test',exe);}
      const pack=path.join(appRoot,'stage','Jog.pak');
      await fs.rename(pack,pack+'.test');
      try{
        await switchMode('stage');
        await click('[data-stage-tab=walk]');
        await wait(()=>evalUI("document.querySelector('[data-pref=jogSpeed]')?.disabled"),'jog setting disabled');
        await stageWheel();
        assert(!wheel.menu.commands.has('left')&&!wheel.menu.commands.has('right'));
        wheel.close();await switchMode('classic');
        await note('missing Jog.pak: unavailable on wheel and settings');
      }finally{await fs.rename(pack+'.test',pack);}
    }
    await note('PASS');
  }catch(e){await note('FAIL '+e.stack);}
  finally{app.quit();}
});
