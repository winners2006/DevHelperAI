using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DeskGuide;

internal record RemoteCopy(RdpWindow Target,string Text,RunKey Profile,ProjectNode? Document=null,string? Report=null);
public partial class RdpDialog : Window
{
    readonly string local;
    readonly Lang language;
    CancellationTokenSource? operation;
    internal RemoteCopy? Copy {get;private set;}
    internal ProjectMatch? Found {get;private set;}
    internal string? Import {get;private set;}
    internal string? Baseline {get;private set;}
    internal bool Launched=>Baseline!=null;
    internal bool AskAfterRun=>AutoFix.IsChecked==true;

    readonly Func<RdpChoices> discover;
    public RdpDialog(MainWindow parent,string local,Lang language):this(parent,local,language,RdpSessions.List){}
    internal RdpDialog(MainWindow parent,string local,Lang language,Func<RdpChoices> discover)
    {
        this.discover=discover;
        Owner=parent;
        this.local=local;
        this.language=language;
        InitializeComponent();
        Resources.MergedDictionaries.Add(parent.Resources);
        LocalCode.Text=local;
        AutoFix.IsEnabled=parent.CanAutoCorrect;
        AutoFix.ToolTip=AutoFix.IsEnabled?Ui.T("Для внешнего сервиса перед отправкой появится окно проверки."):Ui.T("Сначала введите задачу и выберите модель.");
        Reload(parent.LastRemote);
        Activated+=(_,_)=>{
            if(IsLoaded && operation==null && OwnedWindows.Count==0)Reload(Copy,true);
        };
        Closing+=(_,ev)=>{
            if(operation!=null){ev.Cancel=true;operation.Cancel();}
        };
    }
    void Note(string text,bool error=false){
        Feedback.Text=text;
        Feedback.Foreground=error?Brushes.Maroon:Brushes.DarkSlateGray;
    }
    internal void Reload(RemoteCopy? last,bool returning=false){
        var choices=discover();
        var selected=choices.Suggested;
        var current=WindowsList.SelectedItem as RdpWindow;
        if(returning && selected==null && current!=null && choices.Windows.Contains(current))selected=current;
        if(returning && current==selected && WindowsList.Items.Cast<RdpWindow>().SequenceEqual(choices.Windows))return;
        WindowsList.ItemsSource=choices.Windows;
        WindowsList.SelectedItem=selected;
        if(last!=null && selected==last.Target){
            Present(last);
            Note(Ui.T("Последнее чтение в этом сеансе. Перед действием агент заново сверит текст."));
            return;
        }
        Present(null);
        Note(choices.Blocked && selected==null
            ?Ui.T("Вкладка RDM найдена, но ввод недоступен. Вернитесь в Remote Desktop Manager, щёлкните в редакторе и обновите список.")
            :choices.Windows.Count==0
            ?Ui.T("Откройте RDP во вкладке или отдельном окне Remote Desktop Manager, mstsc или msrdc. Щёлкните в редакторе и нажмите «Обновить».")
            :selected==null?Ui.T("Найдено несколько подключений. Выберите нужный сеанс.")
            :Ui.T("Сеанс определён автоматически. Проверьте выбор и поставьте курсор в удалённый редактор."));
    }
    void Present(RemoteCopy? value){
        Copy=value;
        RemoteCode.Text=value?.Text??"";
        ProjectSummary.Text=value?.Report??Ui.T("Опишите задачу на вкладке программирования и нажмите «Найти по задаче».");
        RemoteCode.ToolTip=value?.Document?.Path;
        ReadHint.Visibility=value==null?Visibility.Visible:Visibility.Collapsed;
        RemoteDiff.Text=value==null?Ui.T("Сначала считайте текст удалённого файла."):
            RemoteStep.Same(value.Text,local)?Ui.T("Тексты совпадают."):BslCheck.Changes(value.Text,local);
        RunProfile.SelectedIndex=(int)(value?.Profile??RunKey.None);
        SaveFirst.IsChecked=false;
        AutoFix.IsChecked=false;
        Preview.SelectedIndex=0;
        RefreshButtons();
    }
    void RefreshButtons(){
        if(RunRemote==null || Comparison==null)return;
        bool same=Copy!=null && RemoteStep.Same(Copy.Text,local);
        AnalyzeProject.IsEnabled=WindowsList.SelectedItem!=null;
        ReadRemote.IsEnabled=WindowsList.SelectedItem!=null;
        ImportRemote.IsEnabled=Copy!=null && !same;
        ReplaceRemote.IsEnabled=Copy!=null && !same && !string.IsNullOrWhiteSpace(local);
        RunRemote.IsEnabled=same && RunProfile.SelectedIndex>0;
        Comparison.Text=Copy==null?Ui.T("Ожидается чтение файла."):same?Ui.T("Тексты совпадают. Проверьте команду запуска."):
            local.Length==0?Ui.T("Загрузите файл для правки."):Ui.T("Версии различаются. Сверьте вкладку «Разница».");
    }
    void ProfileChanged(object sender,SelectionChangedEventArgs args){
        if(Copy!=null && RunProfile.SelectedIndex>=0)Copy=Copy with{Profile=(RunKey)RunProfile.SelectedIndex};
        RefreshButtons();
    }
    void WindowChanged(object sender,SelectionChangedEventArgs args){
        ProjectReport=null;
        Present(null);
        Note(Ui.T("Проверьте вкладку редактора. Считывается весь документ."));
    }
    void ModuleVersions(object sender,RoutedEventArgs args){
        if(operation!=null)return;
        var history=new ModuleHistoryDialog(this,WindowsList.SelectedItem as RdpWindow,((MainWindow)Owner).Versions);
        history.ShowDialog();
        if(history.Outcome==null)return;
        Present(null);
        ProjectReport=ProjectSummary.Text=history.Outcome;
        Preview.SelectedItem=ProjectTab;
        Note(Ui.T("Результат восстановления на вкладке «Проект». Для правок повторите поиск."));
    }
    void RefreshClick(object sender,RoutedEventArgs args)=>Reload(null);
    void ImportClick(object sender,RoutedEventArgs args){
        if(Copy==null)return;
        if(local.Length>0 && !Confirm(Ui.T("Заменить локальную версию DeskGuide считанным файлом? Сохраните несохранённые изменения перед заменой.")))return;
        Import=Copy.Text;
        DialogResult=true;
    }
    void ReadClick(object sender,RoutedEventArgs args)=>Perform(RemoteAction.Read);
    void ReplaceClick(object sender,RoutedEventArgs args)=>Perform(RemoteAction.Replace);
    void RunClick(object sender,RoutedEventArgs args)=>Perform(RemoteAction.Run);
    void Dismiss(object sender,RoutedEventArgs args){
        if(operation!=null)operation.Cancel();else Close();
    }
    bool Confirm(string text)=>MessageBox.Show(this,text,Ui.T("DeskGuide · Подтверждение одного шага"),
        MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;

    async void Perform(RemoteAction action){
        if(operation!=null || WindowsList.SelectedItem is not RdpWindow target)return;
        if(action!=RemoteAction.Read && Copy?.Target!=target)return;
        if(action==RemoteAction.Run && !RemoteStep.Same(Copy!.Text,local))return;
        var profile=(RunKey)RunProfile.SelectedIndex;
        var save=SaveFirst.IsChecked==true;
        string request=action switch{
            RemoteAction.Read=>Ui.T("Разрешить выделить весь документ и считать его текст в DeskGuide?"),
            RemoteAction.Replace=>(Ui.IsEnglish ? $"Replace all text in the open document with the local version ({local.Length} characters) and read it again to verify? Editor autosave may write changes immediately." : $"Заменить весь текст открытого документа локальной версией ({local.Length} знаков) и перечитать для проверки? Автосохранение редактора может сразу записать изменения."),
            _=>(save?Ui.T("Сохранить файл через Ctrl+S, повторно сверить его и "):Ui.T("Сверить файл и "))+
                Ui.T("отправить ")+((ComboBoxItem)RunProfile.SelectedItem).Content+Ui.T("? Редактор может запустить весь проект. После этого начнётся наблюдение за выводом.")
        };
        if(action==RemoteAction.Run && AskAfterRun)
            request+=Ui.T("\n\nПри новой ошибке запросить одну правку всего файла с ИИ. Для внешнего сервиса потребуется отдельное подтверждение.");
        if(action!=RemoteAction.Read && Copy?.Document is ProjectNode file)
            request=Ui.T("Файл по задаче · ")+file.Path+"\n"+request;
        var step=new RemoteStep(action,Copy?.Text??"",local,profile,save,action==RemoteAction.Read?null:Copy?.Document);
        using var cancel=new CancellationTokenSource();
        operation=cancel;
        bool accepted=false;
        try{
            var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!;
            using var port=new RdpDesktop(target,language,source,cancel);
            var result=await step.Execute(port,()=>{
                if(!Confirm((Ui.IsEnglish ? $"{target}\n\n{request}\n\nMake sure the cursor is in the intended source file, outside any terminal or dialog. The clipboard will change. Do not switch windows until this step ends. Press Ctrl+Shift+F8 to stop." : $"{target}\n\n{request}\n\nУбедитесь, что курсор в коде нужного файла, а не в терминале или диалоге. Буфер обмена изменится. Не переключайте окна до завершения шага. Для остановки нажмите Ctrl+Shift+F8.")))return false;
                accepted=true;
                cancel.CancelAfter(TimeSpan.FromSeconds(35));
                PickBar.IsEnabled=CodePanel.IsEnabled=LaunchPanel.IsEnabled=false;
                ClosePanel.Content=Ui.T("Остановить");
                Note(Ui.T("Операция в RDP. Остановка — Ctrl+Shift+F8 или смена окна."));
                return true;
            },cancel.Token);
            if(result==null){Note(Ui.T("Действие отменено. Команды не отправлялись."));return;}
            if(action==RemoteAction.Run){
                Baseline=result.Baseline;
                return;
            }
            Present(action==RemoteAction.Read?new(target,result.Text,result.Profile):Copy! with{Text=result.Text,Profile=profile});
            Note(action==RemoteAction.Replace?Ui.T("Текст вставлен и проверен повторным чтением. Проверьте проект и подтвердите запуск отдельно."):
                result.Profile==RunKey.None?Ui.T("Текст получен. Выберите команду с учётом настроек вашего редактора."):Ui.T("Текст получен. Команда предложена по заголовку окна. Проверьте назначение клавиш."));
        }
        catch(Exception ex){
            if(accepted)Present(null);
            var reason=ex switch{
                OperationCanceledException=>Ui.T("Остановка или превышение времени ожидания."),
                InvalidOperationException=>ex.Message,
                TimeoutException=>Ui.T("Окно не ответило вовремя."),
                _=>Ui.T("Не удалось завершить действие. Проверьте окно и буфер обмена.")
            };
            Note(reason+(step.LaunchAttempted?Ui.T(" Проверьте, запущен ли проект."):step.WriteAttempted?Ui.T(" Изменения могли примениться. Проверьте файл вручную."):""),true);
        }
        finally{
            operation=null;
            PickBar.IsEnabled=CodePanel.IsEnabled=LaunchPanel.IsEnabled=true;
            ClosePanel.Content=Ui.T("Закрыть");
            if(Launched)DialogResult=true;
            else if(accepted && Capture.GetForegroundWindow()==target.Handle)Activate();
        }
    }
}
