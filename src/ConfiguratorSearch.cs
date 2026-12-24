using System.Text.RegularExpressions;
namespace DeskGuide;

internal static class ConfiguratorSearch
{
    static string[] Terms(string[] words){
        var ignored=new HashSet<string>("модуль модуле модуля модули модулях формы форма форме форм документ документе документа документы справочник объект объекта менеджера конфигурации процедура процедуру процедуры функция функцию вызов связанные общий общие".Split(' '));
        return words.Where(w=>!ignored.Contains(w)).SelectMany(w=>w.Length>=6 && Regex.IsMatch(w,@"[а-я]")?
            new[]{w,Regex.Replace(w,@"(иями|ами|ях|ах|ой|ый|ия|ие|ка|ки|ку|ке|ы|а|я|и|у|е)$",m=>m.Value.StartsWith('к')?"к":"")}:new[]{w})
            .Where(w=>w.Length>=3).Distinct().ToArray();
    }
    public static async Task<ProjectResult> Find(ProjectWalk walk,string workspace,HashSet<string> metadata,
        string[] words,string overview,bool full,Action<string>? progress,CancellationToken token){
        var groups=metadata.SelectMany(ConfiguratorModule.FromPath).GroupBy(m=>m.Id,StringComparer.OrdinalIgnoreCase).ToList();
        var modules=groups.Where(g=>g.Count()==1).Select(g=>g.First()).ToArray();
        var notes=groups.Where(g=>g.Count()>1).Select(g=>Ui.T("Повтор адреса · ")+g.Key).ToList();
        var terms=Terms(words);
        bool Match(ConfiguratorModule m)=>terms.Any(w=>m.Owner.Contains(w,StringComparison.OrdinalIgnoreCase)
            || m.Form.Contains(w,StringComparison.OrdinalIgnoreCase));
        var pending=new Queue<ConfiguratorModule>();
        var queued=new HashSet<ConfiguratorModule>();
        void Add(ConfiguratorModule m){if(queued.Add(m))pending.Enqueue(m);}
        foreach(var m in modules.Where(Match))Add(m);
        bool byCode=pending.Count==0;
        if(full || byCode)foreach(var m in modules)Add(m);
        var byName=modules.ToLookup(m=>m.Owner,StringComparer.OrdinalIgnoreCase);
        List<BslLinks.Source> sources=new();
        while(pending.TryDequeue(out var m)){
            walk.Guard();
            progress?.Invoke(Ui.T("Читаю 1С · ")+m.Id);
            var document=m.Document(workspace);
            try{
                string code=await walk.Open(document);
                if(string.IsNullOrWhiteSpace(code) || code.Length>250000 || code.Contains('\0')){
                    notes.Add(m.Id+Ui.T(" · пустой или неподдерживаемый текст"));continue;
                }
                var source=BslLinks.Parse(document,code);
                if(source.Routines.Count==0){
                    notes.Add(m.Id+Ui.T(" · нет подтверждённых процедур или функций BSL"));continue;
                }
                sources.Add(source);
                foreach(var call in source.Routines.SelectMany(r=>r.Calls).Where(c=>c.Prefix.Length>0)){
                    var owner=call.Prefix[^1];
                    if(m.IsForm && owner.Equals("Объект",StringComparison.OrdinalIgnoreCase))owner=m.Owner;
                    foreach(var dest in byName[owner])if(BslLinks.Targets(m,call,dest))Add(dest);
                }
            }
            catch(NoClipboardText){
                await walk.Verify(document);
                notes.Add(m.Id+Ui.T(" · нет текста в буфере. Проверьте, не пуст ли модуль."));
            }
            catch(ModuleUnavailable ex){
                walk.Guard();
                notes.Add(m.Id+" · "+ex.Message);
            }
        }
        var (files,links)=BslLinks.Analyze(sources,terms,token);
        string mode=full?Ui.T("Поиск во всех доступных модулях"):byCode?Ui.T("Нет совпадений по именам, поиск по коду"):Ui.T("По задаче и прямым вызовам");
        string report=(Ui.IsEnglish ? $"{mode}. Read {files.Count} of {modules.Length} recognized modules.\n" : $"{mode}. Прочитано · {files.Count} из {modules.Length} распознанных модулей.\n")+
            Ui.T("Связи только по прочитанному коду. Динамические вызовы не проверены.\n\n")+links+
            (notes.Count==0?"":Ui.T("\n\nПропущено · ")+notes.Count+"\n"+string.Join("\n",notes))+"\n\n"+overview;
        return new(null,report){Files=files,Metadata=metadata.ToArray()};
    }
}
