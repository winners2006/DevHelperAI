using DeskGuide;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

static partial class ConfiguratorChecks
{
    const string StockTitle="Доступные остатки";
    static ProjectFrame StockFrame(bool matrix,string current,string substitute,string other,bool duplicate=false){
        var words=new List<ProjectWord>{new("Магазин - 1С:Предприятие",20,12,310,18)};
        void W(string text,int x,int y)=>words.Add(new(text,x,y,Math.Max(14,text.Length*9),18));
        W(StockTitle,85,85);W("Сформировать",85,135);W("Закрыть отчёт",800,135);
        if(current!=""){
            W("Номенклатура",90,210);W(matrix?"Главный":"Склад",440,210);W(matrix?"Резервный":"Доступно",760,210);
            int y=210;
            void Row(string item,string a,string b){y+=40;W(item,90,y);W(a,440,y);W(b,760,y);}
            if(matrix){
                Row("Карандаш",current,other);Row("Ручка",substitute,"0");
                if(duplicate)Row("Ручка",substitute,"0");
            }else{
                Row("Карандаш","Главный",current);Row("Карандаш","Резервный",other);Row("Ручка","Главный",substitute);
                if(duplicate)Row("Карандаш","Главный",current);
            }
        }
        return new(1280,800,words);
    }
    sealed class StockTrial:RetryTrial
    {
        public bool Matrix,ReportOpen,Ready;
        public int ReadsStock;
        public string Sub="Оплата",Inner="Реквизиты";
        public StockTrial(){Contract="Договор 5";}
        public override Task Perform(ProjectFrame frame,ProjectWord target,TrialStep step,CancellationToken t){
            if(step.Action!="Провести")return base.Perform(frame,target,step,t);
            Posts++;
            if(Scenario=="Повторный дефицит" || Posts==1 && Scenario!="Заранее"){
                Message="Проведение не выполнено|Недостаточно остатков товара";
            }else{Posted=true;Message="";}
            return Task.CompletedTask;
        }
        public override Task<bool> Review(string question,CancellationToken token){
            Reviews.Add(question);
            if(Scenario=="Без замены" && Posts==1 && Picker!="")return Task.FromResult(false);
            if(Scenario=="Без повтора" && Posts==1 && Picker=="")return Task.FromResult(false);
            return Task.FromResult(true);
        }
        public override async Task<ProjectFrame> View(CancellationToken t){
            if(ReportOpen){
                bool low=Posts>0 || Scenario=="Заранее";
                string current=low?"0":Scenario=="Свежесть" && ReadsStock>=2?"1":"3";
                return StockFrame(Matrix,Ready || Scenario=="Старый"?current:"",Scenario=="Склад"?"0":"4","8");
            }
            var f=await base.View(t);
            if(Creates==0)return f;
            var words=f.Words.ToList();
            if(Picker!=""){
                if(Picker=="Номенклатура" && Product!="" && Scenario!="Нет позиции")
                    words.Add(new("Ручка",240,280,88,18));
                return f with{Words=words};
            }
            words.Add(new(StockTitle,720,115,180,18));
            if(Tab!="Дополнительно")return f with{Words=words};
            words.RemoveAll(w=>w.Top is >=220 and <=320);
            void W(string s,int x,int y)=>words.Add(new(s,x,y,120,18));
            W("Оплата",80,215);W("Доставка",235,215);
            var red=new List<ProjectWord>();
            if(Sub=="Оплата")W("Сумма платежа",80,290);
            else{
                W("Реквизиты",80,260);W("Основное",235,260);
                if(Inner=="Основное")W("Адрес доставки",80,320);
                else{
                    W("Подразделение:",80,330);
                    if(Department=="")red.Add(new("",280,349,200,2));
                    else W(Department,280,330);
                }
            }
            return f with{Words=words,Underlines=red};
        }
        public override Task Fill(ProjectFrame page,DocumentInput input,CancellationToken token){
            switch(input.Kind){
                case DocumentAction.Tab when input.Point.Top==215:Sub=input.Point.Text;break;
                case DocumentAction.Tab when input.Point.Top==260:Inner=input.Point.Text;break;
                case DocumentAction.List when Tab=="Дополнительно":Picker="Подразделения";break;
                case DocumentAction.StockOpen:ReportOpen=true;Ready=false;break;
                case DocumentAction.StockBuild:ReadsStock++;Ready=true;break;
                case DocumentAction.StockBack:ReportOpen=false;break;
                default:return base.Fill(page,input,token);
            }
            return Task.CompletedTask;
        }
    }
    static async Task StockOcr(Action<bool,string> check){
        var panel=new Canvas{Background=Brushes.White};
        var scene=new Window{Content=panel,Width=1080,Height=670,WindowStyle=WindowStyle.None,
            ShowInTaskbar=false,ShowActivated=false,Left=-8300,Top=-8300,WindowStartupLocation=WindowStartupLocation.Manual};
        scene.Show();
        try{
            foreach(bool matrix in new[]{true,false}){
                panel.Children.Clear();
                foreach(var word in StockFrame(matrix,"10,00","25,00","15,00").Words){
                    var label=new TextBlock{Text=word.Text,FontSize=22,FontFamily=new FontFamily("Segoe UI"),Foreground=Brushes.Black};
                    Canvas.SetLeft(label,word.Left);Canvas.SetTop(label,word.Top);panel.Children.Add(label);
                }
                await Task.Delay(400);
                var frame=await Capture.Project(new WindowInteropHelper(scene).Handle,()=>true,default,true);
                Console.WriteLine("Остатки OCR · "+string.Join(" | ",frame.Tokens.Select(t=>t.Text)));
                var report=StockReport.Read(frame,StockTitle);
                var cell=new ProjectWord("",0,0,1,1);
                var row=new GoodsRow(1,cell,cell,"Карандаш",12,156);
                var plan=report.Plan("Главный",new[]{row});
                check(plan.NewValue=="Ручка" && plan.Evidence.Contains("Доступно 10") && plan.Evidence.Contains("Доступно 25"),"Остатки · OCR таблицы из окна Windows · "+matrix);
            }
        }finally{scene.Close();}
    }
    static async Task TestStock(BatchPatch[] patches,Action<bool,string> check){
        await StockOcr(check);
        GoodsRow Row(int i,string s,decimal q)=>new(i,new("",0,0,1,1),new("",0,0,1,1),s,q,156);
        foreach(var matrix in new[]{false,true}){
            var report=StockReport.Read(StockFrame(matrix,"1,5","3","5",false),StockTitle);
            var pick=report.Plan("Главный",new[]{Row(1,"Карандаш",1),Row(2,"Карандаш",1)});
            check(pick.Row>0 && pick.NewValue=="Ручка","Остатки · суммарная потребность и приоритет товара · "+matrix);
            try{StockReport.Read(StockFrame(matrix,"1","3","5",true),StockTitle);throw new Exception("дубль");}
            catch(InvalidOperationException){check(true,"Остатки · дубли заблокированы");}
            try{
                report.Plan("Главный",new[]{Row(1,"Карандаш",2),Row(2,"Ручка",3)});
                throw new Exception("недостаточно для остальных строк");
            }catch(InvalidOperationException){check(true,"Остатки · склад проверяется по всему документу");}
        }
        var raw=StockFrame(false,"0","5","4");
        try{
            StockReport.Read(raw with{Words=raw.Words.Select(w=>w.Text=="Доступно"?w with{Text="В резерве"}:w).ToArray()},StockTitle);
            throw new Exception("резерв вместо доступного количества");
        }catch(InvalidOperationException){check(true,"Остатки · резерв нельзя использовать вместо свободного остатка");}
        var partial=StockFrame(true,"2","4","8");
        try{
            var missing=partial with{Words=partial.Words.Where(w=>w.Text!="2").ToArray()};
            StockReport.Read(missing,StockTitle).Plan("Главный",new[]{Row(1,"Карандаш",1)});
            throw new Exception("неизвестный остаток");
        }catch(InvalidOperationException){check(true,"Остатки · пустая ячейка по товару не равна нулю");}
        async Task<TrialOutcome> Run(StockTrial f){
            var ticket=new TrialPackage();
            var result=new BatchResult(patches.Select(p=>p.Node.Path).ToList(),null,Array.Empty<string>(),"");
            result.Checks.AddRange(patches.Select(p=>new ModuleCheck(p,true,Array.Empty<ModuleIssue>())));
            ticket.Record(patches,result);
            foreach(var p in patches)f.Code[p.Node.Path]=p.After;
            return await new EnterpriseRun(ticket,"Магазин","Магазин",TrialPlan.Parse(DocPlan),
                new DocumentOptions(1,1,null){CheckStock=true}).Execute(f,()=>true,default);
        }
        foreach(var name in new[]{"Товар","Склад","Заранее"}){
            var trial=new StockTrial{Scenario=name,Matrix=name=="Склад"};
            var result=await Run(trial);
            check(result.Passed && trial.Creates==1 && trial.Saves==1 && trial.Adds==1 && trial.Department=="Сбыт" &&
                trial.Posts==(name=="Заранее"?1:2) && trial.ReadsStock>=3 &&
                (name=="Склад"?trial.Warehouse=="Резервный" && trial.Product=="Карандаш":trial.Product=="Ручка" && trial.Warehouse=="Главный") &&
                trial.Reviews[^1].Contains("Доступно") && trial.Reviews[^1].Contains("Дополнительно / Доставка / Реквизиты"),
                "Остатки · "+name+" · "+result.Report);
        }
        foreach(var (mode,posts) in new[]{("Старый",0),("Свежесть",0),("Без замены",1),("Без повтора",1),("Нет позиции",1),("Повторный дефицит",2)}){
            var f=new StockTrial{Scenario=mode};
            var outcome=await Run(f);
            check(!outcome.Passed && f.Posts==posts && f.Adds==1 && (mode!="Без замены" || f.Product=="Карандаш"),
                "Остатки · остановка · "+mode);
        }
    }
}
