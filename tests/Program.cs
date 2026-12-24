using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskGuide;

class Stub : HttpMessageHandler {
    public int Count;
    public string Url="", Payload="", Auth="";
    public bool Reject;
    public string? Reply;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg,CancellationToken token)
    {
        Count++;Url=msg.RequestUri!.AbsoluteUri;
        Payload=await msg.Content!.ReadAsStringAsync(token);
        Auth=msg.Headers.Authorization?.Parameter??"";
        var message=new {content=Reply??JsonSerializer.Serialize(new {kind="summary",reason="факт",body="Тест"})};
        return new HttpResponseMessage(Reject?HttpStatusCode.Redirect:HttpStatusCode.OK){
            Content=new StringContent(Url.EndsWith("/api/chat")?JsonSerializer.Serialize(new {message}):JsonSerializer.Serialize(new {choices=new[]{new {message}}}))};
    }
}

class Program {
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK · "+name);}
    static readonly string temp=Path.Combine(Path.GetTempPath(),"DeskGuideTests-"+Guid.NewGuid());
    [STAThread] static int Main(string[] args){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        int code=1;
        app.Startup+=async (_,_)=>{
          try{
            await Run(args);code=0;
          } catch(Exception e){Console.Error.WriteLine(e);}
          finally{
            if(Directory.Exists(temp))Directory.Delete(temp,true);
            app.Shutdown();
          }
        };
        app.Run();return code;
    }
    static async Task Run(string[] args){
        var st=new Storage(temp);
        var options=st.Load();
        var p=new Profile("Менеджер","Сроки","Кратко");
        var summary=Rules.Evaluate("Сегодня было открытие музея.",new());
        Check(summary.Kind=="summary","сводка");
        Check(Rules.Evaluate("Подготовить план.\nДо пятницы отправить отчёт.",p).Body.StartsWith("☐ До"),"приоритет сроков");
        Check(Rules.Evaluate("Сумма\tНДС\n100\t#ДЕЛ/0!\n200\t\n200\t",p).Body.Contains("ошибка"),"проверка Excel");
        Check(Rules.Evaluate("Имя\tСумма\nА\t\nА\t",new()).Body.Contains("повтор"),"дубликат");
        Check(st.SaveDraft(summary)!=st.SaveDraft(summary)&&Directory.GetFiles(st.Folder).Length==2,"отдельные черновики");
        options.User=p;st.Save(options);
        Check(st.Load().User==p,"профиль");
        var stub=new Stub(); using var http=new HttpClient(stub);
        Task<Draft?> Send(Func<Providers.Request,bool> confirm)=>Providers.Analyze(options,"проба","demo",confirm,default,http);
        options.Mode=Mode.Server;options.ServerUrl="https://test.invalid/v1";options.ServerModel="model";
        Check(await Send(_=>false)==null && stub.Count==0,"отказ от отправки");
        string preview="";
        Check((await Send(r=>{preview=r.Json;return true;}))?.Body=="Тест" && stub.Count==1 && stub.Auth=="demo" &&
            preview==stub.Payload && preview.Contains("Менеджер") && !preview.Contains("demo") && stub.Url=="https://test.invalid/v1/chat/completions","адрес, просмотр и запрос идентичны");
        options.Mode=Mode.Cloud;await Send(_=>true);
        Check(stub.Count==2&&stub.Url.Contains("api.openai.com"),"маршрут облака");
        options.Mode=Mode.Ollama;await Send(_=>throw new Exception());
        Check(stub.Auth==""&&stub.Url=="http://127.0.0.1:11434/api/chat"&&stub.Payload.Contains("\"keep_alive\": 0"),"локальная модель, без ключа");
        options.Mode=Mode.Server;stub.Reject=true;
        try {await Send(_=>true);throw new Exception();} catch(InvalidOperationException){Check(stub.Count==4,"отклонение перенаправлений");}
        foreach(var url in new[]{"http://test.invalid/v1","https://secret@a.invalid","https://a.invalid?key=s"}){
            try {Providers.Endpoint(Mode.Server,url); throw new Exception();} catch(ArgumentException){}
        }
        Check(true,"недопустимые адреса");
        await InterfaceChecks.Run(temp,Check,args.FirstOrDefault());
        var win=new MainWindow(temp){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000};
        win.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        T Find<T>(string name) => (T)win.FindName(name);
        var modes=Find<ComboBox>("Modes");
        var tabs=Find<TabControl>("Tabs");
        var token=Find<PasswordBox>("Token");
        var address=Find<TextBox>("Address");
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Render(string file){
          if(args.Length==0)return;
          win.UpdateLayout();
          var bmp=new RenderTargetBitmap((int)win.ActualWidth,(int)win.ActualHeight,96,96,PixelFormats.Pbgra32);
          bmp.Render(win);
          var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
          using var output=File.Create(Path.Combine(args[0],file+".png"));encoder.Save(output);
        }
        await GuidedChecks.Run(win,temp,Check,Render);
        tabs.SelectedIndex=0;
        Find<TextBox>("Input").Text="Подготовить отчёт до пятницы.";
        Click("Run");
        Check(Find<TextBlock>("Heading").Text=="Список задач"&&Directory.GetFiles(st.Folder).Length==3,"локальный анализ из интерфейса");
        Render("desk");
        modes.SelectedIndex=3;tabs.SelectedIndex=1;
        address.Text="https://demo.invalid/v1";token.Password="example-secret";
        Find<TextBox>("Model").Text="qwen";Click("SaveLink");
        Check(!File.ReadAllText(Path.Combine(temp,"settings.json")).Contains("example-secret"),"ключ не сохранён");
        Render("server");
        address.Text="https://other.invalid/v1";
        Check(token.Password=="","сброс ключа при изменении адреса");
        modes.SelectedIndex=2;
        Check(token.Password==""&&address.Text==options.CloudUrl,"раздельные подключения");
        await CloudChecks.Run(win,temp,Check,Render);
        Check(token.Password=="example-secret"&&address.Text=="https://demo.invalid/v1","возврат к сохранённому адресу");
        using var listener=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);
        listener.Start();
        var port=((IPEndPoint)listener.LocalEndpoint).Port;
        address.Text=$"http://127.0.0.1:{port}/v1";
        Click("SaveLink");
        tabs.SelectedIndex=0;
        void Dismiss(bool accept){
            Application.Current.Dispatcher.InvokeAsync(()=>{
                var dialog=win.OwnedWindows.OfType<Window>().Single();
                var panel=(DockPanel)dialog.Content;
                var buttons=panel.Children.OfType<StackPanel>().Single().Children.OfType<Button>();
                if(accept) buttons.Single(b=>b.Name=="ConfirmOnce").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else dialog.DialogResult=false;
            }, DispatcherPriority.ApplicationIdle);
        }
        Dismiss(false);
        Click("Run");
        Check(!listener.Pending()&&Find<TextBlock>("Status").Text.Contains("отменена"),"отказ через окно просмотра");
        using var deadline=new CancellationTokenSource(6500);
        var ct=deadline.Token;
        async Task Serve(string content,Func<string,bool> expected){
        using(var connection=await listener.AcceptTcpClientAsync(ct)){
            using var network=connection.GetStream();
            var bytes=new List<byte>();
            byte[] buffer=new byte[4096];
            string headers;
            int end;
            do{
                int n=await network.ReadAsync(buffer,ct);
                if(n==0) throw new EndOfStreamException();
                bytes.AddRange(buffer.Take(n));
                headers=System.Text.Encoding.ASCII.GetString(bytes.ToArray());
                end=headers.IndexOf("\r\n\r\n",StringComparison.Ordinal);
            }while(end<0);
            var length=int.Parse(headers[..end].Split("\r\n").Single(l=>l.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase)).Split(':')[1]);
            while(bytes.Count<end+4+length) {
                int n=await network.ReadAsync(buffer,ct); if(n==0) throw new EndOfStreamException();
                bytes.AddRange(buffer.Take(n));
            }
            Check(headers.StartsWith("POST /v1/chat/completions ") && !headers.Contains("example-secret") &&
              expected(System.Text.Encoding.UTF8.GetString(bytes.ToArray())),"получен запрос на тестовом HTTP-сервере");
            var answer=JsonSerializer.Serialize(new {choices=new[]{new{message=new{content}}}});
            await network.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {answer.Length}\r\nConnection: close\r\n\r\n{answer}"),ct);
        }
        while(!tabs.IsEnabled) await Task.Delay(50,ct);
        }
        Dismiss(true);
        Click("Run");
        await Serve(JsonSerializer.Serialize(new {kind="tasks",reason="Тест",body="Черновик сервера"}),body=>body.Contains("Подготовить отчёт"));
        Check(Find<TextBox>("Result").Text=="Черновик сервера" && Directory.GetFiles(st.Folder).Length==4,"ответ сервера сохранён после подтверждения");
        tabs.SelectedIndex=2;
        Find<TextBox>("Job").Text="Аудитор"; Render("profile");
        Check(Find<TextBox>("Habits").Text==p.Habits,"загрузка профиля");
        Click("ResetUser");Check(st.Load().User==new Profile(),"сброс профиля");
        tabs.SelectedItem=Find<TabItem>("CodeTab");
        var source=Find<TextBox>("SourceCode");
        source.Text="def add(x):\r\n    return x\r\n";
        Find<TextBox>("CodeTask").Text="Добавь единицу";
        source.Select(source.Text.IndexOf("return"),8);
        Dismiss(false);
        Click("AskCode");
        Check(!listener.Pending() && Find<TextBlock>("Status").Text.Contains("отменена"),"отмена отправки через редактор кода");
        Dismiss(true);
        Click("AskCode");
        await Serve(JsonSerializer.Serialize(new {before="return x",after="return x + 1"}),body=>body.Contains("return x")&&!body.Contains("def add"));
        Check(Find<Button>("AcceptFix").IsEnabled && !source.Text.Contains("+ 1"),"предпросмотр выделения до принятия");
        Click("AcceptFix");
        Check(source.Text=="def add(x):\r\n    return x + 1\r\n","правка в окружении исходника");
        Click("UndoFix");
        deadline.CancelAfter(15000);
        win.ObserveText("app.py - VS Code\ndef add(x):\n    return x");
        win.ObserveText("TypeError: expected int");
        Check(!listener.Pending() && source.Text.Contains("return x") && !source.Text.Contains("expected int"),"наблюдение не отправляет запрос и не меняет код");
        Dismiss(false);
        Click("AskCode");
        Check(!listener.Pending(),"отмена отправки диагностики");
        Dismiss(true);
        Click("AskCode");
        await Serve(JsonSerializer.Serialize(new {before="return x",after="return int(x)"}),body=>body.Contains("TypeError")&&body.Contains("Добавь единицу")&&body.Contains("def add"));
        Check(Find<Button>("AcceptFix").IsEnabled && !source.Text.Contains("int(x)"),"исправление диагностики требует принятия");
        Click("AcceptFix");Click("UndoFix");
        Check(!source.Text.Contains("int(x)"),"отмена исправления диагностики");
        Click("ForgetTask");
        await CodeChecks.Run(win,temp,Check,Render);
        await WatchChecks.Run(win,temp,Check,Render);
        await RemoteChecks.Run(win,Check,args.FirstOrDefault());
        await ProjectChecks.Run(win,Check,args.FirstOrDefault());
        await ConfiguratorChecks.Run(win,Check,args.FirstOrDefault());
        await DialogueChecks.Run(Check);
        tabs.SelectedItem=Find<TabItem>("DialogueTab");Render("dialogue");tabs.SelectedIndex=3;
        await VoiceChecks.Run(win,Check);
        win.Close();
        var test=new Window{WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false,ShowActivated=false,
            Left=-8000,Top=-8000,Width=760,Height=250,Background=Brushes.White,Title="DeskGuide OCR",
            Content=new TextBlock{FontSize=32,Margin=new Thickness(40),Text="Подготовить отчёт 12345"}};
        test.Show();
        await Task.Delay(450);
        var text=await Capture.Extract(new WindowInteropHelper(test).Handle,default);
        Console.WriteLine(text);
        Check(text.Contains("12345")&&text.Contains("Подготовить"),"захват и распознавание тестового окна");
        var testHandle=new WindowInteropHelper(test).Handle;
        Check(!Capture.Active(testHandle,(uint)Environment.ProcessId+1),"отказ при несовпадении процесса");
        try{
            await Capture.Extract(testHandle,default,()=>false);
            throw new Exception("Прочитано чужое окно");
        }catch(OperationCanceledException){Check(true,"контроль окна до захвата");}
        byte[]? signature=null;
        await Capture.Extract(testHandle,default,()=>true,Lang.Auto,bytes=>{signature=bytes;return false;});
        var duplicate=await Capture.Extract(testHandle,default,()=>true,Lang.Auto,bytes=>bytes.SequenceEqual(signature!));
        Check(duplicate=="","одинаковый кадр пропускает распознавание");
        var synthetic=new WatchAnalysis();
        Lang screenLang=Lang.Auto;
        async Task<WatchReport> ReadTest(string sample){
            ((TextBlock)test.Content).Text=sample;
            await Task.Delay(350);
            string result=await Capture.Extract(new WindowInteropHelper(test).Handle,default,()=>true,screenLang);
            Console.WriteLine(result);
            return synthetic.Analyze(result,Lang.Auto);
        }
        var initial=await ReadTest("main.py\ndef total(price, count):\n    return price * qty");
        screenLang=initial.Language;
        var crash=await ReadTest("NameError: name 'qty' is not defined");
        Check(initial.Language==Lang.Python && crash.Error!=null && crash.Context.Contains("total"),"анализ смены кода и ошибки в тестовом окне");
        test.Close();
    }
}
