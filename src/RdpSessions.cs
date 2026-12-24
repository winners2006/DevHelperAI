using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DeskGuide;

internal sealed record RdmPane(nint Container,nint Input,nint Output)
{
    public bool Owns(nint h)=>h==Container || h==Input || h==Output;
    public bool HasFocus(nint focus)=>focus!=0 && focus==Input;
    public bool Hit(nint window)=>window==Input || window==Output;
}

internal sealed record RdpWindow(nint Handle,uint Pid,long Started,string Caption,RdmPane? Pane=null)
{
    public nint Surface=>Pane?.Output??Handle;
    // History uses Caption. Identically named RDM tabs must not share a rollback target.
    public string HistoryCaption=>Pane==null?Caption:$"{Caption} · {Started:X}-{Handle:X}-{Pane.Input:X}-{Pane.Output:X}";
    public override string ToString(){
        if(Pane==null)return $"{Caption}  ·  {Pid}";
        const string prefix="RDM · сеанс ";
        return Ui.IsEnglish && Caption.StartsWith(prefix,StringComparison.Ordinal)
            ?"RDM · session "+Caption[prefix.Length..]:Caption;
    }
    public bool Matches()=>RdpSessions.Inspect(Handle)==this;
    public bool Ready()=>Capture.Active(Handle,Pid) && Matches() &&
        (Pane==null || RdpSessions.Focused(this));
    public bool Hit(nint pointWindow)=>RdpSessions.Root(pointWindow)==Handle && (Pane==null || Pane.Hit(pointWindow));
}

internal sealed record RdpChoices(IReadOnlyList<RdpWindow> Windows,nint Recent,bool Blocked=false)
{
    public RdpWindow? Suggested=>Windows.FirstOrDefault(w=>w.Handle==Recent) ??
        (!Blocked && Windows.Count==1?Windows[0]:null);
}

