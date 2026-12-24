using DeskGuide;
using System.Net.Http;

static class DialogueChecks
{
    public static async Task Run(Action<bool,string> check){
        var options=new Options{Mode=Mode.Server,ServerUrl="https://test.invalid",ServerModel="test"};
        var stub=new Stub{Reply="Рассмотрим округление."};
        using var http=new HttpClient(stub);
        var chat=new Dialogue();
        check(await chat.Ask(options,"Цена?","","",_=>false,default,http)==null && stub.Count==0,"отказ от передачи реплики");
        var phrases=new Queue<string>(new[]{"Цена?","А как именно?","Стоп!"});
        var events=new List<string>();
        await Dialogue.Loop(t=>{events.Add("слушаю");return Task.FromResult(phrases.Dequeue());},
            (q,t)=>chat.Ask(options,q,"","",_=>true,t,http),
            async (a,t)=>{await Task.Yield();events.Add("ответ");},default);
        check(stub.Count==2 && stub.Payload.Contains("округление") && stub.Payload.Contains("как именно") &&
            string.Join(",",events)=="слушаю,ответ,слушаю,ответ,слушаю","две реплики с памятью, ожидание и локальный стоп");
        chat.Clear();
        await chat.Ask(options,"Новый вопрос","","",_=>true,default,http);
        check(!stub.Payload.Contains("округление"),"очистка контекста");
        var files=Enumerable.Range(0,7).Select(i=>new ProjectMatch(
            new ProjectNode($"f{i}.py",$"src/f{i}.py",EditorKind.VsCode,"Shop",20,20),1,10,"тест","x = "+i)).ToArray();
        stub.Reply="""{"edits":[{"id":0,"before":"x = 0","after":"x = 10"},{"id":6,"before":"x = 6","after":"x = 16"}]}""";
        string preview="";
        var proposed=await Providers.Propose(options,"прибавить 10",files,"",req=>{preview=req.Json;return true;},default,http);
        check(proposed?.Count==2 && proposed[1].After=="x = 16" && preview==stub.Payload && preview.Contains("f6.py"),"ИИ · две правки и полный предпросмотр запроса на семь файлов");
        int before=stub.Count;
        check(await Providers.Propose(options,"задача",files,"",req=>false,default,http)==null && stub.Count==before,"пакет не отправляется без согласия");
        stub.Reply="""{"edits":[{"id":8,"before":"x","after":"y"}]}""";
        try{await Providers.Propose(options,"задача",files,"",req=>true,default,http);throw new Exception("чужой ID принят");}
        catch(System.IO.InvalidDataException){check(true,"модель не может добавить неизвестный файл");}
        stub.Reply="""{"edits":[]}""";
        var large=files.Select(f=>f with{Text=new string('a',12000)}).ToList();
        before=stub.Count;
        await Providers.Propose(options,"задача",large,"",req=>true,default,http);
        check(stub.Count==before+files.Length && stub.Payload.Contains("ID 6"),"разбиение по объёму, обработан последний файл");
        using var stop=new CancellationTokenSource();
        try{
            await Dialogue.Loop(t=>{stop.Cancel();return Task.FromResult("вопрос");},
                (q,t)=>throw new Exception("отправка после отмены"),(a,t)=>Task.CompletedTask,stop.Token);
            throw new Exception("отмена не сработала");
        }catch(OperationCanceledException){check(true,"остановка голосового цикла до отправки");}
        check(!Dialogue.Stop("добавь кнопку стоп"),"команда остановки только отдельной фразой");
    }
}
