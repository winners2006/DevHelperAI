using DeskGuide;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

static class InterfaceChecks
{
    static void Click(ButtonBase button){
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
    static void Offscreen(Window w){
        w.ShowInTaskbar=false;
        w.ShowActivated=false;
        w.WindowStartupLocation=WindowStartupLocation.Manual;
        w.Left=w.Top=-9500;
        w.Show();
        w.UpdateLayout();
    }
    static void Picture(Window w,string? path,string name){
        w.UpdateLayout();
        if(path==null)return;
        var bmp=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(w);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var output=File.Create(Path.Combine(path,name+".png"));
        png.Save(output);
    }
    static bool Fits(Window window,FrameworkElement action){
        if(!action.IsVisible || action.ActualHeight<12 || action.ActualWidth<12)return false;
        var p=action.TranslatePoint(new(),window);
        return p.X>=0 && p.Y>=0 && p.X+action.ActualWidth<=window.ActualWidth+1 &&
            p.Y+action.ActualHeight<=window.ActualHeight+1;
    }
    public static async Task Run(string root,Action<bool,string> check,string? path){
        var dir=Path.Combine(root,"interface");
        var settings=new Storage(dir);
        settings.Save(new Options{UiLanguage="unknown"});
        check(settings.Load().UiLanguage=="ru","Интерфейс · неизвестная локаль");
        var w=new MainWindow(dir);
        Offscreen(w);
        check(w.Russian.IsChecked==true && w.Section.Text=="Задача","Интерфейс · русский по умолчанию");
        Click(w.English);
        check(w.English.IsChecked==true && w.Section.Text=="Task" && settings.Load().UiLanguage=="en","Интерфейс · выбор English");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Picture(w,path,"home-en");
        Click(w.ContinueGoal);
        check(w.Status.Text=="Describe a task first.","Интерфейс · проверка пустой задачи");
        Click(w.Sample0);
        string goal=w.HomeGoal.Text;
        check(goal.Contains("discrepancy emails"),"Интерфейс · английский пример");
        w.EditorChoices=()=>[];
        Click(w.ContinueGoal);
        Click(w.ChooseLocal);
        Picture(w,path,"local-en");
        var choice=w.Targets.SelectedItem;
        Click(w.Russian);
        w.UpdateLayout();
        check(Labels(w.Targets).Any(t=>t.Text=="Открыть файл с диска…"),"Интерфейс · локализация источника без повторного открытия");
        check(w.Targets.SelectedItem==choice && w.StartGuided.Content as string=="Выбрать файл" && w.HomeGoal.Text==goal,
            "Интерфейс · тот же источник и введённая задача");
        Click(w.English);
        const string code="Процедура ОтправитьПисьмо()\r\n    Почта.НаписатьПисьмо();\r\nКонецПроцедуры";
        var source=new TaskSource("Письма.bsl",code);
        var report=TaskAnalysis.Analyze(source,goal,default);
        check(report.Summary.StartsWith("Line 1") && report.Details.Contains("How it was checked") &&
            report.Details.Contains("Письма.bsl") && report.Details.Contains("НаписатьПисьмо"),"Интерфейс · отчёт на английском с исходными именами");
        w.ShowAnalysis(source,goal,report);
        Picture(w,path,"analysis-en");
        Click(w.OpenFinding);
        w.UpdateLayout();
        check(w.SourceCode.Text==code && w.Section.Text=="Code","Интерфейс · исходник без перевода");
        var demo=new Stub();
        using var client=new HttpClient(demo);
        string shown="";
        await Providers.ExplainTask(new Options{Mode=Mode.Cloud},goal,report,"test-only",
            request=>{shown=request.Json;return false;},default,client);
        check(shown.Contains("plain English") && shown.Contains("НаписатьПисьмо") && !shown.Contains("test-only") &&
            demo.Count==0,"Интерфейс · английская инструкция и отмена передачи");
        Click(w.NavLinks);
        Click(w.Mode2);
        check(w.Modes.SelectedIndex==(int)Mode.Cloud,"Интерфейс · прямой выбор облачного режима");
        w.CloudPicker.SelectedItem=CloudPreset.Custom;
        w.Address.Text="https://example.invalid/v1";
        w.Model.Text="pending-model";
        w.Token.Password="unsaved-test-value";
        Click(w.Russian);
        Click(w.English);
        check(w.CloudPicker.SelectedItem as CloudPreset==CloudPreset.Custom && w.Model.Text=="pending-model" &&
            w.Address.Text=="https://example.invalid/v1" && w.Token.Password=="unsaved-test-value" &&
            w.ConnectionHelp.Text.StartsWith("Choose") && w.KeyInfo.Text.Contains("key") &&
            !File.ReadAllText(Path.Combine(dir,"settings.json")).Contains("unsaved-test-value"),
            "Интерфейс · смена языка сохраняет несохранённый ввод и не раскрывает ключ");
        w.Token.Clear();
        w.CloudPicker.SelectedIndex=0;
        Picture(w,path,"cloud-en");
        static IEnumerable<TextBlock> Labels(DependencyObject d){
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(d);i++){
                var child=VisualTreeHelper.GetChild(d,i);
                if(child is TextBlock label)yield return label;
                else foreach(var text in Labels(child))yield return text;
            }
        }
        check(Labels(w.CloudPicker).Any(t=>t.Text=="OpenAI · GPT"),"Интерфейс · только название сервиса в списке");
        w.Modes.SelectedIndex=0;
        w.Width=w.MinWidth;
        w.Height=w.MinHeight;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        foreach(var lang in new[]{w.English,w.Russian}){
            Click(lang);
            string locale=Ui.IsEnglish?"en":"ru";
            RadioButton[] nav=[w.NavDraft,w.NavLinks,w.NavProfile,w.NavCode,w.NavChat,w.NavHome];
            for(int i=0;i<nav.Length;i++){
                Click(nav[i]);
                if(i==5)Click(w.ClearGoal);
                Picture(w,path,$"small-{locale}-{i}");
                check(w.Tabs.SelectedIndex==i && nav[i].IsChecked==true && Fits(w,nav[i]) && Fits(w,lang) &&
                    w.BrandName.Visibility==Visibility.Collapsed,"Интерфейс · компактное меню "+locale+" · "+i);
                if(i==5)check(Fits(w,w.ContinueGoal) && Fits(w,w.HomeMic) && Fits(w,w.Sample2),"Интерфейс · доступный ввод "+locale);
                if(i==3)check(Fits(w,w.RunCheck) && Fits(w,w.RemoteButton) && Fits(w,w.AskCode) && Fits(w,w.EditorContext),"Интерфейс · действия редактора "+locale);
            }
            var target=new RdpWindow(0,0,0,"Demo");
            var node=new ProjectNode("Test","Test",EditorKind.Configurator,"Demo",0,0){
                Module=new ConfiguratorModule("Test","Документ","Продажа","МодульОбъекта")};
            var match=new ProjectMatch(node,1,100,"Demo",code);
            var rdp=new RdpDialog(w,"",Lang.Bsl,()=>new([target],target.Handle));
            void Inspect(Window dialog,string name,Button action,string expected){
                dialog.Width=dialog.MinWidth;
                dialog.Height=dialog.MinHeight;
                Offscreen(dialog);
                Picture(dialog,path,name+"-"+locale);
                check(Fits(dialog,action) && (!Ui.IsEnglish || dialog.Title.Contains(expected)),
                    "Интерфейс · окно "+name+" · "+locale);
            }
            Inspect(rdp,"rdp",rdp.ReadRemote,"RDP editor");
            var batch=new BatchDialog(rdp,target,new ProjectResult(match,"Demo"){Files=[match]},goal);
            Inspect(batch,"changes",batch.Transfer,"1C modules");
            batch.Close();
            var history=new ModuleHistoryDialog(w,target,w.Versions);
            Inspect(history,"history",history.RestoreButton,"1C module history");
            history.Close();
            var package=new TrialPackage();
            var patch=new BatchPatch(node,code,code);
            var verified=new BatchResult([node.Path],null,[],"");
            verified.Checks.Add(new ModuleCheck(patch,true,[]));
            package.Record([patch],verified);
            var trial=new EnterpriseDialog(w,target,package,"Создать и провести документ «Продажа»");
            Inspect(trial,"trial",trial.StartTest,"1C:Enterprise");
            check(Fits(trial,trial.UpdateWarning) && Fits(trial,trial.TestCopy),"Интерфейс · предупреждение рядом с подтверждением "+locale);
            check(trial.Steps.ActualHeight>=90 && trial.DocumentSettings.IsVisible && !trial.StartTest.IsEnabled && trial.Steps.Text.Contains("Создать"),"Интерфейс · исходные команды и запрет запуска "+locale);
            trial.Close();
            rdp.Close();
        }
        Click(w.English);
        w.HomeGoal.Text="Задача";
        w.Close();
        w=new MainWindow(dir);
        Offscreen(w);
        check(w.Section.Text=="Task" && w.HomeGoal.Text=="Задача" && w.English.IsChecked==true,"Интерфейс · восстановление языка и задачи");
        check(VoiceEngine.Current.Language=="en" && VoiceEngine.Command("Help")==SpokenAction.Help &&
            w.VoiceCommand.ToolTip.ToString()!.Contains("Check code") && w.SpeakReplies.ToolTip.ToString()!.Contains("English"),
            "Речь · английский язык и подсказки после перезапуска");
        Click(w.Russian);
        check(VoiceEngine.Current.Language=="ru" && VoiceEngine.Command("Помощь")==SpokenAction.Help &&
            w.VoiceCommand.ToolTip.ToString()!.Contains("Проверь код"),"Речь · русский язык и подсказки после переключения");
        check(w.Section.Text=="Задача" && w.HomeGoal.Text=="Задача","Интерфейс · возврат русского языка");
        w.Close();
    }
}
