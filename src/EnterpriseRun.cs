using System.Text.RegularExpressions;

namespace DeskGuide;

internal sealed class TrialPackage
{
    readonly Dictionary<string,BatchPatch> modules=new(StringComparer.OrdinalIgnoreCase);
    public bool Ready{get;private set;}
    public BatchPatch[] Items=>modules.Values.ToArray();
    public string Workspace=>Items.First().Node.Workspace;
    public string BaseName=>Regex.Replace(Workspace.Split(" · ")[0],@"(?i)(^Конфигуратор\s*[-—–:]\s*|\s*[-—–:]\s*Конфигуратор$)","").Trim();
    public void Invalidate()=>Ready=false;
    public BatchPatch[] Updated(IEnumerable<BatchPatch> changed){
        var next=new Dictionary<string,BatchPatch>(modules,StringComparer.OrdinalIgnoreCase);
        foreach(var p in changed)next[p.Node.Path]=p;
        return next.Values.ToArray();
    }
    public void Record(BatchPatch[] changed,BatchResult result){
        Ready=false;
        foreach(var patch in changed)modules[patch.Node.Path]=patch;
        Ready=changed.Length>0 && result.Error=="" && result.Warning=="" && result.Uncertain==null &&
            result.Pending.Length==0 && result.Done.Count==changed.Length && changed.All(p=>result.Done.Contains(p.Node.Path)) &&
            modules.Count==result.Checks.Count && Items.All(p=>p.Node.Module!=null && p.Node.Workspace==Workspace &&
            result.Checks.Count(c=>c.Patch==p && c.Passed && c.Issues.Length==0)==1);
    }
}

internal interface IEnterprisePort:IProjectPort
{
    Task Focus(CancellationToken token);
    Task<ProjectFrame> View(CancellationToken token);
    Task Update(ProjectNode last,CancellationToken token);
    Task LaunchClient(ProjectNode last,CancellationToken token);
    Task Perform(ProjectFrame frame,ProjectWord target,TrialStep step,CancellationToken token);
    Task<bool> Review(string question,CancellationToken token);
    Task Pause(CancellationToken token);
}

