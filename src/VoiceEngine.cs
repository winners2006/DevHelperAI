using System.IO;
using System.Text.RegularExpressions;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Windows.Media.SpeechRecognition;
using Windows.Media.SpeechSynthesis;
using DesktopVoice = System.Speech.Synthesis.SpeechSynthesizer;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace DeskGuide;

public enum SpokenAction { None,Check,Read,Project,Task,Help,Silent }

internal sealed record VoiceLocale(string Language,string Region,string Help,string DictationPrompt,
    string ChatPrompt,IReadOnlyDictionary<string,SpokenAction> Commands)
{
    internal static readonly VoiceLocale Russian=new("ru","ru-RU",
        "Команды. Проверь код. Открой проект. Прочитай результат. Прочитай задачу. Помощь. Выключи голос.",
        "Задача для программиста. Код проекта и проверка функций.",
        "Разговор с помощником на русском языке. Стоп.",
        new Dictionary<string,SpokenAction>{
            ["проверь код"]=SpokenAction.Check,["проверить код"]=SpokenAction.Check,["проверка кода"]=SpokenAction.Check,
            ["прочитай результат"]=SpokenAction.Read,["озвучь результат"]=SpokenAction.Read,["прочитай ответ"]=SpokenAction.Read,
            ["открой проект"]=SpokenAction.Project,["найди файлы"]=SpokenAction.Project,["открой редактор"]=SpokenAction.Project,
            ["прочитай задачу"]=SpokenAction.Task,["текущая задача"]=SpokenAction.Task,
            ["помощь"]=SpokenAction.Help,["список команд"]=SpokenAction.Help,["тихо"]=SpokenAction.Silent,
            ["выключи голос"]=SpokenAction.Silent
        });
    internal static readonly VoiceLocale English=new("en","en-US",
        "Commands. Check code. Open project. Read result. Read task. Help. Turn off voice.",
        "A software development task. Project code and function checks.",
        "Conversation with an assistant in English. Stop.",
        new Dictionary<string,SpokenAction>{
            ["check code"]=SpokenAction.Check,["check the code"]=SpokenAction.Check,["check my code"]=SpokenAction.Check,
            ["open project"]=SpokenAction.Project,["open the project"]=SpokenAction.Project,["open editor"]=SpokenAction.Project,
            ["read result"]=SpokenAction.Read,["read the result"]=SpokenAction.Read,["read results"]=SpokenAction.Read,
            ["read the results"]=SpokenAction.Read,["read the answer"]=SpokenAction.Read,
            ["read task"]=SpokenAction.Task,["read the task"]=SpokenAction.Task,["read my task"]=SpokenAction.Task,
            ["help"]=SpokenAction.Help,["list commands"]=SpokenAction.Help,
            ["turn off voice"]=SpokenAction.Silent,["mute voice"]=SpokenAction.Silent,["stop speaking"]=SpokenAction.Silent
        });

    internal SpokenAction Command(string text){
        string phrase=Regex.Replace(text.ToLowerInvariant().Trim().TrimEnd('.',',','!','?'),@"\s+"," ");
        return Commands.GetValueOrDefault(phrase);
    }
    internal string? Match(IEnumerable<string> tags){
        string? regional=null;
        foreach(string tag in tags){
            if(tag.Equals(Region,StringComparison.OrdinalIgnoreCase))return tag;
            if(tag.StartsWith(Language+"-",StringComparison.OrdinalIgnoreCase) ||
               tag.Equals(Language,StringComparison.OrdinalIgnoreCase))regional??=tag;
        }
        return regional;
    }
    internal string? NativeLanguage(){
        try{return Match(SpeechRecognizer.SupportedGrammarLanguages.Select(x=>x.LanguageTag));}
        catch{return null;}
    }
}

public static class VoiceEngine
{
    internal static VoiceLocale Current=>Ui.IsEnglish?VoiceLocale.English:VoiceLocale.Russian;
    public static string Help=>Current.Help;
    public static SpokenAction Command(string text)=>Current.Command(text);
    public static bool NativeAvailable()=>Current.NativeLanguage()!=null;
    public static Task<string> WindowsCommand(CancellationToken token)=>WindowsCommand(Current,token);
    internal static async Task<string> WindowsCommand(VoiceLocale locale,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var tag=locale.NativeLanguage()??throw new InvalidOperationException(Ui.T("Словарь Windows недоступен."));
        using var recognizer=new SpeechRecognizer(new Windows.Globalization.Language(tag));
        recognizer.Constraints.Add(new SpeechRecognitionListConstraint(locale.Commands.Keys));
        var compiled=await recognizer.CompileConstraintsAsync().AsTask(token);
        if(compiled.Status!=SpeechRecognitionResultStatus.Success)throw new InvalidOperationException(Ui.T("Словарь Windows недоступен."));
        var answer=await recognizer.RecognizeAsync().AsTask(token);
        return answer.Status==SpeechRecognitionResultStatus.Success &&
            answer.Confidence is SpeechRecognitionConfidence.High or SpeechRecognitionConfidence.Medium?answer.Text:"";
    }

    public static Task<byte[]> Synthesize(string message,CancellationToken token)=>Synthesize(message,Current,token);
    internal static async Task<byte[]> Synthesize(string message,VoiceLocale locale,CancellationToken token){
        token.ThrowIfCancellationRequested();
        string text=message[..Math.Min(1600,message.Length)];
        var voices=SpeechSynthesizer.AllVoices;
        var tag=locale.Match(voices.Select(v=>v.Language));
        if(tag==null)return await DesktopSpeech(text,locale,token);
        using var speech=new SpeechSynthesizer();
        speech.Voice=voices.First(v=>v.Language==tag);
        using var audio=await speech.SynthesizeTextToStreamAsync(text).AsTask(token);
        using var input=audio.AsStreamForRead();
        using var output=new MemoryStream();
        await input.CopyToAsync(output,token);
        return output.ToArray();
    }

