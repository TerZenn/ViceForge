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
 static bool InsideBuild(string root,string path){
  if(!Path.IsPathFullyQualified(path))return false;
  var rel=Path.GetRelativePath(root,path);
  return !Path.IsPathRooted(rel)&&rel!=".."&&!rel.StartsWith(@"..\",StringComparison.Ordinal);
 }
 record BuildRemoval(string Root,string Watch,string[] Entries);
 BuildRemoval ScanRemoval(Profile p,string title)=>WithProgress(title,(token,progress)=>CleanupPlan(p,token,progress));
 BuildRemoval CleanupPlan(Profile p,CancellationToken token=default,IProgress<(string label,double? fraction)>? progress=null){
  token.ThrowIfCancellationRequested();
  progress?.Report(("Checking "+p.Family+" folder…",null));
  if(!detectedProfiles.Contains(p)||checkingBuilds)throw new IOException("Wait for launcher checks to finish, then try again.");
  var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.Dir));
  bool Inside(string path)=>InsideBuild(root,path);
  Guard(root);
  var core=Path.Combine(root,p.Exe);
  if(!Path.IsPathFullyQualified(p.Dir)||root.StartsWith(@"\\")||Path.GetDirectoryName(root)==null||
     !Inside(core)||!File.Exists(core)||!Inside(LaunchTarget(p))||
     !(Profile.Runners.ContainsKey(Path.GetFileName(core))||Profile.Frontends.ContainsKey(Path.GetFileName(core))||
       p.Family=="Custom"&&cfg.CustomExecutables.Contains(core,Paths)&&Paths.Equals(Path.GetExtension(core),".exe")))
   throw new IOException("Cannot verify a dedicated local launcher folder.");
  if(Regex.IsMatch(Path.GetFileName(root),@"^(games?|downloads|desktop|documents|users|program files( \(x86\))?|windows|appdata|temp|steamapps|common)$",RegexOptions.IgnoreCase)||
     Inside(Settings)||Inside(Environment.ProcessPath??"")||Inside(AppContext.BaseDirectory)||
     Enum.GetValues<Environment.SpecialFolder>().Any(s=>Inside(Environment.GetFolderPath(s)))||
     Paths.Equals(root,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"))||
     Paths.Equals(root,Path.TrimEndingDirectorySeparator(Path.GetTempPath()))||
     detectedProfiles.Any(q=>q!=p&&(Inside(q.Dir)||Inside(LaunchTarget(q))||q.Roots.Any(Inside)))||
     cfg.Builds.Any(b=>!Paths.Equals(root,b.Root)&&Inside(b.Root))||
     cfg.CustomExecutables.Any(f=>Inside(f)&&!Paths.Equals(f,core)&&!Paths.Equals(f,LaunchTarget(p)))||
     cfg.SaveDestinations.Any(d=>!Paths.Equals(d.Key,Identity(p))&&Inside(d.Value))||
     cfg.Resources.Any(r=>Inside(r.Path)&&r.Owners.Any(o=>!Inside(o))))
   throw new IOException("Shared or protected folder. Nothing was removed. Use Hide launcher to hide this profile.\n"+root);
  var receipt=cfg.Builds.FirstOrDefault(b=>Paths.Equals(b.Root,root));
  var allowed=new HashSet<string>(Paths){core,LaunchTarget(p)};
  var entries=new List<string>();
  var options=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=0,IgnoreInaccessible=false};
  foreach(var f in new DirectoryInfo(root).EnumerateFileSystemInfos("*",options)){
   token.ThrowIfCancellationRequested();
   if(entries.Count%512==0)progress?.Report(($"Reading folder / {entries.Count:N0} entries found",null));
   if(f.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked folder or file detected. Nothing removed.\n"+f.FullName);
   var key=Path.GetRelativePath(root,f.FullName);
   if(!allowed.Contains(f.FullName)&&(Profile.Runners.ContainsKey(f.Name)||Profile.Frontends.ContainsKey(f.Name)||
      Profile.IsAmericasManager(f.Name)||Paths.Equals(f.Name,"game_scarlett.exe")||
      (Paths.Equals(f.Extension,".exe")&&Paths.Equals(Path.GetDirectoryName(f.FullName),root)&&
       receipt?.Files.ContainsKey(key)!=true)))
    throw new IOException("Another application may share this folder. Nothing removed.\n"+f.FullName);
   entries.Add(key+(f is FileInfo file?"  ("+file.Length+" bytes)":@"\"));
  }
  token.ThrowIfCancellationRequested();
  progress?.Report(($"Sorting {entries.Count:N0} entries…",null));
  var watched=Inside(cfg.SaveSource)?SourceRoot(cfg.SaveSource):"";
  return new(root,watched,entries.OrderBy(x=>x,Paths).ToArray());
 }
 void RemoveFolder(Profile p,BuildRemoval plan,string backup,Action save,Action<string> recycle,Func<BuildRemoval>? rescan=null){
  var current=rescan?.Invoke()??CleanupPlan(p);
  if(current.Root!=plan.Root||current.Watch!=plan.Watch||!current.Entries.SequenceEqual(plan.Entries))
   throw new IOException("Build contents changed. Review the folder again.");
  var old=cfg;
  var next=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(old))!;
  bool Inside(string path)=>InsideBuild(plan.Root,path);
  if(plan.Watch!=""){
   if(Inside(backup)||Directory.Exists(backup))throw new IOException("Choose a separate save backup location.");
   Seed(plan.Watch,backup);
   if(!Snapshot(plan.Watch).SequenceEqual(Snapshot(backup)))throw new IOException("Save backup could not be verified.");
   next.SaveSource=backup;
  }
  next.Builds.RemoveAll(b=>Inside(b.Root));
  next.LauncherRoots.RemoveAll(Inside);
  next.Extra.RemoveAll(Inside);
  if(Inside(next.Root))next.Root="";
  if(Inside(old.Root))next.Extra=next.Extra.Concat(detectedProfiles.Where(q=>q!=p&&q.Family!="Custom").Select(q=>q.Dir)).Distinct(Paths).ToList();
  next.HiddenProfiles.RemoveAll(k=>Paths.Equals(k,Identity(p)));
  next.CustomExecutables.RemoveAll(Inside);
  next.SaveDestinations.Remove(Identity(p));
  if(IsPreferred(p))next.Preferred="";
  next.Working.RemoveAll(k=>k.StartsWith(Identity(p)+"|",StringComparison.OrdinalIgnoreCase)||!k.Contains('|')&&Inside(k));
  next.Resources.RemoveAll(r=>Inside(r.Path));
  next.CreatedFolders.RemoveAll(Inside);
  next.Comparisons.RemoveAll(m=>Inside(m.Key));
  foreach(var key in next.Data.Keys.Where(Inside).ToArray())next.Data.Remove(key);
  foreach(var key in next.TrashFiles.Keys.Where(Inside).ToArray())next.TrashFiles.Remove(key);
  cfg=next;
  try{save();}catch{cfg=old;throw;}
  try{
   Guard(plan.Root);
   recycle(plan.Root);
   if(Directory.Exists(plan.Root))throw new IOException("Folder removal was canceled or incomplete.");
  }catch{
   cfg=old;save();throw;
  }
 }
 async Task RemoveBuild(Profile p){
  try{
   var plan=ScanRemoval(p,"Preparing removal preview");
   var backup=Path.Combine(Path.GetDirectoryName(Settings)!,"SaveBackups",Guid.NewGuid().ToString("N"),"saves");
   var warning="Remove the ENTIRE folder and everything inside it?\n"+plan.Root+
    "\nAll local mods, settings, saves and other files listed below will be removed. External files stay in place. Windows may warn if the folder cannot be recycled."+
    (plan.Watch==""?"":"\nWatched saves will be copied, verified and watched here first:\n"+backup);
   if(!Preview("Remove "+p.Family+" folder?  /  "+plan.Entries.Length.ToString("N0")+" entries",warning,plan.Entries,"Remove entire folder",false,out _))return;
   EnsureClosed();
   RemoveFolder(p,plan,backup,Save,root=>Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(root,
    Microsoft.VisualBasic.FileIO.UIOption.AllDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,
    Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException),()=>ScanRemoval(p,"Rechecking the folder before removal"));
   Say("Removed build folder / "+plan.Root);
   if(plan.Watch!="")Say("Watching verified save backup / "+backup);
   Reload();BuildMode(true);RenderBuilds();await CheckSource();
  }catch(OperationCanceledException){Say("Build removal canceled.");}
  catch(Exception ex){Notice(this,ex.Message);}
 }
}
