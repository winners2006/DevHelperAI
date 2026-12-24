namespace DeskGuide;

public enum RemoteAction {Read,Replace,Run}
public enum RunKey {None,CtrlF5,ShiftF10,F5}

public interface IRemotePort
{
    bool Active {get;}
    Task Focus(CancellationToken token);
    Task<string> Read(CancellationToken token);
    Task<string> Look(CancellationToken token);
    Task Paste(string value,CancellationToken token);
    Task Save(CancellationToken token);
    void Collapse();
    void Launch(RunKey key);
}

public record RemoteResult(string Text,RunKey Profile,string Baseline="");

public sealed class RemoteStep(RemoteAction action,string expected="",string replacement="",RunKey Key=RunKey.None,bool SaveFirst=false,ProjectNode? Document=null)
{
    int used;
    public bool WriteAttempted{get;private set;}
    public bool LaunchAttempted{get;private set;}
    public static bool Same(string a,string b)=>a.Replace("\r\n","\n")==b.Replace("\r\n","\n");
    public static RunKey Guess(string screen)
    {
        string title=string.Join(" ",screen.Split('\n').Take(6));
        bool Has(string s)=>title.Contains(s,StringComparison.OrdinalIgnoreCase);
        if(Has("PyCharm")||Has("IntelliJ IDEA")||Has("Android Studio"))return RunKey.ShiftF10;
        if(Has("Visual Studio")||Has("VS Code"))return RunKey.CtrlF5;
        if(Has("Конфигуратор"))return RunKey.F5;
        return RunKey.None;
    }
    internal static void Valid(string value){
        if(string.IsNullOrWhiteSpace(value)||value.Length>250000||value.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t')))
            throw new InvalidOperationException(Ui.T("Нужен непустой текст до 250 000 знаков без управляющих символов."));
    }
    public async Task<RemoteResult?> Execute(IRemotePort port,Func<bool> approve,CancellationToken token)
    {
        if(Interlocked.Exchange(ref used,1)!=0)throw new InvalidOperationException(Ui.T("Повтор шага требует нового согласия."));
        token.ThrowIfCancellationRequested();
        if(action!=RemoteAction.Read)Valid(expected);
        if(action==RemoteAction.Replace)Valid(replacement);
        if(!Enum.IsDefined(action) || action==RemoteAction.Run && (Key==RunKey.None || !Enum.IsDefined(Key)))
            throw new InvalidOperationException(Ui.T("Уточните действие и сочетание клавиш."));
        if(!approve())return null;
        token.ThrowIfCancellationRequested();
        void Check(){
            token.ThrowIfCancellationRequested();
            if(!port.Active)throw new InvalidOperationException(Ui.T("Окно или фокус изменились. Повторно выберите файл."));
        }
        async Task CheckFile(){
            Check();
            if(Document!=null && (port is not IProjectPort project || !Document.Matches(await project.Snapshot(token))))
                throw new InvalidOperationException(Ui.T("Не подтверждена вкладка ")+Document.Name+Ui.T(". Повторите поиск по задаче."));
            Check();
        }
        async Task<string> Read(){
            Check();
            var text=await port.Read(token);
            Check();
            Valid(text);
            return text;
        }
        async Task Verify(string text){
            if(!Same(await Read(),text))
                throw new InvalidOperationException(Ui.T("Текст редактора отличается. Считайте файл и сравните версии заново."));
        }

        await port.Focus(token);
        Check();
        if(action==RemoteAction.Read){
            var screen=await port.Look(token);
            var text=await Read();
            port.Collapse();
            return new(text,Guess(screen));
        }
        await CheckFile();
        await Verify(expected);
        await CheckFile();
        if(action==RemoteAction.Replace){
            WriteAttempted=true;
            await port.Paste(replacement,token);
            await Verify(replacement);
            await CheckFile();
            port.Collapse();
            return new(replacement,RunKey.None);
        }
        port.Collapse();
        if(SaveFirst){
            Check();
            WriteAttempted=true;
            await port.Save(token);
            await Verify(expected);
            await CheckFile();
            port.Collapse();
        }
        Check();
        var baseline=await port.Look(token);
        Check();
        await CheckFile();
        LaunchAttempted=true;
        port.Launch(Key);
        return new(expected,Key,baseline);
    }
}

// Only messages absent before launch, or reappearing after disappearing, count as new.
public sealed class RunDiagnostics(string baseline,string? approvedSource=null)
{
    static HashSet<string> Errors(string text){
        var analysis=new WatchAnalysis();
        analysis.Analyze(text,Lang.Auto);
        return analysis.History.Select(x=>x.Message).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
    public bool HasBaseline {get;}=!string.IsNullOrWhiteSpace(baseline);
    string? consent=approvedSource;
    public bool TakeFix(string current,bool hasLocalFix){
        var source=Interlocked.Exchange(ref consent,null);
        return HasBaseline && source!=null && source==current && !hasLocalFix;
    }
    readonly HashSet<string> old=Errors(baseline);
    public string Filter(string text){
        var visible=Errors(text);
        old.IntersectWith(visible);
        return string.Join("\n",text.Split('\n').Where(line=>!old.Contains(line.Trim())));
    }
    public bool NewError(string text)=>Errors(Filter(text)).Count>0;
}
