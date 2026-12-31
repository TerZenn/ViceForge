global using System.IO;
global using System.Diagnostics;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Security.Cryptography;
global using System.Windows;
global using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
partial record Profile(string Label,string Dir,string Family,string Exe){
 public override string ToString()=>Label;
 public static IEnumerable<Profile> Find(string root){
  if(!Directory.Exists(root))yield break;
  var dirs=new List<string>{root};
  for(int i=0;i<3;i++)dirs.AddRange(dirs.ToArray().Where(d=>RelativeDepth(d)==i).SelectMany(d=>Directory.EnumerateDirectories(d,"*",new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint})).Take(500));
  int RelativeDepth(string d)=>d==root?0:Path.GetRelativePath(root,d).Split('\\').Length;
  foreach(var d in dirs){
   foreach(var p in At(d).Concat(FrontOnly(d)))yield return p;
   if(File.Exists(Path.Combine(d,"AmericasLauncher.exe"))){
    foreach(var runner in new[]{"vodka","larp","victory","revictory","tequila","darner"}){
     var baseDir=Path.Combine(d,"sources",runner);
     foreach(var sub in new[]{"","bin",@"target\release"})foreach(var p in At(Path.Combine(baseDir,sub)).Concat(FrontOnly(Path.Combine(baseDir,sub))))yield return p;
    }
   }
  }
 }
}
record Info(string Repo="",string Version="",string Hash="",bool Inferred=false,string Batch="");
class Config{
 public List<ModList> Lists{get;set;}=[];
 public List<string> LauncherRoots{get;set;}=[];
 public List<string> CustomExecutables{get;set;}=[];
 public string SaveSource{get;set;}="";
 public Dictionary<string,string> SaveDestinations{get;set;}=new();
 public List<BuildReceipt> Builds{get;set;}=[];
 public List<string> HiddenProfiles{get;set;}=new();
 public string Preferred{get;set;}="";
 public Dictionary<string,List<string>> TrashFiles{get;set;}=new();
 public List<ArchiveMatch> Comparisons{get;set;}=new();
 public List<SetupLog> Setups{get;set;}=new();
 public List<PackageFile> Resources{get;set;}=new();
 public List<string> CreatedFolders{get;set;}=new();
 public List<string> Working{get;set;}=new();
 public string Root{get;set;}=""; public List<string> Extra{get;set;}=new();
 public Dictionary<string,Info> Data{get;set;}=new();
}
partial class Item:System.ComponentModel.INotifyPropertyChanged{
 public string GroupName="";
 public string DisplayName=>GroupName==""?Name:GroupName;
 public string Name{get;set;}="";
 public string ListingId="";
 public string BaseDetail="";
 public string Detail{get;set;}="";
 string state="";
 public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
 public string State{get=>state;set{state=value;PropertyChanged?.Invoke(this,new(nameof(State)));}}
 public bool Enabled{get;set;}
 public Visibility Switch{get;set;}=Visibility.Collapsed;
 public string PathName="",Key="",Repo="",Version="",Hash="",Scan="",Update="";
 public bool Core;
 public void Status()=>State=string.Join("  ·  ",new[]{Core?(Enabled?"Protected":"Protected · Off"):Enabled?"On":"Off",Scan,Update}.Where(s=>s!=""));
}
partial class Manager:Window{
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int n);
 static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"G6Manager","profiles.json");
 Config cfg=new();
 Profile? profile;
 List<Item> installed=[],catalog=[];
 Item? linking;
 bool online,busy;
 Dictionary<string,string> scans=new();
 [STAThread] public static int Main(string[] args){
  #if DEBUG
  if(args.Contains("--test"))return Test();
  if(Environment.GetEnvironmentVariable("VF_RESTART_TEST")==Environment.ProcessPath)
   return ProbeLauncherRestart(args);
  #endif
  if(!CompleteLauncherRestart(args))return 1;
  using var mutex=new System.Threading.Mutex(true,"Local\\G6ProfileManager",out var first);
  if(!first)return 0;
  var application=new Application();
  SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(application.Dispatcher));
  var manager=new Manager();
  manager.LoadKeys();
  manager.ContentRendered+=manager.FirstLaunch;
  return application.Run(manager);
 }
 static string AppVersion=>typeof(Manager).Assembly.GetName().Version is {Major:1,Minor:0,Build:0} ? "1.0" : typeof(Manager).Assembly.GetName().Version!.ToString(3);
 public Manager(){
  InitializeComponent();
  VersionLabel.Text="v"+AppVersion;
  if(!History().Any()){
   VersionButton.IsHitTestVisible=false;
   VersionButton.Focusable=false;
   VersionButton.ToolTip=null;
   System.Windows.Automation.AutomationProperties.SetName(VersionButton,"Vice Forge Launcher "+AppVersion);
  }
  try{if(File.Exists(Cache)&&new FileInfo(Cache).Length<32000000){catalog=ParseFeed(File.ReadAllText(Cache));cached=true;foreach(var row in catalog)row.State="Cached";}}catch{}
  SourceInitialized+=(_,_)=>{int dark=1;DwmSetWindowAttribute(new WindowInteropHelper(this).Handle,20,ref dark,4);};
  Closing+=(_,e)=>{if(busy){cancel?.Cancel();e.Cancel=true;Say("Wait for the current operation to finish.");}};
  try{if(File.Exists(Settings))cfg=JsonSerializer.Deserialize<Config>(File.ReadAllText(Settings))??new();Reload();Say("Select the launcher you use. Scans cannot guarantee safety. Close the game before changes.");}
  catch(Exception ex){Say(ex.Message);}
 }
 void Save(){
  Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);
  File.WriteAllText(Settings+".tmp",JsonSerializer.Serialize(cfg));File.Move(Settings+".tmp",Settings,true);
 }
 void Say(string s){if(!Dispatcher.CheckAccess()){Dispatcher.Invoke(()=>Say(s));return;}Log.AppendText($"{DateTime.Now:HH:mm:ss}   {s}\n");Log.ScrollToEnd();}
 public static readonly DependencyProperty SetupIdleProperty=DependencyProperty.Register(nameof(SetupIdle),typeof(bool),typeof(Manager),new PropertyMetadata(true));
 public bool SetupIdle=>(bool)GetValue(SetupIdleProperty);
 void SetupPhase(Profile runner,string phase){
  SetValue(SetupIdleProperty,false);
  LaunchButton.IsEnabled=CoverButton.IsEnabled=false;
  UpdateControls();
  SetupStatus.Text=phase+"   /   "+runner.Label;
  SetupStatus.Visibility=Visibility.Visible;
  Body.IsHitTestVisible=true;
  System.Windows.Input.KeyboardNavigation.SetTabNavigation(Body,System.Windows.Input.KeyboardNavigationMode.Continue);
 }
 void EndSetup(){
  if(SetupIdle)return;
  Body.IsHitTestVisible=!busy;
  System.Windows.Input.KeyboardNavigation.SetTabNavigation(Body,busy?System.Windows.Input.KeyboardNavigationMode.None:System.Windows.Input.KeyboardNavigationMode.Continue);
  if(busy)System.Windows.Input.Keyboard.ClearFocus();
  SetupStatus.Visibility=Visibility.Collapsed;
  SetupStatus.Text="";
  SetValue(SetupIdleProperty,true);
  CoverButton.IsEnabled=Rows.SelectedItem!=null;
  UpdateControls();
  LaunchButton.IsEnabled=profile!=null;
 }
 async Task ReadOnlyAction(Func<Task> work){
  if(SetupIdle){await Run(work);return;}
  try{await work();}catch(Exception e){Say("Unable to load details / "+Failure(e));}
 }
 async Task Run(Func<Task> work){
  if(busy)return;
  busy=Busy.IsIndeterminate=true;Body.IsHitTestVisible=false;System.Windows.Input.KeyboardNavigation.SetTabNavigation(Body,System.Windows.Input.KeyboardNavigationMode.None);System.Windows.Input.Keyboard.ClearFocus();
  try{await work();}catch(Exception e){Say("Stopped / "+Failure(e));}
  finally{
   busy=Busy.IsIndeterminate=false;Body.IsHitTestVisible=true;
   System.Windows.Input.KeyboardNavigation.SetTabNavigation(Body,System.Windows.Input.KeyboardNavigationMode.Continue);
   if(linkPending){linkPending=false;QueueLinks();}
   if(deferredRunnerCheck&&BuildPage.Visibility==Visibility.Visible)_=CheckBuilds(true);
   deferredRunnerCheck=false;
  }
 }
 void Refresh(object s,RoutedEventArgs e){if(!busy)try{Reload();}catch(Exception ex){Say(ex.Message);}}
 void Reload(){
  var old=profile;var list=Profile.Find(cfg.Root).Concat(cfg.Extra.Concat(cfg.LauncherRoots).Distinct(Paths).SelectMany(d=>Profile.Find(d).Where(p=>Paths.Equals(p.Dir,d)||Paths.Equals(p.Runner,d)))).Distinct().OrderBy(p=>p.Label).ToList();
  foreach(var path in cfg.CustomExecutables.Where(path=>!Profile.IsAmericasManager(path)&&File.Exists(path)))
   if(!list.Any(p=>Paths.Equals(LaunchTarget(p),path)))list.Add(CustomProfile(path));
  detectedProfiles=list;
  ApplyProfileFilter(old,false);
  RenderBuilds();
 }
 void ApplyProfileFilter(Profile? old,bool requireSelection){
  var list=detectedProfiles.Where(p=>!IsHidden(p)).ToList();
  var count=detectedProfiles.Count-list.Count;
  HiddenButton.Visibility=count>0?Visibility.Visible:Visibility.Collapsed;
  HiddenButton.Content=$"Hidden launchers ({count})   \u25BE";
  RootLabel.Text=cfg.Root+"\n"+list.Count+" profiles visible";
  Profiles.ItemsSource=list;Profiles.SelectedItem=requireSelection?null:list.FirstOrDefault(p=>p==old)??(cfg.Preferred!=""?list.FirstOrDefault(IsPreferred):list.FirstOrDefault(p=>p.Folders.Any(f=>Directory.Exists(Path.Combine(p.Dir,f)) && Directory.EnumerateFiles(Path.Combine(p.Dir,f)).Any(n=>Binary(n)&&!Protected(Path.GetFileName(n)))))??list.FirstOrDefault());
  if(Profiles.SelectedItem!=null)Profiles.ScrollIntoView(Profiles.SelectedItem);
  if(list.Count>0&&Profiles.SelectedItem==null){RootLabel.Text=requireSelection?"Choose a launcher.":"Default unavailable. Choose a launcher.";Say(RootLabel.Text);}
  if(list.Count==0){profile=null;installed=[];View(false);if(count>0)RootLabel.Text="Restore a hidden launcher to get started.";else if(cfg.Root!="")Say("No supported launcher detected. Use Find launchers or Add unlisted runner.");}
 }
 void SelectProfile(object s,SelectionChangedEventArgs e){
  profile=Profiles.SelectedItem as Profile;
  UpdateSaveLabel();
  LaunchButton.IsEnabled=profile!=null;
  LaunchButton.Content=profile==null?"▶   Launch":"▶   Launch "+profile.Family;
  LaunchButton.ToolTip=profile==null?null:LaunchTarget(profile);
  DefaultButton.Content=profile!=null&&IsPreferred(profile)?"Clear default":"Set as default";linking=null;installed=[];
  try{ReadLocal();}catch(Exception ex){Say(ex.Message);}View(online);
 }
 static void Guard(string path){
  for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))
   if((File.Exists(p)||Directory.Exists(p))&&File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked paths blocked: "+p);
 }
 static bool Binary(string file)=>Path.GetExtension(file).ToLowerInvariant() is ".asi" or ".dll";
 static string Digest(string file){using var stream=File.OpenRead(file);return Convert.ToHexString(SHA256.HashData(stream));}
 static bool Protected(string name)=>Regex.IsMatch(name,@"^(SDL3\.dll$|AudacityHook\.dll$|RhaiHook\.asi$|ViceLuau\.asi$|ViceLua\.asi$|vise-(luau|menu|mnk|textures|vfs|input|console|loader)\.asi$|vise_core\.dll$|ViceHook\.|scarlett[_N]|xinput|version\.dll|dinput|dxgi\.)",RegexOptions.IgnoreCase);
 void ReadLocal(bool repairGroups=true){
  installed=[];if(profile==null)return; RootLabel.Text=profile.Runner+"\n"+profile.HookLabel+"\n"+Profiles.Items.Count+" profiles visible";
  var versions=new Dictionary<string,Info>(StringComparer.OrdinalIgnoreCase);
  var manifest=Path.Combine(profile.Dir,@"mods\ModStore\installed.json");
  if(File.Exists(manifest))try{
   Guard(manifest);using var doc=JsonDocument.Parse(File.ReadAllText(manifest));
   foreach(var mod in doc.RootElement.GetProperty("mods").EnumerateArray())
   foreach(var f in mod.GetProperty("files").EnumerateArray())
    versions[f.GetProperty("path").GetString()!]=new("",mod.GetProperty("version").ToString(),f.GetProperty("sha256").ToString());
  }catch{Say("Could not read ModStore version records.");}
  foreach(var part in profile.ManagedFolders()){
   var folder=Path.Combine(profile.Dir,part);Guard(folder);if(!Directory.Exists(folder))continue;
   foreach(var loc in new[]{folder,Path.Combine(folder,".disabled"),Paths.Equals(folder,profile.Plugins)?folder+"-off":""}){
    if(!Directory.Exists(loc))continue;Guard(loc);
    foreach(var path in Directory.GetFiles(loc)){
     var off=path.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase);
     var name=Path.GetFileName(off?path[..^9]:path);
     if(profile.Roots.Contains(folder,Paths)?!Binary(name):!ScriptEntry(name))continue;Guard(path);
     var key=Path.Combine(folder,name);
     var meta=cfg.Data.GetValueOrDefault(key)??new();
     if(meta.Version==""&&part=="mods"&&versions.TryGetValue(name,out var ver))meta=ver with{Repo=meta.Repo};
     var core=Protected(name);
     var it=new Item{Name=name,Enabled=!off&&folder==loc,Core=core,PathName=path,Key=key,Repo=meta.Repo,Hash=meta.Hash,Version=meta.Version,
      Detail=Path.GetRelativePath(profile.Dir,loc)+"   /   "+(meta.Version==""?"Version unknown":meta.Version+" (recorded)")+(meta.Repo==""?"":"   /   "+meta.Repo),
      Switch=core?Visibility.Collapsed:Visibility.Visible,Scan=scans.GetValueOrDefault(Stamp(path),"")};
     it.BaseDetail=it.Detail;it.Status();installed.Add(it);
    }
   }
  }
  ReadPackages(profile);
  if(repairGroups&&RepairSetupGroups(profile)){Save();ReadLocal(false);return;}
  var loader=Path.Combine(profile.Runner,"vise_core.dll");
  if(profile.Vise&&cfg.Data.TryGetValue(loader,out var coreInfo)&&coreInfo.Repo!=""){
   Guard(loader);
   var hook=new Item{Core=true,Enabled=true,Name="VISE runner",Key=loader,PathName=loader,Repo=coreInfo.Repo,Version=coreInfo.Version,Hash=coreInfo.Hash,Detail=coreInfo.Version+"   /   Shared loader • updates only"};
   hook.Status();installed.Add(hook);
   var count=installed.Count(BundledRunnerPart);
   if(count>0)hook.Detail+=$"   /   {count} bundled · Show components for details";
  }
  installed=installed.OrderBy(x=>x.Core).ThenBy(x=>x.Name).ToList();
  RestoreArchiveGroups(profile);
  UpgradeWorking(profile);
  foreach(var row in installed){
   if(cfg.Data.GetValueOrDefault(row.Key)?.Inferred==true)row.Detail+="   /   Automatic match • unverified";
   if(cfg.Setups.Any(log=>log.Files.Any(f=>Paths.Equals(f.Path,row.PathName)||Paths.Equals(f.Path,row.Key))))row.Detail+="   /   External setup";
   var archive=row.VerifiedBundle??cfg.Comparisons.FirstOrDefault(m=>Paths.Equals(m.Key,row.Key));
   if(archive!=null)row.Detail+="   /   ZIP • "+archive.Files.Count+" files tracked";
   RestoreUpdate(row);
   var members=Members(row);
   if(members.Count>1&&members[0]==row)row.Detail=members.Count+" components / "+row.Detail;
   row.BaseDetail=row.Detail;
  }
  ApplyReleaseVersions();
  QueueLinks();
  if(profile.Folders.Length==0)Say("Launcher detected. No verified plugin folder for this launcher. Installation unavailable.");else if(!profile.Folders.Any(f=>Directory.Exists(Path.Combine(profile.Dir,f))))Say("New hook folders will be created after review.");Describe();LocalCovers();
 }
 static string Stamp(string p)=>p+File.GetLastWriteTimeUtc(p).Ticks+":"+new FileInfo(p).Length;
 void RefreshAfterInstall(){
  ReadLocal();
  if(!online){View(false);if(BuildPage.Visibility==Visibility.Visible)BuildMode(true);}
 }
 static ScrollViewer? ListScroll(DependencyObject parent){
  if(parent is ScrollViewer scroll)return scroll;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
   if(ListScroll(VisualTreeHelper.GetChild(parent,i)) is ScrollViewer found)return found;
  return null;
 }
 void RefreshCatalogRows(){
  if(!online||linking!=null){Display();return;}
  var selected=Rows.SelectedItem as Item;
  var offset=ListScroll(Rows)?.VerticalOffset;
  var index=Rows.SelectedIndex;
  Display();
  if(selected==null)return;
  var current=Rows.Items.Cast<Item>().FirstOrDefault(x=>x.Tracks(selected.Repo));
  if(current==null)return;
  Rows.SelectedItem=current;
  Rows.UpdateLayout();
  if(offset.HasValue&&Rows.SelectedIndex==index)ListScroll(Rows)?.ScrollToVerticalOffset(offset.Value);
  else Rows.ScrollIntoView(current);
 }
 string LibrarySummary(){
  if(profile==null)return "Use Find launchers or Add unlisted runner";
  var rows=VisibleMods().ToList();
  int active=rows.Count(i=>!i.Core&&i.Enabled),disabled=rows.Count(i=>!i.Core&&!i.Enabled);
  int shared=rows.Count(i=>i.Core),off=rows.Count(i=>i.Core&&!i.Enabled);
  return $"{profile.Family}   /   {active} active   ·   {disabled} disabled   ·   {shared} protected"+(off==0?"":$" ({off} off)");
 }
 void View(bool web){
  online=web;FilterBar.Visibility=web?Visibility.Visible:Visibility.Collapsed;Filter.Clear();
  Local.Background=new SolidColorBrush(web?Color.FromRgb(36,44,69):Color.FromRgb(159,33,100));
  Online.Background=web?new SolidColorBrush(Color.FromRgb(159,33,100)):new SolidColorBrush(Color.FromRgb(36,44,69));
  Actions.Visibility=web?Visibility.Collapsed:Visibility.Visible;CatalogActions.Visibility=web?Visibility.Visible:Visibility.Collapsed;
  Summary.Text=web?(linking==null?$"Discover Mods {(cached?"(offline)":"")}   /   {catalog.Count(Discoverable)} mods":"Choose repository for "+linking.Name):LibrarySummary();
  Display();
 }
 void Display(){IEnumerable<Item> source=online?Ranked(catalog,order,siteFilter,categoryFilter):VisibleMods();
  if(!online)foreach(var i in installed){
   var group=Members(i);
   i.GroupName=!expanded&&group.Count>1&&group[0]==i?
    (catalog.FirstOrDefault(c=>i.Repo!=""&&c.Tracks(i.Repo))?.Name??(i.Repo==""?i.Name:i.Repo.Split('/').Last().Replace("aviary:",""))):"";
  }
  PairButton.Visibility=linking==null?Visibility.Collapsed:Visibility.Visible;
  InstallButton.Visibility=linking==null?Visibility.Visible:Visibility.Collapsed;
  if(online&&linking!=null)source=source.OrderByDescending(row=>MatchMod(linking,row)).Select(row=>new Item{Stats=row.Stats,Description=row.Description,AvId=row.AvId,Live=row.Live,Project=row.Project,Alias=row.Alias,ListingId=row.ListingId,Art=row.Art,Hints=row.Hints,Name=row.Name,Repo=row.Repo,Detail=row.Detail,State=MatchMod(linking,row)?"Possible match":row.State});
  var list=source.ToList();
  if(online)foreach(var row in list)row.Warning=Compatibility(row);
  Rows.ItemsSource=list.Where(i=>Matches(i,Filter.Text)||!online&&!expanded&&(Members(i).Any(x=>Matches(x,Filter.Text))||
   ViseLoader(i)&&installed.Any(x=>ViseCompanion(x)&&UpdateTarget(x)==i&&Matches(x,Filter.Text)))).ToList();
  if(online&&linking==null)Summary.Text=$"Discover Mods   /   {Rows.Items.Count} of {catalog.Count(Discoverable)} mods"+(cached?" (offline)":"");
  Rows.SelectedItem=Rows.Items.Cast<Item>().FirstOrDefault();if(Rows.SelectedItem!=null)Rows.ScrollIntoView(Rows.SelectedItem);Hero(Rows.SelectedItem as Item);UpdateDetails();UpdateControls();}
 void Search(object s,TextChangedEventArgs e)=>Display();
 void Selected(object s,SelectionChangedEventArgs e){Hero(Rows.SelectedItem as Item);UpdateDetails();UpdateControls();}
 void ShowLocal(object s,RoutedEventArgs e){
  BuildMode(false);
  if(busy){if(!SetupIdle)View(false);return;}
  linking=null;
  try{ReadLocal();}catch(Exception ex){Say(ex.Message);}
  View(false);
 }
 void ShowOnline(object s,RoutedEventArgs e){BuildMode(false);linking=null;View(true);if(!busy&&(cached||DateTime.UtcNow>=freshUntil))Catalog(s,e);}
 Item Pick()=>Rows.SelectedItem as Item??throw new Exception("Select a row first.");
 Profile Ready(){
  var p=profile??throw new Exception("Select a launcher.");Guard(p.Dir);
  if(!File.Exists(Path.Combine(p.Dir,p.Exe))||p.Folders.Length==0)throw new Exception("Unsupported or missing launcher layout.");
  if(Process.GetProcesses().Any(proc=>Profile.Runners.ContainsKey(proc.ProcessName+".exe")||Regex.IsMatch(proc.ProcessName,"^(vodka|victory|larp|scarlettlauncher|americaslauncher|game_scarlett)",RegexOptions.IgnoreCase)))throw new Exception("Close the game and launchers first.");
  return p;
 }
 static async Task<string> FileHashAsync(string file){
  Guard(file);
  using var handle=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
  return Convert.ToHexString(await SHA256.HashDataAsync(handle));
 }
 Task Inspect(Item it)=>InspectMany(Members(it));
 async Task InspectMany(IEnumerable<Item> items){
  List<(string Name,string Hash)> batch=[];
  var groups=new List<(Item item,int start,int count,string stamp)>();
  foreach(var it in items.Distinct()){
   cancel?.Token.ThrowIfCancellationRequested();
   int start=batch.Count;
   try{
    var stamp=Stamp(it.PathName);
    if(it.PackageId!="")await ScanPackage(it,false,batch);
    else{
     var hash=await FileHashAsync(it.PathName);
     if(it.Hash!=""&&!Paths.Equals(hash,it.Hash))throw new IOException("Hash mismatch");
     batch.Add((it.PathName,hash));
    }
    groups.Add((it,start,batch.Count-start,stamp));
   }catch(Exception ex){
    batch.RemoveRange(start,batch.Count-start);
    it.Scan="Blocked / "+ex.Message;it.Status();Say(it.Name+" / "+it.Scan);
   }
  }
  if(batch.Count==0)return;
  await CheckBatch(batch,true);
  var results=lastBatch.ToLookup(r=>r.Hash,Paths);
  foreach(var (it,start,count,stamp) in groups){
   var worst=batch.GetRange(start,count).Select(x=>results[x.Hash].First().Result)
    .OrderByDescending(x=>x.Review).ThenByDescending(x=>x.Flags??3).First();
   if(!File.Exists(it.PathName)||Stamp(it.PathName)!=stamp)it.Scan="Changed during scan";
   else scans[stamp]=it.Scan=worst.Text.Split('\n')[0];
   it.Status();
  }
 }
 async void ScanAll(object s,RoutedEventArgs e)=>await Run(async()=>{
  cancel=new();Detect.Content="Cancel scan";
  try{await InspectMany(installed);Say("Profile scan complete.");}
  catch(OperationCanceledException){Say("Profile scan canceled.");}
  finally{cancel.Dispose();cancel=null;Detect.Content="Find launchers";}
 });
 async void ScanOne(object s,RoutedEventArgs e)=>await Run(()=>Inspect(Pick()));
 async void Toggle(object s,RoutedEventArgs e)=>await Run(async()=>{
  var it=(Item)((FrameworkElement)s).DataContext;
  try{
   Ready();Guard(it.PathName);Guard(it.Key);
   if(!installed.Contains(it)||it.Core)throw new Exception("Protected component.");
   if(!expanded&&Members(it).Count>1){await ToggleGroup(it);return;}
   GuardShared(it);
   if(it.PackageId!=""){await TogglePackage(Ready(),it);return;}
   var dest=it.Enabled?it.Key+".disabled":it.Key;
   if(File.Exists(dest))throw new Exception("Destination already exists. Nothing overwritten.");
   if(!it.Enabled){Say("Checking integrity / "+it.Name);
    var hash=await FileHashAsync(it.PathName);
    if(it.Hash!=""&&!hash.Equals(it.Hash,StringComparison.OrdinalIgnoreCase))throw new Exception("Recorded hash mismatch.");
    if(!await Gate(it.PathName,hash))return;
    Ready();if(await Task.Run(()=>Digest(it.PathName))!=hash)throw new Exception("File changed.");
   }
   File.Move(it.PathName,dest);Say("Moved to "+dest);
  }finally{
   var keep=Filter.Text;ReadLocal();Filter.Text=keep;Display();
   var restored=Rows.Items.Cast<Item>().FirstOrDefault(x=>x.Key==it.Key&&x.Enabled!=it.Enabled)??Rows.Items.Cast<Item>().FirstOrDefault(x=>x.PathName==it.PathName);
   if(restored!=null){Rows.SelectedItem=restored;Rows.ScrollIntoView(restored);}
   Summary.Text=LibrarySummary();
  }
 });
}
