using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Globalization;

namespace DeskGuide;

public record ProjectWord(string Text,int Left,int Top,int Width,int Height);
public record ProjectFrame(int Width,int Height,IReadOnlyList<ProjectWord> Words){
    internal IReadOnlyList<ProjectWord> Underlines{get;init;}=Array.Empty<ProjectWord>();
    internal IReadOnlyList<ProjectWord> Tokens{get;init;}=Array.Empty<ProjectWord>();
}
public enum EditorKind { Unknown,VsCode,VisualStudio,JetBrains,Configurator }
public record ProjectNode(string Name,string Path,EditorKind Editor,string Workspace,int X,int Y,bool Folder=false)
{
    internal ConfiguratorModule? Module {get;init;}
    public int Indent {get;init;}=X;
    public bool Matches(ProjectFrame frame){
        var tree=ProjectTree.Parse(frame);
        if(Editor==EditorKind.Configurator)return !Folder && Module!=null && Module.Matches(frame,tree,Workspace);
        return !Folder && tree.Editor==Editor && tree.Workspace==Workspace &&
            tree.ActiveFile.Equals(Name,StringComparison.OrdinalIgnoreCase) &&
            tree.Files.Count(n=>n.Path.Equals(Path,StringComparison.OrdinalIgnoreCase))==1;
    }
}
public record ProjectTree(EditorKind Editor,string Workspace,string ActiveFile,List<ProjectNode> Files,List<ProjectNode> Folders)
{
    public List<ProjectNode> ScrollOnly {get;init;}=new();
    public List<ProjectNode> Metadata {get;init;}=new();
    public HashSet<string> Ambiguous {get;init;}=new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<ProjectNode> Rows=>Files.Concat(Folders).Concat(Metadata).Concat(ScrollOnly).Distinct().OrderBy(n=>n.Y);
    const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    const string Filename=@"[\p{L}\d_][\p{L}\d_.-]{0,95}\.(?:cs|py|dart|js|ts|bsl)";
    static readonly Regex Source=new("^"+Filename+"$",Flags);
    static readonly Regex Label=new(@"^(?:src|source|lib|app|core|modules?|views?|controllers?|services?|models?|components?|pages?|features?|tests?|screens?|routes?|domain|data|utils?|api|ui|backend|frontend|packages?|logic|handlers?|repositories|widgets?|helpers?|shared|common|business|forms?|reports?|billing|orders?|payments?|sales|auth|отчеты|обработки|формы|модули)$",Flags);
    static readonly Regex Skip=new(@"(?:secret|credential|password|privatekey|token|apikey|secrets?|\.g\.|\.gen\.|\.designer\.|\.min\.|\.generated\.|\.d\.ts|\.freezed\.|^env\.|^settings\.|^config\.|^key\.)",Flags);
    static string Clean(string s)=>s.Trim(' ','▸','▾','>','›','∨','»','•','◆','-','+','|','·').Trim();
    static string TitleFile(string s){
        var matches=Regex.Matches(s,@"(?<![\w.-])("+Filename+@")(?![\w.-])",Flags);
        return matches.Count==1?matches[0].Groups[1].Value:"";
    }
    static ProjectTree Configuration(ProjectFrame frame,ProjectWord title){
        int w=frame.Width,h=frame.Height;
        var side=frame.Words.Where(x=>x.Top>title.Top && x.Top<h*.38 && x.Left<w*.24 &&
            Regex.IsMatch(Clean(x.Text),@"^Конфигурация(?:\s*[:—-]\s*[\w .-]+)?$",Flags))
            .OrderBy(x=>x.Top).LastOrDefault();
        if(side==null)return new(EditorKind.Unknown,"","",new(),new());
        var (basis,active)=ConfiguratorModule.Title(title.Text);
        string workspace=basis+" · "+Clean(side.Text);
        var tree=new ProjectTree(EditorKind.Configurator,workspace,active,new(),new());
        var parents=new Stack<(int left,string name)>();
        foreach(var row in frame.Words.Where(x=>x.Top>side.Top+side.Height && x.Top<h*.94 &&
            x.Left<Math.Min(w*.29,side.Left+w*.19) && x.Left+x.Width<w*.43 && x.Height is >=7 and <54).OrderBy(x=>x.Top)){
            string name=Clean(row.Text);
            if(Regex.IsMatch(name,@"^(?:Свойства|Служебные сообщения|Окно сообщений|Поиск по конфигурации|Результаты поиска|Синтакс-помощник|Стек вызовов|Табло)\b",Flags))break;
            if(!Regex.IsMatch(name,@"^[\p{L}_][\w -]{0,120}$"))continue;
            while(parents.Count>0 && row.Left<=parents.Peek().left+4)parents.Pop();
            string path=string.Join("/",parents.Reverse().Select(p=>p.name).Append(name));
            var node=new ProjectNode(name,path,tree.Editor,workspace,row.Left+Math.Min(38,row.Width/2),row.Top+row.Height/2,true){Indent=row.Left};
            tree.Metadata.Add(node);
            parents.Push((row.Left,name));
        }
        // Даже у объекта с произвольным названием могут быть дочерние узлы.
        tree.Folders.AddRange(tree.Metadata.GroupBy(x=>x.Path).Where(g=>g.Count()==1).Select(g=>g.First()));
        return tree;
    }
    public static ProjectTree Parse(ProjectFrame frame)
    {
        var w=frame.Width;var h=frame.Height;
        var top=frame.Words.Where(x=>x.Top<h*.21).OrderBy(x=>x.Top).ToList();
        var config=top.FirstOrDefault(x=>Regex.IsMatch(x.Text,@"(?:^|[\s-])Конфигуратор(?:$|[\s:—-])",Flags));
        if(config!=null)return Configuration(frame,config);
        var title=top.FirstOrDefault(x=>Regex.IsMatch(x.Text,@"\b(Visual Studio Code|VS Code|Visual Studio|PyCharm|Rider|IntelliJ IDEA|Android Studio|WebStorm)\b",Flags));
        ProjectTree Empty()=>new(EditorKind.Unknown,"","",new(),new());
        if(title==null)return Empty();
        var editor=Regex.IsMatch(title.Text,"Visual Studio Code|VS Code",Flags)?EditorKind.VsCode:
            Regex.IsMatch(title.Text,"Visual Studio",Flags)?EditorKind.VisualStudio:EditorKind.JetBrains;
        string heading=editor switch{
            EditorKind.VsCode=>@"^(EXPLORER|ПРОВОДНИК)(\s|$)",
            EditorKind.VisualStudio=>@"^(Solution Explorer|Обозреватель решений)(\s|$)",
            _=>@"^(Project|Solution|Проект|Решение)(\s|$)"};
        var side=frame.Words.Where(x=>x.Top<h*.36 && (x.Left<w*.24 || x.Left>w*.60) &&
            Regex.IsMatch(Clean(x.Text),heading,Flags)).OrderBy(x=>x.Top).FirstOrDefault();
        if(side==null)return Empty();
        bool right=side.Left>w/2;
        bool InTree(ProjectWord x)=>right?x.Left>=side.Left-45:x.Left<Math.Min(w*.31,side.Left+w*.18);
        var rows=frame.Words.Where(x=>InTree(x)&&x.Top>side.Top+side.Height/2 && x.Top<h*.94 &&
            x.Height>=7 && x.Height<65 && x.Width<w*.34).OrderBy(x=>x.Top).ToList();
        var active=TitleFile(title.Text);
        if(active==""){
            var tabs=top.Where(x=>!InTree(x) && x.Top>title.Top).Select(x=>TitleFile(x.Text))
                .Where(x=>x!="").Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            if(tabs.Length==1)active=tabs[0];
        }
        var workspace=Regex.Replace(title.Text,Filename,"",Flags).Trim(' ','*','•','-','–','—','●');
        var files=new List<ProjectNode>();
        var scrollOnly=new List<ProjectNode>();
        var folders=new List<ProjectNode>();
        var parents=new Stack<(int left,string name,bool skip)>();
        bool openEditors=false;
        foreach(var row in rows){
            string name=Clean(row.Text);
            if(Regex.IsMatch(name,@"^(OUTLINE|TIMELINE|СИМВОЛЫ|СТРУКТУРА|TERMINAL|PROBLEMS|OUTPUT|ТЕРМИНАЛ)\b",Flags))break;
            if(Regex.IsMatch(name,@"^(OPEN EDITORS|ОТКРЫТЫЕ РЕДАКТОРЫ)",Flags)){openEditors=true;continue;}
            if(openEditors && Source.IsMatch(name))continue;
            if(openEditors)openEditors=false;
            while(parents.Count>0 && row.Left<=parents.Peek().left+4)parents.Pop();
            bool hidden=parents.Any(p=>p.skip);
            if(Regex.IsMatch(name,@"^[\p{L}\d_.-]+\.[\w]{1,12}$") && !Source.IsMatch(name))
                scrollOnly.Add(new(name,name,editor,workspace,row.Left+row.Width/2,row.Top+row.Height/2));
            if(Regex.IsMatch(name,@"^(node_modules|obj|bin|dist|build|\.git|\.venv|vendor|generated|secrets|credentials|\.idea)$",Flags)){
                parents.Push((row.Left,name,true));continue;
            }
            bool folder=Label.IsMatch(name) ||
                (row.Left>=side.Left+8 && Regex.IsMatch(name,@"^[\p{L}_][\w-]{0,80}$") &&
                 !Regex.IsMatch(name,@"^(Search|Filter|Properties|Preview|Debug|Run|Поиск|Фильтр|Свойства|Запуск|Отладка)$",Flags)) ||
                (Regex.IsMatch(row.Text,@"^\s*[▸▾>›∨»+-]") &&
                Regex.IsMatch(name,@"^[\p{L}_][\w -]{0,80}$"));
            if(!folder&&!Source.IsMatch(name)){
                if(Regex.IsMatch(name,@"^[\p{L}_][\w-]{1,45}$"))parents.Push((row.Left,name,hidden));
                continue;
            }
            if(hidden||Skip.IsMatch(name))continue;
            var path=string.Join("/",parents.Reverse().Select(p=>p.name).Append(name));
            var node=new ProjectNode(name,path,editor,workspace,row.Left+row.Width/2,row.Top+row.Height/2,folder){Indent=row.Left};
            if(folder){
                parents.Push((row.Left,name,false));
                folders.Add(node);
            }else files.Add(node);
        }
        static List<ProjectNode> Unique(List<ProjectNode> source)=>source.GroupBy(n=>n.Name,StringComparer.OrdinalIgnoreCase)
            .Where(g=>g.Count()==1).Select(g=>g.First()).ToList();
        return new(editor,workspace,active,Unique(files),Unique(folders)){
            ScrollOnly=scrollOnly,
            Ambiguous=files.GroupBy(n=>n.Name,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1)
                .Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase)};
    }
}

