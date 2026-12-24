using System.Globalization;
using System.Text.RegularExpressions;

namespace DeskGuide;

internal sealed record DocumentOptions(int Rows,decimal Quantity,decimal? Price)
{
    public bool CheckStock{get;init;}
    public static string Format(decimal n)=>n.ToString("0.############################",CultureInfo.InvariantCulture).Replace('.',',');
    public static decimal Number(string text){
        text=text.Trim().Replace('\u00a0',' ').Replace('\u202f',' ');
        if(!Regex.IsMatch(text,@"^(?:\d+|\d{1,3}(?: \d{3})+)(?:[,.]\d{1,6})?$") ||
           !decimal.TryParse(text.Replace(" ","").Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n))
            throw new InvalidOperationException(Ui.T("Не распознано числовое значение."));
        return n;
    }
    public static DocumentOptions Parse(string rows,string qty,string price){
        try{
            if(int.TryParse(rows,out int count) && count is >=0 and <=20){
                var q=Number(qty);
                decimal? p=string.IsNullOrWhiteSpace(price)?null:Number(price);
                if(q is >0 and <=999999 && (p==null || p>0) && (count>0 || p==null))return new(count,q,p);
            }
        }catch(InvalidOperationException){}
        throw new ArgumentException(Ui.T("Укажите 0–20 строк, положительное количество и при необходимости контрольную цену."));
    }
    public static DocumentOptions FromGoal(string text){
        string Find(string pattern,string fallback){
            var m=Regex.Match(text,pattern,RegexOptions.IgnoreCase);
            return m.Success?m.Groups[1].Value:fallback;
        }
        var rows=Find(@"\b(\d+)\s+строк","1");
        var qty=Find(@"\b(?:количеств[оае]|кол-во)\s*[:=]?\s*(\d+(?:[.,]\d+)?)","1");
        var price=Find(@"\bцен[аеуы]\s*[:=]?\s*(\d+(?:[.,]\d+)?)","");
        try{return Parse(rows,qty,price);}catch(ArgumentException){return new(1,1,null);}
    }
    public string Summary=>Rows==0?Ui.T("Только шапка, без товарной таблицы."):
        (Ui.IsEnglish ? $"Rows · {Rows}, quantity · {Format(Quantity)}. Price from 1C" : $"Строк · {Rows}, количество · {Format(Quantity)}. Цена из 1С")+(Price is decimal p?Ui.T(" должна быть ")+Format(p):"")+".";
}