internal sealed record TrialOutcome(bool Passed,string Report,ModuleCheck? Fix,bool UpdateAttempted);
internal sealed partial class EnterpriseRun
{
    readonly TrialPackage package;
    readonly BatchPatch[] items;
    readonly TrialStep[] steps;
    readonly string client;
    readonly List<string> log=new();
    int used;
    bool attempted;
    ModuleCheck? fix;
    const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex Barrier=new(@"^(?:Реорганизация информации|Реструктуризация|Принять изменения|Обновить динамически|Сохранить изменения|Требуется перезапуск|Изменения конфигурации базы данных|Изменения в структуре|Обновление структуры|Изменения структуры|Аутентификация|Вход в программу|Пароль\b|Завершить (?:работу|сеанс)|Доступ запрещен|Предупреждение|Предупреждения|Обновить конфигурацию базы данных\?|Подтверждение|Внимание!|Подтвердить|Подключение к информационной базе)|(?:монопольн\w+ (?:режим|доступ)|активные сеансы|сеансы пользователей|необходимо завершить|невозможно обновить|не удалось обновить|завершить работу пользователей|удаление данных|изменения в структуре информации|потер[яеи] данных)",Flags);
    static readonly Regex Error=new(@"^(?:Ошибка\b|Ошибка при обновлении|Возникла ошибка|Ошибки при|Критическая ошибка|Не удалось\b|Невозможно\b|Поле .+ не заполнено|Значение .+ не заполнено|Деление на ноль|Значение не является|Не заполнено|Нарушение прав доступа|Недостаточно прав|Не выполнено|Запись не выполнена|Проведение не выполнено|Исключение\b)",Flags);
    static readonly Regex Updated=new(@"^(?:Конфигурация базы данных (?:успешно )?обновлена|Обновление конфигурации базы данных (?:успешно )?завершено|Конфигурация базы данных соответствует основной конфигурации)[.!]?$",Flags);
    static readonly Regex Location=new(@"\{(?<id>[\p{L}_][\w .]+?)\s*\(\s*(?<n>\d+)(?:\s*[,;]\s*(?<c>\d+))?\s*\)\s*\}\s*[:：]?\s*(?<message>.*)",Flags);
    static string Clean(string s)=>Regex.Replace(s.Trim(),@"\s+"," ");
    static bool Eq(string a,string b)=>Clean(a).Equals(Clean(b),StringComparison.OrdinalIgnoreCase);
    static string[] Lines(ProjectFrame f)=>f.Words.Select(w=>Clean(w.Text)).ToArray();
    public EnterpriseRun(TrialPackage package,string confirmedBase,string expectedClient,TrialStep[] plan,DocumentOptions? options=null){
        document=options??new(1,1,null);
        if(!package.Ready || !Eq(package.BaseName,confirmedBase) || Eq(confirmedBase,"Конфигуратор") ||
            string.IsNullOrWhiteSpace(confirmedBase) || string.IsNullOrWhiteSpace(expectedClient) ||
            Regex.IsMatch(confirmedBase+" "+expectedClient,@"\b(?:рабочая база|рабочая копия|боевая|production|продуктивная)\b",Flags))
            throw new ArgumentException(Ui.T("Нужны успешные проверки и точное имя тестовой копии."));
        this.package=package;
        items=package.Items;
        client=Clean(expectedClient);
        steps=TrialPlan.Parse(string.Join("\n",plan.Select(s=>s.ToString())));
    }
    internal bool Client(ProjectFrame f){
        var titles=f.Words.Where(w=>w.Top<f.Height*.16 && Regex.IsMatch(w.Text,@"1[СC]\s*:\s*Предприятие\b",Flags)).ToArray();
        if(titles.Length!=1)return false;
        string title=Regex.Replace(Clean(titles[0].Text),@"1[СC]\s*:\s*Предприятие(?:\s+8(?:\.\d+)*)?","1С:Предприятие",Flags);
        return Eq(title,client+" - 1С:Предприятие") || Eq(title,"1С:Предприятие - "+client) ||
            Eq(title,client+" — 1С:Предприятие") || Eq(title,"1С:Предприятие — "+client);
    }
    static InvalidOperationException Stop(string why)=>new(why);
    static void Guard(IEnterprisePort port,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(!port.Active)throw Stop(Ui.T("Потерян фокус выбранного сеанса."));
    }
    static async Task<ProjectFrame> View(IEnterprisePort port,CancellationToken token){
        Guard(port,token);
        var f=await port.View(token);
        Guard(port,token);
        if(f.Words.Count==0)throw Stop(Ui.T("Экран не распознан."));
        if(Blocked(f))throw Stop(Ui.T("Запрос 1С требует ручной проверки. Диалог не подтверждался."));
        return f;
    }
    internal static bool Blocked(ProjectFrame f)=>Lines(f).Any(s=>Barrier.IsMatch(s));
    internal static bool SamePage(ProjectFrame a,ProjectFrame b)=>a.Width==b.Width && a.Height==b.Height &&
        a.Underlines.SequenceEqual(b.Underlines) && a.Tokens.SequenceEqual(b.Tokens) && a.Words.SequenceEqual(b.Words);
    static string[] NewLines(ProjectFrame baseline,ProjectFrame now)=>Lines(now).Except(Lines(baseline),StringComparer.OrdinalIgnoreCase).ToArray();

