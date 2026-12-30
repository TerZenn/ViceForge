using System.Windows.Media;
using System.Windows.Threading;
partial class Manager{
 static void EnsureClosed(){
  foreach(var proc in Process.GetProcesses())using(proc){
   var name=proc.ProcessName+".exe";
   if(Profile.IsAmericasManager(name)||Profile.Runners.ContainsKey(name)||Profile.NativeVersion(name)||Profile.Frontends.ContainsKey(name)||name.Equals("game_scarlett.exe",StringComparison.OrdinalIgnoreCase))
    throw new IOException("Close the game and launchers first.");
  }
 }
 const string TitleId="7952987A";
 static string SaveRoot(string data)=>Path.Combine(data,TitleId,"saves");
 static string SaveDestination(Profile p,string source,string local,string roaming){
  var data=Path.Combine(p.Dir,"data");
  if(p.Family is "Vodka" or "Vodka Continued"){
   var file=Path.Combine(roaming,"app.skuza.vodka","launcher-config.json");
   if(!File.Exists(Path.Combine(p.Dir,"vodka-portable.txt"))&&File.Exists(file)){
    Guard(file);
    using var json=JsonDocument.Parse(File.ReadAllText(file));
    var configured=json.RootElement.GetProperty("paths").GetProperty("dataDir").GetString();
    if(!string.IsNullOrWhiteSpace(configured)){
     if(!Path.IsPathFullyQualified(configured))throw new IOException("Relative save location. Choose a data folder.");
     data=configured;
    }
   }
  }else{
   var folder=p.Family switch{
    "Darner"=>"darner",
    "VIctory" when source=="ByBogdy/victory-bogdy"=>"VIctoryBogdy",
    "VIctory"=>"VIctory",
    "Larp" when source=="larp-more-better/larp-more-better"||File.Exists(Path.Combine(p.Dir,"lmb.toml"))=>"larp",
    _=>""
   };
   if(folder!="")data=Path.Combine(local,folder,"data");
   else if(!Paths.Equals(p.Runner,p.Dir)&&!Directory.Exists(data)&&Directory.Exists(Path.Combine(p.Runner,"data")))data=Path.Combine(p.Runner,"data");
  }
  return SaveRoot(data);
 }
 string Destination(Profile p){
  if(cfg.SaveDestinations.TryGetValue(Identity(p),out var path))return path;
  return SaveDestination(p,Identify(p).source?.Repo??"",Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
 }
 static bool Account(string n)=>Regex.IsMatch(n,@"\A[A-Fa-f0-9]{16}\z");
 static bool TitleFolder(string n)=>Paths.Equals(n,"00000000-0000-0000-0000-00007952987a");
 static string SourceRoot(string folder){
  var path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));Guard(path);
  if(!Directory.Exists(path))throw new IOException("Save source offline.");
  if(Account(Path.GetFileName(path)))path=Path.GetDirectoryName(path)!;
  if(TitleFolder(Path.GetFileName(path)))path=Path.GetDirectoryName(Path.GetDirectoryName(path)!)!;
  foreach(var candidate in new[]{SaveRoot(Path.Combine(path,"data")),SaveRoot(path),Path.Combine(path,"saves"),path}){
   Guard(candidate);
   if(Directory.Exists(candidate)&&(Paths.Equals(Path.GetFileName(candidate),"saves")||Directory.EnumerateDirectories(candidate).Any(d=>Account(Path.GetFileName(d)))))return candidate;
  }
  throw new IOException("Choose a saves folder, its data folder or a backup containing the game's save accounts.");
 }
 record SaveEntry(string Key,long Size,long Time);
 static List<SaveEntry> Snapshot(string source){
  Guard(source);
  var result=new List<SaveEntry>();long total=0;int count=0;
  void Walk(string path,int depth){
   foreach(var f in Directory.EnumerateFileSystemEntries(path)){
    if(++count>20000)throw new IOException("Too many save entries.");
    var name=Path.GetFileName(f);
    if(depth==0&&!Account(name)||depth==1&&!TitleFolder(name))continue;
    var attrs=File.GetAttributes(f);
    if(attrs.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked save paths are unsupported.");
    if(attrs.HasFlag(FileAttributes.Directory)){
     if(depth>=8||!Regex.IsMatch(name,@"\A[a-zA-Z0-9_~-]+\z"))throw new IOException("Unexpected save folder "+name);
     Walk(f,depth+1);
    }else{
     if(depth<3||!Regex.IsMatch(name,@"\A(?:[0-9]+|manifest|blobs)\z",RegexOptions.IgnoreCase))throw new IOException("Unexpected save file "+name);
     var info=new FileInfo(f);
     if((total+=info.Length)>1073741824)throw new IOException("Save set exceeds 1 GB.");
     result.Add(new(Path.GetRelativePath(source,f),info.Length,info.LastWriteTimeUtc.Ticks));
    }
   }
  }
  Walk(source,0);
  return result.OrderBy(x=>x.Key,Paths).ToList();
 }
 static int SlotCount(IEnumerable<SaveEntry> entries)=>entries.Where(x=>x.Key.Split('\\')[2].StartsWith("SARC",StringComparison.OrdinalIgnoreCase)&&x.Key.EndsWith(@"\manifest",StringComparison.OrdinalIgnoreCase)).Select(x=>x.Key.Split('\\')[2]).Distinct(Paths).Count();
 static string Seed(string folder,string destination){
  var source=SourceRoot(folder);var dest=Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
  if(Paths.Equals(source,dest))return "Already using the selected saves.";
  if(!Paths.Equals(Path.GetFileName(dest),"saves")||dest.StartsWith(@"\\")||dest.StartsWith(source+"\\",StringComparison.OrdinalIgnoreCase)||source.StartsWith(dest+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("Overlapping or invalid save paths.");
  Guard(dest);
  if(Directory.Exists(dest)&&Directory.EnumerateFileSystemEntries(dest).Any())return "Existing saves left untouched.";
  var files=Snapshot(source);var slots=SlotCount(files);
  if(slots==0)throw new IOException("No complete SARC save slots found.");
  var parent=Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
  var staging=Path.Combine(parent.FullName,".vf-save-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(staging);
  try{
   foreach(var item in files){
    var input=Path.Combine(source,item.Key);Guard(input);
    var output=Path.Combine(staging,item.Key);
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    using var handle=File.Open(input,FileMode.Open,FileAccess.Read,FileShare.Read);
    using(var file=File.Open(output,FileMode.CreateNew,FileAccess.Write))handle.CopyTo(file);
    handle.Position=0;
    if(Convert.ToHexString(SHA256.HashData(handle))!=Digest(output))throw new IOException("Save verification failed.");
    File.SetLastWriteTimeUtc(output,new DateTime(item.Time,DateTimeKind.Utc));
   }
   if(!files.SequenceEqual(Snapshot(source)))throw new IOException("Source changed during copy. Try again after saving.");
   Guard(dest);
   if(Directory.Exists(dest))Directory.Delete(dest,false);
   Directory.Move(staging,dest);
   return $"Copied {slots} slots to {dest}";
  }finally{if(Directory.Exists(staging))Directory.Delete(staging,true);}
 }
 readonly DispatcherTimer watch=new(){Interval=TimeSpan.FromSeconds(12)};
 bool readingSaves;
 string watchState="";
 void StartWatching(){
  watch.Tick+=async(_,_)=>await CheckSource();
  Closed+=(_,_)=>watch.Stop();
  watch.Start();_=CheckSource();
 }
 async Task CheckSource(){
  var folder=cfg.SaveSource;
  if(readingSaves||folder=="")return;
  readingSaves=true;
  try{
   var files=await Task.Run(()=>Snapshot(SourceRoot(folder)));
   if(folder==cfg.SaveSource)watchState=SlotCount(files)+" slots"+(files.Count==0?"":" / "+new DateTime(files.Max(x=>x.Time),DateTimeKind.Utc).ToLocalTime().ToString("g"));
  }catch(Exception ex){if(folder==cfg.SaveSource)watchState=ex.Message;}
  finally{readingSaves=false;UpdateSaveLabel();}
 }
 void UpdateSaveLabel(){
  if(SaveButton==null)return;
  SaveButton.Content=cfg.SaveSource==""?"Save source · Choose folder":watchState.Contains(" slots")?"Watching saves · "+watchState.Split('/')[0]:"Save source · Check status";
  SaveButton.ToolTip=cfg.SaveSource==""?"Automatically copy progress to new launcher installations":cfg.SaveSource+"\n"+watchState;
 }
 async Task SeedProfile(Profile p){
  try{
   EnsureClosed();
   var from=cfg.SaveSource;var dest=Destination(p);
   var msg=await Task.Run(()=>Seed(from,dest));Say(p.Label+" / "+msg);
   if(msg.StartsWith("Existing"))Notice(this,msg+"\n"+dest,"Save source");
  }catch(Exception ex){
   Say("Save copy skipped / "+ex.Message);
   Notice(this,ex.Message+"\nUse Save source to choose a location and retry. The launcher remains installed.","Save copy skipped");
  }
 }
 void SaveSettings(object sender,RoutedEventArgs e){
  var p=profile;
  var win=ToolWindow(this,"Save source");
  var panel=new StackPanel{Margin=new Thickness(22)};win.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  TextBlock Label(string text,int size=14){
   var t=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,Margin=new Thickness(0,6,0,10)};panel.Children.Add(t);return t;
  }
  Label("Save source for new launchers",20).Foreground=Brushes.Turquoise;
  Label("Choose a backup or an existing launcher's saves. New installations get a separate copy of the latest progress. Updates and folders with existing saves are left alone.");
  TextBox Field(string value){
   var box=new TextBox{Text=value,Margin=new Thickness(0,2,0,8)};
   panel.Children.Add(box);return box;
  }
  Label("Paste a save path or browse");
  var source=Field(cfg.SaveSource);var status=Label(watchState);status.Foreground=Brushes.Turquoise;
  source.TextChanged+=(_,_)=>status.Text="";
  var bar=new WrapPanel();panel.Children.Add(bar);
  void Add(string name,Action action)=>bar.Children.Add(BuildButton(name,()=>{try{action();}catch(Exception ex){Notice(win,ex.Message,"Save source");}}));
  Add("Browse...",()=>{
   var folder=PickFolder(win,"Choose a saves folder, data folder or backup",source.Text);
   if(folder==null)return;
   source.Text=SourceRoot(folder);status.Text=SlotCount(Snapshot(source.Text))+" slots";
  });
  Add("Stop watching",()=>{source.Text="";status.Text="Click Apply to stop copying saves.";});
  var destination="";bool reset=false;
  if(p!=null){
   Label(p.Label+"  /  destination",16);
   try{destination=Destination(p);}catch{}
  }
  var destLabel=Field(destination);
  if(p==null)destLabel.Visibility=Visibility.Collapsed;
  destLabel.TextChanged+=(_,_)=>reset=false;
  if(p!=null){
   bar=new WrapPanel();panel.Children.Add(bar);
   Add("Choose data folder...",()=>{
    var folder=PickFolder(win,"Choose this launcher's data folder or saves folder");
    if(folder!=null)destLabel.Text=SaveTarget(folder);
   });
   Add("Use automatic path",()=>{destLabel.Text=SaveDestination(p,Identify(p).source?.Repo??"",Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));reset=true;});
  }
  Label("Missing folders are created automatically. Copy now only fills an empty destination. Close the game and launchers first.");
  bar=new WrapPanel();panel.Children.Add(bar);
  bool copy=false;
  void Apply(bool now){
   if(now&&(source.Text==""||destLabel.Text==""))throw new IOException("Choose both folders first.");
   if(!string.IsNullOrWhiteSpace(source.Text)){
    var root=SourceRoot(FolderPath(source.Text));
    if(SlotCount(Snapshot(root))==0)throw new IOException("No complete save slots found.");
    source.Text=root;
   }else source.Text="";
   if(p!=null&&!reset&&destLabel.Text!=destination)destLabel.Text=SaveTarget(destLabel.Text);
   if(now&&source.Text=="")throw new IOException("Choose a save source.");
   var old=cfg.SaveSource;var paths=cfg.SaveDestinations;
   try{
    cfg.SaveSource=source.Text;cfg.SaveDestinations=new(paths);
    if(p!=null&&(reset||destLabel.Text!=destination)){
     if(reset)cfg.SaveDestinations.Remove(Identity(p));
     else cfg.SaveDestinations[Identity(p)]=destLabel.Text;
    }
    Save();
   }catch{cfg.SaveSource=old;cfg.SaveDestinations=paths;throw;}
   copy=now;win.DialogResult=true;
  }
  Add("Apply",()=>Apply(false));
  if(p!=null)Add("Apply and copy now",()=>Apply(true));
  Add("Cancel",()=>win.Close());
  if(ShowPopup(win)!=true)return;
  watchState=status.Text;UpdateSaveLabel();_=CheckSource();
  if(copy&&p!=null)_=Run(()=>SeedProfile(p));
 }
}
