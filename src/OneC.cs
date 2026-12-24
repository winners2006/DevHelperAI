using System.IO;
using System.Text.RegularExpressions;

namespace DeskGuide;

// Store only evidence from this task. A window cannot prove that a document exists.
public sealed class OneCContext
{
    public string Configuration {get; private set;}="";
    public string Version {get; private set;}="";
    public string Source {get; private set;}="";
    public HashSet<string> Documents {get;}=new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Fields {get;}=new(StringComparer.OrdinalIgnoreCase);
    private bool different;
    private string exactDocument="";
    public bool Conflict => different || Documents.Count>1;
    public int Screens {get; private set;}
    static readonly string[] Extra = ["Организация","Контрагент","Партнер","СуммаДокумента","ВалютаДокумента","Склад"];
    static readonly string[] Families = ["Бухгалтерия предприятия","Управление торговлей","Комплексная автоматизация",
        "ERP Управление предприятием","Управление нашей фирмой","Розница","Управление производственным предприятием"];
    static readonly string[] Sales = ["РеализацияТоваровУслуг","РеализацияТоваровИУслуг","РеализацияТоваров"];
    static string Key(string s)=>Regex.Replace(s.ToLowerInvariant().Replace('ё','е'),@"[^а-яa-z0-9_]","");
    public static bool IsTask(string text)
    {
        var key=Key(text);
        return key.Contains("отчет") && key.Contains("реализац") &&
            (key.Contains("товар")||key.Contains("проведен")) &&
            (key.Contains("напис")||key.Contains("подготов")||key.Contains("сформир")||
             key.Contains("созда")||key.Contains("разработ")||key.Contains("сдела")||key.Contains("отчетпо"));
    }

    void AddConfiguration(string name,string version,string source)
    {
        if((Configuration!="" && Key(Configuration)!=Key(name)) ||
           Version!="" && version!="" && Version!=version){
            different=true; return;
        }
        if(Configuration=="" || source=="О программе"){
            Configuration=name; Source=source;
        }
        if(version.Length>0) Version=version;
    }
    void ReadStructure(string text)
    {
        var rows=text.Trim().Replace("\r","").Split('\n',StringSplitOptions.TrimEntries);
        static InvalidDataException Bad()=>new("Скопируйте всё поле «Структура для DeskGuide» от DG1C-BEGIN до DG1C-END. Сведения не добавлены.");
        static string Value(string row,string prefix,string pattern){
            if(!row.StartsWith(prefix,StringComparison.Ordinal) || !Regex.IsMatch(row[prefix.Length..],pattern))throw Bad();
            return row[prefix.Length..];
        }
        if(rows.Length<5 || rows.Length>5+Extra.Length || rows[0]!="DG1C-BEGIN" || rows[^1]!="DG1C-END")throw Bad();
        const string identifier=@"^[а-яА-ЯёЁa-zA-Z_][а-яА-ЯёЁa-zA-Z_0-9]{0,149}$";
        var name=Value(rows[1],"База=",identifier);
        var version=Value(rows[2],"Версия=",@"^(?:[0-9]{1,6}(?:\.[0-9]{1,6}){0,5})?$");
        var document=Value(rows[3],"Документ=",identifier);
        var fields=rows[4..^1].Select(r=>Value(r,"Поле=",identifier)).ToArray();
        if(fields.Any(f=>!Extra.Contains(f)) || fields.Distinct().Count()!=fields.Length)throw Bad();

        AddConfiguration(name,version,"Обработка 1С");
        Screens++;
        if(different)return;
        Source="Обработка 1С";
        exactDocument=document;
        Documents.Add(document);
        Fields.UnionWith(fields);
    }

    public void Read(string text)
    {
        if(string.IsNullOrWhiteSpace(text)) return;
        if(text.TrimStart().StartsWith("DG1C-BEGIN",StringComparison.Ordinal) ||
           text.TrimEnd().EndsWith("DG1C-END",StringComparison.Ordinal)){
            ReadStructure(text);
            return;
        }
        Screens++;
        var lines=text.Replace("\r","").Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        for(int i=0;i<lines.Length;i++){
            var line=lines[i];
            if(line.Length>350) continue;
            var label=Regex.Match(line,@"(?i)^(?:имя\s+конфигурации|конфигурация)\s*(?:[:：\-]\s*(.*)|$)");
            if(label.Success && label.Groups[1].Value=="" && i+1<lines.Length)
                line=lines[i+1];
            else if(label.Success) line=label.Groups[1].Value;
            var family=Families.FirstOrDefault(x=>Key(line).Contains(Key(x)));
            bool title=Regex.IsMatch(line,@"(?i)конфигуратор|1[сc]\s*:\s*предприятие|редакция");
            if(line.Length>350) continue;
            bool labelled=label.Success && (lines[i].Contains(':') || lines[i].Contains('：') || lines[i].Contains('-') || family!=null);
            if(labelled || (family!=null && (title || i<3 || Key(line)==Key(family)))){
                var clean=Regex.Replace(line,@"(?<=\d)\s*\.\s*(?=\d)",".");
                var v=Regex.Match(clean,@"(?<![\d.])\d{1,4}\.\d{1,4}\.\d{1,5}\.\d{1,6}(?![\d.])");
                string name=family??Regex.Split(clean,@"(?i)\s*[,()]|\s+редакци[яи]\b|\s+\d")[0].Trim();
                if(Regex.IsMatch(name,@"^[а-яА-ЯёЁa-zA-Z][а-яА-ЯёЁa-zA-Z0-9_ \-]{2,80}$")
                    && !Regex.IsMatch(name,@"(?i)^(документы|пользователь|конфигуратор|предприятие|платформа|справочники|отч[её]ты|база)$"))
                    AddConfiguration(name, v.Success&&!v.Value.StartsWith("8.3.")?v.Value:"",label.Success?"О программе":"заголовок окна");
            }
            var key=Key(lines[i]);
            foreach(var doc in Sales)
                if(key==Key(doc) || key=="документ"+Key(doc) || key=="документы"+Key(doc) || key=="имя"+Key(doc))
                    Documents.Add(doc);
            // Explicit technical names are hints only. The query uses the runtime metadata name.
            var obj=Regex.Match(lines[i],@"(?i)^документ\s*[.:]\s*([а-яёa-z_][а-яёa-z_0-9]{2,79})$");
            if(obj.Success && Key(obj.Groups[1].Value).Contains("реализац") &&
                Key(obj.Groups[1].Value).Contains("товар")) {exactDocument=obj.Groups[1].Value;Documents.Add(exactDocument);}
            foreach(var f in Extra)
                if(key==Key(f)||key=="реквизит"+Key(f)) Fields.Add(f);
        }
    }

    public string Generate()
    {
        if(Conflict) throw new InvalidOperationException("Разные конфигурации или документы. Очистите сеанс и покажите свойства одного документа.");
        using var stream=typeof(OneCContext).Assembly.GetManifestResourceStream("DeskGuide.Report.bsl")!;
        using var reader=new StreamReader(stream);
        string fields=string.Join(",",Extra.OrderByDescending(Fields.Contains));
        return reader.ReadToEnd().Replace("@@CONFIG@@",Key(Configuration))
            .Replace("@@VERSION@@",Version).Replace("@@DOC@@",exactDocument)
            .Replace("@@FIELDS@@",fields);
    }
}
