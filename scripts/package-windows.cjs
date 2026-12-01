const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const {createHash}=require('node:crypto');

const [baseline,output]=process.argv.slice(2).map(v=>path.resolve(v));
assert(baseline&&output&&!fs.existsSync(output),'Specify the extracted Windows v2.1.0 release and an unused output directory.');
const source=path.resolve(__dirname,'..');
const chat=path.join(source,'chat');
const sha=b=>createHash('sha256').update(b).digest('hex');
const archive=fs.readFileSync(path.join(baseline,'resources/app.asar'));
const originalHeader=archive.subarray(16,16+archive.readUInt32LE(12));
const header=JSON.parse(originalHeader);
const archiveStart=8+archive.readUInt32LE(4);
const contents=new Map();
function collect(node,prefix=''){
  for(const [name,entry] of Object.entries(node.files)){
    const file=prefix+name;
    if(entry.files)collect(entry,file+'/');
    else if(!entry.unpacked&&entry.offset!==undefined){
      const start=archiveStart+Number(entry.offset);
      contents.set(file,archive.subarray(start,start+entry.size));
    }
  }
}
collect(header);
for(const entry of fs.readdirSync(path.join(source,'app'),{recursive:true,withFileTypes:true})){
  if(!entry.isFile())continue;
  const file=path.join(entry.parentPath,entry.name);
  contents.set(path.relative(source,file).replaceAll('\\','/'),fs.readFileSync(file));
}
for(const file of ['package.json','LICENSE','NOTICE','PRIVACY.md']){
  contents.set(file,fs.readFileSync(path.join(source,file)));
}
assert(contents.has('app/assets/wheel/tray-arisu.png'),'Generate the wheel icons first.');
let offset=0;
for(const [file,bytes] of contents){
  const parts=file.split('/');
  const filename=parts.pop();
  let scope=header;
  for(const dir of parts)scope=scope.files[dir]??={files:{}};
  const previous=scope.files[filename];
  const blockSize=previous?.integrity?.blockSize||4194304;
  const blocks=[];
  for(let start=0;start<bytes.length;start+=blockSize)blocks.push(sha(bytes.subarray(start,start+blockSize)));
  if(!bytes.length)blocks.push(sha(bytes));
  scope.files[filename]={...previous,offset:String(offset),size:bytes.length,
    integrity:{algorithm:'SHA256',hash:sha(bytes),blockSize,blocks}};
  offset+=bytes.length;
}
const newHeader=Buffer.from(JSON.stringify(header));
const pad=Buffer.alloc((4-newHeader.length%4)%4);
const lead=Buffer.alloc(16);
[4,8+newHeader.length+pad.length,4+newHeader.length+pad.length,newHeader.length]
  .forEach((value,i)=>lead.writeUInt32LE(value,i*4));
const exe=fs.readFileSync(path.join(baseline,'Petex.exe'));
const oldHash=sha(originalHeader),newHash=sha(newHeader),hashPosition=exe.indexOf(oldHash);
assert(hashPosition>=0&&exe.indexOf(oldHash,hashPosition+1)<0,'Baseline EXE does not match its ASAR.');
exe.write(newHash,hashPosition,64,'ascii');

function write(file,bytes){
  const name=path.join(output,file);
  fs.mkdirSync(path.dirname(name),{recursive:true});
  fs.writeFileSync(name,bytes);
}
function copy(file,root=baseline,dest=file){
  fs.cpSync(path.join(root,file),path.join(output,dest),{recursive:true,errorOnExist:true,force:false});
}
write('resources/app.asar',Buffer.concat([lead,newHeader,pad,...contents.values()]));
write('Petex.exe',exe);
for(const entry of fs.readdirSync(baseline)){
  if(!['resources','data','Petex.exe','Start-Petex-Aris.cmd','Start-Petex-Aris.vbs','README.md','LICENSE','NOTICE','PRIVACY.md','CHANGELOG.md'].includes(entry))copy(entry);
}
copy('resources/app.asar.unpacked');
const petId='8a87ef6b-0a63-428c-af2a-a30448d753af';
copy('pets/arisu-maid-hd-2x',source,'data/pets/'+petId);
for(const file of ['LICENSE','NOTICE','PRIVACY.md','CHANGELOG.md'])copy(file,source);
for(const file of ['Start-Petex-Aris.cmd','Start-Petex-Aris.vbs'])copy('companion/'+file,source,file);
copy('docs/v2.2.0.md',source,'README.md');
write('data/settings.json',JSON.stringify({petId,size:240,language:'zh-Hans',launchAtLogin:false,shortcut:false,hideBuiltinMiso:true},null,2)+'\n');
const expressions=Object.keys(JSON.parse(fs.readFileSync(path.join(chat,'expressions.json'))));
for(const file of ['index.html','model-server.cjs','model-client.js','model-session.cjs','model-vault.cjs','expressions.cjs',
  'expressions.json','爱丽丝-人格卡.md','sensei-4x.png',...[34,51,68,102].map(n=>'avatar-detail/arisu-'+n+'.png'),
  ...expressions.map(id=>'expressions/'+id+'.jpg')]){
  copy(file,chat,'chat/'+file);
}
console.log(JSON.stringify({headerSHA256:newHash,asarFiles:contents.size,expressionCount:expressions.length},null,2));
