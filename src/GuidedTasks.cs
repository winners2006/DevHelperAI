using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DeskGuide;

public partial class MainWindow
{
    enum LocalChoice { Disk, Buffer }
    sealed record LocalSource(LocalChoice Choice) {
        public override string ToString()=>Choice==LocalChoice.Disk?Ui.T("Открыть файл с диска…"):Ui.T("Код в DeskGuide");
    }
    bool remoteTask;
    TaskSource? taskSource;
    TaskResult? taskReport;
    string analyzedGoal="";
    internal Func<RdpChoices> RemoteChoices {get;set;}=RdpSessions.List;
    internal Func<List<LocalEditor>> EditorChoices {get;set;}=LocalEditor.List;

    void InitGuided(){
        HomeGoal.SetBinding(TextBox.TextProperty,new Binding("Text"){
            Source=CodeTask,Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
        Tabs.SelectionChanged+=(_,e)=>{
            if(e.OriginalSource!=Tabs)return;
            bool home=Tabs.SelectedItem==HomeTab;
            SyncSection();
            if(!home)return;
            if(analyzedGoal!=CodeTask.Text.Trim() || OutcomePanel.Visibility!=Visibility.Visible)ShowStep(Welcome);
            Status.Text=Ui.T("Задача хранится на этом ПК. Перед отправкой во внешний сервис появится запрос.");
        };
        Tabs.SelectedItem=HomeTab;
        Loaded+=(_,_)=>{if(Tabs.SelectedItem==HomeTab)HomeGoal.Focus();};
    }
    void ShowStep(FrameworkElement current){
        TaskScroll.ScrollToHome();
        foreach(var panel in new[]{Welcome,LocationPanel,WorkingPanel,OutcomePanel})
            panel.Visibility=panel==current?Visibility.Visible:Visibility.Collapsed;
        if(current==Welcome || current==LocationPanel){
            taskSource=null;
            taskReport=null;
            Conclusion.Text=ReportText.Text=analyzedGoal="";
            SourcePanel.Visibility=Visibility.Collapsed;
            Targets.ItemsSource=null;
            ChooseRdp.Background=ChooseLocal.Background=Brushes.White;
            ChooseRdp.Foreground=ChooseLocal.Foreground=Brushes.DarkSlateGray;
        }
    }
    void EnableHomeInput(bool enabled){
        HomeGoal.IsEnabled=ContinueGoal.IsEnabled=Samples.IsEnabled=ClearGoal.IsEnabled=QuickNav.IsEnabled=enabled;
    }
    void HomeConnections(object s,RoutedEventArgs e)=>Tabs.SelectedIndex=1;
    void BackHome(object s,RoutedEventArgs e){
        if(running!=null)return;
        ShowStep(Welcome);
        Tabs.UpdateLayout();
        HomeGoal.Focus();
        Status.Text=Ui.T("Введите задачу или нажмите «Диктовать».");
    }
    void ClearHome(object s,RoutedEventArgs e){
        if(running!=null)return;
        ForgetGoal(s,e);
        BackHome(s,e);
    }
    void GoalKey(object s,KeyEventArgs e){
        if(e.Key!=Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))return;
        e.Handled=true;
        ContinueTask(s,e);
    }
    void SampleTask(object s,RoutedEventArgs e){
        if(s is Button {Tag:string text}){
            CodeTask.Text=text;
            HomeGoal.Focus();
            HomeGoal.CaretIndex=HomeGoal.Text.Length;
        }
    }
    internal void GuidedDictation(string text){
        if(string.IsNullOrWhiteSpace(text)){Status.Text=Ui.T("Не удалось разобрать фразу.");return;}
        CodeTask.Text=text.Trim();
        ContinueTask(HomeMic,new RoutedEventArgs());
        Speak(Ui.T("Где работаем, через удалённый рабочий стол или на этом компьютере?"));
    }
    void ContinueTask(object s,RoutedEventArgs e){
        if(running!=null)return;
        if(string.IsNullOrWhiteSpace(CodeTask.Text)){
            Status.Text=Ui.T("Сначала опишите задачу.");
            HomeGoal.Focus();
            return;
        }
        ShowStep(LocationPanel);
        Status.Text=Ui.T("Выберите среду. Код будет прочитан только после выбора источника и запуска.");
    }
    void SelectLocation(object s,RoutedEventArgs e){
        remoteTask=s==ChooseRdp;
        var selected=remoteTask?ChooseRdp:ChooseLocal;
        var other=remoteTask?ChooseLocal:ChooseRdp;
        selected.Background=new SolidColorBrush(Color.FromRgb(87,69,217));
        selected.Foreground=Brushes.White;
        other.Background=Brushes.White;
        other.Foreground=Brushes.DarkSlateGray;
        SearchTree.IsChecked=false;
        ReloadSources(s,e);
    }
    void ReloadSources(object s,RoutedEventArgs e){
        SourcePanel.Visibility=Visibility.Visible;
        Targets.ItemsSource=null;
        SearchTree.Visibility=remoteTask?Visibility.Visible:Visibility.Collapsed;
        try{
            if(remoteTask){
                var choices=RemoteChoices();
                Targets.ItemsSource=choices.Windows;
                Targets.SelectedItem=choices.Suggested;
                if(choices.Windows.Count==0){
                    SourceHelp.Text=choices.Blocked?Ui.T("Ввод в RDM недоступен. Вернитесь в редактор и обновите список."):
                        Ui.T("Откройте сеанс в Remote Desktop Manager, mstsc или msrdc и нажмите «Обновить».");
                    StartGuided.IsEnabled=false;
                    return;
                }
            }else{
                var editors=EditorChoices();
                var items=editors.Cast<object>().ToList();
                if(SourceCode.Text.Trim().Length>0)items.Add(new LocalSource(LocalChoice.Buffer));
                items.Add(new LocalSource(LocalChoice.Disk));
                Targets.ItemsSource=items;
                Targets.SelectedIndex=editors.Count>1?-1:0;
            }
            DescribeTarget();
        }catch{
            SourceHelp.Text=Ui.T("Не удалось получить список окон. Повторите выбор среды.");
            StartGuided.IsEnabled=false;
        }
    }
    void TargetChanged(object s,SelectionChangedEventArgs e)=>DescribeTarget();
    void TaskScopeChanged(object s,RoutedEventArgs e)=>DescribeTarget();
    void DescribeTarget(){
        if(StartGuided==null)return;
        var target=Targets.SelectedItem;
        StartGuided.IsEnabled=target!=null;
        bool tree=remoteTask && SearchTree.IsChecked==true;
        StartGuided.Content=target is LocalSource {Choice:LocalChoice.Disk}?Ui.T("Выбрать файл"):tree?Ui.T("Найти и проанализировать"):Ui.T("Прочитать и проанализировать");
        SourceHelp.Text=target switch{
            null=>Ui.T("Выберите нужное окно из списка."),
            LocalSource {Choice:LocalChoice.Disk}=>Ui.T("Выберите исходный файл до 250 000 знаков. Файл откроется для чтения."),
            LocalSource {Choice:LocalChoice.Buffer}=>Ui.T("Использую уже загруженный текст. Код в редакторе останется без изменений."),
            _ when tree=>Ui.T("Открою дерево проекта и прочитаю подходящие файлы через буфер обмена. Для остановки нажмите Ctrl+Shift+F8."),
            _=>Ui.T("Оставьте курсор внутри кода. Я активирую выбранный редактор, выделю текст и прочитаю его через буфер обмена. Содержимое буфера заменится.")
        };
    }
    async void StartGuidedClick(object s,RoutedEventArgs e){
        if(running!=null || Targets.SelectedItem==null)return;
        object target=Targets.SelectedItem;
        string goal=CodeTask.Text.Trim();
        if(goal.Length==0){BackHome(s,e);return;}
        if(target is LocalSource {Choice:LocalChoice.Disk}){
            var pick=new OpenFileDialog{Title=Ui.T("Выберите исходный файл"),CheckFileExists=true,
                Filter=Ui.T("Исходный текст|*.bsl;*.os;*.cs;*.py;*.dart;*.js;*.jsx;*.ts;*.tsx;*.txt|Все файлы|*.*")};
            if(pick.ShowDialog(this)!=true){Status.Text=Ui.T("Выбор файла отменён.");return;}
            target=new FileInfo(pick.FileName);
        }
        await ExecuteGuided(target,goal,SearchTree.IsChecked==true);
    }
    internal static async Task<TaskSource> ReadOpenModule(IRemotePort port,RdpWindow target,CancellationToken token){
        var read=await new RemoteStep(RemoteAction.Read).Execute(port,()=>true,token);
        if(read==null || !port.Active)throw new InvalidOperationException(Ui.T("Сеанс изменился. Повторите чтение."));
        return new(target.ToString(),read.Text,new(target,read.Text,read.Profile));
    }
    async Task<TaskSource> ReadTaskSource(object choice,string goal,bool tree,CancellationTokenSource stop){
        var token=stop.Token;
        if(choice is FileInfo file)return await LocalEditor.FileSource(file.FullName,token);
        if(choice is LocalSource {Choice:LocalChoice.Buffer})return new(choice.ToString()!,SourceCode.Text,LastRemote);
        if(choice is LocalEditor editor)return await editor.Read(handle,token);
        if(choice is not RdpWindow target)throw new InvalidOperationException(Ui.T("Выберите источник кода."));
        using var port=new RdpDesktop(target,Lang.Auto,HwndSource.FromHwnd(handle)!,stop);
        if(!tree)return await ReadOpenModule(port,target,token);
        await port.Focus(token);
        var found=await ProjectSearch.Find(port,goal,token,x=>WorkProgress.Text=x);
        if(!port.Active)throw new InvalidOperationException(Ui.T("Сеанс изменился. Поиск остановлен."));
        if(found.Best is not ProjectMatch best)
            throw new InvalidOperationException(Ui.T("Не удалось однозначно выбрать исходник.\n")+found.Report);
        var profile=best.Node.Module!=null?RunKey.F5:best.Node.Editor==EditorKind.JetBrains?RunKey.ShiftF10:RunKey.CtrlF5;
        return new(target+" · "+best.Node.Path,best.Text,new(target,best.Text,profile,best.Node,found.Report),found.Report);
    }
    void BusyTask(CancellationTokenSource? stop){
        running=stop;
        QuickNav.IsEnabled=Tabs.IsEnabled=Modes.IsEnabled=stop==null;
        Cancel.Visibility=stop==null?Visibility.Collapsed:Visibility.Visible;
    }
    internal async Task ExecuteGuided(object target,string goal,bool tree){
        if(running!=null)return;
        EndWatch();
        Quiet();
        using var stop=new CancellationTokenSource(TimeSpan.FromMinutes(tree?15:2));
        BusyTask(stop);
        ShowStep(WorkingPanel);
        WorkProgress.Text=tree?Ui.T("Ищу подходящие файлы…"):Ui.T("Читаю выбранный текст…");
        Status.Text=Ui.T("Работаю только с выбранным источником.");
        nint window=target switch{RdpWindow r=>r.Handle,LocalEditor l=>l.Handle,_=>0};
        try{
            TaskSource source;
            try{source=await ReadTaskSource(target,goal,tree,stop);}
            finally{if(window!=0 && Capture.GetForegroundWindow()==window)Activate();}
            WorkProgress.Text=Ui.T("Проверяю синтаксис и ищу связанные участки кода…");
            var report=await Task.Run(()=>TaskAnalysis.Analyze(source,goal,stop.Token),stop.Token);
            stop.Token.ThrowIfCancellationRequested();
            if(goal!=CodeTask.Text.Trim())throw new InvalidOperationException(Ui.T("Задача изменилась. Повторите анализ."));
            ShowAnalysis(source,goal,report);
            if(options.Mode==Mode.Ollama || options.Mode==Mode.Server || options.Mode==Mode.Cloud && Token.Password.Length>0)
                await ExplainGuided(stop.Token);
            Speak(Conclusion.Text);
        }
        catch(Exception ex){
            string reason=ex switch{
                OperationCanceledException=>Ui.T("Анализ остановлен или истекло время ожидания."),
                InvalidOperationException=>ex.Message,
                UnauthorizedAccessException=>Ui.T("Нет доступа к выбранному файлу."),
                IOException=>Ui.T("Файл недоступен. Проверьте, что он существует и его можно прочитать."),
                _=>Ui.T("Не удалось прочитать или разобрать текст. Проверьте выбор окна и доступность буфера обмена.")
            };
            analyzedGoal=goal;
            taskSource=null;taskReport=null;
            OutcomeTitle.Text=Ui.T("Задача остановлена");
            Conclusion.Text=Ui.T("Анализ не завершён");
            ReportText.Text=reason+Ui.T("\n\nЗапись и запуск не выполнялись.");
            OpenFinding.Visibility=MoreAnalysis.Visibility=Visibility.Collapsed;
            ShowStep(OutcomePanel);
            Status.Text=Ui.T("Выберите другой источник или повторите попытку.");
        }
        finally{BusyTask(null);}
    }
    internal void ShowAnalysis(TaskSource source,string goal,TaskResult report){
        taskSource=source;taskReport=report;analyzedGoal=goal;
        OutcomeTitle.Text=Ui.T("Результат анализа");
        Conclusion.Text=report.Summary;
        ReportText.Text=report.Details;
        OpenFinding.Visibility=MoreAnalysis.Visibility=Visibility.Visible;
        ShowStep(OutcomePanel);
        Status.Text=Ui.T("Анализ завершён на этом ПК. Исходный код не изменён.");
    }
    async Task ExplainGuided(CancellationToken token){
        if(taskReport==null)return;
        try{
            var model=ReadModel();
            Status.Text=Ui.T("Готовлю пояснение по найденным строкам…");
            string? response=await Providers.ExplainTask(model,analyzedGoal,taskReport,Token.Password,Approve,token);
            token.ThrowIfCancellationRequested();
            if(response==null){Status.Text=Ui.T("Отправка отменена. Сохранён локальный результат.");return;}
            ReportText.Text=Ui.T("Пояснение ИИ\n")+response+Ui.T("\n\nЛокальная проверка\n")+taskReport.Details;
            ReportText.ScrollToHome();
            Status.Text=Ui.T("Анализ завершён. Код не изменён.");
        }catch(OperationCanceledException){Status.Text=Ui.T("Запрос к ИИ остановлен. Локальный результат доступен.");}
        catch(ArgumentException ex){Status.Text=ex.Message;}
        catch{Status.Text=Ui.T("Модель не ответила. Показан локальный анализ. Проверьте подключение.");}
    }
    async void AskTaskModel(object s,RoutedEventArgs e){
        if(running!=null || taskReport==null)return;
        if(options.Mode==Mode.Economy || options.Mode==Mode.Cloud && Token.Password.Length==0){
            Tabs.SelectedIndex=1;
            Status.Text=Ui.T("Настройте модель и вернитесь на вкладку «Задача».");
            return;
        }
        using var stop=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        BusyTask(stop);
        try{await ExplainGuided(stop.Token);}
        finally{BusyTask(null);}
    }
    void OpenTaskCode(object s,RoutedEventArgs e){
        if(taskSource==null || taskReport==null || running!=null)return;
        if(SourceCode.Text.Length>0 && SourceCode.Text!=taskSource.Text &&
            MessageBox.Show(this,Ui.T("Заменить текущую локальную копию в DeskGuide? Несохранённые изменения в ней будут потеряны."),
                Ui.T("Показать исходник"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        Tabs.SelectedItem=CodeTab;
        ResetAnalysis();
        EditorContext.Clear();
        SourceCode.Text=taskSource.Text;
        CodeLang.SelectedIndex=(int)taskReport.Language;
        LastRemote=taskSource.Remote;
        ReviewText.Text=taskReport.Summary;
        Status.Text=Ui.T("Открыта локальная копия. Изменения исходного файла требуют отдельного подтверждения.");
        SourceCode.UpdateLayout();
        int row=Math.Clamp(taskReport.Row-1,0,Math.Max(0,SourceCode.LineCount-1));
        if(SourceCode.LineCount>0){
            SourceCode.Select(SourceCode.GetCharacterIndexFromLineIndex(row),0);
            SourceCode.ScrollToLine(row);
            SourceCode.Focus();
        }
    }
}
