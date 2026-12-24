using DeskGuide;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

static partial class ConfiguratorChecks
{
    class RetryTrial:Trial,IDocumentPort
    {
        public string Tab="Основное",Picker="",Department="",Contract="",Warehouse="Главный",Product="",Message="",Scenario="";
        public int Creates,Saves,Posts,Adds,Choices;
        public bool Saved,Posted,Changed;
        public List<string> Reviews=new();
        public RetryTrial(){Pages=new[]{"Продажи","Создать"};}
        public override Task Perform(ProjectFrame frame,ProjectWord target,TrialStep step,CancellationToken t){
            Clicks++;
            switch(step.Action){
                case "Создать":Creates++;break;
                case "Записать":
                    Saves++;
                    if(Scenario=="Тишина")break;
                    if(Scenario=="Код"){Message="Ошибка при вызове метода контекста|{"+Common+"(2)}: Деление на ноль";break;}
                    if(Scenario=="Без отказа"){Message="Поле «Договор» не заполнено";break;}
                    if(Scenario=="Остатки"){Message="Запись не выполнена|Недостаточно остатков товара";break;}
                    if(Scenario=="Конфликт")Saved=true;
                    if(Contract=="" || Scenario=="Повторный отказ"){
                        Message="Запись не выполнена|Поле «Договор» не заполнено";
                        if(Scenario=="В одной строке")Message="Запись не выполнена: Не заполнено поле «Договор».";
                        if(Scenario=="Две ошибки")Message+="|Не заполнено поле «Склад»";
                        if(Scenario=="Чужая операция")Message=Message.Replace("Запись не выполнена","Проведение не выполнено");
                        break;
                    }
                    Saved=true;Message="";break;
                case "Провести":
                    Posts++;
                    if(Warehouse=="Главный"){
                        Message="Проведение не выполнено|Недопустимое значение поля «Склад»";
                        if(Scenario=="Подмена документа")Changed=true;
                    }else{Posted=true;Message="";}
                    break;
            }
            return Task.CompletedTask;
        }
        public override Task<bool> Review(string question,CancellationToken t){
            Reviews.Add(question);
            if(Scenario=="Отказ замены" && Picker=="Склады")return Task.FromResult(false);
            if(Scenario=="Отказ повтора" && Posts==1 && Picker=="")return Task.FromResult(false);
            if(Scenario=="Подмена после согласия" && Posts==1 && Picker=="")Warehouse="Другое";
            return Task.FromResult(true);
        }
        public override Task<ProjectFrame> View(CancellationToken t){
            if(Creates==0)return base.View(t);
            var words=new List<ProjectWord>{new("Магазин - 1С:Предприятие",20,12,300,18)};
            var red=new List<ProjectWord>();
            void W(string s,int x,int y,int width=110)=>words.Add(new(s,x,y,width,18));
            void Field(string name,string val,int y,bool required=false){
                W(name+":",80,y,155);
                if(val!="")W(val,265,y);
                else if(required)red.Add(new("",265,y+19,205,2));
            }
            if(Picker!=""){
                W(Picker,55,80);W("Выбрать",55,140);W("Наименование",240,200,150);
                if(Picker=="Склады"){
                    W("Главный",240,240);
                    if(Scenario!="Нет замены")W("Резервный",240,280);
                }else W(Picker switch{"Подразделения"=>"Сбыт","Договоры"=>"Договор 5",_=>"Карандаш"},240,240);
            }else{
                W(Changed?"Продажа 888":Saved?"Продажа 001":"Новая продажа",85,68,185);
                W("Записать",85,115);W("Провести",275,115);
                W("Основное",80,170);W("Товары",235,170);W("Дополнительно",380,170,160);
                if(Scenario=="Дубль вкладки")W("Товары",600,170);
                if(Tab=="Основное"){
                    Field("Организация","Ромашка",240);
                    Field("Склад",Warehouse,285);
                    if(Scenario=="Дубль поля")Field("Договор","",330);
                }else if(Tab=="Дополнительно"){
                    Field("Подразделение",Department,240,true);
                    Field("Договор",Contract,285,Message.StartsWith("Запись"));
                }else{
                    W("Добавить",90,215);W("№",90,255,25);W("Номенклатура",160,255,145);
                    W("Количество",530,255);W("Цена",750,255);
                    if(Adds>0){
                        W("1",90,300,20);W("1",530,300,20);
                        if(Product=="")red.Add(new("",160,318,230,2));
                        else{W(Product,160,300);W("156",750,300,50);}
                    }
                }
                if(Posted)W("Проведено",120,580);
                int y=630;
                foreach(var msg in Message.Split('|',StringSplitOptions.RemoveEmptyEntries))W(msg,90,y+=26,470);
            }
            return Task.FromResult(new ProjectFrame(1280,800,words){Underlines=red});
        }
        public virtual Task Fill(ProjectFrame frame,DocumentInput input,CancellationToken token){
            switch(input.Kind){
                case DocumentAction.Tab:if(Scenario!="Залипание")Tab=input.Point.Text;break;
                case DocumentAction.List:
                    Picker=Tab=="Основное"?"Склады":input.Point.Top<270?"Подразделения":"Договоры";break;
                case DocumentAction.Cell:Picker="Номенклатура";break;
                case DocumentAction.Add:Adds++;break;
                case DocumentAction.Pick:
                    Choices++;
                    if(Picker=="Подразделения")Department=input.Point.Text;
                    if(Picker=="Склады")Warehouse=input.Point.Text;
                    if(Picker=="Договоры")Contract=input.Point.Text;
                    if(Picker=="Номенклатура")Product=input.Point.Text;
                    Picker=Message="";
                    break;
                default:throw new Exception("Лишнее действие");
            }
            return Task.CompletedTask;
        }
    }
    static async Task TestRetries(BatchPatch[] patches,Action<bool,string> check){
        check(DocumentFailure.Parse("Провести",new[]{"Проведение не выполнено. Неверно заполнено поле «Склад»."}) is {Field:"Склад",Replace:true},
            "Вкладки · отказ и причина в одной строке");
        check(DocumentFailure.Parse("Провести",new[]{"Проведение не выполнено","Поле «Склад» не заполнено","Соединение прервано"})==null &&
            DocumentFailure.Parse("Записать",new[]{"Запись не выполнена","Поле «Код доступа» не заполнено"})==null,
            "Вкладки · конфликт связи и неизвестный реквизит исключают исправление");
        async Task<TrialOutcome> Run(RetryTrial trial){
            var p=new TrialPackage();
            var result=new BatchResult(patches.Select(x=>x.Node.Path).ToList(),null,Array.Empty<string>(),"");
            result.Checks.AddRange(patches.Select(x=>new ModuleCheck(x,true,Array.Empty<ModuleIssue>())));
            p.Record(patches,result);
            foreach(var patch in patches)trial.Code[patch.Node.Path]=patch.After;
            return await new EnterpriseRun(p,"Магазин","Магазин",TrialPlan.Parse(DocPlan)).Execute(trial,()=>true,default);
        }
        var good=new RetryTrial();
        var outcome=await Run(good);
        check(outcome.Passed && good.Creates==1 && good.Adds==1 && good.Saves==2 && good.Posts==2 && good.Choices==4 &&
            good.Updates==1 && good.Launches==1 && good.Reviews.Count==9,"Вкладки · один документ, одна строка, два исправления · "+outcome.Report);
        check(good.Reviews.Any(q=>q.Contains("Главный") && q.Contains("Резервный") && q.Contains("Склад")) &&
            good.Reviews[^1].Contains("Договор 5") && good.Reviews[^1].Contains("Карандаш") && good.Reviews[^1].Contains("Сбыт") &&
            good.Reviews[^1].Contains("Повтор"),"Вкладки · просмотр замены и общая сводка");
        var together=new RetryTrial{Scenario="В одной строке"};
        check((await Run(together)).Passed && together.Saves==2 && together.Posts==2,"Вкладки · исправление после однострочного сообщения");
        foreach(var (mode,save,post) in new (string,int,int)[]{
            ("Дубль вкладки",0,0),("Залипание",0,0),("Тишина",1,0),("Без отказа",1,0),("Две ошибки",1,0),
            ("Конфликт",1,0),("Дубль поля",1,0),("Чужая операция",1,0),("Остатки",1,0),("Повторный отказ",2,0),
            ("Подмена документа",2,1),("Подмена после согласия",2,1),("Отказ замены",2,1),("Отказ повтора",2,1),("Нет замены",2,1),("Код",1,0)}){
            var trial=new RetryTrial{Scenario=mode};
            var stopped=await Run(trial);
            check(!stopped.Passed && trial.Saves==save && trial.Posts==post && trial.Adds<=1 &&
                (mode!="Код" || stopped.Fix?.Repair?.Row==2) && (mode!="Отказ замены" || trial.Warehouse=="Главный"),
                "Вкладки · "+mode+" · "+stopped.Report.Split('\n')[^2]);
        }
        var panel=new Canvas{Background=Brushes.White};
        var label=new TextBlock{Text="Основное     Товары     Дополнительно",FontFamily=new FontFamily("Segoe UI"),FontSize=23,Foreground=Brushes.Black};
        Canvas.SetTop(label,165);Canvas.SetLeft(label,70);panel.Children.Add(label);
        var win=new Window{Content=panel,Width=900,Height=550,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,Left=-8300,Top=-8300,WindowStartupLocation=WindowStartupLocation.Manual};
        win.Show();
        try{
            await Task.Delay(400);
            var frame=await Capture.Project(new WindowInteropHelper(win).Handle,()=>true,default,true);
            check(DocumentTabs.Find(frame).Length==3,"Вкладки · распознавание полосы вкладок в окне Windows");
        }finally{win.Close();}
    }
}