    void Diagnose(ProjectFrame before,ProjectFrame after,bool canBind){
        var fresh=NewLines(before,after);
        var locations=fresh.Select(s=>Location.Match(s)).Where(m=>m.Success).ToArray();
        var error=fresh.FirstOrDefault(s=>Error.IsMatch(s));
        if(error==null && locations.Length==0)return;
        if(locations.Length==1 && canBind){
            var m=locations[0];
            string id=Regex.Replace(m.Groups["id"].Value,@"\s*\.\s*",".");
            var matches=items.Where(p=>p.Node.Module!.Confirmed(id)||p.Node.Module.FormTitle(id)).ToArray();
            if(matches.Length==1 && int.TryParse(m.Groups["n"].Value,out int line) && line>0 &&
                line<=matches[0].After.Count(c=>c=='\n')+1){
                int.TryParse(m.Groups["c"].Value,out int col);
                string message=string.Join(" · ",new[]{error,m.Groups["message"].Value}.Where(s=>!string.IsNullOrWhiteSpace(s)));
                if(message.Length>0)fix=new(matches[0],false,new[]{new ModuleIssue(line,col,message)});
            }
        }
        string detail=error??locations[0].Value;
        var analysis=new WatchAnalysis();
        analysis.Analyze(detail,Lang.Bsl);
        string advice=analysis.History.FirstOrDefault()?.Advice??Ui.T("Сверьте данные, контекст вызова и первую строку стека.");
        throw Stop(Ui.T("Ошибка 1С · ")+detail+"\n"+((fix==null?"":fix.Report+"\n")+advice));
    }
    static ProjectWord Target(ProjectFrame frame,string label){
        var hits=frame.Words.Where(w=>w.Top>frame.Height*.055 && w.Top<frame.Height*.96 && Eq(w.Text,label)).ToArray();
        if(hits.Length!=1)throw Stop(Ui.T("Нет единственной видимой цели «")+label+Ui.T("». Проверьте подписи и масштаб."));
        return hits[0];
    }
    async Task UpdateAndWait(IEnterprisePort port,CancellationToken token){
        var last=items[^1].Node;
        var baseline=await View(port,token);
        if(!last.Matches(baseline))throw Stop(Ui.T("Перед обновлением изменилась база или вкладка."));
        if(Lines(baseline).Any(s=>Error.IsMatch(s)))throw Stop(Ui.T("Перед обновлением видна ошибка. Проверьте сообщения Конфигуратора."));
        attempted=true;
        await port.Update(last,token);
        log.Add(Ui.T("Команда обновления передана один раз."));
        ProjectFrame? previous=null;
        for(int i=0;i<20;i++){
            await port.Pause(token);
            var now=await View(port,token);
            if(!last.Matches(now))throw Stop(Ui.T("После обновления не подтверждена исходная база и вкладка."));
            Diagnose(baseline,now,true);
            if(NewLines(baseline,now).Any(s=>Updated.IsMatch(s)) && previous!=null && NewLines(baseline,previous).Intersect(NewLines(baseline,now),StringComparer.OrdinalIgnoreCase).Any(s=>Updated.IsMatch(s))){
                log.Add(Ui.T("Обновление подтверждено сообщением 1С."));return;
            }
            previous=now;
        }
        if(previous==null || Lines(previous).Any(s=>Regex.IsMatch(s,@"обновление конфигурации|выполняется|ожидайте|ошибка|\?$",Flags)) ||
            !await port.Review(Ui.T("Нет нового сообщения об успешном обновлении. Продолжить только если вы лично проверили, что обновление тестовой базы «")+package.BaseName+Ui.T("» успешно завершилось. Подтверждаете результат и запуск клиента?"),token))
            throw Stop(Ui.T("Завершение обновления не подтверждено. Запуск отменён."));
        var resumed=await View(port,token);
        if(!last.Matches(resumed)||!SamePage(previous,resumed))throw Stop(Ui.T("Во время подтверждения изменился Конфигуратор."));
        log.Add(Ui.T("Успешное обновление подтверждено пользователем."));
    }
    async Task<ProjectFrame> Launch(IEnterprisePort port,CancellationToken token){
        var last=items[^1].Node;
        var baseline=await View(port,token);
        if(!last.Matches(baseline) || Lines(baseline).Any(s=>Error.IsMatch(s)))throw Stop(Ui.T("Перед запуском не подтверждена база или видна ошибка."));
        await port.LaunchClient(last,token);
        log.Add(Ui.T("Передана команда запуска 1С:Предприятия."));
        for(int i=0;i<45;i++){
            await port.Pause(token);
            var page=await View(port,token);
            Diagnose(baseline,page,Client(page));
            if(Client(page) && Lines(page).Any(s=>Error.IsMatch(s) || Location.IsMatch(s)))throw Stop(Ui.T("В клиенте видна прежняя ошибка. Проверьте её вручную."));
            if(Client(page) && page.Words.Any(w=>w.Top>page.Height*.06 && Eq(w.Text,steps[0].Target)))return page;
            if(page.Words.Any(w=>w.Top<page.Height*.16 && Regex.IsMatch(w.Text,@"1[СC]:Предприятие\s*[-—]|[-—]\s*1[СC]:Предприятие",Flags)) && !Client(page))
                throw Stop(Ui.T("Имя клиента отличается от согласованного."));
        }
        throw Stop(Ui.T("Не подтверждены клиент и первый элемент сценария."));
    }
    async Task<ProjectFrame> Step(IEnterprisePort port,ProjectFrame before,TrialStep step,int index,CancellationToken token,DocumentFailure? retry=null){
        Guard(port,token);
        if(!Client(before))throw Stop(Ui.T("Изменилось окно клиента."));
        log.Add((Ui.IsEnglish ? $"Step {index+1} · {step.Action} · {step.Target}. Expected “{step.Expect}”." : $"Шаг {index+1} · {step.Action} · {step.Target}. Ожидается «{step.Expect}»."));
        bool writing=step.Action is "Записать" or "Провести";
        string marker=index==0?"":steps[index-1].Expect;
        if(writing){
            if(step.Action=="Провести" && retry==null){
                documentTitle=Identity(before,marker,true);
                if(documentTitle==null && documentTabs!.Length>0)
                    throw Stop(Ui.T("Для проведения по вкладкам нужен видимый заголовок записанного документа с номером."));
            }
            if(retry==null && Lines(before).Any(DocumentFailure.Problem))
                throw Stop(Ui.T("До команды на форме уже есть сообщение об ошибке. Сверьте состояние документа."));
            before=await VerifyDocument(port,before,marker,token);
        }
        StockPlan? availability=null;
        if(step.Action=="Провести" && CheckStock){
            (before,availability)=await ReadStock(port,before,marker,token);
            if(retry?.Shortage==true && !availability.Change)
                throw Stop(Ui.T("Отчёт не подтверждает нехватку, указанную 1С. Проверьте дату, условия и резервы."));
            if(availability.Change){
                log.Add(Ui.T("Обнаружен дефицит. Подбираю замену с проверкой всего документа."));
                before=await ApplyStock(port,before,marker,availability,token);
                (before,availability)=await ReadStock(port,before,marker,token);
                if(availability.Change)throw Stop(Ui.T("После замены остатка недостаточно. Дальнейший подбор остановлен."));
            }
            log.Add(Ui.T("Доступные остатки проверены по всему документу."));
        }
        var button=Target(before,step.Target);
        if(Lines(before).Any(s=>Eq(s,step.Expect)))throw Stop(Ui.T("Ожидаемый текст уже был на экране. Укажите новый признак результата."));
        if(step.NeedsConsent){
            if(index==0 || Lines(before).Count(s=>Eq(s,steps[index-1].Expect))!=1)throw Stop(Ui.T("Не подтверждена форма документа."));
            var detail=step.Action=="Создать"?Ui.T("\nПроверить доступные вкладки и подготовить черновик. ")+document.Summary+
                Ui.T(" Подбор через справочники с просмотром каждого выбора."):Ui.T("\nПроверенные данные\n")+Details(prepared!)+"\n";
            if(availability!=null)detail+="\n"+availability.Evidence+"\n";
            if(retry!=null)detail=Ui.T("\nПовтор после исправления · ")+retry.Detail+"\n"+detail;
            var question=(Ui.IsEnglish ? $"Test database “{package.BaseName}” · client “{client}”\nStep {index+1} · {step.Action}\nCurrent form · {documentTitle??steps[index-1].Expect}\nExpected · {step.Expect}\n{detail}\nAllow this action once? It may change data. Code rollback will not undo it." : $"Тестовая база «{package.BaseName}» · клиент «{client}»\nШаг {index+1} · {step.Action}\nТекущая форма · {documentTitle??steps[index-1].Expect}\nОжидается · {step.Expect}\n{detail}\nРазрешить это действие один раз? Оно может изменить данные. Откат кода его не отменит.");
            if(!await port.Review(question,token))throw Stop(Ui.T("Пользователь отменил действие «")+step.Action+"».");
        }
        var ready=await View(port,token);
        if(!Client(ready) || !SamePage(before,ready) || Target(ready,step.Target)!=button)throw Stop(Ui.T("Экран изменился перед действием."));
        if(writing && documentTabs!.Length>0){
            var checkedPage=await VerifyDocument(port,ready,marker,token);
            if(!SamePage(ready,checkedPage) || Target(checkedPage,step.Target)!=button)throw Stop(Ui.T("Документ изменился после подтверждения."));
            ready=checkedPage;
        }
        if(availability!=null){
            var latest=await ReadStock(port,ready,marker,token);
            if(latest.Plan!=availability || !SamePage(ready,latest.Page) || Target(latest.Page,step.Target)!=button)
                throw Stop(Ui.T("После подтверждения изменились остатки или документ. Проведение отменено."));
            ready=latest.Page;
        }
        Guard(port,token);
        await port.Perform(ready,button,step,token);
        log.Add(Ui.T("Команда передана."));
        bool seen=false;
        ProjectFrame? failurePage=null;
        for(int i=0;i<18;i++){
            await port.Pause(token);
            var page=await View(port,token);
            bool confirmed=Client(page);
            bool found=Lines(page).Count(s=>Eq(s,step.Expect))==1;
            if(writing && confirmed){
                var fresh=NewLines(before,page);
                if(fresh.Any(s=>Location.IsMatch(s)))Diagnose(before,page,true);
                if(fresh.Any(DocumentFailure.Problem)){
                    if(seen || found)throw Stop(Ui.T("Одновременно видны ошибка и признак успеха. Сверьте состояние документа."));
                    if(failurePage==null || !SamePage(failurePage,page)){failurePage=page;continue;}
                    var fault=DocumentFailure.Parse(step.Action,fresh);
                    if(retry!=null)throw Stop(Ui.T("Повторная операция отклонена. ")+DocumentFailure.Explain(fresh));
                    if(fault==null)throw Stop(DocumentFailure.Explain(fresh));
                    if(documentTitle==null || !CurrentDocument(page) || Lines(page).Count(s=>Eq(s,marker))!=1)
                        throw Stop(Ui.T("Для исправления требуется однозначный заголовок документа, после записи — с номером."));
                    log.Add(fault.Detail);
                    if(fault.Shortage && !CheckStock)throw Stop(Ui.T("Для подбора при нехватке включите проверку остатков."));
                    var corrected=fault.Shortage?page:await RepairDocument(port,page,marker,fault,token);
                    log.Add(Ui.T("Повтор требует нового подтверждения · ")+step.Action+".");
                    return await Step(port,corrected,step,index,token,fault);
                }
                if(failurePage!=null)throw Stop(Ui.T("Сообщение 1С исчезло до подтверждения отказа. Повтор отменён."));
                if(found && Lines(page).Any(DocumentFailure.Problem))throw Stop(Ui.T("При сообщении об успехе осталась ошибка. Проверьте документ."));
            }
            Diagnose(before,page,confirmed);
            if(!confirmed)throw Stop(Ui.T("Не подтверждён заголовок тестового клиента."));
            if(seen && found){
                log.Add(Ui.T("Подтверждено · ")+step.Expect);
                return page;
            }
            seen=found;
        }
        throw Stop(Ui.T("Новый результат не подтверждён. Проверьте исходные данные и точную подпись ожидаемого результата. Команду не повторяю."));
    }
    public async Task<TrialOutcome> Execute(IEnterprisePort port,Func<bool> consent,CancellationToken token,Action<string>? progress=null){
        if(Interlocked.Exchange(ref used,1)!=0)throw Stop(Ui.T("План уже рассмотрен. Требуется новое согласие."));
        try{
            token.ThrowIfCancellationRequested();
            if(!package.Ready || !items.SequenceEqual(package.Items) || !consent())throw Stop(Ui.T("Обновление не разрешено."));
            token.ThrowIfCancellationRequested();
            log.Add((Ui.IsEnglish ? $"Test database · {package.BaseName} · client “{client}”" : $"Тестовая база · {package.BaseName} · клиент «{client}»"));
            await port.Focus(token);
            var walk=new ProjectWalk(port,token);
            foreach(var p in items){
                progress?.Invoke(Ui.T("Сверка · ")+p.Node.Path);
                if(!RemoteStep.Same(await walk.Open(p.Node),p.After))throw Stop(Ui.T("После проверки изменён модуль ")+p.Node.Path+".");
            }
            package.Invalidate();
            progress?.Invoke(Ui.T("Ожидаю подтверждение обновления базы…"));
            await UpdateAndWait(port,token);
            progress?.Invoke(Ui.T("Ожидаю 1С:Предприятие…"));
            var page=await Launch(port,token);
            for(int i=0;i<steps.Length;i++){
                progress?.Invoke((Ui.IsEnglish ? $"Step {i+1} of {steps.Length} · {steps[i].Target}" : $"Шаг {i+1} из {steps.Length} · {steps[i].Target}"));
                page=await Step(port,page,steps[i],i,token);
                if(steps[i].Action=="Создать"){
                    progress?.Invoke(Ui.T("Проверяю обязательные поля и строки…"));
                    page=await PrepareDocument(port,page,steps[i].Expect,token);
                }
            }
            log.Add(Ui.T("Все ожидаемые признаки сценария подтверждены."));
            return new(true,string.Join("\n",log),null,attempted);
        }
        catch(Exception ex){
            log.Add(ex is OperationCanceledException?Ui.T("Остановлено."):ex is InvalidOperationException?ex.Message:Ui.T("Ошибка связи с окном 1С."));
            if(attempted)log.Add(Ui.T("Сверьте состояние базы и документов перед повтором. Выполненные действия не отменены."));
            return new(false,string.Join("\n",log),fix,attempted);
        }
    }
}
