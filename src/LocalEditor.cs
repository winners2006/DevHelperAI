using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace DeskGuide;

// Only the selected local editor can receive Select All and Copy. No write or run commands.
internal sealed record LocalEditor(nint Handle,uint Pid,long Started,string Title)
{
    static readonly string[] Names=["1cv8","1cv8c","Code","devenv","rider64","pycharm64","idea64","studio64","notepad++","notepad"];
    public override string ToString()=>Title;
    public static List<LocalEditor> List(){
        List<LocalEditor> result=new();
        foreach(string name in Names){
            foreach(var p in Process.GetProcessesByName(name)){
                using(p)try{
                    var h=p.MainWindowHandle;
                    string title=p.MainWindowTitle;
                    if(h==0 || IsIconic(h) || string.IsNullOrWhiteSpace(title) || !IsWindowEnabled(h))continue;
                    if(name.StartsWith("1cv8") && !title.Contains("Конфигуратор",StringComparison.OrdinalIgnoreCase))continue;
                    result.Add(new(h,(uint)p.Id,p.StartTime.Ticks,title));
                }catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){}
            }
        }
        return result;
    }
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Key{
        [FieldOffset(0)]public uint Type;
        [FieldOffset(8)]public ushort Code;
        [FieldOffset(12)]public uint Flags;
    }
    [DllImport("user32")] static extern bool IsWindowEnabled(nint hwnd);
    [DllImport("user32")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] static extern nint GetClipboardOwner();
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern uint SendInput(uint count,Key[] input,int size);
    bool Same(){
        if(Handle==0 || Capture.OwnerId(Handle)!=Pid || IsIconic(Handle) || !IsWindowEnabled(Handle))return false;
        try{
            using var p=Process.GetProcessById((int)Pid);
            return Names.Contains(p.ProcessName,StringComparer.OrdinalIgnoreCase) && p.StartTime.Ticks==Started &&
                p.MainWindowHandle==Handle && p.MainWindowTitle==Title;
        }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){return false;}
    }
    public async Task<TaskSource> Read(nint owner,CancellationToken token){
        static InvalidOperationException Lost()=>new(Ui.T("Окно редактора изменилось. Установите курсор в код и выберите окно заново."));
        token.ThrowIfCancellationRequested();
        using var session=new WatchSession(()=>Capture.Active(Handle,Pid)&&Same());
        using var listener=new FocusListener(session);
        if(!Environment.Is64BitProcess || !Same() || Capture.GetForegroundWindow()!=owner || !SetForegroundWindow(Handle))throw Lost();
        await Task.Delay(400,token);
        var stamp=session.Generation;
        void Guard(){
            token.ThrowIfCancellationRequested();
            if(stamp!=session.Generation || !session.Ready)throw Lost();
        }
        void CopyKey(char key){
            Guard();
            if(new[]{1,2,0x10,0x11,0x12,0x5B,0x5C,0x1B}.Any(k=>GetAsyncKeyState(k)<0))throw Lost();
            Key K(ushort value,bool up=false)=>new(){Type=1,Code=value,Flags=up?2u:0u};
            Key[] keys=[K(0x11),K(key),K(key,true),K(0x11,true)];
            if(!Capture.Active(Handle,Pid) || SendInput(4,keys,Marshal.SizeOf<Key>())!=4)throw Lost();
        }
        CopyKey('A');
        await Task.Delay(150,token);
        uint before=GetClipboardSequenceNumber();
        if(before==0)throw Lost();
        CopyKey('C');
        for(int i=0;i<25;i++){
            await Task.Delay(80,token);
            Guard();
            var seq=GetClipboardSequenceNumber();
            if(seq==0 || seq==before || Capture.OwnerId(GetClipboardOwner())!=Pid)continue;
            try{
                string text=Clipboard.GetText();
                if(GetClipboardSequenceNumber()!=seq || Capture.OwnerId(GetClipboardOwner())!=Pid)continue;
                Guard();
                RemoteStep.Valid(text);
                return new(Title,text);
            }catch(COMException){}
        }
        throw new InvalidOperationException(Ui.T("Редактор не передал текст. Выберите файл с диска."));
    }
    internal static async Task<TaskSource> FileSource(string path,CancellationToken token){
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,8192,true);
        if(stream.Length>1000004)throw new InvalidOperationException(Ui.T("Выберите исходник до 250 000 знаков."));
        var data=new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(data,token);
        if(stream.Length!=data.Length)throw new InvalidOperationException(Ui.T("Размер файла изменился. Повторите чтение."));
        using var reader=new StreamReader(new MemoryStream(data),new UTF8Encoding(false,true),true);
        string text;
        try{text=await reader.ReadToEndAsync(token);}
        catch(DecoderFallbackException) when(Path.GetExtension(path).Equals(".bsl",StringComparison.OrdinalIgnoreCase)){
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            text=Encoding.GetEncoding(1251).GetString(data);
        }
        RemoteStep.Valid(text);
        return new(Path.GetFileName(path),text);
    }
}
