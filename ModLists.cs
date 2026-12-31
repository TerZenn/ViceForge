record ListFile(string Source,string Area,string Relative,string Hash,bool Entry);
record ListMod(string Name,string Repo,string Version,string Package,bool Enabled,List<ListFile> Files,string Issue="");
record ModList(string Name,string Origin,string Label,List<ListMod> Mods){
 public override string ToString()=>$"{Name}   /   {Label}   /   {Mods.Count} mods";
}
partial class Manager{
 static bool Within(string root,string file)=>file.StartsWith(Path.TrimEndingDirectorySeparator(root)+"\\",StringComparison.OrdinalIgnoreCase);
 static ListFile CaptureFile(Profile p,string key,string source,bool entry,string package,string known){
  Guard(source);
  if(!File.Exists(source))throw new IOException("Missing file / "+source);
  string area,root;
  if(package!=""){area="package";root=PackageDir(p,package,true);}
  else if(Within(p.Plugins,key)){area="plugins";root=p.Plugins;}
  else if(Within(Path.Combine(p.Runner,"scripts"),key)){area="scripts";root=Path.Combine(p.Runner,"scripts");}
  else{
   root=p.NativeRoots().FirstOrDefault(r=>Within(r,key))??throw new IOException("Outside standard mod folders / "+key);
   area="mods";
  }
  var rel=SafeRelative(Path.GetRelativePath(root,key));
  if(!entry&&package==""&&Binary(key)&&!CarbonTree(rel))throw new IOException("Unrecognized native dependency / "+rel);
  if(Executable(key)&&!(area=="plugins"&&PhoneHost("plugins\\"+rel)))throw new IOException("External program requires separate review / "+rel);
  if(SkipTool(rel)&&!Executable(key)||Nested(key)||rel.Split('\\').Contains("ModStore",Paths))throw new IOException("Setup or reserved component / "+rel);
  var hash=Digest(source);
  if(known!=""&&!Paths.Equals(hash,known)&&!ConfigFile(key))throw new IOException("Modified file / "+source);
  return new(source,area,rel,hash,entry);
 }
 ModList CaptureList(Profile p,string name,CancellationToken token,IProgress<(string label,double? fraction)>? progress=null){
  var mods=new List<ListMod>();
  var visited=new HashSet<string>(Paths);
  foreach(var item in installed.Where(i=>!i.Core&&!BundledRunnerPart(i))){
   if(visited.Contains(item.Key))continue;
   var group=Members(item);
   var keys=group.Select(i=>i.Key).ToHashSet(Paths);
   visited.UnionWith(keys);
   var files=new Dictionary<string,ListFile>(Paths);
   void Add(string key,string path,bool entry,string known){
    token.ThrowIfCancellationRequested();
    if(!files.ContainsKey(key))files.Add(key,CaptureFile(p,key,path,entry,item.PackageId,known));
   }
   var label=item.DisplayName;
   progress?.Report(("Checking "+label,null));
   string issue="";
   try{
    if(item.PackageId!=""){
     var dir=VerifyPackage(p,item);
     foreach(var path in PackageFiles(dir)){
      var key=Path.Combine(PackageDir(p,item.PackageId,true),Path.GetRelativePath(dir,path));
      Add(key,path,Binary(path),Paths.Equals(key,item.Key)?item.Hash:"");
     }
    }else{
     foreach(var i in group)Add(i.Key,i.PathName,true,i.Hash);
     foreach(var r in cfg.Resources.Where(r=>r.Owners.Any(keys.Contains)))Add(r.Path,r.Path,false,r.Hash);
     foreach(var match in cfg.Comparisons.Where(m=>keys.Contains(m.Key)))
      foreach(var f in match.Files.Where(f=>!f.Entry&&f.State=="Matched"))Add(f.Key,f.Key,false,f.Hash);
    }
   }catch(Exception ex)when(ex is not OperationCanceledException){issue=ex.Message;files.Clear();}
   mods.Add(new(label,item.Repo,item.Version,item.PackageId,item.Enabled,files.Values.ToList(),issue));
  }
  return new(name,Identity(p),p.Label,mods);
 }
 static List<Part> TransferParts(Profile source,Profile target,ListMod mod,CancellationToken token){
  if(mod.Issue!=""||mod.Files.Count==0)throw new IOException(mod.Issue==""?"No tracked files":mod.Issue);
  var parts=new List<Part>();
  var seen=new HashSet<string>(Paths);
  foreach(var f in mod.Files){
   token.ThrowIfCancellationRequested();
   var rel=SafeRelative(f.Relative);
   string From(string root)=>Path.Combine(root,rel);
   var roots=f.Area switch{
    "package" when mod.Package!=""=>new[]{PackageDir(source,mod.Package,mod.Enabled)},
    "plugins"=>[source.Plugins],
    "scripts"=>[Path.Combine(source.Runner,"scripts")],
    "mods"=>source.NativeRoots(),
    _=>throw new IOException("Unknown mod location.")
   };
   var origin=roots.Select(From).FirstOrDefault(path=>Paths.Equals(path,f.Source)||f.Entry&&(
    Paths.Equals(path+".disabled",f.Source)||Paths.Equals(Path.Combine(Path.GetDirectoryName(path)!,".disabled",Path.GetFileName(path)),f.Source)||
    f.Area=="plugins"&&Paths.Equals(From(source.Plugins+"-off"),f.Source)));
   if(origin==null)throw new IOException("Source path changed / "+f.Source);
   Guard(f.Source);
   if(!Paths.Equals(Digest(f.Source),f.Hash))throw new IOException("Source changed. Save a new list / "+rel);
   var root=f.Area switch{
    "package"=>PackageDir(target,mod.Package,true),
    "plugins"=>target.Plugins,
    "scripts"=>Path.Combine(target.Runner,"scripts"),
    _=>target.NativeRoots().FirstOrDefault()??throw new IOException("No native mods folder on this launcher.")
   };
   var dest=From(root);Guard(dest);
   if(!seen.Add(dest)||Paths.Equals(dest,origin))throw new IOException("Shared or duplicate location / "+dest);
   if(f.Entry&&Protected(Path.GetFileName(dest)))throw new IOException("Protected loader / "+rel);
   if(Executable(dest))ValidateHost(f.Source);
   parts.Add(new(f.Source,dest,f.Entry){Hash=f.Hash,PackageId=mod.Package});
  }
  foreach(var part in parts.Where(x=>Binary(x.Key)))ValidatePart(part,parts);
  if(mod.Package!=""){
   var manifest=parts.Single(x=>Paths.Equals(x.Key,Path.Combine(PackageDir(target,mod.Package,true),Manifest)));
   using var stream=File.OpenRead(manifest.Source);var json=ReadManifest(stream);
   if(!Paths.Equals(TextField(json,"id"),mod.Package))throw new IOException("Package ID changed.");
   CheckContents(json,mod.Files.Select(x=>x.Relative));
   if(Directory.Exists(PackageDir(target,mod.Package,true))||Directory.Exists(PackageDir(target,mod.Package,false)))throw new IOException("Package already present.");
  }else if(!parts.Any(x=>x.Plugin))throw new IOException("Missing entry point.");
  return parts;
 }
 async Task ApplyList(Profile target,ModList list){
  var source=detectedProfiles.FirstOrDefault(p=>Paths.Equals(Identity(p),list.Origin))??throw new IOException("Original profile unavailable. Locate it with Find launchers first.");
  if(Paths.Equals(source.Runner,target.Runner))throw new IOException("Select a different destination profile.");
  var queue=new List<(ListMod Mod,List<Part> Parts)>();
  var lines=new List<string>();var reserved=new HashSet<string>(Paths);
  WithProgress("Checking mod list",(token,progress)=>{
   foreach(var mod in list.Mods){
    token.ThrowIfCancellationRequested();
    progress.Report(("Checking "+mod.Name,(double)lines.Count/list.Mods.Count));
    try{
     var parts=TransferParts(source,target,mod,token);
     if(mod.Package==""){Plan(parts,mod.Repo,null);ActivateNew(parts,mod.Enabled);}
     if(parts.Any(x=>reserved.Contains(x.Key)))throw new IOException("Overlapping files in this list. Review separately.");
     foreach(var part in parts.Where(x=>x.Plugin))reserved.Add(part.Key);
     queue.Add((mod,parts));
     lines.Add($"{(mod.Enabled?"On":"Off")} / {mod.Name} {mod.Version} / {parts.Count} files / {parts.Count(x=>x.Keep)} kept");
    }catch(Exception ex)when(ex is not OperationCanceledException){lines.Add("SKIP / "+mod.Name+" / "+ex.Message);}
   }
   return true;
  });
  foreach(var line in lines)Say(line);
  if(queue.Count==0){Notice(this,"Nothing to copy. See the action log for each reason.");return;}
  var checks=queue.SelectMany(x=>x.Parts).Where(x=>x.Plugin||Executable(x.Key)||Binary(x.Key)||Paths.Equals(Path.GetFileName(x.Key),Manifest)).Select(x=>(x.Source,x.Hash));
  if(!await CheckBatch(checks))return;
  var detail=queue.SelectMany(q=>q.Parts.Select(x=>(x.Keep?"Keep ":"Copy ")+(q.Mod.Package!=""&&!q.Mod.Enabled?Path.Combine(PackageDir(target,q.Mod.Package,false),Path.GetRelativePath(PackageDir(target,q.Mod.Package,true),x.Key)):q.Mod.Package!=""?x.Key:x.Dest)));
  if(!Preview("Apply mod list",$"{list.Name} / {source.Label} to {target.Label}\n{target.Runner}\n{queue.Count} ready, {list.Mods.Count-queue.Count} skipped. Copies tracked files and settings. Existing mods stay in place. Check loader compatibility before playing. Enabled mods can run code.",lines.Concat(detail).ToArray(),"Apply list",false,out _))return;
  if(Ready()!=target)throw new IOException("Profile changed.");
  int done=0;
  try{
   WithProgress("Copying local mods",(token,progress)=>{
    foreach(var (mod,parts) in queue){
     token.ThrowIfCancellationRequested();
     progress.Report(("Copying "+mod.Name,(double)done/queue.Count));
     try{
      if(mod.Package!="")CommitPackage(target,parts,mod.Repo,mod.Version,null,Save,mod.Enabled);
      else{
       foreach(var part in parts){part.Previous="";part.Keep=false;}
       Plan(parts,mod.Repo,null);ActivateNew(parts,mod.Enabled);
       Commit(parts,mod.Repo,mod.Version,Save);
      }
      done++;
     }catch(Exception ex){Say("Skipped / "+mod.Name+" / "+Failure(ex));}
    }
    return true;
   });
  }finally{RefreshAfterInstall();Say($"Mod list / {done} of {list.Mods.Count} copied. Check skipped items before loading a save.");}
 }
 async void ModLists(object sender,RoutedEventArgs e){
  if(busy)return;
  await Run(async()=>{
   var p=Ready();
   var win=ToolWindow(this,"Mod lists");
   var panel=new StackPanel{Margin=new Thickness(22)};
   win.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   void Label(string text)=>panel.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,10)});
   Label("Current profile / "+p.Label+"\n"+p.Runner);
   bool import=false,share=false;ModList? export=null;
   Label("Play with friends • Share a .vfprofile with mod names, sources, versions and on/off states. No mod files or settings are included.");
   var sharing=new WrapPanel();panel.Children.Add(sharing);
   sharing.Children.Add(BuildButton("Share current profile",()=>{share=true;win.DialogResult=true;}));
   sharing.Children.Add(BuildButton("Import shared profile",()=>{import=true;win.DialogResult=true;}));
   Label("Save a named list here, then select a different launcher and apply it there. Keep the original files available. Only verified local files and tracked resources are copied. Install shared loaders separately. Untracked dependencies may be missing.");
   var name=new TextBox{MaxLength=64,Text=p.Label+" "+DateTime.Now.ToString("yyyy-MM-dd HHmm")};
   panel.Children.Add(name);
   var list=new ComboBox{Padding=new Thickness(6),Margin=new Thickness(0,8,0,8)};
   var rows=PreviewRows([]);rows.Height=165;
   list.SelectionChanged+=(_,_)=>rows.ItemsSource=(list.SelectedItem as ModList)?.Mods.Select(m=>$"{(m.Enabled?"On":"Off")} / {m.Name} {m.Version} / {m.Files.Count} files {m.Issue}").ToArray();
   void RefreshLists(){list.ItemsSource=cfg.Lists.AsEnumerable().Reverse().ToArray();list.SelectedIndex=0;}
   RefreshLists();
   string? saveName=null;ModList? apply=null;
   panel.Children.Add(BuildButton("Save current mod list",()=>{
    var title=name.Text.Trim();
    if(title==""||cfg.Lists.Any(x=>Paths.Equals(x.Name,title))){Notice(win,"Enter a unique list name.");return;}
    saveName=title;win.DialogResult=true;
   }));
   panel.Children.Add(list);panel.Children.Add(rows);
   var bar=new WrapPanel();panel.Children.Add(bar);
   bar.Children.Add(BuildButton("Review and apply",()=>{if(list.SelectedItem is ModList item){apply=item;win.DialogResult=true;}}));
   bar.Children.Add(BuildButton("Share saved list",()=>{if(list.SelectedItem is ModList item){export=item;win.DialogResult=true;}else Notice(win,"Select a saved list first.");}));
   bar.Children.Add(BuildButton("Forget list",()=>{
    if(list.SelectedItem is ModList item&&Notice(win,"Forget this list? Installed files stay in place.","Forget list",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
     cfg.Lists.Remove(item);Save();RefreshLists();
    }
   }));
   bar.Children.Add(BuildButton("Close",win.Close));
   if(ShowPopup(win)!=true)return;
   try{
    if(import){await ImportShare(p);return;}
    if(share){ReadLocal(false);ExportShare(CurrentShare());return;}
    if(export!=null){ExportShare(export.Mods.Select(m=>ShareEntry(m.Name,m.Repo,m.Version,m.Enabled)));return;}
   }catch(Exception ex){Notice(this,ex is JsonException?"This file is not a valid Vice Forge profile.":Failure(ex),"Mod profile");return;}
   if(saveName!=null){
    ReadLocal(false);
    var snapshot=WithProgress("Saving mod list",(token,progress)=>CaptureList(p,saveName,token,progress));
    if(snapshot.Mods.Count==0)throw new IOException("No transferable mods in this profile.");
    cfg.Lists.Add(snapshot);Save();
    Say($"Saved {saveName} / {snapshot.Mods.Count} mods / {snapshot.Mods.Count(x=>x.Issue!="")} unavailable. Choose another profile and open Library tools > Mod lists.");
   }else if(apply!=null)await ApplyList(p,apply);
  });
 }
}
