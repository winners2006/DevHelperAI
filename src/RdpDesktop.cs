using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DeskGuide;

// The UI supplies an explicit RDP target and only fixed editor actions.
public sealed partial class RdpDesktop : IRemotePort, IDisposable
{
    readonly RdpWindow target;
    readonly Lang language;
    readonly CancellationToken cancel;
    readonly WatchSession focus;
    readonly FocusListener listener;
    readonly HwndSource owner;
    readonly CancellationTokenSource stop;
    const int StopKey=2721;
    const ushort Control=0x11,Shift=0x10,F5=0x74,F10=0x79;
    bool activated,registered;
    int stamp;
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] static extern bool RegisterHotKey(nint hwnd,int id,uint mods,uint key);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] static extern nint GetClipboardOwner();
    [DllImport("user32",SetLastError=true)] static extern uint SendInput(uint n,Input[] inputs,int size);

    // INPUT x64 has an eight-byte header and a 32-byte union.
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input{
        [FieldOffset(0)]public uint Type;
        [FieldOffset(8)]public ushort VirtualKey;
        [FieldOffset(10)]public ushort Scan;
        [FieldOffset(12)]public uint Flags;
        [FieldOffset(16)]public uint Time;
        [FieldOffset(24)]public nint ExtraInfo;
    }

    public static bool Allowed(string name)=>RdpSessions.ClientNames.Contains(name,StringComparer.OrdinalIgnoreCase);
    internal RdpDesktop(RdpWindow target,Lang language,HwndSource owner,CancellationTokenSource stop){
        this.target=target;
        this.language=language;
        this.owner=owner;
        this.stop=stop;
        cancel=stop.Token;
        focus=new WatchSession(target.Ready);
        listener=new FocusListener(focus,target);
    }
    nint OnMessage(nint hwnd,int msg,nint wp,nint lp,ref bool handled){
        if(msg==0x0312 && wp==StopKey){handled=true;stop.Cancel();}
        return 0;
    }
    public bool Active=>activated && !cancel.IsCancellationRequested && stamp==focus.Generation &&
        focus.Ready;
    void Guard(){
        cancel.ThrowIfCancellationRequested();
        if(!Active)throw new InvalidOperationException(Ui.T("Сеанс или фокус изменился. Щёлкните внутри удалённого редактора и заново выберите сеанс."));
    }
    public async Task Focus(CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(!Environment.Is64BitProcess || !target.Matches() || Capture.GetForegroundWindow()!=owner.Handle)
            throw new InvalidOperationException(Ui.T("Проверьте выбранную сессию и активность DeskGuide."));
        registered=RegisterHotKey(owner.Handle,StopKey,0x4006,0x77);
        if(!registered)throw new InvalidOperationException(Ui.T("Ctrl+Shift+F8 занято. Не удалось включить остановку."));
        owner.AddHook(OnMessage);
        if(!SetForegroundWindow(target.Handle))throw new InvalidOperationException(Ui.T("Откройте окно RDP и вернитесь в DeskGuide."));
        await Task.Delay(420,token);
        stamp=focus.Generation;
        activated=true;
        Guard();
    }
    static Input Key(ushort vk,bool up=false)=>new(){Type=1,VirtualKey=vk,Flags=(up?2u:0u)|(vk==0x27?1u:0u)};
    void Chord(ushort vk,ushort modifier=Control){
        var inputs=modifier==0?new[]{Key(vk),Key(vk,true)}:
            new[]{Key(modifier),Key(vk),Key(vk,true),Key(modifier,true)};
        Guard();
        foreach(int key in new[]{1,2,0x10,0x11,0x12,0x5B,0x5C,0x1B})
            if(GetAsyncKeyState(key)<0)throw new InvalidOperationException(Ui.T("Отпустите клавиши и кнопки мыши, повторите проверку."));
        if(!Active || SendInput((uint)inputs.Length,inputs,Marshal.SizeOf<Input>())!=inputs.Length)
            throw new InvalidOperationException(Ui.T("Ввод не подтверждён системой. Проверьте редактор."));
    }
    public async Task<string> Look(CancellationToken token){
        Guard();
        await Task.Delay(300,token);
        try{return await Capture.Extract(target.Surface,token,()=>Active,language);}
        catch(InvalidOperationException) when(Active){return "";}
    }
    public async Task<string> Read(CancellationToken token){
        Chord('A');
        await Task.Delay(180,token);
        var seq=GetClipboardSequenceNumber();
        if(seq==0)throw new InvalidOperationException(Ui.T("Не удалось проверить буфер обмена."));
        Chord('C');
        for(int i=0;i<48;i++){
            await Task.Delay(100,token);
            Guard();
            var current=GetClipboardSequenceNumber();
            if(current==0)continue;
            if(Capture.OwnerId(GetClipboardOwner())!=target.Pid)continue;
            try{
                if(!Clipboard.ContainsText())continue;
                var text=Clipboard.GetText();
                Guard();
                // Delayed RDP rendering may advance the sequence on the first GetText.
                if(current!=seq && current==GetClipboardSequenceNumber() &&
                    Capture.OwnerId(GetClipboardOwner())==target.Pid)return text;
            }
            catch(COMException){}
        }
        throw new NoClipboardText();
    }
    public Task Paste(string value,CancellationToken token)=>PasteCore(value,null,token);
    Task IConfiguratorPort.PasteModule(string value,Func<Task> verify,CancellationToken token)=>PasteCore(value,verify,token);
    async Task PasteCore(string value,Func<Task>? verify,CancellationToken token){
        Guard();
        Clipboard.SetText(value);
        var seq=GetClipboardSequenceNumber();
        await Task.Delay(750,token);
        Guard();
        if(verify!=null)await verify();
        if(seq==0 || Clipboard.GetText()!=value || GetClipboardSequenceNumber()!=seq)
            throw new InvalidOperationException(Ui.T("Содержимое буфера изменилось. Вставка отменена."));
        Chord('V');
        await Task.Delay(850,token);
    }
    public void Collapse()=>Chord(0x27,0);
    public async Task Save(CancellationToken token){
        Chord('S');
        await Task.Delay(850,token);
    }
    public void Launch(RunKey key){
        switch(key){
            case RunKey.CtrlF5:Chord(F5);break;
            case RunKey.ShiftF10:Chord(F10,Shift);break;
            case RunKey.F5:Chord(F5,0);break;
            default:throw new InvalidOperationException(Ui.T("Нет команды запуска."));
        }
    }
    public void Dispose(){
        if(registered){
            Capture.UnregisterHotKey(owner.Handle,StopKey);
            owner.RemoveHook(OnMessage);
        }
        listener.Dispose();
        focus.Dispose();
    }
}
