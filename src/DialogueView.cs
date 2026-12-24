using System.IO;
using System.Windows;
using System.Windows.Input;
using NAudio.Wave;

namespace DeskGuide;

public partial class MainWindow
{
    readonly Dialogue chat=new();
    CancellationTokenSource? conversation;
    string lastProject="";
    internal Options ReadModel(){
        if(options.Mode==Mode.Economy)throw new ArgumentException(Ui.T("Для ответов ИИ выберите Ollama, облако или свой сервер вверху справа."));
        ReadConnection();
        Providers.Prepare(options,"");
        return options with{};
    }
    void ClearDialogue(object sender,RoutedEventArgs e){
        if(running!=null)return;
        chat.Clear();
        ChatLog.Clear();
        Question.IsUndoEnabled=false;
        Question.Clear();
        Question.IsUndoEnabled=true;
        IncludeTask.IsChecked=false;
        ChatHint.Visibility=Visibility.Visible;
        LiveState.Text=Ui.T("История очищена. Микрофон выключен.");
    }
    void QuestionKey(object sender,KeyEventArgs e){
        if(e.Key==Key.Enter && running==null){e.Handled=true;StartDialogue(SendChat,e);}
    }
    static async Task PlayResponse(string answer,VoiceLocale locale,CancellationToken token){
        for(int offset=0;offset<answer.Length;){
            var size=Math.Min(1550,answer.Length-offset);
            if(offset+size<answer.Length){
                int space=answer.LastIndexOf(' ',offset+size-1,size);
                if(space>offset)size=space-offset+1;
            }
            var bytes=await VoiceEngine.Synthesize(answer.Substring(offset,size),locale,token);
            offset+=size;
            using var buffer=new MemoryStream(bytes,false);
            using var reader=new WaveFileReader(buffer);
            using var sound=new WaveOutEvent();
            var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            sound.PlaybackStopped+=(_,e)=>{
                if(e.Exception!=null)done.TrySetException(e.Exception);
                else done.TrySetResult();
            };
            sound.Init(reader);
            token.ThrowIfCancellationRequested();
            sound.Play();
            using var registration=token.Register(sound.Stop);
            await done.Task.WaitAsync(token);
        }
    }
    async void StartDialogue(object sender,RoutedEventArgs e){
        if(conversation!=null){conversation.Cancel();return;}
        if(running!=null)return;
        var locale=VoiceEngine.Current;
        bool voice=sender==Live;
        var text=Question.Text.Trim();
        if(!voice && text.Length==0){Question.Focus();return;}
        using var cancel=new CancellationTokenSource();
        running=conversation=cancel;
        EndWatch();
        Quiet();
        Modes.IsEnabled=VoiceCommand.IsEnabled=Dictate.IsEnabled=SpeakReplies.IsEnabled=false;
        ClearChat.IsEnabled=SendChat.IsEnabled=IncludeTask.IsEnabled=Question.IsEnabled=false;
        Live.Content=Ui.T("Остановить");
        bool declined=false;
        try{
            var model=ReadModel();
            string context=IncludeTask.IsChecked==true?CodeTask.Text+"\n"+lastProject:"";
            async Task<string> Listen(CancellationToken token){
                LiveState.Text=Ui.T("Слушаю… После фразы сделайте паузу. Для завершения скажите «Стоп».");
                var audio=await VoiceEngine.Record(Task.Delay(Timeout.Infinite),token,true);
                if(audio.Length==0)return "";
                LiveState.Text=Ui.T("Распознаю речь на этом компьютере…");
                return await VoiceEngine.Transcribe(audio,locale,token,dialogue:true);
            }
            void Add(string message){
                ChatHint.Visibility=Visibility.Collapsed;
                ChatLog.AppendText(message+"\n\n");
                ChatLog.ScrollToEnd();
            }
            async Task<string?> Reply(string q,CancellationToken token){
                Add(Ui.T("Вы   ·   ")+q);
                LiveState.Text=Ui.T("Готовлю ответ. Микрофон выключен.");
                var answer=await chat.Ask(model,q,context,Token.Password,Approve,token);
                if(answer==null){declined=true;Add(Ui.T("Отправка отменена."));}
                else Add("DeskGuide   ·   "+answer);
                return answer;
            }
            async Task Say(string answer,CancellationToken token){
                LiveState.Text=Ui.T("Отвечаю. Когда закончу, снова включу микрофон.");
                await PlayResponse(answer,locale,token);
            }
            if(voice)await Dialogue.Loop(Listen,Reply,Say,cancel.Token);
            else if(await Reply(text,cancel.Token) is {} answer){
                Question.Clear();
                if(SpeakReplies.IsChecked==true)await PlayResponse(answer,locale,cancel.Token);
            }
            LiveState.Text=(declined?Ui.T("Отправка отменена. "):voice?Ui.T("Разговор завершён. "):"")+Ui.T("Микрофон выключен.");
        }
        catch(OperationCanceledException){LiveState.Text=Ui.T("Остановлено. Микрофон выключен.");}
        catch(Exception ex) when(ex is InvalidOperationException or ArgumentException){LiveState.Text=ex.Message+Ui.T(" Микрофон выключен.");}
        catch(Exception){LiveState.Text=Ui.T("Разговор прерван. Проверьте модель, подключение и звуковые устройства. Микрофон выключен.");}
        finally{
            running=conversation=null;
            Modes.IsEnabled=VoiceCommand.IsEnabled=Dictate.IsEnabled=SpeakReplies.IsEnabled=true;
            ClearChat.IsEnabled=SendChat.IsEnabled=IncludeTask.IsEnabled=Question.IsEnabled=true;
            Live.Content=Ui.T("Начать разговор");
            if(!voice && Tabs.SelectedItem==DialogueTab)Question.Focus();
        }
    }
}
