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
   var action=BuildButton("Clean up",()=>_ = Run(()=>CleanRetired(p)));
   DockPanel.SetDock(action,Dock.Right);row.Children.Add(action);
   row.Children.Add(BuildIcon(p,name,null));
   row.Children.Add(new TextBlock{Text=name+"  "+version+"\n"+p.Dir,TextWrapping=TextWrapping.Wrap,FontSize=14});
   list.Children.Add(row);
  }
  BuildCards.Children.Add(section);
 }
 string[] CleanupPlan(Profile p){
  if(!detectedProfiles.Contains(p)||Identify(p).source is not {} source||Available(source)||checkingBuilds)
   throw new IOException("Check launcher status before cleaning up.");
  var core=Path.Combine(p.Dir,p.Exe);
  var files=new[]{core,LaunchTarget(p)}.Distinct(Paths).ToArray();
  var receipt=cfg.Builds.FirstOrDefault(b=>Paths.Equals(b.Root,p.Dir));
  foreach(var file in files){
   Guard(file);
   var name=Path.GetFileName(file);
   if(!File.Exists(file)||!(Profile.Runners.ContainsKey(name)||Profile.Frontends.ContainsKey(name))||
      !Path.GetFullPath(file).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.Dir))+"\\",StringComparison.OrdinalIgnoreCase)||
      File.Exists(file+".retired")||Directory.Exists(file+".retired")||
      detectedProfiles.Any(q=>q!=p&&(Paths.Equals(file,LaunchTarget(q))||Paths.Equals(file,Path.Combine(q.Dir,q.Exe))))||
      cfg.Resources.Any(x=>Paths.Equals(x.Path,file))||
      cfg.Builds.Any(b=>b!=receipt&&b.Files.ContainsKey(Path.GetRelativePath(b.Root,file)))||
      receipt!=null&&(!receipt.Files.TryGetValue(Path.GetRelativePath(p.Dir,file),out var hash)||!Paths.Equals(hash,Digest(file))))
    throw new IOException("Shared, changed or unavailable launcher file. No changes made.\n"+file);
  }
  return files;
 }
 static void RetireFiles(string[] files){
  var moved=new Stack<string>();
  try{foreach(var file in files){File.Move(file,file+".retired");moved.Push(file);}}
  catch{foreach(var file in moved)File.Move(file+".retired",file);throw;}
 }
 Task CleanRetired(Profile p){
  var files=CleanupPlan(p);
  if(!Confirm("Remove this launcher from the active list?\n\n"+string.Join("\n",files)+"\n\nThese executable files will be renamed with a .retired suffix. No files are deleted. Saves, mods and settings stay in place. To undo, remove the suffix and refresh."))return Task.CompletedTask;
  EnsureClosed();
  if(!CleanupPlan(p).SequenceEqual(files,Paths))throw new IOException("Launcher files changed. Try again.");
  RetireFiles(files);
  Say("Retired launcher backed up in place / "+p.Dir+" / remove .retired to restore.");
  Reload();
  return Task.CompletedTask;
 }
}
