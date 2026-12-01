const http = require('node:http');
const fs = require('node:fs/promises');
const path = require('node:path');
const { execFile } = require('node:child_process');
const { once } = require('node:events');
const {expressions,guide,makeExpressionStream} = require('./expressions.cjs');
const {modelSessions} = require('./model-session.cjs');
const {modelVault} = require('./model-vault.cjs');

const personaFile = path.join(__dirname, '爱丽丝-人格卡.md');
const mime = new Map([['.html','text/html; charset=utf-8'],['.js','text/javascript; charset=utf-8'],['.png','image/png'],['.jpg','image/jpeg']]);
const assets = new Set(['index.html','model-client.js','sensei-4x.png',...[34,51,68,102].map(n => 'avatar-detail/arisu-' + n + '.png'),...Object.keys(expressions).map(id => 'expressions/' + id + '.jpg')]);
const fail = (message) => Object.assign(new Error(message), { display: true });

async function loadPersona() {
  const text = await fs.readFile(personaFile, 'utf8').catch(() => '');
  if (!text.trim()) throw fail('无法读取爱丽丝人格卡，请检查试用目录中的爱丽丝-人格卡.md。');
  return text.trim();
}

function endpoint(raw) {
  let url;
  try { url = new URL(raw); } catch { throw fail('API 地址格式不正确。'); }
  const local = ['localhost','127.0.0.1','[::1]'].includes(url.hostname);
  if (!(url.protocol === 'https:' || (local && url.protocol === 'http:')) ||
      url.username || url.password || url.search || url.hash) {
    throw fail('请输入 HTTPS 地址。本机模型可使用 HTTP。地址中不要包含密钥或查询参数。');
  }
  const prefix = url.pathname.replace(/\/+$/, '');
  url.pathname = prefix.endsWith('/chat/completions') ? prefix : (prefix || '/v1') + '/chat/completions';
  return url;
}

async function readBody(req, limit = 128_000) {
  const chunks = [];
  let size = 0;
  for await (const chunk of req) {
    size += chunk.length;
    if (size > limit) throw fail('请求太长，请新建对话后再试。');
    chunks.push(chunk);
  }
  try { return JSON.parse(Buffer.concat(chunks).toString('utf8')); }
  catch { throw fail('请求格式不正确。'); }
}

function userContent(text, images, maxText) {
  if (typeof text !== 'string' || text.length > maxText ||
      (images !== undefined && (!Array.isArray(images) || images.length > 3))) {
    throw fail('消息格式不正确，每条最多附三张图片。');
  }
  if (!images?.length) return text;
  return [
    ...(text.trim() ? [{type:'text',text}] : []),
    ...images.map(url => {
      const mime = typeof url === 'string' && /^data:image\/(png|jpeg|webp);base64,/.exec(url);
      const base64 = mime && url.slice(mime[0].length);
      if (!base64 || base64.length > 1_398_104 || base64.length % 4 || /[^A-Za-z0-9+/=]/.test(base64)) {
        throw fail('图片格式不正确，或大小超过 1 MB。');
      }
      const data = Buffer.from(base64,'base64');
      const magic = mime[1] === 'png' ? data.subarray(0,8).equals(Buffer.from('89504e470d0a1a0a','hex'))
        : mime[1] === 'jpeg' ? data.subarray(0,3).equals(Buffer.from('ffd8ff','hex'))
        : data.toString('ascii',0,4) === 'RIFF' && data.toString('ascii',8,12) === 'WEBP';
      if (!magic || data.length > 1_048_576 || data.toString('base64') !== base64) {
        throw fail('图片格式不正确，或大小超过 1 MB。');
      }
      return {type:'image_url',image_url:{url}};
    }),
  ];
}

function resolveSettings(settings, previous) {
  const {url,model,key,keepKey} = settings ?? {};
  if (typeof url !== 'string' || url.length > 2048 ||
      typeof model !== 'string' || !model.trim() || model.length > 200 ||
      typeof key !== 'string' || !/^[\x21-\x7e]{0,1024}$/.test(key)) {
    throw fail('请检查 API 地址、模型 ID 和密钥。');
  }
  const target = endpoint(url.trim());
  const reuse = keepKey === true && !key && previous && endpoint(previous.url).href === target.href;
  return {url:url.trim(),model:model.trim(),key:reuse ? previous.key : key};
}

function apiError(status) {
  if (status === 401 || status === 403) return '密钥无效，或没有访问该模型的权限。';
  if (status === 404) return '没有找到聊天接口或模型。请检查 API 地址和模型 ID。';
  if (status === 429) return '请求受限。请检查服务余额或稍后再试。';
  if (status >= 300 && status < 400) return '接口返回了重定向。请直接填写最终 API 地址。';
  return '模型服务返回 HTTP ' + status + '。请检查模型名和服务状态。';
}

