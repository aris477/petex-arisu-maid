"""Exercise a fresh --qa build, never a live installation."""
from pathlib import Path
import os,subprocess,json,sys
qa=Path(sys.argv[1]).resolve()
if not (qa/'data/stage/settings.ini').is_file() or (qa/'data/mode.json').exists() or b'--resume-test' not in (qa/'resources/app.asar').read_bytes():raise SystemExit('Use a fresh --qa build')
env=dict(os.environ,PEDEX_CODEX_HOME=str(qa/'fake-codex'))
for name,args in [('qa',[]),('resume',['--resume-test'])]:
    subprocess.run([str(qa/'BluePet.exe'),'--hidden',*args],cwd=qa,env=env,creationflags=subprocess.CREATE_NO_WINDOW,check=True,timeout=85)
    result=json.loads((qa/(name+'.json')).read_text(encoding='utf8'))
    print(name,result[-1],flush=True)
    if result[-1]!='PASS':raise SystemExit(1)
