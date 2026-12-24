using System.Text.RegularExpressions;

namespace DeskGuide;

internal static class DocumentTabs
{
    static readonly HashSet<string> Names=new(StringComparer.OrdinalIgnoreCase){
        "Основное","Главное","Товары","Услуги","Дополнительно","Доставка","Расчеты","Расчёты","Оплата",
        "Запасы","Материалы","Прочее","Реквизиты","Адреса","Налоги","Счета","Авансы","Комиссия","Подписи"
    };
    public static ProjectWord[] Find(ProjectFrame page)=>Bands(page).FirstOrDefault()??Array.Empty<ProjectWord>();
    public static ProjectWord[][] Bands(ProjectFrame page){
        var tokens=page.Tokens.Count==0?page.Words:page.Tokens;
        var candidates=tokens.Where(w=>w.Top>page.Height*.08 && w.Top<page.Height*.75 && Names.Contains(w.Text))
            .OrderBy(w=>w.Top).ToList();
        bool Aligned(ProjectWord a,ProjectWord b)=>Math.Abs(a.Top+a.Height/2-b.Top-b.Height/2)<=Math.Max(5,a.Height*.45);
        var bands=new List<ProjectWord[]>();
        while(candidates.Count>0){
            var first=candidates[0];
            var row=candidates.Where(w=>Aligned(first,w)).OrderBy(w=>w.Left).ToArray();
            candidates.RemoveAll(w=>Aligned(first,w));
            if(row.Length<2)continue;
            if(row.Length>12 || bands.Count>=5 ||
                row.Select(w=>w.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=row.Length ||
                bands.Count==0 && !row.Any(w=>w.Text is "Основное" or "Главное" or "Дополнительно" or "Товары") ||
                tokens.Any(w=>Aligned(first,w) && !row.Contains(w) && !Regex.IsMatch(w.Text,@"^\(\d+\)$")))
                throw new InvalidOperationException(Ui.T("Неоднозначная полоса вкладок документа. Проверьте подписи."));
            bands.Add(row);
        }
        return bands.ToArray();
    }
    public static string Body(ProjectFrame page,ProjectWord tab)=>string.Join("\n",page.Words
        .Where(w=>w.Top>tab.Top+tab.Height && w.Top<page.Height*.94).OrderBy(w=>w.Top).ThenBy(w=>w.Left)
        .Select(w=>w.Text));
}

internal sealed partial class EnterpriseRun
{
    string[]? documentTabs;
    string? documentTitle;
    // Если в плане задана только кнопка или метка «Номер», ищем отдельный заголовок.
    static string? Identity(ProjectFrame page,string marker,bool saved){
        var headings=page.Words.Where(w=>w.Top>page.Height*.05 && w.Top<page.Height*.36)
            .Select(w=>Clean(w.Text)).ToArray();
        if(!Regex.IsMatch(marker,@"^(?:Записать|Провести|Создать|Номер|Дата|Готово|Записано)$",Flags) &&
            (!saved || marker.Any(char.IsDigit)) && headings.Count(s=>Eq(s,marker))==1)return Clean(marker);
        string pattern=saved?@"^[\p{L}][\p{L} .()/-]{1,90}\s+(?:№\s*)?[\p{L}\d-]*\d{2,}(?: от \d{2}\.\d{2}\.\d{4}(?: \d{2}:\d{2}(?::\d{2})?)?)?\s*\*?$":
            @"^(?:[\p{L} .()/-]+\s+\(создание\)|Нов(?:ая|ый|ое) [\p{L} .()/-]+)\s*\*?$";
        var titles=headings.Where(s=>Regex.IsMatch(s,pattern,Flags) && !Regex.IsMatch(s,@"^(?:итого|сумма|количество|цена|остаток)\b",Flags)).ToArray();
        return titles.Length==1?titles[0]:null;
    }
    bool CurrentDocument(ProjectFrame page)=>documentTitle==null || page.Words.Count(w=>
        w.Top>page.Height*.05 && w.Top<page.Height*.36 && Eq(w.Text,documentTitle))==1;
    Dictionary<string,DocumentForm>? prepared;
    const string PathSeparator=" / ";
    readonly Dictionary<string,string[]> branches=new();
    readonly Dictionary<string,string> reportLinks=new();
    bool treeKnown;
    void ValidateForm(ProjectFrame frame,string marker){
        if(!Client(frame) || !CurrentDocument(frame) || Lines(frame).Count(s=>Eq(s,marker))!=1 ||
            !DocumentTabs.Find(frame).Select(w=>w.Text).SequenceEqual(documentTabs!))
            throw Stop(Ui.T("Изменился документ или состав его вкладок."));
    }
    string[] Branch(ProjectFrame frame,int depth,string parent){
        var bands=DocumentTabs.Bands(frame);
        var names=depth>=bands.Length?Array.Empty<string>():bands[depth].Select(w=>w.Text).ToArray();
        if(branches.TryGetValue(parent,out var known)){
            if(!known.SequenceEqual(names))throw Stop(Ui.T("Изменились дочерние вкладки · ")+parent);
        }else if(treeKnown || branches.Count>=80)throw Stop(Ui.T("Не подтверждена структура вкладок."));
        else branches.Add(parent,names);
        return names;
    }
    async Task<ProjectFrame> ClickTab(IEnterprisePort port,ProjectFrame before,string marker,string parent,
        string tab,int depth,bool mayBeCurrent,CancellationToken token){
        ValidateForm(before,marker);
        if(!Branch(before,depth,parent).Contains(tab))throw Stop(Ui.T("Не найден путь к вкладке ")+tab+".");
        var bands=DocumentTabs.Bands(before);
        var point=bands[depth].Single(w=>w.Text==tab);
        if(port is not IDocumentPort desktop || !SamePage(before,await View(port,token)))
            throw Stop(Ui.T("Перед переходом на вкладку изменился экран."));
        Guard(port,token);
        await desktop.Fill(before,new(DocumentAction.Tab,point),token);
        ProjectFrame? last=null;
        for(int i=0;i<12;i++){
            await port.Pause(token);
            var now=await View(port,token);
            ValidateForm(now,marker);
            var next=DocumentTabs.Bands(now);
            if(now.Width!=before.Width || now.Height!=before.Height || next.Length<=depth ||
                Enumerable.Range(0,depth+1).Any(k=>!next[k].Select(w=>w.Text).SequenceEqual(bands[k].Select(w=>w.Text))))
                throw Stop(Ui.T("Изменился путь к вкладке ")+tab+".");
            Diagnose(before,now,true);
            var body=DocumentTabs.Body(now,next[depth].Single(w=>w.Text==tab));
            if(body!="" && (mayBeCurrent || body!=DocumentTabs.Body(before,point))){
                if(last!=null && SamePage(last,now))return now;
                last=now;
            }else last=null;
        }
        throw Stop(Ui.T("Переход на вкладку «")+tab+Ui.T("» не подтверждён."));
    }
    async Task<ProjectFrame> SwitchTab(IEnterprisePort port,ProjectFrame page,string marker,string path,bool mayBeCurrent,CancellationToken token){
        ValidateForm(page,marker);
        if(path=="")return page;
        var steps=path.Split(PathSeparator);
        string parent="";
        for(int depth=0;depth<steps.Length;depth++){
            page=await ClickTab(port,page,marker,parent,steps[depth],depth,mayBeCurrent || depth>0 || steps.Length>1,token);
            parent=string.Join(PathSeparator,steps.Take(depth+1));
        }
        if(Branch(page,steps.Length,path).Length>0)throw Stop(Ui.T("Изменилась конечная вкладка."));
        return page;
    }
    async Task<(ProjectFrame Page,Dictionary<string,DocumentForm> Forms)> Scan(IEnterprisePort port,ProjectFrame page,
        string marker,CancellationToken token,bool fill=false,DocumentFailure? fault=null){
        documentTabs??=DocumentTabs.Find(page).Select(w=>w.Text).ToArray();
        var forms=new Dictionary<string,DocumentForm>();
        reportLinks.Clear();
        async Task Visit(string parent,int depth){
            ValidateForm(page,marker);
            var names=Branch(page,depth,parent);
            if(names.Length>0){
                for(int i=0;i<names.Length;i++){
                    page=await ClickTab(port,page,marker,parent,names[i],depth,i==0,token);
                    await Visit(parent==""?names[i]:parent+PathSeparator+names[i],depth+1);
                }
                return;
            }
            if(fill){
                if(parent!="")log.Add(Ui.T("Проверяю вкладку «")+parent+"».");
                page=await FillPage(port,page,marker,token);
                ValidateForm(page,marker);
            }
            if(document.CheckStock && StockReport.Link(page) is {} link)reportLinks[parent]=link.Text;
            forms.Add(parent,DocumentForm.Read(page,fault?.Field));
        }
        await Visit("",0);
        treeKnown=true;
        return (page,forms);
    }
    string Details(Dictionary<string,DocumentForm> forms){
        int tables=forms.Values.Count(f=>f.Add!=null || f.Rows.Count!=0);
        if(tables!=(document.Rows==0?0:1))throw Stop(Ui.T("Проверьте товарную таблицу и количество строк в плане."));
        var parts=new List<string>();
        foreach(var (name,form) in forms){
            var description=Summary(form,form.Add!=null || form.Rows.Count!=0?document:document with{Rows=0});
            if(description!="")parts.Add((name==""?"":"["+name+"]\n")+description);
        }
        return string.Join("\n",parts);
    }
    static void CompareForms(Dictionary<string,DocumentForm> expected,Dictionary<string,DocumentForm> now,
        string? changedTab=null,string? changedField=null){
        if(!expected.Keys.SequenceEqual(now.Keys))throw Stop(Ui.T("Изменились вкладки документа."));
        foreach(var (name,old) in expected){
            var current=now[name];
            bool Ignore(string key)=>name==changedTab && changedField!=null && Eq(key,changedField);
            if(old.Values.Any(p=>!Ignore(p.Key) && (!current.Values.TryGetValue(p.Key,out var value) || !Eq(value,p.Value))) ||
                current.Values.Keys.Any(k=>!Ignore(k) && !old.Values.ContainsKey(k)) ||
                current.Missing.Any(m=>!Ignore(m.Name)) ||
                !old.Rows.Select(r=>(r.Number,r.Name,r.Quantity,r.Price)).SequenceEqual(current.Rows.Select(r=>(r.Number,r.Name,r.Quantity,r.Price))))
                throw Stop(Ui.T("Изменились проверенные данные документа")+(name==""?"":Ui.T(" на вкладке «")+name+"»")+".");
        }
    }
    async Task<ProjectFrame> PrepareDocument(IEnterprisePort port,ProjectFrame page,string marker,CancellationToken token){
        documentTitle=Identity(page,marker,false);
        if(documentTitle==null && DocumentTabs.Find(page).Length>0)
            throw Stop(Ui.T("Для обхода вкладок нужен видимый заголовок нового документа. Укажите его в плане."));
        var (last,forms)=await Scan(port,page,marker,token,true);
        var tables=forms.Where(p=>p.Value.Add!=null).Select(p=>p.Key).ToArray();
        if(tables.Length!=(document.Rows==0?0:1))
            throw Stop(Ui.T("Не подтверждена единственная товарная таблица. Для документа без таблицы укажите 0 строк."));
        if(tables.Length==1){
            var tab=tables[0];
            last=await SwitchTab(port,last,marker,tab,tab==forms.Keys.Last(),token);
            last=await FillPage(port,last,marker,token,true);
            forms[tab]=DocumentForm.Read(last);
        }
        Details(forms);
        prepared=forms;
        log.Add((Ui.IsEnglish ? $"Draft verified · {forms.Count} pages, {document.Rows} rows." : $"Черновик проверен · страниц {forms.Count}, строк {document.Rows}."));
        return last;
    }

