using System.Text.RegularExpressions;
using System.Windows;

namespace DeskGuide;

public sealed partial class RdpDesktop : IEnterprisePort, IDocumentPort
{
    async Task<ProjectFrame> EnterpriseFrame(CancellationToken token){
        Guard();
        var page=await Capture.Project(target.Surface,()=>Active,token,true);
        Guard();
        if(page.Words.Count==0 || EnterpriseRun.Blocked(page))
            throw new InvalidOperationException(Ui.T("Окно 1С не распознано или требует ручного решения."));
        return page;
    }
    Task<ProjectFrame> IEnterprisePort.View(CancellationToken token)=>EnterpriseFrame(token);
    Task IEnterprisePort.Pause(CancellationToken token)=>Task.Delay(450,token);
    async Task IEnterprisePort.Update(ProjectNode last,CancellationToken token){
        if(!last.Matches(await EnterpriseFrame(token)))throw Unstable();
        Chord(0x76,0); // F7
    }
    async Task ClickLabel(ProjectFrame page,ProjectWord word,CancellationToken token){
        await MovePointer(page,word.Left+word.Width/2,word.Top+word.Height/2,token);
        await ClickModulePoint(token);
    }
    internal static ProjectWord LaunchCommand(ProjectFrame before,ProjectFrame menu,ProjectWord service){
        var titles=before.Words.Where(w=>w.Top<service.Top && w.Text.Contains("Конфигуратор",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(titles.Length!=1 || !menu.Words.Contains(titles[0]) || menu.Width!=before.Width || menu.Height!=before.Height)
            throw new InvalidOperationException(Ui.T("Изменился заголовок Конфигуратора."));
        var commands=menu.Words.Where(w=>w.Left>=service.Left-12 && w.Left<=service.Left+135 &&
            w.Top>service.Top+service.Height && w.Top<menu.Height*.78 && !before.Words.Any(old=>old.Text==w.Text) &&
            Regex.IsMatch(w.Text.Trim(),@"^(?:Запустить\s+)?1[СC]\s*:\s*Предприятие(?:\s+Ctrl\s*\+\s*F5)?$",RegexOptions.IgnoreCase)).ToArray();
        return commands.Length==1?commands[0]:throw new InvalidOperationException(Ui.T("В меню «Сервис» не найдена однозначная команда «1С:Предприятие»."));
    }
    async Task IEnterprisePort.LaunchClient(ProjectNode last,CancellationToken token){
        var page=await EnterpriseFrame(token);
        var service=page.Words.Where(w=>w.Top<page.Height*.2 && w.Text=="Сервис").ToArray();
        if(!last.Matches(page) || service.Length!=1)throw new InvalidOperationException(Ui.T("Проверьте заголовок и меню «Сервис» Конфигуратора."));
        await ClickLabel(page,service[0],token);
        var item=LaunchCommand(page,await EnterpriseFrame(token),service[0]);
        var menu=await EnterpriseFrame(token);
        if(item!=LaunchCommand(page,menu,service[0]))throw Unstable();
        await ClickLabel(menu,item,token);
    }
    async Task IEnterprisePort.Perform(ProjectFrame frame,ProjectWord word,TrialStep step,CancellationToken token){
        var fresh=await EnterpriseFrame(token);
        if(!EnterpriseRun.SamePage(frame,fresh) || !fresh.Words.Contains(word))throw Unstable();
        await ClickLabel(fresh,word,token);
    }
    async Task IDocumentPort.Fill(ProjectFrame frame,DocumentInput input,CancellationToken token){
        async Task Verify(){
            if(!EnterpriseRun.SamePage(frame,await EnterpriseFrame(token)))throw Unstable();
        }
        await Verify();
        if(input.Kind==DocumentAction.LeaveAmount){
            Chord(0x09,0); // Tab завершает редактирование ячейки
            return;
        }
        var word=input.Point;
        await MovePointer(frame,word.Left+word.Width/2,word.Top+word.Height/2,token);
        await ClickModulePoint(token,twice:input.Kind is DocumentAction.Pick or DocumentAction.Cell or DocumentAction.Quantity);
        if(input.Kind is DocumentAction.List or DocumentAction.Cell){
            await Verify();
            Chord(0x73,0); // F4, список значений
        }else if(input.Kind==DocumentAction.Quantity){
            if(!Regex.IsMatch(input.Value,@"^\d{1,6}(?:,\d{1,6})?$") || DocumentOptions.Number(input.Value)<=0)
                throw new InvalidOperationException(Ui.T("Не подтверждено количество."));
            await Verify();
            await PasteCore(input.Value,Verify,token);
        }
    }
    async Task<bool> IEnterprisePort.Review(string question,CancellationToken token){
        Guard();
        if(!SetForegroundWindow(owner.Handle))throw Unstable();
        await Task.Delay(240,token);
        if(Capture.GetForegroundWindow()!=owner.Handle || owner.RootVisual is not Window dialog)throw Unstable();
        var answer=MessageBox.Show(dialog,target.Caption+"\n"+question,Ui.T("DeskGuide · Подтверждение в тестовой копии"),
            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No);
        if(answer!=MessageBoxResult.Yes)return false;
        token.ThrowIfCancellationRequested();
        if(!target.Matches() || Capture.GetForegroundWindow()!=owner.Handle || !SetForegroundWindow(target.Handle))throw Unstable();
        await Task.Delay(420,token);
        stamp=focus.Generation;
        Guard();
        return true;
    }
}
