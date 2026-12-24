using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace DeskGuide;

public partial class BatchDialog : Window
{
    sealed class Entry(ProjectMatch file){
        public ProjectMatch File=file;
        public string Text=file.Text;
        public CheckBox Box=new(){IsChecked=file.Score>0 || file.Row>0,VerticalAlignment=VerticalAlignment.Center};
        public TextBlock Label=new(){Margin=new Thickness(6,5,0,5),TextTrimming=TextTrimming.CharacterEllipsis};
        public bool Edited=>!RemoteStep.Same(Text,File.Text);
        public bool Selected=>Box.IsChecked==true;
    }
    readonly TrialPackage trial=new();
    readonly bool modules;
    readonly MainWindow main;
    readonly RdpWindow target;
    readonly string goal;
    readonly List<Entry> entries=new();
    Entry? current;
    CancellationTokenSource? operation;
    bool filling,finished,fixing;
    internal string? Outcome{get;private set;}
    internal BatchDialog(RdpDialog owner,RdpWindow window,ProjectResult result,string task){
        Owner=owner;
        main=(MainWindow)owner.Owner;
        target=window;
        goal=task;
        InitializeComponent();
        Resources.MergedDictionaries.Add(main.Resources);
        Summary.ToolTip=Summary.Text=goal;
        Report.Text=result.Report;
        modules=result.Files.Any(f=>f.Node.Module!=null);
        if(modules){
            UndoModules.Visibility=Visibility.Visible;
            PackageHint.Text=Ui.T("Перед переносом DeskGuide сохранит зашифрованную версию на этом ПК. После вставок проверит модули в 1С без сохранения и запуска.");
            Title=Ui.T("DeskGuide · Модули 1С");
            BatchHeading.Text=Ui.T("Модули 1С");
            PickerHint.Text=Ui.T("Отметьте модули для ИИ и переноса. В обзоре указаны связи и строки вызовов.");
            Single.Visibility=Visibility.Collapsed;
        }
        Single.IsEnabled=hasBest=result.Best!=null;
        LoadRows(result.Files);
        Info.Text=Ui.T("Можно изменить текст вручную на вкладке «Правка» или подготовить предложения с моделью.");
        Closing+=(_,ev)=>{
            if(operation!=null){ev.Cancel=true;operation.Cancel();}
            else if(!finished && entries.Any(r=>r.Edited) && !Confirm(Ui.T("Закрыть без переноса черновиков?")))ev.Cancel=true;
        };
    }
    void LoadRows(IReadOnlyList<ProjectMatch> files){
        filling=true;
        current=null;
        Files.Items.Clear();
        entries.Clear();
        bool matched=modules && files.Any(m=>m.Score>=65);
        foreach(var file in files){
            var row=new Entry(file);
            entries.Add(row);
            var line=new DockPanel{ToolTip=file.Node.Path+" · "+(file.Score>0?file.Why:Ui.T("слабое совпадение"))};
            if(modules){
                if(matched)row.Box.IsChecked=file.Score>=65;
                row.Label.TextWrapping=TextWrapping.Wrap;
                row.Label.TextTrimming=TextTrimming.None;
            }
            line.Children.Add(row.Box);
            line.Children.Add(row.Label);
            row.Box.Click+=(_,_)=>{Files.SelectedIndex=entries.IndexOf(row);Refresh();};
            Files.Items.Add(line);
        }
        filling=false;
        Files.SelectedIndex=0;
        Pages.SelectedItem=Overview;
    }
    void OpenHistory(object s,RoutedEventArgs e){
        var history=new ModuleHistoryDialog(this,target,main.Versions);
        history.ShowDialog();
        if(history.Outcome==null)return;
        trial.Invalidate();
        Outcome=history.Outcome+"\n\n"+Outcome;
        Report.Text=history.Outcome+"\n\n"+Report.Text;
        finished=true;
        Busy(null);
        Pages.SelectedItem=Overview;
        Info.Text=Ui.T("История изменена. Перед новыми правками повторите поиск.");
    }
    bool Confirm(string question)=>MessageBox.Show(this,question,"DeskGuide",MessageBoxButton.YesNo,
        MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Exit(object s,RoutedEventArgs e)=>Close();
    void OpenSingle(object s,RoutedEventArgs e)=>DialogResult=true;
    void Choose(object s,RoutedEventArgs e){
        foreach(var row in entries)row.Box.IsChecked=s==All;
        Refresh();
    }
    void ShowFile(object s,SelectionChangedEventArgs e)=>DisplaySelection();
    void DisplaySelection(){
        if(filling || Files.SelectedIndex<0)return;
        current=entries[Files.SelectedIndex];
        filling=true;
        PathLabel.ToolTip=PathLabel.Text=current.File.Node.Path;
        Original.Text=current.File.Text;
        Proposed.Text=current.Text;
        Proposed.IsUndoEnabled=false;Proposed.IsUndoEnabled=true;
        filling=false;
        Pages.SelectedIndex=0;
        if(modules && current.File.Row>0){
            var line=current.File.Row-1;
            Original.ScrollToLine(line);
            if(line<Proposed.LineCount)Proposed.ScrollToLine(line);
        }
        Refresh();
    }
    void Changed(object s,TextChangedEventArgs e){
        if(filling || current==null)return;
        current.Text=Proposed.Text;
        if(current.Edited)current.Box.IsChecked=true;
        Refresh();
    }
    BatchPatch[] Patches()=>entries.Where(r=>r.Selected && r.Edited)
        .Select(r=>new BatchPatch(r.File.Node,r.File.Text,r.Text)).ToArray();
    void Refresh(){
        TestClient.Visibility=modules && finished && trial.Ready?Visibility.Visible:Visibility.Collapsed;
        TestClient.IsEnabled=operation==null;
        var list=Patches();
        int count=entries.Count(r=>r.Selected);
        Count.Text=(Ui.IsEnglish ? $"Selected {count} of {entries.Count}" : $"Выбрано {count} из {entries.Count}");
        foreach(var row in entries)row.Label.Text=(row.Edited?"●  ":"")+(row.File.Node.Module?.Label??row.File.Node.Path);
        Changes.Text=list.Length==0?Ui.T("В выбранных файлах нет изменений."):string.Join("\n\n",list.Select(p=>
            p.Node.Path+"\n"+BslCheck.Changes(p.Before,p.After)));
        Transfer.Content=(Ui.IsEnglish ? $"Transfer to RDP · {list.Length}…" : $"Перенести в RDP · {list.Length}…");
        Transfer.IsEnabled=!finished && operation==null && list.Length>0;
        Generate.IsEnabled=!finished && operation==null && count>0;
    }
    void Busy(CancellationTokenSource? value){
        operation=value;
        CloseBatch.Content=value==null?Ui.T("Закрыть"):Ui.T("Остановить");
        Review.IsEnabled=UndoModules.IsEnabled=value==null;
        Single.IsEnabled=value==null && !finished && hasBest;
        Proposed.IsReadOnly=finished;
        Refresh();
    }
    readonly bool hasBest;
    async void Suggest(object s,RoutedEventArgs e)=>await Prepare();
    async Task Prepare(){
        var selected=entries.Where(r=>r.Selected).ToArray();
        if(selected.Any(r=>r.Edited)){Info.Text=Ui.T("Снимите отметки с уже изменённых файлов, чтобы сохранить их черновики.");return;}
        using var cancel=new CancellationTokenSource();
        Busy(cancel);
        try{
            Info.Text=Ui.T("Готовлю предложения. Длинные файлы передаются фрагментами по месту совпадения.");
            var request=fixing?Ui.T("Исправь только указанные ошибки проверки модулей или выполнения в 1С:Предприятии в переданных версиях модулей, сохрани назначение кода. Исходная задача\n")+goal:goal;
            var proposed=await Providers.Propose(main.ReadModel(),request,selected.Select(r=>r.File).ToArray(),main.Token.Password,
                req=>main.ConfirmRequest(req,this),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            if(proposed==null){Info.Text=Ui.T("Отправка отменена.");return;}
            foreach(var p in proposed)selected.Single(r=>r.File.Node==p.Node).Text=p.After;
            DisplaySelection();
            Pages.SelectedItem=Package;
            Info.Text=proposed.Count==0?Ui.T("Модель не предложила изменений."):Ui.T("Сверьте изменения в пакете. Снимите отметки с лишних файлов.");
        }
        catch(OperationCanceledException){Info.Text=Ui.T("Подготовка отменена.");}
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.IO.InvalidDataException){Info.Text=ex.Message;}
        catch(Exception){Info.Text=Ui.T("Модель недоступна или не вернула проверяемые изменения.");}
        finally{Busy(null);}
    }
    async void Apply(object s,RoutedEventArgs e){
        var list=Patches();
        if(list.Length==0 || finished || operation!=null)return;
        if(Pages.SelectedItem!=Package){
            Pages.SelectedItem=Package;
            Changes.ScrollToHome();
            Info.Text=Ui.T("Проверьте разницу и снова нажмите «Перенести в RDP».");
            return;
        }
        Changes.ScrollToHome();
        bool prepare=false;
        using var cancel=new CancellationTokenSource();
        Busy(cancel);
        try{
            using var port=new RdpDesktop(target,Lang.Auto,HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!,cancel);
            var batch=modules?Batch.ForModules(list,main.Versions,target,fixing?Ui.T("Исправление"):Ui.T("Правка"),trial.Updated(list)):new Batch(list);
            var verb=fixing?Ui.T("Перенести исправления и повторно проверить модули"):modules?Ui.T("Перенести пакет и проверить модули"):Ui.T("Перенести проверенный пакет");
            var result=await batch.Apply(port,()=>Confirm((Ui.IsEnglish
                ? $"{verb} to {target.Caption}?\n{(modules?"Modules":"Files")} · {list.Length}\n"
                : $"{verb} в {target.Caption}?\n{(modules?"Модулей":"Файлов")} · {list.Length}\n")+
                string.Join("\n",list.Take(10).Select(p=>p.Node.Path))+(list.Length>10?"\n…":"")+
                (modules?Ui.T("\nИсходники и изменения будут сохранены в зашифрованной истории на этом ПК."):"")+
                Ui.T("\n\nПри сбое уже внесённые изменения останутся. Без запуска и Ctrl+S. Остановка — Ctrl+Shift+F8.")),cancel.Token,t=>Info.Text=t);
            if(result==null){Info.Text=Ui.T("Перенос отменён.");return;}
            if(modules)trial.Record(list,result);
            finished=result.Done.Count>0 || result.Uncertain!=null;
            Outcome=result.Report+(Outcome==null?"":"\n\n"+Outcome);
            Report.Text=result.Report+"\n\n"+Report.Text;
            Report.ScrollToHome();
            Pages.SelectedItem=Overview;
            Info.Text=result.Error.Length==0?Ui.T("Все вставки проверены. Сохранение и запуск не выполнялись."):Ui.T("Остановлено. Подробности на вкладке «Обзор».");
            if(modules && result.Checks.Count>0)prepare=PresentChecks(result);
        }
        catch(InvalidOperationException ex){Info.Text=ex.Message;}
        catch(Exception){Info.Text=Ui.T("Не удалось открыть сеанс переноса.");}
        finally{
            if(Capture.GetForegroundWindow()==target.Handle)Activate();
            Busy(null);
        }
        if(prepare && IsLoaded && !cancel.IsCancellationRequested && IsActive)await Prepare();
        else if(trial.Ready && IsLoaded && !cancel.IsCancellationRequested && IsActive)await ShowTrial();
    }
    async void OpenTrial(object s,RoutedEventArgs e)=>await ShowTrial();
    async Task ShowTrial(){
        if(operation!=null || !trial.Ready || !finished)return;
        var view=new EnterpriseDialog(this,target,trial,goal);
        view.ShowDialog();
        Refresh();
        if(view.Outcome is not {} outcome)return;
        Outcome=outcome.Report+"\n\n"+Outcome;
        Report.Text=outcome.Report+"\n\n"+Report.Text;
        Report.ScrollToHome();
        Pages.SelectedItem=Overview;
        Info.Text=outcome.Passed?Ui.T("Сценарий подтверждён."):Ui.T("Сценарий остановлен. Подробности в обзоре.");
        if(outcome.Fix is not {Repair:not null} fix)return;
        var result=new BatchResult(new(),null,Array.Empty<string>(),"");
        result.Checks.Add(fix);
        if(PresentChecks(result) && IsLoaded && IsActive)await Prepare();
        Info.Text+=Ui.T(" Перед переносом верните Конфигуратор на передний план в RDP.");
    }
    internal bool PresentChecks(BatchResult result){
        var fixes=result.Checks.Select(c=>c.Repair).OfType<ProjectMatch>().ToList();
        if(fixes.Count==0){
            Info.Text=result.Checks.All(c=>c.Passed)?Ui.T("1С подтвердила отсутствие ошибок во всех изменённых модулях."):
                Ui.T("Не все результаты подтверждены. Подробности на вкладке «Обзор».");
            return false;
        }
        fixing=true;
        finished=false;
        BatchHeading.Text=Ui.T("Исправления 1С");
        PickerHint.Text=Ui.T("Только модули с новыми ошибками. Сверьте строки в обзоре и правки в пакете.");
        Generate.Content=Ui.T("Исправить с ИИ");
        LoadRows(fixes);
        Info.Text=Ui.T("В обзоре указаны ошибки. Для записи исправлений потребуется новое подтверждение.");
        return main.CanAutoCorrect && result.Checks.All(c=>c.Passed || c.Issues.Length>0);
    }
}
