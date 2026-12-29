"""Assemble BluePet from a clean Petex Windows runtime and the nine licensed local stage packs."""
import argparse,hashlib,json,shutil,subprocess
from pathlib import Path
root=Path(__file__).resolve().parents[1]
ap=argparse.ArgumentParser()
ap.add_argument('baseline',type=Path,help='Extracted v2.x portable runtime (Petex.exe)')
ap.add_argument('packs',type=Path,help='Directory containing the nine stage/*.pak files')
ap.add_argument('output',type=Path,help='A new output directory')
ap.add_argument('--qa',action='store_true',help='Instrument an isolated test copy only')
args=ap.parse_args()
out=args.output.resolve()
if out.exists():ap.error('Output directory already exists')
assets=json.loads((root/'native/assets.json').read_text('utf8'))
if len(assets)!=9:ap.error('Expected nine image packs')
for name,expected in assets.items():
    if Path(name).name!=name or not name.endswith('.pak'):ap.error('Unexpected path')
    with (args.packs/name).open('rb') as fp:
        if hashlib.file_digest(fp,'sha256').hexdigest()!=expected:ap.error('Asset mismatch: '+name)
subprocess.run(['pwsh','-NoProfile','-File',root/'native/build.ps1'],check=True)
subprocess.run(['node',root/'scripts/package-windows.cjs',args.baseline,out]+(['--qa'] if args.qa else []),check=True)
(out/'stage').mkdir()
shutil.copyfile(root/'native/work/ArisStage.exe',out/'stage/ArisStage.exe')
for name in assets:shutil.copyfile(args.packs/name,out/'stage'/name)
shutil.copyfile(root/'docs/使用说明.txt',out/'使用说明.txt')
if args.qa:
    (out/'data/stage').mkdir()
    (out/'data/stage/settings.ini').write_text('size=344\nactivity=0\ngreet=0\njogSpeed=70\n','utf8')
