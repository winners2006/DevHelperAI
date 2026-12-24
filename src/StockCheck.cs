namespace DeskGuide;

internal sealed partial class EnterpriseRun
{
    bool CheckStock=>document.CheckStock && document.Rows>0;

    async Task<(ProjectFrame Page,StockPlan Plan)> ReadStock(IEnterprisePort port,ProjectFrame page,string marker,CancellationToken token){
        if(documentTitle==null || prepared==null || port is not IDocumentPort desktop)
            throw Stop(Ui.T("Не подтверждены номер документа и окно проверки остатков."));
        var warehouses=prepared.Values.Where(f=>f.Values.ContainsKey("Склад")).Select(f=>f.Values["Склад"]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(warehouses.Length!=1)throw Stop(Ui.T("Не подтверждён единственный склад документа."));
        if(reportLinks.Count==0 || reportLinks.Values.Distinct().Count()!=1)
            throw Stop(Ui.T("В документе не найдена однозначная команда отчёта об остатках."));
        var link=reportLinks.Last();
        if(link.Key!=prepared.Keys.Last())page=await SwitchTab(port,page,marker,link.Key,false,token);
        var button=StockReport.Link(page);
        if(button==null || button.Text!=link.Value)throw Stop(Ui.T("Изменилась команда отчёта об остатках."));
        var original=page;
        async Task<ProjectFrame> Click(ProjectWord point,DocumentAction action,Func<ProjectFrame,bool> expected){
            var before=page;
            if(!SamePage(before,await View(port,token)))throw Stop(Ui.T("Окно изменилось перед проверкой остатков."));
            Guard(port,token);
            await desktop.Fill(before,new(action,point),token);
            ProjectFrame? previous=null;
            bool refreshed=!StockReport.HasTable(before);
            for(int n=0;n<20;n++){
                await port.Pause(token);
                var current=await View(port,token);
                if(!Client(current) || current.Width!=original.Width || current.Height!=original.Height)
                    throw Stop(Ui.T("При проверке остатков изменилось окно клиента."));
                Diagnose(original,current,true);
                if(action==DocumentAction.StockBuild && !StockReport.HasTable(current))refreshed=true;
                bool fresh=action!=DocumentAction.StockBuild || refreshed ||
                    !StockReport.TableLines(before).SequenceEqual(StockReport.TableLines(current));
                if(fresh && expected(current)){
                    if(previous!=null && SamePage(previous,current))return current;
                    previous=current;
                }else previous=null;
            }
            throw Stop(Ui.T("Не удалось подтвердить открытие, обновление или возврат из отчёта остатков. Проведение остановлено."));
        }
        bool Report(ProjectFrame f)=>Lines(f).Count(s=>Eq(s,button.Text))==1 &&
            Lines(f).Count(s=>Eq(s,"Сформировать"))==1 && !Lines(f).Any(s=>Eq(s,"Провести"));
        page=await Click(button,DocumentAction.StockOpen,Report);
        page=await Click(Target(page,"Сформировать"),DocumentAction.StockBuild,f=>Report(f) && StockReport.HasTable(f));
        var report=StockReport.Read(page,button.Text);
        var back=page.Words.Where(w=>w.Top>page.Height*.055 && w.Top<page.Height*.94 &&
            w.Text is "Закрыть отчёт" or "Закрыть отчет" or "Вернуться к документу" or "Назад").ToArray();
        if(back.Length!=1)throw Stop(Ui.T("Нет единственной команды возврата к документу. Отчёт оставлен открытым."));
        page=await Click(back[0],DocumentAction.StockBack,f=>CurrentDocument(f) && !Report(f));
        ValidateForm(page,marker);
        if(!SamePage(original,page))throw Stop(Ui.T("После возврата из отчёта изменился документ."));
        page=await VerifyDocument(port,page,marker,token);
        var goods=prepared.Values.Single(f=>f.Rows.Count>0).Rows;
        return (page,report.Plan(warehouses[0],goods));
    }

    async Task<ProjectFrame> ApplyStock(IEnterprisePort port,ProjectFrame page,string marker,StockPlan choice,CancellationToken token){
        var before=prepared!;
        var targets=before.Where(p=>choice.Row==0?p.Value.Values.ContainsKey("Склад"):p.Value.Rows.Count>0).ToArray();
        if(targets.Length!=1)throw Stop(Ui.T("Неоднозначное место замены в документе."));
        var tab=targets[0].Key;
        page=await SwitchTab(port,page,marker,tab,tab==before.Keys.Last(),token);
        var form=DocumentForm.Read(page);
        var proposed=new Dictionary<string,DocumentForm>(before){[tab]=form};
        CompareForms(before,proposed);
        var fault=new DocumentFailure(choice.Field,true,choice.Evidence);
        page=await FillPage(port,page,marker,token,fault:fault,stock:choice);
        var changed=DocumentForm.Read(page);
        if(choice.Row==0){
            if(!changed.Values.TryGetValue("Склад",out var value) || !Eq(value,choice.NewValue))
                throw Stop(Ui.T("Выбранный склад не подтверждён."));
            form.Values["Склад"]=value;
        }else{
            int index=choice.Row-1;
            if(changed.Rows.Count!=form.Rows.Count || !Eq(changed.Rows[index].Name,choice.NewValue) ||
                changed.Rows[index].Price is not >0 || changed.Rows[index].Quantity!=form.Rows[index].Quantity)
                throw Stop(Ui.T("Не подтверждены товар, его количество или новая цена из 1С."));
            form.Rows[index]=changed.Rows[index];
        }
        proposed[tab]=changed;
        var expected=new Dictionary<string,DocumentForm>(before){[tab]=form};
        CompareForms(expected,proposed);
        Details(proposed);
        prepared=proposed;
        log.Add(Ui.T("Замена по остаткам подтверждена · ")+choice.Field+".");
        return await VerifyDocument(port,page,marker,token);
    }
}