internal sealed record DocumentField(string Name,ProjectWord Point);
internal sealed record GoodsRow(int Number,ProjectWord Item,ProjectWord Amount,string Name,decimal Quantity,decimal? Price);
internal sealed record DocumentForm(List<DocumentField> Missing,Dictionary<string,string> Values,ProjectWord? Add,List<GoodsRow> Rows)
{
    static readonly Dictionary<string,string> Lists=new(StringComparer.OrdinalIgnoreCase){
        ["Организация"]="Организации",["Контрагент"]="Контрагенты",["Партнер"]="Партнеры",
        ["Склад"]="Склады",["Договор"]="Договоры",["Подразделение"]="Подразделения",
        ["Клиент"]="Партнеры",["Покупатель"]="Контрагенты",["Поставщик"]="Контрагенты",
        ["Валюта"]="Валюты",["Касса"]="Кассы",["Банковский счет"]="Банковские счета",
        ["Соглашение"]="Соглашения",["Номенклатура"]="Номенклатура",["Менеджер"]="Пользователи"
    };
    static string Clean(string text)=>Regex.Replace(text.Trim(),@"\s+"," ").Replace('ё','е');
    static bool Same(string a,string b)=>Clean(a).Equals(Clean(b),StringComparison.OrdinalIgnoreCase);
    static int Right(ProjectWord w)=>w.Left+w.Width;
    static int Mid(ProjectWord w)=>w.Top+w.Height/2;
    static bool Aligned(ProjectWord a,ProjectWord b)=>Math.Abs(Mid(a)-Mid(b))<=Math.Max(5,Math.Max(a.Height,b.Height)*.55);
    static InvalidOperationException Fail(string why)=>new(why);
    public static List<ProjectWord> RedLines(byte[] pixels,int width,int height,CancellationToken token){
        var result=new List<ProjectWord>();
        for(int y=0;y<height;y++){
            if(y%64==0)token.ThrowIfCancellationRequested();
            int start=-1,last=-1,count=0;
            for(int x=0;x<=width;x++){
                int i=(y*width+x)*4;
                if(x<width && pixels[i+2]>155 && pixels[i+2]-pixels[i]>75 && pixels[i+2]-pixels[i+1]>75){
                    if(start<0)start=x;
                    last=x;count++;
                }else if(start>=0 && (x==width || x-last>8)){
                    int length=last-start+1;
                    if(length>=35 && count*4>=length){
                        var k=result.FindLastIndex(w=>y-w.Top-w.Height<=1 && Math.Abs(w.Left-start)<=6 && Math.Abs(w.Width-length)<=10);
                        if(k<0)result.Add(new("",start,y,length,1));
                        else result[k]=result[k] with{Height=y-result[k].Top+1};
                        if(result.Count>200)throw Fail(Ui.T("Слишком много красных отметок на форме."));
                    }
                    start=-1;count=0;
                }
            }
        }
        return result.Where(w=>w.Height<=5).ToList();
    }
    public static bool HasList(ProjectFrame page,string field)=>page.Words.Any(w=>Same(w.Text,"Выбрать")) &&
        page.Words.Any(w=>Same(w.Text,Lists[field]) || Same(w.Text,Lists[field]+" (выбор)") || Same(w.Text,Lists[field]+": выбор"));
    public static ProjectWord Choice(ProjectFrame page,string field,ProjectFrame before,string old="",string? required=null){
        var headers=page.Words.Where(w=>Same(w.Text,"Наименование") && !before.Words.Contains(w)).ToArray();
        if(!HasList(page,field) || headers.Length!=1 || page.Words.Count(w=>Same(w.Text,"Выбрать"))!=1)
            throw Fail(Ui.T("Не подтверждён справочник «")+Lists[field]+"».");
        var header=headers[0];
        var choices=page.Words.Where(w=>w.Top>header.Top+header.Height && w.Top<Math.Min(page.Height*.91,header.Top+header.Height*16) &&
            Math.Abs(w.Left-header.Left)<Math.Max(24,header.Height*2) && !before.Words.Contains(w) &&
            Regex.IsMatch(w.Text,@"^[\p{L}\d«""][\p{L}\d №().«»""/_-]{0,89}$") &&
            !Regex.IsMatch(w.Text,@"^(?:Выбрать|Создать|Отмена|Закрыть|Добавить|Провести|Записать|Найти|Еще|Ещё|Поиск|Удалить|Изменить|Итого|Показать|Группа|Архив|Все|Помечен)\b",RegexOptions.IgnoreCase))
            .OrderByDescending(w=>Regex.IsMatch(w.Text,@"\b(тест|демо)",RegexOptions.IgnoreCase)).ThenBy(w=>w.Top).ToList();
        foreach(var word in choices)
            if((required==null || word.Text.Equals(required,StringComparison.OrdinalIgnoreCase)) && !Same(word.Text,old) && page.Words.Count(w=>Same(w.Text,word.Text))==1)return word;
        throw Fail(Ui.T("Нет однозначной видимой записи в справочнике «")+Lists[field]+"».");
    }

