using System.Runtime.InteropServices;

namespace DeskGuide;

public sealed class WatchSession : IDisposable
{
    readonly Func<bool> active;
    readonly CancellationTokenSource stop;
    public CancellationToken Token {get;}
    int generation;
    bool busy;

    public WatchSession(Func<bool> active,TimeSpan? limit=null)
    {
        this.active=active;
        stop=new(limit??TimeSpan.FromMinutes(15));
        Token=stop.Token;
    }
    internal int Generation=>Volatile.Read(ref generation);
    public bool Ready=>!Token.IsCancellationRequested && active();
    public void FocusChanged()=>Interlocked.Increment(ref generation);
    public async Task Sample(Func<Func<bool>,Task<string>> read,Action<string> apply)
    {
        if(busy||!Ready)return;
        var stamp=Volatile.Read(ref generation);
        bool Current()=>stamp==Volatile.Read(ref generation) && Ready;
        busy=true;
        try{
            var text=await read(Current);
            if(Current())apply(text);
        }
        catch(OperationCanceledException) when(!Current()){}
        finally{busy=false;}
    }
    public void Stop()=>stop.Cancel();
    public void Dispose(){Stop();stop.Dispose();}
}

// Foreground changes and the selected RDM pane disappearing invalidate pending work.
internal sealed class FocusListener : IDisposable
{
    delegate void Notify(nint hook,uint ev,nint window,int obj,int child,uint thread,uint time);
    [DllImport("user32")] static extern nint SetWinEventHook(uint first,uint last,nint module,Notify callback,uint pid,uint thread,uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint hook);
    readonly Notify callback;
    readonly nint hook,paneHook;
    public FocusListener(WatchSession session,RdpWindow? target=null)
    {
        callback=(_,ev,window,obj,_,_,_)=>{
            if(ev==3)session.FocusChanged();
            else if(ev is 0x8001 or 0x8003 && obj==0 && target?.Pane?.Owns(window)==true)session.Stop();
        };
        hook=SetWinEventHook(3,3,0,callback,0,0,0);
        if(hook==0)throw new InvalidOperationException(Ui.T("Не удалось включить контроль фокуса."));
        if(target?.Pane==null)return;
        paneHook=SetWinEventHook(0x8001,0x8003,0,callback,target.Pid,0,0);
        if(paneHook==0){
            UnhookWinEvent(hook);
            throw new InvalidOperationException(Ui.T("Не удалось включить контроль вкладки RDM."));
        }
    }
    public void Dispose(){
        if(paneHook!=0)UnhookWinEvent(paneHook);
        UnhookWinEvent(hook);
        GC.KeepAlive(callback);
    }
}
