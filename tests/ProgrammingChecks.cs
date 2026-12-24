using DeskGuide;
using System.Windows.Controls;
using System.Windows;
using System.IO;
using System.Xml.Linq;
using System.Net.Http;
using System.Text.Json;

static class ProgrammingChecks
{
    public static async Task Run(MainWindow win, string root,Action<bool,string> check,Action<string> render,string[] args)
    {
        const string valid="Процедура Пример()\n    Сообщить(\"Привет\");\nКонецПроцедуры";
        var sample=new OneCContext().Generate();
        check(BslCheck.Inspect(valid).Ok && BslCheck.Inspect(sample).Ok,"нативный анализ BSL");
        check(sample.Contains("ДГНайтиДокументы(")&&sample.Contains("ТабличныеЧасти")&&
            sample.Contains("СписокВыбора.Добавить")&&sample.Contains("Кандидаты.Количество() = 1")&&sample.Contains("Метаданные.Документы.Найти"),"связь формы и поиска метаданных");
        check(!BslCheck.Inspect("Процедура НеТак(\nК = ;").Ok,"повреждённый модуль отклонён");
        foreach(var bad in new[]{valid.Replace("КонецПроцедуры","КонецПроцедур"),valid.Replace("КонецПроцедуры","КонецФункции"),valid.Replace("КонецПроцедуры","")}){
            var fix=BslCheck.Inspect(bad);
            check(!fix.Ok && fix.Suggestion!=null && BslCheck.Inspect(fix.Suggestion).Ok,"исправление завершения процедуры");
        }
        check(BslCheck.Inspect("Процедура Тест()\nПока Истина Цикл\nПрервать;\nКонецЦикла;\nКонецПроцедуры").Ok,"нормальное окончание цикла Пока");
        check(!BslCheck.Inspect("Процедура Тест()\nПока Истина Цикл\nПрервать;\nКонецЦикла;\nА = ;\nКонецПроцедуры").Ok,"ошибка после цикла не скрыта");
        var literals=valid.Replace("Привет","КонецПроцедур // Если");
        check(BslCheck.Inspect(literals).Suggestion==null,"нет изменений в строковых литералах");
        var conf=new Options{Mode=Mode.Server,ServerUrl="https://test.invalid/v1",ServerModel="demo"};
        var stub=new Stub();
        using var client=new HttpClient(stub);
        var decline=await Providers.FixBsl(conf,"Строка 2",valid,"",_=>false,default,client);
        check(decline==null && stub.Count==0,"отказ не передаёт BSL");
        var json=JsonSerializer.Serialize(new {before="Привет",after="Добрый день",reason="изменение"});
        stub.Reply=json;
        var answer=await Providers.FixBsl(conf,"текст ошибки",valid,"",r=>r.Json.Contains("текст ошибки"),default,client);
        check(answer!=null && answer.Contains("Добрый день") && stub.Count==1,"правка ИИ через тестовый совместимый сервис");
        var patch=BslCheck.ApplyResponse(valid,json);
        check(patch.Contains("Добрый день"),"единственный точный фрагмент ответа");
        try {BslCheck.ApplyResponse(valid+valid,json);throw new Exception();}catch(InvalidDataException){check(true,"неоднозначное исправление отклонено");}
        var folder=ReportProject.Export(root,sample);
        var files=Directory.GetFiles(folder,"*.xml",SearchOption.AllDirectories);
        var elements=files.SelectMany(f=>XDocument.Load(f).Descendants()).ToArray();
        check(files.Length==3 && elements.Any(e=>e.Name.LocalName=="Event" && e.Value=="ПриСозданииНаСервере")
            && elements.Any(e=>e.Name.LocalName=="DefaultForm" && e.Value.EndsWith(".ФормаОтчета"))
            &&File.ReadAllText(Directory.GetFiles(folder,"Module.bsl",SearchOption.AllDirectories).Single())==sample,
            "связи исходников и событие формы");
        if(args.Length>0)ReportProject.Export(args[0],sample);
        var code=(TextBox)win.FindName("ReportCode");
        void Click(string name)=>((Button)win.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(!code.IsReadOnly && ((TabItem)win.FindName("ReportTab")).Header.ToString()=="Программирование в 1С","редактор произвольных модулей");
        code.Text=valid.Replace("КонецПроцедуры","КонецПроцедур");
        var original=code.Text;
        Click("CheckBsl");
        check(((Button)win.FindName("AcceptFix")).IsEnabled && code.Text==original,"предпросмотр без перезаписи");
        render("check-bsl");
        Click("AcceptFix");
        check(BslCheck.Inspect(code.Text).Ok,"исправление с повторным анализом");
        Click("UndoFix");
        check(code.Text==original,"откат исправления");
        Click("CheckBsl");
        code.Text=valid;
        check(!((Button)win.FindName("AcceptFix")).IsEnabled,"устаревшую правку применить нельзя");
        Click("UseEvidence");
        check(code.Text==valid,"сбор метаданных не стирает редактор");
        ((TextBox)win.FindName("Input")).Text="Служебный текст\n{Модуль(2, 5)}: Переменная не определена (Тест)";
        Click("UseEvidence");
        check(((TextBox)win.FindName("BslError")).Text.StartsWith("{Модуль(") && code.Text==valid,"диагностика 1С извлечена без замены кода");
        Click("SaveBsl");
        check(Directory.GetFiles(Path.Combine(root,"Черновики"),"Модуль_*.bsl").Any(x=>File.ReadAllText(x)==code.Text),"сохранение точного текста");
    }
}
