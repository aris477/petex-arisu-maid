const fs = require('node:fs');
const path = require('node:path');
const {randomUUID} = require('node:crypto');
const {execFileSync} = require('node:child_process');

function modelVault(profile, port) {
  if (!profile || process.platform !== 'win32') return null;
  const dir = path.resolve(profile);
  const file = path.join(dir,'momotalk-models-' + port + '.dpapi');
  const powershell = path.join(process.env.SystemRoot || 'C:/Windows',
    'System32/WindowsPowerShell/v1.0/powershell.exe');
  function protect(data, method) {
    const script = "$ErrorActionPreference='Stop'; Add-Type -AssemblyName System.Security; " +
      "$inputBytes=[Convert]::FromBase64String([Console]::In.ReadToEnd()); " +
      "$outputBytes=[Security.Cryptography.ProtectedData]::" + method +
      "($inputBytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser); " +
      "[Console]::Write([Convert]::ToBase64String($outputBytes))";
    const output = execFileSync(powershell,['-NoProfile','-NonInteractive','-Command',script],{
      input:data.toString('base64'),stdio:['pipe','pipe','ignore'],windowsHide:true,timeout:5000,
    });
    if (!output.length) throw new Error('DPAPI returned no data');
    return Buffer.from(output.toString('ascii'),'base64');
  }
  return {
    load() {
      let encrypted;
      try { encrypted = fs.readFileSync(file); }
      catch (error) { if (error.code === 'ENOENT') return []; throw error; }
      return JSON.parse(protect(encrypted,'Unprotect').toString('utf8'));
    },
    save(entries) {
      const encrypted = protect(Buffer.from(JSON.stringify(entries),'utf8'),'Protect');
      fs.mkdirSync(dir,{recursive:true});
      const temp = file + '.' + randomUUID() + '.tmp';
      try {
        fs.writeFileSync(temp,encrypted,{flag:'wx'});
        fs.renameSync(temp,file);
      } finally { fs.rmSync(temp,{force:true}); }
    },
  };
}
module.exports = {modelVault};
