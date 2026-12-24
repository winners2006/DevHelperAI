using System.Text.RegularExpressions;

namespace DeskGuide;

public record ProjectMatch(ProjectNode Node,int Row,int Score,string Why,string Text);
public record ProjectResult(ProjectMatch? Best,string Report)
{
    public IReadOnlyList<ProjectMatch> Files {get;init;}=Array.Empty<ProjectMatch>();
    public IReadOnlyList<string> Metadata {get;init;}=Array.Empty<string>();
}

public static class ProjectSearch
{
    static readonly Dictionary<string,string> Terms=new(){
        ["скид"]="discount",["цен"]="price",["сумм"]="total",["расч"]="calculate",["подсчит"]="calculate",
        ["оплат"]="payment",["платеж"]="payment",["счет"]="invoice",["счёт"]="invoice",["заказ"]="order",
        ["пользова"]="user",["парол"]="password",["вход"]="login",["авторизац"]="auth",["регистрац"]="register",
        ["корзин"]="cart",["товар"]="product",["продаж"]="sales",["отчет"]="report",["отчёт"]="report",
        ["поиск"]="search",["фильтр"]="filter",["список"]="list",["сохран"]="save",["загруз"]="load",
        ["кнопк"]="button",["настрой"]="settings",["доставк"]="delivery",["налог"]="tax",["формат"]="format",
        ["валют"]="currency",["экран"]="screen",["ошибк"]="error",["экспорт"]="export",["печат"]="print",
        ["документ"]="document",["клиент"]="customer",["адрес"]="address",["запрос"]="query",["статус"]="status",
        ["дату"]="date",["сервер"]="server",["уведомлен"]="notification",["тест"]="test"};
    static readonly HashSet<string> Stop=new("исправить исправь изменить измени сделать сделай добавить добавь нужно найти найди проверь проверить функция функцию метод файл файле класс чтобы когда если для при как что это код кода fix the add change please file code method class function".Split(' '));
    static string[] Keywords(string task){
        var words=Regex.Matches(task.ToLowerInvariant(),@"[\p{L}_][\w]{2,70}").Select(m=>m.Value).Where(s=>!Stop.Contains(s));
        return words.SelectMany(w=>new[]{w}.Concat(Terms.Where(k=>w.StartsWith(k.Key,StringComparison.Ordinal)).Select(k=>k.Value)))
            .Distinct().Take(30).ToArray();
    }
    static bool Hit(string text,string word)=>text.Contains(word,StringComparison.OrdinalIgnoreCase);
    static string Stem(ProjectNode node)=>System.IO.Path.GetFileNameWithoutExtension(node.Name);
    static bool Testing(ProjectNode node)=>Regex.IsMatch(node.Path,@"(?i)(^|/)(test|spec)|test(s)?\.|[._]spec\.");
    static int Weight(ProjectNode node,string task,string[] tokens){
        int score=Hit(task,node.Name)?160:0;
        score+=tokens.Sum(t=>Hit(Stem(node),t)?12:Hit(node.Path,t)?4:0);
        if(Testing(node)&&!tokens.Contains("test"))score-=18;
        return score;
    }
    static ProjectMatch Analyze(ProjectNode node,string source,string task,string[] words){
        var lines=source.Split('\n');
        int best=0,row=0;
        string reason=Ui.T("совпадение в имени файла");
        for(int i=0;i<lines.Length;i++){
            var line=lines[i].Trim();
            if(line.Length==0||line.Length>1800||line.StartsWith("//")||line.StartsWith("#"))continue;
            var hits=words.Where(t=>Hit(line,t)).ToArray();
            if(hits.Length==0)continue;
            bool decl=Regex.IsMatch(line,@"(?i)^(?:export\s+|public\s+|private\s+|static\s+|async\s+)*(?:(?:def|function|class|interface|Процедура|Функция)\s+\w+|(?:const|let|var)\s+\w+\s*=|(?!(?:return|await|throw|new)\b)[\w<>?,.]+\s+\w+\s*\()");
            bool reference=Regex.IsMatch(line,@"^(?:import |from |using |export .+ from )");
            int value=hits.Length*9+(decl?36:reference?0:4);
            if(value<=best)continue;
            var symbol=Regex.Matches(line,@"[\p{L}_][\w]*").FirstOrDefault(m=>hits.Any(t=>Hit(m.Value,t)))?.Value;
            reason=(decl?Ui.T("объявление "):reference?Ui.T("импорт "):Ui.T("совпадение в коде "))+(symbol??hits[0]);
            best=value;row=i+1;
        }
        return new(node,row,Weight(node,task,words)+best,reason,source);
    }

