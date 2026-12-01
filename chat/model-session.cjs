const { randomBytes } = require('node:crypto');

function modelSessions(port, vault) {
  const configs = new Map(vault?.load());
  const name = 'momo_session_' + port;
  const cookieId = req => req.headers.cookie?.split(';').map(s => s.trim())
    .find(s => s.startsWith(name + '='))?.slice(name.length + 1);
  const lookup = req => configs.get(cookieId(req));
  const publicFields = value => ({url:value.url,model:value.model,hasKey:Boolean(value.key)});
  const commit = next => {
    vault?.save([...next]);
    configs.clear();
    for (const entry of next) configs.set(...entry);
  };
  return {
    lookup,
    remember(req,res,value) {
      let id = cookieId(req);
      const next = new Map(configs);
      if (!next.has(id)) {
        if (next.size >= 64) next.delete(next.keys().next().value);
        id = randomBytes(32).toString('hex');
      }
      next.set(id,value);
      commit(next);
      if (vault || id !== cookieId(req)) {
        res.setHeader('Set-Cookie', name + '=' + id + '; Path=/api/; HttpOnly; SameSite=Strict' +
          (vault ? '; Max-Age=31536000' : ''));
      }
      return publicFields(value);
    },
    status(req) {
      const value = lookup(req);
      return value ? publicFields(value) : null;
    },
    clear(req,res) {
      const next = new Map(configs);
      if (next.delete(cookieId(req))) commit(next);
      res.setHeader('Set-Cookie', name + '=; Max-Age=0; Path=/api/; HttpOnly; SameSite=Strict');
    },
  };
}
module.exports = {modelSessions};
