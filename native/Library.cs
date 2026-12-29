using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
[assembly:System.Reflection.AssemblyTitle("BluePet · 爱丽丝 2.5D")]
[assembly:System.Reflection.AssemblyProduct("BluePet")]
[assembly:System.Reflection.AssemblyFileVersion("0.2.22.0")]
[assembly:System.Reflection.AssemblyVersion("0.2.22.0")]

enum ActivityMode { Off, Still, Free }
enum Temperament { Quiet, Calm, Playful }

sealed class Preferences {
    public const int MinSize=110, DefaultSize=166, MaxSize=3*DefaultSize;
    public int duration=160, size=DefaultSize, x=int.MinValue, y=int.MinValue, direction=0;
    public ActivityMode activity=ActivityMode.Free;
    public Temperament personality=Temperament.Calm;
    public bool auto {get{return activity!=ActivityMode.Off;}}
    public bool free {get{return activity==ActivityMode.Free;}}
    public bool marks=true,focus,greet=true,headPat=true;
    public int look=5,doze=2;
    public int jog=2,patrol=6,drop=2,cheer=2,akimboPercent=35,rest=2;
    public const int DefaultJogSpeed=65;
    public int jogSpeed=DefaultJogSpeed;
    public string path;
    public Preferences(string file) {
        path=file;
        if(!File.Exists(path)) return;
        int savedMode=-1;
        foreach(string line in File.ReadAllLines(path)) {
            string[] z=line.Split('=');
            int v;
            if(z.Length!=2||!int.TryParse(z[1],out v))continue;
            switch(z[0]){
                case "turnMs":duration=v>=120&&v<=300&&v%10==0?v:160;break;
                case "size":if(v>=MinSize&&v<=MaxSize)size=v;break;
                case "x":x=v;break;
                case "y":y=v;break;
                case "direction":if(v>=0&&v<8)direction=v;break;
                case "auto":activity=v!=0?ActivityMode.Free:ActivityMode.Off;break;
                case "activity":if(v>=0&&v<=2)savedMode=v;break;
                case "look":if(v>=0&&v<=10)look=v;break;
                case "doze":if(v>=0&&v<=10)doze=v;break;
                case "headPat":headPat=v!=0;break;
                case "marks":marks=v!=0;break;
                case "personality":if(v>=0&&v<=2)personality=(Temperament)v;break;
                case "focus":focus=v!=0;break;
                case "greet":greet=v!=0;break;
                case "jog":if(v>=0&&v<=10)jog=v;break;
                case "rest":if(v>=0&&v<=10)rest=v;break;
                case "jogSpeed":if(v>=50&&v<=100&&v%5==0)jogSpeed=v;break;
                case "patrol":if(v>=0&&v<=10)patrol=v;break;
                case "drop":if(v>=0&&v<=10)drop=v;break;
                case "cheer":if(v>=0&&v<=10)cheer=v;break;
                case "akimboPercent":if(v>=0&&v<=100)akimboPercent=v;break;
            }
        }
        if(savedMode>=0)activity=(ActivityMode)savedMode;
    }
    public bool Save(){
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path+".tmp",new[]{"turnMs="+duration,"size="+size,"x="+x,"y="+y,
             "direction="+direction,"auto="+(free?1:0),"activity="+(int)activity,"look="+look,"doze="+doze,"marks="+(marks?1:0),
             "focus="+(focus?1:0),"patrol="+patrol,"drop="+drop,"cheer="+cheer,"akimboPercent="+akimboPercent,
             "greet="+(greet?1:0),"jog="+jog,"jogSpeed="+jogSpeed,"rest="+rest,"headPat="+(headPat?1:0),"personality="+(int)personality});
            if(File.Exists(path))File.Replace(path+".tmp",path,null);
            else File.Move(path+".tmp",path);
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
}
struct Step {
    public int key;
    public float x,y;
    public Step(BinaryReader r){key=r.ReadInt32();x=r.ReadSingle();y=r.ReadSingle();}
}
sealed class Frame {
    public int count;
    public long offset;
    public float x,y,w,h;
    public RectangleF Bounds { get { return new RectangleF(x,y,w,h); } }
    public Bitmap bmp;
    public readonly bool flipped;
    public Frame(Frame right){
        count=right.count;offset=right.offset;flipped=true;
        x=-right.x-right.w;y=right.y;w=right.w;h=right.h;
    }
    public Frame(BinaryReader r){
        x=r.ReadSingle();y=r.ReadSingle();w=r.ReadSingle();h=r.ReadSingle();
        count=r.ReadInt32();offset=r.BaseStream.Position;
        if(count<1||count>5000000||offset+count>r.BaseStream.Length)throw new InvalidDataException();
        r.BaseStream.Seek(count,SeekOrigin.Current);
    }
}
sealed partial class Library:IDisposable {
    public Step[,] paths=new Step[8,209],loops=new Step[19,476];
    public byte[] land;
    readonly Dictionary<int,Frame> index=new Dictionary<int,Frame>();
    readonly BinaryReader r;
    byte[] compressed=new byte[0];
    readonly Queue<Frame> order=new Queue<Frame>();
    public int Loaded {get{return order.Count;}}
    public int Count {get{return index.Count;}}
    public Library(string path){
        r=new BinaryReader(File.OpenRead(path));
        if(Encoding.ASCII.GetString(r.ReadBytes(4))!="AR25"||r.ReadInt32()!=2611)throw new InvalidDataException();
        for(int i=0;i<2611;i++)index.Add(r.ReadInt32(),new Frame(r));
        for(int d=0;d<8;d++)for(int j=0;j<209;j++)paths[d,j]=Read();
        var arr=new Step[12,476];
        for(int i=0;i<12;i++)for(int j=0;j<476;j++)arr[i,j]=Read();
        for(int i=0;i<19;i++)for(int j=0;j<476;j++)loops[i,j]=arr[Span(120+i*10)-7,j];
        land=r.ReadBytes(270);
        if(land.Length!=270||land.Max()>13||r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException();
        OpenDuty(Path.Combine(Path.GetDirectoryName(path),"Duty.pak"));
        if(Ready)akimboFile=OpenAction(Path.Combine(Path.GetDirectoryName(path),"Akimbo.pak"),0x31304b41,AkimboKey,AkimboLength);
        saluteFile=OpenAction(Path.Combine(Path.GetDirectoryName(path),"Salute.pak"),0x31304c53,SaluteKey,SaluteLength);
        replyFile=OpenAction(Path.Combine(Path.GetDirectoryName(path),"Reply.pak"),0x31305052,ReplyKey,ReplyLength);
        restFile=OpenAction(Path.Combine(Path.GetDirectoryName(path),"Rest.pak"),0x31305352,RestKey,RestLength);
        lookFile=OpenViews(Path.Combine(Path.GetDirectoryName(path),"Look.pak"),0x31305945,LookKey,LookLength);
        dozeFile=OpenViews(Path.Combine(Path.GetDirectoryName(path),"Doze.pak"),0x38305a44,DozeKey,DozeLength);
        IndexEdges();
        OpenJog(Path.Combine(Path.GetDirectoryName(path),"Jog.pak"));
    }
    Step Read(){
        Step s=new Step(r);
        if(!index.ContainsKey(s.key))throw new InvalidDataException();
        return s;
    }
    public static int Span(int ms){return (ms*60+500)/1000;}
    public static double Time(int i,int ms){
        int c=i<238?119:357, span=Span(ms),l=c-span/2;
        if(i<l||i>l+span)return i*1000.0/60;
        return (l+span*.5)*1000/60+ms*((i-l)/(double)span-.5);
    }
    public static int Tick(double t,int ms){
        int i=Math.Max(0,Math.Min(475,(int)(t*.06)));
        if(i<475&&t>=Time(i+1,ms))i++;
        if(i>0&&t<Time(i,ms))i--;
        return i;
    }
    public bool Has(int key){return index.ContainsKey(key)||duties.ContainsKey(key);}
    public Frame Metadata(int key){return key>=50000?duties[key]:index[key];}
    public Frame Get(int key){
        Frame f=Metadata(key);
        BinaryReader source=key>=DozeKey?dozeFile:key>=LookKey?lookFile:key>=JogRight?jogFile:key>=RestKey?restFile:key>=ReplyKey?replyFile:key>=SaluteKey?saluteFile:key>=AkimboKey?akimboFile:key>=50000?dutyFile:r;
        if(f.bmp==null){
            source.BaseStream.Position=f.offset;
            // Decode synchronously into a detached bitmap before reusing the buffer.
            if(compressed.Length<f.count)compressed=new byte[Math.Max(262144,f.count)];
            for(int used=0;used<f.count;){
                int got=source.Read(compressed,used,f.count-used);
                if(got==0)throw new EndOfStreamException();
                used+=got;
            }
            using(var data=new MemoryStream(compressed,0,f.count,false,true))
            using(var raw=Image.FromStream(data)){
                f.bmp=new Bitmap(raw.Width,raw.Height,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(f.bmp))g.DrawImageUnscaled(raw,0,0);
            }
            if(f.flipped)f.bmp.RotateFlip(RotateFlipType.RotateNoneFlipX);
            order.Enqueue(f);
            if(order.Count>144){var stale=order.Dequeue();stale.bmp.Dispose();stale.bmp=null;}
        }
        return f;
    }
    public void Dispose(){foreach(var v in order)v.bmp.Dispose();r.Close();DisableDuty();DisableSalute();DisableReply();DisableRest();DisableLook();DisableDoze();DisableJog();}
}
static class Entry {
    public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    public static bool Testing,Live,TimeJog;
    public const string Title="BluePet · 立体 2.5D";
    public static readonly string[] Names={"正面","右前","向右","右后","背面","左后","向左","左前"};
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint cmd,IntPtr w,IntPtr l);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint id);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
    public static uint ShowMessage;
    [STAThread] public static int Main(string[] args) {
        TimeJog=args.Contains("--verify-jog-time");
        Live=TimeJog||args.Contains("--verify-live");
        bool scales=args.Contains("--verify-scales");
        Testing=Live||scales||args.Contains("--verify");
        try{SetProcessDpiAwarenessContext((IntPtr)(-4));}catch(EntryPointNotFoundException){}
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        if(!Testing && !args.Contains("--hosted"))return 2;
        // A portable installation owns one player. Do not block other installations.
        string id;
        using(var sha=System.Security.Cryptography.SHA256.Create()){
            byte[] path=System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(Root).ToUpperInvariant());
            id="BluePet.Aris25.Dual."+BitConverter.ToString(sha.ComputeHash(path))+(Testing?".Check":"");
        }
        ShowMessage=RegisterWindowMessage(id+".Open");
        bool own;
        using(var mutex=new Mutex(true,@"Local\"+id,out own)){
            if(!own)return 1;
            string dir=Testing?Path.Combine(Root,"..","work","check-profile"):Path.Combine(Root,"..","data","stage");
            try{
                Directory.CreateDirectory(dir);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                using(var library=new Library(Path.Combine(Root,"Aris25.pak")))
                using(var pet=new Pet(library,new Preferences(Path.Combine(dir,"settings.ini")))){
                    if(scales)pet.VerifyScales(Path.GetFullPath(Path.Combine(Root,"..","work")));
                    else if(Testing)Application.Run(pet);
                    else pet.RunHosted();
                }
                return 0;
            }catch(Exception ex){
                Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"error.txt"),ex.ToString());
                if(!Testing)Console.Error.WriteLine("Unable to load stage.");
                return 1;
            }
        }
    }
}
