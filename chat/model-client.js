(() => {
  const headers = {'Content-Type':'application/json','X-Momotalk':'1'};
  const graphemes = new Intl.Segmenter(undefined,{granularity:'grapheme'});
  const faces = new Map([
    ['😅','(；´∀｀)'],
    ['😀😃😄😁😊☺🙂','(＾▽＾)'],
    ['😆😂🤣','(≧▽≦)'],
    ['😉😏','(^_−)☆'],
    ['🥰😍🤩','(〃▽〃)'],
    ['😳🙈','(⁄ ⁄•⁄ω⁄•⁄ ⁄)'],
    ['😢😭🥲','(；ω；)'],
    ['😞😔🙁☹🥺','(´・ω・`)'],
    ['😮😯😲😱🤯','(°o°)'],
    ['🤔🧐😕','(・_・?)'],
    ['😴🥱','(－_－) zzZ'],
    ['😠😡😤','(｀へ´)'],
  ].flatMap(([icons,text]) => Array.from(icons,icon => [icon,text])));
  const faceRange = /[\u{1F600}-\u{1F637}\u{1F641}-\u{1F644}\u{1F910}-\u{1F915}\u{1F917}\u{1F920}-\u{1F925}\u{1F927}-\u{1F92F}\u{1F970}-\u{1F976}\u{1F978}-\u{1F97A}\u{1FAE0}-\u{1FAE6}\u{1FAE8}-\u{1FAEA}]/u;
  const replaceFace = cluster => {
    const first = String.fromCodePoint(cluster.codePointAt(0));
    return faces.get(first) || (faceRange.test(first) ? '(・ω・)' : cluster);
  };
  window.momoSession = async (action,settings) => {
    const response = await fetch('/api/session', {
      method:'POST',headers,body:JSON.stringify({action,settings}),
    });
    if (!response.headers.get('content-type')?.includes('application/json')) {
      throw new Error('无法连接本机聊天服务，请重新启动桃信。');
    }
    const data = await response.json();
    if (!response.ok) throw new Error(data.error || '无法读取本机会话。');
    return data.model;
  };
  window.momoRequest = async (mode, data, signal, onDelta = () => {}) => {
    const response = await fetch('/api/' + mode, {
      method:'POST',
      headers,
      body:JSON.stringify(data),
      signal,
    });
    if (!response.headers.get('content-type')?.includes('application/x-ndjson')) {
      throw new Error('无法连接本机聊天服务，请重新启动桃信。');
    }
    const decoder = new TextDecoder();
    const reader = response.body.getReader();
    let buffer = '', completed = false, reply = '', sticker, pending = '';
    const write = (part, end = false) => {
      const segments = Array.from(graphemes.segment(pending + part), item => item.segment);
      // A later token can extend the last emoji, even across a split surrogate pair.
      pending = end ? '' : segments.pop() || '';
      if (!end && /^[\uD800-\uDBFF]$/.test(pending)) pending = (segments.pop() || '') + pending;
      const text = segments.map(replaceFace).join('');
      if (text) { reply += text; onDelta(text); }
    };
    const accept = (line) => {
      if (!line.trim()) return;
      const item = JSON.parse(line);
      if (item.error) throw new Error(item.error);
      if (item.delta) write(item.delta);
      if (item.done) { completed = true; sticker = item.sticker; }
    };
    try {
      for (;;) {
        const {value,done} = await reader.read();
        buffer += done ? decoder.decode() : decoder.decode(value,{stream:true});
        let idx;
        while ((idx = buffer.indexOf('\n')) >= 0) {
          accept(buffer.slice(0,idx));
          buffer = buffer.slice(idx+1);
        }
        if (done) { accept(buffer); break; }
      }
    } finally {
      if (pending && !signal?.aborted) write('',true);
      reader.cancel().catch(() => {});
    }
    if (!completed) throw new Error('连接中断，回复可能不完整。');
    return {reply,sticker};
  };
})();

