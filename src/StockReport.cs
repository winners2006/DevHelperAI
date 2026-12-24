using System.Text.RegularExpressions;

namespace DeskGuide;

internal sealed record StockPlan(string Warehouse,string NewValue,int Row,string Evidence)
{
    public bool Change=>NewValue!="";
    public string Field=>Row==0?"Склад":"Номенклатура";
}

internal sealed class StockReport
{
    static readonly string[] Titles={"Доступные остатки","Свободные остатки","Остатки товаров","Остатки по складам",
        "Остатки товаров на складах","Остатки товаров по складам","Остатки и доступность товаров","Доступность товаров"};
    static readonly StringComparer Names=StringComparer.OrdinalIgnoreCase;
    readonly Dictionary<string,Dictionary<string,decimal>> data=new(Names);
    static InvalidOperationException Error(string reason)=>new(Ui.T("Остатки · ")+reason);
    public static ProjectWord? Link(ProjectFrame page){
        var hits=page.Words.Where(w=>w.Top>page.Height*.05 && w.Top<page.Height*.94 && Titles.Contains(w.Text.Trim(),Names)).ToArray();
        return hits.Length<=1?hits.SingleOrDefault():throw Error(Ui.T("несколько команд отчёта."));
    }
    static bool Available(string text)=>Regex.IsMatch(text,@"^(Доступно|Свободно|Свободный остаток|Доступно к отгрузке)$",RegexOptions.IgnoreCase);
    static bool SameLine(ProjectWord a,ProjectWord b)=>Math.Abs(a.Top+a.Height/2-b.Top-b.Height/2)<Math.Max(5,a.Height*.6);
    static void ValidateName(string value){
        if(!Regex.IsMatch(value,@"^[\p{L}\d«""][\p{L}\d №().«»""/_-]{0,89}$") ||
            Regex.IsMatch(value,@"^(?:Итого|Всего|Сумма|Резерв|Зарезервировано|Наличие|Ожидается|Свободно|Количеств[оа]|Остаток|В наличии|В резерве|Характеристика|Серия|Ед\.|Цена|Склад|Доступно)\b",RegexOptions.IgnoreCase))
            throw Error(Ui.T("неподдерживаемое имя или детализация таблицы."));
    }
    void Add(string warehouse,string item,string value){
        ValidateName(warehouse);ValidateName(item);
        if(!data.TryGetValue(warehouse,out var entries))data.Add(warehouse,entries=new(Names));
        if(!entries.TryAdd(item,DocumentOptions.Number(value)))throw Error(Ui.T("повтор товара на одном складе."));
    }
    public static IEnumerable<string> TableLines(ProjectFrame f){
        var words=f.Tokens.Count>0?f.Tokens:f.Words;
        int y=words.Where(w=>Names.Equals(w.Text,"Номенклатура")).Select(w=>w.Top).DefaultIfEmpty(f.Height).Min();
        return words.Where(w=>w.Top>y+8 && w.Top<f.Height*.94 && w.Text.Any(char.IsDigit))
            .OrderBy(w=>w.Top).ThenBy(w=>w.Left).Select(w=>w.Text);
    }
    public static bool HasTable(ProjectFrame page)=>(page.Tokens.Count>0?page.Tokens:page.Words).Any(w=>Names.Equals(w.Text,"Номенклатура"));
    public static StockReport Read(ProjectFrame page,string title){
        if(!Titles.Contains(title,Names) || page.Words.Count(w=>Names.Equals(w.Text.Trim(),title))!=1)
            throw Error(Ui.T("не подтверждено название отчёта."));
        var tokens=page.Tokens.Count>0?page.Tokens:page.Words;
        var goods=tokens.Where(w=>Names.Equals(w.Text.Trim(),"Номенклатура")).ToArray();
        if(goods.Length!=1)throw Error(Ui.T("нужна одна видимая таблица по номенклатуре."));
        var anchor=goods[0];
        var header=tokens.Where(w=>SameLine(w,anchor)).OrderBy(w=>w.Left).ToList();
        if(header.Count<2 || header[0]!=anchor)throw Error(Ui.T("неизвестная структура отчёта."));
        bool flat=header.Any(w=>Names.Equals(w.Text,"Склад"));
        if(flat){
            if(header.Count!=3 || !Names.Equals(header[1].Text,"Склад") || !Available(header[2].Text))
                throw Error(Ui.T("ожидаются колонки «Номенклатура», «Склад», «Доступно»."));
        }else{
            if(!(title is "Доступные остатки" or "Свободные остатки") &&
                !page.Words.Any(w=>w.Top<anchor.Top && Available(w.Text.Trim())))
                throw Error(Ui.T("матрица складов не обозначена как доступные остатки."));
            foreach(var h in header.Skip(1))ValidateName(h.Text);
        }
        if(!flat && header.Skip(1).Select(w=>w.Text).Distinct(Names).Count()!=header.Count-1)
            throw Error(Ui.T("повтор названия склада."));
        var report=new StockReport();
        var body=tokens.Where(w=>w.Top>anchor.Top+anchor.Height && w.Top<page.Height*.94 && w.Left>=anchor.Left-10)
            .OrderBy(w=>w.Top).ToList();
        while(body.Count>0){
            var first=body[0];
            var line=body.Where(w=>SameLine(first,w)).OrderBy(w=>w.Left).ToList();
            body.RemoveAll(w=>SameLine(first,w));
            if(Names.Equals(line[0].Text,"Итого") || Names.Equals(line[0].Text,"Всего"))break;
            if(line.Count==1 && line[0].Text is "Назад" or "Закрыть отчёт" or "Закрыть отчет")continue;
            var cells=new string[header.Count];
            for(int i=0;i<header.Count;i++){
                int left=header[i].Left-10,right=i+1<header.Count?header[i+1].Left-10:page.Width;
                var parts=line.Where(w=>w.Left>=left && w.Left<right).ToArray();
                bool numeric=flat?i==2:i>0;
                if(!flat && numeric && parts.Length==0){cells[i]="";continue;}
                if(parts.Length==0 || parts.Any(w=>w.Left+w.Width>right+4) || parts.Zip(parts.Skip(1)).Any(p=>p.First.Left+p.First.Width>p.Second.Left+2))throw Error(Ui.T("строка не полностью видна или столбцы пересекаются."));
                // OCR иногда разбивает «10,00» на «1» и «0,00». Объединять только соседние фрагменты одной ячейки.
                bool joined=numeric && parts.Length>1 && parts.Zip(parts.Skip(1)).All(pair=>
                    pair.Second.Left>=pair.First.Left+pair.First.Width && pair.Second.Left-pair.First.Left-pair.First.Width<=Math.Max(3,pair.First.Height*.35));
                cells[i]=string.Join(joined?"":" ",parts.Select(w=>w.Text)).Trim();
            }
            if(flat)report.Add(cells[1],cells[0],cells[2]);
            else for(int i=1;i<header.Count;i++)if(cells[i]!="")report.Add(header[i].Text.Trim(),cells[0],cells[i]);
        }
        if(report.data.Count==0)throw Error(Ui.T("нет распознанных данных."));
        return report;
    }