async function complete(req, res, test, sessions) {
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 90000);
  res.on('close', () => controller.abort());
  let total = 0;
  let outputStarted = false;
  let upstream;
  const emit = async (message) => {
    if (res.destroyed) return;
    if (!res.write(JSON.stringify(message) + '\n')) await once(res, 'drain', {signal:controller.signal});
  };
  const expression = makeExpressionStream(emit);
  let canUseStickers = false;
  let parseStickers = false;
  const delta = async (value) => {
    if (typeof value !== 'string' || !value) return;
    total += value.length;
    if (total > 32_000) throw fail('模型回复太长，已停止接收。');
    if (parseStickers) await expression.append(value);
    else if (!test) await emit({delta:value});
  };
  try {
    // Seven user messages (six previous turns plus the current one), up to three images each.
    const { settings, history, message, images, stickers } = await readBody(req,test ? 128_000 : 32*1024*1024) ?? {};
    const previous = sessions.lookup(req);
    const config = settings ? resolveSettings(settings,previous) : previous;
    if (!config) throw fail('本机服务的模型配置已失效，请重新启用模型。');
    const {url,model,key} = config;
    canUseStickers = !test && stickers === true;
    parseStickers = !test && typeof stickers === 'boolean';
    const current = !test && userContent(message,images,2000);
    if (!test && typeof current === 'string' && !current.trim()) throw fail('请输入消息或添加图片。');
    const recent = test || !Array.isArray(history) ? [] : history.slice(-12).map(item => {
      if (!item || !['user','assistant'].includes(item.role) ||
          typeof item.content !== 'string' || item.content.length > 4000 ||
          (item.role === 'assistant' && item.images !== undefined)) throw fail('对话内容格式不正确。');
      return {role:item.role,content:userContent(item.content,item.images,4000)};
    });
    const hasImages = Array.isArray(current) || recent.some(item => Array.isArray(item.content));
    const target = endpoint(url.trim());
    const messages = test ? [{role:'user',content:'请只回复“连接成功”四个字。'}] : [
      {role:'system',content:(await loadPersona()) + (canUseStickers ? '\n\n' + guide : '')},
      ...recent,
      {role:'user',content:current},
    ];
    upstream = await fetch(target, {
      method:'POST', redirect:'manual', signal:controller.signal,
      headers:{'Content-Type':'application/json',Accept:'text/event-stream, application/json',...(key ? {Authorization:'Bearer ' + key} : {})},
      body:JSON.stringify({model:model.trim(),messages,stream:true}),
    });
    if (!upstream.ok) {
      const hint = hasImages && [400,415,422].includes(upstream.status) ? ' 请确认当前模型支持图片输入。' : '';
      throw fail(apiError(upstream.status) + hint);
    }
    if (!test && settings) sessions.remember(req,res,config);
    res.setHeader('Content-Type','application/x-ndjson; charset=utf-8');
    res.flushHeaders();
    outputStarted = true;

    const contentType = upstream.headers.get('content-type') || '';
    if (contentType.includes('text/event-stream')) {
      const decoder = new TextDecoder();
      const reader = upstream.body.getReader();
      let buffer = '', lines = [], done = false, finished = false;
      const event = async () => {
        const payload = lines.join('\n');
        lines = [];
        if (!payload) return;
        if (payload.trim() === '[DONE]') { done = true; return; }
        let item;
        try { item = JSON.parse(payload); } catch { throw fail('服务返回了无法读取的聊天数据。'); }
        if (item.error) throw fail('模型服务中断了回复。请检查模型或服务额度。');
        if (item.choices?.[0]?.finish_reason) finished = true;
        await delta(item.choices?.[0]?.delta?.content);
      };
      try {
        while (!done) {
          const part = await reader.read();
          buffer += part.done ? decoder.decode() + '\n\n' : decoder.decode(part.value,{stream:true});
          if (buffer.length + lines.reduce((n,line) => n + line.length,0) > 524_288) throw fail('服务返回的数据过长。');
          let index;
          while (!done && (index = buffer.indexOf('\n')) >= 0) {
            const line = buffer.slice(0,index).replace(/\r$/,'');
            buffer = buffer.slice(index + 1);
            if (!line) await event();
            else if (line.startsWith('data:')) lines.push(line.slice(5).replace(/^ /,''));
          }
          if (part.done) break;
        }
      } finally { reader.cancel().catch(() => {}); }
      if (!done && !finished) throw fail('连接中断，回复可能不完整。');
    } else if (contentType.includes('json')) {
      const chunks = [];
      let bytes = 0;
      for await (const chunk of upstream.body) {
        bytes += chunk.length;
        if (bytes > 524_288) throw fail('服务返回的数据过长。');
        chunks.push(chunk);
      }
      const data = JSON.parse(Buffer.concat(chunks).toString('utf8'));
      await delta(data.choices?.[0]?.message?.content);
    } else {
      throw fail('接口没有返回聊天数据，请确认它支持 Chat Completions。');
    }
    if (!total) throw fail('模型没有返回文字。请确认选的是支持文字聊天的模型。');
    const decoration = parseStickers ? await expression.finish() : {};
    if (parseStickers && !decoration.hasText) throw fail('模型没有返回文字。');
    const sticker = canUseStickers && decoration.sticker;
    await emit({done:true,sticker:sticker ? {id:sticker,label:expressions[sticker]} : undefined});
    res.end();
  } catch (error) {
    controller.abort();
    if (res.destroyed) return;
    const message = error.display ? error.message : error.name === 'AbortError'
      ? '等待模型超时，请稍后再试。' : '无法读取模型回复，请检查地址或网络。';
    if (!outputStarted) {
      res.statusCode = 400;
      res.setHeader('Content-Type','application/x-ndjson; charset=utf-8');
    }
    res.end(JSON.stringify({error:message}) + '\n');
  } finally {
    clearTimeout(timeout);
    if (upstream?.body && !upstream.body.locked) upstream.body.cancel().catch(() => {});
  }
}

