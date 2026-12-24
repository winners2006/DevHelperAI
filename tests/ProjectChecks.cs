using DeskGuide;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

static class ProjectChecks
{
    static ProjectFrame Frame(string editor,string header,int x,string tab="main.py",params string[] names){
        var words=new List<ProjectWord>{new(tab+" - Shop - "+editor,410,15,300,16),new(header,x,90,145,18),new("src",x+10,125,40,15)};
        int y=154;
        foreach(var name in names){words.Add(new(name,x+34,y,138,16));y+=24;}
        return new(1280,760,words);
    }
    class Fake:IProjectPort,IRemotePort
    {
        public bool Active{get;set;}=true;
        public string Current="main.py";
        public List<string> Opened=new();
        public bool WrongTab,Written,FailSecond;
        public int Page,PageSize=100, Writes;
        public Task<bool> Scroll(ProjectNode anchor,bool down,CancellationToken token){
            Page=Math.Clamp(Page+(down?1:-1),0,(Files.Count-1)/PageSize);
            return Task.FromResult(true);
        }
        public Task Focus(CancellationToken token)=>Task.CompletedTask;
        public Task<string> Read(CancellationToken token)=>Task.FromResult(Files[Current]);
        public Task<string> Look(CancellationToken token)=>Task.FromResult("");
        public Task Paste(string value,CancellationToken token){Written=true;if(++Writes==2 && FailSecond)throw new InvalidOperationException("обрыв");Files[Current]=value;return Task.CompletedTask;}
        public void Collapse(){}
        public Task Save(CancellationToken token)=>throw new Exception();
        public void Launch(RunKey key)=>throw new Exception();
        public Dictionary<string,string> Files=new(){
            ["main.py"]="from billing import calculateDiscount\nprint(calculateDiscount(5))",
            ["billing.py"]="class Billing:\n    def calculateDiscount(self, amount):\n        return amount * .1",
            ["test_discount.py"]="def test_calculateDiscount():\n    assert calculateDiscount(1)==0"
        };
        public Task<ProjectFrame> Snapshot(CancellationToken token)=>Task.FromResult(Frame("Visual Studio Code","EXPLORER",50,Current,Files.Keys.Skip(Page*PageSize).Take(PageSize).ToArray()));
        public Task Select(ProjectNode node,CancellationToken token){Opened.Add(node.Name);Current=WrongTab?"other.py":node.Name;return Task.CompletedTask;}
        public Task<string> ReadSelected(CancellationToken token)=>Task.FromResult(Files[Current]);
    }
    class Config:IProjectPort {
        public bool Active=>true;
        int page;
        bool expanded;
        public Task<bool> Scroll(ProjectNode anchor,bool down,CancellationToken token){page=Math.Clamp(page+(down?1:-1),0,2);return Task.FromResult(true);}
        public Task Select(ProjectNode n,CancellationToken token){if(n.Name=="Формы")expanded=true;return Task.CompletedTask;}
        public Task<string> ReadSelected(CancellationToken token)=>throw new Exception("чтение кода при обходе 1С");
        public Task<ProjectFrame> Snapshot(CancellationToken token){
            var lines=new List<ProjectWord>{new("Конфигуратор - База",300,12,220,18),new("Конфигурация",30,90,160,18)};
            void Add(string name,int level)=>lines.Add(new(name,40+level*18,100+lines.Count*21,137,16));
            if(page==0){Add("Общие",0);Add("Общие модули",1);Add("Расчеты",2);}
            else if(page==2){Add("Формы",2);Add("ФормаДокумента",3);Add("Команды",2);Add("Продать",3);}
            else{Add("Документы",0);Add("Реализация",1);Add("Формы",2);if(expanded)Add("ФормаДокумента",3);}
            return Task.FromResult(new ProjectFrame(1280,780,lines));
        }
    }
    public static async Task Run(MainWindow win,Action<bool,string> check,string? path)
    {
        foreach(var (editor,title,x) in new[]{("Visual Studio Code","EXPLORER",55),("Microsoft Visual Studio","Solution Explorer",952),("PyCharm","Project",50),("Rider","Solution",60)}){
            var tree=ProjectTree.Parse(Frame(editor,title,x,"main.py","billing.py","order.cs","view.dart","secret.py","a.g.dart","script.cmd"));
            check(tree.Files.Count==3 && tree.Files[0].Path=="src/billing.py","дерево и исключения "+editor);
        }
        check(ProjectTree.Parse(Frame("PyCharm","Project",40,"a.py","item.py","item.py")).Files.Count==0,"дубли не открываются");
        check(ProjectTree.Parse(Frame("Notepad","Project",40,"a.py","item.py")).Files.Count==0,"неизвестный редактор");
        var fake=new Fake();
        var result=await ProjectSearch.Find(fake,"Исправить calculateDiscount",default);
        check(result.Best?.Node.Name=="billing.py" && result.Best.Row==2,"реализация выше вызова и теста");
        check(fake.Current=="billing.py" && result.Report.Contains("main.py") && result.Report.Contains("calculateDiscount"),"возврат к реализации и объяснение");
        check((await ProjectSearch.Find(new Fake(),"Исправить расчёт скидки",default)).Best?.Node.Name=="billing.py","русская задача и английские имена");
        check((await ProjectSearch.Find(new Fake(),"Исправить zzzzUnknown",default)).Best==null,"при отсутствии совпадений нет правки");
        var equal=new Fake();equal.Files["other.py"]=equal.Files["billing.py"];
        check((await ProjectSearch.Find(equal,"Исправить calculateDiscount",default)).Best==null,"две одинаково вероятные реализации");
        var inactive=new Fake{Active=false};
        async Task Reject(Fake f,string label,CancellationToken token=default){
            try{await ProjectSearch.Find(f,"billing.py",token);throw new Exception(label);}
            catch(Exception e) when(e is InvalidOperationException or OperationCanceledException){check(true,label);}
        }
        await Reject(inactive,"потеря фокуса блокирует чтение");
        check(inactive.Opened.Count==0,"нет действий в чужом окне");
        await Reject(new Fake{WrongTab=true},"другая вкладка не принимается");
        await Reject(new Fake(),"отмена поиска",new CancellationToken(true));
        check(!result.Best!.Node.Matches(Frame("Visual Studio Code","EXPLORER",50,"other.py",fake.Files.Keys.ToArray())),"сверка имени перед вводом");
        var selected=result.Best;
        fake.Files["other.py"]=selected.Text;
        fake.Current="other.py";
        try{
            await new RemoteStep(RemoteAction.Replace,selected.Text,"x = 1",Document:selected.Node).Execute(fake,()=>true,default);
            throw new Exception("ошибка сверки файла");
        }catch(InvalidOperationException){check(!fake.Written,"вкладка с тем же кодом не заменена");}
        fake.Current="billing.py";
        await new RemoteStep(RemoteAction.Replace,selected.Text,"x = 1",Document:selected.Node).Execute(fake,()=>true,default);
        check(fake.Written && fake.Files["billing.py"]=="x = 1","после проверки заменён только подтверждённый файл");
        var many=new Fake{PageSize=3,Page=1};
        for(int i=0;i<4;i++)many.Files["more"+i+".py"]="x = "+i;
        var scan=await ProjectSearch.Find(many,"billing.py",default);
        check(scan.Files.Count==7 && scan.Files.Any(f=>f.Node.Name=="more3.py") && many.Current=="billing.py","семь файлов с трёх экранов и возврат к цели");
        var edits=scan.Files.Where(f=>f.Node.Name is "more0.py" or "more3.py").Select(f=>new BatchPatch(f.Node,f.Text,"x = 20")).ToArray();
        var reject=new Batch(edits);
        check(await reject.Apply(many,()=>false,default)==null && many.Writes==0,"отказ от пакета");
        try{await reject.Apply(many,()=>true,default);throw new Exception("повтор");}catch(InvalidOperationException){check(true,"согласие одноразовое");}
        many.Files[edits[1].Node.Name]="x = 900";
        var stale=await new Batch(edits).Apply(many,()=>true,default);
        check(stale?.Done.Count==0 && many.Writes==0,"конфликт второго файла до первой записи");
        many.Files[edits[1].Node.Name]=edits[1].Before;
        var complete=await new Batch(edits).Apply(many,()=>true,default);
        check(complete?.Done.Count==2 && many.Writes==2 && edits.All(x=>many.Files[x.Node.Name]==x.After),"два проверенных файла из семи");
        many.FailSecond=true;many.Writes=0;
        var partial=await new Batch(edits.Select(p=>new BatchPatch(p.Node,p.After,p.Before))).Apply(many,()=>true,default);
        check(partial?.Done.Count==1 && partial.Uncertain==edits[1].Node.Path,"обрыв при второй вставке");
        var meta=await ProjectSearch.Find(new Config(),"Реализация",default);
        check(meta.Files.Count==0 && meta.Report.Contains("Общие/Общие модули/Расчеты") && meta.Report.Contains("Документы/Реализация/Формы/ФормаДокумента"),"1С · ветви, прокрутка и раскрытие форм");
        check(meta.Metadata.Contains("Документы/Реализация/Команды/Продать") && !meta.Metadata.Contains("Команды/Продать"),
            "восстановление родительской ветви после прокрутки 1С");
        var panel=new Canvas{Background=Brushes.White};
        void Add(string s,double x,double y){
            var b=new TextBlock{Text=s,FontFamily=new FontFamily("Segoe UI"),FontSize=25,Foreground=Brushes.Black};
            Canvas.SetLeft(b,x);Canvas.SetTop(b,y);panel.Children.Add(b);
        }
        Add("main.py - Shop - Visual Studio Code",335,15);Add("EXPLORER",42,68);Add("src",64,127);Add("billing.py",88,174);
        var scene=new Window{Content=panel,Width=990,Height=540,WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false,ShowActivated=false,Left=-7400,Top=-8800,WindowStyle=WindowStyle.None};
        scene.Show();
        try{
            await Task.Delay(350);
            var read=await Capture.Project(new WindowInteropHelper(scene).Handle,()=>true,default);
            var parsed=ProjectTree.Parse(read);
            check(parsed.Files.Any(n=>n.Name=="billing.py" && n.X<240 && n.Y>140),"распознавание координат в тестовом окне");
            panel.Children.Clear();
            Add("Конфигуратор",350,16);Add("Конфигурация",28,85);Add("Документы",48,140);
            Add("Реализация",84,188);Add("Формы",116,234);
            scene.UpdateLayout();
            await Task.Delay(400);
            var oneC=await Capture.Project(new WindowInteropHelper(scene).Handle,()=>true,default);
            var metadata=ProjectTree.Parse(oneC);
            check(metadata.Editor==EditorKind.Configurator && metadata.Metadata.Any(x=>x.Path=="Документы/Реализация/Формы"),
                "OCR русского дерева в тестовом окне 1С · "+string.Join(", ",oneC.Words.Select(x=>x.Text)));
        }finally{scene.Close();}
        var dialog=new RdpDialog(win,"",Lang.Auto);
        check(dialog.FindName("AnalyzeProject") is Button,"поиск проекта доступен в диалоге");
        dialog.ShowActivated=false;
        dialog.ShowInTaskbar=false;
        dialog.WindowStartupLocation=WindowStartupLocation.Manual;
        dialog.Left=dialog.Top=-8500;
        dialog.Show();
        var batch=new BatchDialog(dialog,new RdpWindow(0,0,0,"Тест"),scan,"Исправить расчёт скидки в billing.py и проверить вызовы"){
            WindowStartupLocation=WindowStartupLocation.Manual,Left=-8400,Top=-8400,ShowInTaskbar=false,ShowActivated=false};
        batch.Show();
        batch.UpdateLayout();
        check(batch.Files.Items.Count==7 && !batch.Transfer.IsEnabled,"пакет показывает все файлы и запрещает пустую запись");
        if(path!=null){
            var bmp=new RenderTargetBitmap((int)batch.ActualWidth,(int)batch.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(batch);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var file=File.Create(Path.Combine(path,"package.png"));encoder.Save(file);
        }
        batch.Proposed.Text="x = 123";
        check(batch.Changes.Text.Contains("x = 123") && batch.Transfer.IsEnabled,"предпросмотр ручной правки в пакете");
        batch.Proposed.Text=batch.Original.Text;
        batch.Close();
        dialog.Close();
    }
}
