using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DeskGuide;

public static class ReportProject
{
    const string Name="ПроведенныеРеализации";

    const string Shared="xmlns:v8=\"http://v8.1c.ru/8.1/data/core\" xmlns:xr=\"http://v8.1c.ru/8.3/xcf/readable\" xmlns:cfg=\"http://v8.1c.ru/8.1/data/enterprise/current-config\" xmlns:app=\"http://v8.1c.ru/8.2/managed-application/core\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" version=\"2.10\"";
    static string Meta(string content)=>$"<MetaDataObject xmlns=\"http://v8.1c.ru/8.3/MDClasses\" {Shared}>{content}</MetaDataObject>";
    static string Title(string text)=>$"<Synonym><v8:item><v8:lang>ru</v8:lang><v8:content>{text}</v8:content></v8:item></Synonym>";

    public static string Export(string parent,string code,bool processor=false)
    {
        if(!BslCheck.Inspect(code).Ok || !Regex.IsMatch(code,@"(?im)^\s*Процедура\s+ПриСозданииНаСервере\s*\(\s*\w+\s*,\s*\w+\s*\)"))
            throw new InvalidOperationException("Для формы нужен проверенный модуль с обработчиком ПриСозданииНаСервере и двумя параметрами.");
        string form=processor?"ФормаОбработки":"ФормаОтчета";
        string kind=processor?"ExternalDataProcessor":"ExternalReport";
        string objectType=kind+"Object."+Name;
        string classId=processor?"c3831ec8-d8d5-4f93-8a22-f9bfae07327f":"e41aff26-25cf-4bb6-b6c1-3f478a75f374";
        string reportProperties=processor?"":"<MainDataCompositionSchema/><DefaultSettingsForm/><AuxiliarySettingsForm/><DefaultVariantForm/><VariantsStorage/><SettingsStorage/>";
        string reportLayout=processor?"":"<ReportFormType>Main</ReportFormType><AutoShowState>Auto</AutoShowState><ReportResultViewMode>Auto</ReportResultViewMode>";
        var report=Meta($"""
          <{kind} uuid="{Guid.NewGuid()}">
            <InternalInfo>
              <xr:ContainedObject><xr:ClassId>{classId}</xr:ClassId><xr:ObjectId>{Guid.NewGuid()}</xr:ObjectId></xr:ContainedObject>
              <xr:GeneratedType name="{objectType}" category="Object">
                <xr:TypeId>{Guid.NewGuid()}</xr:TypeId><xr:ValueId>{Guid.NewGuid()}</xr:ValueId>
              </xr:GeneratedType>
            </InternalInfo>
            <Properties>
              <Name>{Name}</Name>{Title("Проведённые реализации")}<Comment/>
              <DefaultForm>{kind}.{Name}.Form.{form}</DefaultForm>
              <AuxiliaryForm/>{reportProperties}

            </Properties>
            <ChildObjects><Form>{form}</Form></ChildObjects>
          </{kind}>
          """);
        var descriptor=Meta($"""
          <Form uuid="{Guid.NewGuid()}"><Properties>
            <Name>{form}</Name>{Title(processor?"Форма обработки":"Форма отчёта")}<Comment/><FormType>Managed</FormType>
            <IncludeHelpInContents>false</IncludeHelpInContents>
            <UsePurposes><v8:Value xsi:type="app:ApplicationUsePurpose">PlatformApplication</v8:Value></UsePurposes>
            <ExtendedPresentation/>
          </Properties></Form>
          """);
        string layout=$"""
          <Form xmlns="http://v8.1c.ru/8.3/xcf/logform" {Shared}>
            <CommandBarLocation>None</CommandBarLocation>{reportLayout}

            <AutoCommandBar name="" id="-1"><Autofill>false</Autofill></AutoCommandBar>
            <Events><Event name="OnCreateAtServer">ПриСозданииНаСервере</Event></Events>
            <Attributes><Attribute name="{(processor?"Объект":"Отчет")}" id="1">
              <Type><v8:Type>cfg:{objectType}</v8:Type></Type><MainAttribute>true</MainAttribute>
            </Attribute></Attributes>
          </Form>
          """;
        var root=Path.Combine(parent,$"{(processor?"Обработка":"Отчет")}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..6]}");
        var forms=Path.Combine(root,Name,"Forms");
        var ext=Path.Combine(forms,form,"Ext");
        var mod=Path.Combine(ext,"Form");
        Directory.CreateDirectory(mod);
        XDocument.Parse(report).Save(Path.Combine(root,Name+".xml"));
        XDocument.Parse(descriptor).Save(Path.Combine(forms,form+".xml"));
        XDocument.Parse(layout).Save(Path.Combine(ext,"Form.xml"));
        File.WriteAllText(Path.Combine(mod,"Module.bsl"),code,new UTF8Encoding(true));
        return root;
    }
}
