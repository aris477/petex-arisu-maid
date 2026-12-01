const expressions = require('./expressions.json');
const marker = '[[表情:';
const guide = `通常只输出文字。只有这次回复确实有明显而贴切的表情时，可以在文字之后另起一行加一个表情标记，例如 ${marker}03]]。以下是可用编号：${Object.entries(expressions).map(([id,label]) => id + ' ' + label).join('；')}。不确定时不附表情。不要用表情替代文字，不要解释标记或添加多个。`;

function makeExpressionStream(emit) {
  let tail = '', tag = '', tagging = false, hasText = false;
  const write = async value => {
    if (!value) return;
    if (value.trim()) hasText = true;
    await emit({delta:value});
  };
  return {
    async append(part) {
      if (tagging) { tag += part; return; }
      tail += part;
      const position = tail.indexOf(marker);
      if (position >= 0) {
        const body = tail.slice(0, position).trimEnd();
        tag = tail.slice(position + marker.length);
        tagging = true;
        tail = '';
        await write(body);
        return;
      }
      // Retain just enough trailing text to recognize a marker split across network chunks.
      let n = Math.min(marker.length - 1, tail.length);
      while (n && !marker.startsWith(tail.slice(-n))) n--;
      const split = tail.slice(0, tail.length - n).trimEnd().length;
      const body = tail.slice(0,split);
      tail = tail.slice(split);
      await write(body);
    },
    async finish() {
      if (!tagging) await write(tail.trimEnd());
      const id = /^(\d{2})\]\]/.exec(tag)?.[1];
      return {hasText, sticker:hasText && Object.hasOwn(expressions,id) ? id : undefined};
    },
  };
}
module.exports = {expressions,guide,makeExpressionStream};
