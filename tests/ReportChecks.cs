using DeskGuide;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

static class ReportChecks
{
    public static async Task Run(MainWindow win, string root, Action<bool,string> check, Action<string> render, string[] args)
    {
        var ctx=new OneCContext();
        ctx.Read("Удалённый рабочий стол\nПлатформа 1С:Предприятие 8.3 (8.3.25.1234)");
        check(ctx.Configuration=="" && ctx.Version=="","заголовок RDP не считается конфигурацией");
        ctx.Read("Конфигурация\nОткрыть конфигурацию\nСправочники");
        check(ctx.Configuration=="","команда меню не является именем конфигурации");
        const string about="О программе\n1С:Предприятие 8.3 (8.3.25.1234)\nКонфигурация:\nБухгалтерия предприятия, редакция 3.0 (3.0.164.11)\nПользователь: СекретныйТекст";
        ctx.Read(about);
        check(ctx.Configuration=="Бухгалтерия предприятия" && ctx.Version=="3.0.164.11","версия конфигурации отдельно от платформы");
        ctx.Read("Документ.РеализацияТоваровУслуг\nРеквизиты\nСуммаДокумента\nОрганизация");
        var code=ctx.Generate();
        check(ctx.Documents.Contains("РеализацияТоваровУслуг") && ctx.Fields.Contains("СуммаДокумента")
              && code.Contains("РеализацияТоваровУслуг")&&!code.Contains("СекретныйТекст"),"признаки двух экранов без исходного текста");
        check(code.Contains("Метаданные.Документы")&&code.Contains("Реквизиты.Найти")&&code.Contains("КонецДня(")
           &&code.Contains(".Проведен")&&code.Contains("НачалоДня(")&&!code.Contains("@@"),"проверки BSL и интервал");
        ctx.Read("Конфигурация: Управление торговлей, редакция 11 (11.5.15.1)");
        check(ctx.Conflict,"запрет смешивания конфигураций");
        try{ctx.Generate();throw new Exception("Смешаны конфигурации");}catch(InvalidOperationException){}
        ctx=new();
        ctx.Read("Конфигурация: Управление торговлей, редакция 11 (11.5.15.1)");
        check(ctx.Configuration=="Управление торговлей","распознавание УТ");
        ctx.Read("Документ.РеализацияТоваров\nДокумент.РеализацияТоваровУслуг");
        check(ctx.Conflict,"два возможных документа");
        ctx=new();
        ctx.Read("Конфигурация: \" ; Выполнить(Вред); //\nДокумент.РеализацияТоваров; Выполнить(Вред);");
        check(!ctx.Generate().Contains("Вред"),"текст окна не исполняется");
        var card=new Border{Background=System.Windows.Media.Brushes.White,Width=1070,Height=300,
            Child=new TextBlock{FontSize=27, Margin=new Thickness(22), Text="О программе\nКонфигурация: Бухгалтерия предприятия, редакция 3.0 (3.0.164.11)\nДокумент.РеализацияТоваровУслуг\nОрганизация\nСуммаДокумента"}};
        card.Measure(new Size(1070,300)); card.Arrange(new Rect(0,0,1070,300));card.UpdateLayout();
        var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(1070,300,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(card);
        var fromImage=new OneCContext();
        var recognized=await Capture.ExtractImage(bmp,default);
        Console.WriteLine(recognized);
        fromImage.Read(recognized);
        check(fromImage.Configuration=="Бухгалтерия предприятия" && fromImage.Documents.Count==1 &&
            fromImage.Fields.Count>=1,"изображение → сведения о конфигурации, документ и реквизиты");
        var tabs=(TabControl)win.FindName("Tabs");
        var input=(TextBox)win.FindName("Input");
        var output=(TextBox)win.FindName("ReportCode");
        var status=(TextBlock)win.FindName("Status");
        void Click(string name)=>((Button)win.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach(var ask in new[]{"Написать отчёт по проведённым реализациям товаров за период.",
            "Подготовить отчёт по проведённым реализациям товаров за период.",
            "Подготовить отчёт по проведённым реализациям товаров.\nНачало периода 01.12.2026\nКонец периода 31.12.2026"}){
            tabs.SelectedIndex=0;
            input.Text=about+"\n"+ask;
            Click("Run");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            check(tabs.SelectedItem==win.FindName("ReportTab") && output.Text.Contains("ПриСозданииНаСервере") &&
                status.Text.Contains(".bsl"),"отчёт без внешнего вызова: "+ask.Split('\n')[0]);
        }
        check(Directory.GetFiles(Path.Combine(root,"Черновики"),"*.bsl").Length==3,"три исходных файла BSL");
        input.Text="Документ.РеализацияТоваровУслуг\nОрганизация\nКонтрагент\nСуммаДокумента";
        Click("UseEvidence");Click("BuildOneC");
        if(args.Length>0)File.WriteAllText(Path.Combine(args[0],"with-screen.bsl"),output.Text);
        render("oneC");
        Click("ResetOneC");
        check(output.Text=="" && ((TextBlock)win.FindName("ConfigText")).Text.Contains("определена"),"сброс сеанса 1С");
        Click("BuildOneC");
        if(args.Length>0)File.WriteAllText(Path.Combine(args[0],"universal.bsl"),output.Text,new System.Text.UTF8Encoding(true));
        check(output.Text.Contains("Метаданные.Имя"),"универсальная форма без подсказок");
    }
}