    internal static bool Supported(string name)=>Lists.ContainsKey(name);
    readonly Dictionary<string,ProjectWord> positions=new(StringComparer.OrdinalIgnoreCase);
    public ProjectWord Point(DocumentFailure fault){
        var missing=Missing.SingleOrDefault(f=>Same(f.Name,fault.Field));
        if(!fault.Replace && missing!=null)return missing.Point;
        if(fault.Replace && missing==null && Values.ContainsKey(fault.Field) && positions.TryGetValue(fault.Field,out var point))return point;
        throw Fail(Ui.T("Состояние поля «")+fault.Field+Ui.T("» не соответствует сообщению 1С."));
    }
    public static DocumentForm Read(ProjectFrame page,string? sought=null){
        var missing=new List<DocumentField>();
        var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var rows=new List<GoodsRow>();
        var form=new DocumentForm(missing,values,null,rows);
        var words=page.Words.Where(w=>w.Top>page.Height*.05 && w.Top<page.Height*.95).ToArray();
        var tokens=page.Tokens.Count>0?page.Tokens:words;
        var names=tokens.Where(w=>Same(w.Text,"Номенклатура")).ToList();
        var tables=names.Where(n=>tokens.Any(w=>Aligned(w,n) && Same(w.Text,"Количество"))).ToArray();
        if(tables.Length>1)throw Fail(Ui.T("Несколько товарных таблиц."));
        var table=tables.SingleOrDefault();
        var stop=table?.Top??page.Height;
        var marks=page.Underlines.Where(m=>m.Top<stop).ToList();
        var labels=new List<(ProjectWord Word,string Name,string Inline,bool Star)>();
        foreach(var word in words.Where(w=>w.Top<stop)){
            var match=Regex.Match(Clean(word.Text),@"^(?<name>[\p{L}][\p{L} -]{1,44}?)(?<suffix>\s*[*:：]+\s*)(?<value>.*)$");
            string name=match.Success?match.Groups["name"].Value.Trim():Clean(word.Text);
            bool star=match.Groups["suffix"].Value.Contains('*');
            if(!Lists.ContainsKey(name) && !star)continue;
            var inline=match.Groups["value"].Value.Trim();
            if(inline=="*"){star=true;inline="";}
            labels.Add((word,name,inline,star));
        }
        foreach(var (label,name,inline,star) in labels){
            int end=labels.Where(l=>l.Word.Left>label.Left && Aligned(label,l.Word)).Select(l=>l.Word.Left).DefaultIfEmpty(page.Width).Min();
            var red=marks.Where(m=>m.Left>=Right(label)-5 && m.Left<end && m.Left-Right(label)<Math.Max(180,page.Width*.18) &&
                m.Top>=Mid(label) && m.Top<=label.Top+label.Height*2).ToArray();
            if(red.Length>1)throw Fail(Ui.T("Неясные границы поля «")+name+"».");
            var adjacent=words.Where(w=>w.Left>=Right(label) && w.Left<end && Aligned(label,w) && w.Left-Right(label)<page.Width*.22).ToArray();
            bool required=red.Length==1 || (sought!=null && Same(sought,name) && label.Text.TrimEnd().EndsWith(':')) || star || adjacent.Any(w=>w.Text=="*");
            var text=inline!=""?inline:string.Join(" ",adjacent.Where(w=>w.Text!="*").OrderBy(w=>w.Left).Select(w=>w.Text));
            if(!required && text.Length==0)continue;
            if(!Lists.ContainsKey(name))throw Fail(Ui.T("Неизвестный обязательный реквизит «")+name+"».");
            if(labels.Count(l=>Same(l.Name,name))!=1)throw Fail(Ui.T("Неоднозначный реквизит «")+name+"».");
            if(text!=""){
                if(red.Length>0)throw Fail(Ui.T("В обязательном поле «")+name+Ui.T("» уже виден текст. Проверьте его вручную."));
                var position=inline==""?adjacent.FirstOrDefault(w=>w.Text!="*"):
                    page.Tokens.Where(w=>Aligned(label,w) && w.Left>label.Left && Right(w)<=Right(label)+3 && text.StartsWith(w.Text,StringComparison.Ordinal))
                        .OrderBy(w=>w.Left).FirstOrDefault();
                if(position!=null)form.positions.Add(name,position);
                values.Add(name,text);
                continue;
            }
            var point=red.Length==1?red[0] with{Top=label.Top,Height=label.Height,Width=Math.Min(red[0].Width,60)}:
                new ProjectWord("",Right(label)+8,label.Top,30,label.Height);
            if(Right(point)>=end)throw Fail(Ui.T("Не подтверждена область ввода «")+name+"».");
            if(red.Length==1)marks.Remove(red[0]);
            missing.Add(new(name,point));
        }
        if(marks.Count!=0)throw Fail(Ui.T("Не распознана подпись обязательного поля. Проверьте красное подчёркивание."));
        if(table==null)return form;
        var headers=tokens.Where(w=>Aligned(table,w)).OrderBy(w=>w.Left).ToArray();
        ProjectWord Header(string pattern){
            var matches=headers.Where(w=>Regex.IsMatch(w.Text,pattern,RegexOptions.IgnoreCase)).ToArray();
            return matches.Length==1?matches[0]:throw Fail(Ui.T("Нужны однозначные колонки номера, номенклатуры, количества и цены."));
        }
        var number=Header(@"^(?:№|N|No|N2|Номер)$");
        var qty=Header("^Количество$");
        var price=Header("^Цена$");
        if(!(number.Left<table.Left && table.Left<qty.Left && qty.Left<price.Left))throw Fail(Ui.T("Неподдерживаемый порядок столбцов."));
        var buttons=words.Where(w=>Same(w.Text,"Добавить") && w.Top<table.Top && table.Top-w.Top<table.Height*7).ToArray();
        if(buttons.Length>1)throw Fail(Ui.T("Несколько команд добавления строки."));
        var nums=tokens.Where(w=>w.Top>table.Top+table.Height && w.Top<page.Height*.94 &&
            w.Left>=number.Left-number.Height && w.Left<table.Left-5 && Regex.IsMatch(w.Text,@"^\d{1,3}$")).OrderBy(w=>w.Top).ToArray();
        var cellMarks=page.Underlines.Where(w=>w.Top>=stop).ToList();
        foreach(var num in nums){
            if(num.Text!=(rows.Count+1).ToString())throw Fail(Ui.T("Не подтверждена последовательная нумерация строк."));
            (string text,ProjectWord point) Cell(ProjectWord h){
                int left=h.Left-8;
                int right=headers.Where(w=>w.Left>h.Left).Select(w=>w.Left-8).DefaultIfEmpty(page.Width).Min();
                var parts=tokens.Where(w=>w.Left>=left && w.Left<right && Aligned(w,num)).OrderBy(w=>w.Left).ToList();
                var lines=cellMarks.Where(w=>w.Left>=left && w.Left<right && w.Top>=Mid(num) && w.Top<num.Top+num.Height*2).ToList();
                if(lines.Count>1 || parts.Any(w=>Right(w)>right+4))throw Fail(Ui.T("Не удалось определить границы ячейки."));
                if(lines.Count==1){
                    if(parts.Count>0)throw Fail(Ui.T("Неоднозначная отметка в заполненной ячейке."));
                    cellMarks.Remove(lines[0]);
                }
                var point=parts.FirstOrDefault()??new ProjectWord("",h.Left,num.Top,Math.Min(40,h.Width),num.Height);
                return (string.Join(" ",parts.Select(w=>w.Text)),point);
            }
            var item=Cell(table);var amount=Cell(qty);var cost=Cell(price);
            rows.Add(new(rows.Count+1,item.point,amount.point,item.text,
                amount.text==""?0:DocumentOptions.Number(amount.text),cost.text==""?null:DocumentOptions.Number(cost.text)));
        }
        if(cellMarks.Count!=0)throw Fail(Ui.T("Остались неизвестные обязательные ячейки."));
        return form with{Add=buttons.SingleOrDefault()};
    }
}
