using System.Text.RegularExpressions;

namespace DeskGuide;

public record WatchIssue(string Message,string Advice,DateTime Seen);
public record WatchReport(Lang Language,string Context,string Summary,WatchIssue? Error);

public sealed class WatchAnalysis
{
    readonly List<WatchIssue> history=new();
    public IReadOnlyList<WatchIssue> History=>history;
    string lastCode="";
    Lang lastLanguage;
    const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static bool Has(string text,string pattern)=>Regex.IsMatch(text,pattern,Flags);
    static string Clip(string s,int max)=>s.Length<=max?s:s[..max]+"…";

    static bool Diagnostic(string line)
    {
        if(Has(line,@"^(?:#|//|/\*|print\s*\(|console\.|raise\s|throw\s|(?:if|def|class|import)\s|[\x22'])"))return false;
        if(Has(line,@"(?:^|\s)(?:no|0)\s+(?:errors?\b|ошиб\w*)|^(?:ошиб\w*|errors?)\s*[:=]\s*0\b|без ошибок"))return false;
        return Has(line,@"\b(?:[CС][SЅ]|TS)\s?\d{4,5}\b|\b(?:\w*Exception|\w+Error)\b(?:\s*[:(]|\s*$)|(?:^|\s)(?:error|ошибка|ошибки)\s*[:(]|\b(?:unhandled exception|ошибка при вызове|ошибка выполнения|ошибка компиляции|переменная не определена|поле объекта не обнаружено|метод объекта не обнаружен|не определена процедура|ожидается символ|неверное число параметров|undefined name|failed assertion|syntax error|build failed|сборка завершилась с ошибками)\b");
    }

    static string Recommend(string message)
    {
        if(Has(message,@"CS0103|TS2304|NameError|ReferenceError|Undefined name|переменная не определена|не определена процедура"))
            return Ui.T("Сверьте имя с объявлением и проверьте область видимости. Если символ из другого модуля, проверьте импорт.");
        if(Has(message,@"AttributeError|поле объекта|метод объекта|CS1061|TS2339"))
            return Ui.T("Проверьте тип полученного объекта и точное имя поля или метода. Убедитесь, что оно доступно в текущем контексте.");
        if(Has(message,@"NullReference|undefined|null check|NoneType"))
            return Ui.T("Проверьте значение перед обращением к свойству. Обработайте пустой результат до чтения объекта.");
        if(Has(message,@"TypeError|CS0029|TS2322|CS1503|not assignable|неверн\w+ тип"))
            return Ui.T("Сравните ожидаемый и фактический типы. Проверьте источник значения и преобразование перед передачей аргумента.");
        if(Has(message,@"indentation|TabError"))return "Выровняйте отступы внутри блока. Не смешивайте табуляцию с пробелами.";
        if(Has(message,@"expected.*:|ожидается.*двоеточ"))return "Проверьте двоеточие после заголовка функции, условия или цикла и отступ следующей строки.";
        if(Has(message,@"CS1002|TS1005|expected.*;"))return "Сверьте ожидаемый разделитель с концом указанной и предыдущей строки. Проверьте закрывающие скобки.";
        if(Has(message,@"ModuleNotFound|ImportError|CS0246|TS2307"))return "Проверьте имя пакета, путь импорта и выбранное окружение проекта.";
        if(Has(message,@"IndexError|IndexOutOfRange|RangeError"))return "Проверьте длину коллекции и границы индекса. Учтите пустой список.";
        if(Has(message,@"ZeroDivision|DivideByZero"))return "Обработайте нулевой знаменатель перед делением.";
        if(Has(message,@"SyntaxError|syntax error|ожидается"))return "Начните с предыдущей строки. Проверьте скобки, кавычки, разделители и границы блоков.";
        return Ui.T("Откройте первую строку из вашего проекта в стеке вызовов. Проверьте входные данные и выделите этот участок для правки с ИИ.");
    }

    static Lang FromError(string line)
    {
        if(Has(line,@"\b[CС]S\s?\d{4}|\.cs\b|System\.\w+Exception"))return Lang.CSharp;
        if(Has(line,@"\bTS\s?\d{4}|\.ts\b"))return Lang.TypeScript;
        if(Has(line,@"\.dart\b|FlutterError"))return Lang.Dart;
        if(Has(line,@"\.js\b|Uncaught\s+|ReferenceError"))return Lang.JavaScript;
        if(Has(line,@"\.py\b|NameError|IndentationError|SyntaxError: expected|ModuleNotFoundError|Traceback|ZeroDivisionError"))return Lang.Python;
        if(Has(line,@"\{(?:ОбщийМодуль|Документ|Справочник|Обработка)|переменная не определена|поле объекта|метод объекта"))return Lang.Bsl;
        return Lang.Auto;
    }

