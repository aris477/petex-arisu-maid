"""Compile the approved C2 text breaks and icon into local build inputs."""
from pathlib import Path
import json
from PIL import Image, ImageFilter

base = Path(__file__).resolve().parent
out = base / 'work'
out.mkdir(exist_ok=True)
scenes = json.loads((base/'lines.json').read_text('utf8'))
names = '拎起 摸头 轻点 致意 张望 犯困 惊醒 坐下 小跑 打扫 小表演 庆祝 叉腰 闲聊 时间问候 散步 来回掉头'.split()
assert [s['name'] for s in scenes] == names
assert [len(s['lines']) for s in scenes] == [1]+[5]*16

def split(t):
    if t.endswith('......'):return t.replace('有习惯','有\n习惯')
    if len(t)<=12:return t
    candidates = [k for k in range(1,len(t)) if t[k] not in '！？。～，、…！,.♪' and not all('A'<=c<='Z' for c in t[k-1:k+1])]
    i = min(candidates,key=lambda k:abs(k-len(t)/2)-(3 if t[k-1] in '！？。～，、…' else 0))
    return t[:i]+'\n'+t[i:]

records = []
for s in scenes:
    lines = [split(t) for t in s['lines']]
    assert [t.replace('\n','') for t in lines] == s['lines']
    records.append('        new string[]{'+','.join(json.dumps(t,ensure_ascii=False) for t in lines)+'}, // '+s['name'])
(out/'Lines.g.cs').write_text('// Generated from the standalone speech preview.\nsealed partial class Pet {\n    static readonly string[][] phrases={\n'+'\n'.join(records)+'\n    };\n}\n','utf8')

# Same padding, seven-pixel light contour and -30deg CSS tilt as V2.2.
raw = Image.open(base/'headband.png')
art = Image.new('RGBA',(328,328))
art.alpha_composite(raw,(15,15))
edge = Image.new('RGBA',art.size,'#f2f7ff')
edge.putalpha(art.getchannel('A').filter(ImageFilter.MaxFilter(15)))
edge.alpha_composite(art)
edge.rotate(30,Image.Resampling.BICUBIC,expand=True).resize((240,240),Image.Resampling.LANCZOS).save(out/'Band.png')
