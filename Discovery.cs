partial class Manager{
 CancellationTokenSource? cancel;
 static readonly string[] Markers=Profile.Runners.Keys.Concat(Profile.Frontends.Keys).ToArray();
 static List<string> SearchDrives(string[] roots,CancellationToken token,IProgress<string> progress){
  HashSet<string> hits=new(StringComparer.OrdinalIgnoreCase);
  int count=0;
  var options=new EnumerationOptions{AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System,IgnoreInaccessible=true};
  foreach(var root in roots){
   Stack<string> todo=new();todo.Push(root);
   while(todo.TryPop(out var path)){
    token.ThrowIfCancellationRequested();
    if(++count%500==1)progress.Report($"Searching {root} • {count:N0} folders • {hits.Count} matches");
    try{
     if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))continue;
     foreach(var f in Directory.EnumerateFiles(path,"*.exe",options)){
      var name=Path.GetFileName(f);
      if(!Markers.Contains(name,StringComparer.OrdinalIgnoreCase)&&!Profile.NativeVersion(name))continue;
      hits.Add(Profile.BinRunner(path,name)?Path.GetDirectoryName(path)!:path);
     }
     foreach(var d in Directory.EnumerateDirectories(path,"*",options))
      if(!Regex.IsMatch(Path.GetFileName(d),@"^(Windows|\$Recycle\.Bin|System Volume Information|node_modules|\.git|WinSxS|WindowsApps)$",RegexOptions.IgnoreCase))todo.Push(d);
    }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
   }
  }
  return hits.ToList();
 }
 string[] PickDrives(string[] drives,string? gameDrive){
  var dialog=new Window{Title="Find launchers",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
   Width=470,Height=420,MinWidth=385,MinHeight=315,Background=Background,Foreground=Foreground};
  var panel=new DockPanel{Margin=new Thickness(22)};dialog.Content=panel;
  var message=new TextBlock{Text="Choose drives to search for launcher files. Selected drives are searched beyond the game folder. This may take several minutes. No files are changed.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,14)};
  DockPanel.SetDock(message,Dock.Top);panel.Children.Add(message);
  var actions=new WrapPanel{Margin=new Thickness(0,14,0,0)};
  DockPanel.SetDock(actions,Dock.Bottom);panel.Children.Add(actions);
  var start=new Button{Content="Search selected drives",IsEnabled=false,Style=(Style)FindResource(typeof(Button))};
  actions.Children.Add(start);actions.Children.Add(new Button{Content="Cancel",IsCancel=true,Style=(Style)FindResource(typeof(Button))});
  var list=new StackPanel();panel.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  var boxes=drives.Select(d=>new CheckBox{Tag=d,Content=d+(Paths.Equals(d,gameDrive)?"   Game drive":""),
   Foreground=Foreground,FontSize=16,Margin=new Thickness(6,8,0,8)}).ToArray();
  foreach(var box in boxes){
   list.Children.Add(box);
   box.Click+=(_,_)=>start.IsEnabled=boxes.Any(x=>x.IsChecked==true);
  }
  start.Click+=(_,_)=>dialog.DialogResult=true;
  return ShowPopup(dialog)==true?boxes.Where(x=>x.IsChecked==true).Select(x=>(string)x.Tag).ToArray():[];
 }
 async void Discover(object sender,RoutedEventArgs e){
  if(cancel!=null){cancel.Cancel();return;}
  if(busy)return;
  await Run(async()=>{
   var drives=DriveInfo.GetDrives().Where(d=>d.IsReady&&d.DriveType is DriveType.Fixed or DriveType.Removable).Select(d=>d.Name).ToArray();
   if(drives.Length==0)throw new Exception("No available local drives.");
   var same=Path.GetPathRoot(cfg.Root);
   var roots=PickDrives(drives,same);
   if(roots.Length==0){Say("No drives selected.");return;}
   cancel=new();Detect.Content="Cancel scan";
   try{
    var token=cancel.Token;var progress=new Progress<string>(s=>{if(!token.IsCancellationRequested)Say(s);});
    var hits=await Task.Run(()=>SearchDrives(roots,token,progress),token);
    token.ThrowIfCancellationRequested();
    if(roots.Contains(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),Paths))
     hits.AddRange(Profile.KnownRunners().Select(x=>x.Dir));
    cfg.Extra=cfg.Extra.Concat(hits).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    if(cfg.Root==""&&hits.Count>0)cfg.Root=hits[0];
    Reload();Save();_ = CheckBuilds(false);Say("Search complete. Select the launcher you actually use. Check the folder path for duplicates.");
   }catch(OperationCanceledException){Say("Scan canceled. Previous profiles retained.");}
   finally{cancel.Dispose();cancel=null;Detect.Content="Find launchers";}
  });
 }
}
