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
record Profile(string Label,string Dir,string Family,string Exe){
 public override string ToString()=>Label;
 public string[] Folders=>Family switch{"Scarlett"=>["plugins"],"Vodka"=>["mods","plugins"],"Americas"=>[],"Larp"=>["mods",@"bin\mods"],_=>["mods"]};
 public static IEnumerable<Profile> Find(string root){
  if(!Directory.Exists(root))yield break;
  var dirs=new List<string>{root};
  for(int i=0;i<2;i++)dirs.AddRange(dirs.ToArray().Where(d=>RelativeDepth(d)==i).SelectMany(d=>Directory.EnumerateDirectories(d,"*",new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint})).Take(500));
  int RelativeDepth(string d)=>d==root?0:Path.GetRelativePath(root,d).Split('\\').Length;
  foreach(var d in dirs)
  foreach(var (exe,f) in new[]{("vodka.exe","Vodka"),("ScarlettLauncher.exe","Scarlett"),("victory-amd.exe","VIctory"),("victory.exe","VIctory"),(@"bin\larp.exe","Larp"),("AmericasLauncher.exe","Americas")})
   if(File.Exists(Path.Combine(d,exe)))yield return new(f+(f is "Larp" or "VIctory" or "Scarlett"?"  ·  "+Path.GetFileName(d).Replace("ScarlettLauncher-",""):""),d,f,exe);
 }
}
record Info(string Repo="",string Version="",string Hash="");
class Config{
 public Dictionary<string,List<string>> TrashFiles{get;set;}=new();
 public List<PackageFile> Resources{get;set;}=new();
 public List<string> CreatedFolders{get;set;}=new();
 public List<string> Working{get;set;}=new();
 public string Root{get;set;}=""; public List<string> Extra{get;set;}=new();
 public Dictionary<string,Info> Data{get;set;}=new();
}
partial class Item:System.ComponentModel.INotifyPropertyChanged{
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
 public void Status()=>State=string.Join("  ·  ",new[]{Core?"Protected":Enabled?"On":"Off",Scan,Update}.Where(s=>s!=""));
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
  #endif
  using var mutex=new System.Threading.Mutex(true,"Local\\G6ProfileManager",out var first);
  if(!first)return 0;
  var application=new Application();
  SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(application.Dispatcher));
  var manager=new Manager();
  manager.ContentRendered+=manager.FirstLaunch;
  return application.Run(manager);
 }
 static string AppVersion=>typeof(Manager).Assembly.GetName().Version!.ToString(3);
 public Manager(){
  InitializeComponent();
  VersionLabel.Text="v"+AppVersion;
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
 async Task Run(Func<Task> work){
  if(busy)return;
  busy=Busy.IsIndeterminate=true;Body.IsHitTestVisible=false;System.Windows.Input.KeyboardNavigation.SetTabNavigation(Body,System.Windows.Input.KeyboardNavigationMode.None);System.Windows.Input.Keyboard.ClearFocus();
  try{await work();}catch(Exception e){Say("Stopped • "+e.Message);}
  finally{busy=Busy.IsIndeterminate=false;Body.IsHitTestVisible=true;System.Windows.Input.KeyboardNavigation.SetTabNavigation(Body,System.Windows.Input.KeyboardNavigationMode.Continue);}
 }
 void Folder(object s,RoutedEventArgs e){
  if(busy)return;
  var dialog=new Microsoft.Win32.OpenFolderDialog{Title="Choose the game folder or launcher folder"};
  if(dialog.ShowDialog()==true)try{cfg.Root=dialog.FolderName;cfg.Extra.Clear();Reload();Save();if(Profiles.Items.Count==0&&Confirm("No active plugin layout found nearby. Review options for a wider launcher search?"))Discover(this,new());}catch(Exception ex){Say(ex.Message);}
 }
 void Refresh(object s,RoutedEventArgs e){if(!busy)try{Reload();}catch(Exception ex){Say(ex.Message);}}
 void Reload(){
  var old=profile;var list=Profile.Find(cfg.Root).Concat(cfg.Extra.SelectMany(d=>Profile.Find(d).Where(p=>p.Dir==d))).Distinct().OrderBy(p=>p.Label).ToList();
  RootLabel.Text=cfg.Root+"\n"+list.Count+" profiles detected";
  Profiles.ItemsSource=list;Profiles.SelectedItem=list.FirstOrDefault(p=>p==old)??list.FirstOrDefault(p=>p.Folders.Any(f=>Directory.Exists(Path.Combine(p.Dir,f)) && Directory.EnumerateFiles(Path.Combine(p.Dir,f)).Any(n=>Binary(n)&&!Protected(Path.GetFileName(n)))))??list.FirstOrDefault();
  if(list.Count==0){profile=null;installed=[];View(false);if(cfg.Root!="")Say("No supported launcher detected. Choose a game folder.");}
 }
 void SelectProfile(object s,SelectionChangedEventArgs e){
  profile=Profiles.SelectedItem as Profile;linking=null;installed=[];
  try{ReadLocal();}catch(Exception ex){Say(ex.Message);}View(online);
 }
 static void Guard(string path){
  for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))
   if((File.Exists(p)||Directory.Exists(p))&&File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked paths blocked: "+p);
 }
 static bool Binary(string file)=>Path.GetExtension(file).ToLowerInvariant() is ".asi" or ".dll";
 static string Digest(string file){using var stream=File.OpenRead(file);return Convert.ToHexString(SHA256.HashData(stream));}
 static bool Protected(string name)=>Regex.IsMatch(name,@"^(vise-|ViceHook\.|scarlett[_N]|xinput|version\.dll|dinput|dxgi\.)",RegexOptions.IgnoreCase);
 void ReadLocal(){
  installed=[];if(profile==null)return; RootLabel.Text=profile.Dir+"\n"+Profiles.Items.Count+" profiles detected";
  var versions=new Dictionary<string,Info>(StringComparer.OrdinalIgnoreCase);
  var manifest=Path.Combine(profile.Dir,@"mods\ModStore\installed.json");
  if(File.Exists(manifest))try{
   Guard(manifest);using var doc=JsonDocument.Parse(File.ReadAllText(manifest));
   foreach(var mod in doc.RootElement.GetProperty("mods").EnumerateArray())
   foreach(var f in mod.GetProperty("files").EnumerateArray())
    versions[f.GetProperty("path").GetString()!]=new("",mod.GetProperty("version").ToString(),f.GetProperty("sha256").ToString());
  }catch{Say("Could not read ModStore version records.");}
  foreach(var part in profile.Folders){
   var folder=Path.Combine(profile.Dir,part);Guard(folder);if(!Directory.Exists(folder))continue;
   foreach(var loc in new[]{folder,Path.Combine(folder,".disabled"),part=="plugins"?folder+"-off":""}){
    if(!Directory.Exists(loc))continue;Guard(loc);
    foreach(var path in Directory.GetFiles(loc)){
     var off=path.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase);
     var name=Path.GetFileName(off?path[..^9]:path);
     if(!Binary(name))continue;Guard(path);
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
  if(profile.Folders.Length==0)Say("Launcher detected. No verified plugin folder for this launcher. Installation unavailable.");else if(!profile.Folders.Any(f=>Directory.Exists(Path.Combine(profile.Dir,f))))Say("No plugin folder detected. Only supported VISE package ZIPs can be installed.");Describe();LocalCovers();installed=installed.OrderBy(x=>x.Core).ThenBy(x=>x.Name).ToList();
 }
 static string Stamp(string p)=>p+File.GetLastWriteTimeUtc(p).Ticks+":"+new FileInfo(p).Length;
 void View(bool web){
  online=web;Filter.Clear();
  Local.Background=new SolidColorBrush(web?Color.FromRgb(36,44,69):Color.FromRgb(159,33,100));
  Online.Background=web?new SolidColorBrush(Color.FromRgb(159,33,100)):new SolidColorBrush(Color.FromRgb(36,44,69));
  Actions.Visibility=web?Visibility.Collapsed:Visibility.Visible;CatalogActions.Visibility=web?Visibility.Visible:Visibility.Collapsed;
  Summary.Text=web?(linking==null?$"Discover Mods {(cached?"(offline)":"")}   /   {catalog.Count} mods":"Choose repository for "+linking.Name):profile==null?"Choose a game folder":profile.Family+"   /   "+installed.Count(x=>x.Enabled)+" active   ·   "+installed.Count(x=>!x.Enabled)+" disabled   ·   "+installed.Count(x=>x.Core)+" protected";
  Display();
 }
 void Display(){IEnumerable<Item> source=online?catalog:installed;
  if(online&&linking!=null)source=catalog.OrderByDescending(row=>MatchMod(linking,row)).Select(row=>new Item{Description=row.Description,AvId=row.AvId,Live=row.Live,Project=row.Project,Alias=row.Alias,ListingId=row.ListingId,Art=row.Art,Hints=row.Hints,Name=row.Name,Repo=row.Repo,Detail=row.Detail,State=MatchMod(linking,row)?"Possible match":row.State});
  var list=source.ToList();
  if(online)foreach(var row in list)row.Warning=Compatibility(row);
  Rows.ItemsSource=list.Where(i=>Matches(i,Filter.Text)).ToList();
  Rows.SelectedItem=Rows.Items.Cast<Item>().FirstOrDefault(i=>i.LocalArt!="")??Rows.Items.Cast<Item>().FirstOrDefault();if(Rows.SelectedItem!=null)Rows.ScrollIntoView(Rows.SelectedItem);Hero(Rows.SelectedItem as Item);UpdateDetails();}
 void Search(object s,TextChangedEventArgs e)=>Display();
 void Selected(object s,SelectionChangedEventArgs e){DeleteButton.IsEnabled=!online&&Rows.SelectedItem is Item {Core:false};WorksButton.Content=Rows.SelectedItem is Item i&&cfg.Working.Contains(i.Key)?"Undo confirmation":"Works here";Hero(Rows.SelectedItem as Item);UpdateDetails();}
 void ShowLocal(object s,RoutedEventArgs e){linking=null;View(false);}
 void ShowOnline(object s,RoutedEventArgs e){linking=null;View(true);if(cached||DateTime.UtcNow>=freshUntil)Catalog(s,e);}
 Item Pick()=>Rows.SelectedItem as Item??throw new Exception("Select a row first.");
 Profile Ready(){
  var p=profile??throw new Exception("Select a launcher.");Guard(p.Dir);
  if(!File.Exists(Path.Combine(p.Dir,p.Exe))||p.Folders.Length==0)throw new Exception("Unsupported or missing launcher layout.");
  if(Process.GetProcesses().Any(proc=>Regex.IsMatch(proc.ProcessName,"^(vodka|victory|larp|scarlettlauncher|americaslauncher|game_scarlett)",RegexOptions.IgnoreCase)))throw new Exception("Close the game and launchers first.");
  return p;
 }
 static async Task<string> Scan(string file){
  Guard(file);
  var defender=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Windows Defender\MpCmdRun.exe");
  using var handle=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
  var hash=Convert.ToHexString(await SHA256.HashDataAsync(handle));
  using var proc=Process.Start(new ProcessStartInfo(defender){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,ArgumentList={"-Scan","-ScanType","3","-File",file,"-DisableRemediation"}})!;
  var output=proc.StandardOutput.ReadToEndAsync();var error=proc.StandardError.ReadToEndAsync();
  try{await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(6));}catch{proc.Kill(true);throw;}
  var result=(await output+" "+await error).Trim();
  if(proc.ExitCode!=0||!result.Contains("found no threats",StringComparison.OrdinalIgnoreCase))throw new ScanFailure(hash,$"Defender blocked or inconclusive ({proc.ExitCode}) • "+result);
  return hash;
 }
 async Task Inspect(Item it){
  Say("Defender scanning "+it.Name);
  try{
   if(it.PackageId!=""){
    await ScanPackage(it,false);it.Scan="Package checked";it.Status();Say(it.Name+" / "+it.Scan);return;
   }
   var hash=await ScanChecked(it.PathName);
   it.Scan="Defender clear • VT manual";
   if(it.Hash!=""&&!it.Hash.Equals(hash,StringComparison.OrdinalIgnoreCase))it.Scan="Hash mismatch";
   else if(vtKey!=""){it.Scan="Defender clear • "+await Reputation(hash);}
   Say(it.Name+" • "+it.Scan+" • SHA256 "+hash);
  }catch(Exception ex){it.Scan="Blocked / error";Say(it.Name+" • "+ex.Message);}
  if(File.Exists(it.PathName))scans[Stamp(it.PathName)]=it.Scan;it.Status();
 }
 async void ScanAll(object s,RoutedEventArgs e)=>await Run(async()=>{
  cancel=new();Detect.Content="Cancel scan";
  try{
   foreach(var it in installed){
    cancel.Token.ThrowIfCancellationRequested();
    if(vtKey!=""&&calls.Count>=4){
     var wait=calls.Peek().AddSeconds(61)-DateTime.UtcNow;
     if(wait>TimeSpan.Zero){
      Say("Waiting for VirusTotal quota • "+Math.Ceiling(wait.TotalSeconds)+" seconds");
      await Task.Delay(wait,cancel.Token);
     }
    }
    await Inspect(it);
   }
   Say($"Scan complete • {installed.Count(i=>!i.Scan.StartsWith("Defender clear"))} need review."+(vtKey==""?" VirusTotal not checked automatically.":""));
  }catch(OperationCanceledException){Say("Profile scan canceled.");}
  finally{cancel.Dispose();cancel=null;Detect.Content="Find launchers";}
 });
 async void ScanOne(object s,RoutedEventArgs e)=>await Run(()=>Inspect(Pick()));
 async void Toggle(object s,RoutedEventArgs e)=>await Run(async()=>{
  var it=(Item)((FrameworkElement)s).DataContext;
  try{
   Ready();Guard(it.PathName);Guard(it.Key);
   if(!installed.Contains(it)||it.Core)throw new Exception("Protected component.");
   if(it.PackageId!=""){await TogglePackage(Ready(),it);return;}
   var dest=it.Enabled?it.Key+".disabled":it.Key;
   if(File.Exists(dest))throw new Exception("Destination already exists. Nothing overwritten.");
   if(!it.Enabled){Say("Defender scanning "+it.Name);
    var hash=await ScanChecked(it.PathName);Say(it.Name+" • Defender found no threats.");
    if(it.Hash!=""&&!hash.Equals(it.Hash,StringComparison.OrdinalIgnoreCase))throw new Exception("Recorded hash mismatch.");
    if(!await Gate(it.PathName,hash))return;
    Ready();if(await Task.Run(()=>Digest(it.PathName))!=hash)throw new Exception("File changed.");
   }
   File.Move(it.PathName,dest);Say("Moved to "+dest);
  }finally{
   var keep=Filter.Text;ReadLocal();Filter.Text=keep;Display();
   var restored=Rows.Items.Cast<Item>().FirstOrDefault(x=>x.Key==it.Key&&x.Enabled!=it.Enabled)??Rows.Items.Cast<Item>().FirstOrDefault(x=>x.PathName==it.PathName);
   if(restored!=null){Rows.SelectedItem=restored;Rows.ScrollIntoView(restored);}
   Summary.Text=profile?.Family+"   /   "+installed.Count(x=>x.Enabled)+" active   ·   "+installed.Count(x=>!x.Enabled)+" disabled   ·   "+installed.Count(x=>x.Core)+" protected";
  }
 });
}
