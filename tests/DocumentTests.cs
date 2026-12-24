using DeskGuide;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

static partial class ConfiguratorChecks
{
    sealed class DocTrial:Trial,IDocumentPort
    {
        public string Picker="",Customer="",Store="",Cost="125,50",Qty="0";
        public bool Unknown,Swap,AfterSave,Duplicate,NoChoice,CancelPick,WrongList,Changed,DropChoice;
        public int Added,Assigned;
        public string? Recalculated;
        public List<string> Questions=new();
        public DocTrial(){Pages=new[]{"Продажи","Создать"};}
        public override Task<bool> Review(string question,CancellationToken t){
            Questions.Add(question);
            if(Picker!="" && CancelPick)return Task.FromResult(false);
            if(Picker!="" && Swap)Changed=true;
            if(Clicks==2 && Picker=="" && DropChoice)Store="Подмена";
            return base.Review(question,t);
        }
        public override Task<ProjectFrame> View(CancellationToken t){
            if(Clicks<2)return base.View(t);
            var words=new List<ProjectWord>{new("Магазин - 1С:Предприятие",20,14,300,18)};
            var marks=new List<ProjectWord>();
            void Add(string s,int x,int y,int width=110)=>words.Add(new(s,x,y,width,18));
            if(Picker!=""){
                Add(WrongList?"Валюты":Picker,100,100);
                Add("Выбрать",120,160);
                Add("Наименование",230,200,155);
                if(!NoChoice)Add(Changed?"Другой":Choice,230,245);
                if(Duplicate)Add(Choice,230,280);
            }else{
                Add(Clicks==2?"Новая продажа":Clicks==3?"Продажа 001":"Проведено",110,70);
                Add("Записать",100,110);Add("Провести",320,110);
                void Field(string label,int y,string value){
                    Add(label+":",90,y,135);
                    if(value=="")marks.Add(new("",245,y+19,200,2));
                    else Add(value,245,y);
                }
                Field("Организация",160,"Ромашка");
                Field(Unknown?"Особый код":"Контрагент",200,Customer);
                if(Customer!="")Field("Склад",240,Store);
                Add("Товары",100,310);Add("Добавить",100,355);
                Add("№",100,400,20);Add("Номенклатура",180,400,140);Add("Количество",560,400);
                Add("Цена",740,400,50);Add("Сумма",950,400);
                for(int i=1;i<=Added;i++){
                    int top=400+40*i;
                    Add(i.ToString(),100,top,20);
                    if(i<=Assigned)Add("Карандаш",180,top);else marks.Add(new("",180,top+19,250,2));
                    Add(i<Added?"2":Qty,560,top,40);
                    if(Cost!="" && i<=Assigned)Add(AfterSave && Clicks>=3?"80":Cost,740,top,77);
                }
            }
            return Task.FromResult(new ProjectFrame(1280,800,words){Underlines=marks});
        }
        string Choice=>Picker switch{"Контрагенты"=>"Вектор","Склады"=>"Основной",_=>"Карандаш"};
        public Task Fill(ProjectFrame frame,DocumentInput input,CancellationToken token){
            switch(input.Kind){
                case DocumentAction.List:
                    Picker=input.Point.Top<230?"Контрагенты":input.Point.Top<300?"Склады":"Номенклатура";break;
                case DocumentAction.Cell:Picker="Номенклатура";break;
                case DocumentAction.Pick:
                    if(input.Point.Text!=Choice)throw new Exception("Неверная цель");
                    if(Picker=="Контрагенты")Customer=Choice;
                    else if(Picker=="Склады")Store=Choice;
                    else Assigned++;
                    Picker="";break;
                case DocumentAction.Add:Added++;Qty="0";break;
                case DocumentAction.Quantity:Qty=input.Value;break;
                case DocumentAction.LeaveAmount:Cost=Recalculated??Cost;break;
            }
            return Task.CompletedTask;
        }
    }
    static async Task TestDocuments(BatchPatch[] patches,Action<bool,string> check){
        async Task<TrialOutcome> Run(DocTrial trial,DocumentOptions? options=null){
            var p=new TrialPackage();
            var result=new BatchResult(patches.Select(x=>x.Node.Path).ToList(),null,Array.Empty<string>(),"");
            result.Checks.AddRange(patches.Select(x=>new ModuleCheck(x,true,Array.Empty<ModuleIssue>())));
            p.Record(patches,result);
            foreach(var patch in patches)trial.Code[patch.Node.Path]=patch.After;
            return await new EnterpriseRun(p,"Магазин","Магазин",TrialPlan.Parse(DocPlan),options??new(1,1,null)).Execute(trial,()=>true,default);
        }
        var good=new DocTrial();
        var outcome=await Run(good);
        check(outcome.Passed && good.Clicks==4 && good.Added==1 && good.Qty=="1" && good.Store=="Основной" &&
            good.Questions.Count==6 && good.Questions.TakeLast(2).All(s=>s.Contains("Вектор") && s.Contains("Карандаш") &&
            s.Contains("125,5") && s.Contains("Ромашка")),"Заполнение · две зависимые ссылки, строка, сводка и согласия · "+outcome.Report);
        var two=new DocTrial();
        check((await Run(two,new(2,2,125.50m))).Passed && two.Added==2 && two.Qty=="2","Заполнение · две строки с проверкой цены");
        foreach(var f in new[]{new DocTrial{Cost=""},new DocTrial{Cost="0"},new DocTrial{Cost="-1"},new DocTrial{Cost="1.2.3"},
            new DocTrial{Unknown=true},new DocTrial{Swap=true},new DocTrial{CancelPick=true},new DocTrial{NoChoice=true},
            new DocTrial{Duplicate=true},new DocTrial{WrongList=true},new DocTrial{DropChoice=true}}){
            var failure=await Run(f);
            check(!failure.Passed && f.Clicks==2,"Заполнение · остановка до записи · "+failure.Report.Split('\n')[^2]);
        }
        var mismatch=new DocTrial();
        check(!(await Run(mismatch,new(1,1,100))).Passed && mismatch.Clicks==2,"Заполнение · контрольная цена не заменяет цену 1С");
        var recalculated=new DocTrial{Recalculated="0"};
        check(!(await Run(recalculated)).Passed && recalculated.Clicks==2,"Заполнение · нулевая цена после выхода из ячейки блокирует запись");
        var delayed=new DocTrial{Cost="",Recalculated="140,25"};
        check((await Run(delayed)).Passed && delayed.Questions[^1].Contains("140,25"),"Заполнение · итоговая цена после пересчёта 1С");
        var saved=new DocTrial{AfterSave=true};
        check(!(await Run(saved)).Passed && saved.Clicks==3,"Заполнение · цена изменилась после записи, проведение запрещено");
        var rejected=new DocTrial{DeclineAt=6};
        check(!(await Run(rejected)).Passed && rejected.Clicks==3,"Заполнение · отказ от проведения после заполнения");
        check(DocumentOptions.FromGoal("Создать 2 строки, количество 3,5 цена 135,20")==new DocumentOptions(2,3.5m,135.2m),"Заполнение · параметры задачи");
        var panel=new Canvas{Background=Brushes.White};
        var label=new TextBlock{Text="Контрагент:",FontSize=23,Foreground=Brushes.Black};
        Canvas.SetLeft(label,40);Canvas.SetTop(label,130);panel.Children.Add(label);
        panel.Children.Add(new Line{X1=210,Y1=159,X2=475,Y2=159,Stroke=Brushes.Red,StrokeThickness=2,StrokeDashArray=new DoubleCollection{2,2}});
        var scene=new Window{Content=panel,Width=900,Height=500,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,Left=-8300,Top=-8300,WindowStartupLocation=WindowStartupLocation.Manual};
        scene.Show();
        try{
            await Task.Delay(400);
            var frame=await Capture.Project(new WindowInteropHelper(scene).Handle,()=>true,default,true);
            check(DocumentForm.Read(frame).Missing.Single().Name=="Контрагент","Заполнение · подпись и красная пунктирная линия из окна Windows");
            panel.Children.Clear();
            void Put(string text,int x,int y){
                var cell=new TextBlock{Text=text,FontSize=23,FontFamily=new FontFamily("Segoe UI"),Foreground=Brushes.Black};
                Canvas.SetLeft(cell,x);Canvas.SetTop(cell,y);panel.Children.Add(cell);
            }
            Put("Контрагент:",40,80);Put("Вектор",230,80);
            Put("Добавить",35,158);
            Put("№",36,213);Put("Номенклатура",125,213);Put("Количество",445,213);Put("Цена",667,213);
            Put("1",36,257);Put("Карандаш",125,257);Put("2",445,257);Put("125,50",667,257);
            await Task.Delay(400);
            frame=await Capture.Project(new WindowInteropHelper(scene).Handle,()=>true,default,true);
            Console.WriteLine("Таблица · "+string.Join(" | ",frame.Tokens.Select(w=>w.Text)));
            var form=DocumentForm.Read(frame);
            check(form.Values["Контрагент"]=="Вектор" && form.Add!=null && form.Rows.Single() is {Name:"Карандаш", Quantity:2,Price:125.5m},
                "Заполнение · распознавание реквизита, количества и цены в окне Windows");
        }finally{scene.Close();}
    }
}
