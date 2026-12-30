using System.Windows.Media;

partial class Manager{
 bool retiredExpanded;
 void RenderRetired((Profile profile,string name,string version)[] items){
  if(items.Length==0)return;
  var list=new StackPanel();
  var section=new Expander{Header=$"Retired launchers ({items.Length})",Content=list,Foreground=Brushes.LightSteelBlue,IsExpanded=retiredExpanded,FontSize=15,Margin=new Thickness(8)};
  section.Expanded+=(_,_)=>retiredExpanded=true;
  section.Collapsed+=(_,_)=>retiredExpanded=false;
  list.Children.Add(new TextBlock{Text="No further updates. These installations stay available in your sidebar.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)});
  foreach(var (p,name,version) in items){
   var row=new DockPanel{Margin=new Thickness(8)};
   var action=BuildButton("Remove build",()=>_ = Run(()=>RemoveBuild(p)));
   DockPanel.SetDock(action,Dock.Right);row.Children.Add(action);
   row.Children.Add(BuildIcon(p,name,null));
   row.Children.Add(new TextBlock{Text=name+"  "+version+"\n"+p.Dir,TextWrapping=TextWrapping.Wrap,FontSize=14});
   list.Children.Add(row);
  }
  BuildCards.Children.Add(section);
 }
 string[] CleanupPlan(Profile p){
  if(!detectedProfiles.Contains(p)||checkingBuilds)
   throw new IOException("Check launcher status before cleaning up.");
  var core=Path.Combine(p.Dir,p.Exe);
  var files=new[]{core,LaunchTarget(p)}.Distinct(Paths).ToArray();
  var receipt=cfg.Builds.FirstOrDefault(b=>Paths.Equals(b.Root,p.Dir));
  foreach(var file in files){
   Guard(file);
   var name=Path.GetFileName(file);
   if(!File.Exists(file)||!(Profile.Runners.ContainsKey(name)||Profile.Frontends.ContainsKey(name)||p.Family=="Custom"&&cfg.CustomExecutables.Contains(file,Paths)&&Paths.Equals(Path.GetExtension(file),".exe"))||
      !Path.GetFullPath(file).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.Dir))+"\\",StringComparison.OrdinalIgnoreCase)||

      detectedProfiles.Any(q=>q!=p&&(Paths.Equals(file,LaunchTarget(q))||Paths.Equals(file,Path.Combine(q.Dir,q.Exe))))||
      cfg.Resources.Any(x=>Paths.Equals(x.Path,file))||cfg.Data.ContainsKey(file)||SharedSetup(file)||
      cfg.Builds.Any(b=>b!=receipt&&b.Files.ContainsKey(Path.GetRelativePath(b.Root,file)))||
      receipt!=null&&(!receipt.Files.TryGetValue(Path.GetRelativePath(p.Dir,file),out var hash)||!Paths.Equals(hash,Digest(file))))
    throw new IOException("Shared, changed or unavailable launcher file. No changes made.\n"+file);
  }
  var plan=files.ToHashSet(Paths);
  if(receipt!=null&&!detectedProfiles.Any(q=>q!=p&&Paths.Equals(q.Dir,p.Dir))){
   foreach(var (key,hash) in receipt.Files){
    var relative=SafeRelative(key);
    if(UserContent(relative)||ConfigFile(relative)||Protected(Path.GetFileName(relative))||
       relative.StartsWith(".",StringComparison.Ordinal)||Path.GetExtension(relative).ToLowerInvariant() is ".dat" or ".sav")continue;
    var path=Path.Combine(p.Dir,relative);Guard(path);
    if(!File.Exists(path)||cfg.Resources.Any(x=>Paths.Equals(x.Path,path))||cfg.Data.ContainsKey(path)||SharedSetup(path)||
       cfg.Builds.Any(b=>b!=receipt&&b.Files.Keys.Any(k=>Paths.Equals(Path.Combine(b.Root,k),path)))||
       detectedProfiles.Any(q=>q!=p&&(Paths.Equals(path,LaunchTarget(q))||Paths.Equals(path,Path.Combine(q.Dir,q.Exe)))))continue;
    if(Paths.Equals(hash,Digest(path)))plan.Add(path);
   }
  }
  return plan.OrderBy(x=>x,Paths).ToArray();
 }
 string TrashBuild(Profile p,string[] files,Action save){
  var dest=Path.Combine(TrashRoot(p),"Builds",Guid.NewGuid().ToString("N"));
  var moved=new Stack<(string original,string backup)>();
  var old=(cfg.Builds,cfg.HiddenProfiles,cfg.CustomExecutables,cfg.Preferred,cfg.LauncherRoots);
  try{
   foreach(var file in files){
    var backup=Path.Combine(dest,SafeRelative(Path.GetRelativePath(p.Dir,file))+".removed");
    Guard(file);Guard(backup);Directory.CreateDirectory(Path.GetDirectoryName(backup)!);Guard(backup);
    File.Move(file,backup);moved.Push((file,backup));
   }
   if(!detectedProfiles.Any(q=>q!=p&&Paths.Equals(q.Dir,p.Dir))){
    cfg.Builds=cfg.Builds.Where(b=>!Paths.Equals(b.Root,p.Dir)).ToList();
    cfg.LauncherRoots=cfg.LauncherRoots.Where(r=>!Paths.Equals(r,p.Dir)).ToList();
   }
   cfg.HiddenProfiles=cfg.HiddenProfiles.Where(k=>!Paths.Equals(k,Identity(p))).ToList();
   cfg.CustomExecutables=cfg.CustomExecutables.Where(k=>!files.Contains(k,Paths)).ToList();
   if(IsPreferred(p))cfg.Preferred="";
   save();return dest;
  }catch{
   (cfg.Builds,cfg.HiddenProfiles,cfg.CustomExecutables,cfg.Preferred,cfg.LauncherRoots)=old;
   foreach(var (original,backup) in moved)File.Move(backup,original);
   throw;
  }
 }
 async Task RemoveBuild(Profile p){
  var files=CleanupPlan(p);
  var hashes=await Task.Run(()=>files.Select(Digest).ToArray());
  if(!Preview("Remove "+p.Family+"?",p.Dir+"\nOnly the listed launcher files move to .G6-Trash\\Builds. Saves, mods, settings and untracked support files stay in place. To restore manually, move the files back and remove the .removed suffix.",files,"Remove build",false,out _))return;
  EnsureClosed();
  if(!CleanupPlan(p).SequenceEqual(files,Paths)||!hashes.SequenceEqual(files.Select(Digest)))throw new IOException("Launcher files changed. Try again.");
  var backup=TrashBuild(p,files,Save);
  Say("Build removed / backup in "+backup);
  Reload();BuildMode(true);RenderBuilds();
 }
}