    public static string? TryRepair(string source,Lang lang,string message)
    {
        if(source.Length==0 || source.Length>250000 || lang is not (Lang.Python or Lang.CSharp))return null;
        var lines=source.Split('\n');
        int row;
        string add;
        if(lang==Lang.CSharp){
            var m=Regex.Match(message,@"\((\d+),\s*\d+\)\s*:\s*(?:error|ошибка)\s+CS1002\b",Flags);
            if(!m.Success || !int.TryParse(m.Groups[1].Value,out row) || row<1 || row>lines.Length)return null;
            row--;
            if(lines[row].TrimEnd().EndsWith(';') || lines[row].Contains("//"))return null;
            add=";";
        }
        else{
            if(!Has(message,@"SyntaxError.*expected\s+['""]?:"))return null;
            var candidates=Enumerable.Range(0,lines.Length)
                .Where(i=>Regex.IsMatch(lines[i],@"^\s*(?:async\s+)?def\s+\w+\s*\([^\r\n]*\)\s*$")).Take(2).ToArray();
            if(candidates.Length!=1)return null;
            row=candidates[0];add=":";
        }
        if(BslCheck.Inspect(source,lang).Ok)return null;
        lines[row]=lines[row].Insert(lines[row].TrimEnd().Length,add);
        string next=string.Join("\n",lines);
        return BslCheck.Inspect(next,lang).Ok?next:null;
    }

    public WatchReport Analyze(string text,Lang chosen)
    {
        text=Clip(text.Trim(),60000);
        var lines=text.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var errors=lines.Where(line=>Diagnostic(Clip(line,1000))).Select(line=>Clip(line,450)).Distinct().Take(5).ToArray();
        var detected=CodeLanguage.Detect("",text);
        var lang=chosen!=Lang.Auto?chosen:detected;
        int firstCode=Array.FindIndex(lines,l=>Has(l,@"^(?:\d+\s+)?(?:def |async def |class |using |namespace |public |private |void |static |final |var |const |let |function |interface |import |return |print\(|Console\.|console\.|Процедура |Функция |Если |Сообщить\(|КонецПроцедуры|\w+\s*=[^=])"));
        if(errors.Length!=0){
            var deduced=FromError(text);
            if(chosen==Lang.Auto)lang=deduced!=Lang.Auto?deduced:lastLanguage!=Lang.Auto?lastLanguage:detected;
            if(lastLanguage!=Lang.Auto && lang!=lastLanguage){lastCode="";lastLanguage=lang;}
            if(firstCode>=0 && (lastCode.Length==0 || firstCode<Array.FindIndex(lines,l=>Diagnostic(Clip(l,1000))) && !lines.Take(firstCode).Any(l=>l.Contains("Traceback")))){
                lastCode=Clip(string.Join("\n",lines.Skip(firstCode).TakeWhile(l=>!Diagnostic(l))),2200);
                lastLanguage=lang;
            }
            foreach(var line in errors.Reverse()){
                var old=history.FirstOrDefault(i=>i.Message==line);
                if(old!=null)history.Remove(old);
                history.Insert(0,old??new(line,Recommend(line),DateTime.Now));
            }
            if(history.Count>5)history.RemoveRange(5,history.Count-5);
            var location=lines.LastOrDefault(l=>Has(l,@"\bFile\s+.+line\s+\d+|\bat .+:\d+:\d+"));
            var summary=string.Join("\n",errors);
            if(location!=null && !errors.Contains(location))summary=Clip(location,240)+"\n"+summary;
            var context=(lastCode==""?"":lastCode+"\n\n")+Ui.T("Диагностика запуска\n")+summary;
            return new(lang,context,Ui.T("Возможная ошибка · ")+errors[0],history[0]);
        }

        if(firstCode>=0){
            lastLanguage=lang;
            lastCode=Clip(text[text.IndexOf(lines[firstCode],StringComparison.Ordinal)..],2200);
            string note=lang==Lang.Auto?Ui.T("Виден фрагмент кода. Уточните язык."):lang.Label()+Ui.T(" · видимый фрагмент");
            if(lang!=Lang.Auto){
                var parsed=BslCheck.Inspect(lastCode,lang);
                note+=parsed.Ok?Ui.T(". Явных ошибок синтаксиса не найдено."):parsed.Row>0?(Ui.IsEnglish ? $". Check line {parsed.Row} of the recognized text and its indentation." : $". Проверьте строку {parsed.Row} распознанного текста и отступы."):Ui.T(". Сверьте распознанный текст с исходником.");
            }
            return new(lang,lastCode,note,null);
        }
        return new(chosen==Lang.Auto?lastLanguage:chosen,lastCode,Ui.T("Видимых сообщений об ошибках нет. Результат запуска не подтверждён."),null);
    }
}
