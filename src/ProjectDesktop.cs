using System.Runtime.InteropServices;

namespace DeskGuide;

public interface IProjectPort
{
    bool Active{get;}
    Task<ProjectFrame> Snapshot(CancellationToken token);
    Task<bool> Scroll(ProjectNode anchor,bool down,CancellationToken token)=>Task.FromResult(false);
    Task Select(ProjectNode node,CancellationToken token);
    Task<string> ReadSelected(CancellationToken token);
}

public sealed partial class RdpDesktop : IProjectPort
{
    [StructLayout(LayoutKind.Sequential)] struct Point {public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] struct Bounds {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Explicit,Size=40)] struct MouseInput{
        [FieldOffset(0)]public uint Type;
        [FieldOffset(16)]public uint Data;
        [FieldOffset(20)]public uint Flags;
    }
    [DllImport("user32")] static extern bool GetWindowRect(nint hwnd,out Bounds rect);
    [DllImport("user32")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] static extern nint WindowFromPoint(Point point);
    [DllImport("user32",EntryPoint="SendInput")] static extern uint SendMouse(uint n,MouseInput[] inputs,int size);

    public async Task<ProjectFrame> Snapshot(CancellationToken token){
        Guard();
        var frame=await Capture.Project(target.Surface,()=>Active,token);
        Guard();
        return frame;
    }
    static InvalidOperationException Unstable()=>new(Ui.T("Панель проекта изменилась или перекрыта. Нужен повторный анализ."));
    async Task PointAt(ProjectNode node,CancellationToken token,bool wheel=false){
        var frame=await Snapshot(token);
        var tree=ProjectTree.Parse(frame);
        var current=wheel?tree.Rows.FirstOrDefault(n=>n.Editor==node.Editor && n.Workspace==node.Workspace &&
            n.Path==node.Path && Math.Abs(n.X-node.X)<=4 && Math.Abs(n.Y-node.Y)<=4):
            (node.Folder?tree.Folders:tree.Files).SingleOrDefault(n=>
            n.Editor==node.Editor && n.Workspace==node.Workspace && n.Path==node.Path);
        if(current==null)throw Unstable();
        await MovePointer(frame,current.X,current.Y,token);
    }
    Point? pointed;
    void GuardPointer(){
        Guard();
        if(pointed is not Point expected || !GetCursorPos(out var current) ||
            current.X!=expected.X || current.Y!=expected.Y || !target.Hit(WindowFromPoint(current)))throw Unstable();
    }
    async Task MovePointer(ProjectFrame frame,int x,int y,CancellationToken token){
        if(x<0 || y<0 || x>=frame.Width || y>=frame.Height || !GetWindowRect(target.Surface,out var bounds) ||
            bounds.Right-bounds.Left!=frame.Width || bounds.Bottom-bounds.Top!=frame.Height)throw Unstable();
        var p=new Point{X=bounds.Left+x,Y=bounds.Top+y};
        bool OverTarget()=>target.Hit(WindowFromPoint(p));
        Guard();
        if(!OverTarget() || GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0 ||
            !SetCursorPos(p.X,p.Y))throw Unstable();
        await Task.Delay(90,token);
        Guard();
        if(!OverTarget() || !GetCursorPos(out var pos) || pos.X!=p.X || pos.Y!=p.Y ||
           !GetWindowRect(target.Surface,out var now) || !now.Equals(bounds))throw Unstable();
        pointed=p;
        foreach(int key in new[]{1,2,0x10,0x11,0x12,0x5B,0x5C,0x1B})
            if(GetAsyncKeyState(key)<0)throw Unstable();
    }
    async Task<bool> IProjectPort.Scroll(ProjectNode anchor,bool down,CancellationToken token){
        await PointAt(anchor,token,true);
        var wheel=new MouseInput{Flags=0x800,Data=unchecked((uint)(down?-120:120))};
        GuardPointer();
        if(SendMouse(1,new[]{wheel},Marshal.SizeOf<MouseInput>())!=1)throw Unstable();
        await Task.Delay(480,token);
        return true;
    }
    async Task IProjectPort.Select(ProjectNode node,CancellationToken token){
        await PointAt(node,token);
        var down=new MouseInput{Flags=2};
        var up=new MouseInput{Flags=4};
        var events=node.Folder?new[]{down,up}:new[]{down,up,down,up};
        GuardPointer();
        if(SendMouse((uint)events.Length,events,Marshal.SizeOf<MouseInput>())!=events.Length)
            throw Unstable();
        await Task.Delay(600,token);
        if(node.Folder){
            var changed=ProjectTree.Parse(await Snapshot(token));
            if(changed.Workspace!=node.Workspace || !changed.Folders.Any(n=>n.Path==node.Path))throw Unstable();
            if(!changed.Files.Concat(changed.Folders).Any(n=>n.Path.StartsWith(node.Path+"/",StringComparison.Ordinal))){
                Chord(0x27,0);
                await Task.Delay(450,token);
            }
        }
    }
    async Task<string> IProjectPort.ReadSelected(CancellationToken token){
        var text=await Read(token);
        Guard();
        Collapse();
        return text;
    }
}