    async Task<ProjectFrame> VerifyDocument(IEnterprisePort port,ProjectFrame page,string marker,CancellationToken token){
        if(prepared==null)throw Stop(Ui.T("Нет сверенного документа."));
        var (last,forms)=await Scan(port,page,marker,token);
        CompareForms(prepared,forms);
        Details(forms);
        return last;
    }
    async Task<ProjectFrame> RepairDocument(IEnterprisePort port,ProjectFrame page,string marker,DocumentFailure fault,CancellationToken token){
        var (last,forms)=await Scan(port,page,marker,token,fault:fault);
        var matches=forms.Where(p=>p.Value.Values.ContainsKey(fault.Field) || p.Value.Missing.Any(m=>Eq(m.Name,fault.Field))).ToArray();
        if(matches.Length!=1)throw Stop(Ui.T("Не найдено единственное поле «")+fault.Field+Ui.T("». Исправление отменено."));
        var tab=matches[0].Key;
        CompareForms(prepared!,forms,tab,fault.Field);
        var prior=prepared![tab].Values.GetValueOrDefault(fault.Field);
        if(!Eq(prior??"",forms[tab].Values.GetValueOrDefault(fault.Field,"")))
            throw Stop(Ui.T("Значение реквизита изменилось после команды."));
        forms[tab].Point(fault);
        last=await SwitchTab(port,last,marker,tab,tab==forms.Keys.Last(),token);
        var actual=DocumentForm.Read(last,fault.Field);
        if(!Eq(actual.Values.GetValueOrDefault(fault.Field,""),prior??""))
            throw Stop(Ui.T("Поле изменилось перед исправлением."));
        last=await FillPage(port,last,marker,token,fault:fault);
        forms[tab]=DocumentForm.Read(last);
        CompareForms(prepared,forms,tab,fault.Field);
        Details(forms);
        prepared=forms;
        log.Add(Ui.T("Исправлен реквизит «")+fault.Field+"»"+(tab==""?"":Ui.T(" на вкладке «")+tab+"»")+".");
        return last;
    }
}
