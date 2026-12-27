partial class Manager{
 CancellationTokenSource? cancel;
 static readonly string[] Markers={"vodka.exe","victory.exe","victory-amd.exe","ScarlettLauncher.exe","AmericasLauncher.exe","larp.exe"};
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
      if(!Markers.Contains(name,StringComparer.OrdinalIgnoreCase))continue;
      if(name.Equals("larp.exe",StringComparison.OrdinalIgnoreCase)){
       if(Path.GetFileName(path).Equals("bin",StringComparison.OrdinalIgnoreCase))hits.Add(Path.GetDirectoryName(path)!);
      }else hits.Add(path);
     }
     foreach(var d in Directory.EnumerateDirectories(path,"*",options))
      if(!Regex.IsMatch(Path.GetFileName(d),@"^(Windows|\$Recycle\.Bin|System Volume Information|node_modules|\.git|WinSxS|WindowsApps)$",RegexOptions.IgnoreCase))todo.Push(d);
    }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
   }
  }
  return hits.ToList();
 }
 async void Discover(object sender,RoutedEventArgs e){
  if(cancel!=null){cancel.Cancel();return;}
  if(busy)return;
  await Run(async()=>{
   var drives=DriveInfo.GetDrives().Where(d=>d.IsReady&&d.DriveType is DriveType.Fixed or DriveType.Removable).Select(d=>d.Name).ToArray();
   if(drives.Length==0)throw new Exception("No available local drives.");
   var same=Path.GetPathRoot(cfg.Root);
   var other=drives.Where(d=>!d.Equals(same,StringComparison.OrdinalIgnoreCase)).ToArray();
   var roots=drives.Except(other).ToArray();
   if(roots.Length!=0&&!Confirm($"Search the entire game drive {same} for launcher filenames? This may take several minutes. No files are changed. You can cancel the scan."))roots=[];
   if(other.Length>0&&Confirm("Cross-drive launcher scan\n\nThis searches outside the selected game folder on these drives:\n"+string.Join("   ",other)+"\n\nOnly folder and executable names are checked locally. This may take several minutes. No programs will run. Include these drives?"))roots=roots.Concat(other).ToArray();
   if(roots.Length==0){Say("No drives selected.");return;}
   cancel=new();Detect.Content="Cancel scan";
   try{
    var token=cancel.Token;var progress=new Progress<string>(s=>{if(!token.IsCancellationRequested)Say(s);});
    var hits=await Task.Run(()=>SearchDrives(roots,token,progress),token);
    token.ThrowIfCancellationRequested();
    cfg.Extra=cfg.Extra.Concat(hits).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    if(cfg.Root==""&&hits.Count>0)cfg.Root=hits[0];
    Reload();Save();Say("Search complete. Select the launcher you actually use. Check the folder path for duplicates.");
   }catch(OperationCanceledException){Say("Scan canceled. Previous profiles retained.");}
   finally{cancel.Dispose();cancel=null;Detect.Content="Find launchers";}
  });
 }
}
