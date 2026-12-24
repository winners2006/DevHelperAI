using System.Text.RegularExpressions;
namespace DeskGuide;

internal interface IModuleCheckPort
{
    Task<ProjectFrame> StartCheck(ProjectNode node,CancellationToken token);
}

internal sealed record ModuleIssue(int Line,int Column,string Message)
{
    public string Hint{
        get{
            string s=Message.ToLowerInvariant();
            if(s.Contains("переменная не определена"))return Ui.T("Проверьте имя, объявление и область видимости переменной.");
            if(s.Contains("процедура") || s.Contains("функция"))return Ui.T("Сверьте имя, экспорт и контекст вызова процедуры или функции.");
            if(s.Contains("параметр"))return Ui.T("Сопоставьте аргументы вызова с объявлением.");
            if(s.Contains("ожидается"))return Ui.T("Проверьте предыдущую строку, скобки и границы блока.");
            return Ui.T("Проверьте выражение и контекст на указанной строке.");
        }
    }
    public string Detail=>(Ui.IsEnglish ? $"Line {Line}" : $"Строка {Line}")+(Column>0?(Ui.IsEnglish ? $", position {Column}" : $", позиция {Column}"):"")+" · "+Message;
}

internal sealed record ModuleCheck(BatchPatch Patch,bool Passed,ModuleIssue[] Issues,string Note="")
{
    public string Report=>Patch.Node.Path+"\n"+(Passed?Ui.T("1С сообщила об отсутствии ошибок."):
        Issues.Length==0?Ui.T("Не подтверждено · ")+Note:string.Join("\n",Issues.Select(i=>i.Detail+"\n"+i.Hint)));
    public ProjectMatch? Repair=>Issues.Length==0?null:new(Patch.Node,Issues[0].Line,100,
        string.Join("\n",Issues.Select(i=>i.Detail)),Patch.After);
}

internal static class ModuleChecks
{
    const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex PanelTitle=new(@"^(?:Служебные сообщения|Окно сообщений|Сообщения)(?:\s*\(\d+\))?$",Flags);
    static readonly Regex Address=new(@"^\s*\{?(?<id>[\p{L}_][\w .]*?)\s*\(\s*(?<line>\d+)(?:\s*[,;]\s*(?<col>\d+))?\s*\)\s*\}?\s*[:：]\s*(?<message>.+)$",Flags);
    static readonly Regex Success=new(@"^(?:(?:Синтаксический контроль|Проверка модуля)\s*[:.]\s*)?(?:В модуле\s+)?(?:синтаксических\s+)?ошибок\s+не\s+(?:обнаружено|найдено|выявлено)[.!]?$|^Проверка модуля завершена без ошибок[.!]?$",Flags);
    static string Clean(string s)=>Regex.Replace(s.Trim(),@"\s+"," ");
    static string[]? Lines(ProjectFrame frame){
        var heads=frame.Words.Where(w=>w.Top>=frame.Height*.32 && w.Left<frame.Width*.5 && PanelTitle.IsMatch(Clean(w.Text))).ToArray();
        if(heads.Length!=1)return null;
        var top=heads[0].Top+heads[0].Height/2;
        return frame.Words.Where(w=>w.Top>top && w.Left>=heads[0].Left-45)
            .OrderBy(w=>w.Top).ThenBy(w=>w.Left).Select(w=>Clean(w.Text)).Where(s=>s!="").ToArray();
    }
    internal static ModuleCheck? Compare(BatchPatch patch,ProjectFrame before,ProjectFrame now){
        if(!patch.Node.Matches(before) || !patch.Node.Matches(now))return null;
        var panel=Lines(now);
        if(panel==null)return null;
        // Если окно сообщений появилось только после команды, исключаем и прежние строки кадра.
        var old=Lines(before)??before.Words.Select(w=>Clean(w.Text)).ToArray();
        var previous=old.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fresh=panel.Where(s=>!previous.Contains(s)).Distinct(StringComparer.OrdinalIgnoreCase);
        var issues=new List<ModuleIssue>();
        bool success=false,other=false;
        int length=patch.After.Count(c=>c=='\n')+1;
        foreach(string s in fresh){
            if(Success.IsMatch(s)){success=true;continue;}
            var m=Address.Match(s);
            if(!m.Success){
                if(s.Contains("ошиб",StringComparison.OrdinalIgnoreCase)||s.StartsWith('{')||s.Contains("не определен",StringComparison.OrdinalIgnoreCase))other=true;
                continue;
            }
            var id=Regex.Replace(m.Groups["id"].Value,@"\s*\.\s*",".");
            if(!(patch.Node.Module!.Confirmed(id) || patch.Node.Module.FormTitle(id)) || !int.TryParse(m.Groups["line"].Value,out int line) || line<1 || line>length){
                other=true;continue;
            }
            int.TryParse(m.Groups["col"].Value,out int col);
            issues.Add(new(line,col,m.Groups["message"].Value));
        }
        if(other || success && issues.Count>0)
            return new(patch,false,Array.Empty<ModuleIssue>(),Ui.T("противоречивые сообщения, другой адрес или неверная строка."));
        if(!success && issues.Count==0)return null;
        return new(patch,success,issues.ToArray());
    }

    internal static async Task Run(IRemotePort port,ProjectWalk walk,BatchPatch[] items,List<ModuleCheck> output,
        Action<string>? progress,CancellationToken token){
        void Unknown(BatchPatch p,string reason)=>output.Add(new(p,false,Array.Empty<ModuleIssue>(),reason));
        foreach(var p in items){
            try{
                walk.Guard();
                progress?.Invoke(Ui.T("Проверка в 1С · ")+p.Node.Path);
                if(port is not IModuleCheckPort checker){Unknown(p,Ui.T("команда недоступна."));continue;}
                if(!RemoteStep.Same(await walk.Open(p.Node),p.After)){
                    Unknown(p,Ui.T("текст изменился после вставки."));continue;
                }
                walk.Guard();
                var baseline=await checker.StartCheck(p.Node,token);
                if(!p.Node.Matches(baseline))throw new ModuleUnavailable(Ui.T("Сменился модуль перед проверкой."));
                ModuleCheck? stable=null;
                for(int i=0;i<12;i++){
                    if(i>0)await Task.Delay(320,token);
                    var frame=await walk.Screen();
                    if(!p.Node.Matches(frame))throw new ModuleUnavailable(Ui.T("Сменился активный модуль."));
                    var current=Compare(p,baseline,frame);
                    if(current!=null && current.Report==stable?.Report){
                        output.Add(current);
                        break;
                    }
                    stable=current;
                }
                if(output.Count==0 || output[^1].Patch!=p)Unknown(p,Ui.T("нет нового устойчивого ответа в панели сообщений."));
            }
            catch(ModuleUnavailable ex){Unknown(p,ex.Message);}
            catch(Exception ex){
                string reason=ex is OperationCanceledException?Ui.T("проверка остановлена."):ex is InvalidOperationException?ex.Message:Ui.T("проверка прервана.");
                foreach(var left in items.Skip(output.Count))Unknown(left,reason);
                break;
            }
        }
    }
}
