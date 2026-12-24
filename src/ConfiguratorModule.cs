using System.Text.RegularExpressions;

namespace DeskGuide;

internal sealed class NoClipboardText():InvalidOperationException(Ui.T("Нет нового текста от RDP. Проверьте курсор и обмен в обе стороны."));
internal sealed class ModuleUnavailable(string reason):InvalidOperationException(reason);

internal interface IConfiguratorPort
{
    Task OpenModule(ProjectNode row,ConfiguratorModule module,CancellationToken token);
    Task PasteModule(string value,Func<Task> verify,CancellationToken token);
}

internal sealed record ConfiguratorModule(string TreePath,string Type,string Owner,string Role,string Form="")
{
    static readonly Dictionary<string,string> Types=new(StringComparer.OrdinalIgnoreCase){
        ["Документы"]="Документ",["Справочники"]="Справочник",["Отчеты"]="Отчет",["Отчёты"]="Отчет",
        ["Обработки"]="Обработка",["Бизнес-процессы"]="БизнесПроцесс",["Задачи"]="Задача",
        ["Планы видов характеристик"]="ПланВидовХарактеристик",["Планы счетов"]="ПланСчетов",
        ["Планы обмена"]="ПланОбмена",["Планы видов расчета"]="ПланВидовРасчета",
        ["Регистры сведений"]="РегистрСведений",["Регистры накопления"]="РегистрНакопления",
        ["Регистры бухгалтерии"]="РегистрБухгалтерии",["Регистры расчета"]="РегистрРасчета"
    };
    public bool IsForm=>Form!="";
    public string Id=>Type+"."+Owner+(Type=="ОбщаяФорма"?"":IsForm?".Форма."+Form:"")+"."+Role;
    public string Command=>Role switch{
        "МодульОбъекта"=>"Открыть модуль объекта",
        "МодульМенеджера"=>"Открыть модуль менеджера",
        "МодульНабораЗаписей"=>"Открыть модуль набора записей",
        _=>""
    };
    public ProjectNode Document(string workspace)=>new(Id+".bsl",Id,EditorKind.Configurator,workspace,0,0){Module=this};
    static bool Identifier(string value)=>Regex.IsMatch(value,@"^[\p{L}_][\w]*$");
    public static IEnumerable<ConfiguratorModule> FromPath(string path){
        var a=path.Split('/');
        if(a.Length<2 || !Identifier(a[^1]))yield break;
        if(a[^2]=="Общие модули"){yield return new(path,"ОбщийМодуль",a[^1],"Модуль");yield break;}
        if(a[^2]=="Общие формы"){yield return new(path,"ОбщаяФорма",a[^1],"Модуль",a[^1]);yield break;}
        if(a.Length>=4 && a[^2]=="Формы" && Identifier(a[^3]) && Types.TryGetValue(a[^4],out var parent)){
            yield return new(path,parent,a[^3],"Модуль",a[^1]);yield break;
        }
        if(!Types.TryGetValue(a[^2],out var type))yield break;
        yield return new(path,type,a[^1],type.StartsWith("Регистр")?"МодульНабораЗаписей":"МодульОбъекта");
        yield return new(path,type,a[^1],"МодульМенеджера");
    }

    // Принимаем только заголовок главного окна. Подпись вкладки может быть неактивной.
    public static (string Base,string Active) Title(string title){
        var text=title.Trim();
        var match=Regex.Match(text,@"^(?<base>[^\[\]]+?)\s+[-–—]\s*\[(?<active>[^\[\]]+)\]\s*\*?$");
        if(!match.Success)return (text.TrimEnd(' ','*'),"");
        return (match.Groups["base"].Value.TrimEnd(' ','*'),match.Groups["active"].Value.Trim(' ','*'));
    }
    string Human=>Type switch{
        "ОбщийМодуль"=>"Общий модуль "+Owner,
        "ОбщаяФорма"=>"Общая форма "+Owner,
        _=>Type+" "+Owner+(IsForm?": Форма "+Form:"")
    };
    public string Label=>IsForm?Human.Replace(": Форма ","\nФорма · "):Command==""?Human:Human+"\n"+Command[8..];
    static string Compact(string text)=>Regex.Replace(Regex.Replace(text.Trim(),@"\s*([.:])\s*","$1"),@"\s+"," ");
    static bool Same(string a,string b)=>Compact(a).Equals(Compact(b),StringComparison.OrdinalIgnoreCase);
    public bool FormTitle(string text)=>IsForm && (Same(text,Human) || Same(text,Id[..^7]) || Same(text,Id[..^7]+".Форма"));
    public bool Confirmed(string text){
        string role=Command==""?"Модуль":Command[8..];
        return Same(text,Id) || Same(text,Human+": "+role) ||
            (Type=="ОбщийМодуль" && (Same(text,Human)||Same(text,Id[..^7]))) ||
            (IsForm && Same(text,Id[..^7]+".Форма.Модуль"));
    }
    public static bool Stable(ProjectTree tree,string workspace)=>tree.Editor==EditorKind.Configurator &&
        tree.Workspace==workspace && !workspace.Contains('[') && !workspace.Contains(']') &&
        !Regex.IsMatch(workspace,@"^Конфигуратор\s*·\s*Конфигурация$",RegexOptions.IgnoreCase);
    public bool Matches(ProjectFrame frame,ProjectTree tree,string workspace){
        if(!Stable(tree,workspace) || frame.Words.Count(w=>w.Top<frame.Height*.21 &&
            Regex.IsMatch(w.Text,@"\bКонфигуратор\b",RegexOptions.IgnoreCase))!=1)return false;
        if(Confirmed(tree.ActiveFile))return true;
        return FormTitle(tree.ActiveFile) && Tab(frame)!=null && CodeLine(frame)!=null;
    }
    public static ProjectWord? Tab(ProjectFrame frame){
        var tabs=frame.Words.Where(w=>w.Top>frame.Height*.52 && w.Left>frame.Width*.13 &&
            Same(w.Text,"Модуль") && frame.Words.Any(f=>Same(f.Text,"Форма") &&
            Math.Abs(f.Top-w.Top)<8 && f.Left<w.Left && w.Left-f.Left<240)).ToArray();
        return tabs.Length==1?tabs[0]:null;
    }
    public static ProjectWord? CodeLine(ProjectFrame frame)=>frame.Words.FirstOrDefault(w=>
        w.Left>frame.Width*.15 && w.Top>frame.Height*.12 && w.Top<frame.Height*.93 &&
        Regex.IsMatch(w.Text,@"^\s*(?:\d+\s+)?(?:(?:Процедура|Функция|Procedure|Function)\s+[\p{L}_]\w*\s*\(|(?:КонецПроцедуры|КонецФункции|EndProcedure|EndFunction)\b)",RegexOptions.IgnoreCase));
}
