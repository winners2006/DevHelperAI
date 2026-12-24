using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace DeskGuide;

public record CurrentGoal(string Task="",Lang Language=Lang.Auto);

public sealed class WatchMemory(string directory)
{
    string FileName=>Path.Combine(directory,"current-task.bin");
    public CurrentGoal Load(){
        if(!File.Exists(FileName))return new();
        var data=ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser);
        var goal=JsonSerializer.Deserialize<CurrentGoal>(data);
        if(goal?.Task==null || !Enum.IsDefined(goal.Language))throw new InvalidDataException();
        return goal;
    }
    public void Save(CurrentGoal goal){
        if(string.IsNullOrWhiteSpace(goal.Task) && goal.Language==Lang.Auto){File.Delete(FileName);return;}
        Directory.CreateDirectory(directory);
        var tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            var data=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(goal),null,DataProtectionScope.CurrentUser);
            File.WriteAllBytes(tmp,data);
            File.Move(tmp,FileName,true);
        }
        finally{File.Delete(tmp);}
    }
}

public partial class MainWindow
{
    WatchMemory? memory;
    readonly DispatcherTimer saveTimer=new(){Interval=TimeSpan.FromMilliseconds(500)};
    bool restoring=true,dirty;
    void InitMemory(string directory){
        memory=new(directory);
        try{
            var goal=memory.Load();
            CodeTask.Text=goal.Task;
            if(goal.Task.Length>0)MemoryHint.Text=Ui.T("Задача восстановлена");
            CodeLang.SelectedIndex=(int)goal.Language;
        }
        catch{Status.Text=Ui.T("Не удалось восстановить задачу. Проверьте доступ к профилю Windows.");}
        saveTimer.Tick+=(_,_)=>FlushGoal();
        restoring=false;
    }
    void FlushGoal(){
        saveTimer.Stop();
        if(!dirty||memory==null)return;
        try{
            memory.Save(new(CodeTask.Text,(Lang)CodeLang.SelectedIndex));
            dirty=false;
            MemoryHint.Text=CodeTask.Text.Length==0?Ui.T("Память задачи"):Ui.T("Задача сохранена");
        }
        catch{MemoryHint.Text=Ui.T("Не сохранено");Status.Text=Ui.T("Не удалось сохранить или удалить задачу в профиле Windows.");}
    }
    void GoalChanged(){
        if(restoring)return;
        EndWatch();
        LastRemote=null;
        ResetAnalysis();
        dirty=true;
        MemoryHint.Text=Ui.T("Сохранение…");
        saveTimer.Stop();
        saveTimer.Start();
    }
    void ForgetGoal(object sender,RoutedEventArgs e){
        lastProject="";
        ClearDialogue(sender,e);
        restoring=true;
        CodeTask.IsUndoEnabled=EditorContext.IsUndoEnabled=false;
        CodeTask.Clear();
        CodeLang.SelectedIndex=0;
        EditorContext.Clear();
        CodeTask.IsUndoEnabled=EditorContext.IsUndoEnabled=true;
        restoring=false;
        GoalChanged();
        FlushGoal();
        if(!dirty)Status.Text=Ui.T("Задача и диагностика удалены. Исходник оставлен в редакторе.");
    }
}
