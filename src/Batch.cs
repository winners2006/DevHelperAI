namespace DeskGuide;

public record BatchPatch(ProjectNode Node,string Before,string After);
public record BatchResult(List<string> Done,string? Uncertain,string[] Pending,string Error)
{
    internal List<ModuleCheck> Checks {get;}=new();
    internal string Warning {get;set;}="";
    public string Report=>string.Join("\n",new[]{Error,Warning,Checks.Count==0?"":Ui.T("Проверка в Конфигураторе\n")+string.Join("\n\n",Checks.Select(c=>c.Report)),
        Ui.T("Проверено после вставки · ")+Done.Count+"\n"+string.Join("\n",Done),
        Uncertain==null?"":Ui.T("Проверьте вручную · ")+Uncertain,
        Pending.Length==0?"":Ui.T("Не перенесено\n")+string.Join("\n",Pending)}.Where(x=>x.Length>0));
}

public sealed class Batch(IEnumerable<BatchPatch> patches)
{
    readonly BatchPatch[] items=patches.ToArray();
    ModuleHistory? history;
    BatchPatch[]? recheck;
    string caption="",action="";
    bool restoring;
    int used;
    internal static Batch ForModules(IEnumerable<BatchPatch> patches,ModuleHistory history,RdpWindow target,string action,BatchPatch[]? verifyAll=null)=>
        new(patches){recheck=verifyAll?.ToArray(),history=history,caption=target.HistoryCaption,action=action};
    internal static Batch Restore(ModuleVersion version,IEnumerable<SavedModule> selected,ModuleHistory history,RdpWindow target){
        var original=history.Load(version.Id);
        var rows=selected.ToArray();
        if(original.Caption!=target.HistoryCaption || rows.Length==0 ||
           rows.Any(m=>!original.Items.Contains(m) || !original.Available(m)))
            throw new InvalidOperationException(Ui.T("Выберите исходное подключение и доступные модули этой версии."));
        var batch=ForModules(rows.Select(original.Reverse),history,target,Ui.T("Откат"));
        batch.restoring=true;
        return batch;
    }
    public async Task<BatchResult?> Apply(IRemotePort port,Func<bool> approve,CancellationToken token,Action<string>? progress=null)
    {
        if(Interlocked.Exchange(ref used,1)!=0)throw new InvalidOperationException(Ui.T("Пакет уже рассмотрен."));
        token.ThrowIfCancellationRequested();
        if(port is not IProjectPort project || items.Length==0 ||
           items.Select(p=>(p.Node.Editor,p.Node.Workspace)).Distinct().Count()!=1 ||
           items.Select(p=>p.Node.Module?.Id??p.Node.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=items.Length)
            throw new InvalidOperationException(Ui.T("Выберите разные файлы одного проекта."));
        if(history!=null && (string.IsNullOrWhiteSpace(caption) || items.Any(p=>p.Node.Module==null)) ||
            history==null && port is RdpDesktop && items[0].Node.Module!=null)
            throw new InvalidOperationException(Ui.T("Не задано хранилище версий или подключение 1С."));
        foreach(var p in items){
            RemoteStep.Valid(p.Before);
            RemoteStep.Valid(p.After);
            if(p.Node.Editor==EditorKind.Configurator && (port is not IConfiguratorPort ||
                p.Node.Module is not {} module || module.Document(p.Node.Workspace)!=p.Node ||
                !ConfiguratorModule.FromPath(module.TreePath).Contains(module)))
                throw new InvalidOperationException(Ui.T("Не подтверждён адрес модуля 1С."));
            if(p.Node.Folder || p.Node.Editor==EditorKind.Unknown || (p.Node.Module!=null && p.Node.Editor!=EditorKind.Configurator) || RemoteStep.Same(p.Before,p.After))
                throw new InvalidOperationException(Ui.T("Проверьте изменение ")+p.Node.Path);
            // Для отката разрешена только точная сохранённая версия, даже если в ней была ошибка.
            if(restoring)continue;
            var syntax=BslCheck.Inspect(p.After,p.Node.Module==null?CodeLanguage.Detect("",p.Node.Name):Lang.Bsl);
            if(!syntax.Ok)throw new InvalidOperationException(p.Node.Path+" · "+syntax.Message);
        }
        if(!approve())return null;
        var walk=new ProjectWalk(project,token);
        var done=new List<string>();
        string? uncertain=null;
        string error="";
        ModuleVersion? version=null;
        try{
            token.ThrowIfCancellationRequested();
            await port.Focus(token);
            foreach(var p in items){
                progress?.Invoke(Ui.T("Сверяю оригинал · ")+p.Node.Path);
                if(!RemoteStep.Same(await walk.Open(p.Node),p.Before))
                    throw new InvalidOperationException(Ui.T("Исходник изменён · ")+p.Node.Path);
            }
            token.ThrowIfCancellationRequested();
            version=history?.Begin(caption,action,items);
            foreach(var p in items){
                progress?.Invoke(Ui.T("Переношу · ")+p.Node.Path);
                await walk.Select(p.Node);
                var current=await port.Read(token);
                await walk.Verify(p.Node);
                if(!RemoteStep.Same(current,p.Before)){
                    port.Collapse();
                    throw new InvalidOperationException(Ui.T("Исходник изменён · ")+p.Node.Path);
                }
                if(p.Node.Module!=null){
                    await ((IConfiguratorPort)port).PasteModule(p.After,async ()=>{
                        await walk.Verify(p.Node);
                        uncertain=p.Node.Path;
                    },token);
                }else{
                    uncertain=p.Node.Path;
                    await port.Paste(p.After,token);
                }
                await walk.Verify(p.Node);
                if(!RemoteStep.Same(await walk.OpenText(p.Node),p.After))
                    throw new InvalidOperationException(Ui.T("Не совпадает текст после вставки."));
                done.Add(p.Node.Path);
                uncertain=null;
            }
        }
        catch(OperationCanceledException){error=Ui.T("Перенос остановлен.");}
        catch(InvalidOperationException ex){error=ex.Message;}
        catch(Exception){error=Ui.T("Ошибка связи с редактором.");}
        var result=new BatchResult(done,uncertain,items.Skip(done.Count+(uncertain==null?0:1)).Select(p=>p.Node.Path).ToArray(),error);
        if(version!=null){
            try{history!.Finish(version,result);}
            catch(InvalidOperationException){result.Warning=Ui.T("Исходники сохранены. Не удалось записать итог, перед откатом сверьте версию.");}
            if(done.Count==items.Length){
                await ModuleChecks.Run(port,walk,recheck??items,result.Checks,progress,token);
            }
        }
        return result;
    }
}
