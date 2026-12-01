const {BrowserWindow,screen} = require('electron');
const path = require('node:path');

function wheelBounds(point, area) {
  // Windows can round native bounds outward at fractional display scales.
  const margin = 2;
  const width = Math.max(1,Math.min(360,area.width-2*margin,area.height-2*margin));
  const height = width;
  const clamp = (value, start, size, panel) =>
    Math.max(start+margin,Math.min(start+size-panel-margin,Math.round(value-panel/2)));
  return {width,height,x:clamp(point.x,area.x,area.width,width),y:clamp(point.y,area.y,area.height,height)};
}

class PetWheel {
  constructor(secure,onBounds) {
    this.secure = secure;
    this.onBounds = onBounds;
    this.win = null;
    this.menu = null;
    this.overlay = null;
  }
  setOverlay(bounds) {
    if(this.overlay===bounds)return;
    this.overlay=bounds;
    this.onBounds(bounds);
  }
  close() {
    this.menu = null;
    if (this.win && !this.win.isDestroyed()) this.win.hide();
    this.setOverlay(null);
  }
  async show(menu) {
    const placement = screen.getCursorScreenPoint();
    const bounds = wheelBounds(placement,screen.getDisplayNearestPoint(placement).workArea);
    if (!this.win || this.win.isDestroyed()) {
      const win = this.win = new BrowserWindow({
        ...bounds,frame:false,transparent:true,alwaysOnTop:true,skipTaskbar:true,resizable:false,
        movable:false,maximizable:false,minimizable:false,fullscreenable:false,hasShadow:false,show:false,backgroundColor:'#00000000',
        webPreferences:{preload:path.join(__dirname,'wheel-preload.cjs'),contextIsolation:true,nodeIntegration:false,sandbox:true},
      });
      this.secure(win);
      win.on('blur',()=>this.close());
      win.on('closed',()=>{this.win=null; this.close();});
      win.webContents.on('before-input-event',(event,input)=>{
        if(input.type==='keyDown'&&input.key==='Escape'){event.preventDefault();this.close();}
      });
      this.loaded = win.loadFile(path.join(__dirname,'renderer','wheel.html')).catch(error=>{
        if(!win.isDestroyed())win.destroy();
        throw error;
      });
    }
    this.menu = menu;
    await this.loaded;
    if (this.menu !== menu || !this.win || this.win.isDestroyed()) return;
    this.win.setBounds(bounds,false);
    this.setOverlay(this.win.getBounds());
    this.win.webContents.send('wheel:show', {
      labels:menu.labels,
      actions:menu.actions.map(({id,label,icon,enabled=true})=>({id,label,icon,enabled})),
    });
    this.win.show();
    this.win.focus();
  }
  choose(id) {
    const choice = this.menu?.commands.get(id);
    if (choice?.enabled === false || !choice) return false;
    this.close();
    return choice.run();
  }
}
module.exports = {PetWheel,wheelBounds};
