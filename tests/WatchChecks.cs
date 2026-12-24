using System.IO;
using System.Windows;
using System.Windows.Controls;
using DeskGuide;

static class WatchChecks
{
    public static async Task Run(MainWindow win,string root,Action<bool,string> check,Action<string> render)
    {
        var cases=new[]{
            ("Program.cs(9,4): error CS0103: The name 'y' does not exist","CS0103"),
            ("Traceback (most recent call last):\n  File \"app.py\", line 6\nNameError: name 'b' is not defined","NameError"),
            ("lib/main.dart:12:3: Error: Undefined name 'x'.","Undefined name"),
            ("Uncaught TypeError: Cannot read properties of undefined","TypeError"),
            ("app.ts(2,5): error TS2322: Type 'string' is not assignable","TS2322"),
            ("{ОбщийМодуль.Тест.Модуль(4,3)}: Переменная не определена (Товар)","Переменная")};
        var state=new WatchAnalysis();
        foreach(var (line,key) in cases){
            state.Analyze(line,Lang.Auto);
            check(state.History[0].Message.Contains(key)&&state.History[0].Advice.Length>20,"диагностика "+key);
        }
        var latest=state.History[0];
        state.Analyze(cases[^1].Item1,Lang.Auto);
        check(state.History.Count==5 && state.History[0]==latest,"предел истории и повтор");
        foreach(string s in new[]{"Build succeeded. 0 Error(s)","Ошибок: 0","0 errors, 2 warnings","No errors found","print('TypeError: x')","// Error: example"})
            check(new WatchAnalysis().Analyze(s,Lang.Auto).Error==null,"без ложной ошибки "+s);
        var screen=new WatchAnalysis();
        var code=screen.Analyze("app.py - Visual Studio Code\ndef get(x):\n    return x",Lang.Auto);
        check(code.Language==Lang.Python && code.Context.Contains("def get"),"распознавание кода");
        var err=screen.Analyze(cases[1].Item1,Lang.Auto);
        check(err.Context.Contains("def get") && err.Context.Contains("NameError") && err.Language==Lang.Python,"связь запуска и кода");
        check(screen.Analyze("Build succeeded",Lang.Auto).Error==null,"старую ошибку не выдаём за текущую");
        var together=new WatchAnalysis().Analyze("Visual Studio Code\nmain.py\ndef f(x):\n    return y\nNameError: name 'y' is not defined",Lang.Auto);
        check(together.Context.Contains("def f(x)") && together.Error!=null,"одновременный показ ошибки и исходника");
        check(WatchAnalysis.TryRepair("class P { void F() {\n    int x = 1\n} }",Lang.CSharp,"p.cs(2,14): error CS1002: ; expected")?.Contains("1;")==true,"предложение пропущенной точки с запятой");
        check(WatchAnalysis.TryRepair("def plus(x)\n    return x + 1",Lang.Python,"SyntaxError: expected ':'")?.StartsWith("def plus(x):")==true,"предложение двоеточия Python");
        check(WatchAnalysis.TryRepair("def a()\n    pass\ndef b()\n    pass",Lang.Python,"SyntaxError: expected ':'")==null,"неоднозначное исправление отклонено");
        var paused=false;
        int calls=0,received=0;
        var session=new WatchSession(()=>!paused);
        TaskCompletionSource<string> pending=new();
        Task Take()=>session.Sample(_=>{calls++;return pending.Task;},_=>received++);
        var first=Take();
        paused=true;
        session.FocusChanged();
        await Take();
        paused=false;
        pending.SetResult("first");
        await first;
        check(calls==1 && received==0,"смена фокуса и возврат во время чтения");
        pending=new();
        var second=Take();
        session.Stop();
        pending.SetResult("second");
        await second;await Take();
        check(received==0 && calls==2,"остановка отбрасывает поздний результат");
        using(var timed=new WatchSession(()=>true,TimeSpan.FromMilliseconds(30))){
            await Task.Delay(100);
            check(!timed.Ready,"ограничение длительности");
        }
        session.Dispose();
        T Find<T>(string name)=>(T)win.FindName(name);
        var goal=Find<TextBox>("CodeTask");
        goal.Text="Исправить расчёт стоимости";
        Find<ComboBox>("CodeLang").SelectedIndex=(int)Lang.Python;
        var source=Find<TextBox>("SourceCode");
        source.Text="def total(price, count):\r\n    return price * qty";
        win.ObserveText("main.py - Visual Studio Code\ndef total(price, count):\n    return price * qty");
        win.ObserveText("NameError: name 'qty' is not defined");
        check(Find<TextBlock>("WatchAdvice").Text.Length>20 && Find<TextBox>("EditorContext").Text.Contains("qty"),"окно показывает рекомендации");
        await Task.Delay(850);
        render("analysis");
        var memory=new WatchMemory(root);
        check(!File.ReadAllText(Path.Combine(root,"current-task.bin")).Contains("расчёт") && !File.ReadAllText(Path.Combine(root,"current-task.bin")).Contains("qty"),"нет открытого текста в файле задачи");
        check(memory.Load().Task==goal.Text && memory.Load().Language==Lang.Python,"память задачи");
        var restored=new MainWindow(root);
        check(((TextBox)restored.FindName("CodeTask")).Text==goal.Text && restored.EditorLanguage==Lang.Python &&
            ((TextBox)restored.FindName("EditorContext")).Text=="" && ((TextBox)restored.FindName("SourceCode")).Text=="","после перезапуска нет содержимого окна");
        restored.Close();
        source.Text="def plus(x)\r\n    return x + 1";
        win.ObserveText("SyntaxError: expected ':'");
        check(Find<Button>("AcceptFix").IsEnabled && !source.Text.Contains(":"),"локальная правка по ошибке предложена без применения");
        Find<Button>("ForgetTask").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(memory.Load().Task=="" && goal.Text=="" && Find<TextBox>("EditorContext").Text=="" && source.Text.Contains("plus"),"забыть задачу, сохранить локальный код");
    }
}
