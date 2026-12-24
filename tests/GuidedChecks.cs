using DeskGuide;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;

static class GuidedChecks
{
    const string Goal="Проанализируй модуль и найди, где отправляются письма о расхождениях.";
    const string Module="""
Процедура СоздатьАкт()
    ЗаписатьИсходящееПоРасхождениям();
КонецПроцедуры

Процедура ЗаписатьИсходящееПоРасхождениям()
    // ОтправитьПисьмоПоРасхождениям();
    ПолучитьЭП();
КонецПроцедуры

Процедура ПолучитьЭП()
    Почта.НаписатьПисьмо();
КонецПроцедуры
""";
    sealed class Reader:IRemotePort{
        public bool Active{get;set;}=true;
        public bool Switch;
        public int Reads;
        public Task Focus(CancellationToken token)=>Task.CompletedTask;
        public Task<string> Look(CancellationToken token)=>Task.FromResult("Конфигуратор");
        public Task<string> Read(CancellationToken token){Reads++;if(Switch)Active=false;return Task.FromResult(Module);}
        public void Collapse(){}
        public Task Save(CancellationToken token)=>throw new Exception();
        public Task Paste(string value,CancellationToken token)=>throw new Exception();
        public void Launch(RunKey key)=>throw new Exception();
    }
    public static async Task Run(MainWindow win,string root,Action<bool,string> check,Action<string> render){
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        int discovered=0;
        var target=new RdpWindow(18,11,2,"RDM · Тестовый сервер");
        win.RemoteChoices=()=>{discovered++;return new([target],18);};
        win.EditorChoices=()=>new();
        check(win.Tabs.SelectedItem==win.HomeTab && win.HomeGoal.IsVisible && !win.Modes.IsVisible,"Задача · старт без панелей редактора");
        render("home");
        Click(win.ContinueGoal);
        check(win.Welcome.IsVisible && discovered==0,"Задача · пустой ввод не открывает окно");
        win.HomeGoal.Text=Goal;
        Click(win.ContinueGoal);
        check(win.CodeTask.Text==Goal && win.LocationPanel.IsVisible && discovered==0,"Задача · общий текст и выбор среды без чтения");
        render("environment");
        Click(win.ChooseRdp);
        check(win.Targets.SelectedItem as RdpWindow==target && discovered==1 && win.StartGuided.IsEnabled,"Задача · выбор RDM до чтения");
        render("rdp-task");
        var fake=new Reader();
        var remote=await MainWindow.ReadOpenModule(fake,target,default);
        var analysis=TaskAnalysis.Analyze(remote,Goal,default);
        check(fake.Reads==1 && remote.Remote?.Target==target && analysis.Row==5 &&
            analysis.Details.Contains("СоздатьАкт") && analysis.Details.Contains("НаписатьПисьмо") &&
            !analysis.Details.Contains("ОтправитьПисьмоПоРасхождениям"),"Задача · цепочка вызовов без комментариев, только чтение");
        try{await MainWindow.ReadOpenModule(new Reader{Switch=true},target,default);throw new Exception("потеря фокуса");}
        catch(InvalidOperationException){check(true,"Задача · остановка при смене сеанса");}
        var cancelled=new CancellationToken(true);
        try{await MainWindow.ReadOpenModule(fake,target,cancelled);throw new Exception();}
        catch(OperationCanceledException){check(fake.Reads==1,"Задача · отмена до чтения");}
        win.GuidedDictation(Goal);
        check(win.CodeTask.Text==Goal && win.LocationPanel.IsVisible && !win.SourcePanel.IsVisible,"Задача · диктовка приводит к тому же выбору");
        Click(win.ChooseLocal);
        check(!win.SearchTree.IsVisible && win.StartGuided.IsEnabled,"Задача · файл без открытого редактора");
        var file=new FileInfo(Path.Combine(root,"Рассылка.bsl"));
        await File.WriteAllTextAsync(file.FullName,Module);
        await win.ExecuteGuided(file,Goal,false);
        check(win.OutcomePanel.IsVisible && win.Conclusion.Text==analysis.Summary && win.ReportText.Text.Contains("Как проверено") &&
            await File.ReadAllTextAsync(file.FullName)==Module && win.SourceCode.Text=="","Задача · локальный отчёт без замены текста");
        render("analysis-task");
        Click(win.OpenFinding);
        check(win.Tabs.SelectedItem==win.CodeTab && win.SourceCode.Text.Replace("\r","")==Module.Replace("\r","") &&
            win.EditorLanguage==Lang.Bsl && win.LastRemote==null,"Задача · открытие найденного кода");
        win.Tabs.SelectedItem=win.HomeTab;
        Click(win.ClearGoal);
        win.SourceCode.Clear();
        check(win.HomeGoal.Text=="" && win.Welcome.IsVisible,"Задача · повторный старт");
        var miss=TaskAnalysis.Analyze(remote,"Найди товары",default);
        check(miss.Summary.Contains("нет"),"Задача · отсутствие совпадений");
        var py=TaskAnalysis.Analyze(new("example.py","def calculate_discount(amount):\n    return amount * 0.1"),"найди скидку",default);
        check(py.Language==Lang.Python && py.Row==1,"Задача · локальный Python");
        var stub=new Stub{Reply="Ответ по коду"};
        using var http=new HttpClient(stub);
        var config=new Options{Mode=Mode.Cloud};
        var denied=await Providers.ExplainTask(config,Goal,analysis,"fake-demo",_=>false,default,http);
        check(denied==null && stub.Count==0,"Задача · отмена внешней отправки");
        string preview="";
        var answer=await Providers.ExplainTask(config,Goal,analysis,"fake-demo",r=>{preview=r.Json;return true;},default,http);
        check(answer=="Ответ по коду" && preview==stub.Payload && preview.Contains("ЗаписатьИсходящее") && !preview.Contains("fake-demo"),"Задача · видимый запрос и ответ");
        win.RemoteChoices=RdpSessions.List;
        win.EditorChoices=LocalEditor.List;
    }
}
