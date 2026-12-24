namespace DeskGuide;

// Одно выбранное окно. Все координаты перед действием заново получает RdpDesktop.
sealed class ProjectWalk(IProjectPort port,CancellationToken token)
{
    (EditorKind,string)? scope;
    public void Guard(){
        token.ThrowIfCancellationRequested();
        if(!port.Active)throw new InvalidOperationException(Ui.T("Выбранное окно потеряло фокус."));
    }
    public async Task<ProjectFrame> Screen(){
        Guard();
        var frame=await port.Snapshot(token);
        Guard();
        return frame;
    }
    async Task<ProjectTree> Tree(){
        var tree=ProjectTree.Parse(await Screen());
        scope??=(tree.Editor,tree.Workspace);
        if(scope!=(tree.Editor,tree.Workspace))throw new InvalidOperationException(Ui.T("Заголовок или дерево проекта изменились."));
        return tree;
    }
    static string Key(ProjectTree tree)=>string.Join("\n",tree.Rows.Select(n=>n.Path));
    async Task<ProjectTree?> Move(ProjectTree tree,bool down,HashSet<string> seen){
        if(!seen.Add(Key(tree)))return null;
        var anchor=tree.Rows.FirstOrDefault();
        if(anchor==null)return null;
        Guard();
        if(!await port.Scroll(anchor,down,token))return null;
        var next=await Tree();
        return seen.Contains(Key(next))?null:next;
    }
    async Task<ProjectTree> First(ProjectTree tree){
        HashSet<string> seen=new();
        while(await Move(tree,false,seen) is {} prev)tree=prev;
        return tree;
    }
    // Отступы и совпадающие строки связывают соседние экраны дерева 1С.
    // При отсутствии перекрытия показываем только локально установленную часть пути.
    readonly List<(ProjectNode Node,ProjectNode[] Parents)> previous=new();
    Dictionary<ProjectNode,string> JoinMetadata(List<ProjectNode> rows){
        var paths=new Dictionary<ProjectNode,string>();
        if(rows.Count==0)return paths;
        var matches=previous.Where(x=>x.Node.Name==rows[0].Name && x.Node.Indent==rows[0].Indent).ToArray();
        var parents=matches.Length==1?matches[0].Parents.ToList():new List<ProjectNode>();
        previous.Clear();
        foreach(var row in rows){
            while(parents.Count>0 && parents[^1].Indent>=row.Indent)parents.RemoveAt(parents.Count-1);
            previous.Add((row,parents.ToArray()));
            paths[row]=string.Join("/",parents.Select(p=>p.Name).Append(row.Name));
            parents.Add(row);
        }
        return paths;
    }
    public async Task Scan(Action<ProjectTree,IEnumerable<string>> visit,Action<string>? progress){
        var tree=await First(await Tree());
        HashSet<string> tried=new(),seen=new();
        int page=1;
        while(true){
            var paths=JoinMetadata(tree.Metadata);
            string Full(ProjectNode n)=>paths.GetValueOrDefault(n,n.Path);
            visit(tree,paths.Values);
            var rows=tree.Rows.ToArray();
            var branch=tree.Folders.FirstOrDefault(f=>!tried.Contains(Full(f)) &&
                !rows.Any(n=>n.Path.StartsWith(f.Path+"/",StringComparison.Ordinal)));
            if(branch!=null){
                tried.Add(Full(branch));
                progress?.Invoke(Ui.T("Проверяю ветвь · ")+Full(branch));
                Guard();
                await port.Select(branch,token);
                tree=await Tree();
                continue;
            }
            if(await Move(tree,true,seen) is not {} next)break;
            progress?.Invoke(Ui.T("Просматриваю дерево · экран ")+(++page));
            tree=next;
        }
    }
    async Task SelectModule(ProjectNode node,ConfiguratorModule module){
        if(port is not IConfiguratorPort remote || node!=module.Document(node.Workspace))
            throw new ModuleUnavailable(Ui.T("Неподтверждённый адрес 1С."));
        previous.Clear();
        var tree=await Tree();
        if(!tree.Metadata.Any(n=>n.Path==module.TreePath))tree=await First(tree);
        HashSet<string> seen=new();
        while(true){
            if(!ConfiguratorModule.Stable(tree,node.Workspace))
                throw new ModuleUnavailable(Ui.T("Не удалось установить имя базы в заголовке Конфигуратора."));
            var paths=JoinMetadata(tree.Metadata);
            var rows=tree.Metadata.Where(n=>paths[n]==module.TreePath).ToArray();
            if(rows.Length!=0){
                if(rows.Length!=1 || !tree.Folders.Contains(rows[0]))throw new ModuleUnavailable(Ui.T("Неоднозначная строка дерева."));
                Guard();
                await remote.OpenModule(rows[0],module,token);
                await Verify(node);
                return;
            }
            tree=await Move(tree,true,seen)??throw new ModuleUnavailable(Ui.T("Путь в дереве не подтверждён."));
        }
    }
    public async Task Select(ProjectNode node,bool forward=false){
        scope??=(node.Editor,node.Workspace);
        if(node.Module is {} module){await SelectModule(node,module);return;}
        var tree=await Tree();
        bool Visible()=>tree.Files.Any(n=>n.Path==node.Path);
        if(!Visible() && !forward)tree=await First(tree);
        HashSet<string> seen=new();
        while(!Visible()){
            if(await Move(tree,true,seen) is {} next)tree=next;
            else if(forward){
                tree=await First(tree);
                seen.Clear();
                forward=false;
            }
            else throw new InvalidOperationException(Ui.T("Не найден однозначный путь ")+node.Path+Ui.T(". Повторите поиск."));
        }
        Guard();
        await port.Select(node,token);
        await Verify(node);
    }
    public async Task Verify(ProjectNode node){
        var frame=await Screen();
        if(!node.Matches(frame)){
            if(node.Module!=null)throw new ModuleUnavailable(Ui.T("Не подтверждён полный адрес активного модуля."));
            throw new InvalidOperationException(Ui.T("Не подтверждена вкладка ")+node.Name+Ui.T(". Проверьте заголовок и дерево."));
        }
        Guard();
    }
    public async Task<string> Open(ProjectNode node,bool forward=false){
        await Select(node,forward);
        return await OpenText(node);
    }
    public async Task<string> OpenText(ProjectNode node){
        Guard();
        var text=await port.ReadSelected(token);
        await Verify(node);
        return text;
    }
}
