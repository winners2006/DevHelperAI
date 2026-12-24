using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DeskGuide;

public partial class MainWindow
{
    WatchSession? watch;
    WatchAnalysis analysis=new();
    WatchIssue? currentError;
    Lang observedLanguage;
    bool observingText;
    string lastObserved="";

    bool once,continuous;
    void SetupCaptureKeys(){
        once=Capture.Subscribe(handle);
        continuous=Capture.SubscribeWatch(handle);
        CaptureLabels();
    }
    void CaptureLabels(){
        if(!once)Tip.Text=Ui.T("Сочетание занято. Вставьте текст вручную или закройте другой экземпляр.");
        CaptureTip.Text=(continuous?Ui.T("Ctrl+Shift+F10 в окне RDP — наблюдать до 15 минут. "):Ui.T("Для наблюдения нажмите «Наблюдать». "))+
            (once?Ui.T("Ctrl+Shift+F9 — один снимок."):Ui.T("Для снимка используйте Win+Shift+S."));
    }
    void SelectWatch(object sender,RoutedEventArgs e){
        if(watch!=null){EndWatch();return;}
        var menu=new ContextMenu{PlacementTarget=WatchButton,MaxHeight=420};
        foreach(var p in Process.GetProcesses()){
            using(p){
                try{
                    var window=p.MainWindowHandle;
                    if(window==0 || p.Id==Environment.ProcessId || string.IsNullOrWhiteSpace(p.MainWindowTitle))continue;
                    var pid=(uint)p.Id;
                    var item=new MenuItem{Header=new TextBlock{Text=p.MainWindowTitle,MaxWidth=550,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap}};
                    item.Click+=(_,_)=>{if(Capture.OwnerId(window)==pid)BeginWatch(window);else Status.Text=Ui.T("Окно закрыто.");};
                    menu.Items.Add(item);
                }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
        }
        if(menu.Items.Count==0){Status.Text=Ui.T("Откройте редактор или окно RDP.");return;}
        menu.IsOpen=true;
    }

    void ResetAnalysis(){
        analysis=new();
        currentError=null;
        lastObserved="";
        observedLanguage=Lang.Auto;
        WatchPanel.Visibility=Visibility.Collapsed;
        HistoryButton.Content=Ui.T("История");
        HistoryButton.IsEnabled=false;
        WatchSummary.Text=WatchAdvice.Text="";
        WatchSummary.ToolTip=null;
        AskCode.Content=Ui.T("Предложить код с ИИ");
    }

    void EndWatch(string? note=null){
        if(watch==null)return;
        var old=watch;
        watch=null;
        old.Stop();
        WatchStatus.Text=note??Ui.T("Наблюдение выключено");
        WatchButton.Content=Ui.T("Наблюдать");
        Title="DeskGuide";
    }
    async void BeginWatch(nint window,RunDiagnostics? run=null,RdpWindow? remote=null){
        var pid=Capture.OwnerId(window);
        if(pid==0 || pid==Environment.ProcessId || running!=null || watch!=null || Tabs.SelectedItem!=CodeTab)return;
        if(remote==null && !RdpSessions.TryForCapture(window,out remote)){
            Status.Text=Ui.T("Нужна одна видимая вкладка RDP. Щёлкните внутри удалённого редактора.");
            return;
        }
        ResetAnalysis();
        ClearProposal();
        var initialLanguage=run==null?Lang.Auto:EditorLanguage;
        byte[]? previousFrame=null;
        Lang previousLanguage=Lang.Auto;
        using var session=new WatchSession(()=>remote?.Ready()??Capture.Active(window,pid));
        watch=session;
        WatchButton.Content=Ui.T("Остановить");
        Title=Ui.T("DeskGuide · Наблюдение");
        string reason=Ui.T("Наблюдение завершено · прошло 15 минут");
        try{
            using var listener=new FocusListener(session,remote);
            int failures=0;
            while(!session.Token.IsCancellationRequested){
                if(Capture.OwnerId(window)!=pid){reason=Ui.T("Выбранное окно закрыто");break;}
                if(remote!=null && !remote.Matches()){reason=Ui.T("Сеанс изменился. Наблюдение остановлено.");break;}
                if(!session.Ready){
                    WatchStatus.Text=Ui.T("Пауза · перейдите в выбранное окно");
                    await Task.Delay(850,session.Token);
                    continue;
                }
                WatchStatus.Text=Ui.T("Наблюдение · видимый текст выбранного окна");
                try{
                    var ocrLanguage=CodeLang.SelectedIndex>0?(Lang)CodeLang.SelectedIndex:
                        initialLanguage!=Lang.Auto?initialLanguage:observedLanguage;
                    byte[]? signature=null;
                    await session.Sample(ready=>Capture.Extract(remote?.Surface??window,session.Token,ready,ocrLanguage,hash=>{
                        signature=hash;
                        return previousFrame!=null && previousLanguage==ocrLanguage && previousFrame.AsSpan().SequenceEqual(hash);
                    }),text=>{
                        previousFrame=signature;
                        previousLanguage=ocrLanguage;
                        if(text=="")return;
                        failures=0;
                        if(watch!=session)return;
                        string visible=run==null?text:run.Filter(text);
                        if(lastObserved!=visible){
                            ObserveText(visible);
                            if(run!=null && currentError!=null){
                                reason=Ui.T("Найдена ошибка · проверьте исправление");
                                EndWatch(reason);
                                Status.Text=Ui.T("Ошибка после команды запуска. Проверьте предложение или нажмите «Исправить с ИИ».");
                                if(!run.HasBaseline)Status.Text=Ui.T("Исходный снимок недоступен. Ошибка могла остаться от прошлого запуска.");
                                if(Capture.Active(window,pid))Activate();
                                Speak(Status.Text+" "+currentError.Advice);
                                if(run.TakeFix(SourceCode.Text,suggestion!=null) && CanAutoCorrect)
                                    _=RequestChange(true);
                            }
                        }
                    });
                }
                catch(InvalidOperationException){
                    WatchStatus.Text=Ui.T("Не удалось прочитать окно. Повторяю…");
                    if(++failures>=3){reason=Ui.T("Текст недоступен · попробуйте «Из снимка»");break;}
                }
                await Task.Delay(run==null?5000:2500,session.Token);
            }
        }
        catch(OperationCanceledException) when(session.Token.IsCancellationRequested){if(remote?.Pane!=null)reason=Ui.T("Наблюдение за сеансом RDM завершено.");}
        catch(TimeoutException){reason=Ui.T("Окно не отвечает · наблюдение остановлено");}
        catch(Exception){reason=Ui.T("Наблюдение остановлено · проверьте доступность окна и распознавания");}
        finally{if(watch==session)EndWatch(reason);}
    }

    public void ObserveText(string text,bool fullContext=false){
        var report=analysis.Analyze(text,(Lang)CodeLang.SelectedIndex);
        lastObserved=text;
        observedLanguage=report.Language;
        currentError=report.Error;
        observingText=true;
        try{
            string context=fullContext?text:report.Context;
            if(EditorContext.Text!=context && (context.Length>0 || fullContext || WatchPanel.IsVisible))EditorContext.Text=context;
        }
        finally{observingText=false;}
        WatchPanel.Visibility=Visibility.Visible;
        WatchPanel.Background=new SolidColorBrush(currentError==null?Color.FromRgb(231,243,244):Color.FromRgb(255,243,223));
        WatchSummary.Text=report.Summary;
        WatchSummary.ToolTip=report.Summary;
        WatchAdvice.Text=currentError?.Advice??Ui.T("Оценка по снимку. Сверьте видимый текст с оригиналом.");
        HistoryButton.Content=Ui.T("История · ")+analysis.History.Count;
        HistoryButton.IsEnabled=analysis.History.Count>0;
        AskCode.Content=currentError==null?Ui.T("Предложить код с ИИ"):Ui.T("Исправить с ИИ");
        if(currentError!=null && report.Language==EditorLanguage &&
            WatchAnalysis.TryRepair(SourceCode.Text,EditorLanguage,currentError.Message) is string next)
            PreviewCodeChange(next);
        if(watch!=null)Title=currentError==null?Ui.T("DeskGuide · Наблюдение"):Ui.T("DeskGuide · Обнаружена ошибка");
        Status.Text=(Ui.IsEnglish ? $"Checked at {DateTime.Now:HH:mm:ss} · locally, without sending to AI." : $"Проверено в {DateTime.Now:HH:mm:ss} · локально, без отправки в ИИ.");
    }
    void ShowHistory(object sender,RoutedEventArgs e){
        var menu=new ContextMenu{PlacementTarget=HistoryButton,MaxHeight=440};
        foreach(var item in analysis.History){
            menu.Items.Add(new MenuItem{IsHitTestVisible=false,Focusable=false,Header=new TextBlock{
                Text=$"{item.Seen:HH:mm:ss}  {item.Message}\n{item.Advice}",Width=430,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)}});
        }
        menu.IsOpen=true;
    }
}
