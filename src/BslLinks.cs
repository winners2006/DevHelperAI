using System.Text.RegularExpressions;

namespace DeskGuide;

// Только статические ссылки. Вызовы через значение переменной не связываем по одному имени.
internal static class BslLinks
{
    internal record Call(string Name,string[] Prefix,int Line);
    internal sealed class Routine(string name,int line,bool export){
        public string Name {get;}=name;
        public int Line {get;}=line;
        public bool Export {get;}=export;
        public List<Call> Calls {get;}=new();
    }
    internal record Source(ProjectNode Node,string Text,List<Routine> Routines){
        public ConfiguratorModule Module=>Node.Module!;
    }
    static readonly Regex Declaration=new(@"(?im)^[ \t]*(?:(?:Асинх|Async)\s+)?(?:Процедура|Функция|Procedure|Function)\s+(?<name>[\p{L}_]\w*)\s*\([^)]*\)\s*(?<export>Экспорт\b|Export\b)?");
    static readonly Regex End=new(@"(?im)^[ \t]*(?:КонецПроцедуры|КонецФункции|EndProcedure|EndFunction)\b");
    static readonly Regex Tokens=new(@"[\p{L}_]\w*|[^\s]");
    static bool Eq(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);

    static string Clean(string source){
        var chars=source.ToCharArray();
        bool literal=false,comment=false;
        for(int i=0;i<chars.Length;i++){
            char c=chars[i];
            if(c=='\n'){comment=false;continue;}
            if(!literal && c=='/' && i+1<chars.Length && chars[i+1]=='/')comment=true;
            if(!comment && c=='"'){
                literal=!literal; // удвоенная кавычка дважды меняет состояние
                chars[i]=' ';
            }
            if(comment || literal)chars[i]=' ';
        }
        return new(chars);
    }
    public static Source Parse(ProjectNode node,string text){
        string code=Clean(text);
        var starts=new List<int>{0};
        for(int i=0;i<code.Length;i++)if(code[i]=='\n')starts.Add(i+1);
        int Row(int offset){int n=starts.BinarySearch(offset);return n<0?~n:n+1;}
        var source=new Source(node,text,new());
        var declarations=Declaration.Matches(code).Cast<Match>().ToArray();
        for(int i=0;i<declarations.Length;i++){
            var d=declarations[i];
            int from=d.Index+d.Length;
            int stop=i+1<declarations.Length?declarations[i+1].Index:code.Length;
            var end=End.Match(code,from,stop-from);
            if(end.Success)stop=end.Index;
            var proc=new Routine(d.Groups["name"].Value,Row(d.Index),d.Groups["export"].Success);
            source.Routines.Add(proc);
            var tokens=Tokens.Matches(code[from..stop]).Cast<Match>().ToArray();
            for(int j=0;j<tokens.Length;j++){
                if(!(char.IsLetter(tokens[j].Value[0])||tokens[j].Value[0]=='_') || j>0 && tokens[j-1].Value==".")continue;
                int k=j;
                while(k+2<tokens.Length && tokens[k+1].Value==".")k+=2;
                if(k+1>=tokens.Length || tokens[k+1].Value!="(")continue;
                var prefix=new List<string>();
                for(int p=j;p<k;p+=2)prefix.Add(tokens[p].Value);
                proc.Calls.Add(new(tokens[k].Value,prefix.ToArray(),Row(from+tokens[j].Index)));
                j=k;
            }
        }
        return source;
    }

    public static bool Targets(ConfiguratorModule self,Call call,ConfiguratorModule dest){
        var p=call.Prefix;
        if(p.Length==0 || p.Length==1 && (Eq(p[0],"ЭтотОбъект") || Eq(p[0],"ЭтаФорма")))return self==dest;
        if(p.Length==1 && Eq(p[0],"Объект") && self.IsForm)
            return dest.Role=="МодульОбъекта" && dest.Type==self.Type && Eq(dest.Owner,self.Owner);
        if(p.Length==1)return dest.Type=="ОбщийМодуль" && Eq(p[0],dest.Owner);
        return p.Length==2 && dest.Role=="МодульМенеджера" && Eq(p[1],dest.Owner) &&
            Eq(dest.TreePath.Split('/')[^2],p[0]);
    }

