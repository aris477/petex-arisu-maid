const fs = require('node:fs/promises');
const path = require('node:path');
const crypto = require('node:crypto');
const AdmZip = require('adm-zip');
const sharp = require('sharp');
const {SIDES:EDGE_SIDES}=require('./renderer/edge-config.js');
const {languages} = require('./locales.js');
const {MAX_PET_SIZE,normalizeExtras} = require('./preferences.cjs');
const {CLICK_ACTIONS, normalizeActionWeights} = require('./renderer/random-action-weights.mjs');
const {HEART_ATLAS,HEART_FILENAME} = require('./renderer/heart-action.mjs');
const {PLAY_GAME_ATLAS,PLAY_GAME_FILENAME} = require('./renderer/play-game-action.mjs');

const MAX_IMAGE = 32 * 1024 * 1024;
const MAX_MANIFEST = 64 * 1024;
const MAX_BACKUP = 256 * 1024 * 1024;
const DEFAULTS = Object.freeze({ petId: 'miso', clickAction: 'waving', size: 160, alwaysOnTop: true, motion: true, randomAnimations: true, randomActionBubbles: true, behaviour: 'calm', followCursor: true, launchAtLogin: false, visible: true, hideFullscreen: false, snapEdges: true, edgeCling: true, edgeAutoPeek: true, edgePeekEvery: 0, edgeStayEvery: 720000, shortcut: true, language: 'auto', position: null });
const BUILTIN = Object.freeze({ id: 'miso', displayName: 'Miso', description: 'Built-in cat.', builtin: true, spriteVersionNumber: 2 });
function normalizeSettings(input = {}) {
  const behaviour = ['quiet','calm','playful'].includes(input.behaviour) ? input.behaviour : input.randomAnimations === false ? 'quiet' : 'calm';
  return {
    petId: typeof input.petId === 'string' ? input.petId : DEFAULTS.petId, clickAction: input.clickAction==='random'||CLICK_ACTIONS.includes(input.clickAction) ? input.clickAction : DEFAULTS.clickAction,
    hideBuiltinMiso: input.hideBuiltinMiso === true,
    size: Number.isFinite(input.size) ? Math.max(48, Math.min(MAX_PET_SIZE, Math.round(input.size))) : DEFAULTS.size,
    ...Object.fromEntries(['alwaysOnTop', 'motion', 'randomActionBubbles', 'followCursor', 'launchAtLogin', 'visible', 'hideFullscreen', 'snapEdges', 'edgeCling', 'edgeAutoPeek', 'shortcut'].map(k => [k, typeof input[k] === 'boolean' ? input[k] : DEFAULTS[k]])),
    // 0 = off; otherwise a period in ms for her to peek out on her own.
    edgePeekEvery: Number.isFinite(input.edgePeekEvery) ? Math.max(0, Math.min(120000, Math.round(input.edgePeekEvery))) : DEFAULTS.edgePeekEvery,
    edgeStayEvery: Number.isFinite(input.edgeStayEvery) ? (input.edgeStayEvery<=0?0:Math.max(60000,Math.min(7200000,Math.round(input.edgeStayEvery/60000)*60000))) : DEFAULTS.edgeStayEvery,
    behaviour, randomAnimations: behaviour !== 'quiet' && input.randomAnimations !== false,
    randomActionWeights: normalizeActionWeights(input.randomActionWeights),
    language: input.language === 'auto' || Object.hasOwn(languages,input.language) ? input.language : 'auto',
    position: input.position && Number.isFinite(input.position.x) && Number.isFinite(input.position.y) ? {x: Math.round(input.position.x), y: Math.round(input.position.y)} : null,
    ...normalizeExtras(input),
  };
}
function safeRelative(value) {
  if (typeof value !== 'string' || !value || value.includes('\\') || value.includes('\0') || value.includes(':') || value.startsWith('/') || value.split('/').some(p => p === '..' || p === '.')) throw new Error('The pet contains an unsafe file path.');
  return value;
}
function parseManifest(data) {
  if (data.length > MAX_MANIFEST) throw new Error('The pet.json file is too large.');
  let manifest;
  try { manifest = JSON.parse(data.toString('utf8')); } catch { throw new Error('pet.json is not valid JSON.'); }
  if (!manifest || typeof manifest !== 'object' || Array.isArray(manifest)) throw new Error('pet.json must contain a pet object.');
  const spriteVersionNumber = manifest.spriteVersionNumber ?? 1;
  if (![1, 2].includes(spriteVersionNumber)) throw new Error('This pet uses an unsupported sprite version. BluePet supports versions 1 and 2.');
  return { displayName: String(manifest.displayName || manifest.name || manifest.id || 'Imported pet').slice(0, 80), description: String(manifest.description || 'Imported from a Codex pet.').slice(0, 300), spriteVersionNumber, spritesheetPath: safeRelative(manifest.spritesheetPath || 'spritesheet.webp') };
}
async function validateSprite(bytes, version) {
  if (bytes.length > MAX_IMAGE) throw new Error('The sprite sheet must be smaller than 32 MB.');
  let size;
  try { size = await sharp(bytes, {limitInputPixels: 3072 * 4576}).metadata(); } catch { throw new Error('The sprite sheet is not a readable PNG or WebP image.'); }
  if (!['png', 'webp'].includes(size.format)) throw new Error('Use a PNG or WebP sprite sheet.');
  const rows = version === 2 ? 11 : 9;
  const sc = size.width === 3072 ? 2 : 1; if (size.width !== 1536 * sc || size.height !== rows * 208 * sc) throw new Error(`This pet needs a 1536 × ${rows * 208} sprite sheet (8 × ${rows} frames).`);
  if ((size.pages || 1) > 1) throw new Error('Use a static sprite atlas, not an animated image.');
  try { await sharp(bytes, {limitInputPixels: 3072 * 4576}).raw().toBuffer(); } catch { throw new Error('The sprite sheet is damaged and could not be decoded.'); }
  return size.format;
}
async function readBounded(file, limit) {
  const stat = await fs.stat(file);
  if (!stat.isFile() || stat.size > limit) throw new Error(`The selected file is too large or is not a regular file.`);
  return fs.readFile(file);
}
async function readFolder(manifestPath) {
  const root = await fs.realpath(path.dirname(manifestPath));
  const manifest = parseManifest(await readBounded(manifestPath, MAX_MANIFEST));
  const spritePath = await fs.realpath(path.join(root, manifest.spritesheetPath));
  const relative = path.relative(root, spritePath);
  if (relative.startsWith('..') || path.isAbsolute(relative)) throw new Error('The sprite sheet must be inside the pet folder.');
  return { manifest, bytes: await readBounded(spritePath, MAX_IMAGE) };
}
async function readPackage(input) {
  const stat = await fs.stat(input);
  if (stat.isDirectory()) return readFolder(path.join(input, 'pet.json'));
  const ext = path.extname(input).toLowerCase();
  if (ext === '.json') return readFolder(input);
  if (ext === '.zip') {
    const zip = new AdmZip(await readBounded(input, MAX_IMAGE + 1024 * 1024));
    const entries = zip.getEntries().filter(e => !e.entryName.startsWith('__MACOSX/'));
    if (entries.length > 200) throw new Error('This archive contains too many files. Import one pet at a time.');
    for (const entry of entries) safeRelative(entry.entryName.replace(/\/$/, ''));
    const manifests = entries.filter(e => !e.isDirectory && path.posix.basename(e.entryName) === 'pet.json');
    if (manifests.length !== 1) throw new Error('The ZIP must contain exactly one pet.json file.');
    if (manifests[0].header.size > MAX_MANIFEST) throw new Error('The pet.json file is too large.');
    const manifest = parseManifest(manifests[0].getData());
    const spriteName = path.posix.join(path.posix.dirname(manifests[0].entryName), manifest.spritesheetPath);
    const matches = entries.filter(e => e.entryName === spriteName && !e.isDirectory);
    if (matches.length !== 1) throw new Error('The ZIP is missing its sprite sheet or contains duplicate files.');
    if (matches[0].header.size > MAX_IMAGE) throw new Error('The sprite sheet must be smaller than 32 MB.');
    return {manifest, bytes: matches[0].getData()};
  }
  if (['.png', '.webp'].includes(ext)) {
    const bytes = await readBounded(input, MAX_IMAGE);
    let size;
    try { size = await sharp(bytes, {limitInputPixels: 3072 * 4576}).metadata(); } catch { throw new Error('The selected image could not be read.'); }
    return {manifest: {displayName: path.basename(input, ext).replace(/[-_]/g, ' ').slice(0, 80), description: 'Imported sprite sheet.', spriteVersionNumber: (size.height === 2288 || size.height === 4576) ? 2 : 1}, bytes};
  }
  throw new Error('Choose a pet folder, pet.json, ZIP, or PNG / WebP sprite sheet.');
}
class Library {
  constructor(root) { this.root = root; this.petsPath = path.join(root, 'pets'); }
  async init() { await fs.mkdir(this.petsPath, {recursive: true}); }
  async settings() {
    try { return normalizeSettings(JSON.parse(await fs.readFile(path.join(this.root, 'settings.json'), 'utf8'))); } catch { return normalizeSettings(); }
  }
  async saveSettings(settings) {
    const file = path.join(this.root, 'settings.json');
    await fs.writeFile(`${file}.tmp`, JSON.stringify(normalizeSettings(settings), null, 2));
    await fs.rename(`${file}.tmp`, file);
  }
  async list({hideBuiltinMiso=false}={}) {
    const pets = [{...BUILTIN}];
    for (const entry of await fs.readdir(this.petsPath, {withFileTypes: true})) {
      if (!entry.isDirectory() || !/^[a-f0-9-]{36}$/.test(entry.name)) continue;
      try {
        const data = JSON.parse(await fs.readFile(path.join(this.petsPath, entry.name, 'pet.json'), 'utf8'));
        const manifest = parseManifest(Buffer.from(JSON.stringify(data)));
        const sprite = await fs.realpath(path.join(this.petsPath, entry.name, manifest.spritesheetPath));
        const root = await fs.realpath(path.join(this.petsPath, entry.name));
        if (path.dirname(sprite) !== root) continue;
        // Optional cling atlas: 8 columns, 4 rows per direction, 384 × 512 cells.
        let edgeUrl, edgeSides;
        if (data.edge) {
          const name = String(data.edge.spritesheetPath || 'edge.webp');
          const sides = Array.isArray(data.edge.sides) ? data.edge.sides.filter(s => ['left','right','top','bottom'].includes(s)) : [];
          if (sides.length) {
            try {
              const edgePath = await fs.realpath(path.join(this.petsPath, entry.name, name));
              if (path.dirname(edgePath) !== root) throw new Error('Cling atlas must remain inside the pet directory');
              const meta=await sharp(edgePath,{limitInputPixels:40000000}).metadata();
              const complete=sides.filter(side=>meta.width===3072&&meta.height<=8192&&meta.height%2048===0&&meta.height>=(EDGE_SIDES[side].block+1)*2048);
              if (path.dirname(edgePath) === root && complete.length) {
                edgeUrl = `pet-asset://library/${entry.name}/${name}`;
                edgeSides = complete;
              }
            } catch { /* Missing cling art only disables the effect. */ }
          }
        }
        let sadUrl;
        if (data.sadV15 === true) {
          try {
            const file = await fs.realpath(path.join(root, 'sad-v15.webp'));
            if (path.dirname(file) === root) {
              const meta = await sharp(file, {limitInputPixels: 3072*5824}).metadata();
              if (meta.width === 3072 && meta.height === 5824 && meta.hasAlpha)
                sadUrl = `pet-asset://library/${entry.name}/sad-v15.webp`;
            }
          } catch { /* The original sad animation remains available. */ }
        }
        let lookUrl;
        if (data.lookV4 === true) {
          try {
            const file = await fs.realpath(path.join(root, 'look-v4.webp'));
            if (path.dirname(file) === root) {
              const meta = await sharp(file, {limitInputPixels: 3072*6656}).metadata();
              if (meta.width === 3072 && meta.height === 6656 && meta.hasAlpha)
                lookUrl = `pet-asset://library/${entry.name}/look-v4.webp`;
            }
          } catch { /* Fall back to the main atlas. */ }
        }
        let waveUrl;
        if (data.reference2Wave === true) {
          try {
            const file = await fs.realpath(path.join(root, 'waving.webp'));
            if (path.dirname(file) === root) {
              const meta = await sharp(file, {limitInputPixels: 3072*5408}).metadata();
              if (meta.format === 'webp' && meta.width === 3072 && meta.height === 5408 && meta.hasAlpha && (meta.pages ?? 1) === 1)
                waveUrl = `pet-asset://library/${entry.name}/waving.webp`;
            }
          } catch { /* Fall back to the main atlas. */ }
        }
        const pettingV4 = data.pettingV4 === true;
        let pettingUrl;
        if (pettingV4) {
          try {
            const file = await fs.realpath(path.join(root, 'petting-v4.webp'));
            if (path.dirname(file) === root) {
              const meta = await sharp(file, {limitInputPixels: 3072*8320}).metadata();
              if (meta.format === 'webp' && meta.width === 3072 && meta.height === 8320 && meta.hasAlpha && (meta.pages ?? 1) === 1)
                pettingUrl = `pet-asset://library/${entry.name}/petting-v4.webp`;
            }
          } catch { /* Keep the stroke response if the optional atlas is missing. */ }
        }
        let cleaningUrl;
        if (data.cleaning10 === true) {
          try {
            const file = await fs.realpath(path.join(root, 'cleaning10.webp'));
            if (path.dirname(file) === root) {
              const meta = await sharp(file, {limitInputPixels: 4608*7488}).metadata();
              if (meta.format === 'webp' && meta.width === 4608 && meta.height === 7488 && meta.hasAlpha && (meta.pages ?? 1) === 1)
                cleaningUrl = `pet-asset://library/${entry.name}/cleaning10.webp`;
            }
          } catch { /* Omit the optional action if the file is unavailable. */ }
        }
        const standaloneAtlases={};
        for(const [flag,url,filename,atlas] of [
          ['heart','heartUrl',HEART_FILENAME,HEART_ATLAS],
          ['playGame','playGameUrl',PLAY_GAME_FILENAME,PLAY_GAME_ATLAS],
        ]){
          if(data[flag]!==true)continue;
          try{
            const file=await fs.realpath(path.join(root,filename));
            const {width,height,columns,frames}=atlas;
            const atlasWidth=width*columns,atlasHeight=height*Math.ceil(frames/columns);
            if(path.dirname(file)===root){
              const meta=await sharp(file,{limitInputPixels:atlasWidth*atlasHeight}).metadata();
              if(meta.format==='webp'&&meta.width===atlasWidth&&meta.height===atlasHeight&&meta.hasAlpha&&(meta.pages??1)===1)
                standaloneAtlases[url]=`pet-asset://library/${entry.name}/${filename}`;
            }
          }catch{ /* Omit the optional action if its atlas is unavailable. */ }
        }
        const mopAtlases={};
        for(const [direction,flag] of [['left','mopLeft'],['right','mopRight']]) {
          if(data[flag]!==true)continue;
          try {
            const name='mop-'+direction+'.webp';
            const file = await fs.realpath(path.join(root, name));
            if (path.dirname(file) === root) {
              const meta = await sharp(file, {limitInputPixels:3840*6240}).metadata();
              if(meta.format==='webp'&&meta.width===3840&&meta.height===6240&&meta.hasAlpha&&(meta.pages??1)===1)
                mopAtlases[flag+'Url']=`pet-asset://library/${entry.name}/${name}`;
            }
          } catch { /* Omit the action if the optional atlas is unavailable. */ }
        }
        pets.push({...manifest, id: entry.name, assetUrl: `pet-asset://library/${entry.name}/${manifest.spritesheetPath}`, fingerprint: data.fingerprint, ...(edgeUrl ? {edgeUrl, edgeSides} : {}), ...(sadUrl ? {sadUrl} : {}), ...(lookUrl ? {lookUrl} : {}), ...(waveUrl ? {waveUrl} : {}), ...(pettingV4 ? {pettingV4, pettingUrl} : {}), ...(cleaningUrl ? {cleaningUrl} : {}), ...standaloneAtlases, ...mopAtlases});
      } catch { /* A damaged entry must not prevent the rest of the library from loading. */ }
    }
    return hideBuiltinMiso && pets.length>1 ? pets.slice(1) : pets;
  }
  async import(input) {
    const {manifest, bytes} = await readPackage(input);
    return this.importSprite(manifest, bytes);
  }
  async importMany(input) {
    if (path.extname(input).toLowerCase() !== '.zip') return [await this.import(input)];
    const zip = new AdmZip(await readBounded(input, MAX_BACKUP));
    const marker = zip.getEntry('petex-library.json');
    if (!marker) return [await this.import(input)];
    const invalid = () => Object.assign(new Error('This is not a valid BluePet library backup.'), {key:'backupInvalid'});
    if (marker.header.size > MAX_MANIFEST) throw invalid();
    let backup;
    try { backup = JSON.parse(marker.getData().toString('utf8')); } catch { throw invalid(); }
    if (backup.format !== 'petex-library' || backup.version !== 1 || !Array.isArray(backup.pets) || !backup.pets.length || backup.pets.length > 100) throw invalid();
    const entries = zip.getEntries();
    if (entries.length > 500 || entries.reduce((sum,e)=>sum+e.header.size,0)>MAX_BACKUP) throw invalid();
    for (const entry of entries) safeRelative(entry.entryName.replace(/\/$/,''));
    const packages=[];
    const folders=new Set();
    for (const pet of backup.pets) {
      if (!/^pets\/pet-\d+$/.test(pet.folder) || folders.has(pet.folder)) throw invalid();
      folders.add(pet.folder);
      const manifests=entries.filter(e=>e.entryName===pet.folder+'/pet.json'&&!e.isDirectory);
      if (manifests.length!==1 || manifests[0].header.size>MAX_MANIFEST) throw invalid();
      const manifest=parseManifest(manifests[0].getData());
      const sprites=entries.filter(e=>e.entryName===pet.folder+'/'+manifest.spritesheetPath&&!e.isDirectory);
      if (sprites.length!==1 || sprites[0].header.size>MAX_IMAGE) throw invalid();
      const bytes=sprites[0].getData();
      await validateSprite(bytes,manifest.spriteVersionNumber);
      packages.push({manifest,bytes});
    }
    const results=[];
    for (const pet of packages) results.push(await this.importSprite(pet.manifest,pet.bytes));
    return results;
  }
  async exportBytes(id = null) {
    const selected=(await this.list()).filter(p=>!p.builtin && (id===null || p.id===id));
    if (!selected.length) throw Object.assign(new Error(id ? 'Miso is included with BluePet and does not need exporting.' : 'Import a pet before backing up your library.'),{key:id?'builtinExport':'backupEmpty'});
    const zip=new AdmZip(), folders=[];
    let total=0;
    for (const [index,pet] of selected.entries()) {
      const {manifest,bytes}=await readFolder(path.join(this.petsPath,pet.id,'pet.json'));
      await validateSprite(bytes,manifest.spriteVersionNumber);
      total+=bytes.length;
      if (total>MAX_BACKUP-1024*1024 || selected.length>100) throw Object.assign(new Error('The library is too large to export in one ZIP. Export pets individually.'),{key:'backupLarge'});
      const folder=id===null?`pets/pet-${index+1}/`:'';
      const data={displayName:manifest.displayName,description:manifest.description,spriteVersionNumber:manifest.spriteVersionNumber,spritesheetPath:manifest.spritesheetPath};
      zip.addFile(folder+'pet.json',Buffer.from(JSON.stringify(data,null,2)));
      zip.addFile(folder+manifest.spritesheetPath,bytes);
      folders.push({folder:folder.replace(/\/$/,'')});
    }
    if (id===null) zip.addFile('petex-library.json',Buffer.from(JSON.stringify({format:'petex-library',version:1,pets:folders},null,2)));
    return zip.toBuffer();
  }
  async importSprite(manifest, bytes) {
    manifest = parseManifest(Buffer.from(JSON.stringify(manifest)));
    const ext = await validateSprite(bytes, manifest.spriteVersionNumber);
    const fingerprint = crypto.createHash('sha256').update(bytes).digest('hex');
    const existing = (await this.list()).find(p => p.fingerprint === fingerprint);
    if (existing) return {pet: existing, duplicate: true};
    const id = crypto.randomUUID();
    const folder = path.join(this.petsPath, id);
    const pet = {...manifest, id, spritesheetPath: `spritesheet.${ext}`, fingerprint};
    try {
      await fs.mkdir(folder);
      await fs.writeFile(path.join(folder, pet.spritesheetPath), bytes);
      await fs.writeFile(path.join(folder, 'pet.json'), JSON.stringify(pet, null, 2));
    } catch (error) { await fs.rm(folder, {recursive: true, force: true}); throw error; }
    return {pet: {...pet, assetUrl: `pet-asset://library/${id}/${pet.spritesheetPath}`}, duplicate: false};
  }
  async remove(id) {
    if (!/^[a-f0-9-]{36}$/.test(id)) throw new Error('This pet cannot be removed.');
    await fs.rm(path.join(this.petsPath, id), {recursive: true, force: true});
  }
  async discover(codexHome) {
    const root = path.join(codexHome, 'pets');
    let entries;
    try { entries = await fs.readdir(root, {withFileTypes: true}); } catch { return []; }
    const candidates = [];
    for (const entry of entries) {
      if (!entry.isDirectory()) continue;
      try {
        const file = path.join(root, entry.name, 'pet.json');
        const manifest = parseManifest(await readBounded(file, MAX_MANIFEST));
        candidates.push({...manifest, source: file});
      } catch { /* Non-pet folders are ignored. */ }
    }
    return candidates;
  }
}
module.exports = {Library, DEFAULTS, normalizeSettings, safeRelative, parseManifest, validateSprite, readPackage};