    // Windows desktop voices such as Zira may be installed without a matching WinRT voice.
    static Task<byte[]> DesktopSpeech(string text,VoiceLocale locale,CancellationToken token)=>Task.Run(async ()=>{
        using var speech=new DesktopVoice();
        var voices=speech.GetInstalledVoices().Where(v=>v.Enabled).Select(v=>v.VoiceInfo).ToArray();
        var tag=locale.Match(voices.Select(v=>v.Culture.Name));
        if(tag==null)throw new MissingVoice(locale);
        speech.SelectVoice(voices.First(v=>v.Culture.Name==tag).Name);
        using var output=new MemoryStream();
        speech.SetOutputToWaveStream(output);
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        speech.SpeakCompleted+=(_,e)=>{
            if(e.Cancelled)done.TrySetCanceled(token);
            else if(e.Error!=null)done.TrySetException(e.Error);
            else done.TrySetResult();
        };
        token.ThrowIfCancellationRequested();
        speech.SpeakAsync(text);
        using(var registration=token.Register(speech.SpeakAsyncCancelAll))await done.Task;
        token.ThrowIfCancellationRequested();
        speech.SetOutputToNull();
        return output.ToArray();
    },token);

    internal sealed class MissingVoice(VoiceLocale locale):InvalidOperationException(
        locale.Language=="en"?"No English voice found. Add an English speech voice in Windows Settings.":
        "Установите русский голос в параметрах речи Windows.");

    public static async Task<byte[]> Record(Task finish,CancellationToken token,bool continuous=false){
        token.ThrowIfCancellationRequested();
        if(WaveInEvent.DeviceCount<1)throw new InvalidOperationException(Ui.T("Микрофон недоступен. Проверьте устройство и разрешения Windows."));
        using var mic=new WaveInEvent{WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=100};
        using var data=new MemoryStream();
        var ended=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int voiced=0,quiet=0;
        using(var writer=new WaveFileWriter(new NAudio.Utils.IgnoreDisposeStream(data),mic.WaveFormat)){
            mic.DataAvailable+=(_,args)=>{
                if(token.IsCancellationRequested)return;
                writer.Write(args.Buffer,0,args.BytesRecorded);
                double power=0;
                for(int i=0;i<args.BytesRecorded-1;i+=2){
                    double sample=BitConverter.ToInt16(args.Buffer,i);
                    power+=sample*sample;
                }
                if(power>args.BytesRecorded/2d*340*340){voiced++;quiet=0;}
                else quiet++;
                if(voiced>=3 && quiet>=18)mic.StopRecording();
            };
            mic.RecordingStopped+=(_,args)=>{
                if(args.Exception!=null)ended.TrySetException(args.Exception);else ended.TrySetResult();
            };
            mic.StartRecording();
            await Task.WhenAny(finish,ended.Task,Task.Delay(TimeSpan.FromSeconds(30),token));
            if(!ended.Task.IsCompleted)mic.StopRecording();
            await ended.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        token.ThrowIfCancellationRequested();
        if(voiced<2 && continuous)return Array.Empty<byte>();
        if(voiced<2)throw new InvalidOperationException(Ui.T("Не слышно речи. Проверьте микрофон."));
        return data.ToArray();
    }

    public static Task<string> Transcribe(byte[] wav,CancellationToken token,bool commands=false,bool dialogue=false)=>
        Transcribe(wav,Current,token,commands,dialogue);
    internal static Task<string> Transcribe(byte[] wav,VoiceLocale locale,CancellationToken token,bool commands=false,bool dialogue=false)=>Task.Run(async ()=>{
        token.ThrowIfCancellationRequested();
        using var file=new WaveFileReader(new MemoryStream(wav,false));
        ISampleProvider samples=file.ToSampleProvider();
        if(samples.WaveFormat.Channels==2)samples=new StereoToMonoSampleProvider(samples);
        if(samples.WaveFormat.SampleRate!=16000)samples=new WdlResamplingSampleProvider(samples,16000);
        var audio=new List<float>(480000);
        var buffer=new float[4096];
        for(int n;(n=samples.Read(buffer,0,buffer.Length))>0;)audio.AddRange(buffer.Take(n));
        if(audio.Count<2000 || !audio.Any(x=>Math.Abs(x)>.005f))return "";
        audio.AddRange(new float[6400]);
        var dirs=(AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string??"").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries);
        var root=dirs.Prepend(AppContext.BaseDirectory).FirstOrDefault(dir=>File.Exists(Path.Combine(dir,"runtimes","win-x64","whisper.dll")));
        if(root!=null)RuntimeOptions.LibraryPath=Path.Combine(root,"whisper.dll");
        using var model=typeof(VoiceEngine).Assembly.GetManifestResourceStream("DeskGuide.VoiceModel")!;
        var weights=new byte[checked((int)model.Length)];
        await model.ReadExactlyAsync(weights,token);
        using var factory=WhisperFactory.FromBuffer(weights,new WhisperFactoryOptions{UseGpu=false});
        using var processor=factory.CreateBuilder().WithLanguage(locale.Language).WithThreads(Math.Min(4,Environment.ProcessorCount))
            .WithNoContext().WithPrompt(dialogue?locale.ChatPrompt:commands?locale.Help:locale.DictationPrompt).Build();
        List<string> parts=new();
        await foreach(var segment in processor.ProcessAsync(audio.ToArray(),token))parts.Add(segment.Text.Trim());
        token.ThrowIfCancellationRequested();
        return string.Join(" ",parts).Trim();
    },token);
}
