namespace DeskGuide;

internal enum DocumentAction { List, Cell, Pick, Add, Quantity, LeaveAmount, Tab, StockOpen, StockBuild, StockBack }
internal record DocumentInput(DocumentAction Kind,ProjectWord Point,string Value="");
internal interface IDocumentPort
{
    Task Fill(ProjectFrame frame,DocumentInput input,CancellationToken token);
}

internal sealed partial class EnterpriseRun
{
    readonly DocumentOptions document;
    static string Summary(DocumentForm form,DocumentOptions options){
        if(form.Missing.Count!=0)throw Stop(Ui.T("Остались обязательные поля · ")+string.Join(", ",form.Missing.Select(f=>f.Name)));
        if(form.Rows.Count!=options.Rows)throw Stop(Ui.T("Не совпадает число строк документа."));
        var lines=form.Values.OrderBy(p=>p.Key).Select(p=>p.Key+" · "+p.Value).ToList();
        foreach(var row in form.Rows){
            if(row.Name=="" || row.Quantity!=options.Quantity)throw Stop(Ui.T("Не подтверждены номенклатура или количество в строке ")+row.Number+".");
            if(row.Price is not >0)throw Stop(Ui.T("В строке ")+row.Number+Ui.T(" нет положительной цены из 1С. Проверьте вид цен и дату."));
            if(options.Price!=null && options.Price!=row.Price)throw Stop(Ui.T("Цена из 1С отличается от контрольной в строке ")+row.Number+".");
            lines.Add($"{row.Number}. {row.Name} · {DocumentOptions.Format(row.Quantity)} × {DocumentOptions.Format(row.Price.Value)}");
        }
        return string.Join("\n",lines);
    }
    async Task<ProjectFrame> FillPage(IEnterprisePort port,ProjectFrame page,string marker,CancellationToken token,
        bool addRows=false,DocumentFailure? fault=null,StockPlan? stock=null){
        var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var complete=new List<GoodsRow>();
        var origin=page;
        bool IsForm(ProjectFrame f)=>CurrentDocument(f) && Lines(f).Count(s=>Eq(s,marker))==1;
        DocumentForm Inspect(){
            if(!IsForm(page))throw Stop(Ui.T("Изменилась форма документа."));
            var form=DocumentForm.Read(page,stock!=null?null:fault?.Field);
            foreach(var pair in values){
                if(!form.Values.TryGetValue(pair.Key,out var text) || !Eq(pair.Value,text))
                    throw Stop(Ui.T("Изменился реквизит «")+pair.Key+"».");
            }
            foreach(var pair in form.Values)values[pair.Key]=pair.Value;
            foreach(var row in complete){
                if(form.Rows.Count<row.Number || form.Rows[row.Number-1] is not {} actual ||
                   !Eq(row.Name,actual.Name) || row.Price!=actual.Price || row.Quantity!=actual.Quantity)
                    throw Stop(Ui.T("Изменилась заполненная строка ")+row.Number+".");
            }
            return form;
        }
        async Task<ProjectFrame> Read(){
            var now=await View(port,token);
            if(!Client(now) || now.Width!=origin.Width || now.Height!=origin.Height)throw Stop(Ui.T("Изменилось окно тестового клиента."));
            Diagnose(origin,now,true);
            return now;
        }
        async Task Send(DocumentInput input,Func<ProjectFrame,bool> arrived){
            var before=page;
            if(port is not IDocumentPort desktop)throw Stop(Ui.T("Недоступно заполнение формы."));
            if(!SamePage(before,await Read()))throw Stop(Ui.T("Экран изменился перед вводом в документ."));
            Guard(port,token);
            await desktop.Fill(before,input,token);
            ProjectFrame? last=null;
            for(int i=0;i<12;i++){
                await port.Pause(token);
                var now=await Read();
                if((input.Kind==DocumentAction.LeaveAmount || !SamePage(now,before)) && arrived(now)){
                    if(last!=null && SamePage(last,now)){page=now;return;}
                    last=now;
                }else last=null;
            }
            throw Stop(Ui.T("Не подтверждено изменение формы. Ввод не повторяю."));
        }
        async Task<string> Choose(string field,ProjectWord point,bool cell,string old=""){
            var before=page;
            await Send(new(cell?DocumentAction.Cell:DocumentAction.List,point),f=>DocumentForm.HasList(f,field));
            var choice=DocumentForm.Choice(page,field,before,old,stock?.NewValue);
            var title=cell?(Ui.IsEnglish ? $"Row {stock?.Row??(complete.Count+1)} · {field}" : $"Строка {stock?.Row??(complete.Count+1)} · {field}"):field;
            var correction=fault==null?"":fault.Detail+"\n"+(old==""?Ui.T("Заполнить пропуск"):Ui.T("Прежнее значение · ")+old)+"\n";
            var prompt=(Ui.IsEnglish ? $"Test database “{package.BaseName}”\n{marker}\n{title}\n{correction}\nSuggested 1C catalog entry: “{choice.Text}”.\nUse this value in the document?" : $"Тестовая база «{package.BaseName}»\n{marker}\n{title}\n{correction}\nПредлагаю выбрать «{choice.Text}» из справочника 1С.\nПодставить это значение в документ?");
            if(!await port.Review(prompt,token))throw Stop(Ui.T("Отменён выбор · ")+title+".");
            await Send(new(DocumentAction.Pick,choice),f=>IsForm(f) && !DocumentForm.HasList(f,field));
            log.Add(Ui.T("Выбор подтверждён · ")+title+".");
            return choice.Text;
        }
        var form=Inspect();
        if(stock is {Row:>0}){
            var row=form.Rows[stock.Row-1];
            await Choose("Номенклатура",row.Item,true,row.Name);
            if(Inspect().Missing.Count!=0)throw Stop(Ui.T("После замены товара появились обязательные поля."));
            return page;
        }
        if(fault!=null){
            var point=form.Point(fault);
            var prior=form.Values.GetValueOrDefault(fault.Field,"");
            values[fault.Field]=await Choose(fault.Field,point,false,prior);
            var updated=Inspect();
            if(updated.Missing.Count!=0)throw Stop(Ui.T("После исправления остались незаполненные поля."));
            return page;
        }
        if(form.Rows.Count!=0)throw Stop(Ui.T("В черновике уже есть строки. Автоматическое добавление остановлено."));
        for(int i=0;form.Missing.Count!=0;i++){
            if(i>=16)throw Stop(Ui.T("Не удалось завершить подбор реквизитов."));
            var field=form.Missing[0];
            values[field.Name]=await Choose(field.Name,field.Point,false);
            form=Inspect();
            if(form.Rows.Count!=0)throw Stop(Ui.T("После подбора появились строки. Проверьте их вручную."));
        }
        if(!addRows)return page;
        for(int i=1;i<=document.Rows;i++){
            if(form.Missing.Count!=0 || form.Add==null || form.Rows.Count!=i-1)throw Stop(Ui.T("Изменилась таблица или обязательные поля."));
            await Send(new(DocumentAction.Add,form.Add),IsForm);
            form=Inspect();
            if(form.Rows.Count!=i || form.Rows[^1].Name!="")throw Stop(Ui.T("Новая пустая строка не подтверждена."));
            string name=await Choose("Номенклатура",form.Rows[^1].Item,true);
            GoodsRow Row(){
                form=Inspect();
                if(form.Missing.Count!=0 || form.Rows.Count!=i || !Eq(form.Rows[^1].Name,name))
                    throw Stop(Ui.T("Не подтверждена выбранная номенклатура или изменились поля документа."));
                return form.Rows[^1];
            }
            var row=Row();
            if(row.Quantity!=document.Quantity){
                if(row.Quantity!=0 && row.Quantity!=1)throw Stop(Ui.T("Количество уже заполнено в 1С. Проверьте строку вручную."));
                await Send(new(DocumentAction.Quantity,row.Amount,DocumentOptions.Format(document.Quantity)),IsForm);
                row=Row();
                if(row.Quantity!=document.Quantity)throw Stop(Ui.T("Не подтверждён ввод количества в строке ")+i+".");
                // Цена может измениться после окончания редактирования количества.
                await Send(new(DocumentAction.LeaveAmount,row.Amount),IsForm);
                row=Row();
            }
            if(row.Quantity!=document.Quantity)throw Stop(Ui.T("Не подтверждено количество в строке ")+i+".");
            if(row.Price is not >0)throw Stop(Ui.T("Нет положительной цены из 1С в строке ")+i+Ui.T(". Проверьте вид цен и дату."));
            if(document.Price!=null && document.Price!=row.Price)throw Stop(Ui.T("Цена из 1С отличается от контрольной в строке ")+i+".");
            complete.Add(row);
            log.Add((Ui.IsEnglish ? $"Row {i} · item, quantity and price verified." : $"Строка {i} · номенклатура, количество и цена проверены."));
        }
        return page;
    }
}
