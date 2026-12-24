using DeskGuide;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

static class CloudChecks
{
    public static async Task Run(MainWindow win,string root,Action<bool,string> check,Action<string> render)
    {
        var picker=win.CloudPicker;
        var expected=new[]{
            ("https://api.openai.com/v1","gpt-5-mini"),
            ("https://api.anthropic.com/v1","claude-haiku-5-5"),
            ("https://api.deepseek.com","deepseek-flash"),
            ("https://generativelanguage.googleapis.com/v1beta/openai","gemini-helium"),
            ("https://api.mistral.ai/openai/v1","mistral-small-latest")
        };
        void Save()=>win.SaveLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var storage=new Storage(root);
        check(win.CloudArea.IsVisible && picker.Items.Count==expected.Length+1 && picker.SelectedIndex==0,"Облако · видимый список и профиль по умолчанию");
        var stub=new Stub();
        using var http=new HttpClient(stub);
        for(int i=0;i<expected.Length;i++){
            picker.SelectedIndex=i;
            var (url,model)=expected[i];
            check(win.Address.IsReadOnly && win.Address.Text==url && win.Model.Text==model && win.Token.Password=="","Облако · параметры и пустой ключ · "+model);
            if(i==1)render("cloud");
            win.Token.Password="cloud-test-"+i;
            Save();
            var o=storage.Load();
            var count=stub.Count;
            Task<Draft?> Ask(Func<Providers.Request,bool> approve)=>Providers.Analyze(o,"Проба",win.Token.Password,approve,default,http);
            check(await Ask(_=>false)==null && stub.Count==count,"Облако · отмена · "+model);
            string preview="";
            var result=await Ask(r=>{preview=r.Json;return true;});
            using var payload=JsonDocument.Parse(stub.Payload);
            check(stub.Count==count+1 && result?.Body=="Тест" && stub.Url==url+"/chat/completions" &&
                payload.RootElement.GetProperty("model").GetString()==model && stub.Auth=="cloud-test-"+i &&
                preview==stub.Payload && !preview.Contains("cloud-test-"),"Облако · адрес, модель, ключ и просмотр · "+model);
        }
        picker.SelectedIndex=0;
        check(win.Token.Password=="cloud-test-0","Облако · возврат ключа только своему сервису");
        win.Modes.SelectedIndex=(int)Mode.Ollama;
        check(win.CloudArea.Visibility==Visibility.Collapsed && win.Address.IsReadOnly,"Ollama · без облачного списка");
        win.Modes.SelectedIndex=(int)Mode.Economy;
        check(win.CloudArea.Visibility==Visibility.Collapsed,"Экономный · без облачного списка");
        win.Modes.SelectedIndex=(int)Mode.Cloud;
        check(picker.SelectedIndex==4 && win.Token.Password=="cloud-test-4","Облако · сохранённый сервис восстанавливает свой ключ");
        void Reload(int index){
            var copy=new MainWindow(root);
            try{
                check(copy.CloudPicker.SelectedIndex==index && copy.Address.Text==win.Address.Text &&
                    copy.Model.Text==win.Model.Text && copy.Token.Password==win.Token.Password && copy.Token.Password!="" &&
                    !File.ReadAllText(Path.Combine(root,"settings.json")).Contains("cloud-test-"),"Облако · восстановление защищённого ключа · "+index);
            }finally{copy.Close();}
        }
        win.Model.Text="my-model";win.Token.Password="cloud-test-known";Save();Reload(4);
        picker.SelectedIndex=expected.Length;
        check(!win.Address.IsReadOnly && win.Address.Text=="" && win.Model.Text=="" && win.Token.Password=="","Облако · ручная настройка");
        win.Address.Text="https://custom.invalid/v1";win.Model.Text="custom";
        win.Token.Password="cloud-test-custom";Save();Reload(expected.Length);
        var vault=new ConnectionKeys(root);
        check(vault.Read(Mode.Cloud,"https://custom.invalid/v1/chat/completions")=="cloud-test-custom" &&
            vault.Read(Mode.Server,"https://custom.invalid/v1")=="" && vault.Read(Mode.Cloud,"https://custom.invalid/v2")=="",
            "Ключ · привязка к режиму и конечному адресу");
        check(Directory.GetFiles(Path.Combine(root,"connections")).All(f=>!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f)).Contains("cloud-test-")),
            "Ключ · на диске нет открытого текста");
        win.RemoveKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(win.Token.Password=="" && vault.Read(Mode.Cloud,"https://custom.invalid/v1")=="" &&
            vault.Read(Mode.Cloud,expected[4].Item1)=="cloud-test-known","Ключ · удаление только выбранного ключа и замена");
        var damaged=Path.Combine(root,"damaged");
        new Storage(damaged).Save(storage.Load());
        new ConnectionKeys(damaged).Save(Mode.Cloud,"https://custom.invalid/v1","test-damage");
        File.WriteAllBytes(Directory.GetFiles(Path.Combine(damaged,"connections")).Single(),[1,2,3]);
        var retry=new MainWindow(damaged);
        check(retry.Token.Password=="" && retry.KeyInfo.Text.Contains("Не удалось"),"Ключ · повреждённый файл не используется");
        retry.Close();
        win.Address.Text="http://custom.invalid/v1";Save();
        check(win.Token.Password=="" && storage.Load().CloudUrl=="https://custom.invalid/v1","Облако · сброс при ручной смене и запрет HTTP");
        check(CloudPreset.Match("https://api.openai.com/v1/chat/completions/")==CloudPreset.Default &&
            CloudPreset.Match("https://api.openai.com/other")==CloudPreset.Custom &&
            CloudPreset.Match("ошибка")==CloudPreset.Custom,"Облако · распознавание сохранённых адресов");
        win.Modes.SelectedIndex=(int)Mode.Server;
        check(win.CloudArea.Visibility==Visibility.Collapsed && !win.Address.IsReadOnly,"Свой сервер · отдельная настройка");
        var reopened=new MainWindow(root);
        check(reopened.Token.Password=="example-secret","Ключ · свой сервер после перезапуска");
        reopened.Close();
        string separate=Path.Combine(root,"first-use");
        var first=new MainWindow(separate);
        first.Modes.SelectedIndex=(int)Mode.Cloud;
        first.Token.Password="first-use-test";
        first.ReadModel();
        first.Close();
        var second=new MainWindow(separate);
        check(second.Token.Password=="first-use-test","Ключ · сохранение при первом использовании");
        second.Close();
    }
}
