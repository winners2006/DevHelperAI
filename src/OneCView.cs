using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace DeskGuide;

public partial class MainWindow
{
    OneCContext session=new();

    void RefreshOneC()
    {
        if(session.Screens==0){ ReportCode.Clear(); BslError.Clear(); savedCode=""; }
        CopyOneC.IsEnabled=ReportCode.Text.Length>0;
        BuildOneC.IsEnabled=!session.Conflict;
        ConfigText.Text=session.Configuration==""?"Не определена · проверка в 1С":
          session.Configuration+(session.Version==""?"":" · "+session.Version)+"\nИсточник — "+session.Source;
        DocText.Text=session.Documents.Count==0?"Поиск при запуске отчёта":string.Join(", ",session.Documents);
        FieldsText.Text=session.Fields.Count==0?"Проверка реквизитов в 1С":string.Join(", ",session.Fields);
        Evidence.Text=session.Conflict?"Есть противоречия. Сбросьте сеанс и покажите одну базу и один документ.":
           session.Screens==0?"Начните с окна «О программе». Можно сразу создать универсальный модуль.":
           $"Прочитано экранов или фрагментов — {session.Screens}. Имена будут проверены в 1С.";
    }
    void AddEvidence(string text,bool generate)
    {
        Tabs.SelectedItem=ReportTab;
        if(!generate && ReportCode.Text.Length>0){
            var messages=text.Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries)
                .Where(line=>System.Text.RegularExpressions.Regex.IsMatch(line,
                    @"(?i)\(\s*\d+\s*,\s*\d+\s*\)\s*\}|ошибка при вызове|неизвестный оператор|переменная не определена|ожидается ключевое слово|метод объекта не обнаружен|поле объекта не обнаружено|неопознанный оператор"))
                .Take(8).ToArray();
            if(messages.Length>0){
                var report=string.Join("\n",messages);
                BslError.Text=report[..Math.Min(2000,report.Length)];
                Review();
                Status.Text="Обнаружены сообщения 1С. Проверьте распознанный текст перед обращением к ИИ.";
                return;
            }
        }
        try {session.Read(text);} catch(InvalidDataException ex){Status.Text=ex.Message;return;}
        RefreshOneC();
        if(session.Conflict){Status.Text=Evidence.Text;return;}
        if(generate) WriteReport();
        else Status.Text="Данные обработаны локально. Можно добавить ещё один фрагмент или создать модуль.";
    }
    void ReadEvidence(object sender,RoutedEventArgs args)
    {
        if(string.IsNullOrWhiteSpace(Input.Text)){Status.Text="Нет текста в рабочей области. Используйте Ctrl + Shift + F9 в окне 1С.";return;}
        AddEvidence(Input.Text,false);
    }
    async void PasteOneC(object sender,RoutedEventArgs args)
    {
        if(running!=null) return;
        using var cts=new CancellationTokenSource();
        running=cts;
        Tabs.IsEnabled=Modes.IsEnabled=false;
        Cancel.Visibility=Visibility.Visible;
        try {
            if(Clipboard.ContainsText() && Clipboard.GetText().TrimStart().StartsWith("DG1C-BEGIN",StringComparison.Ordinal)){
                AddEvidence(Clipboard.GetText(),false);
            } else if(Clipboard.ContainsImage() && Clipboard.GetImage() is {} image){
                Status.Text="Читаю снимок из буфера…";
                string text=await Capture.ExtractImage(image,cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                AddEvidence(text,false);
            } else if(Clipboard.ContainsText()){
                string text=Clipboard.GetText();
                if(text.Length is 0 or >50000) throw new InvalidOperationException("Скопируйте небольшой фрагмент сведений о базе.");
                AddEvidence(text,false);
            } else Status.Text="В буфере нет снимка или текста. Выделите окно 1С через Win + Shift + S.";
        }
        catch(OperationCanceledException){Status.Text="Чтение отменено.";}
        catch(InvalidOperationException ex){Status.Text=ex.Message;}
        catch{Status.Text="Не удалось распознать снимок. Скопируйте фрагмент с названием и версией.";}
        finally {running=null;Tabs.IsEnabled=Modes.IsEnabled=true;Cancel.Visibility=Visibility.Collapsed;}
    }
    void ResetReport(object sender,RoutedEventArgs args)
    {
        if(!CanReplace())return;
        session=new();
        RefreshOneC();
        Status.Text="Сведения о 1С сброшены. Сохранённые файлы остаются в черновиках.";
    }
    void CopyReport(object sender,RoutedEventArgs args)
    {
        try{
            Clipboard.SetText(ReportCode.Text);
            Status.Text="Модуль BSL скопирован без изменений. Проверьте место вставки в тестовом Конфигураторе.";
        } catch{ Status.Text="Буфер обмена недоступен. Попробуйте ещё раз."; }
    }
    void BuildReport(object sender,RoutedEventArgs args)=>WriteReport();
    string savedCode="";
    string? proposed, previous;

    bool CanReplace()=>ReportCode.Text.Length==0 || ReportCode.Text==savedCode ||
        MessageBox.Show(this,"Текущий модуль не сохранён. Заменить его?", "Программирование в 1С",
            MessageBoxButton.YesNo, MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;

    bool IsProcessor => ProjectType.SelectedIndex==0;
    void ProjectTypeChanged(object sender,SelectionChangedEventArgs args)
    {
        if(BuildOneC==null || ProjectType==null)return;
        BuildOneC.Content=IsProcessor?"Создать обработку и форму":"Создать отчёт и форму";
    }
    void WriteReport()
    {
        if(!CanReplace()) return;
        try {
            BslError.Clear();
            ReportCode.Text=session.Generate();
            ReportCode.ScrollToHome();
            var analysis=Review();
            if(!analysis.Ok){Status.Text="Обнаружены ошибки. Проверьте текст перед экспортом.";return;}
            string name=SaveVersion("Реализации");
            ReportProject.Export(store.Folder,ReportCode.Text,IsProcessor);
            Status.Text=(IsProcessor?"Сохранены исходники обработки и ":"Сохранены исходники отчёта и ")+name;
        } catch(Exception ex) when(ex is InvalidOperationException or IOException or UnauthorizedAccessException){
            Status.Text="Не удалось завершить экспорт. "+ex.Message;
        }
    }

    string SaveVersion(string prefix)
    {
        if(string.IsNullOrWhiteSpace(ReportCode.Text))throw new InvalidOperationException("Нет кода для сохранения.");
        Directory.CreateDirectory(store.Folder);
        string name=$"{prefix}_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid().ToString("N")[..5]}.bsl";
        using(var writer=new StreamWriter(new FileStream(Path.Combine(store.Folder,name),FileMode.CreateNew),new UTF8Encoding(true)))
            writer.Write(ReportCode.Text);
        savedCode=ReportCode.Text;
        return name;
    }
    void SaveCode(object sender,RoutedEventArgs args)
    {
        try {Status.Text="Сохранён "+SaveVersion("Модуль");}
        catch(Exception ex) when(ex is InvalidOperationException or IOException or UnauthorizedAccessException){Status.Text=ex.Message;}
    }
    void ExportProject(object sender,RoutedEventArgs args)
    {
        try {
            if(!Review().Ok){Status.Text="Исправьте замечания перед экспортом.";return;}
            var folder=ReportProject.Export(store.Folder,ReportCode.Text,IsProcessor);
            savedCode=ReportCode.Text;
            Status.Text="Исходники формы в черновиках · "+Path.GetFileName(folder);
        }catch(Exception ex) when(ex is InvalidOperationException or IOException or UnauthorizedAccessException){Status.Text=ex.Message;}
    }

    void SetSuggestion(string? next)
    {
        proposed=next;
        AcceptFix.IsEnabled=RejectFix.IsEnabled=next!=null;
        PreviewFix.Visibility=next==null?Visibility.Collapsed:Visibility.Visible;
        PreviewFix.Text=next==null?"":BslCheck.Changes(ReportCode.Text,next);
    }
    void CodeChanged(object sender,TextChangedEventArgs args)
    {
        if(ReportCode==null || PreviewFix==null)return;
        previous=null;
        UndoFix.IsEnabled=false;
        SetSuggestion(null);
        CopyOneC.IsEnabled=SaveBsl.IsEnabled=ExportOneC.IsEnabled=!string.IsNullOrWhiteSpace(ReportCode.Text);
        ReviewText.Text="Проверьте текущую версию. Код не запускается.";
    }
    void DiagnosticChanged(object sender,TextChangedEventArgs args)
    {
        if(PreviewFix!=null && proposed!=null){SetSuggestion(null);ReviewText.Text="Диагностика изменилась. Проверьте код повторно.";}
    }
    BslCheck Review()
    {
        var check=BslCheck.Inspect(ReportCode.Text);
        ReviewText.Text=check.Message;
        SetSuggestion(check.Suggestion);
        if(check.Row>0 && check.Row<=ReportCode.LineCount) ReportCode.ScrollToLine(check.Row-1);
        return check;
    }
    void CheckModule(object sender,RoutedEventArgs args){Review();Status.Text="Выполнен локальный разбор BSL. Сообщения 1С можно передать модели кнопкой «Правка ИИ».";}
    void ApplyChange(object sender,RoutedEventArgs args)
    {
        if(proposed==null)return;
        string old=ReportCode.Text;
        ReportCode.Text=proposed;
        previous=old;
        UndoFix.IsEnabled=true;
        Review();
        Status.Text="Изменения в редакторе проверены повторно. Сохраните новую версию при необходимости.";
    }
    void RejectChange(object sender,RoutedEventArgs args){SetSuggestion(null);ReviewText.Text="Предложение отклонено, текст не изменён.";}
    void UndoChange(object sender,RoutedEventArgs args)
    {
        if(previous==null)return;
        ReportCode.Text=previous;
        Review();
        Status.Text="Восстановлен текст до последней правки.";
    }

    async void AskModel(object sender,RoutedEventArgs args)
    {
        if(running!=null)return;
        using var cts=new CancellationTokenSource();
        running=cts;
        var original=ReportCode.Text;
        var start=ReportCode.SelectionStart;
        var count=ReportCode.SelectionLength;
        var fragment=count==0?original:original.Substring(start,count);
        Tabs.IsEnabled=Modes.IsEnabled=false;
        Cancel.Visibility=Visibility.Visible;
        SetSuggestion(null);
        try {
            ReadConnection();
            var diagnostics=BslCheck.Inspect(original).Message+"\n"+BslError.Text;
            Status.Text="Ожидаю предложение модели…";
            var result=await Providers.FixBsl(options,diagnostics,fragment,Token.Password,Approve,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(result==null){Status.Text="Передача отменена.";return;}
            string next=count==0?result:original.Remove(start,count).Insert(start,result);
            if(ReportCode.Text!=original)throw new InvalidOperationException("Исходный код уже изменён.");
            var analysis=BslCheck.Inspect(next);
            if(!analysis.Ok){ReviewText.Text=analysis.Message;Status.Text="Предложение не прошло разбор. Исходник сохранён без изменений.";return;}
            SetSuggestion(next);
            ReviewText.Text="Предложение ИИ прошло синтаксический разбор. Проверьте смысл изменения.";
            Status.Text="До подтверждения код в редакторе не меняется.";
        } catch(OperationCanceledException){Status.Text="Операция остановлена или истекло время ожидания.";}
        catch(Exception ex) when(ex is InvalidOperationException or ArgumentException or InvalidDataException){Status.Text=ex.Message;}
        catch{Status.Text="Не удалось получить подходящую замену. Проверьте подключение и выбранный фрагмент.";}
        finally{Tabs.IsEnabled=Modes.IsEnabled=true;running=null;Cancel.Visibility=Visibility.Collapsed;}
    }
}
