using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace DeskGuide;

public partial class ModuleHistoryDialog : Window
{
    readonly ModuleHistory history;
    readonly RdpWindow? target;
    CancellationTokenSource? operation;
    ModuleVersion? selected;
    internal string? Outcome{get;private set;}
    internal ModuleHistoryDialog(Window owner,RdpWindow? target,ModuleHistory history){
        Owner=owner;
        this.target=target;
        this.history=history;
        InitializeComponent();
        Resources.MergedDictionaries.Add(owner.Resources);
        Closing+=(_,e)=>{if(operation!=null){e.Cancel=true;operation.Cancel();}};
        Reload();
    }
    void Reload(bool selectFirst=true){
        try{
            Versions.ItemsSource=history.List();
            if(Versions.Items.Count>0)Versions.SelectedIndex=selectFirst?0:-1;
            else{
                Info.Text=Ui.T("После первого переноса модулей здесь появятся сохранённые версии.");
                Remove.IsEnabled=RestoreButton.IsEnabled=false;
            }
        }catch{
            Info.Text=Ui.T("Не удалось прочитать историю текущего пользователя.");
            Remove.IsEnabled=RestoreButton.IsEnabled=false;
        }
    }
    void Exit(object s,RoutedEventArgs e)=>Close();
    bool Confirm(string text)=>MessageBox.Show(this,text,Ui.T("DeskGuide · История 1С"),MessageBoxButton.YesNo,
        MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    void ChooseVersion(object sender,SelectionChangedEventArgs e){
        selected=null;
        Diff.Clear();Modules.Children.Clear();Session.Text="";
        RestoreButton.IsEnabled=Remove.IsEnabled=false;
        if(Versions.SelectedItem is not ModuleStamp stamp)return;
        Remove.IsEnabled=true;
        try{selected=history.Load(stamp.Id);}
        catch{Info.Text=Ui.T("Запись повреждена или недоступна для этой учётной записи.");return;}
        Session.Text=Ui.T("Подключение · ")+selected.Caption;
        foreach(var item in selected.Items){
            bool enabled=selected.Available(item);
            bool verified=selected.Verified?.Contains(item.Address.Id)==true;
            var box=new CheckBox{Tag=item,IsEnabled=enabled,IsChecked=verified,
                Content=new TextBlock{Text=item.Address.Id+(verified?"":enabled?Ui.T(" · вставка не подтверждена"):Ui.T(" · не переносился")),
                    TextWrapping=TextWrapping.Wrap},Margin=new Thickness(0,4,0,5)};
            box.Click+=(_,_)=>Preview();
            Modules.Children.Add(box);
        }
        Preview();
    }
    SavedModule[] Picked()=>Modules.Children.OfType<CheckBox>().Where(c=>c.IsChecked==true && selected?.Available((SavedModule)c.Tag)==true)
        .Select(c=>(SavedModule)c.Tag).ToArray();
    void Preview(){
        if(selected==null)return;
        var rows=Picked();
        DiffHeading.Text=Ui.T("Обратная разница   ·   − убрать   /   + вернуть");
        Diff.Text=string.Join("\n\n",rows.Select(r=>r.Address.Id+"\n"+BslCheck.Changes(r.After,r.Before)));
        Diff.ScrollToHome();
        bool same=target?.HistoryCaption==selected.Caption;
        RestoreButton.Content=(Ui.IsEnglish ? $"Roll back · {rows.Length}…" : $"Откатить · {rows.Length}…");
        RestoreButton.IsEnabled=same && rows.Length>0;
        Info.Text=!same?Ui.T("Для отката выберите исходное подключение в окне «Редактор RDP»."):
            rows.Length==0?Ui.T("Отметьте модули. Неподтверждённые вставки требуют отдельного выбора."):
            Ui.T("Проверьте разницу. Текущая версия будет сохранена перед откатом.");
    }
    void Delete(object s,RoutedEventArgs e){
        if(operation!=null || Versions.SelectedItem is not ModuleStamp stamp ||
            !Confirm(Ui.T("Удалить эту версию с компьютера? Восстановить её из истории больше не получится. Код в 1С не изменится.")))return;
        try{history.Delete(stamp.Id);Reload();}
        catch{Info.Text=Ui.T("Не удалось удалить версию.");}
    }
    async void Restore(object s,RoutedEventArgs e){
        if(operation!=null || selected==null || target==null || !RestoreButton.IsEnabled)return;
        var rows=Picked();
        using var cancel=new CancellationTokenSource();
        operation=cancel;
        Body.IsEnabled=RestoreButton.IsEnabled=false;
        CloseHistory.Content=Ui.T("Остановить");
        try{
            var batch=Batch.Restore(selected,rows,history,target);
            using var port=new RdpDesktop(target,Lang.Bsl,HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!,cancel);
            var result=await batch.Apply(port,()=>Confirm((Ui.IsEnglish ? $"Restore {rows.Length} modules from {selected.Created.LocalDateTime:G}?\n" : $"Восстановить {rows.Length} мод. из версии {selected.Created.LocalDateTime:G}?\n")+
                target.Caption+"\n"+selected.Workspace+Ui.T("\n\nВернутся и прежние ошибки, если они были. После вставки запустится проверка модулей. При обрыве возможен частичный откат. Остановка — Ctrl+Shift+F8.")),
                cancel.Token,t=>Info.Text=t);
            if(result==null){Preview();return;}
            if(result.Done.Count>0 || result.Uncertain!=null)Outcome=result.Report;
            Reload(false);
            Session.Text=Ui.T("Подключение · ")+target.Caption;
            DiffHeading.Text=Ui.T("Результат отката");
            Diff.Text=result.Report;
            Diff.ScrollToHome();
            Info.Text=result.Error==""?Ui.T("Модули восстановлены. Результат проверки приведён выше."):Ui.T("Откат остановлен. Сверьте результат выше.");
        }
        catch(InvalidOperationException ex){Preview();Info.Text=ex.Message;}
        catch(Exception){Preview();Info.Text=Ui.T("Не удалось открыть версию или проверить подключение.");}
        finally{
            if(Capture.GetForegroundWindow()==target.Handle)Activate();
            operation=null;
            Body.IsEnabled=true;
            CloseHistory.Content=Ui.T("Закрыть");
        }
    }
}
