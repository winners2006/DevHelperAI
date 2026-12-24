using DeskGuide;
using System.Windows.Controls;
using System.Windows;
using System.Net.Http;

static class VoiceChecks
{
    public static async Task Run(MainWindow win,Action<bool,string> check){
        check(VoiceEngine.Command("Проверь код.")==SpokenAction.Check,"голосовая проверка");
        check(VoiceEngine.Command("прочитай результат")==SpokenAction.Read,"голосовой ответ");
        foreach(string s in new[]{"подтверждаю","замени код","запусти проект","отправить один раз","не проверь код"})
            check(VoiceEngine.Command(s)==SpokenAction.None,"речь не даёт разрешение · "+s);
        check(win.FindName("SpeakReplies") is CheckBox && win.FindName("Dictate") is Button,"голосовые элементы управления");
        var bytes=await VoiceEngine.Synthesize("Проверь код.",default);
        check(bytes.Length>10000 && bytes[0]=='R',"русская речь Windows в памяти");
        try{await VoiceEngine.Transcribe(bytes,new CancellationToken(true));throw new Exception();}
        catch(OperationCanceledException){check(true,"отмена распознавания");}
        string command=await VoiceEngine.Transcribe(bytes,default,true);
        Console.WriteLine("Тестовая команда · "+command);
        check(VoiceEngine.Command(command)==SpokenAction.Check,"распознавание русской команды Whisper");
        var stop=await VoiceEngine.Transcribe(await VoiceEngine.Synthesize("Стоп.",default),default,dialogue:true);
        check(Dialogue.Stop(stop),"локальное распознавание завершения беседы · "+stop);
        var instruction=await VoiceEngine.Synthesize("Исправить расчёт скидки в корзине покупателя.",default);
        var text=await VoiceEngine.Transcribe(instruction,default);
        Console.WriteLine("Тестовая задача · "+text);
        check(text.Contains("скид",StringComparison.OrdinalIgnoreCase)&&text.Contains("корзин",StringComparison.OrdinalIgnoreCase),"русская диктовка без облака");
        void Switch(RadioButton button)=>button.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
        var commands=new[]{
            ("Проверь код","Check code",SpokenAction.Check),
            ("Открой проект","Open project",SpokenAction.Project),
            ("Прочитай результат","Read result",SpokenAction.Read),
            ("Прочитай задачу","Read task",SpokenAction.Task),
            ("Помощь","Help",SpokenAction.Help),
            ("Выключи голос","Turn off voice",SpokenAction.Silent)
        };
        foreach(var (ru,en,action) in commands)
            check(VoiceEngine.Command(ru)==action && VoiceEngine.Command(en)==SpokenAction.None,"Речь · RU · "+ru);
        Switch(win.English);
        try{
            check(VoiceEngine.Current==VoiceLocale.English && VoiceEngine.Help.Contains("Open project"),"Речь · английский профиль");
            foreach(var (ru,en,action) in commands)
                check(VoiceEngine.Command(en.ToUpperInvariant()+"!")==action && VoiceEngine.Command(ru)==SpokenAction.None,
                    "Речь · EN · "+en);
            foreach(var phrase in new[]{"do not check code","approve","confirm","send once","run project","replace code","open project and run"})
                check(VoiceEngine.Command(phrase)==SpokenAction.None,"Речь · отказ · "+phrase);
            check(VoiceEngine.Current.Match(["ru-RU","en-GB","en-US"])=="en-US" &&
                VoiceEngine.Current.Match(["ru-RU","en-GB"])=="en-GB" && VoiceEngine.Current.Match(["ru-RU"])==null,
                "Речь · предпочтительный регион, запасной регион и отсутствие английского голоса");
            check(!Dialogue.Stop("add a stop button") && Dialogue.Stop("Stop!"),"Речь · отдельная стоп-фраза");
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var token=deadline.Token;
            var audio=await VoiceEngine.Synthesize("Check code.",token);
            check(audio.Length>10000 && audio[0]=='R',"Речь · английский синтез Windows в памяти");
            string recognized=await VoiceEngine.Transcribe(audio,token,commands:true);
            check(VoiceEngine.Command(recognized)==SpokenAction.Check,"Речь · английская команда Whisper · "+recognized);
            var dictation=await VoiceEngine.Transcribe(await VoiceEngine.Synthesize(
                "Find the discount calculation in the shopping cart.",token),token);
            check(dictation.Contains("discount",StringComparison.OrdinalIgnoreCase) &&
                dictation.Contains("cart",StringComparison.OrdinalIgnoreCase),"Речь · английская диктовка · "+dictation);
            var end=await VoiceEngine.Transcribe(await VoiceEngine.Synthesize("Stop.",token),token,dialogue:true);
            check(Dialogue.Stop(end),"Речь · завершение английской беседы · "+end);
            var stub=new Stub{Reply="Check the discount calculation."};
            using var http=new HttpClient(stub);
            var chat=new Dialogue();
            var settings=new Options{Mode=Mode.Cloud,UiLanguage="en"};
            var replies=new Queue<string>([dictation,end]);
            int spoken=0;
            await Dialogue.Loop(t=>Task.FromResult(replies.Dequeue()),
                (q,t)=>chat.Ask(settings,q,"","test",_=>true,t,http),
                async (answer,t)=>{
                    var wav=await VoiceEngine.Synthesize(answer,t);
                    if(wav.Length>10000 && answer==stub.Reply)spoken++;
                },token);
            check(spoken==1 && stub.Count==1 && stub.Payload.Contains("concise English"),
                "Речь · ответ на английском и остановка до следующей отправки");
            try{await VoiceEngine.Synthesize("Stop.",new CancellationToken(true));throw new Exception("нет отмены");}
            catch(OperationCanceledException){check(true,"Речь · отмена синтеза");}
        }
        finally{Switch(win.Russian);}
        check(VoiceEngine.Command("Проверь код")==SpokenAction.Check && VoiceEngine.Help.Contains("Помощь"),
            "Речь · возврат русских команд");
    }
}