internal static class RdpSessions
{
    internal const string Manager="RemoteDesktopManager";
    internal static readonly string[] ClientNames=["mstsc","msrdc",Manager];
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowTextLength(nint window);
    const string InputClass="IHWindowClass_mstscax",OutputClass="OPWindowClass_mstscax";
    delegate bool EnumProc(nint window,nint context);
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Box(int Left,int Top,int Right,int Bottom)
    {
        public bool Includes(Box child)=>child.Left>=Left && child.Top>=Top && child.Right<=Right &&
            child.Bottom<=Bottom && child.Right-child.Left>=50 && child.Bottom-child.Top>=40;
    }
    [StructLayout(LayoutKind.Sequential)] struct GuiInfo{
        public int Size,Flags;
        public nint Active,Focus,Capture,Menu,Move,Caret;
        public Box Rect;
    }
    [DllImport("user32")] static extern bool EnumWindows(EnumProc callback,nint context);
    [DllImport("user32")] static extern bool EnumChildWindows(nint host,EnumProc callback,nint context);
    [DllImport("user32")] static extern nint GetAncestor(nint window,uint flag);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern bool IsIconic(nint window);
    [DllImport("user32")] static extern bool IsWindowEnabled(nint window);
    [DllImport("user32")] static extern bool GetWindowRect(nint window,out Box rect);
    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(nint window,StringBuilder text,int size);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint window,StringBuilder text,int size);
    [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int Style(nint window,int index);
    internal static nint Root(nint window)=>GetAncestor(window,2);
    static nint Parent(nint window)=>GetAncestor(window,1);
    static bool Visible(nint window)=>IsWindowVisible(window) && !IsIconic(window);
    static string Class(nint window){
        var text=new StringBuilder(128);
        return GetClassName(window,text,text.Capacity)>0?text.ToString():"";
    }

    internal static bool Focused(RdpWindow target){
        var info=new GuiInfo{Size=Marshal.SizeOf<GuiInfo>()};
        return GetGUIThreadInfo(0,ref info) && info.Active==target.Handle && info.Menu==0 && info.Move==0 &&
            target.Pane?.HasFocus(info.Focus)==true;
    }

    internal readonly record struct Part(nint Handle,nint Container,bool Input,Box Area);
    internal static RdmPane? Resolve(IReadOnlyList<Part> parts){
        if(parts.Count!=2)return null;
        var a=parts[0];var b=parts[1];
        if(a.Input==b.Input || a.Container!=b.Container || a.Container==0 || a.Area!=b.Area)return null;
        return a.Input?new(a.Container,a.Handle,b.Handle):new(b.Container,b.Handle,a.Handle);
    }
    internal static RdmPane? FindPane(nint host,uint pid){
        var parts=new List<Part>();
        if(!GetWindowRect(host,out var outer))return null;
        EnumChildWindows(host,(child,_)=>{
            if(!IsWindowVisible(child) || Capture.OwnerId(child)!=pid)return true;
            var name=Class(child);
            if(name!=InputClass && name!=OutputClass)return true;
            var group=Parent(child);
            if(name==OutputClass && Class(group)=="OPContainerClass")group=Parent(group);
            if(Class(group)!="UIContainerClass" || Root(group)!=host || Capture.OwnerId(group)!=pid ||
               !GetWindowRect(child,out var area) || !outer.Includes(area) ||
               !GetWindowRect(group,out var container) || !container.Includes(area))return true;
            parts.Add(new(child,group,name==InputClass,area));
            return true;
        },0);
        return Resolve(parts);
    }
    internal static RdpWindow? Inspect(nint host)=>Inspect(host,out _);
    static RdpWindow? Inspect(nint host,out bool blocked){
        blocked=false;
        var pid=Capture.OwnerId(host);
        if(pid==0 || pid==Environment.ProcessId || !Visible(host))return null;
        try{
            using var p=Process.GetProcessById((int)pid);
            string name=p.ProcessName;
            if(!RdpDesktop.Allowed(name))return null;
            if(!name.Equals(Manager,StringComparison.OrdinalIgnoreCase)){
                if(!IsWindowEnabled(host) || p.MainWindowHandle!=host || string.IsNullOrWhiteSpace(p.MainWindowTitle))return null;
                return new(host,pid,p.StartTime.Ticks,p.MainWindowTitle);
            }
            var pane=FindPane(host,pid);
            if(pane==null)return null;
            if(!IsWindowEnabled(host) || !IsWindowEnabled(pane.Input)){blocked=true;return null;}
            var title=new StringBuilder(512);
            GetWindowText(host,title,title.Capacity);
            var label=title.Length==0?"Remote Desktop Manager":title.ToString();
            return new(host,pid,p.StartTime.Ticks,$"RDM · сеанс {pane.Input:X} · {label}",pane);
        }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){return null;}
    }
    // A manager panel must never fall back to a screenshot of the entire local window.
    internal static bool TryForCapture(nint host,out RdpWindow? session){
        session=null;
        try{
            using var p=Process.GetProcessById((int)Capture.OwnerId(host));
            if(!p.ProcessName.Equals(Manager,StringComparison.OrdinalIgnoreCase))return true;
            session=Inspect(host);
            return session?.Pane!=null;
        }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){return false;}
    }
    public static RdpChoices List(){
        var clients=new HashSet<uint>();
        foreach(var name in ClientNames)
            foreach(var p in Process.GetProcessesByName(name))
                using(p)clients.Add((uint)p.Id);
        var result=new List<RdpWindow>();
        if(clients.Count==0)return new(result,0);
        bool blocked=false;
        nint recent=0;
        // Z-order also covers detached RDM windows in the same process.
        EnumWindows((h,_)=>{
            if(!Visible(h))return true;
            var pid=Capture.OwnerId(h);
            if(pid==Environment.ProcessId)return true;
            var client=clients.Contains(pid);
            if(recent==0 && (client || ((Style(h,-20)&0x88)==0 && GetWindowTextLength(h)>0)))recent=h;
            if(client){
                var window=Inspect(h,out bool disabled);
                if(window!=null)result.Add(window);
                blocked|=disabled;
            }
            return true;
        },0);
        return new(result,recent,blocked);
    }
}
