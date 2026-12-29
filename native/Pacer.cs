using System;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Single-shot wakeups, aligned to the motion clock. Don't change the system
// timer period, poll while idle, or build up a queue of obsolete animation frames.
sealed class Pacer : IDisposable {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr CreateWaitableTimerEx(IntPtr attr,string name,uint flags,uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(SafeWaitHandle h,ref long due,int period,IntPtr cb,IntPtr state,bool resume);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    public const int FrameMessage=0x8000+25;
    readonly EventWaitHandle wake=new AutoResetEvent(false),stop=new ManualResetEvent(false);
    readonly Thread worker;
    public Pacer(IntPtr h){
        IntPtr p=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x1f0003);
        if(p==IntPtr.Zero)p=CreateWaitableTimerEx(IntPtr.Zero,null,0,0x1f0003);
        if(p==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        wake.SafeWaitHandle=new SafeWaitHandle(p,true);
        worker=new Thread(delegate(){
            var wait=new WaitHandle[]{stop,wake};
            while(WaitHandle.WaitAny(wait)==1)PostMessage(h,FrameMessage,IntPtr.Zero,IntPtr.Zero);
        });
        worker.IsBackground=true;worker.Start();Schedule(.001);
    }
    public void Schedule(double delay){
        long ticks=-(long)(Math.Max(delay,.00025)*10000000);
        if(!SetWaitableTimer(wake.SafeWaitHandle,ref ticks,0,IntPtr.Zero,IntPtr.Zero,false))
            throw new System.ComponentModel.Win32Exception();
    }
    public void Dispose(){stop.Set();worker.Join();wake.Dispose();stop.Dispose();}
}
