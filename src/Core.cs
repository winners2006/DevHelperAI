using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeskGuide;

public enum Mode { Economy, Ollama, Cloud, Server }
public record Profile(string Job = "", string Habits = "", string Preferences = "")
{
    [System.Text.Json.Serialization.JsonIgnore] public string Details => (Ui.IsEnglish ? $"Occupation: {Job}\nHabits: {Habits}\nPreferences: {Preferences}" : $"Профессия: {Job}\nПривычки: {Habits}\nПредпочтения: {Preferences}");
}
public record Options
{
    public string UiLanguage {get;set;} = "ru";
    public Mode Mode {get;set;}
    public Profile User {get;set;} = new();
    public string LocalModel {get;set;} = "qwen3.5:0.8b";
    public string CloudUrl {get;set;} = CloudPreset.Default.Address;
    public string CloudModel {get;set;} = CloudPreset.Default.Model;
    public string ServerUrl {get;set;} = "";
    public string ServerModel {get;set;} = "";
}
public record Draft(string Kind,string Reason,string Body)
{
    public string Title => Kind switch {"check"=>Ui.T("Проверка данных"),"tasks"=>Ui.T("Список задач"),_=>Ui.T("Сводка")};
    public string Text => $"{Title}\n{Reason}\n\n{Body}";
}
public class Storage(string root)
{
    public string Folder => Path.Combine(root,"Черновики");
    string Config => Path.Combine(root,"settings.json");
    public Options Load(){
        if(!File.Exists(Config)) return new();
        var o = JsonSerializer.Deserialize<Options>(File.ReadAllText(Config));
        if(o?.User == null || !Enum.IsDefined(o.Mode)) throw new InvalidDataException();
        if(o.UiLanguage!="en")o.UiLanguage="ru";
        return o;
    }
    public void Save(Options o){
        Directory.CreateDirectory(root);
        var tmp = Config + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(o));
        File.Move(tmp,Config,true);
    }
    public string SaveDraft(Draft d){
        Directory.CreateDirectory(Folder);
        var name = $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff} {d.Title} {Guid.NewGuid().ToString("N")[..6]}.txt";
        using var file = new StreamWriter(new FileStream(Path.Combine(Folder,name), FileMode.CreateNew));
        file.Write(d.Text);
        return name;
    }
}

public static class Rules
{
    const RegexOptions Flags=RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    public static Draft Evaluate(string text, Profile profile)
    {
        var lines = text.Replace("\r","").Split('\n').Where(s=>!string.IsNullOrWhiteSpace(s)).ToArray();
        if(lines.Length==0) throw new ArgumentException(Ui.T("Добавьте текст для анализа."));
        var prefs=profile.Details;
        int max = Regex.IsMatch(prefs,@"кратк|коротк|сжато",Flags)? 3 :
            Regex.IsMatch(prefs,@"подробн|детальн",Flags)? 10 : 5;
        bool financial=Regex.IsMatch(profile.Job, "аналитик|бухгалтер|финанс|экономист|аудитор",Flags);
        bool deadlines=Regex.IsMatch(prefs, "срок|дедлайн|менеджер|руководитель",Flags);
        var errors=new List<string>();
        var seen=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        int rows=0;
        int? fields=null;
        for(int i=0;i<lines.Length;i++){
            var line=lines[i];
            var refNo=(Ui.IsEnglish ? $"Line {i+1}" : $"Строка {i+1}");
            var err=Regex.Match(line,@"#(ДЕЛ/0!|DIV/0!|Н/Д|N/A|REF!|ССЫЛКА!|VALUE!|ЗНАЧ!|ИМЯ\?|NAME\?|ЧИСЛО!|NUM!|NULL!|ПУСТО!)",Flags);
            if(err.Success) errors.Add((Ui.IsEnglish ? $"{refNo} — error {err.Value}" : $"{refNo} — ошибка {err.Value}"));
            var sep=line.Contains('\t')?'\t':line.Contains(';')?';':'|';
            if(line.Contains(sep)){
                var cells=line.Split(sep);
                fields??=cells.Length;
                if(fields!=cells.Length) errors.Add((Ui.IsEnglish ? $"{refNo} — {cells.Length} fields, compared with {fields} on the first line." : $"{refNo} — {cells.Length} полей, в первой строке {fields}."));
                for(int j=0;j<cells.Length;j++)
                    if(string.IsNullOrWhiteSpace(cells[j])) errors.Add((Ui.IsEnglish ? $"{refNo} — empty field {j+1}." : $"{refNo} — пустое поле {j+1}."));
                if(!seen.TryAdd(line.Trim(),i+1)) errors.Add((Ui.IsEnglish ? $"{refNo} — possible duplicate of line {seen[line.Trim()]}." : $"{refNo} — возможный повтор строки {seen[line.Trim()]}."));
                rows++;
            } else if(Regex.Matches(line,@"(?<!\w)\d+(?:[.,]\d+)?").Count>=2) rows++;
        }
        bool table = rows >= 2 || (financial && rows>0);
        if(errors.Count!=0 || table){
            string reason=errors.Count>0 ? (Ui.IsEnglish ? $"Issues found: {errors.Count}." : $"Обнаружено замечаний: {errors.Count}.") :
                financial ? Ui.T("Числовые данные важны для вашей профессии.") : Ui.T("Текст похож на таблицу.");
            string body=errors.Count>0? string.Join("\n",errors.Take(max)) :
                Ui.T("Явных ошибок в распознанном тексте не найдено. Сверьте итоги с оригиналом.");
            return new("check",reason,body+Ui.T("\n\nПроверен только текст. Формулы и скрытые ячейки недоступны."));
        }
        const string due=@"\b(до |к \d|срок|сегодня|завтра|дедлайн|deadline|due )";
        var parts=Regex.Split(text,@"(?<=[.!?])\s+|[\r\n]+").Select(s=>s.Trim()).Where(s=>s.Length>0).ToArray();
        var tasks=parts.Where(s=>Regex.IsMatch(s,@"\b(нужно|надо|поручен|необходимо|прошу|подготов|отправ|проверь|проверить|согласо|согласуй|сдела|уточни|заплани|задач|todo|please|follow up|send |review )|^\s*[-•]?\s*\[ \]",Flags)
            || (deadlines && Regex.IsMatch(s,due,Flags))).Distinct().ToArray();
        if(tasks.Length>0){
            var list=tasks.OrderByDescending(s=>deadlines && Regex.IsMatch(s,due,Flags));
            return new("tasks",deadlines?Ui.T("Найдены поручения или сроки. Сроки показаны первыми."):Ui.T("В тексте есть поручения."),
                string.Join("\n",list.Take(max).Select(s=>"☐ "+s)));
        }
        var sentences=parts.Where(s=>s.Length>30).ToArray();
        if(sentences.Length==0) sentences=parts;
        return new("summary",Ui.T("Основные фрагменты текста без явных поручений и ошибок."),
            string.Join("\n\n",sentences.Distinct().Take(max).Select(s=>"• "+s)));
    }
}
