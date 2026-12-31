using System.IO.Compression;
using System.Windows.Media;
using System.Reflection.PortableExecutable;
record BuildReceipt(string Source,string Root,string Version,string Asset,string Hash,Dictionary<string,string> Files);
partial class Manager{
 record Source(string Name,string Repo,string Family,string Pattern,bool Hub=false,ForkReview? Review=null,bool Unreviewed=false){
  public string Site=>Repo switch{
   "larpcity/larp"=>"https://git.larpcity.xyz/larpcity/larp",
   "ByBogdy/victory-bogdy"=>"https://victorybogdy.xyz/git/victory-bogdy/victory-bogdy",
   _=>"https://"+(Hub?"git.gtahub.st":"github.com")+"/"+Repo
  };
  public string Api=>(Repo switch{
   "larpcity/larp"=>"https://git.larpcity.xyz/api/v1/repos/larpcity/larp",
   "ByBogdy/victory-bogdy"=>"https://victorybogdy.xyz/git/api/v1/repos/victory-bogdy/victory-bogdy",
   _=>(Hub?"https://git.gtahub.st/api/v1/repos/":"https://api.github.com/repos/")+Repo
  })+"/releases/"+(Review==null?"latest":"tags/"+Review.Tag);
 }
 static readonly Source[] Sources=[
  new("Vodka Continued","ClemEsBot1/vodka-continued","Vodka Continued",@"vodka-continued.*(?:win|x64).*\.zip",true),
  new("Vodka","skuza/vodka","Vodka",@"vodka.*(?:win|x64).*\.zip",true),
  new("Larp More Better","larp-more-better/larp-more-better","Larp",@"larp.*\.zip"),
  new("LarpCity","larpcity/larp","Larp",@".*full.*\.zip",Unreviewed:true),
  new("Larp AMD","iceboerg00/larp-amd","Larp",@".*\.zip",true,Unreviewed:true),
  new("Darner","TrustNo1/Darner","Darner",@"darner(?:.*\.zip|\.exe)",true),
  new("ReVIctory","ReTerryDavis/ReVIctory","ReVIctory",@".*\.zip|revictory\.exe"),
  new("FoxHound","github/readmet3xt-lab--foxhound","FoxHound",@"foxhound-windows-x64\.zip",true,Unreviewed:true),
  new("VIctory SandBar","SandBar-developer/VIctory-SandBar","VIctory",@".*\.zip|victory\.exe"),
  new("Tequila","recompdev/tequila","Tequila",@"tequila-win64\.zip",Unreviewed:true),
  new("WingVIn","wingvindev/WingVIn","WingVIn",@"WingVIn-windows-x64\.zip",true,Unreviewed:true),
  new("Original CNF","recklessfish/CNF-Larp","Larp",@"larp\.zip",true,Unreviewed:true),
  new("VIctory Bogdy","ByBogdy/victory-bogdy","VIctory",@".*\.zip|victory(?:-amd)?\.exe",Unreviewed:true),
  new("Suspect Classic","DKSus17/Suspect","Suspect Classic",@"Suspect-Classic-3\.\d+\.\d+\.zip",Unreviewed:true),
  new("Suspect Native","DKSus17/Suspect","Suspect Native",@"Suspect-Native-\d+\.\d+\.\d+\.exe",Unreviewed:true),
  new("Coroq","InternalEXE/coroq","Coroq",@"Coroq-windows-x64\.zip",true,Unreviewed:true),
  new("Gimzzy","gimzzy/GimzzyLarp","Larp",@".*\.zip",true,Unreviewed:true),
  new("Vodka RDNA","VGLALALA/vodka-rdna","Vodka RDNA",@"vodka[-_]rdna.*\.zip",true,Unreviewed:true),
  new("Vodka (archive)","AlphaJack/vodka_backup","Vodka",@"vodka-win64\.zip",true,Unreviewed:true)
 ];
 static string FieldOf(JsonElement e,string key)=>e.TryGetProperty(key,out var v)?v.ToString():"";
 static string RunnerFeed(Source s)=>s.Review!=null?s.Api:s.Api[..^"/latest".Length]+(s.Api.StartsWith("https://api.github.com/")?"?per_page=40":"?limit=50");
 static ReleaseData RunnerRelease(Source source,string json){
  if(source.Review!=null)return BuildRelease(source,json);
  using var doc=JsonDocument.Parse(json);
  ReleaseData? first=null;
  foreach(var row in doc.RootElement.EnumerateArray().Take(50)){
   if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty("assets",out var files)||files.ValueKind!=JsonValueKind.Array||
      FieldOf(row,"draft")=="True"||FieldOf(row,"prerelease")=="True"||
      Regex.IsMatch(FieldOf(row,"tag_name"),@"(?:^|[._-])(?:alpha|beta|rc|nightly|preview|dev)\d*(?:$|[._-])",RegexOptions.IgnoreCase))continue;
   var release=BuildRelease(source,row.GetRawText());
   first??=release;
   if(release.assets.Length>0)return release;
  }
  return first??throw new IOException("No stable runner release found.");
 }
 static ReleaseData BuildRelease(Source s,string json){
  using var doc=JsonDocument.Parse(json);
  var r=doc.RootElement;var tag=FieldOf(r,"tag_name");
  if(!Regex.IsMatch(tag,@"\A[\w.+-]{1,100}\z")||FieldOf(r,"draft")=="True"||FieldOf(r,"prerelease")=="True")throw new IOException("No stable release");
  if(s.Review!=null&&s.Review.Tag!=tag)throw new IOException("Unexpected launcher version.");
  var sums=FindSums(s,r,tag);
  var assets=new List<Asset>();
  foreach(var a in r.GetProperty("assets").EnumerateArray()){
   var n=FieldOf(a,"name");var link=FieldOf(a,"browser_download_url");
   if(!Regex.IsMatch(n,@"\A[A-Za-z0-9][A-Za-z0-9._ ()+-]{0,130}\z")||!Regex.IsMatch(n,@"\A(?:"+s.Pattern+@")\z",RegexOptions.IgnoreCase)||
    Regex.IsMatch(n,"linux|macos|arm64|source|symbols|update|patch|debug|pdb|sdk|server",RegexOptions.IgnoreCase))continue;
   if(!Uri.TryCreate(link,UriKind.Absolute,out var u)||!u.IsDefaultPort||u.UserInfo!=""||u.Query!=""||u.Fragment!=""||
      !Paths.Equals(Uri.UnescapeDataString(u.GetLeftPart(UriPartial.Path)),s.Site+"/releases/download/"+tag+"/"+n))continue;
   if(!long.TryParse(FieldOf(a,"size"),out var size)||size is <=0 or >2147483648L)continue;
   var digest=FieldOf(a,"digest");
   if(digest!=""&&!Regex.IsMatch(digest,@"^sha256:[A-Fa-f0-9]{64}$"))continue;
   if(s.Review is {} review){
    if(n!=review.Package||digest!=""&&!Paths.Equals(digest,"sha256:"+review.Sha256))continue;
    digest="sha256:"+review.Sha256;
   }
   string? hash=digest==""?null:digest;
   if(s.Hub){
    hash??=BodyHash(FieldOf(r,"body"),n);
    assets.Add(new HubFile(n,link,size,hash,HubId(a),sums));
   }else assets.Add(new(n,link,size,hash));
  }
  // Suspect publishes both engines on one tag, sometimes at different versions.
  if(s.Repo=="DKSus17/Suspect"&&assets.Count==1)tag="v"+NumberOf(assets[0].name);
  return new(tag,null,assets.ToArray()){PublisherImage=PublisherImage(s,r)};
 }
 static string Hint(Profile p,string name){
  try{var f=Path.Combine(p.Dir,name);Guard(f);if(File.Exists(f)&&new FileInfo(f).Length<100000)return File.ReadAllText(f).Trim();}catch{}
  return "";
 }
 static string NumberOf(string tag)=>Regex.Match(tag,@"(?<!\d)\d+\.\d+(?:\.\d+){0,2}").Value;
 (Source? source,string version) Identify(Profile p){
  var receipt=cfg.Builds.FirstOrDefault(b=>Paths.Equals(b.Root,p.Dir));
  var meta=Hint(p,".al-release.txt");
  string Read(string key)=>Regex.Match(meta,"(?m)^"+key+"=(.*)$").Groups[1].Value.Trim();
  var build=Hint(p,"BUILD.txt");
  var match=Sources.Concat(activeSources).FirstOrDefault(s=>s.Family==p.Family&&(receipt!=null?s.Repo==receipt.Source:Paths.Equals(Read("url").TrimEnd('/'),s.Site)));
  if(match==null&&receipt==null&&p.Family=="Vodka"&&Paths.Equals(Read("url").TrimEnd('/'),"https://git.gtahub.st/github/git.vodka.build--skuza--vodka"))match=Sources[1];
  if(match==null&&receipt==null&&p.Family=="VIctory"&&Paths.Equals(Read("url").TrimEnd('/'),"https://victorybogdy.xyz/git/victory-bogdy/victory-bogdy"))match=Sources.Single(s=>s.Repo=="ByBogdy/victory-bogdy");
  if(match==null&&receipt!=null)return(new Source(receipt.Source,receipt.Source,p.Family,""),NumberOf(receipt.Version));
  if(match==null&&p.Family=="Larp"){
   if(Hint(p,"README.txt").StartsWith("LMB LAUNCHER")||Hint(p,"release-manifest.json").Contains("moonshot-v1"))match=Sources[2];
   else if(build.StartsWith("LarpCity",StringComparison.OrdinalIgnoreCase))match=Sources[3];
   else if(Path.GetFileName(p.Exe).Equals("larp-amd.exe",StringComparison.OrdinalIgnoreCase))match=Sources[4];
  }
  if(match==null&&Read("url")==""&&p.Family=="Vodka")match=Sources[1];
  if(match==null&&Read("url")==""&&Sources.Count(s=>s.Family==p.Family)==1)match=Sources.First(s=>s.Family==p.Family);
  if(match==null)return(null,"");
  string tag=receipt?.Version??Read("tag");
  if(match==Sources[2]&&Hint(p,"installed-version.txt") is {Length:>0} lmb)tag=lmb;
  if(match==Sources[3]&&build!="")tag=build.Split('\n')[0];
  if(tag=="")try{tag=FileVersionInfo.GetVersionInfo(LaunchTarget(p)).ProductVersion??"";}catch{}
  return(match,NumberOf(tag));
 }
 readonly Dictionary<Source,ReleaseData> releasesByBuild=new();
 readonly Dictionary<Source,string> buildErrors=new();
 bool checkingBuilds,queuedFullCheck,checkingAll;
 async Task CheckBuilds(bool all){
  if(checkingBuilds){queuedFullCheck|=all&&!checkingAll;return;}
  checkingBuilds=true;
  checkingAll=all;
  try{
   await Task.WhenAll(RefreshCatalog(),RefreshRace(),RefreshGameplay(),Task.Run(()=>ThisPC.Value));
   foreach(var item in activeSources.Where(s=>!CanFetch(s))){releasesByBuild.Remove(item);buildErrors.Remove(item);}
   checkingAll|=BuildPage.Visibility==Visibility.Visible||queuedFullCheck;
   queuedFullCheck=false;
   var set=checkingAll?RunnerSources:detectedProfiles.Select(p=>Identify(p).source).OfType<Source>().Distinct().ToArray();
   RenderBuilds();
   using var slots=new SemaphoreSlim(3);
   await Task.WhenAll(set.Where(CanFetch).GroupBy(RunnerFeed).Select(async group=>{
    await slots.WaitAsync();
    try{
     var json=await ReleaseJson(group.Key);
     foreach(var s in group){
      try{releasesByBuild[s]=RunnerRelease(s,json);buildErrors.Remove(s);}
      catch(Exception ex){releasesByBuild.Remove(s);buildErrors[s]=ex.Message;Say(s.Name+" / "+ex.Message);}
     }
    }catch(Exception ex){
     foreach(var s in group){
      releasesByBuild.Remove(s);
      if(Blocked(ex)){blockedSources.Add(s);buildErrors.Remove(s);}else buildErrors[s]=ex.Message;
      Say(s.Name+" / "+ex.Message);
     }
    }
    finally{slots.Release();}
   }));
  }catch(Exception ex){Say(ex.Message);}
  finally{
   checkingBuilds=false;RenderBuilds();
   if(queuedFullCheck){queuedFullCheck=false;_ = CheckBuilds(true);}
  }
 }
 void BuildMode(bool show){
  BuildPage.Visibility=show?Visibility.Visible:Visibility.Collapsed;
  ModPage.Visibility=ImportButton.Visibility=show?Visibility.Collapsed:Visibility.Visible;
  BuildTab.Background=show?Brushes.DarkMagenta:new SolidColorBrush(Color.FromRgb(36,44,69));
  if(show){Local.Background=Online.Background=new SolidColorBrush(Color.FromRgb(36,44,69));RenderBuilds();}
 }
 bool deferredRunnerCheck;
 void ShowBuilds(object sender,RoutedEventArgs e){
  BuildMode(true);
  if(!RunnerSources.Any(s=>CanFetch(s)&&!releasesByBuild.ContainsKey(s)))return;
  if(busy)deferredRunnerCheck=true;
  else _=CheckBuilds(true);
 }
 void RefreshBuilds(object sender,RoutedEventArgs e){
  try{Reload();_ = CheckBuilds(true);}catch(Exception ex){Say(ex.Message);}
 }
 void ChooseExe(object sender,RoutedEventArgs e){
  if(busy)return;
  var dlg=new Microsoft.Win32.OpenFileDialog{Title="Add an unlisted runner • select its executable",Filter="Windows runner|*.exe"};
  if(dlg.ShowDialog(this)!=true)return;
  try{
   var chosen=RegisterRunner(dlg.FileName,cfg);
   SetHidden(chosen,false,Save);Reload();
   Profiles.SelectedItem=detectedProfiles.FirstOrDefault(p=>Paths.Equals(Identity(p),Identity(chosen)));
   if(Profiles.SelectedItem!=null)Profiles.ScrollIntoView(Profiles.SelectedItem);
   _=CheckBuilds(false);
  }catch(Exception ex){Say(ex.Message);Notice(this,ex.Message,"Cannot add runner");}
 }
 static Profile RegisterRunner(string path,Config cfg){
   Guard(path);
   if(!File.Exists(path)||!Paths.Equals(Path.GetExtension(path),".exe"))throw new IOException("Choose an existing Windows executable.");
   if(Profile.IsAmericasManager(path))throw new IOException("Select a game runner executable instead of a manager.");
   var dir=Path.GetDirectoryName(path)!;
   var found=Profile.At(dir).Concat(Profile.FrontOnly(dir)).Concat(Profile.At(Path.Combine(dir,"bin"))).FirstOrDefault(p=>Paths.Equals(LaunchTarget(p),path)||Paths.Equals(Path.Combine(p.Dir,p.Exe),path));
   if(found!=null)cfg.LauncherRoots=cfg.LauncherRoots.Append(found.Dir).Distinct(Paths).ToList();
   else cfg.CustomExecutables=cfg.CustomExecutables.Append(path).Distinct(Paths).ToList();
   return found??CustomProfile(path);
 }
 static Button BuildButton(string title,Action act){
  var b=new Button{Content=title,Padding=new Thickness(12,8,12,8)};
  b.Click+=(_,_)=>act();return b;
 }
 Button SetupAction(string title,Action act){
  var button=BuildButton(title,act);
  button.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding(nameof(SetupIdle)){Source=this});
  return button;
 }
 void RenderBuilds(){
  if(BuildCards==null)return;
  string Filter(ComboBox box)=>box.SelectedIndex>0?((ComboBoxItem)box.SelectedItem).Content.ToString()!:"";
  var gpu=Filter(GpuFilter);var os=Filter(OsFilter);
  var pc=ThisPC.Value;PcSpecs.Text="This PC  /  "+pc.Summary;
  BuildCards.Children.Clear();int updates=0;
  var local=detectedProfiles.Select(p=>(p,id:Identify(p))).ToArray();
  var top=TopRunners();
  int Rank(Source s)=>Array.FindIndex(top,x=>Paths.Equals(x.Key,RacePublisher(s)))+1;
  void Card(Source? s,Profile? p,string current){
   if(s!=null&&(!Available(s)||p==null&&!CanFetch(s)))return;
   var latest=s==null?null:releasesByBuild.GetValueOrDefault(s);
   if(s?.Unreviewed==true&&p==null&&latest==null&&!buildErrors.ContainsKey(s)&&!checkingBuilds)return;
   var tag=latest?.tag_name??"";
   string state=p==null?"Not installed":current==""?"Installed · version unknown":"Installed "+current;
   var comparison=NumberOf(tag)==""?"":Compare(current,NumberOf(tag));
   bool newer=p!=null&&latest?.assets.Length>0&&comparison.StartsWith("Update ");
   var rule=s==null?null:RuleFor(s);
   var reports=s==null?null:RaceFor(s);
   var fit=rule==null?null:Assess(pc,rule,reports);
   if(newer&&fit?.Blocked!=true)updates++;
   if(OnlyMine.IsChecked==true&&fit?.Match!=true)return;
   if(rule==null?gpu!=""||os!="":!ShowHardware(rule,reports,gpu,os))return;
   if(BuildPage.Visibility!=Visibility.Visible)return;
   var panel=new StackPanel();
   void Line(string text,Brush brush,int size=13)=>panel.Children.Add(new TextBlock{Text=text,Foreground=brush,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,1,0,4)});
   var title=s?.Name??p!.Label;
   var heading=new DockPanel{Margin=new Thickness(0,0,0,5)};
   heading.Children.Add(BuildIcon(p,title,latest?.PublisherImage));
   heading.Children.Add(new TextBlock{Text=title+(p!=null&&IsHidden(p)?" · Hidden":""),FontSize=17,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.WhiteSmoke,TextWrapping=TextWrapping.Wrap});
   panel.Children.Add(heading);
   if(s!=null&&Rank(s)>0)Line($"Portwatch #{Rank(s)}",Brushes.Turquoise);
   if(fit?.Blocked!=true)Line(CardSpeed(p,current,s,rule,reports),Brushes.LightSkyBlue);
   Line(state+"    /    "+(s==null?"No verified release source":!CanFetch(s)?"Awaiting signed catalog confirmation":latest==null?(buildErrors.ContainsKey(s)?"Check failed · see log":"Checking releases…"):"Latest supported "+tag+(newer?" · Update available":comparison=="Current"?" · Current":"")),newer?Brushes.HotPink:Brushes.Turquoise);
   if(s!=null&&RaceFor(s) is {Testers:>0} lab)
    Line($"Portwatch Race  /  {lab.Score:0.#}%  /  {lab.Testers} testers  /  {(lab.Playable?"Playable":"In testing")}"+(s.Hub?"  /  Download via GTAHub":""),Brushes.LightSteelBlue);
   if(rule!=null){
    Line("Package  /  "+rule.Label+(reports?.Filters is {Length:>0} keys?"     Community  /  "+string.Join(", ",keys):""),Brushes.LightSteelBlue);
    Line(fit!.Message,fit.Blocked?Brushes.LightSalmon:fit.Match?Brushes.Turquoise:Brushes.Wheat);
   }
   if(s?.Unreviewed==true)Line("UNREVIEWED  /  "+s.Site+"\n"+RunnerWarning,Brushes.Wheat);
   if(s?.Family=="Suspect Native")Line("Native can generate additional executable files on first launch. The download report covers only the downloaded program.",Brushes.Wheat);
   if(s?.Review is {} review)Line($"Reviewed {review.Reviewed:yyyy-MM-dd}  /  {review.Test}  /  {review.Tag}",Brushes.LightSteelBlue);
   if(p!=null)Line(LaunchTarget(p),Brushes.LightSteelBlue);
   if(p!=null){
    var actions=new WrapPanel{Margin=new Thickness(0,4,0,2)};panel.Children.Add(actions);
    if(!IsHidden(p))actions.Children.Add(SetupAction("Select profile",()=>{Profiles.SelectedItem=p;Profiles.ScrollIntoView(p);}));
    var receipt=cfg.Builds.FirstOrDefault(x=>Paths.Equals(x.Root,p.Dir));
    actions.Children.Add(SetupAction("VirusTotal results",()=>_ = Run(async()=>{
     var files=new HashSet<string>(Paths){LaunchTarget(p),Path.Combine(p.Dir,p.Exe)};
     List<(string Name,string Hash)> checks=[];
     if(receipt!=null){
      checks.Add((receipt.Asset,receipt.Hash));
      foreach(var key in receipt.Files.Keys.Where(k=>Binary(k)||Paths.Equals(Path.GetExtension(k),".exe")))
       files.Add(Path.Combine(p.Dir,SafeRelative(key)));
     }
     foreach(var file in files){
      Guard(file);
      if(File.Exists(file))checks.Add((file,await FileHashAsync(file)));
     }
     await CheckBatch(checks,true);
    })));
    actions.Children.Add(SetupAction("Remove build",()=>_ = Run(()=>RemoveBuild(p))));
    if(receipt!=null){
     actions.Children.Add(SetupAction("Verify files",()=>_ = Run(async()=>{
      int changed=await Task.Run(()=>receipt.Files.Count(f=>{
       var file=Path.Combine(receipt.Root,SafeRelative(f.Key));Guard(file);
       return !File.Exists(file)||!Paths.Equals(Digest(file),f.Value);
      }));
      Say(p.Label+" / "+receipt.Files.Count+" launcher files checked / "+changed+" missing or changed.");
     })));
    }
   }
   if(s==null||!CanFetch(s)){AddCard();return;}
   var row=new WrapPanel{Margin=new Thickness(0,5,0,0)};panel.Children.Add(row);
   row.Children.Add(BuildButton("Release page",()=>{try{Process.Start(new ProcessStartInfo(s.Site+"/releases"){UseShellExecute=true});}catch(Exception ex){Say(ex.Message);}}));
   if(latest!=null&&latest.assets.Length==0)Line("No supported Windows package with a valid download URL and file size. Check the release page for details.",Brushes.Wheat);
   if(latest!=null&&latest.assets.Length>0&&fit?.Blocked!=true){
    var pick=new ComboBox{ItemsSource=latest.assets.Select(a=>a.name),Width=240,SelectedIndex=latest.assets.Length==1?0:-1,Margin=new Thickness(0,0,8,0),ToolTip="Select the matching Windows package"};
    row.Children.Add(pick);
    if(latest.assets.Length>1)Line("Choose a Windows build from the list before continuing.",Brushes.Wheat);
    void Start(Profile? target,bool checkFirst=false){
     if(checkingBuilds){Notice(this,"Wait for runner checks to finish, then try again.",s.Name);return;}
     if(pick.SelectedIndex<0){Say("Choose a Windows package first.");pick.Focus();pick.IsDropDownOpen=true;return;}
     var asset=latest.assets[pick.SelectedIndex];_=Run(()=>ReviewRunner(s,latest.tag_name,asset,target,checkFirst));
    }
    var externalNative=s.Family=="Suspect Native"&&p!=null&&(!Paths.Equals(p.Exe,"suspect-native.exe")||!cfg.Builds.Any(b=>Paths.Equals(b.Root,p.Dir)&&b.Source==s.Repo));
    row.Children.Add(SetupAction("Check VirusTotal",()=>Start(newer&&!externalNative?p:null,true)));
    if(newer&&externalNative)Line("Use New copy to keep the externally managed engine and its metadata intact.",Brushes.Wheat);
    else if(newer)row.Children.Add(SetupAction("Update",()=>Start(p)));
    row.Children.Add(SetupAction(p==null?"Install…":"New copy…",()=>Start(null)));
   }
   void AddCard()=>BuildCards.Children.Add(new Border{Background=new SolidColorBrush(Color.FromRgb(27,34,57)),Child=panel,CornerRadius=new CornerRadius(9),Padding=new Thickness(16,12,16,12),Margin=new Thickness(0,0,8,9)});
   AddCard();
  }
  foreach(var row in local.OrderBy(x=>x.p.Family))Card(row.id.source,row.p,row.id.version);
  var sources=RunnerSources;
  foreach(var s in sources.Where(s=>!local.Any(x=>x.id.source==s))
    .OrderBy(s=>Rank(s)==0?11:Rank(s))){
   if(FeaturedOnly.IsChecked==true&&top.Length>0&&Rank(s)==0&&s.Family is not ("Coroq" or "Vodka" or "Vodka Continued"))continue;
   Card(s,null,"");
  }
  if(BuildPage.Visibility==Visibility.Visible&&gpu==""&&os==""&&OnlyMine.IsChecked!=true){
   var missing=top.Select((p,i)=>(p,i)).Where(x=>x.p.Value.Title!=""&&!sources.Any(s=>Paths.Equals(RacePublisher(s),x.p.Key)))
    .Select(x=>$"#{x.i+1} {x.p.Value.Title}").ToArray();
   if(missing.Length>0)BuildCards.Children.Add(new TextBlock{Text="No supported download  /  "+string.Join("   ·   ",missing),Foreground=Brushes.LightSteelBlue,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)});
   if(top.Length==0&&FeaturedOnly.IsChecked==true&&!checkingBuilds)BuildCards.Children.Insert(0,new TextBlock{Text="Rankings unavailable. Showing the full catalog.",Foreground=Brushes.Wheat});
  }
  if(BuildPage.Visibility==Visibility.Visible&&BuildCards.Children.Count==0)
   BuildCards.Children.Add(new TextBlock{Text="No matching runners. Try all GPUs and platforms or clear My PC to include unknown results.",Foreground=Brushes.Wheat,TextWrapping=TextWrapping.Wrap});
  if(BuildPage.Visibility==Visibility.Visible)RenderRetired(local.Where(x=>x.id.source!=null&&!Available(x.id.source)).Select(x=>(x.p,x.id.source!.Name,x.id.version)).ToArray());
  BuildTab.Content=updates==0?"Runners":"Runners ("+updates+")";
  BuildStatus.Text=checkingBuilds?"Checking publisher releases…":$"{local.Length} detected   /   {updates} update{(updates==1?"":"s")}   /   {buildErrors.Count} checks unavailable   /   {(catalogOnline?"Signed catalog "+catalogRevision:"Offline list · forks paused")}";
 }
}