    public static (List<ProjectMatch> Files,string Report) Analyze(List<Source> sources,string[] terms,CancellationToken token){
        bool Hit(string name)=>terms.Any(t=>name.Contains(t,StringComparison.OrdinalIgnoreCase));
        var all=sources.SelectMany(s=>s.Routines.Select(r=>(s,r))).ToArray();
        var names=all.ToLookup(x=>x.r.Name,StringComparer.OrdinalIgnoreCase);
        var selected=new HashSet<Routine>();
        var graph=new Dictionary<Routine,List<Routine>>();
        var lines=new List<(Routine From,Routine To,string Link)>();
        var missing=new HashSet<string>();
        foreach(var (s,r) in all){
            token.ThrowIfCancellationRequested();
            if(Hit(r.Name))selected.Add(r);
            foreach(var call in r.Calls){
                var found=names[call.Name].Where(x=>Targets(s.Module,call,x.s.Module) && (x.s==s || x.r.Export)).Take(2).ToArray();
                if(found.Length!=1){
                    if(found.Length>1 || call.Prefix.Length>0 && sources.Any(x=>Targets(s.Module,call,x.Module)))
                        missing.Add(s.Module.Id+Ui.T(" · строка ")+call.Line+" · "+string.Join(".",call.Prefix.Append(call.Name)));
                    continue;
                }
                var (target,to)=found[0];
                void Connect(Routine a,Routine b){
                    if(!graph.TryGetValue(a,out var adjacent))graph[a]=adjacent=new();
                    adjacent.Add(b);
                }
                Connect(r,to);Connect(to,r);
                lines.Add((r,to,(Ui.IsEnglish ? $"{s.Module.Id} · {r.Name} (line {call.Line}) → {target.Module.Id} · {to.Name} (line {to.Line})" : $"{s.Module.Id} · {r.Name} (строка {call.Line}) → {target.Module.Id} · {to.Name} (строка {to.Line})")));
            }
        }
        if(selected.Count==0)
            foreach(var s in sources.Where(s=>Hit(s.Module.Owner)||s.Module.IsForm && Hit(s.Module.Form)))
                selected.UnionWith(s.Routines);
        var direct=selected.ToHashSet();
        var queue=new Queue<Routine>(direct);
        while(queue.TryDequeue(out var r)){
            if(graph.TryGetValue(r,out var next))foreach(var n in next)if(selected.Add(n))queue.Enqueue(n);
        }
        List<ProjectMatch> files=new();
        foreach(var s in sources){
            var matched=s.Routines.Where(selected.Contains).OrderByDescending(direct.Contains).ToList();
            var first=matched.FirstOrDefault();
            int score=first!=null?(direct.Contains(first)?100:65):Hit(s.Module.Owner)||Hit(s.Module.Form)?25:0;
            string reason=first!=null?(score==100?Ui.T("По задаче · "):Ui.T("Связь · "))+
                string.Join(", ",matched.Select(r=>r.Name+" ("+r.Line+")")):score>0?Ui.T("Имя объекта"):Ui.T("Нет прямого совпадения");
            files.Add(new(s.Node,first?.Line??0,score,reason,s.Text));
        }
        var links=lines.OrderByDescending(x=>selected.Contains(x.From)).Select(x=>x.Link).Distinct().ToList();
        var report=Ui.T("Связи процедур и функций · ")+links.Count+"\n"+
            (links.Count==0?Ui.T("Нет однозначных статических вызовов."):string.Join("\n",links))+
            Ui.T("\n\nМодули и строки объявлений\n")+string.Join("\n",files.Select(m=>m.Node.Path+" · "+m.Why))+
            (missing.Count==0?"":Ui.T("\n\nНеоднозначные или недоступные вызовы\n")+string.Join("\n",missing));
        return (files.OrderByDescending(f=>f.Score).ToList(),report);
    }
}
