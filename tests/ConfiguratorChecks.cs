using DeskGuide;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

static partial class ConfiguratorChecks
{
    const string Form="Документ.Продажа.Форма.Карточка.Модуль";
    const string Common="ОбщийМодуль.Расчеты.Модуль";
    const string Manager="Документ.Продажа.МодульМенеджера";
    const string Object="Документ.Продажа.МодульОбъекта";
    const string FormCode="""
Процедура ОбновитьЦену()
    Пересчитать();
КонецПроцедуры
Процедура Пересчитать()
    Расчеты.Сумма();
    // Расчеты.ЛожныйВызов();
    Текст = "Расчеты.ЛожныйВызов()";
КонецПроцедуры
""";
    const string CommonCode="""
Процедура Сумма() Экспорт
    Цена = 1;
КонецПроцедуры
Процедура ЛожныйВызов() Экспорт
КонецПроцедуры
""";
    static ProjectFrame Frame(string active,string workspace="Магазин"){
        var words=new List<ProjectWord>{new("Конфигуратор - "+workspace+(active==""?"":" - ["+active+"]"),180,12,870,18),
            new("Конфигурация",24,89,145,16)};
        void Add(string text,int indent)=>words.Add(new(text,30+indent*22,90+words.Count*23,160,16));
        Add("Общие",0);Add("Общие модули",1);Add("Расчеты",2);Add("Архив",2);
        Add("Документы",0);
        foreach(var name in new[]{"Продажа","Возврат"}){
            Add(name,1);Add("Формы",2);Add("Карточка",3);
        }
        return new(1440,900,words);
    }
    class Fake:IProjectPort,IConfiguratorPort,IRemotePort,IModuleCheckPort
    {
        public bool Active{get;set;}=true;
        public string Current="",Wrong="";
        public int Writes,Reads;
        public bool Switch,Drop,Empty;
        public List<string> Opened=new();
        public Dictionary<string,string> Code=new(){
            [Common]=CommonCode,[Form]=FormCode,
            [Manager]="Процедура Настройка()\nКонецПроцедуры",
            [Object]="Процедура Запись()\nКонецПроцедуры"
        };
        public Task Focus(CancellationToken t)=>Task.CompletedTask;
        public int Checks;
        public bool Errors,Checking;
        public Task<ProjectFrame> Snapshot(CancellationToken t){
            var frame=Frame(Current==Form && Wrong!=""?Wrong:Current);
            return Task.FromResult(Checking?Panel(frame,Errors && Current==Common?ErrorMessage:"Синтаксических ошибок не обнаружено."):frame);
        }
        public Task<ProjectFrame> StartCheck(ProjectNode node,CancellationToken token){
            Checks++;Checking=true;return Task.FromResult(Panel(Frame(Current)));
        }
        public Task Select(ProjectNode node,CancellationToken t)=>node.Folder?Task.CompletedTask:throw new Exception("обычный файл");
        public Task OpenModule(ProjectNode row,ConfiguratorModule module,CancellationToken t){
            if(row.Path!=module.TreePath)throw new Exception("неверная строка дерева");
            Checking=false;Opened.Add(Current=module.Id);return Task.CompletedTask;
        }
        public Task<string> ReadSelected(CancellationToken t)=>Read(t);
        public Task<string> Read(CancellationToken t){Reads++;if(Empty && Current==Manager)throw new NoClipboardText();return Task.FromResult(Code[Current]);}
        public Task<string> Look(CancellationToken t)=>throw new Exception();
        public Task Paste(string value,CancellationToken t)=>throw new Exception("нет поздней сверки");
        public async Task PasteModule(string value,Func<Task> verify,CancellationToken t){
            if(Switch)Current=Manager;
            await verify();
            Writes++;
            Code[Current]=value;
            if(Drop && Writes==2)Active=false;
        }
        public Task Save(CancellationToken t)=>throw new Exception();
        public void Launch(RunKey k)=>throw new Exception();
        public void Collapse(){}
    }
    public static async Task Run(MainWindow win,Action<bool,string> check,string? path){
        var f=new Fake();
        const string goal="Исправить ОбновитьЦену в документе Продажа";
        var result=await ProjectSearch.Find(f,goal,default);
        check(f.Opened.ToHashSet().SetEquals(new[]{Form,Common,Object,Manager}) && f.Reads==4,"1С · четыре адреса и переход к общему модулю по вызову");
        check(result.Report.Contains("ОбновитьЦену") && result.Report.Contains("Пересчитать") && result.Report.Contains("Сумма")
            && result.Report.Contains("строка 5") && !result.Report.Contains("ЛожныйВызов"),"1С · цепочка вызовов без комментариев и кавычек");
        var form=result.Files.Single(x=>x.Node.Module!.Id==Form);
        var common=result.Files.Single(x=>x.Node.Module!.Id==Common);
        check(form.Row==1 && common.Score>0,"1С · точка входа и связанная процедура");
        var n=form.Node;
        check(n.Matches(Frame("Документ Продажа: Форма Карточка: Модуль")) && !n.Matches(Frame("Модуль"))
            && !n.Matches(Frame(Form,"ДругаяБаза")) && !n.Matches(Frame(Form.Replace("Продажа","Возврат")))
            && !n.Matches(Frame("Документ.Продажа.Форма.Карточка2.Модуль")),"1С · полный адрес и точное имя владельца");
        check(!result.Files.Single(x=>x.Node.Module!.Id==Object).Node.Matches(Frame(Manager)),"1С · различение модулей объекта и менеджера");
        var wrong=new Fake{Wrong="Модуль"};
        var skipped=await ProjectSearch.Find(wrong,goal,default);
        check(wrong.Reads==2 && skipped.Report.Contains("Пропущ") && skipped.Files.All(x=>x.Node!=n),"1С · короткий заголовок пропущен до чтения");
        var empty=await ProjectSearch.Find(new Fake{Empty=true},goal,default);
        check(empty.Files.Count==3 && empty.Report.Contains("нет текста в буфере"),"1С · пустой модуль не мешает чтению остальных");
        var patches=new[]{new BatchPatch(n,form.Text,form.Text.Replace("Текст =","Описание =")),
            new BatchPatch(common.Node,common.Text,common.Text.Replace("Цена = 1","Цена = 2"))};
        async Task<BatchResult?> Run(Fake port,bool consent=true)=>await new Batch(patches).Apply(port,()=>consent,default);
        var denied=new Fake();
        check(await Run(denied,false)==null && denied.Opened.Count==0,"1С · отказ до управления редактором");
        var stale=new Fake();stale.Code[Common]+="\n// изменено";
        check((await Run(stale))?.Done.Count==0 && stale.Writes==0,"1С · предварительная сверка всех оригиналов");
        var other=new Fake{Wrong=Form.Replace("Продажа","Возврат")};
        check((await Run(other))?.Done.Count==0 && other.Reads==0 && other.Writes==0,"1С · чужая форма с тем же кодом");
        var late=new Fake{Switch=true};
        check((await Run(late))?.Done.Count==0 && late.Writes==0,"1С · смена вкладки при подготовке буфера");
        var bad=new Fake();
        try{await new Batch(new[]{patches[0] with{After="Процедура Ошибка("}}).Apply(bad,()=>true,default);throw new Exception("принят неверный BSL");}
        catch(InvalidOperationException){check(bad.Opened.Count==0 && bad.Writes==0,"1С · блокировка ошибочного синтаксиса");}
        var lost=new Fake{Drop=true};
        var partial=await Run(lost);
        check(partial?.Done.Count==1 && partial.Uncertain==common.Node.Path,"1С · потеря фокуса после второй вставки");
        int confirmations=0;
        var ok=await new Batch(patches).Apply(f,()=>++confirmations==1,default);
        check(ok?.Done.Count==2 && f.Writes==2 && confirmations==1 && f.Code[Common].Contains("Цена = 2"),"1С · одно согласие на два модуля");
        await TestChecks(win,patches,check,path);
        await TestEnterprise(win,patches,check,path);
        var manager=result.Files.Single(x=>x.Node.Module!.Id==Manager);
        var withTabs=Frame("Документ Продажа: Форма Карточка");
        withTabs=withTabs with{Words=withTabs.Words.Concat(new[]{new ProjectWord("Форма",350,800,60,16),new ProjectWord("Модуль",425,800,60,16)}).ToList()};
        check(!n.Matches(withTabs) && n.Matches(withTabs with{Words=withTabs.Words.Append(new ProjectWord("Процедура ПриОткрытии()",400,300,230,16)).ToList()}),
            "1С · вкладки формы без признаков редактора недостаточно");
        var caller=new Fake();
        caller.Code["ОбщийМодуль.Архив.Модуль"]="Процедура Проверить()\nДокументы.Продажа.Настройка();\nКонецПроцедуры";
        caller.Code[Manager]="Процедура Настройка() Экспорт\nКонецПроцедуры";
        foreach(var id in new[]{Form,Manager,Object})caller.Code[id.Replace("Продажа","Возврат")]=caller.Code[id];
        var all=await ProjectSearch.Find(caller,"Настройка в документе Продажа",default,allModules:true);
        check(all.Files.Count==8 && all.Report.Contains("Проверить (строка 2) → "+Manager),"1С · вызывающая процедура из другого модуля при полном проходе");
        var panel=new Canvas{Background=Brushes.White};
        void Label(string s,int x,int y){
            var label=new TextBlock{Text=s,FontSize=23,FontFamily=new FontFamily("Segoe UI"),Foreground=Brushes.Black};
            Canvas.SetLeft(label,x);Canvas.SetTop(label,y);panel.Children.Add(label);
        }
        Label("Конфигуратор - Магазин - [Документ Продажа: Модуль менеджера]",40,10);
        Label("Конфигурация",24,85);Label("Документы",32,150);Label("Продажа",58,192);
        Label("Открыть модуль менеджера",164,240);
        var scene=new Window{Content=panel,Width=1100,Height=620,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,Left=-8300,Top=-8300,WindowStartupLocation=WindowStartupLocation.Manual};
        scene.Show();
        try{
            await Task.Delay(400);
            var ocr=await Capture.Project(new WindowInteropHelper(scene).Handle,()=>true,default);
            var tree=ProjectTree.Parse(ocr);
            var row=tree.Metadata.Single(x=>x.Name=="Продажа");
            check(RdpDesktop.ModuleCommand(ocr,row,manager.Node.Module!.Command)!=null,"1С · OCR команды открытия модуля менеджера");
            check(manager.Node.Matches(ocr),"1С · сверка адреса по OCR · "+string.Join(" | ",ocr.Words.Select(w=>w.Text)));
        }finally{scene.Close();}
        var stub=new Stub{Reply="""{"edits":[{"id":0,"before":"Текст =","after":"Описание ="},{"id":1,"before":"Цена = 1","after":"Цена = 2"}]}"""};
        using var http=new System.Net.Http.HttpClient(stub);
        var options=new Options{Mode=Mode.Server,ServerUrl="https://test.invalid",ServerModel="test"};
        string preview="";
        var generated=await Providers.Propose(options,goal,new[]{form,common},"",req=>{preview=req.Json;return true;},default,http);
        check(generated?.Count==2 && generated[0].Node==n && generated[1].Node==common.Node &&
            preview==stub.Payload && preview.Contains("BSL") && preview.Contains(Form) && preview.Contains(Common),
            "1С · предпросмотр двух адресов и привязка предложений модели");
        var owner=new RdpDialog(win,"",Lang.Bsl){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
        owner.Show();
        var view=new BatchDialog(owner,new RdpWindow(0,0,0,"Образец"),result,goal){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
        view.Show();view.UpdateLayout();
        check(view.Single.Visibility==Visibility.Collapsed && view.Title.Contains("1С"),"1С · пакет без обхода проверки через обычный файл");
        check(view.Count.Text=="Выбрано 2 из 4","1С · отмечена цепочка, остальные модули доступны для выбора");
        if(path!=null){
            var bmp=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(view);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var file=File.Create(Path.Combine(path,"modules.png"));encoder.Save(file);
        }
        var diagnostic=new BatchResult(new(){Common},null,Array.Empty<string>(),"");
        diagnostic.Checks.Add(new(patches[1],false,new[]{new ModuleIssue(2,5,"Переменная не определена (Скидка)")}));
        view.Report.Text=diagnostic.Report;
        view.PresentChecks(diagnostic);
        view.UpdateLayout();
        check(view.Files.Items.Count==1 && RemoteStep.Same(view.Original.Text,patches[1].After) && !view.Transfer.IsEnabled,
            "1С · окно исправлений содержит только модуль с ошибкой и ждёт правки");
        if(path!=null){
            var bmp=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(view);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var file=File.Create(Path.Combine(path,"correction.png"));encoder.Save(file);
        }
        view.Close();owner.Close();
    }
}