(() => {
  const storageKey = 'momotalk-long-tasks-v1';
  const normalize = value => value.toLowerCase().replace(/[\p{P}\p{S}\s]/gu,'');
  const strip = value => (value || '').trim().replace(/^[：:“”「」『』"'《》\s]+|[。“”「」『』"'《》\s]+$/g,'').trim();
  const cleanTitle = value => strip(value).replace(/^(?:我(?:想|要|打算)|(?:正在|坚持|持续)(?:做)?|做一下|完成)\s*/,'');
  const sensitive = /(?:api\s*key|密钥|密码|令牌|验证码|身份证|银行卡|bearer\s+|sk-[\w-]{8,})/i;
  const question = /[?？]$|(?:吗|么|哪[个些]|什么|怎么样|多少|是不是|可不可以|能不能)(?:[呢呀啊？?]*)$/;
  function read() {
    try {
      const items = JSON.parse(localStorage.getItem(storageKey) || '[]');
      return Array.isArray(items) ? items.filter(it => it && typeof it.id === 'string' &&
        ['title','progress','next','status'].every(key => typeof it[key] === 'string')) : [];
    } catch { return []; }
  }
  function write(items) {
    localStorage.setItem(storageKey,JSON.stringify(items.slice(0,100)));
  }
  function match(text, items) {
    const q = normalize(text);
    const exact = items.filter(task => q.includes(normalize(task.title)));
    if (exact.length) return exact.slice(0,3);
    const terms = q.replace(/爱丽丝|老师|还记得|记不记得|记得|我的|之前|上次|现在|那个|任务|项目|进展|进度|下一步|到哪了|怎么样|吗|呢/g,'');
    if (terms.length < 2) return [];
    const hits = items.filter(task => normalize(task.title).includes(terms));
    if (hits.length === 1) return hits;
    return [];
  }
  function fields(clauses) {
    const find = re => {
      const clause = clauses.find(value => re.test(value));
      return strip(clause?.replace(re,'')).slice(0,240);
    };
    return {
      progress:find(/^(?:(?:目前|现在|当前|最新)(?:的)?(?:进度)?|进度)(?:是|为)?[：:\s]*|^(?=已(?:经)?(?:做完|完成|做到|提交|写完|有了))/),
      next:find(/^(?:下一步|接下来|后续)(?:是|要|先)?[：:\s]*/),
    };
  }
  function observe(message) {
    const text = message.trim().replace(/^(?:爱丽丝|老师)[，、：:\s]+/,'');
    if (!text || sensitive.test(text) || /^(?:如果|假设|比如|举例|例如|有人|他说|她说|不要记|不用记|别记)/.test(text)) return null;
    const clauses = text.split(/[，,。；;！？!?\n]/).map(strip).filter(Boolean);
    const lead = clauses[0] || '';
    const items = read();
    const auto = /^(?:(?:我的)?长期(?:任务|项目|目标)(?:是|为|[：:])\s*|(?:这是|我要做|我有)(?:一?[个项])?长期(?:任务|项目|目标)(?:是|叫|[：:])\s*|我(?:接下来|未来|打算|计划)?(?:会|要|想)?(?:长期|持续)(?:推进|跟进|做的是|做)?\s*|我(?:打算|计划|准备|要)?(?:每周|每天|每月)(?:都)?(?=整理|更新|复习|练习|记录|复盘|维护|写|读|跑步))/;
    const explicit = /^(?:(?:请)?(?:帮我|替我|请你)?记(?:住|一下)[：:\s]*)(?:(?:我的)?长期(?:任务|项目|目标)(?:是|为|[：:])\s*)/;
    const explicitShort = /^(?:请)?(?:帮我|替我)?记住[：:\s]*([^：:]+(?:任务|项目))[：:]?$/;
    let title = '';
    if (explicit.test(lead) || auto.test(lead)) title = cleanTitle(lead.replace(explicit,'').replace(auto,''));
    else title = cleanTitle(explicitShort.exec(lead)?.[1]);
    if (title.length > 64 || title.length < 2 || question.test(text) || /(?:不打算|不再|不是|先不|取消)/.test(title)) title = '';
    const related = match(lead,items);
    const updates = fields(title ? clauses.slice(1) : clauses);
    if (!title && related.length === 1 && !question.test(text) && !/[?？]/.test(text)) {
      const existing = related[0];
      const other = fields(clauses.map(value => strip(value.replace(existing.title,'').replace(/^(?:这个|那个|的|任务|项目)\s*/,'').replace(/^[：:\s]+/,''))));
      updates.progress ||= other.progress;
      updates.next ||= other.next;
      const done = /^(?:整个|这个|该)?(?:任务|项目)?(?:已经|已|总算)?(?:全部完成|已结项|结项了|完成了|做完了)$/
        .test(strip((clauses.at(-1) || '').replace(existing.title,'')));
      if (updates.progress || updates.next || done) {
        const record = {...existing,...(updates.progress ? {progress:updates.progress} : {}),...(updates.next ? {next:updates.next} : {}),...(done ? {status:'已完成',next:''} : {}),updated:Date.now()};
        write([record,...items.filter(it => it.id !== record.id)]);
        return {kind:'updated',record};
      }
    }
    if (!title || sensitive.test(title)) return null;
    const previous = items.find(it => normalize(it.title) === normalize(title));
    const record = {id:previous?.id || crypto.randomUUID(),title,progress:updates.progress || previous?.progress || '',
      next:updates.next || previous?.next || '',status:'进行中',updated:Date.now()};
    write([record,...items.filter(it => it.id !== record.id)]);
    return {kind:previous ? 'updated' : 'added',record};
  }
  function context(text) {
    const items = read();
    const broad = /(?:长期任务|长期项目).*(?:哪些|什么)|(?:还记得|记不记得).*(?:我的|之前的|记住的)(?:长期任务|长期项目)/.test(text);
    const result = broad ? items.slice(0,5) : match(text,items);
    return result.map(({title,progress,next,status}) => ({title,progress,next,status}));
  }
  window.momoTasks = {observe,context,list:read,remove:id => write(read().filter(task => task.id !== id))};
})();
