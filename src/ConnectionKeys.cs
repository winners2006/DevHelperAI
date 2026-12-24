using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DeskGuide;

internal sealed class ConnectionKeys(string root)
{
    static byte[] Scope(Mode mode,string url){
        if(mode is not (Mode.Server or Mode.Cloud))throw new ArgumentException(Ui.T("Выберите облако или свой сервер."));
        var endpoint=Providers.Endpoint(mode,url);
        return SHA256.HashData(Encoding.UTF8.GetBytes($"DeskGuide/API/{mode}/{endpoint.AbsoluteUri}"));
    }
    string PathFor(byte[] scope)=>Path.Combine(root,"connections",Convert.ToHexString(scope)+".key");
    internal string Read(Mode mode,string url){
        var scope=Scope(mode,url);
        string path=PathFor(scope);
        byte[] encrypted;
        try{encrypted=File.ReadAllBytes(path);}
        catch(Exception e) when(e is FileNotFoundException or DirectoryNotFoundException){return "";}
        var bytes=ProtectedData.Unprotect(encrypted,scope,DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(bytes);}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    internal void Remove(Mode mode,string url){
        try{File.Delete(PathFor(Scope(mode,url)));}
        catch(DirectoryNotFoundException){}
    }
    internal void Save(Mode mode,string url,string key){
        if(string.IsNullOrWhiteSpace(key))return;
        var scope=Scope(mode,url);
        string path=PathFor(scope);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        var bytes=Encoding.UTF8.GetBytes(key.Trim());
        try{
            File.WriteAllBytes(tmp,ProtectedData.Protect(bytes,scope,DataProtectionScope.CurrentUser));
            File.Move(tmp,path,true);
        }finally{
            CryptographicOperations.ZeroMemory(bytes);
            File.Delete(tmp);
        }
    }
}
