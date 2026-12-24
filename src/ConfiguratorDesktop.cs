using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DeskGuide;

public sealed partial class RdpDesktop : IConfiguratorPort, IModuleCheckPort
{
    async Task ClickModulePoint(CancellationToken token,bool right=false,bool twice=false){
        var down=new MouseInput{Flags=right?8u:2u};
        var up=new MouseInput{Flags=right?16u:4u};
        var input=twice?new[]{down,up,down,up}:new[]{down,up};
        token.ThrowIfCancellationRequested();
        GuardPointer();
        if(SendMouse((uint)input.Length,input,Marshal.SizeOf<MouseInput>())!=input.Length)throw Unstable();
        await Task.Delay(480,token);
    }
    internal static ProjectWord? ModuleCommand(ProjectFrame frame,ProjectNode row,string command){
        if(command=="")return null;
        var entries=frame.Words.Where(w=>w.Left>=row.X-10 && w.Left<row.X+160 &&
            Math.Abs(w.Top-row.Y)<frame.Height*.75 && w.Top>frame.Height*.06 &&
            Regex.Replace(w.Text.Trim(),@"\s+"," ").Equals(command,StringComparison.OrdinalIgnoreCase)).ToArray();
        return entries.Length==1?entries[0]:null;
    }
    async Task OpenCommand(ProjectNode row,ConfiguratorModule module,CancellationToken token){
        var before=await Snapshot(token);
        if(ModuleCommand(before,row,module.Command)!=null)throw new ModuleUnavailable(Ui.T("Пункт уже виден до открытия меню."));
        await PointAt(row,token,true);
        await ClickModulePoint(token,right:true);
        var menu=await Snapshot(token);
        var entry=ModuleCommand(menu,row,module.Command);
        // Меню перекрывает дерево. Заголовок и координаты команды должны оставаться прежними.
        bool SameTitle(ProjectFrame f)=>f.Words.Any(w=>w.Top<f.Height*.21 &&
            w.Text.Contains("Конфигуратор",StringComparison.OrdinalIgnoreCase) &&
            row.Workspace.StartsWith(ConfiguratorModule.Title(w.Text).Base+" · ",StringComparison.Ordinal));
        if(!SameTitle(menu))throw Unstable();
        if(entry==null){
            Chord(0x1B,0);
            await Task.Delay(300,token);
            throw new ModuleUnavailable(Ui.T("Нет однозначной команды «")+module.Command+"».");
        }
        var check=await Snapshot(token);
        if(!SameTitle(check) || ModuleCommand(check,row,module.Command)!=entry)throw Unstable();
        await MovePointer(check,entry.Left+entry.Width/2,entry.Top+entry.Height/2,token);
        await ClickModulePoint(token);
    }
    async Task IConfiguratorPort.OpenModule(ProjectNode row,ConfiguratorModule module,CancellationToken token){
        if(module.Command!="")await OpenCommand(row,module,token);
        else{
            await PointAt(row,token,true);
            await ClickModulePoint(token,twice:true);
        }
        var document=module.Document(row.Workspace);
        bool switched=false;
        for(int attempt=0;attempt<4;attempt++){
            var frame=await Snapshot(token);
            var tree=ProjectTree.Parse(frame);
            if(ConfiguratorModule.Stable(tree,row.Workspace)){
                if(!switched && module.FormTitle(tree.ActiveFile) && ConfiguratorModule.Tab(frame) is {} tab){
                    await MovePointer(frame,tab.Left+tab.Width/2,tab.Top+tab.Height/2,token);
                    await ClickModulePoint(token);
                    switched=true;
                    continue;
                }
                if(document.Matches(frame)){
                    if(ConfiguratorModule.CodeLine(frame) is {} line){
                        await MovePointer(frame,line.Left+Math.Min(35,line.Width/2),line.Top+line.Height/2,token);
                        await ClickModulePoint(token);
                    }
                    return;
                }
            }
            await Task.Delay(280,token);
        }
        throw new ModuleUnavailable(Ui.T("Не удалось подтвердить заголовок модуля. Разверните его окно в Конфигураторе."));
    }

    static ProjectWord? TextMenu(ProjectFrame frame){
        var choices=frame.Words.Where(w=>w.Top<frame.Height*.20 && w.Left<frame.Width*.8 &&
            w.Text.Trim().Equals("Текст",StringComparison.OrdinalIgnoreCase)).ToArray();
        return choices.Length==1?choices[0]:null;
    }
    internal static ProjectWord? CheckCommand(ProjectFrame frame,int left){
        var choices=frame.Words.Where(w=>w.Left>=left-25 && w.Left<=left+115 &&
            Regex.IsMatch(w.Text.Trim(),@"^(?:Синтаксический\s+контроль(?:\s+модуля)?|Проверка\s+модуля|Проверить\s+модуль)(?:\s+(?:(?:Ctrl|Shift|Alt)\s*\+\s*)*F\d{1,2})?$",RegexOptions.IgnoreCase)).ToArray();
        return choices.Length==1?choices[0]:null;
    }
    async Task<ProjectFrame> IModuleCheckPort.StartCheck(ProjectNode node,CancellationToken token){
        var before=await Snapshot(token);
        if(node.Module==null || !node.Matches(before) || TextMenu(before) is not {} menu ||
            CheckCommand(before,menu.Left)!=null)
            throw new ModuleUnavailable(Ui.T("Проверьте заголовок модуля и видимость меню «Текст»."));
        var next=await Snapshot(token);
        if(!node.Matches(next) || TextMenu(next)!=menu)throw Unstable();
        await MovePointer(next,menu.Left+menu.Width/2,menu.Top+menu.Height/2,token);
        await ClickModulePoint(token);
        var expanded=await Snapshot(token);
        var item=CheckCommand(expanded,menu.Left);
        bool ActiveTitle(ProjectFrame f){
            var titles=f.Words.Where(w=>w.Top<f.Height*.21 && Regex.IsMatch(w.Text,@"\bКонфигуратор\b",RegexOptions.IgnoreCase)).ToArray();
            return titles.Length==1 && before.Words.Contains(titles[0]);
        }
        if(!ActiveTitle(expanded))throw Unstable();
        if(item==null || item.Top<=menu.Top+menu.Height/2){
            Chord(0x1B,0);
            await Task.Delay(300,token);
            throw new ModuleUnavailable(Ui.T("В меню «Текст» нет однозначной команды проверки модуля."));
        }
        var check=await Snapshot(token);
        if(!ActiveTitle(check) || CheckCommand(check,menu.Left)!=item)throw Unstable();
        await MovePointer(check,item.Left+Math.Min(70,item.Width/2),item.Top+item.Height/2,token);
        await ClickModulePoint(token);
        return before;
    }
}
