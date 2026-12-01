const {contextBridge,ipcRenderer} = require('electron');
contextBridge.exposeInMainWorld('wheel', {
  onShow: callback => ipcRenderer.on('wheel:show',(_event,data)=>callback(data)),
  choose: id => ipcRenderer.invoke('wheel:choose',id),
  close: () => ipcRenderer.invoke('wheel:close'),
});
