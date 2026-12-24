using System.Text.RegularExpressions;

namespace DeskGuide;

internal sealed record DocumentFailure(string Field,bool Replace,string Detail)
{
    public bool Shortage{get;init;}
    const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    const string Name=@"[«""'„“]?(?<field>[\p{L}][\p{L} -]{0,43}?)[»""'“”]?";
    static readonly Regex Missing=new(@"^(?:(?:Поле|Реквизит|Значение поля) "+Name+@" не заполнен[оа]?|Не заполнен[оа]? (?:поле|реквизит) "+Name+@")[.!]?$",Flags);
    static readonly Regex Invalid=new(@"^(?:(?:Неверно|Некорректно) заполнен[оа]? (?:поле|реквизит) "+Name+
        @"|(?:Поле|Реквизит) "+Name+@" заполнен[оа]? (?:неверно|некорректно)|(?:Недопустимое|Неверное|Некорректное) значение (?:поля|реквизита) "+Name+
        @"|Значение (?:поля|реквизита) "+Name+@" (?:недопустимо|неверно|некорректно))[.!]?$",Flags);
    static readonly Regex Refused=new(@"^(?:(?<save>Запись не выполнена|Документ не записан|Не удалось записать документ)|(?<post>Проведение не выполнено|Документ не проведен|Не удалось провести документ))[.!]?$",Flags);
    static readonly Regex Conflict=new(@"(?:\b(?:проведено|записано|успешно|документ проведен|документ записан|недостаточно|не хватает|не удалось подключиться|превышено время|тайм-аут|соединение|блокировк\w*|нет прав|запрещено|устарел\w*|изменен другим|нарушение)\b|^\s*(?:ошибк|исключение|невозможно|критическая|отказано))",Flags);
    static string Normalize(string line)=>line.Trim().Replace('ё','е');
    public static bool Problem(string line){
        string s=Normalize(line);
        return Refused.IsMatch(s) || Missing.IsMatch(s) || Invalid.IsMatch(s) ||
            Regex.IsMatch(s,@"(?:запись не выполнена|проведение не выполнено|не удалось (?:провести|записать)|не заполнен|не провед[её]н|не записан|недопустимое значение|неверное значение|некорректное значение|заполнено неверно|недостаточно (?:товар|остат|прав|свободных остат)|не хватает|нет прав|запрещено|блокировк|соединение прервано)",Flags);
    }
    public static DocumentFailure? Parse(string action,string[] fresh){
        var lines=fresh.SelectMany(raw=>{
            string s=Normalize(raw);
            var pair=Regex.Split(s,@"(?:\s*:\s+|(?<=[.!])\s+|\s+[-–—]\s+)");
            return pair.Length==2 && Refused.IsMatch(pair[0])?pair:new[]{s};
        }).ToArray();
        var shortage=lines.Where(s=>Regex.IsMatch(s,@"^(?:Недостаточно (?:остатков|товара|товаров|свободных остатков)|Не хватает (?:товара|товаров|остатков))\b",Flags)).ToArray();
        if(action=="Провести" && shortage.Length==1 && lines.Count(s=>Problem(s))==2 &&
            lines.Count(s=>Refused.Match(s).Groups["post"].Success)==1 &&
            !lines.Except(shortage).Any(s=>Conflict.IsMatch(s) || s.Contains('{')) &&
            !Conflict.IsMatch(Regex.Replace(shortage[0],@"^(Недостаточно|Не хватает) ","",Flags)))
            return new("Склад",true,shortage[0]){Shortage=true};
        if(lines.Any(s=>Conflict.IsMatch(s) || s.Contains('{') ||
            !Refused.IsMatch(s) && Regex.IsMatch(s,@"^(?:не удалось|не выполнено|неизвестн|недопустимая операция|значение не является)",Flags)))return null;
        var refused=lines.Select(s=>Refused.Match(s)).Where(m=>m.Success).ToArray();
        if(refused.Length!=1 || !refused[0].Groups[action=="Записать"?"save":"post"].Success)return null;
        var reasons=lines.Where(s=>!Refused.IsMatch(s) && Problem(s)).ToArray();
        if(reasons.Length!=1)return null;
        var reason=Missing.Match(reasons[0]);
        bool replace=!reason.Success;
        if(replace)reason=Invalid.Match(reasons[0]);
        if(!reason.Success)return null;
        var name=reason.Groups["field"].Value.Trim();
        if(!DocumentForm.Supported(name))return null;
        return new(name,replace,refused[0].Value+" · "+reasons[0]);
    }
    public static string Explain(string[] lines){
        string detail=string.Join(" · ",lines.Where(Problem).Take(4));
        string hint=Regex.IsMatch(detail,@"недостаточно (?:товар|остат)|не хватает",Flags)?
            Ui.T("Сверьте остатки, склад и дату. Количество и остатки не менялись автоматически."):
            Regex.IsMatch(detail,@"прав|запрещ",Flags)?"Проверьте права пользователя.":
            Ui.T("Сверьте состояние документа и сообщения 1С. Нет основания для автоматического исправления.");
        return detail+"\n"+hint;
    }
}
