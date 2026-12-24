using System.IO;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using DeskGuide;

static class ProcessorChecks
{
    public static void Run(MainWindow win,string root,Action<bool,string> check,string[] args)
    {
        var code=new OneCContext().Generate();
        var dir=ReportProject.Export(root,code,true);
        string Metadata(string local)=>XDocument.Load(Directory.GetFiles(dir,"*.xml").Single())
            .Descendants().Single(n=>n.Name.LocalName==local).Value;
        var files=Directory.GetFiles(dir,"*.xml",SearchOption.AllDirectories);
        var all=files.SelectMany(file=>XDocument.Load(file).Descendants()).ToArray();
        check(files.Length==3 && Metadata("ClassId")=="c3831ec8-d8d5-4f93-8a22-f9bfae07327f"
            &&Metadata("DefaultForm")=="ExternalDataProcessor.ПроведенныеРеализации.Form.ФормаОбработки","класс и форма внешней обработки");
        check(all.Count(e=>e.Name.LocalName=="Event" && (string?)e.Attribute("name")=="OnCreateAtServer"&&e.Value=="ПриСозданииНаСервере")==1
           && all.Any(e=>e.Name.LocalName=="Type" && e.Value=="cfg:ExternalDataProcessorObject.ПроведенныеРеализации")
           && !all.Any(e=>e.Name.LocalName=="ReportFormType" || e.Name.LocalName=="MainDataCompositionSchema"),"реквизит и привязка события обработки");
        check(File.ReadAllText(Directory.GetFiles(dir,"Module.bsl",SearchOption.AllDirectories).Single())==code
           &&BslCheck.Inspect(code).Ok,"проверенный модуль соответствует проекту");
        check(code.Contains("И ЛОЖЬ") && code.Contains("ДГПроверить") && code.Contains("ОписаниеОшибки()") &&
           !code.Contains(".Записать(") && !code.Contains("HTTPСоединение") && !code.Contains("Выполнить("+"Строка"),"проверка без вывода документов и без отправки");
        var ctx=new OneCContext();
        const string sample="DG1C-BEGIN\nБаза=МояБаза\nВерсия=3.0.1.27\nДокумент=РасходнаяНакладная\nПоле=Организация\nПоле=СуммаДокумента\nDG1C-END";
        ctx.Read(sample);
        check(ctx.Configuration=="МояБаза" && ctx.Version=="3.0.1.27"&&ctx.Documents.SetEquals(["РасходнаяНакладная"])
            && ctx.Fields.Count==2 && ctx.Generate().Contains("ИмяИзОкна = \"РасходнаяНакладная\""),"перенос технических имён из обработки");
        foreach(var bad in new[]{sample.Replace("DG1C-END",""),sample.Replace("РасходнаяНакладная","Реализация\"; Выполнить(Текст);"),sample.Replace("Поле=Организация","Поле=ЧужиеДанные")}){
            var other=new OneCContext();
            try{other.Read(bad);}catch(InvalidDataException){}
            check(other.Documents.Count==0 && other.Configuration=="","неполная или посторонняя сводка отклонена");
        }
        ctx.Read(sample.Replace("МояБаза","ЧужаяБаза"));
        check(ctx.Conflict,"сведения из разных конфигураций не объединяются");
        var selector=(ComboBox)win.FindName("ProjectType");
        check(selector.SelectedIndex==0,"по умолчанию выбрана обработка");
        var editor=(TextBox)win.FindName("ReportCode");
        editor.Text=code;
        var folder=Path.Combine(root,"Черновики");
        foreach(int index in new[]{1,0}){
            selector.SelectedIndex=index;
            string filter=index==0?"Обработка_*":"Отчет_*";
            int before=Directory.GetDirectories(folder,filter).Length;
            ((Button)win.FindName("ExportOneC")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(Directory.GetDirectories(folder,filter).Length==before+1,"экспорт из редактора "+filter);
        }
        if(args.Length>0)ReportProject.Export(args[0],code,true);
    }
}
