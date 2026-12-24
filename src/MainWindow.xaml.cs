using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Input;

namespace DeskGuide;

public partial class MainWindow : Window
{
    internal ModuleHistory Versions {get;}
    readonly Storage store;
    readonly Options options;
    readonly ConnectionKeys keys;
    bool keyEdited;
    CancellationTokenSource? running;
    nint handle;
    bool filling;
    public MainWindow() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskGuide")) {}
    public MainWindow(string directory)
    {
        store=new(directory);
        keys=new(directory);
        Versions=new(directory);
        InitializeComponent();
        try { options=store.Load(); }
        catch {options=new(); Status.Text=Ui.T("Не удалось прочитать профиль. Включены стандартные настройки.");}
        InitLanguage();
        CodeLang.SelectedIndex=0;
        InitMemory(directory);
        InitGuided();
        Tabs.SelectionChanged+=(_,e)=>{if(e.OriginalSource==Tabs && Tabs.SelectedItem!=CodeTab)EndWatch();};
        Tabs.SelectionChanged+=(_,e)=>{if(e.OriginalSource==Tabs && Tabs.SelectedItem!=DialogueTab)conversation?.Cancel();};
        FillProfile();
        CloudPicker.ItemsSource=CloudPreset.All;
        Token.PasswordChanged+=(_,_)=>keyEdited=true;
        Modes.SelectedIndex=(int)options.Mode;
        SourceInitialized+=(_,_)=>{
            handle=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook(WindowMessage);
            SetupCaptureKeys();
        };
        Closed+=(_,_)=>{Quiet();EndWatch();FlushGoal();running?.Cancel();Capture.UnregisterHotKey(handle,Capture.WatchKey); Capture.UnregisterHotKey(handle,Capture.Hotkey);};
    }
    nint WindowMessage(nint h,int msg,nint wp,nint lp,ref bool handled)
    {
        if(OwnedWindows.Count>0)return 0;
        if(msg==0x0312 && wp==Capture.WatchKey){
            handled=true;
            if(watch!=null)EndWatch();
            else if(running==null && IsEnabled && Tabs.SelectedItem==CodeTab)
                BeginWatch(Capture.GetForegroundWindow());
        }
        if(msg==0x0312 && wp==Capture.Hotkey){
            handled=true;
            var target=Capture.GetForegroundWindow();
            if(target!=handle && target!=0 && running==null && IsEnabled)
                Dispatcher.InvokeAsync(()=>Start(target));
        }
        return 0;
    }
    internal bool CanAutoCorrect=>options.Mode!=Mode.Economy && !string.IsNullOrWhiteSpace(CodeTask.Text);
    internal RemoteCopy? LastRemote{get;private set;}
    async void OpenRemote(object sender,RoutedEventArgs args){
        if(running!=null)return;
        EndWatch();
        var dialog=new RdpDialog(this,SourceCode.Text,EditorLanguage);
        dialog.ShowDialog();
        LastRemote=dialog.Copy;
        if(dialog.ProjectReport!=null)lastProject=dialog.ProjectReport;
        if(dialog.Import!=null){
            EditorContext.Clear();
            ResetAnalysis();
            SourceCode.Text=dialog.Import;
            Status.Text=Ui.T("Текст из RDP загружен. Опишите задачу или проверьте синтаксис.");
        }
        if(dialog.Import!=null && dialog.Copy?.Document is ProjectNode node){
            CodeLang.SelectedIndex=(int)CodeLanguage.Detect("",node.Name);
            LastRemote=dialog.Copy;
            EditorContext.Text=dialog.Copy.Report??node.Path;
            var line=dialog.Found?.Row??0;
            if(line>0 && line<=SourceCode.LineCount)SourceCode.ScrollToLine(line-1);
            Status.Text=Ui.T("Выбран ")+node.Path+(line>0?Ui.T(" · строка ")+line:"")+Ui.T(". Проверьте место правки.");
            Speak(Status.Text);
            if(dialog.Found!=null && CanAutoCorrect)await RequestChange(true);
        }
        if(dialog.Launched && LastRemote!=null){
            var target=LastRemote.Target;
            if(!target.Matches()){
                Status.Text=Ui.T("Команда отправлена. Окно изменилось, проверьте результат вручную.");
                return;
            }
            EditorContext.Clear();
            Status.Text=Ui.T("Команда отправлена. Следите за выводом в выбранном окне RDP.");
            Speak(Status.Text);
            BeginWatch(target.Handle,new RunDiagnostics(dialog.Baseline!,dialog.AskAfterRun?SourceCode.Text:null),target);
        }
    }
    void Persist(string note)
    {
        try {store.Save(options); Status.Text=note;}
        catch {Status.Text=Ui.T("Изменения действуют до выхода. Не удалось записать настройки.");}
    }
    void FillProfile(){
        Job.Text=options.User.Job; Habits.Text=options.User.Habits; Preferences.Text=options.User.Preferences;
    }
    void SaveProfile(object s,RoutedEventArgs e){
        options.User=new(Job.Text.Trim(),Habits.Text.Trim(),Preferences.Text.Trim());
        Persist(Ui.T("Профиль сохранён."));
    }
    void ResetProfile(object s,RoutedEventArgs e){
        options.User=new(); FillProfile(); Persist(Ui.T("Профиль сброшен."));
    }
    void AddressChanged(object s,TextChangedEventArgs e){
        if(filling || Token==null)return;
        Token.Clear();
        KeyInfo.Text=Ui.T("Для этого адреса будет использован отдельный ключ.");
    }
    void AddressReady(object sender,KeyboardFocusChangedEventArgs e){
        if(!filling && !Address.IsReadOnly && Token.Password.Length==0)RestoreKey();
    }
    void RestoreKey(){
        Token.Clear();
        keyEdited=false;
        if(options.Mode is not (Mode.Cloud or Mode.Server))return;
        KeyInfo.Text=Ui.T("При сохранении или использовании ключ шифруется для вашей учётной записи Windows.");
        if(string.IsNullOrWhiteSpace(Address.Text))return;
        try{
            Token.Password=keys.Read(options.Mode,Address.Text.Trim());
            keyEdited=false;
            if(Token.Password.Length>0)KeyInfo.Text=Ui.T("Загружен сохранённый ключ для этого адреса.");
        }catch(ArgumentException){}
        catch{KeyInfo.Text=Ui.T("Не удалось прочитать сохранённый ключ. Введите его заново.");}
    }
    void ForgetKey(object sender,RoutedEventArgs e){
        try{
            keys.Remove(options.Mode,Address.Text.Trim());
            Token.Clear();
            keyEdited=false;
            Status.Text=KeyInfo.Text=Ui.T("Ключ для этого адреса удалён.");
        }catch(ArgumentException ex){Status.Text=ex.Message;}
        catch{Status.Text=Ui.T("Не удалось удалить ключ. Проверьте доступ к профилю Windows.");}
    }
    void RememberKey(Mode mode,string address,bool saving){
        if(!keyEdited && !saving)return;
        try{
            var key=Token.Password.Trim();
            if(key.Length>0){
                keys.Save(mode,address,key);
                keyEdited=false;
                KeyInfo.Text=Ui.T("Ключ сохранён с шифрованием Windows для этого адреса.");
            }else if(saving){
                keys.Remove(mode,address);
                keyEdited=false;
                KeyInfo.Text=Ui.T("Подключение без сохранённого ключа.");
            }
        }catch{throw new ArgumentException(Ui.T("Не удалось сохранить ключ для этого адреса. Проверьте доступ к профилю Windows."));}
    }
    void CloudChanged(object s,SelectionChangedEventArgs e){
        if(filling || options.Mode!=Mode.Cloud || CloudPicker.SelectedItem is not CloudPreset preset)return;
        Token.Clear();
        Address.IsReadOnly=preset!=CloudPreset.Custom;
        Address.Text=preset.Address;
        Model.Text=preset.Model;
        RestoreKey();
        Status.Text=Token.Password.Length>0?Ui.T("Загружен ключ для «")+preset.Label+"».":preset==CloudPreset.Custom
            ?Ui.T("Укажите HTTPS-адрес API Chat Completions, модель и ключ.")
            :Ui.T("Введите ключ API для «")+preset.Label+Ui.T("» и сохраните подключение.");
    }
    void ModeChanged(object s, SelectionChangedEventArgs e){
        if(Modes.SelectedIndex<0 || ConnectionName==null) return;
        var mode=(Mode)Modes.SelectedIndex;
        bool changed=mode!=options.Mode;
        options.Mode=mode;
        filling=true;
        bool local=mode==Mode.Ollama;
        bool external=mode==Mode.Cloud || mode==Mode.Server;
        ConnectionFields.Visibility=mode==Mode.Economy?Visibility.Collapsed:Visibility.Visible;
        TokenArea.Visibility=external?Visibility.Visible:Visibility.Collapsed;
        CloudArea.Visibility=mode==Mode.Cloud?Visibility.Visible:Visibility.Collapsed;
        CloudPicker.SelectedItem=mode==Mode.Cloud?CloudPreset.Match(options.CloudUrl):null;
        Address.IsReadOnly=local || (mode==Mode.Cloud && CloudPicker.SelectedItem is CloudPreset active && active!=CloudPreset.Custom);
        Address.Text=local?"http://127.0.0.1:11434":mode==Mode.Cloud?options.CloudUrl:options.ServerUrl;
        Model.Text=local?options.LocalModel:mode==Mode.Cloud?options.CloudModel:options.ServerModel;
        RestoreKey();
        ConnectionName.Text=((ComboBoxItem)Modes.SelectedItem).Content.ToString();
        ModeLabel.Text=ConnectionName.Text;
        ((RadioButton)ConnectionOptions.Children[(int)mode]).IsChecked=true;
        ConnectionHelp.Text=mode switch{
            Mode.Economy=>Ui.T("Работает сразу, без сети и модели. Выберите Ollama, облако или свой сервер. Правила учитывают профессию, приоритет сроков и слова «кратко» или «подробно» в профиле."),
            Mode.Ollama=>Ui.T("Для локальной обработки нужна запущенная Ollama и скачанная модель. После ответа агент запрашивает выгрузку модели из памяти. Для первого запуска подойдёт qwen3.5:0.8b."),
            Mode.Cloud=>Ui.T("Выберите сервис и введите свой ключ API. Модель можно изменить. Ключ хранится отдельно для каждого адреса."),
            _=>Ui.T("Укажите совместимый с OpenAI адрес, например https://ai.example.org/v1. Для сервера на этом ПК допустим http://127.0.0.1:1234/v1. Если авторизация отключена, оставьте ключ пустым.")};
        Run.Content=external?Ui.T("Просмотреть запрос"):Ui.T("Анализировать");
        SourceNote.Text=external?Ui.T("Удалите лишнее перед просмотром запроса."):Ui.T("Можно вставить текст или диапазон из Excel.");
        filling=false;
        if(changed) Persist(Ui.T("Выбрано подключение «")+ConnectionName.Text+Ui.T("». Параметры меняются на вкладке «Подключения»."));
    }
    void SaveConnection(object s,RoutedEventArgs e){
        try {ReadConnection(true); Persist(Ui.T("Подключение сохранено."));}
        catch(ArgumentException ex){Status.Text=ex.Message;}
    }
    void ReadConnection(bool saving=false){
        var mode=options.Mode;
        if(mode==Mode.Economy) return;
        var model=Model.Text.Trim();
        if(model.Length==0) throw new ArgumentException(Ui.T("Укажите название модели."));
        if(mode==Mode.Ollama){options.LocalModel=model;return;}
        var addr=Address.Text.Trim();
        Providers.Endpoint(mode,addr);
        RememberKey(mode,addr,saving);
        bool changed=mode==Mode.Cloud?options.CloudUrl!=addr || options.CloudModel!=model:options.ServerUrl!=addr || options.ServerModel!=model;
        if(mode==Mode.Cloud){options.CloudUrl=addr;options.CloudModel=model;}
        else {options.ServerUrl=addr;options.ServerModel=model;}
        if(changed && !saving)Persist(Ui.T("Подключение сохранено."));
    }
    void SourceChanged(object s,TextChangedEventArgs e){
        if(Result==null) return;
        Heading.Text=Ui.T("Черновик"); Reason.ToolTip=null;Reason.Text=Ui.T("Здесь появится сводка, список задач или проверка.");
        Result.Clear(); Copy.IsEnabled=false;
    }
    void Example(object s,RoutedEventArgs e){
        Input.Text=Ui.T("Встреча по итогам недели\nДо пятницы подготовить отчёт по продажам.\nСогласовать с отделом закупок объём поставки.\nЗавтра отправить команде план на январь.");
        Status.Text=Ui.T("Демонстрационные данные. Нажмите кнопку под текстом.");
    }
    void Clear(object s,RoutedEventArgs e){
        Input.Clear(); SourceChanged(s,null!); Status.Text=Ui.T("Область очищена. Сохранённые файлы остались в папке черновиков.");
    }
    void CopyResult(object s,RoutedEventArgs e){
        try {
            var safe=string.Join("\r\n",Result.Text.Replace("\r","").Split('\n').Select(line=>{
                line=line.Replace('\t',' ');
                var trimmed=line.TrimStart();
                return trimmed.Length>0 && "=+-@".Contains(trimmed[0])?"'"+line:line;
            }));
            Clipboard.SetText(safe);
            Status.Text=Ui.T("Текст скопирован. Проверьте место вставки и нажмите Ctrl+V.");
        } catch {Status.Text=Ui.T("Буфер обмена занят. Повторите копирование.");}
    }
    void OpenDrafts(object s,RoutedEventArgs e){
        try {Directory.CreateDirectory(store.Folder);Process.Start(new ProcessStartInfo(store.Folder){UseShellExecute=true});}
        catch {Status.Text=Ui.T("Не удалось открыть папку черновиков.");}
    }
    void RunClicked(object s,RoutedEventArgs e)=>Start(0);
    void Stop(object s,RoutedEventArgs e)=>running?.Cancel();
    bool Approve(Providers.Request request)=>ConfirmRequest(request,this);
    internal bool ConfirmRequest(Providers.Request request,Window parent)
    {
        var confirm=new Window {Title=Ui.T("Проверка перед отправкой"),Owner=parent,Width=Math.Min(800,ActualWidth),Height=Math.Min(635,ActualHeight),
            MinWidth=520,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,FontSize=14};
        var panel=new DockPanel{Margin=new Thickness(20)};
        var title=new TextBlock{Text=Ui.T("Получатель · ")+request.Url.AbsoluteUri,TextWrapping=TextWrapping.Wrap,
            FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)};
        DockPanel.SetDock(title,Dock.Top);panel.Children.Add(title);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var no=new Button{Name="Back",Content=Ui.T("Отмена"),IsCancel=true,Style=(Style)FindResource(typeof(Button)),Margin=new Thickness(0,0,10,0)};
        var yes=new Button{Name="ConfirmOnce",Content=Ui.T("Отправить один раз"),Style=(Style)FindResource("Primary")};
        yes.Click+=(_,_)=>confirm.DialogResult=true;
        footer.Children.Add(no);footer.Children.Add(yes);
        DockPanel.SetDock(footer,Dock.Bottom);panel.Children.Add(footer);
        using var packet=JsonDocument.Parse(request.Json);
        var contents=packet.RootElement;
        var plain=Ui.T("Модель · ")+contents.GetProperty("model").GetString()+"\n\n"+contents.GetProperty("messages")[1].GetProperty("content").GetString()+Ui.T("\n\nИнструкция модели\n")+contents.GetProperty("messages")[0].GetProperty("content").GetString();
        var views=new TabControl();
        foreach(var pair in new[]{(Ui.T("Данные"), plain), (Ui.T("Запрос JSON"),request.Json)})
            views.Items.Add(new TabItem{Header=pair.Item1,Content=new TextBox{Text=pair.Item2,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,
          VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(12),Margin=new Thickness(0,0,0,12)}});
        panel.Children.Add(views);
        confirm.Resources.MergedDictionaries.Add(Resources);
        confirm.Content=panel;
        return confirm.ShowDialog()==true;
    }
    async void Start(nint target)
    {
        if(running!=null) return;
        EndWatch();
        using var cts=new CancellationTokenSource();
        running=cts;
        bool collecting=target!=0 && Tabs.SelectedItem==CodeTab;
        if(!collecting) Tabs.SelectedIndex=0;
        Modes.IsEnabled=Tabs.IsEnabled=false;Cancel.Visibility=Visibility.Visible;
        try {
            if(target!=0){
                if(!collecting) Input.Clear();
                Status.Text=Ui.T("Распознаю текст выбранного окна…");
                if(!RdpSessions.TryForCapture(target,out var remote))
                    throw new InvalidOperationException(Ui.T("Выберите одну видимую вкладку RDP в Remote Desktop Manager."));
                var text=await Capture.Extract(remote?.Surface??target,cts.Token,remote==null?null:remote.Ready);
                if(remote!=null && !remote.Ready())throw new InvalidOperationException(Ui.T("Сеанс RDM изменился. Снимок отменён."));
                cts.Token.ThrowIfCancellationRequested();
                if(collecting){LoadCodeContext(text);return;}
                Input.Text=text;
                if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
                Show(); Activate();
                if(options.Mode is Mode.Cloud or Mode.Server){
                    Status.Text=Ui.T("Текст распознан на компьютере. Удалите лишнее, затем проверьте запрос.");
                    return;
                }
            }
            try { ReadConnection(); } catch(ArgumentException) {Tabs.SelectedIndex=1; throw;}
            Status.Text=Ui.T("Готовлю черновик…");
            var draft=await Providers.Analyze(options,Input.Text,Token.Password,Approve,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(draft==null){Status.Text=Ui.T("Отправка отменена. Данные остались на компьютере.");return;}
            Heading.Text=draft.Title;Reason.Text=draft.Reason;Reason.ToolTip=draft.Reason;
            Result.Text=draft.Body;Copy.IsEnabled=true;
            Status.Text=Ui.T("Сохранено · ")+store.SaveDraft(draft);
            Speak(draft.Title+". "+draft.Body);
        }
        catch(OperationCanceledException){Status.Text=cts.IsCancellationRequested?Ui.T("Обработка остановлена."):Ui.T("Время ожидания истекло. Проверьте модель.");}
        catch(HttpRequestException){Status.Text=options.Mode==Mode.Ollama?Ui.T("Ollama недоступна. Запустите Ollama или выберите экономный режим."):Ui.T("Нет связи с сервером. Проверьте адрес и сертификат.");}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Status.Text=Ui.T("Запись файла недоступна. Скопируйте результат вручную.");}
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or TimeoutException){Status.Text=ex is TimeoutException?Ui.T("Окно не отвечает. Вставьте текст вручную."):ex.Message;}
        catch(Exception){Status.Text=collecting || Input.Text.Length==0?Ui.T("Не удалось прочитать окно. Вставьте текст вручную."):Ui.T("Не удалось разобрать ответ. Проверьте модель или выберите экономный режим.");}
        finally {
            if(target!=0 && !cts.IsCancellationRequested && IsLoaded){
                if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
                Activate();
            }
            Modes.IsEnabled=Tabs.IsEnabled=true;Cancel.Visibility=Visibility.Collapsed;running=null;
        }
    }
}
