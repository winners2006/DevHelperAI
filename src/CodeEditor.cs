using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace DeskGuide;

public partial class MainWindow
{
    string? suggestion, previous;
    Lang proposedLanguage;
    public Lang EditorLanguage=>CodeLang.SelectedIndex>0?(Lang)CodeLang.SelectedIndex:
        DetectedLanguage();
    Lang DetectedLanguage(){
        var language=CodeLanguage.Detect(SourceCode.Text,EditorContext.Text);
        return language!=Lang.Auto?language:observedLanguage;
    }

    public void LoadCodeContext(string text)
    {
        EndWatch();
        ResetAnalysis();
        ObserveText(text,true);
        Status.Text=Ui.T("Контекст обновлён. Сверьте отступы и символы с оригиналом.");
    }

    async void ReadSnippet(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        EndWatch();
        using var cts=new CancellationTokenSource();
        running=cts;
        Modes.IsEnabled=Tabs.IsEnabled=false;Cancel.Visibility=Visibility.Visible;
        try{
            var image=Clipboard.GetImage();
            if(image==null){Status.Text=Ui.T("Сделайте снимок области окна через Win+Shift+S.");return;}
            var text=await Capture.ExtractImage(image,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            LoadCodeContext(text);
        }
        catch(OperationCanceledException){Status.Text=Ui.T("Распознавание отменено.");}
        catch(Exception){Status.Text=Ui.T("Не удалось прочитать изображение. Вставьте текст вручную.");}
        finally{Modes.IsEnabled=Tabs.IsEnabled=true;Cancel.Visibility=Visibility.Collapsed;running=null;}
    }

    void ClearProposal()
    {
        suggestion=null;
        PreviewFix.Clear();
        PreviewFix.Visibility=Visibility.Collapsed;
        AcceptFix.IsEnabled=RejectFix.IsEnabled=false;
        AcceptFix.Content=Ui.T("Принять");
    }

    void SelectionUpdated(object sender,RoutedEventArgs e)
    {
        if(ScopeHint==null||SourceCode==null)return;
        ScopeHint.Text=SourceCode.SelectionLength>0?Ui.T("Для ИИ выбраны задача, контекст и выделенный фрагмент."):
            SourceCode.Text.Length==0?Ui.T("ИИ создаст код по задаче и контексту."):Ui.T("ИИ получит задачу, контекст и весь код. Можно выделить фрагмент.");
    }

    void CodeChanged(object sender,RoutedEventArgs e)
    {
        if(UndoFix==null || SourceCode==null)return;
        if(sender==CodeTask||sender==CodeLang)GoalChanged();
        if(sender==EditorContext && !observingText){EndWatch();ResetAnalysis();}
        ClearProposal();
        if(sender==SourceCode){previous=null;UndoFix.IsEnabled=false;Status.Text=Ui.T("Редактирование локального кода."); }
        var lang=EditorLanguage;
        LanguageHint.Text=lang==Lang.Auto?Ui.T("Код"):Ui.T("Код · ")+lang.Label();
        EmptyCode.Visibility=SourceCode.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        ReviewText.Foreground=Brushes.DarkSlateGray;
        ReviewText.Text=lang==Lang.Auto?Ui.T("Выберите язык или вставьте код для распознавания."):Ui.T("Локальная проверка синтаксиса без запуска программы.");
        SelectionUpdated(sender,e);
    }

    void SaveCode(object sender,RoutedEventArgs e)
    {
        var lang=EditorLanguage;
        if(string.IsNullOrWhiteSpace(SourceCode.Text)){Status.Text=Ui.T("Добавьте код для сохранения.");return;}
        if(lang==Lang.Auto){Status.Text=Ui.T("Для сохранения выберите язык.");return;}
        try{
            Directory.CreateDirectory(store.Folder);
            string file=Path.Combine(store.Folder,(Ui.IsEnglish ? $"Code-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}" : $"Код-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}")+lang.Extension());
            using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write))
            using(var writer=new StreamWriter(output,new UTF8Encoding(lang==Lang.Bsl)))writer.Write(SourceCode.Text);
            Status.Text=Ui.T("Сохранено · ")+file;
        }
        catch(Exception){Status.Text=Ui.T("Не удалось записать файл. Проверьте доступ к папке черновиков.");}
    }

    void CopyCode(object sender,RoutedEventArgs e)=>CopySourceText(Clipboard.SetText);
    public void CopySourceText(Action<string> write)
    {
        if(SourceCode.Text.Length==0){Status.Text=Ui.T("Код пуст.");return;}
        try{
            write(SourceCode.Text);
            Status.Text=Ui.T("Код скопирован целиком. Для вставки в редактор используйте Ctrl+V.");
        }
        catch{Status.Text=Ui.T("Буфер обмена занят. Повторите копирование.");}
    }

    void Review(BslCheck result)
    {
        ReviewText.Foreground=result.Ok?Brushes.DarkGreen:Brushes.Maroon;
        ReviewText.Text=result.Message;
    }
    void CheckCode(object sender,RoutedEventArgs e)
    {
        ClearProposal();
        var result=BslCheck.Inspect(SourceCode.Text,EditorLanguage);
        Review(result);
        Speak(result.Message);
        if(result.Suggestion!=null)ShowProposal(result.Suggestion,EditorLanguage);
        if(result.Row>0 && result.Row<=SourceCode.LineCount)SourceCode.ScrollToLine(result.Row-1);
    }

    void ShowProposal(string next,Lang language)
    {
        suggestion=next;
        proposedLanguage=language;
        PreviewFix.Text=BslCheck.Changes(SourceCode.Text,next);
        PreviewFix.Visibility=Visibility.Visible;
        PreviewFix.ScrollToHome();
        AcceptFix.IsEnabled=RejectFix.IsEnabled=true;
        if(LastRemote?.Document!=null)AcceptFix.Content=Ui.T("Принять и сверить");
    }
    public void PreviewCodeChange(string next)
    {
        ClearProposal();
        var lang=EditorLanguage;
        if(next==SourceCode.Text){ReviewText.Text=Ui.T("Нет изменений.");return;}
        var result=BslCheck.Inspect(next,lang);
        if(!result.Ok){Review(result with{Message=Ui.T("Предложение отклонено. ")+result.Message});return;}
        Review(result with{Message=Ui.T("Предложение прошло проверку синтаксиса. Сверьте изменения.")});
        ShowProposal(next,lang);
    }
    void AcceptChange(object sender,RoutedEventArgs e)
    {
        if(suggestion==null)return;
        string old=SourceCode.Text;
        SourceCode.Text=suggestion;
        if(EditorLanguage!=proposedLanguage)CodeLang.SelectedIndex=(int)proposedLanguage;
        previous=old;
        UndoFix.IsEnabled=true;
        CheckCode(sender,e);
        Status.Text=Ui.T("Изменён только локальный текст. Для переноса нажмите «Копировать».");
        if(LastRemote?.Document!=null)OpenRemote(sender,e);
    }
    void RejectChange(object sender,RoutedEventArgs e)
    {
        ClearProposal();
        ReviewText.Foreground=Brushes.DarkSlateGray;
        ReviewText.Text=Ui.T("Предложение отклонено. Исходный текст сохранён без изменений.");
    }
    void UndoChange(object sender,RoutedEventArgs e)
    {
        if(previous==null)return;
        SourceCode.Text=previous;
        Status.Text=Ui.T("Восстановлен текст до принятия правки.");
    }

    async void RequestCode(object sender,RoutedEventArgs e)=>await RequestChange(false);
    async Task RequestChange(bool fullDocument)
    {
        if(running!=null)return;
        if(options.Mode==Mode.Economy){
            Status.Text=Ui.T("Для исправлений с ИИ выберите Ollama, облако или свой сервер.");
            return;
        }
        EndWatch();
        var start=SourceCode.SelectionStart;
        var count=fullDocument?0:SourceCode.SelectionLength;
        var original=SourceCode.Text;
        var targetFile=LastRemote?.Document;
        var goal=CodeTask.Text;
        var context=EditorContext.Text;
        var language=EditorLanguage;
        string source=count==0?original:SourceCode.SelectedText;
        using var cts=new CancellationTokenSource();
        running=cts;
        Modes.IsEnabled=Tabs.IsEnabled=false;Cancel.Visibility=Visibility.Visible;
        try{
            ReadConnection();
            Status.Text=Ui.T("Готовлю предложение…");
            var task=goal;
            if(currentError!=null && !string.IsNullOrWhiteSpace(task))
                task+=Ui.T("\nИсправь указанную ошибку запуска в рамках задачи. Учитывай возможные искажения распознавания.");
            var answer=await Providers.EditCode(options,language,task,context,source,Token.Password,Approve,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(answer==null){Status.Text=Ui.T("Отправка отменена.");return;}
            if(targetFile!=LastRemote?.Document || original!=SourceCode.Text || goal!=CodeTask.Text || context!=EditorContext.Text || language!=EditorLanguage){Status.Text=Ui.T("Текст изменился. Повторите запрос.");return;}
            PreviewCodeChange(count==0?answer:original.Remove(start,count).Insert(start,answer));
            Status.Text=suggestion==null?Ui.T("Код остался без изменений."):Ui.T("Проверьте предложение перед принятием.");
            Speak(Status.Text);
        }
        catch(OperationCanceledException){Status.Text=cts.IsCancellationRequested?Ui.T("Запрос отменён."):Ui.T("Истекло время ожидания.");}
        catch(Exception ex) when(ex is ArgumentException or InvalidDataException){Status.Text=ex.Message;}
        catch(System.Net.Http.HttpRequestException){Status.Text=Ui.T("Нет связи с моделью. Проверьте подключение.");}
        catch(InvalidOperationException ex) when(ex.Message.StartsWith(Ui.T("Сервис вернул"))){Status.Text=ex.Message;}
        catch(Exception){Status.Text=Ui.T("Проверьте формат ответа модели. Код не изменён.");}
        finally{Modes.IsEnabled=Tabs.IsEnabled=true;Cancel.Visibility=Visibility.Collapsed;running=null;}
    }
}
