using System.Windows;
using System.Windows.Interop;

namespace DeskGuide;

public partial class EnterpriseDialog:Window
{
    readonly RdpWindow target;
    readonly MainWindow main;
    readonly TrialPackage package;
    readonly string goal;
    CancellationTokenSource? operation;
    internal TrialOutcome? Outcome{get;private set;}
    internal EnterpriseDialog(Window owner,RdpWindow target,TrialPackage package,string goal){
        Owner=owner;
        main=owner as MainWindow??(MainWindow)owner.Owner.Owner;
        this.target=target;
        this.package=package;
        this.goal=goal;
        InitializeComponent();
        Resources.MergedDictionaries.Add(main.Resources);
        LocationLabel.ToolTip=LocationLabel.Text=(Ui.IsEnglish ? $"Database · {package.BaseName}    /    RDP · {target.Caption}" : $"База · {package.BaseName}    /    RDP · {target.Caption}");
        Context.Text=goal+"\n"+package.Workspace+"\n"+string.Join("\n",package.Items.Select(p=>p.Node.Path));
        ClientName.Text=package.BaseName;
        Steps.Text=TrialPlan.Draft(goal,package.Items);
        var defaults=DocumentOptions.FromGoal(goal);
        RowCount.Text=defaults.Rows.ToString();
        ItemQuantity.Text=DocumentOptions.Format(defaults.Quantity);
        CheckPrice.Text=defaults.Price is decimal p?DocumentOptions.Format(p):"";
        foreach(var box in new[]{RowCount,ItemQuantity,CheckPrice})box.TextChanged+=(_,_)=>ResetConsent();
        StockControl.Checked+=(_,_)=>ResetConsent();
        StockControl.Unchecked+=(_,_)=>ResetConsent();
        Steps.TextChanged+=(_,_)=>ResetConsent();
        ClientName.TextChanged+=(_,_)=>ResetConsent();
        BaseInput.TextChanged+=(_,_)=>ResetConsent();
        TestCopy.Checked+=(_,_)=>ValidatePlan();
        TestCopy.Unchecked+=(_,_)=>ValidatePlan();
        Closing+=(_,ev)=>{if(operation!=null){ev.Cancel=true;operation.Cancel();}};
        Generate.Visibility=main.CanAutoCorrect?Visibility.Visible:Visibility.Collapsed;
        ValidatePlan();
    }
    void ResetConsent(){
        TestCopy.IsChecked=false;
        ValidatePlan();
    }
    EnterpriseRun Plan(){
        var steps=TrialPlan.Parse(Steps.Text);
        var settings=steps.Any(s=>s.Action=="Создать")?DocumentOptions.Parse(RowCount.Text,ItemQuantity.Text,CheckPrice.Text):null;
        if(settings!=null)settings=settings with{CheckStock=StockControl.IsChecked==true && settings.Rows>0};
        return new(package,BaseInput.Text,ClientName.Text,steps,settings);
    }
    void ValidatePlan(){
        StartTest.IsEnabled=false;
        if(operation!=null || !package.Ready)return;
        try{
            bool docs=TrialPlan.Parse(Steps.Text).Any(s=>s.Action=="Создать");
            DocumentSettings.Visibility=docs?Visibility.Visible:Visibility.Collapsed;
            Context.MaxHeight=docs?49:82;
            StockControl.IsEnabled=RowCount.Text.Trim()!="0" && TrialPlan.Parse(Steps.Text).Any(s=>s.Action=="Провести");
            if(docs)DocumentOptions.Parse(RowCount.Text,ItemQuantity.Text,CheckPrice.Text);
            if(!BaseInput.Text.Trim().Equals(package.BaseName,StringComparison.Ordinal)){
                Status.Text=Ui.T("Введите точное имя базы «")+package.BaseName+"».";
                return;
            }
            Plan();
            StartTest.IsEnabled=TestCopy.IsChecked==true;
            Status.Text=StartTest.IsEnabled?Ui.T("Перед F7 повторно сверю модули. Остановка — Ctrl+Shift+F8."):Ui.T("Подтвердите тестовую копию и план.");
        }catch(ArgumentException ex){Status.Text=ex.Message;}
    }
    void Busy(CancellationTokenSource? source){
        operation=source;
        Settings.IsEnabled=source==null;
        Dismiss.Content=source==null?Ui.T("Закрыть"):Ui.T("Остановить");
        ValidatePlan();
    }
    void Exit(object sender,RoutedEventArgs e)=>Close();
    async void Suggest(object sender,RoutedEventArgs e){
        if(operation!=null)return;
        using var cts=new CancellationTokenSource();
        Busy(cts);
        string? error=null;
        try{
            Status.Text=Ui.T("Составляю план по задаче и адресам модулей…");
            var plan=await Providers.Trial(main.ReadModel(),goal,package.Items,main.Token.Password,
                req=>main.ConfirmRequest(req,this),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(plan!=null)Steps.Text=string.Join("\n",plan.Select(s=>s.ToString()));
            else error=Ui.T("Отправка отменена. План сохранён.");
        }
        catch(OperationCanceledException){error=Ui.T("Подготовка остановлена.");}
        catch(Exception){error=Ui.T("Модель не вернула допустимый план. Проверьте текущий сценарий.");}
        finally{Busy(null);}
        if(error!=null)Status.Text=error;
    }
    async void Start(object sender,RoutedEventArgs e){
        ValidatePlan();
        if(!StartTest.IsEnabled || operation!=null)return;
        var plan=Plan();
        using var cts=new CancellationTokenSource();
        Busy(cts);
        try{
            using var port=new RdpDesktop(target,Lang.Bsl,HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!,cts);
            bool Consent()=>MessageBox.Show(this,(Ui.IsEnglish ? $"Update test copy “{package.BaseName}” with F7?\n{target.Caption}\n\n" : $"Обновить тестовую копию «{package.BaseName}» через F7?\n{target.Caption}\n\n")+
                (Ui.IsEnglish ? $"After the update, start client “{ClientName.Text.Trim()}” and execute the reviewed plan of {TrialPlan.Parse(Steps.Text).Length} steps.\n\n" : $"После обновления запущу клиент «{ClientName.Text.Trim()}» и выполню просмотренный план из {TrialPlan.Parse(Steps.Text).Length} шагов.\n\n")+
                Ui.T("Могут примениться чужие изменения. Восстановление кода не отменит обновление базы. Остановка — Ctrl+Shift+F8."),
                Ui.T("DeskGuide · Обновление базы"),MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
            Outcome=await plan.Execute(port,Consent,cts.Token,s=>Status.Text=s);
        }
        catch(Exception){Status.Text=Ui.T("Не удалось открыть сеанс проверки.");}
        finally{
            if(Capture.GetForegroundWindow()==target.Handle)Activate();
            Busy(null);
        }
        if(Outcome==null)return;
        if(package.Ready){ResetConsent();Status.Text=Outcome.Report;return;}
        Settings.Visibility=StartTest.Visibility=Visibility.Collapsed;
        Heading.Text=Outcome.Passed?Ui.T("Сценарий выполнен"):Ui.T("Проверка остановлена");
        Log.Text=Outcome.Report;
        Log.Visibility=Visibility.Visible;
        Status.Text=Outcome.Fix?.Repair!=null?Ui.T("После закрытия можно подготовить исправление. Для переноса потребуется новое согласие."):
            Ui.T("Результат останется в обзоре модулей. Откат кода не меняет состояние базы.");
    }
}
