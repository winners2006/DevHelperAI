using DeskGuide;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class RemoteChecks
{
    class Fake : IRemotePort
    {
        public bool Active{get;set;}=true;
        public string Text="print(1)\n";
        public string Screen="main.py - Visual Studio Code\nNameError: old";
        public readonly List<string> Events=new();
        public bool Alter,Switch;
        public Task Focus(CancellationToken token){Events.Add("focus");return Task.CompletedTask;}
        public Task<string> Read(CancellationToken token){
            Events.Add("read");
            if(Switch)Active=false;
            return Task.FromResult(Text);
        }
        public Task<string> Look(CancellationToken token)=>Task.FromResult(Screen);
        public Task Paste(string value,CancellationToken token){
            Events.Add("paste");Text=Alter?value+" ":value;return Task.CompletedTask;
        }
        public Task Save(CancellationToken token){Events.Add("save");return Task.CompletedTask;}
        public void Launch(RunKey key){Events.Add(key.ToString());}
        public void Collapse(){Events.Add("collapse");}
    }
    public static async Task Run(MainWindow win,Action<bool,string> check,string? path)
    {
        const string before="print(1)\n",after="print(2)\r\n";
        var fake=new Fake();
        RemoteStep Edit()=>new(RemoteAction.Replace,before,after);
        async Task Reject(RemoteStep step,Fake port,string label,CancellationToken ct=default){
            try{await step.Execute(port,()=>true,ct);throw new Exception(label);}
            catch(Exception e) when(e is InvalidOperationException or OperationCanceledException){check(true,label);}
        }
        check(await Edit().Execute(fake,()=>false,default)==null && fake.Events.Count==0,"отказ не вызывает ввод или захват");
        var read=new RemoteStep(RemoteAction.Read);
        var result=await read.Execute(fake,()=>true,default);
        check(result!.Text==before && result.Profile==RunKey.CtrlF5 && fake.Events.SequenceEqual(new[]{"focus","read","collapse"}),"чтение текущего файла");
        await Reject(read,fake,"одноразовое разрешение");
        fake=new(){Text="print(3)"};
        await Reject(Edit(),fake,"документ изменился");
        check(!fake.Events.Contains("paste"),"нет замены изменённого файла");
        fake=new(){Switch=true};
        await Reject(Edit(),fake,"смена фокуса во время сверки");
        check(!fake.Events.Contains("paste"),"нет ввода после смены фокуса");
        await Reject(Edit(),new Fake{Text=""},"пустой буфер");
        await Reject(Edit(),new Fake(),"отмена операции",new CancellationToken(true));
        fake=new(){Alter=true};
        await Reject(Edit(),fake,"вставка отличается при контрольном чтении");
        check(fake.Events.Count(x=>x=="paste")==1 && !fake.Events.Contains("save"),"нет повтора или сохранения");
        fake=new();
        var replaced=await Edit().Execute(fake,()=>true,default);
        check(replaced!.Text==after && fake.Events.SequenceEqual(new[]{"focus","read","paste","read","collapse"}),"одна вставка и проверка без запуска");
        check(!RemoteStep.Same("  x","\tx")&&RemoteStep.Same("a\n","a\r\n"),"отступы сравниваются точно");
        var run=new RemoteStep(RemoteAction.Run,"print(2)\n",Key:RunKey.CtrlF5,SaveFirst:true);
        fake.Events.Clear();
        var start=await run.Execute(fake,()=>true,default);
        check(fake.Events.SequenceEqual(new[]{"focus","read","collapse","save","read","collapse","CtrlF5"}),"проверка перед сохранением и повторная сверка перед запуском");
        await Reject(run,fake,"запуск не повторяется");
        await Reject(new RemoteStep(RemoteAction.Run,before),new Fake(),"без команды запуск невозможен");
        await Reject(new RemoteStep(RemoteAction.Run,before,Key:RunKey.F5),fake,"запуск при подмене запрещён");
        check(!fake.Events.Contains("F5"),"нет команды при неверном тексте");
        check(RemoteStep.Guess("file.py - PyCharm")==RunKey.ShiftF10 && RemoteStep.Guess("Решение Microsoft Visual Studio")==RunKey.CtrlF5 &&
            RemoteStep.Guess("Конфигуратор")==RunKey.F5 && RemoteStep.Guess("console")==RunKey.None,"выбор команды для разных редакторов");
        var gate=new RunDiagnostics(start!.Baseline);
        check(!gate.NewError("NameError: old"),"старый вывод не считается новой ошибкой");
        check(gate.NewError("NameError: old\nSyntaxError: expected ':'"),"новая ошибка в панели");
        check(!gate.NewError("running") && gate.NewError("NameError: old"),"ошибка повторилась после очистки вывода");
        check(!new RunDiagnostics("main.py").TakeFix(before,false),"без согласия нет предложения модели");
        check(!new RunDiagnostics("",before).TakeFix(before,false),"нет запроса при недоступном исходном снимке");
        check(!new RunDiagnostics("main.py",before).TakeFix(after,false),"смена кода отменяет запрос");
        check(!new RunDiagnostics("main.py",before).TakeFix(before,true),"локальное предложение исключает вызов модели");
        var approved=new RunDiagnostics("main.py",before);
        check(approved.TakeFix(before,false) && !approved.TakeFix(before,false),"одно разрешение на одно предложение");
        var python="def plus(x)\n    return x+1";
        var fixedCode=WatchAnalysis.TryRepair(python,Lang.Python,"SyntaxError: expected ':'")!;
        fake=new(){Text=python};
        await new RemoteStep(RemoteAction.Replace,python,fixedCode).Execute(fake,()=>true,default);
        check(fake.Text.Contains("plus(x):") && !fake.Events.Contains("CtrlF5"),"подтверждённое исправление без повторного запуска");
        var keyMethod=typeof(RdpDesktop).GetMethod("Key",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!;
        byte[] Layout(ushort key,bool up){
            var native=keyMethod.Invoke(null,new object[]{key,up})!;
            int length=System.Runtime.InteropServices.Marshal.SizeOf(native);
            var ptr=System.Runtime.InteropServices.Marshal.AllocHGlobal(length);
            try{
                System.Runtime.InteropServices.Marshal.StructureToPtr(native,ptr,false);
                byte[] bytes=new byte[length];
                System.Runtime.InteropServices.Marshal.Copy(ptr,bytes,0,length);
                return bytes;
            }finally{System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);}
        }
        var down=Layout(0x11,false);
        var up=Layout(0x11,true);
        check(down.Length==40 && BitConverter.ToInt32(down,0)==1 && BitConverter.ToUInt16(down,8)==17 &&
            BitConverter.ToInt32(down,12)==0 && BitConverter.ToInt32(up,12)==2 && BitConverter.ToInt32(up,16)==0,"структура INPUT x64 для нажатия и отпускания");
        check(BitConverter.ToInt32(Layout(0x27,true),12)==3,"отпускание расширенной клавиши");
        check(!RdpDesktop.Allowed("notepad") && RdpDesktop.Allowed("mstsc") && RdpDesktop.Allowed("msrdc"),"ограничение клиентами RDP");
        check(win.FindName("RemoteButton") is Button,"панель агента доступна");
        await RdmChecks.Run(win,check);
        var sample=new RdpWindow(12,10,100,"RDM · сеанс 1 · Тестовый сервер",new(13,14,15));
        var view=new RdpDialog(win,after,Lang.Python,()=>new([sample],sample.Handle)){ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000};
        view.Show();view.UpdateLayout();
        check(!((Button)view.FindName("RunRemote")).IsEnabled && !((Button)view.FindName("ReplaceRemote")).IsEnabled,"до чтения запрещены запись и запуск");
        if(path!=null){
            var bmp=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(view);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var file=File.Create(Path.Combine(path,"remote.png"));encoder.Save(file);
        }
        view.Close();
    }
}
