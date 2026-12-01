const byId = id => document.getElementById(id);
const labels = {chat:'桃信',actions:'动作',settings:'设置',hide:'隐藏',quit:'退出',
  quitQuestion:'退出桌宠？',cancel:'取消',back:'返回轮盘',close:'关闭轮盘',character:'天童爱丽丝',wheel:'轮盘'};
const glyphs = {chat:'message-circle-more', actions:'sparkles', settings:'settings',hide:'eye-off',quit:'power'};
const slots = byId('slots');
let model;

function glyph(name) {
  const icon = document.createElement('img');
  icon.className = 'glyph';
  icon.alt = '';
  icon.src = '../assets/wheel/' + name + '.svg';
  return icon;
}
function button(name,label,icon,css) {
  const node = document.createElement('button');
  node.type = 'button';
  node.className = css;
  node.dataset.wheelId = name;
  const caption = document.createElement('span');
  caption.textContent = label;
  node.append(glyph(icon),caption);
  return node;
}
function view(name,focus) {
  for (const section of document.querySelectorAll('.view')) section.hidden = section.id !== name;
  if(focus) document.querySelector(focus)?.focus();
}
function render(data) {
  model = data;
  const text = {...labels,...data.labels};
  document.documentElement.lang = data.labels.wheel ? 'en' : 'zh-Hans';
  byId('character-name').textContent = text.character;
  byId('home').setAttribute('aria-label',text.wheel);
  slots.replaceChildren();
  for(const id of Object.keys(glyphs)) {
    const node = button(id,text[id],glyphs[id],'sector '+id);
    node.onclick = () => {
      if(id==='actions') view('actions','#actions .return');
      else if(id==='quit') view('confirm','#cancel');
      else window.wheel?.choose(id);
    };
    slots.append(node);
  }
  byId('center').setAttribute('aria-label',text.close);
  byId('action-title').textContent = text.actions;
  byId('confirm-title').textContent = text.quitQuestion;
  byId('cancel').textContent = text.cancel;
  byId('quit').textContent = text.quit;
  const actions = byId('action-list');
  actions.replaceChildren();
  for(const item of data.actions) {
    const node = button(item.id,item.label,item.icon,'action-item');
    node.disabled = !item.enabled;
    node.onclick = () => window.wheel?.choose(item.id);
    actions.append(node);
  }
  for(const back of document.querySelectorAll('[data-return]')) {
    back.setAttribute('aria-label',text.back);
    back.title = text.back;
    back.replaceChildren(glyph('arrow-left'));
    back.onclick = () => view('home',back.closest('.confirmation') ? '.sector.quit' : '.sector.actions');
  }
  view('home');
  // Restart the entry motion every time the hidden Electron window is shown.
  const home = byId('home');
  home.classList.remove('wheel-view');
  void home.offsetWidth;
  home.classList.add('wheel-view');
}
byId('center').onclick = () => window.wheel?.close();
byId('cancel').onclick = () => view('home','.sector.quit');
byId('quit').onclick = () => window.wheel?.choose('quit');
document.addEventListener('pointerdown',event=>{
  if(!event.target.closest('button,.subview')) window.wheel?.close();
});
document.addEventListener('contextmenu',event=>{event.preventDefault();window.wheel?.close();});
document.addEventListener('keydown',event=>{
  if(!model || byId('home').hidden || !['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(event.key))return;
  const buttons = [...slots.querySelectorAll('button')];
  const index = buttons.indexOf(document.activeElement);
  const step = ['ArrowLeft','ArrowUp'].includes(event.key) ? -1 : 1;
  buttons[index < 0 ? 0 : (index + step + buttons.length) % buttons.length].focus();
  event.preventDefault();
});
window.wheel?.onShow(render);
