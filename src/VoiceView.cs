using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;

namespace DeskGuide;

public partial class MainWindow
{
    SoundPlayer? player;
    CancellationTokenSource? speech;
    TaskCompletionSource? finishListening;
    void Quiet(){
        speech?.Cancel();
        speech=null;
        if(player!=null){player.Stop();player.Stream?.Dispose();player.Dispose();player=null;}
    }
    void EnableSpeech(object sender,RoutedEventArgs e)=>Speak(Ui.T("Голосовые ответы включены."));
    void DisableSpeech(object sender,RoutedEventArgs e)=>Quiet();
    async void Speak(string message,bool once=false){
        if(!IsLoaded || finishListening!=null || (!once && SpeakReplies.IsChecked!=true) || string.IsNullOrWhiteSpace(message))return;
        Quiet();
        using var request=new CancellationTokenSource();
        speech=request;
        try{
            var audio=await VoiceEngine.Synthesize(message,request.Token);
            if(speech!=request||request.IsCancellationRequested||!IsLoaded)return;
            player=new SoundPlayer(new MemoryStream(audio,false));
            player.Play();
        }
        catch(OperationCanceledException){}
        catch(VoiceEngine.MissingVoice ex){if(speech==request)Status.Text=ex.Message;}
        catch(Exception){if(speech==request)Status.Text=Ui.T("Не удалось озвучить ответ. Проверьте русский голос и устройство воспроизведения.");}
        finally{if(speech==request)speech=null;}
    }

    async void ListenClick(object sender,RoutedEventArgs args){
        if(finishListening!=null){finishListening.TrySetResult();return;}
        if(running!=null)return;
        EndWatch();
        Quiet();
        bool home=sender==HomeMic;
        bool dictation=home || sender==Dictate;
        var locale=VoiceEngine.Current;
        bool native=!dictation && locale.NativeLanguage()!=null;
        var button=(Button)sender;
        var title=button.Content;
        var other=dictation?VoiceCommand:Dictate;
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(90));
        running=cancel;
        finishListening=new(TaskCreationOptions.RunContinuationsAsynchronously);
        Modes.IsEnabled=Tabs.IsEnabled=other.IsEnabled=SpeakReplies.IsEnabled=false;
        if(home){
            Tabs.IsEnabled=true;
            EnableHomeInput(false);
        }
        Cancel.Visibility=Visibility.Visible;
        button.Content=native?Ui.T("Прервать"):Ui.T("Готово");
        string text;
        try{
            Status.Text=native?Ui.T("Слушаю команду Windows…"):Ui.T("Слушаю до 30 секунд. Сделайте паузу или нажмите «Готово».");
            if(native){
                var command=VoiceEngine.WindowsCommand(locale,cancel.Token);
                if(await Task.WhenAny(command,finishListening.Task)!=command)cancel.Cancel();
                text=await command;
            }else{
                var wave=await VoiceEngine.Record(finishListening.Task,cancel.Token);
                Status.Text=Ui.T("Распознаю речь на этом компьютере…");
                button.IsEnabled=false;
                text=await VoiceEngine.Transcribe(wave,locale,cancel.Token,!dictation);
            }
            cancel.Token.ThrowIfCancellationRequested();
        }
        catch(OperationCanceledException){Status.Text=Ui.T("Голосовой ввод отменён.");return;}
        catch(InvalidOperationException ex){Status.Text=ex.Message;return;}
        catch(Exception){Status.Text=Ui.T("Распознавание недоступно. Проверьте микрофон, доступ к нему и компоненты приложения.");return;}
        finally{
            if(home)EnableHomeInput(true);
            finishListening=null;
            running=null;
            Cancel.Visibility=Visibility.Collapsed;
            button.Content=title;
            button.IsEnabled=Modes.IsEnabled=Tabs.IsEnabled=other.IsEnabled=SpeakReplies.IsEnabled=true;
        }
        if(!IsLoaded)return;
        if(string.IsNullOrWhiteSpace(text)){Status.Text=Ui.T("Не удалось разобрать фразу. Попробуйте ещё раз.");return;}
        if(dictation){
            if(!home)Tabs.SelectedItem=CodeTab;
            if(CodeTask.Text.Trim().Length>0 && MessageBox.Show(this,Ui.T("Новая задача\n\n")+text+Ui.T("\n\nЗаменить предыдущую задачу?"),Ui.T("Диктовка"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){
                Status.Text=Ui.T("Предыдущая задача сохранена.");return;
            }
            if(home){GuidedDictation(text);return;}
            CodeTask.Text=text;
            Status.Text=Ui.T("Задача записана. Проверьте имена и нажмите «Редактор RDP» → «Найти по задаче».");
            Speak(Status.Text);
            return;
        }
        Status.Text=Ui.T("Распознано · ")+text;
        switch(locale.Command(text)){
            case SpokenAction.Check:Tabs.SelectedItem=CodeTab;CheckCode(sender,args);break;
            case SpokenAction.Project:Tabs.SelectedItem=CodeTab;OpenRemote(sender,args);break;
            case SpokenAction.Read:
                string answer=Tabs.SelectedItem==HomeTab?Conclusion.Text:Tabs.SelectedItem!=CodeTab?Result.Text:currentError?.Advice??
                    (WatchPanel.IsVisible?WatchSummary.Text:ReviewText.Text);
                Speak(string.IsNullOrWhiteSpace(answer)?Ui.T("Результата пока нет."):answer,true);break;
            case SpokenAction.Task:Speak(string.IsNullOrWhiteSpace(CodeTask.Text)?Ui.T("Задача не задана."):CodeTask.Text,true);break;
            case SpokenAction.Silent:SpeakReplies.IsChecked=false;Quiet();break;
            case SpokenAction.Help:Status.Text=locale.Help;Speak(locale.Help,true);break;
            default:Status.Text=Ui.T("Команда не распознана. ")+locale.Help;Speak(Ui.T("Команда не распознана."));break;
        }
    }
}
