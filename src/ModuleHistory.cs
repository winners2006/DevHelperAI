using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
namespace DeskGuide;

// Путь и роль хранятся явно. Координаты узлов из старого сеанса не используются.
internal sealed record SavedModule(ConfiguratorModule Address,string Before,string After);
internal sealed record ModuleStamp(Guid Id,DateTimeOffset Created,string Caption,string Workspace,string Action,
    int Count,string? Uncertain,bool Completed,bool Readable=true)
{
    public override string ToString()=>!Readable?Ui.T("Недоступная запись · ")+Id.ToString("N")[..8]:
        (Ui.IsEnglish ? $"{Created.LocalDateTime:dd.MM.yyyy HH:mm:ss}   ·   {Action}   ·   {Count} modules\n{Workspace}" : $"{Created.LocalDateTime:dd.MM.yyyy HH:mm:ss}   ·   {Action}   ·   {Count} мод.\n{Workspace}")+
        (!Completed?Ui.T("  ·  Нужна сверка"):"");
}
internal sealed record ModuleVersion(Guid Id,DateTimeOffset Created,string Caption,string Workspace,string Action,
    SavedModule[] Items,string[]? Verified=null,string? Uncertain=null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ModuleStamp Stamp=>new(Id,Created,Caption,Workspace,Action,Items.Length,Uncertain,Verified?.Length==Items.Length);
    public bool Available(SavedModule item)=>Verified==null || Verified.Contains(item.Address.Id) || item.Address.Id==Uncertain;
    public BatchPatch Reverse(SavedModule item)=>new(item.Address.Document(Workspace),item.After,item.Before);
}

internal sealed class ModuleHistory(string directory)
{
    readonly string folder=Path.Combine(directory,"module-versions");
    static readonly byte[] Entropy="DeskGuide.1C.v1"u8.ToArray();
    string FileName(Guid id)=>Path.Combine(folder,id.ToString("N")+".bin");
    public ModuleVersion Begin(string caption,string action,IReadOnlyList<BatchPatch> items){
        var version=new ModuleVersion(Guid.NewGuid(),DateTimeOffset.UtcNow,caption,items[0].Node.Workspace,action,
            items.Select(p=>new SavedModule(p.Node.Module!,p.Before,p.After)).ToArray());
        Store(version);
        return version;
    }
    public void Finish(ModuleVersion version,BatchResult result)=>
        Store(version with{Verified=result.Done.ToArray(),Uncertain=result.Uncertain});
    void Store(ModuleVersion version){
        try{
            Directory.CreateDirectory(folder);
            var file=FileName(version.Id);
            var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                byte[] data=JsonSerializer.SerializeToUtf8Bytes(version);
                byte[] encrypted;
                try{encrypted=ProtectedData.Protect(data,Entropy,DataProtectionScope.CurrentUser);}
                finally{CryptographicOperations.ZeroMemory(data);}
                using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    output.Write(encrypted);
                    output.Flush(true);
                }
                File.Move(tmp,file,true);
            }finally{File.Delete(tmp);}
        }catch(Exception ex){throw new InvalidOperationException(Ui.T("Не удалось сохранить защищённую версию 1С. Проверьте место на диске и профиль Windows."),ex);}
    }
    public ModuleVersion Load(Guid id){
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(FileName(id)),Entropy,DataProtectionScope.CurrentUser);
        try{
            var v=JsonSerializer.Deserialize<ModuleVersion>(bytes);
            if(v==null || v.Id!=id || v.Items.Length==0 || v.Items.Any(m=>!ConfiguratorModule.FromPath(m.Address.TreePath).Contains(m.Address)))
                throw new InvalidDataException();
            return v;
        }finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    public List<ModuleStamp> List(){
        List<ModuleStamp> list=new();
        if(!Directory.Exists(folder))return list;
        foreach(string name in Directory.EnumerateFiles(folder,"*.bin")){
            if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(name),"N",out var id))continue;
            try{list.Add(Load(id).Stamp);}
            catch(Exception){list.Add(new(id,default,"","","",0,null,false,false));}
        }
        return list.OrderByDescending(s=>s.Created).ToList();
    }
    public void Delete(Guid id)=>File.Delete(FileName(id));
}