function createServer({profile} = {}) {
  let sessions;
  const server = http.createServer(async (req,res) => {
    const expected = '127.0.0.1:' + server.address()?.port;
    res.setHeader('Cache-Control','no-store');
    res.setHeader('X-Content-Type-Options','nosniff');
    res.setHeader('X-Frame-Options','DENY');
    res.setHeader('Referrer-Policy','no-referrer');
    res.setHeader('Content-Security-Policy',"default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'");
    if (req.headers.host !== expected) { res.writeHead(403).end(); return; }
    if (req.method === 'POST' && ['/api/chat','/api/test','/api/session'].includes(req.url)) {
      if (req.headers.origin !== 'http://' + expected || req.headers['x-momotalk'] !== '1' ||
          req.headers['content-type'] !== 'application/json') { res.writeHead(403).end(); return; }
      try {
        const port = server.address().port;
        sessions ??= modelSessions(port,modelVault(profile,port));
      } catch {
        const type = req.url === '/api/session' ? 'application/json' : 'application/x-ndjson';
        res.writeHead(500,{'Content-Type':type + '; charset=utf-8'});
        res.end(JSON.stringify({error:'无法读取本机加密的模型设置。'}) + '\n');
        return;
      }
      if (req.url !== '/api/session') {
        await complete(req,res,req.url === '/api/test',sessions);
        return;
      }
      res.setHeader('Content-Type','application/json; charset=utf-8');
      try {
        const {action,settings} = await readBody(req) ?? {};
        if (action === 'clear') sessions.clear(req,res);
        else if (action === 'save') {
          const config = resolveSettings(settings,sessions.lookup(req));
          res.end(JSON.stringify({model:sessions.remember(req,res,config)}));
          return;
        } else if (action !== 'status') throw fail('请求格式不正确。');
        res.end(JSON.stringify({model:sessions.status(req)}));
      } catch (error) {
        res.writeHead(400).end(JSON.stringify({error:error.display ? error.message : '无法读取本机会话。'}));
      }
      return;
    }
    const name = req.url === '/' ? 'index.html' : req.url?.slice(1);
    if (req.method !== 'GET' || !assets.has(name)) { res.writeHead(404).end(); return; }
    try {
      const data = await fs.readFile(path.join(__dirname,name));
      res.writeHead(200,{'Content-Type':mime.get(path.extname(name))}).end(data);
    } catch { res.writeHead(404).end(); }
  });
  return server;
}

if (require.main === module) {
  const port = Number(process.env.ARISU_CHAT_PORT || 0);
  const server = createServer({profile:process.env.ARISU_CHAT_PROFILE});
  const open = process.argv.includes('--open') && process.platform === 'win32';
  server.once('error', async error => {
    if (open && port && error.code === 'EADDRINUSE') {
      const url = 'http://127.0.0.1:' + port + '/';
      try {
        const existing = await fetch(url,{redirect:'error',signal:AbortSignal.timeout(1800)});
        const type = existing.headers.get('content-type');
        if (existing.ok && type?.includes('text/html') && (await existing.text()).includes('id="task-memory"')) {
          execFile('explorer.exe',[url],() => {});
          return;
        }
      } catch {}
    }
    console.error(error.message);
    process.exitCode = 1;
  });
  server.listen(port,'127.0.0.1', () => {
    const url = 'http://127.0.0.1:' + server.address().port + '/';
    console.log(url);
    if (open) {
      execFile('explorer.exe',[url],() => {});
    }
  });
}
module.exports = {createServer};
