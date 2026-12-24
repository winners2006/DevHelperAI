using DeskGuide;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class ConfiguratorChecks
{
    const string ReportPlan="Открыть | Продажи | Отчёты\nОткрыть | Отчёты | Продажи за период\nОткрыть | Продажи за период | Сформировать\nСформировать | Сформировать | Итого 125";
    const string DocPlan="Открыть | Продажи | Создать\nСоздать | Создать | Новая продажа\nЗаписать | Записать | Продажа 001\nПровести | Провести | Проведено";
    static ProjectFrame Client(params string[] lines)=>new(1280,800,lines.Prepend("Магазин - 1С:Предприятие").Select((s,i)=>new ProjectWord(s,205,15+i*80,190,18)).ToArray());
    class Trial:Fake,IEnterprisePort{
        public int Updates,Launches,Clicks,Confirmations;
        public bool Silent,Restructure,Foreign,Stale,WrongAfterReview,Fail,Unrelated;
        public int DeclineAt;
        public string[] Pages={"Продажи","Отчёты","Продажи за период","Сформировать","Итого 125"};
        public Task Pause(CancellationToken t)=>Task.CompletedTask;
        public virtual Task<ProjectFrame> View(CancellationToken t){
            if(Launches==0){
                var frame=Frame(Current);
                if(Restructure && Updates>0)return Task.FromResult(Panel(frame,"Реорганизация информации","Принять"));
                return Task.FromResult(Updates>0 && !Silent?Panel(frame,"Конфигурация базы данных обновлена."):Panel(frame));
            }
            if(Foreign)return Task.FromResult(new ProjectFrame(1280,800,new[]{new ProjectWord("Рабочая - 1С:Предприятие",10,10,500,14)}));
            if(Fail && Clicks==1)return Task.FromResult(Client("Ошибка при вызове метода контекста","{"+(Unrelated?"ОбщийМодуль.Другой.Модуль":Common)+"(2)}: Деление на ноль"));
            var labels=Pages[Math.Min(Clicks,Pages.Length-1)].Split(';').ToList();
            if(Stale)labels.Add("Итого 125");
            return Task.FromResult(Client(labels.ToArray()));
        }
        public Task Update(ProjectNode node,CancellationToken t){Updates++;return Task.CompletedTask;}
        public Task LaunchClient(ProjectNode node,CancellationToken t){Launches++;return Task.CompletedTask;}
        public virtual Task<bool> Review(string question,CancellationToken t){
            Confirmations++;
            if(WrongAfterReview)Foreign=true;
            return Task.FromResult(Confirmations!=DeclineAt);
        }
        public virtual Task Perform(ProjectFrame frame,ProjectWord target,TrialStep step,CancellationToken t){
            Clicks++;return Task.CompletedTask;
        }
    }
    static async Task TestEnterprise(MainWindow win,BatchPatch[] patches,Action<bool,string> check,string? path){
        var package=new TrialPackage();
        BatchResult Checked(params BatchPatch[] rows){
            var b=new BatchResult(rows.Select(p=>p.Node.Path).ToList(),null,Array.Empty<string>(),"");
            b.Checks.AddRange(rows.Select(p=>new ModuleCheck(p,true,Array.Empty<ModuleIssue>())));
            return b;
        }
        var incomplete=Checked(patches);
        incomplete.Checks.RemoveAt(1);
        package.Record(patches,incomplete);
        check(!package.Ready,"Предприятие · неполная проверка блокирует обновление");
        var failed=Checked(patches);
        failed.Checks[1]=new(patches[1],false,Array.Empty<ModuleIssue>(),"нет результата");
        package.Record(patches,failed);
        check(!package.Ready,"Предприятие · отсутствие явного успеха блокирует обновление");
        package.Record(patches,Checked(patches));
        check(package.Ready,"Предприятие · полный проверенный пакет");
        Trial Remote(){
            var f=new Trial();
            foreach(var patch in patches)f.Code[patch.Node.Path]=patch.After;
            return f;
        }
        EnterpriseRun Session(string steps=ReportPlan){
            var ticket=new TrialPackage();
            ticket.Record(patches,Checked(patches));
            return new(ticket,"Магазин","Магазин",TrialPlan.Parse(steps),new DocumentOptions(0,1,null));
        }
        var changedSet=new TrialPackage();
        changedSet.Record(patches,failed);
        var revision=new[]{new BatchPatch(patches[1].Node,patches[1].After,patches[1].After.Replace("Цена = 2","Цена = 3"))};
        changedSet.Record(revision,Checked(revision));
        check(!changedSet.Ready,"Предприятие · проверки одного исправления недостаточно");
        var corrected=Remote();
        var temp=Directory.CreateTempSubdirectory("DeskGuide-Trial-");
        try{
            var batch=Batch.ForModules(revision,new ModuleHistory(temp.FullName),new RdpWindow(0,0,0,"Тест"),"Исправление",changedSet.Updated(revision));
            var result=await batch.Apply(corrected,()=>true,default);
            changedSet.Record(revision,result!);
            check(changedSet.Ready && corrected.Checks==2 && corrected.Writes==1,"Предприятие · одна правка, повторный контроль обоих модулей");
        }finally{temp.Delete(true);}
        await TestDocuments(patches,check);
        await TestRetries(patches,check);
        await TestStock(patches,check);
        var no=Remote();
        var once=Session();
        await once.Execute(no,()=>false,default);
        check(no.Updates==0 && no.Opened.Count==0,"Предприятие · отказ до обращения к окну");
        try{await once.Execute(no,()=>true,default);throw new Exception("повтор");}
        catch(InvalidOperationException){check(no.Updates==0,"Предприятие · разовое согласие");}
        var changed=Remote();changed.Code[Common]+="\n// другая версия";
        await Session().Execute(changed,()=>true,default);
        check(changed.Updates==0,"Предприятие · сверка всех модулей непосредственно перед F7");
        var silent=Remote();silent.Silent=true;silent.DeclineAt=1;
        await Session().Execute(silent,()=>true,default);
        check(silent.Updates==1 && silent.Launches==0,"Предприятие · тишина не разрешает запуск");
        var reviewed=Remote();reviewed.Silent=true;
        check((await Session().Execute(reviewed,()=>true,default)).Passed && reviewed.Confirmations==1 && reviewed.Launches==1,"Предприятие · ручное подтверждение после тихого обновления");
        var blocked=Remote();blocked.Pages[1]="Вход в программу;Отчёты";
        check(!(await Session().Execute(blocked,()=>true,default)).Passed && blocked.Clicks==1,"Предприятие · остановка при запросе входа");
        var duplicate=Remote();duplicate.Pages[0]="Продажи;Продажи";
        check(!(await Session().Execute(duplicate,()=>true,default)).Passed && duplicate.Clicks==0,"Предприятие · неоднозначная подпись");
        var stopped=Remote();
        using var cancel=new CancellationTokenSource();
        await Session().Execute(stopped,()=>true,cancel.Token,s=>{if(s.StartsWith("Шаг"))cancel.Cancel();});
        check(stopped.Clicks==0,"Предприятие · отмена до первого шага");
        var danger=Remote();danger.Restructure=true;
        await Session().Execute(danger,()=>true,default);
        check(danger.Launches==0 && danger.Confirmations==0,"Предприятие · не принимает реструктуризацию");
        var good=Remote();
        var outcome=await Session().Execute(good,()=>true,default);
        check(outcome.Passed && good.Clicks==4 && good.Launches==1 && good.Updates==1,"Предприятие · отчёт, ожидание и один запуск · "+outcome.Report);
        var stale=Remote();stale.Stale=true;
        check(!(await Session().Execute(stale,()=>true,default)).Passed,"Предприятие · старое значение не подтверждает результат");
        var wrong=Remote();wrong.Foreign=true;
        await Session().Execute(wrong,()=>true,default);
        check(wrong.Clicks==0,"Предприятие · чужой клиент не получает ввода");
        Trial Documents(){
            var f=Remote();f.Pages=new[]{"Продажи","Создать","Новая продажа;Записать","Продажа 001;Провести","Проведено"};return f;
        }
        var document=Documents();
        check((await Session(DocPlan).Execute(document,()=>true,default)).Passed && document.Confirmations==3,"Предприятие · создание, запись и проведение подтверждены отдельно");
        var refused=Documents();refused.DeclineAt=3;
        check(!(await Session(DocPlan).Execute(refused,()=>true,default)).Passed && refused.Clicks==3,"Предприятие · отказ от проведения");
        var switched=Documents();switched.WrongAfterReview=true;
        await Session(DocPlan).Execute(switched,()=>true,default);
        check(switched.Clicks==1,"Предприятие · подмена окна после согласия");
        var uncertain=Documents();uncertain.Pages[2]="Новая продажа;Новая продажа;Записать";
        check(!(await Session(DocPlan).Execute(uncertain,()=>true,default)).Passed && uncertain.Clicks==2,"Предприятие · неоднозначный результат не разрешает запись");
        var issue=Remote();issue.Fail=true;
        var problem=await Session().Execute(issue,()=>true,default);
        check(!problem.Passed && problem.Fix?.Repair?.Row==2 && problem.Fix.Patch.Node.Path==Common && issue.Writes==0,"Предприятие · привязка ошибки к версии без записи");
        issue=Remote();issue.Fail=issue.Unrelated=true;
        check((await Session().Execute(issue,()=>true,default)).Fix==null,"Предприятие · чужой адрес не меняется");
        foreach(var bad in new[]{"Открыть | Провести | Есть","Клавиши | F7 | Есть","Провести | Провести | Готово","Открыть | Удалить | Есть","Открыть | Перепровести | Есть","Открыть | Отчёты_Записать | Есть"}){
            try{TrialPlan.Parse(bad);throw new Exception("небезопасный план");}catch(ArgumentException){check(true,"Предприятие · отклонено "+bad);}
        }
        var stub=new Stub{Reply="""{"steps":[{"action":"Открыть","target":"Продажи","expect":"Отчёты"}]}"""};
        using var http=new HttpClient(stub);
        var options=new Options{Mode=Mode.Server,ServerUrl="https://test.invalid",ServerModel="test"};
        var goal="Проверить отчёт по продажам";
        check(await Providers.Trial(options,goal,patches,"",_=>false,default,http)==null && stub.Count==0,"Предприятие · запрос плана можно отклонить");
        var plan=await Providers.Trial(options,goal,patches,"",_=>true,default,http);
        check(plan?.Single().Target=="Продажи" && !stub.Payload.Contains("Цена = 2"),"Предприятие · для плана исходники не отправляются");
        check(TrialPlan.Parse(TrialPlan.Draft("Проверить отчёт «Проведённые продажи», ожидаю Итого 125",patches))[^1].Expect=="Итого 125","Предприятие · локальный план учитывает задачу и результат");
        var view=new EnterpriseDialog(win,new RdpWindow(0,0,0,"Тестовый RDP"),package,goal){
            ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8300,Top=-8300};
        view.Show();view.Steps.Text=ReportPlan;view.UpdateLayout();
        check(!view.StartTest.IsEnabled,"Предприятие · требуется подтверждение тестовой копии");
        if(path!=null){
            var bmp=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(view);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var file=File.Create(Path.Combine(path,"enterprise.png"));encoder.Save(file);
        }
        view.BaseInput.Text="Другая база";view.TestCopy.IsChecked=true;
        check(!view.StartTest.IsEnabled,"Предприятие · другое имя базы блокирует обновление");
        view.BaseInput.Text="Магазин";view.TestCopy.IsChecked=true;
        check(view.StartTest.IsEnabled,"Предприятие · известная база и просмотренный план");
        view.Steps.AppendText("\nОткрыть | Продажи | Журнал");
        check(!view.StartTest.IsEnabled && view.TestCopy.IsChecked==false,"Предприятие · правка плана сбрасывает согласие");
        view.Close();
        view=new EnterpriseDialog(win,new RdpWindow(0,0,0,"Тестовый RDP"),package,"Создать, записать и провести документ «Продажа»"){
            ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8300,Top=-8300};
        view.Show();view.BaseInput.Text="Магазин";
        view.Steps.Text=DocPlan;view.TestCopy.IsChecked=true;view.UpdateLayout();
        check(view.DocumentSettings.IsVisible && view.StartTest.IsEnabled && view.RowCount.Text=="1" && view.ItemQuantity.Text=="1" &&
            view.CheckPrice.Text=="","Заполнение · параметры документа и исходная цена из базы");
        check(view.StockControl.IsChecked==true && view.StockControl.IsEnabled,"Остатки · проверка для проведения включена");
        view.StockControl.IsChecked=false;
        check(!view.StartTest.IsEnabled && view.TestCopy.IsChecked==false,"Остатки · смена режима снимает подтверждение");
        view.StockControl.IsChecked=true;view.TestCopy.IsChecked=true;
        view.ItemQuantity.Text="2";
        check(!view.StartTest.IsEnabled && view.TestCopy.IsChecked==false,"Заполнение · изменение количества сбрасывает согласие");
        view.RowCount.Text="-1";view.TestCopy.IsChecked=true;
        check(!view.StartTest.IsEnabled,"Заполнение · недопустимое число строк");
        view.BaseInput.Clear();view.RowCount.Text="1";view.ItemQuantity.Text="1";view.UpdateLayout();
        if(path!=null){
            var bmp=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(view);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var file=File.Create(Path.Combine(path,"document.png"));encoder.Save(file);
        }
        view.Close();
        var panel=new Canvas{Background=Brushes.White};
        void Label(string s,int x,int y){
            var label=new TextBlock{Text=s,FontSize=23,FontFamily=new FontFamily("Segoe UI"),Foreground=Brushes.Black};
            Canvas.SetLeft(label,x);Canvas.SetTop(label,y);panel.Children.Add(label);
        }
        Label("Конфигуратор - Магазин - [Документ Продажа: Модуль менеджера]",40,10);
        Label("Файл  Правка  Конфигурация  Текст  Сервис  Окна",50,63);
        using var token=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var scene=new Window{Content=panel,Width=1100,Height=620,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,Left=-8300,Top=-8300,WindowStartupLocation=WindowStartupLocation.Manual};
        scene.Show();
        try{
            async Task<ProjectFrame> Page(){
                await Task.Delay(400);
                var frame=await Capture.Project(new WindowInteropHelper(scene).Handle,()=>true,token.Token,true);
                Console.WriteLine(string.Join(" | ",frame.Words.Select(w=>w.Text)));
                return frame;
            }
            var before=await Page();
            var service=before.Words.Single(w=>w.Text=="Сервис");
            Label("1С:Предприятие",service.Left+20,143);
            var menu=await Page();
            var cmd=RdpDesktop.LaunchCommand(before,menu,service);
            check(cmd.Top>service.Top,"Предприятие · OCR запуска из меню «Сервис»");
            var ambiguous=menu with{Words=menu.Words.Append(cmd with{Top=cmd.Top+50}).ToList()};
            try{RdpDesktop.LaunchCommand(before,ambiguous,service);throw new Exception("команда");}
            catch(InvalidOperationException){check(true,"Предприятие · два пункта запуска блокируют ввод");}
            panel.Children.Clear();
            Label("Магазин - 1С:Предприятие",40,10);
            Label("Продажи",50,138);
            check(Session().Client(await Page()),"Предприятие · OCR заголовка клиента");
        }finally{scene.Close();}
    }
}
