using System.Windows;
using System.Windows.Interop;

namespace DeskGuide;

public partial class RdpDialog
{
    internal string? ProjectReport{get;private set;}
    async void FindProject(object sender,RoutedEventArgs e){
        if(operation!=null || WindowsList.SelectedItem is not RdpWindow target)return;
        var goal=((MainWindow)Owner).CodeTask.Text;
        if(string.IsNullOrWhiteSpace(goal)){Note(Ui.T("Введите задачу в поле «Задача» на вкладке программирования."),true);return;}
        using var cancel=new CancellationTokenSource();
        operation=cancel;
        ProjectResult? result=null;
        try{
            AllModules.IsEnabled=PickBar.IsEnabled=CodePanel.IsEnabled=LaunchPanel.IsEnabled=false;
            ClosePanel.Content=Ui.T("Остановить");
            Present(null);
            Note(Ui.T("Ищу место правки. Для остановки нажмите Ctrl+Shift+F8."));
            using var port=new RdpDesktop(target,language,HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!,cancel);
            await port.Focus(cancel.Token);
            result=await ProjectSearch.Find(port,goal,cancel.Token,t=>Note(t+Ui.T(" · Ctrl+Shift+F8 для остановки")),AllModules.IsChecked==true);
            cancel.Token.ThrowIfCancellationRequested();
            if(!port.Active)throw new OperationCanceledException();
        }
        catch(OperationCanceledException){Note(Ui.T("Поиск остановлен. Удалённые документы не изменялись."));return;}
        catch(InvalidOperationException ex){Note(ex.Message,true);return;}
        catch(Exception){Note(Ui.T("Не удалось прочитать структуру проекта. Проверьте видимость дерева и обмен текстом."),true);return;}
        finally{
            operation=null;
            AllModules.IsEnabled=PickBar.IsEnabled=CodePanel.IsEnabled=LaunchPanel.IsEnabled=true;
            ClosePanel.Content=Ui.T("Закрыть");
            if(Capture.GetForegroundWindow()==target.Handle)Activate();
        }
        ProjectReport=result.Report;
        if(result.Files.Count>1 || result.Files.Any(f=>f.Node.Module!=null)){
            var review=new BatchDialog(this,target,result,goal);
            if(review.ShowDialog()!=true){
                ProjectReport=review.Outcome==null?result.Report:review.Outcome+"\n\n"+result.Report;
                ProjectSummary.Text=ProjectReport;
                Preview.SelectedItem=ProjectTab;
                Note(Ui.T("Итог обхода на вкладке «Проект». Для новых правок повторите поиск."));
                return;
            }
        }
        if(WindowsList.SelectedItem as RdpWindow!=target || !target.Matches()){
            Present(null);
            Note(Ui.T("Сеанс изменился. Обновите список и повторите поиск."),true);
            return;
        }
        if(result.Best==null){
            ProjectSummary.Text=result.Report;
            Preview.SelectedItem=ProjectTab;
            Note(result.Metadata.Count>0?Ui.T("Нет подтверждённых модулей. См. причины пропуска на вкладке «Проект»."):Ui.T("См. вкладку «Проект». Автоматическая замена недоступна."));
            return;
        }
        var best=result.Best;
        var profile=best.Node.Editor==EditorKind.JetBrains?RunKey.ShiftF10:RunKey.CtrlF5;
        Present(new(target,best.Text,profile,best.Node,result.Report));
        Preview.SelectedItem=ProjectTab;
        if(local.Length>0 && !RemoteStep.Same(local,best.Text) &&
            !Confirm(Ui.T("Найден ")+best.Node.Path+Ui.T(". Загрузить его вместо локального черновика и подготовить правку?"))){
            Copy=null;
            ImportRemote.IsEnabled=false;
            Note(Ui.T("Черновик сохранён. Для загрузки повторите поиск."));
            ReplaceRemote.IsEnabled=false;
            return;
        }
        Found=best;
        Import=best.Text;
        DialogResult=true;
    }
}