    public StockPlan Plan(string warehouse,IReadOnlyList<GoodsRow> rows){
        if(rows.Count==0 || !data.TryGetValue(warehouse,out var here))throw Error(Ui.T("нет данных текущего склада."));
        var need=rows.GroupBy(r=>r.Name,Names).ToDictionary(g=>g.Key,g=>g.Sum(r=>r.Quantity),Names);
        if(need.Keys.Any(k=>!here.ContainsKey(k)))throw Error(Ui.T("по части товаров нет данных. Пропуск не означает ноль."));
        string Describe(string store,Dictionary<string,decimal> amounts)=>Ui.T("Склад «")+store+"»\n"+
            string.Join("\n",amounts.Select(p=>(Ui.IsEnglish ? $"{p.Key} · required {DocumentOptions.Format(p.Value)} · available {DocumentOptions.Format(data[store][p.Key])}" : $"{p.Key} · нужно {DocumentOptions.Format(p.Value)} · Доступно {DocumentOptions.Format(data[store][p.Key])}")));
        bool Fits(Dictionary<string,decimal> stock,Dictionary<string,decimal> amounts)=>
            amounts.All(p=>stock.TryGetValue(p.Key,out var free) && free>=p.Value);
        string status=Describe(warehouse,need);
        if(Fits(here,need))return new(warehouse,"",0,status);
        foreach(var row in rows.Where(r=>here[r.Name]<need[r.Name])){
            foreach(var candidate in here.Keys.Where(n=>!Names.Equals(n,row.Name)).OrderBy(n=>n,Names)){
                var proposed=new Dictionary<string,decimal>(need,Names);
                proposed[row.Name]-=row.Quantity;
                proposed[candidate]=proposed.GetValueOrDefault(candidate)+row.Quantity;
                if(Fits(here,proposed))return new(warehouse,candidate,row.Number,status+
                    (Ui.IsEnglish ? $"\nRow {row.Number} · {row.Name} → {candidate}\nVerify the product and units for this test.\n" : $"\nСтрока {row.Number} · {row.Name} → {candidate}\nДля теста проверьте пригодность товара и единицы.\n")+Describe(warehouse,proposed));
            }
        }
        foreach(var store in data.Keys.OrderBy(n=>n,Names)){
            if(!Names.Equals(warehouse,store) && Fits(data[store],need))
                return new(warehouse,store,0,status+Ui.T("\nПредлагаю сменить склад всего документа.\n")+Describe(store,need));
        }
        throw Error(status+Ui.T("\nНедостаточно свободного товара для всего документа. Подтверждённой замены нет."));
    }
}
