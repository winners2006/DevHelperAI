using DeskGuide;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
static partial class ConfiguratorChecks
{
    const string ErrorMessage="{ОбщийМодуль.Расчеты.Модуль(2, 5)}: Переменная не определена (Скидка)";
    static ProjectFrame Panel(ProjectFrame frame,params string[] lines)=>frame with{Words=frame.Words
        .Append(new ProjectWord("Служебные сообщения",12,605,200,18))
        .Concat(lines.Select((s,i)=>new ProjectWord(s,22,638+22*i,800,16))).ToList()};

    static async Task TestChecks(MainWindow win,BatchPatch[] items,Action<bool,string> check,string? path){
        var f=Frame(Common);
        var clean=Panel(f);
        var failure=Panel(f,ErrorMessage);
        var ok=Panel(f,"Синтаксических ошибок не обнаружено.");
        var p=items[1];
        var diagnosis=ModuleChecks.Compare(p,clean,failure);
        check(diagnosis?.Issues.Single().Line==2 && diagnosis.Report.Contains("Скидка"),"1С · новая ошибка и номер строки");
        check(ModuleChecks.Compare(p,ok,ok)==null && ModuleChecks.Compare(p,failure,failure)==null &&
              ModuleChecks.Compare(p,clean,clean)==null,"1С · старый результат или молчание не считается успехом");
        check(ModuleChecks.Compare(p,clean,Panel(f,ErrorMessage.Replace("Расчеты","Архив")))?.Repair==null &&
              ModuleChecks.Compare(p,clean,Panel(f,ErrorMessage.Replace("(2,","(999,")))?.Repair==null,
              "1С · чужой адрес и строка вне текста не дают исправлений");
        check(ModuleChecks.Compare(p,clean,ok)?.Passed==true && ModuleChecks.Compare(p,clean,Panel(f,ErrorMessage,"Ошибок не обнаружено."))?.Passed!=true,
              "1С · явный успех без противоречивых сообщений");
        var menu=f with{Words=f.Words.Append(new ProjectWord("Текст",220,59,55,18)).ToList()};
        var expanded=menu with{Words=menu.Words.Append(new ProjectWord("Синтаксический контроль",245,260,210,20)).ToList()};
        check(RdpDesktop.CheckCommand(expanded,220)!=null && RdpDesktop.CheckCommand(menu,220)==null &&
            RdpDesktop.CheckCommand(menu with{Words=menu.Words.Append(new ProjectWord("Проверка конфигурации",245,260,210,20)).ToList()},220)==null,
            "1С · распознан только пункт проверки модуля");
        var surface=new Canvas{Background=Brushes.White};
        void Add(string value,int x,int y){
            var text=new TextBlock{Text=value,FontFamily=new FontFamily("Segoe UI"),FontSize=23,Foreground=Brushes.Black};
            Canvas.SetLeft(text,x);Canvas.SetTop(text,y);surface.Children.Add(text);
        }
        Add("Конфигуратор - Магазин - [Общий модуль Расчеты: Модуль]",40,12);
        Add("Файл   Правка   Текст   Сервис",50,60);
        Add("Конфигурация",20,110);
        Add("Синтаксический контроль",248,180);
        Add("Служебные сообщения",24,455);
        Add("Ошибок не обнаружено.",24,505);
        var sample=new Window{Content=surface,Width=1150,Height=650,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,Left=-8300,Top=-8300,WindowStartupLocation=WindowStartupLocation.Manual};
        sample.Show();
        try{
            await Task.Delay(380);
            var screen=await Capture.Project(new WindowInteropHelper(sample).Handle,()=>true,default);
            var label=screen.Words.SingleOrDefault(x=>x.Text=="Текст");
            check(label!=null && RdpDesktop.CheckCommand(screen,label.Left)!=null,"1С · OCR меню проверки · "+string.Join(" | ",screen.Words.Select(w=>w.Text)));
            check(ModuleChecks.Compare(p,clean,screen)?.Passed==true,"1С · OCR явного результата проверки");
        }finally{sample.Close();}
        var root=Path.Combine(Path.GetTempPath(),"DeskGuideChecks-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            var history=new ModuleHistory(root);
            var port=new Fake{Errors=true};
            var target=new RdpWindow(0,0,0,"Тестовый RDP");
            Batch Pack(BatchPatch[] batch)=>Batch.ForModules(batch,history,target,"Правка");
            var rejected=await Pack(items).Apply(port,()=>false,default);
            check(rejected==null && !history.List().Any() && port.Checks==0,"1С · отказ не создаёт версий и проверок");
            var result=await Pack(items).Apply(port,()=>true,default);
            check(result?.Checks.Count==2 && port.Checks==2 && result.Checks.Count(x=>x.Passed)==1,
                "1С · после двух вставок запущены две проверки");
            var fix=result!.Checks.Single(x=>x.Repair!=null).Repair!;
            check(fix.Text==p.After && fix.Row==2 && fix.Why.Contains("Скидка"),"1С · исправление относится к новой версии и свежей диагностике");
            var stub=new Stub{Reply="""{"edits":[{"id":0,"before":"Цена = 2","after":"Цена = 3"}]}"""};
            using var http=new System.Net.Http.HttpClient(stub);
            var options=new Options{Mode=Mode.Server,ServerUrl="https://test.invalid",ServerModel="test"};
            var prepared=await Providers.Propose(options,"Исправить ошибку",new[]{fix},"",_=>true,default,http);
            check(prepared?.Single().After.Contains("Цена = 3")==true && stub.Payload.Contains("Переменная не определена") &&
                stub.Payload.Contains("Цена = 2"),"1С · модель получила сообщение и последнюю версию модуля");
            var old=new ModuleHistory(root);
            var version=old.Load(old.List().Single().Id);
            check(version.Items.Length==2 && version.Items[1].Before==p.Before && version.Items[1].After==p.After &&
                Directory.GetFiles(root,"*",SearchOption.AllDirectories).All(file=>!Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("ОбщийМодуль")),
                "1С · чтение зашифрованной версии после перезапуска");
            var proposal=prepared!.ToArray();
            await Pack(proposal).Apply(port,()=>false,default);
            check(port.Writes==2 && port.Checks==2,"1С · исправление не применяется без нового согласия");
            port.Errors=false;
            var fixedResult=await Pack(proposal).Apply(port,()=>true,default);
            check(port.Checks==3 && fixedResult!.Checks.Single().Passed && old.List().Count==2,"1С · исправление создаёт версию и запускает повторную проверку");
            Batch Restore(ModuleVersion v)=>Batch.Restore(v,v.Items,old,target);
            var conflict=await Restore(version).Apply(port,()=>true,default);
            check(conflict!.Done.Count==0 && port.Writes==3,"1С · конфликт второго модуля отменяет весь откат");
            var last=old.Load(old.List().Single(x=>x.Id!=version.Id).Id);
            await Restore(last).Apply(port,()=>true,default);
            await Restore(version).Apply(port,()=>true,default);
            check(port.Code[Common]==CommonCode && port.Code[Form]==FormCode,"1С · два последовательных отката восстанавливают исходники");
            try{Batch.Restore(version,version.Items,old,target with{Caption="Другой"});throw new Exception("подмена сеанса");}
            catch(InvalidOperationException){check(true,"1С · история привязана к подключению");}
            var broken=new Fake{Drop=true};
            var interrupted=await Pack(items).Apply(broken,()=>true,default);
            check(interrupted?.Uncertain==Common && broken.Checks==0 && old.List().Any(x=>x.Uncertain==Common),
                "1С · непроверенная вставка отмечена в истории после обрыва");
            var badPath=Path.Combine(root,"blocked");
            File.WriteAllText(badPath,"test");
            var blocked=new Fake();
            var abort=await Batch.ForModules(items,new ModuleHistory(badPath),target,"Правка").Apply(blocked,()=>true,default);
            check(abort!.Error.Length>0 && blocked.Writes==0,"1С · ошибка сохранения блокирует перенос");
            var view=new ModuleHistoryDialog(win,target,old){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8200,Top=-8200};
            view.Show();view.UpdateLayout();
            check(view.Versions.Items.Count>=2 && view.Diff.Text.Length>0,"1С · доступен просмотр обратной разницы");
            if(path!=null){
                var bmp=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
                bmp.Render(view);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
                using var file=File.Create(Path.Combine(path,"undo.png"));encoder.Save(file);
            }
            view.Close();
            var wrongBase=new Fake();
            wrongBase.Code[Common]=p.After;
            wrongBase.Wrong="Модуль";
            wrongBase.Code[Form]=items[0].After;
            await Restore(version).Apply(wrongBase,()=>true,default);
            check(wrongBase.Writes==0,"1С · неполный адрес блокирует восстановление");
            var fileName=Path.Combine(root,"module-versions",version.Id.ToString("N")+".bin");
            var data=File.ReadAllBytes(fileName);
            data[data.Length/2]^=1;
            File.WriteAllBytes(fileName,data);
            check(!old.List().Single(x=>x.Id==version.Id).Readable,"1С · повреждённая версия недоступна для отката");
            old.Delete(version.Id);
            check(old.List().All(x=>x.Id!=version.Id),"1С · удаление выбранной версии");
        }finally{Directory.Delete(root,true);}
    }
}
