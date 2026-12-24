using DeskGuide;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

static class CodeChecks
{
    public static async Task Run(MainWindow win,string root,Action<bool,string> check,Action<string> render)
    {
        var examples=new[]{
            (Lang.CSharp,"using System;\nclass Program { static void Main() { Console.WriteLine(42); } }","class P { void F( { int a = ; } }"),
            (Lang.Python,"def greet(name):\n    return 'Привет, ' + name\n","def broken(:\n  pass"),
            (Lang.Dart,"void main() {\n  print('Hello');\n}","void main( { final x = ; }"),
            (Lang.JavaScript,"function sum(a, b) { return a + b; }\nconsole.log(sum(1, 2));","const x = ;"),
            (Lang.TypeScript,"interface User { name: string }\nconst a: User = {name: 'A'};","let a: number = ;"),
            (Lang.Bsl,"Процедура Тест()\n    Сообщить(\"Привет\");\nКонецПроцедуры","Процедура Тест(\nА = ;")};
        T Find<T>(string name)=>(T)win.FindName(name);
        var tabs=Find<TabControl>("Tabs");
        tabs.SelectedItem=Find<TabItem>("CodeTab");
        var code=Find<TextBox>("SourceCode");
        var lang=Find<ComboBox>("CodeLang");
        var diag=Find<TextBox>("EditorContext");
        var status=Find<TextBlock>("Status");
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(win.FindName("BuildOneC")==null && win.FindName("ExportOneC")==null,"нет экспорта обработок");
        foreach(var (kind,ok,bad) in examples){
            check(CodeLanguage.Detect(ok,"")==kind && CodeLanguage.Detect("","test"+kind.Extension()+" - editor")==kind,"автоопределение "+kind);
            check(BslCheck.Inspect(ok,kind).Ok,"синтаксис "+kind);
            check(!BslCheck.Inspect(bad,kind).Ok,"обнаружение ошибки "+kind);
            code.Text=ok;
            Click("RunCheck");
            check(Find<TextBlock>("ReviewText").Text.Contains("пройден"),"редактор "+kind);
            Click("SaveSource");
            check(Directory.GetFiles(Path.Combine(root,"Черновики"),"*"+kind.Extension()).Any(path=>File.ReadAllText(path)==code.Text),"сохранение "+kind);
        }
        check(CodeLanguage.Detect("a + b","")==Lang.Auto,"нет догадок по неоднозначному коду");
        code.Text=examples[1].Item2;
        win.LoadCodeContext("main.dart | Visual Studio Code\nError: line 5");
        check(code.Text==examples[1].Item2&&diag.Text.Contains("Error") && win.EditorLanguage==Lang.Python,"контекст не портит код");
        lang.SelectedIndex=(int)Lang.CSharp;
        check(win.EditorLanguage==Lang.CSharp,"ручной приоритет языка");
        lang.SelectedIndex=(int)Lang.Bsl;
        code.Text=examples[5].Item2.Replace("КонецПроцедуры","КонецПроцедур");
        var before=code.Text;
        Click("RunCheck");
        check(Find<Button>("AcceptFix").IsEnabled && code.Text==before,"предпросмотр локального исправления");
        Click("AcceptFix");
        check(BslCheck.Inspect(code.Text).Ok,"повторная проверка принятого кода");
        Click("UndoFix");
        check(code.Text==before,"откат");
        Click("RunCheck");code.Text=examples[5].Item2;
        check(!Find<Button>("AcceptFix").IsEnabled,"сброс устаревшей правки");
        code.Text="=expr\r\n\t+abc\r\n";
        string copied="";
        win.CopySourceText(value=>copied=value);
        check(copied=="=expr\r\n\t+abc\r\n","копирование без преобразований и потери отступов");
        check(CodeLanguage.Detect("","VS Code\ndef greet(name):\n  pass")==Lang.Python,"язык видимого кода без имени файла");
        var opt=new Options{Mode=Mode.Server,ServerUrl="https://test.invalid/v1",ServerModel="demo"};
        var stub=new Stub();
        using var client=new HttpClient(stub);
        Task<string?> Call(string text,Func<Providers.Request,bool> consent)=>Providers.EditCode(opt,Lang.Python,"добавить единицу","тест",text,"",consent,default,client);
        check(await Call("",_=>false)==null && stub.Count==0,"отмена внешней передачи кода");
        stub.Reply=JsonSerializer.Serialize(new {code=examples[1].Item2});
        check(await Call("",r=>r.Json.Contains("Python"))==examples[1].Item2 && stub.Count==1,"создание с нуля");
        stub.Reply=JsonSerializer.Serialize(new {before="x",after="x + 1"});
        check(await Call("return x",_=>true)=="return x + 1","правка фрагмента");
        try{await Call("x + x",_=>true);throw new Exception();}catch(InvalidDataException){check(true,"неоднозначная замена отклонена");}
        opt.Mode=Mode.Ollama;
        check(await Call("return x",_=>throw new Exception())=="return x + 1" && stub.Url.EndsWith("/api/chat"),"предложение через локальную модель");
        lang.SelectedIndex=0;diag.Text="app.py — Visual Studio Code";
        code.Text=examples[1].Item2;
        Find<TextBox>("CodeTask").Text="Обработай случай, когда имя не указано.";
        Click("RunCheck");
        render("code");
        win.PreviewCodeChange(code.Text.Replace("name\n","(name or 'гость')\n").Replace("name\r","(name or 'гость')\r"));
        check(Find<Button>("AcceptFix").IsEnabled,"корректное предложение доступно");
        render("proposal");
        Click("RejectFix");
        check(!Find<Button>("AcceptFix").IsEnabled && code.Text==examples[1].Item2,"отклонение предложения");
        win.PreviewCodeChange("def foo(:");
        check(!Find<Button>("AcceptFix").IsEnabled,"отклонение синтаксической ошибки");
        Click("SaveSource");
    }
}
