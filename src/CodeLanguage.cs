using System.Text.RegularExpressions;

namespace DeskGuide;

// Values are shared with dg_check and the language selector.
public enum Lang { Auto,CSharp,Python,Dart,JavaScript,TypeScript,Bsl }

public static class CodeLanguage
{
    static readonly string[] Names={"Авто","C#","Python","Dart","JavaScript","TypeScript","1С · BSL"};
    static readonly string[] Extensions={"",".cs",".py",".dart",".js",".ts",".bsl"};
    public static string Label(this Lang lang)=>lang is Lang.Auto or Lang.Bsl?Ui.T(Names[(int)lang]):Names[(int)lang];
    public static string Extension(this Lang lang)=>Extensions[(int)lang];
    public static Lang Detect(string code,string context)
    {
        string sample=code[..Math.Min(code.Length,12000)];
        string visible=context[..Math.Min(context.Length,12000)];
        if(string.IsNullOrWhiteSpace(sample))sample=visible;
        bool Has(string pattern)=>Regex.IsMatch(sample,pattern,RegexOptions.Multiline|RegexOptions.CultureInvariant);
        if(Has(@"(?i)^[ \t]*(Процедура|Функция|КонецПроцедуры|КонецФункции|Сообщить|Перем|КонецЕсли)\b"))return Lang.Bsl;
        if(Has(@"\bConsole\.Write|\bstatic\s+void\s+Main\b|^[ \t]*(using\s+[\w.]+\s*;|namespace\s+\w+|public\s+(?:sealed\s+)?class\s+\w+)"))return Lang.CSharp;
        if(Has(@"\bvoid\s+main\s*\(|\bFuture<|^[ \t]*import\s+['""](?:package:|dart:)|\b(?:StatelessWidget|StatefulWidget)\b"))return Lang.Dart;
        if(Has(@"^[ \t]*((?:async\s+)?def\s+\w+\s*\(|from\s+[\w.]+\s+import\b|import\s+\w+\s*$|class\s+\w+.*:\s*$|if\s+__name__|print\s*\(.*\)\s*$)"))return Lang.Python;
        if(Has(@"\b(interface\s+\w+\s*\{|type\s+\w+\s*=|(?:const|let|var)\s+\w+\s*:|\w+\s*:\s*(?:string|number|boolean)\b)"))return Lang.TypeScript;
        bool js=Has(@"\b(function\s+\w+\s*\(|console\.log\s*\(|(?:const|let)\s+\w+\s*=)");
        var files=Regex.Matches(visible,@"(?i)\b[\w-]+(\.(?:cs|py|dart|js|ts|bsl))\b")
            .Select(m=>(Lang)Array.IndexOf(Extensions,m.Groups[1].Value.ToLowerInvariant())).Distinct().Take(2).ToArray();
        if(files.Length==1 && (!js || files[0]==Lang.TypeScript))return files[0];
        return js?Lang.JavaScript:Lang.Auto;
    }
}