public static partial class Capture
{
    // Широкие пустые промежутки мешают OCR видеть короткие заголовки и номера строк.
    // Убираем только пустые столбцы изображения, координаты возвращаем в исходное окно.
    static async Task ReadTable(byte[] pixels,int width,int height,List<ProjectWord> parts,OcrEngine engine,CancellationToken token){
        var starts=parts.Where(w=>w.Text=="Номенклатура" && parts.Any(q=>
            Math.Abs(q.Top-w.Top)<w.Height && q.Left>w.Left)).ToArray();
        if(starts.Length!=1)return;
        var header=starts[0];
        int top=Math.Max(0,header.Top-header.Height),bottom=Math.Min((int)(height*.94),header.Top+header.Height*32);
        int h=bottom-top;
        var columns=new List<int>();
        int gap=0;
        for(int x=0;x<width;x++){
            if(x%128==0)token.ThrowIfCancellationRequested();
            int dark=0;
            for(int y=top;y<bottom;y++){
                int i=(y*width+x)*4;
                if(pixels[i]+pixels[i+1]+pixels[i+2]<490)dark++;
            }
            gap=dark>0?0:gap+1;
            if(gap<=Math.Max(header.Height,12))columns.Add(x);
        }
        int w=columns.Count;
        if(w<50 || w>=width-10)return;
        byte[] strip=new byte[w*h*4];
        for(int y=0;y<h;y++){
            for(int x=0;x<w;x++){
                int from=((top+y)*width+columns[x])*4,to=(y*w+x)*4;
                strip[to]=pixels[from];strip[to+1]=pixels[from+1];strip[to+2]=pixels[from+2];
            }
        }
        using var image=SoftwareBitmap.CreateCopyFromBuffer(strip.AsBuffer(),BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore);
        var read=await engine.RecognizeAsync(image).AsTask(token);
        foreach(var line in read.Lines)foreach(var word in line.Words){
            var box=word.BoundingRect;
            int left=columns[Math.Clamp((int)box.Left,0,w-1)],right=columns[Math.Clamp((int)box.Right-1,0,w-1)]+1;
            int y=top+(int)box.Top;
            if(y<header.Top-header.Height/2 || right-left>box.Width+3)continue;
            if(parts.Any(p=>Math.Abs(p.Top-y)<header.Height*.65 && p.Left<right && p.Left+p.Width>left))continue;
            parts.Add(new(word.Text,left,y,right-left,(int)box.Height));
        }
    }
    public static async Task<ProjectFrame> Project(nint hwnd,Func<bool> ready,CancellationToken token,bool russianOnly=false)
    {
        if(!captureSlot.Wait(0))throw new InvalidOperationException(Ui.T("Захват окна занят."));
        var (pixels,width,height)=await Task.Run(()=>{
            try{token.ThrowIfCancellationRequested();return Read(hwnd,ready);}
            finally{captureSlot.Release();}
        }).WaitAsync(TimeSpan.FromSeconds(8),token);
        using var bmp=SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(),BitmapPixelFormat.Bgra8,width,height,BitmapAlphaMode.Ignore);
        List<ProjectWord> words=new();
        var parts=new List<ProjectWord>();
        foreach(var tag in russianOnly?new[]{"ru-RU"}:new[]{"en-US","ru-RU"}){
            token.ThrowIfCancellationRequested();
            if(!ready())throw new OperationCanceledException();
            var engine=OcrEngine.TryCreateFromLanguage(new Language(tag));
            if(engine==null)continue;
            var result=await engine.RecognizeAsync(bmp).AsTask(token);
            List<ProjectWord> native=new();
            foreach(var line in result.Lines){
                var tokens=line.Words;
                if(tokens.Count==0)continue;
                if(russianOnly)foreach(var part in tokens){
                    var rect=part.BoundingRect;
                    parts.Add(new(part.Text,(int)rect.Left,(int)rect.Top,(int)rect.Width,(int)rect.Height));
                }
                var first=tokens[0].BoundingRect;
                var last=tokens[^1].BoundingRect;
                var text=Regex.Replace(line.Text,@"\s*\.\s*(?=(?:cs|py|js|ts|bsl|dart)\b)",".",RegexOptions.IgnoreCase);
                if(tag=="ru-RU" && first.Top<height*.20 && tokens.Count>1 &&
                    tokens.Any(w=>w.Text is "Файл" or "Правка" or "Конфигурация" or "Отладка" or "Сервис")){
                    foreach(var word in tokens.Where(w=>w.Text is "Текст" or "Сервис")){
                        var b=word.BoundingRect;
                        native.Add(new(word.Text,(int)b.Left,(int)b.Top,(int)b.Width,(int)b.Height));
                    }
                }
                if(tag=="ru-RU" && tokens.Count==2 && tokens[0].Text=="Форма" && tokens[1].Text=="Модуль"){
                    foreach(var word in tokens){
                        var bounds=word.BoundingRect;
                        native.Add(new(word.Text,(int)bounds.Left,(int)bounds.Top,(int)bounds.Width,(int)bounds.Height));
                    }
                    continue;
                }
                native.Add(new(text,(int)first.Left,(int)first.Top,(int)(last.Right-first.Left),(int)first.Height));
                if(tag=="ru-RU" && !Regex.IsMatch(text,@"[а-яА-ЯёЁ]"))continue;
                if(tag=="ru-RU" && !Regex.IsMatch(text,@"^(?:ПРОВОДНИК|ОБОЗРЕВАТЕЛЬ РЕШЕНИЙ|ПРОЕКТ|РЕШЕНИЕ|[\w-]+\.bsl)\b",RegexOptions.IgnoreCase))continue;
                words.Add(new(text,(int)first.Left,(int)first.Top,(int)(last.Right-first.Left),(int)first.Height));
            }
            if(russianOnly)await ReadTable(pixels,width,height,parts,engine,token);
            if(tag=="ru-RU" && (russianOnly || ProjectTree.Parse(new(width,height,native)).Editor==EditorKind.Configurator))words=native;
            if(ProjectTree.Parse(new(width,height,words)).Editor!=EditorKind.Unknown)break;
        }
        token.ThrowIfCancellationRequested();
        if(!ready())throw new OperationCanceledException();
        if(!russianOnly)return new(width,height,words);
        var lines=await Task.Run(()=>DocumentForm.RedLines(pixels,width,height,token),token);
        if(!ready())throw new OperationCanceledException();
        return new(width,height,words){Tokens=parts,Underlines=lines};
    }
}