    public static async Task<ProjectResult> Find(IProjectPort port,string task,CancellationToken token,Action<string>? progress=null,bool allModules=false)
    {
        if(string.IsNullOrWhiteSpace(task))throw new InvalidOperationException(Ui.T("Сначала опишите задачу."));
        var walk=new ProjectWalk(port,token);
        var words=Keywords(task);
        var files=new Dictionary<string,ProjectNode>(StringComparer.OrdinalIgnoreCase);
        var skip=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var metadata=new HashSet<string>();
        EditorKind editor=EditorKind.Unknown;
        string workspace="";
        await walk.Scan((tree,paths)=>{
            editor=tree.Editor;
            workspace=tree.Workspace;
            skip.UnionWith(tree.Ambiguous);
            metadata.UnionWith(paths);
            foreach(var node in tree.Files){
                if(files.TryGetValue(node.Name,out var other) && other.Path!=node.Path){
                    // При прокрутке верхняя часть пути уходит за границу панели.
                    if(other.Indent!=node.Indent){skip.Add(node.Name);continue;}
                    if(other.Path.EndsWith("/"+node.Path,StringComparison.OrdinalIgnoreCase))continue;
                    if(!node.Path.EndsWith("/"+other.Path,StringComparison.OrdinalIgnoreCase))skip.Add(node.Name);
                }
                files[node.Name]=node;
            }
        },progress);
        if(editor==EditorKind.Unknown)return new(null,Ui.T("Не видно заголовка редактора и дерева проекта. Покажите Explorer, Solution Explorer, Project или панель «Конфигурация» в 1С."));
        string scope=Ui.T("Только распознанные строки. Скрытые и нечитаемые узлы могут отсутствовать, пути восстановлены по отступам.");
        if(editor==EditorKind.Configurator){
            var hits=metadata.Where(p=>words.Any(w=>Hit(p,w))).ToList();
            string overview=(Ui.IsEnglish ? $"{workspace}\nMetadata paths · {metadata.Count}.\n{scope}\n\n" : $"{workspace}\nПутей метаданных · {metadata.Count}.\n{scope}\n\n")+
                (hits.Count>0?Ui.T("По задаче\n")+string.Join("\n",hits)+"\n\n":"")+Ui.T("Дерево 1С\n")+string.Join("\n",metadata);
            if(port is IConfiguratorPort)
                return await ConfiguratorSearch.Find(walk,workspace,metadata,words,overview,allModules,progress,token);
            return new(null,overview){Metadata=metadata.ToArray()};
        }
        var pending=files.Values.Where(n=>!skip.Contains(n.Name)).ToList();
        var read=new List<ProjectMatch>();
        var notes=skip.Select(name=>Ui.T("Пропущен дубль · ")+name).ToList();
        int number=0;
        foreach(var node in pending){
            progress?.Invoke((Ui.IsEnglish ? $"Reading {++number} of {pending.Count} · {node.Path}" : $"Читаю {++number} из {pending.Count} · {node.Path}"));
            var text=await walk.Open(node,number>1);
            if(string.IsNullOrWhiteSpace(text)||text.Length>250000||text.Contains('\0')){
                notes.Add(Ui.T("Пустой, слишком большой или двоичный файл · ")+node.Path);continue;
            }
            read.Add(Analyze(node,text,task,words));
        }
        if(read.Count==0)return new(null,Ui.T("Нет доступных однозначных исходников. Проверьте дерево и масштаб.\n")+string.Join("\n",notes));
        var rank=read.OrderByDescending(r=>r.Score).ToList();
        var best=rank.First();
        bool sure=best.Score>=10 && (rank.Count==1 || best.Score-rank[1].Score>=5);
        var report=new List<string>{
            sure?(Ui.IsEnglish ? $"Target · {best.Node.Path}" : $"Цель · {best.Node.Path}")+(best.Row>0?(Ui.IsEnglish ? $" · line {best.Row}" : $" · строка {best.Row}"):"")+" · "+best.Why:
                Ui.T("Несколько вариантов или слабые совпадения. Проверьте выбор файлов."),
            (Ui.IsEnglish ? $"Read · {read.Count}. Skipped during verification · {notes.Count}." : $"Прочитано · {read.Count}. Пропущено при проверке · {notes.Count}."),scope};
        report.AddRange(notes);
        var names=pending.GroupBy(Stem,StringComparer.OrdinalIgnoreCase).Where(g=>g.Key.Length>2)
            .ToDictionary(g=>g.Key,g=>g.Select(n=>n.Name),StringComparer.OrdinalIgnoreCase);
        foreach(var item in rank){
            token.ThrowIfCancellationRequested();
            var refs=Regex.Matches(item.Text,@"[\p{L}_][\w]*").Select(m=>m.Value).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(names.ContainsKey).SelectMany(k=>names[k]).Where(n=>n!=item.Node.Name).ToList();
            report.Add(item.Node.Path+(item.Row>0?" · "+item.Row:"")+" · "+(item.Score<=0?Ui.T("слабое совпадение"):item.Why)+
                (refs.Count>0?" → "+string.Join(", ",refs):""));
        }
        if(sure && read[^1]!=best && !RemoteStep.Same(best.Text,await walk.Open(best.Node)))
            throw new InvalidOperationException(Ui.T("Выбранный файл изменился. Повторите анализ."));
        return new(sure?best:null,string.Join("\n",report)){Files=rank};
    }
}
