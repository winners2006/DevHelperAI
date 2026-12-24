using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeskGuide;

public sealed record BslCheck(bool Ok,string Message,int Row=0,string? Suggestion=null)
{
    [DllImport("DeskGuideSyntax",CallingConvention=CallingConvention.Cdecl)]
    static extern int dg_check(byte[] data,int size,[Out] int[] rows,int capacity,int language);
    static int[] Errors(string text,Lang language=Lang.Bsl)
    {
        var bytes=Encoding.UTF8.GetBytes(text);
        int[] rows=new int[16];
        int n=dg_check(bytes,bytes.Length,rows,rows.Length,(int)language);
        if(n==-2)throw new TimeoutException();
        if(n<0) throw new InvalidOperationException(Ui.T("Не удалось загрузить грамматику."));
        return rows[..n];
    }

    static readonly Dictionary<string,string> Open=new(StringComparer.OrdinalIgnoreCase){
        ["Процедура"]="КонецПроцедуры",["Функция"]="КонецФункции",["Если"]="КонецЕсли;",
        ["Для"]="КонецЦикла;",["Пока"]="КонецЦикла;",["Попытка"]="КонецПопытки;"};
    static readonly Dictionary<string,string> Typos=new(StringComparer.OrdinalIgnoreCase){
        ["КонецПроцедур"]="КонецПроцедуры",["КонецФункци"]="КонецФункции",
        ["КонецЕси"]="КонецЕсли",["КонецЦикл"]="КонецЦикла",["КонецПопытк"]="КонецПопытки"};
    static string? Suggest(string source)
    {
        var nl=source.Contains("\r\n")?"\r\n":"\n";
        var lines=source.Replace("\r\n","\n").Split('\n');
        Stack<(string close,string indent)> stack=new();
        for(int i=0;i<lines.Length;i++){
            var m=Regex.Match(lines[i],@"^(\s*)([а-яА-ЯёЁ]+)(.*)$");
            if(!m.Success)continue;
            var word=m.Groups[2].Value;
            var tail=m.Groups[3].Value;
            if(Open.TryGetValue(word,out var close)){
                if(!Regex.IsMatch(tail,@"(?i)\bКонец(Если|Цикла|Попытки|Процедуры|Функции)\b"))
                    stack.Push((close,m.Groups[1].Value));
                continue;
            }
            if(!Regex.IsMatch(tail,@"^\s*;?\s*(?://.*)?$")||stack.Count==0)continue;
            if(Typos.TryGetValue(word,out var spelling)){
                lines[i]=m.Groups[1].Value+spelling+tail;
                word=spelling;
            }
            if(!word.StartsWith("Конец",StringComparison.OrdinalIgnoreCase))continue;
            if(word.Equals(stack.Peek().close.TrimEnd(';'),StringComparison.OrdinalIgnoreCase)){stack.Pop();continue;}
            if(!Regex.IsMatch(word,@"(?i)^Конец(Функции|Процедуры|Если|Цикла|Попытки)$")) continue;
            if(stack.Count>1 && stack.Skip(1).First().close.TrimEnd(';').Equals(word,StringComparison.OrdinalIgnoreCase)){
                var before=stack.Pop();
                lines[i]=before.indent+before.close+nl+lines[i];
                stack.Pop();
            } else if((word.Equals("КонецПроцедуры",StringComparison.OrdinalIgnoreCase)||
                   word.Equals("КонецФункции",StringComparison.OrdinalIgnoreCase))&& !stack.Peek().close.EndsWith(';'))
                lines[i]=m.Groups[1].Value+stack.Pop().close+tail;
            else return null;
        }
        if(stack.Count>3) return null;
        string result=string.Join(nl,lines);
        while(stack.Count>0){
            var last=stack.Pop();
            if(!result.EndsWith('\n'))result+=nl;
            result+=last.indent+last.close;
        }
        return source!=result && Errors(result).Length==0?result:null;
    }

    public static BslCheck Inspect(string text,Lang language=Lang.Bsl)
    {
        if(string.IsNullOrWhiteSpace(text))return new(false,Ui.T("Вставьте код для проверки."));
        if(text.Length>250000)return new(false,Ui.T("Текст больше 250 000 знаков. Выберите меньший фрагмент."));
        if(text.Contains('\0'))return new(false,Ui.T("Недопустимый нулевой символ в тексте."));
        try {
            if(language==Lang.Auto)return new(false,Ui.T("Уточните язык в списке слева."));
            var errors=Errors(text,language);
            if(errors.Length==0)return new(true,Ui.T("Синтаксический разбор пройден. Типы и выполнение не проверялись."));
            var patch=language==Lang.Bsl?Suggest(text):null;
            if(patch==null)
                return new(false,Ui.T("Синтаксис ")+language.Label()+Ui.T(" · строки ")+string.Join(", ",errors.Take(6))+Ui.T(". Проверьте выражения и границы блоков."),errors[0]);
            var a=text.Split('\n');var b=patch.Split('\n');
            int line=0;
            while(line<Math.Min(a.Length,b.Length)&&a[line]==b[line])line++;
            return new(false,(Ui.IsEnglish ? $"Line {line+1} · review the suggested block ending." : $"Строка {line+1} · проверьте предложенное закрытие блока."),line+1,patch);
        } catch(TimeoutException){
            return new(false,Ui.T("Истекло время разбора. Выберите меньший фрагмент."));
        } catch(Exception ex) when(ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or InvalidOperationException){
            return new(false,Ui.T("Анализатор синтаксиса недоступен. Проверьте установку и архитектуру x64."));
        }
    }

    public static string ApplyResponse(string source,string response)
    {
        using var json=JsonDocument.Parse(response);
        var original=json.RootElement.GetProperty("before").GetString();
        var replace=json.RootElement.GetProperty("after").GetString();
        if(string.IsNullOrWhiteSpace(original)||string.IsNullOrWhiteSpace(replace)||replace.Length>8000||original==replace)
            throw new InvalidDataException(Ui.T("Модель не предложила конкретной замены."));
        var norm=source.Replace("\r\n","\n");
        original=original.Replace("\r\n","\n");
        int index=norm.IndexOf(original,StringComparison.Ordinal);
        if(index<0 || norm.LastIndexOf(original,StringComparison.Ordinal)!=index)
            throw new InvalidDataException(Ui.T("Не найден единственный точный фрагмент. Уточните выбор кода."));
        string proposal=norm.Remove(index,original.Length).Insert(index,replace.Replace("\r\n","\n"));
        if(source.Contains("\r\n")) proposal=proposal.Replace("\n","\r\n");
        if(norm==proposal.Replace("\r\n","\n")) throw new InvalidDataException(Ui.T("Нет изменений."));
        return proposal;
    }

    public static string Changes(string oldText,string newText)
    {
        var a=oldText.Replace("\r\n","\n").Split('\n');
        var b=newText.Replace("\r\n","\n").Split('\n');
        int begin=0,end=0;
        while(begin<Math.Min(a.Length,b.Length)&&a[begin]==b[begin])begin++;
        while(end<Math.Min(a.Length,b.Length)-begin&&a[^(end+1)]==b[^(end+1)])end++;
        return Ui.T("Изменения со строки ")+(begin+1)+"\n"+
            string.Join("\n",a[begin..^end].Select(x=>"− "+x).Concat(b[begin..^end].Select(x=>"+ "+x)));
    }
}
