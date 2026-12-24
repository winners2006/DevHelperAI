using System.Runtime.InteropServices;
using DeskGuide;

static class RdmChecks
{
    // Local, off-screen Win32 fixtures. They contain no RDP client and take no focus.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct WindowClass{
        public uint Style;
        public nint Proc;
        public int ClassExtra,WindowExtra;
        public nint Module,Icon,Cursor,Brush,Menu;
        public string Name;
    }
    [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern nint GetModuleHandle(string? name);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern ushort RegisterClass(ref WindowClass c);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool UnregisterClass(string name,nint module);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern nint CreateWindowEx(uint ex,string cls,string text,uint style,int x,int y,int w,int h,nint parent,nint menu,nint module,nint param);
    [DllImport("user32")] static extern bool ShowWindow(nint window,int command);
    [DllImport("user32")] static extern bool DestroyWindow(nint window);
    public static async Task Run(MainWindow owner,Action<bool,string> check){
        var module=GetModuleHandle(null);
        var pid=(uint)Environment.ProcessId;
        var classes=new[]{"UIContainerClass","IHWindowClass_mstscax","OPContainerClass","OPWindowClass_mstscax"};
        var registered=new List<string>();
        var hosts=new List<nint>();
        nint Make(string name,nint parent=0,int top=0){
            bool host=parent==0;
            var h=CreateWindowEx(host?0x08000080u:0,name,"",host?0x80000000u:0x50000000u,
                host?-12000:0,host?-12000:top,800,host?620:520,parent,0,module,0);
            if(h==0)throw new Exception("Не создано тестовое окно RDM");
            if(host){hosts.Add(h);ShowWindow(h,4);}
            return h;
        }
        RdmPane Tab(nint host){
            var group=Make(classes[0],host,80);
            return new(group,Make(classes[1],group),Make(classes[3],Make(classes[2],group)));
        }
        try{
            var proc=NativeLibrary.GetExport(GetModuleHandle("user32.dll"),"DefWindowProcW");
            foreach(var name in classes){
                var cls=new WindowClass{Name=name,Module=module,Proc=proc};
                if(RegisterClass(ref cls)==0)throw new Exception("Не создан тестовый класс "+name);
                registered.Add(name);
            }
            var host=Make("STATIC");var detached=Make("STATIC");
            var first=Tab(host);var second=Tab(host);var single=Tab(detached);
            RdmPane? Current()=>RdpSessions.FindPane(host,pid);
            check(Current()==null,"RDM · две видимые области не объединяются");
            ShowWindow(second.Container,0);
            check(Current()==first && RdpSessions.FindPane(detached,pid)==single,"RDM · вкладка и отдельное окно одного процесса");
            check(RdpSessions.FindPane(host,pid+1)==null && RdpSessions.Inspect(host)==null,"RDM · чужой процесс исключён");
            var a=new RdpWindow(host,pid,10,"Тестовый сервер",first);
            var b=a with{Pane=second};
            var c=a with{Handle=detached,Pane=single};
            check(a.Surface==first.Output && a.Hit(first.Input) && a.Hit(first.Output) && !a.Hit(host) &&
                !a.Hit(second.Input) && !a.Hit(single.Output),"RDM · изображение и мышь ограничены активной вкладкой");
            check(first.HasFocus(first.Input) && !first.HasFocus(host) && !first.HasFocus(0) && !first.HasFocus(second.Input),
                "RDM · фокус ввода, исключение панели и другой вкладки");
            check(a!=b && a.HistoryCaption!=b.HistoryCaption && a.HistoryCaption!=c.HistoryCaption &&
                a.HistoryCaption!=(a with{Started=20}).HistoryCaption,"RDM · одноимённые сеансы и их версии разделены");
            var bounds=new RdpSessions.Box(-800,20,0,650);
            check(bounds.Includes(new(-800,100,0,650)) && !bounds.Includes(new(-801,100,0,650)) &&
                !bounds.Includes(new(-800,100,0,651)),"RDM · координаты на втором мониторе и обрезанная область");
            var part=new RdpSessions.Part(3,2,true,bounds);
            check(RdpSessions.Resolve([part,part with{Input=false,Container=4}])==null &&
                RdpSessions.Resolve([part,part with{Input=false,Area=new(-750,20,0,650)}])==null,
                "RDM · части из разных контейнеров и разные границы исключены");
            var ordinary=new RdpWindow(42,78,101,"Клиент Windows");
            check(ordinary.Surface==ordinary.Handle && ordinary.HistoryCaption==ordinary.Caption &&
                RdpDesktop.Allowed("RemoteDesktopManager") && !RdpDesktop.Allowed("RemoteDesktopManagerOther"),
                "RDM · список клиентов и совместимость истории Windows");
            check(new RdpChoices([a,c],0).Suggested==null && new RdpChoices([a],0,true).Suggested==null &&
                new RdpChoices([ordinary],0).Suggested==ordinary,"RDM · нет догадок при неоднозначности или блокировке");
            var choices=new RdpChoices([c,a],host);
            var dialog=new RdpDialog(owner,"после",Lang.Python,()=>choices);
            try{
                check(dialog.WindowsList.SelectedItem as RdpWindow==a,"RDM · последнее активное окно при открытии");
                dialog.Reload(new(a,"до",RunKey.CtrlF5));
                check(dialog.Copy?.Target==a && dialog.ReplaceRemote.IsEnabled,"RDM · прочитанная версия в исходной вкладке");
                using(var watch=new WatchSession(()=>Current()==first)){
                    using var listener=new FocusListener(watch,a);
                    bool applied=false;
                    await watch.Sample(async _=>{
                        ShowWindow(first.Container,0);
                        ShowWindow(second.Container,4);
                        await Task.Delay(80);
                        return "прошлая вкладка";
                    },_=>applied=true);
                    check(!applied && Current()==second,"RDM · прерывание распознавания при смене вкладки");
                    check(watch.Token.IsCancellationRequested,"RDM · скрытие вкладки отменяет текущий шаг");
                }
                choices=new([b,c],host);
                dialog.Reload(dialog.Copy,true);
                check(dialog.WindowsList.SelectedItem as RdpWindow==b && dialog.Copy==null &&
                    !dialog.ReplaceRemote.IsEnabled && !dialog.RunRemote.IsEnabled,"RDM · новый выбор не наследует команды и текст");
                choices=new([b,c],detached);
                dialog.Reload(new(b,"до",RunKey.F5),true);
                check(dialog.WindowsList.SelectedItem as RdpWindow==c && dialog.Copy==null,"RDM · отдельное окно важнее старой копии");
                choices=new([],0,true);
                dialog.Reload(null,true);
                check(!dialog.ReadRemote.IsEnabled && !dialog.AnalyzeProject.IsEnabled &&
                    dialog.Feedback.Text.Contains("недоступен"),"RDM · недоступное окно не получает команд");
                DestroyWindow(second.Container);
                check(Current()==null,"RDM · закрытие последней видимой вкладки");
            }finally{dialog.Close();}
        }finally{
            foreach(var h in hosts)DestroyWindow(h);
            foreach(var name in registered)UnregisterClass(name,module);
        }
    }
}
