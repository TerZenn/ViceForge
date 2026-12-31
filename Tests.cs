using System.Net.Http;
using System.Windows.Media.Imaging;
using System.IO.Compression;
partial class Manager{
 static void TestBuilds(string root,Action<bool,string> check){
  var bin=Directory.CreateDirectory(Path.Combine(root,"bin")).FullName;
  var direct=Path.Combine(bin,"larp.exe");var front=Path.Combine(root,"larp-launcher.exe");
  File.WriteAllText(direct,"bin");File.WriteAllText(front,"ui");
  var profile=Profile.Find(root).Single();
  check(LaunchInfo(profile).FileName==front&&LaunchInfo(profile).WorkingDirectory==root,"prefer Larp frontend above bin");
  File.Delete(front);check(LaunchInfo(profile).FileName==direct,"Larp bin without frontend");File.Delete(direct);
  var source=Sources[0];
  string url=source.Site+"/releases/download/v1.2.0/vodka-continued-win64.zip";
  var json=JsonSerializer.Serialize(new{tag_name="v1.2.0",assets=new[]{new{name="vodka-continued-win64.zip",browser_download_url=url,size=56}}});
  check(BuildRelease(source,json).assets.Length==1,"verified Windows build");
  check(BuildRelease(source,json.Replace("git.gtahub.st","git.gtahub.st.fake")).assets.Length==0,"reject unrelated launcher host");
  var zip=Path.Combine(root,"fixture.zip");
  using(var z=ZipFile.Open(zip,ZipArchiveMode.Create)){
   z.CreateEntryFromFile(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"release/vodka-continued-launcher.exe");
   z.CreateEntry("release/data/saves/test");z.CreateEntry("release/mods/file.asi");z.CreateEntry("release/options.ini");
  }
  var stage=Path.Combine(root,"stage");
  var files=StageBuild(zip,stage,source);
  check(files.Count==2&&files.ContainsKey("options.ini"),"nested Windows launcher ZIP excludes saves and mods");
  var install=Directory.CreateDirectory(Path.Combine(root,"install")).FullName;
  File.WriteAllText(Path.Combine(install,"options.ini"),"keep");
  var exe=Path.Combine(install,"vodka-continued-launcher.exe");
  File.WriteAllText(exe,"previous");
  var changes=Changes(install,files,null);
  check(changes.Count==1,"preserve existing launcher settings");
  try{CommitBuild(install,changes,Path.Combine(root,"backup"),()=>throw new IOException("simulated"));}catch(IOException){}
  check(File.ReadAllText(exe)=="previous","launcher update rolls back on persistence failure");
  CommitBuild(install,changes,Path.Combine(root,"backup2"),()=>{});
  check(Digest(exe)==Digest(files[Path.GetFileName(exe)]),"verified update replaces launcher");
  foreach(var f in Directory.EnumerateFiles(root,"*.exe",SearchOption.AllDirectories))File.Delete(f);
  string Make(string key)=>Directory.CreateDirectory(Path.Combine(root,key,"7952987A","saves")).FullName;
  var src=Make("original");
  check(SaveTarget("\""+Path.Combine(root,"original")+"\"")==src&&SaveTarget(src+"\\")==src,"pasted data path and direct saves path");
  bool rejected=false;try{FolderPath("relative");}catch(IOException){rejected=true;}
  check(rejected,"reject relative folder input");
  var key=@"0009000000000001\00000000-0000-0000-0000-00007952987a\SARC0000~1234\v23";
  var slot=Directory.CreateDirectory(Path.Combine(src,key)).FullName;
  var save=Path.Combine(slot,"manifest");File.WriteAllText(save,"old");
  check(SourceRoot(Path.Combine(root,"original"))==src&&SlotCount(Snapshot(src))==1,"detect backup and title save layout");
  File.WriteAllText(save,"new");
  var dest=SaveDestination(profile,"larpcity/larp",root,root);
  check(!Directory.Exists(dest)&&Seed(src,dest).StartsWith("Copied")&&File.ReadAllText(Path.Combine(dest,key,"manifest"))=="new","create first-run data tree and copy latest saves");
  File.WriteAllText(save,"changed");
  check(Seed(src,dest).StartsWith("Existing")&&File.ReadAllText(Path.Combine(dest,key,"manifest"))=="new","independent copies preserve progress");
  check(Seed(src,src).StartsWith("Already"),"same saves path no-op");
  check(SaveDestination(profile,Sources[2].Repo,root,root)==SaveRoot(Path.Combine(root,"larp","data")),"LMB uses local data");
  var conf=Directory.CreateDirectory(Path.Combine(root,"app.skuza.vodka")).FullName;
  var config=Path.Combine(conf,"launcher-config.json");
  var original=JsonSerializer.Serialize(new{paths=new{dataDir=Path.Combine(root,"custom")}});
  File.WriteAllText(config,original);
  check(SaveDestination(profile with{Family="Vodka Continued"},"",root,root)==SaveRoot(Path.Combine(root,"custom"))&&File.ReadAllText(config)==original,"read Vodka data override without edits");
  File.WriteAllText(Path.Combine(slot,"unexpected.exe"),"fixture");
  try{Snapshot(src);throw new Exception("unsafe data accepted");}catch(IOException){check(true,"reject executable in save folder");}
  File.Delete(Path.Combine(slot,"unexpected.exe"));
 }

 const string HubFixture="https://git.gtahub.st/ClemEsBot1/vodka-continued/releases/download/vodka-continued-1.1.4/";
 const string MirrorFixture="https://lucia.st/git/ClemEsBot1/vodka-continued/vodka-continued-1.1.4/";
 const string WinZip="vodka-continued-win64.zip";
 static void TestMirrors(Manager manager,string folder,byte[] zip,Action<bool,string> check){
  var metadata=new{tag_name="vodka-continued-1.1.4",author=new{avatar_url="https://git.gtahub.st/avatars/"+new string('a',32)},assets=new[]{
   new{id=26749,name="SHA256SUMS.txt",size=TestServer.Sums(zip).Length,browser_download_url=HubFixture+"SHA256SUMS.txt"},
   new{id=26753,name=WinZip,size=zip.Length,browser_download_url=HubFixture+WinZip}}};
  var rel=BuildRelease(Sources[0],JsonSerializer.Serialize(metadata));
  var fetch=ResolveChecksum(rel.assets.Single(),folder);Pump(fetch);
  var download=fetch.Result;
  check(download.digest=="sha256:"+Convert.ToHexString(SHA256.HashData(zip)),"Vodka Continued checksum from mirrored list");
  var path=Path.Combine(folder,"hub-test.zip");
  Pump(Download(download,path));
  check(File.ReadAllBytes(path).SequenceEqual(zip),"Vodka Continued mirrored ZIP and integrity check");
  var target=MirrorFixture+"26753/"+WinZip;
  foreach(var bad in new[]{target.Replace("https:","http:"),target.Replace("lucia.st","lucia.st.example"),target.Replace("lucia.st","bad@lucia.st"),target.Replace("lucia.st","lucia.st:99"),target.Replace("26753","26749"),target.Replace("1.1.4","1.1.3"),target.Replace("ClemEsBot1","other"),target+"x"})
   check(!TrustedRedirect(download,new Uri(bad)),"reject changed mirror host or asset "+bad);
  var darner=BuildRelease(Sources[5],JsonSerializer.Serialize(new{tag_name="v2026.12.28.01",body="SHA256 of darner.exe: "+new string('a',64),assets=new[]{new{id=25643,name="darner.exe",size=100,browser_download_url=Sources[5].Site+"/releases/download/v2026.12.28.01/darner.exe"}}})).assets.Single();
  check(darner.digest=="sha256:"+new string('a',64)&&TrustedRedirect(darner,new Uri("https://lucia.st/git/TrustNo1/Darner/v2026.12.28.01/25643/darner.exe")),"Darner notes checksum and matching mirror");
  foreach(var source in Builtins.Where(x=>!x.Hub)){
   var file=new Asset("test.zip",source.Site+"/releases/download/v1/test.zip",1,null);
   check(TrustedRedirect(file,new Uri("https://release-assets.githubusercontent.com/asset?signature=abc"))&&!TrustedRedirect(file,new Uri(target)),source.Name+" GitHub CDN only");
  }
  check(rel.PublisherImage!=null&&BuildRelease(Sources[0],JsonSerializer.Serialize(metadata).Replace("/avatars/","/untrusted/")).PublisherImage==null,"publisher image restricted to avatar paths");
  check(manager.BuildIcon(null,"Darner",null).Child is TextBlock{Text:"D"},"missing artwork fallback");
  check(manager.BuildIcon(CustomProfile(Path.Combine(Environment.SystemDirectory,"notepad.exe")),"Example",null).Child is Image,"installed executable artwork");
 }
 sealed class TestServer:HttpMessageHandler{
  public static string Sums(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes))+"  "+WinZip+"\n"+new string('a',64)+"  linux.zip\n";
  public bool offline;
  public Func<string,HttpResponseMessage>? simulate;
  public byte[] bundle=[];
  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
   var url=request.RequestUri!.AbsoluteUri;
   if(simulate!=null)return Task.FromResult(simulate(url));
   if(url.StartsWith(HubFixture))return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Found){Headers={Location=new Uri(MirrorFixture+(url.EndsWith(".txt")?"26749/SHA256SUMS.txt":"26753/"+WinZip))}});
   if(url==MirrorFixture+"26749/SHA256SUMS.txt")return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(Sums(bundle))});
   if(url==MirrorFixture+"26753/"+WinZip)return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(bundle)});
   if(url=="https://github.com/demo/racer/releases/download/v1/multi.zip")return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Found){Headers={Location=new Uri("https://release-assets.githubusercontent.com/test")}}); 
   if(url=="https://release-assets.githubusercontent.com/test")return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(bundle)});
   const string registry="https://gitlab.com/api/v4/projects/42/packages/generic/demo/1/multi.zip";
   if(url==registry+".bad")return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(new string('0',64))});
   if(url==registry)return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(bundle)});
   if(url==registry+".sha256")return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(Convert.ToHexString(SHA256.HashData(bundle))+"  multi.zip")});
   if(url==Feed&&offline)throw new HttpRequestException("Simulated Portwatch outage");
   if(url=="https://api.github.com/repos/demo/racer/releases?per_page=100"){
    var releases=new[]{new ReleaseData("v2",null,[]),new ReleaseData("v1",null,[new Asset("multi.zip","https://github.com/demo/racer/releases/download/v1/multi.zip",bundle.Length,"sha256:"+Convert.ToHexString(SHA256.HashData(bundle)))])};
    return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(releases))});
   }
   var data=url switch{
    "https://gitlab.com/api/v4/projects/team%2Fdemo"=>"""{"id":42,"path_with_namespace":"team/demo"}""",
    "https://gitlab.com/api/v4/projects/42/releases?per_page=1"=>"""[{"tag_name":"v1","assets":{"links":[{"url":"https://gitlab.com/api/v4/projects/42/packages/generic/demo/1/multi.zip"},{"url":"https://gitlab.com/api/v4/projects/42/packages/generic/demo/1/multi.zip.sha256"},{"url":"https://gitlab.com/api/v4/projects/43/packages/generic/demo/1/wrong.zip"},{"url":"https://gitlab.com/-/project/42/uploads/key/setup.exe"},{"url":"https://gitlab.com.evil/-/project/42/uploads/key/bad.dll"},{"url":"https://gitlab.com/team/demo/-/archive/v1/demo.zip"}]}}]""",
    "https://api.github.com/repos/dev/sample/releases?per_page=100"=>"""[{"tag_name":"draft","draft":true,"prerelease":true,"assets":[{"name":"a.zip","size":1,"browser_download_url":"https://github.com/dev/sample/releases/download/draft/a.zip"}]},{"tag_name":"v3-beta","prerelease":true,"assets":[{"name":"a.zip","size":1,"browser_download_url":"https://github.com/dev/sample/releases/download/v3-beta/a.zip"}]}]""",
    Feed=>"""{"mods":[{"repo":"dev/sample","name":"Sample"}]}""",
    "https://api.github.com/repos/dev/sample/releases/latest"=>"""{"tag_name":"v2.0","assets":[]}""",
    _=>throw new Exception("Unexpected URL "+url)
   };
   return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(data)});
  }
 }
 static void Pump(Task t){
  while(!t.IsCompleted){System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.Background);Thread.Sleep(5);}
  t.GetAwaiter().GetResult();
 }
 static int Test(){
  var dir=Directory.CreateDirectory(Path.GetFullPath("G6Tests-"+Guid.NewGuid()));
  try{
   void Assert(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
   TestLauncherUpdates(dir.FullName,Assert);
   new Application(); SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
   var window=new Manager{promptVT=false};
   new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
   window.TestRunnerTools(dir.FullName,Assert);
   if(Environment.GetEnvironmentVariable("VF_SWEEP_FIXTURES") is string fixtures){
    var sampleIni=Path.Combine(dir.FullName,"bindings.ini");
    File.Copy(Path.Combine(fixtures,"bindings.ini"),sampleIni);
    var contents=BindText(sampleIni);
    var fields=BindLine.Matches(contents.TrimStart('\uFEFF')).Where(m=>CanBind(m.Groups["key"].Value)).ToDictionary(m=>m.Groups["key"].Value,m=>m.Groups["value"].Value,Paths);
    Assert(PadLayout.All(p=>fields.ContainsKey(p.Key))&&RewriteKeys(contents,fields)==contents,"runner bindings cover gamepad and round-trip unchanged");
    foreach(var key in fields.Keys.ToArray()){
     var next=RewriteKeys(contents,new(Paths){{key,fields[key]=="F2"?"F3":"F2"}});
     Assert(next!=contents&&RewriteKeys(next,fields)==contents,"isolated binding round-trip / "+key);
    }
    var sweepFeed=Path.Combine(fixtures,"portwatch.json");
    var listings=ParseFeed(File.ReadAllText(sweepFeed));
    var registry=VerifyIndex(File.ReadAllBytes(sweepFeed+".aviary"),File.ReadAllText(sweepFeed+".aviary.sig"));
    using var raw=JsonDocument.Parse(File.ReadAllText(sweepFeed));
    var allIds=raw.RootElement.GetProperty("mods").EnumerateArray().Select(x=>x.GetProperty("id").ToString()).ToHashSet();
    foreach(var item in listings)item.Live=true;
    foreach(var entry in registry)entry.Row.Live=true;
    var combined=Merge(listings,registry);
    var raceWindow=new Manager{promptVT=false};
    raceWindow.race=ReadRace(File.ReadAllText(Path.Combine(fixtures,"community.json")),File.ReadAllText(Path.Combine(fixtures,"tracker.json")));
    var leaders=raceWindow.TopRunners();
    Assert(leaders.Length==10&&leaders.Select(x=>x.Value.Score).SequenceEqual(leaders.Select(x=>x.Value.Score).OrderDescending()),"rank ten active publishers by score");
    foreach(var runner in raceWindow.RunnerSources){
     string snapshot=Path.Combine(fixtures,runner.Name+".json");
     if(!File.Exists(snapshot))continue;
     var payload109=File.ReadAllText(snapshot);
     var found=RunnerRelease(runner,payload109);
     if(runner.Repo=="AlphaJack/vodka_backup"&&found.assets.Length==0){
      using var mirror=JsonDocument.Parse(payload109);
      Assert(mirror.RootElement[0].GetProperty("assets").EnumerateArray().Any(a=>FieldOf(a,"name")=="vodka-win64.zip"&&FieldOf(a,"size")=="0"),"reject zero-length archive listing");
      continue;
     }
     Assert(found.assets.Length>0&&found.assets.All(a=>a.browser_download_url.StartsWith(runner.Site+"/releases/download/",StringComparison.Ordinal)),"publisher history / "+runner.Name+" / "+found.tag_name);
     raceWindow.releasesByBuild[runner]=found;
    }
    raceWindow.BuildMode(true);
    int beforeFilter=raceWindow.BuildCards.Children.OfType<Border>().Count();
    raceWindow.FeaturedOnly.IsChecked=true;raceWindow.RenderBuilds();
    int featured=raceWindow.BuildCards.Children.OfType<Border>().Count();
    Assert(featured>0&&featured<beforeFilter,"top runners filter narrows the catalog");
    raceWindow.race.Clear();raceWindow.RenderBuilds();
    Assert(raceWindow.BuildCards.Children.OfType<Border>().Count()==beforeFilter,"offline ranking fallback restores all runner cards");
    Assert(allIds.SetEquals(combined.Select(i=>i.ListingId).Where(id=>id!=""))&&combined.Count(i=>i.AvId!="")==registry.Count,$"catalog sweep / {allIds.Count} Portwatch / {registry.Count} aVIary / {combined.Count} merged");
    foreach(var sort in new[]{"Popular","Newest","Recently updated","Most downloaded"})
     Assert(Ranked(combined,sort,"All sites","All categories").Count()==combined.Count(Discoverable),"catalog sort retains discoverable entries / "+sort);
   }
   Assert(window.VersionLabel.Text=="v"+AppVersion && (AppVersion!="1.0"||window.VersionLabel.Text=="v1.0"),"header shows running version");
   {
    Assert(window.Title=="Vice Forge Launcher"&&window.LogGrip.ResizeDirection==GridResizeDirection.Rows,"launcher title and resizable log");
    Assert(!window.LogoTap(100)&&!window.LogoTap(800)&&!window.LogoTap(900)&&window.LogoTap(1000)&&!window.LogoTap(1100),"triple click timer and reset");
    Assert(Round.Score([0,13,8])==21&&Round.Score([0,13,9])==12,"flexible ace totals");
    var natural=new Round([0,2,9,5]);natural.Hit();Assert(natural.Done&&natural.Player.Count==2,"natural ends play");
    var bust=new Round([9,4,6,3,8]);bust.Hit();Assert(bust.Result.Contains("bust"),"player bust");
    var draw=new Round([9,10,6,19]);draw.Stand();Assert(draw.Result.StartsWith("Push"),"dealer stands on 17");
    new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();var table=window.BlackjackWindow();table.Measure(new Size(800,510));table.Arrange(new Rect(0,0,800,510));
    var scene=(Grid)table.Content;
    scene.Measure(new Size(786,470));scene.Arrange(new Rect(0,0,786,470));scene.UpdateLayout();
    var dealer=(Image)((Grid)scene.Children[1]).Children[0];
    Assert(dealer.Source.Width>0&&dealer.ActualWidth>=290,"embedded dealer portrait loads");
    Assert(scene.Children[0].DesiredSize.Height<=470&&scene.Children[0].DesiredSize.Width<=480,"blackjack fits with caption");
    var preview=new RenderTargetBitmap((int)scene.ActualWidth,(int)scene.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
    preview.Render(scene);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(preview));
    using(var imageFile=File.Create("obj/blackjack120.png"))encoder.Save(imageFile);
    table.Close();
    foreach(var choice in new[]{"Use folder","Cancel","Close"}){
     bool styled=false;
     window.Dispatcher.InvokeAsync(()=>{
      var dialog=window.OwnedWindows.Cast<Window>().First(w=>w.IsVisible);
      var layout=(DockPanel)dialog.Content;
      var caption=(StackPanel)((DockPanel)layout.Children[0]).Children[0];
      styled=caption.Children.OfType<Button>().Select(b=>b.Tag as string).SequenceEqual(new[]{"Minimize","Maximize","Close"});
      var browser=(StackPanel)((ScrollViewer)layout.Children[1]).Content;
      ((TextBox)browser.Children[1]).Text=dir.FullName;
      if(choice=="Close"){dialog.Close();return;}
      var action=((WrapPanel)browser.Children[5]).Children.OfType<Button>().Single(b=>Equals(b.Content,choice));
      action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
     var result=window.PickFolder(window,"Test folder",dir.FullName);
     Assert(styled&&result==(choice=="Use folder"?dir.FullName:null),"folder browser with shared controls / "+choice);
    }
    var managerRoot=Directory.CreateDirectory(Path.Combine(dir.FullName,"Americas Launcher")).FullName;
    var managerFile=Path.Combine(managerRoot,"AmericasLauncher.exe");
    File.WriteAllText(managerFile,"fixture");
    Assert(!Profile.Find(managerRoot).Any()&&!Markers.Contains("AmericasLauncher.exe",Paths)&&Profile.IsAmericasManager(managerFile)&&Profile.IsAmericasManager("Americas Launcher.exe"),"exclude Americas manager from profile and drive discovery");
    var nestedRoot=Directory.CreateDirectory(Path.Combine(managerRoot,@"sources\vodka\target\release")).FullName;
    File.WriteAllText(Path.Combine(nestedRoot,"vodka.exe"),"fixture");
    var nestedFront=Path.Combine(nestedRoot,"vodka-launcher.exe");
    File.WriteAllText(nestedFront,"fixture");
    Assert(LaunchTarget(Profile.Find(managerRoot).Single())==nestedFront&&!Profile.IsAmericasManager(nestedFront),"keep nested Americas game runner and frontend");
    var saved=window.cfg;
    window.cfg=new Config{Root=managerRoot,CustomExecutables=[managerFile]};
    window.Reload();
    Assert(window.detectedProfiles.Count==1&&window.detectedProfiles[0].Family=="Vodka"&&File.ReadAllText(managerFile)=="fixture","ignore saved Americas manager shortcut without touching files");
    Assert(SearchDrives([managerRoot],default,new Progress<string>()).Single()==nestedRoot,"drive scan returns only the nested game runner");
    File.Delete(nestedFront);File.Delete(Path.Combine(nestedRoot,"vodka.exe"));File.Delete(managerFile);
    window.cfg=saved;window.Reload();
    var mock=Directory.CreateDirectory(Path.Combine(dir.FullName,"launch-test"));
    File.WriteAllText(Path.Combine(mock.FullName,"vodka-continued.exe"),"fixture");
    var selectedProfile=Profile.At(mock.FullName).Single();
    Assert(LaunchInfo(selectedProfile).FileName.EndsWith("vodka-continued.exe"),"runner only fallback");
    var frontend=Path.Combine(mock.FullName,"vodka-continued-launcher.exe");
    File.WriteAllText(frontend,"fixture");
    var start=LaunchInfo(selectedProfile);
    Assert(start.WorkingDirectory==mock.FullName&&start.FileName==frontend&&!start.UseShellExecute,"Vodka Continued opens the launcher UI");
    Assert(Profile.At(mock.FullName).Single()==selectedProfile,"frontend preserves runner profile identity");
    File.Delete(Path.Combine(mock.FullName,"vodka-continued.exe"));
    try{LaunchInfo(selectedProfile);throw new Exception("stale profile accepted");}catch(IOException){Assert(true,"missing runner rejected");}
    Assert(LaunchInfo(Profile.FrontOnly(mock.FullName).Single()).FileName==frontend,"standalone launcher");
    File.Delete(frontend);
    foreach(var name in new[]{"vodka.exe","ScarlettLauncher.exe"}){
     File.WriteAllText(Path.Combine(mock.FullName,name),"fixture");
     var expected=Path.Combine(mock.FullName,name=="vodka.exe"?"vodka-launcher.exe":name);
     File.WriteAllText(expected,"fixture");
     Assert(LaunchInfo(Profile.At(mock.FullName).Single(p=>p.Exe==name)).FileName==expected,"launch target for "+name);
     File.Delete(Path.Combine(mock.FullName,name));
     if(name=="vodka.exe")File.Delete(expected);
    }
    TestBuilds(mock.FullName,Assert);
    var testProfile=new Profile("Mock",mock.FullName,"Vodka Continued","vodka-continued.exe");
    var beforeCfg=window.cfg;var beforeProfiles=window.detectedProfiles;
    window.cfg=new Config{Builds=[new(Sources[0].Repo,mock.FullName,"vodka-continued-1.1.3","fixture.zip","",new())]};
    window.detectedProfiles=[testProfile];
    window.releasesByBuild[Sources[0]]=new ReleaseData("v1.1.4","",[new Asset("fixture.zip","",1,null)]);
    window.BuildMode(true);
    Assert(window.BuildTab.Content.ToString()=="Runners (1)"&&window.BuildCards.Children.Count==Builtins.Length&&window.ModPage.Visibility==Visibility.Collapsed,"startup update badge and launcher cards");
    Assert(UploadSizeProblem(650_000_000)==null&&UploadSizeProblem(650_000_001)!=null,"VirusTotal submission size boundary");
    Assert(UploadSizeProblem(0)!=null&&UploadProblem(null)!=null,"empty or unavailable files cannot be submitted");
    Assert(Sources[4].Api=="https://git.gtahub.st/api/v1/repos/iceboerg00/larp-amd/releases/latest"&&Sources[4].Site=="https://git.gtahub.st/iceboerg00/larp-amd","Larp AMD uses canonical GTAHub endpoint");
    foreach(var extra in OptionalRunners){
     var filename=extra.Name switch{"Vodka (archive)"=>"vodka-win64.zip","Suspect Classic"=>"Suspect-Classic-3.2.1.zip","Suspect Native"=>"Suspect-Native-3.2.2.exe","Coroq"=>"Coroq-windows-x64.zip","LarpCity"=>"nvidia-FULL.zip","Gimzzy" or "Larp AMD"=>"larp.zip","Vodka RDNA"=>"vodka-rdna-win64.zip","VIctory Bogdy"=>"Bogdy.zip","Tequila"=>"tequila-win64.zip","Original CNF"=>"larp.zip","WingVIn"=>"WingVIn-windows-x64.zip",_=>"foxhound-windows-x64.zip"};
     var link=extra.Site+"/releases/download/v1.0/"+filename;
     var data=JsonSerializer.Serialize(new{tag_name="v1.0",assets=new[]{new{id=123,name=filename,size=120,browser_download_url=link}}});
     var candidate=BuildRelease(extra,data);
     Assert(candidate.assets.Length==1&&BuildRelease(extra,data.Replace(extra.Site,"https://example.com")).assets.Length==0&&window.CanFetch(extra)&&!window.CanFetch(extra with{Repo="fake/repo"}),"unreviewed package restricted to known publisher / "+extra.Name);
     window.releasesByBuild[extra]=candidate;window.RenderBuilds();
     Assert(window.BuildCards.Children.OfType<Border>().Select(b=>b.Child).OfType<StackPanel>().SelectMany(b=>b.Children.OfType<TextBlock>()).Any(t=>t.Text.Contains(RunnerWarning)&&t.Text.Contains(extra.Site)),"runner warning / "+extra.Name);
     window.blockedSources.Add(extra);window.RenderBuilds();
     Assert(!window.CanFetch(extra)&&window.BuildCards.Children.Count==Builtins.Length,"blocked unreviewed runner hidden / "+extra.Name);
     window.releasesByBuild.Remove(extra);window.blockedSources.Remove(extra);
    }
    var engines=window.RunnerSources.Where(x=>x.Repo=="DKSus17/Suspect").ToArray();
    Assert(RunnerFeed(engines[0])=="https://api.github.com/repos/DKSus17/Suspect/releases?per_page=40"&&RunnerFeed(Sources[0]).EndsWith("/releases?limit=50"),"release history endpoints");
    Assert(engines.Length==2&&engines.All(x=>x.Unreviewed)&&engines.Select(x=>x.Api).Distinct().Count()==1,"two Suspect engines share one API lookup");
    var engineJson=JsonSerializer.Serialize(new{tag_name="v3.2.2",assets=new[]{"Suspect-Classic-3.2.1.zip","Suspect-Native-3.2.2.exe","Suspect-Launcher.exe","Suspect-Native-3.2.2-source.zip","Suspect-Classic-3.2.1-licenses.zip"}.Select(name=>new{name,size=120,browser_download_url=engines[0].Site+"/releases/download/v3.2.2/"+name})});
    Assert(engines.All(e=>BuildRelease(e,engineJson).assets.Length==1&&BuildRelease(e,engineJson).tag_name==(e.Family=="Suspect Native"?"v3.2.2":"v3.2.1")),"independent engine versions exclude launcher, source and licenses");
    var history109="""[{"tag_name":"v4.0","draft":true,"assets":[]},{"tag_name":"v3.9","prerelease":true,"assets":[]},{"tag_name":"v3.8-beta.1","assets":[]},{"tag_name":"v3.7","assets":[]},"""+engineJson+"]";
    Assert(engines.All(e=>RunnerRelease(e,history109).assets.Length==1),"skip draft, prerelease and launcher-only releases independently");
    var engineTest=Directory.CreateTempSubdirectory("RunnerFixture");
    try{
     var testDir=engineTest.FullName;
     var native=Path.Combine(testDir,"Suspect-Native-3.2.2.exe");
     File.WriteAllText(native,"fixture");
     Assert(Profile.Find(testDir).Single().Family=="Suspect Native"&&UploadProblem(native)==null,"versioned Suspect detection and available submission");
     File.WriteAllText(Path.Combine(testDir,"suspect-native.exe"),"fixture");
     Assert(Profile.Find(testDir).Single().Exe=="suspect-native.exe","canonical Suspect profile avoids duplicate version entries");
     var nestedEngine=Directory.CreateDirectory(Path.Combine(testDir,"coroq","native"));
     File.WriteAllText(Path.Combine(nestedEngine.FullName,"coroq-engine.exe"),"fixture");
     Assert(Profile.Find(testDir).Single(p=>p.Family=="Coroq").Dir==nestedEngine.Parent!.FullName,"Coroq native subfolder preserves package root");
     Assert(UploadProblem(null)!=null&&UploadProblem(Path.Combine(testDir,"gone.zip"))!=null,"missing staging files cannot be submitted");
    }finally{engineTest.Delete(true);}
    window.cfg.Builds[0]=window.cfg.Builds[0] with{Version="v1.1.4"};window.RenderBuilds();
    Assert(window.BuildTab.Content.ToString()=="Runners","updated launcher clears badge");
    Assert(VerifyList("""{"payload":{"Revision":1,"Enabled":["ClemEsBot1/vodka-continued","larp-more-better/larp-more-better","TrustNo1/Darner","SandBar-developer/VIctory-SandBar"],"Forks":[]},"signature":"6xY+rlnkI8dJvIbTJPtF3WKeKIJquEdprryb9Y/sifyJFHgZxCzKCS8Ppkm50T9FkvecWa0n3z8j4VGI4raB9w=="}""",1,out var rev).Length==4&&rev==1,"public catalog signature and active sources");
    using(var signer=ECDsa.Create()){
     signer.KeySize=256;
     var key=Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo());
     var hash=new string('a',64);
     var fork=new ForkReview("Example Fork","example/reviewed","Larp","v1.2.0","launcher.zip",hash,[hash],new DateOnly(2026,1,1),"Windows startup",true,true);
     string Signed(ForkReview review){
      var body=JsonSerializer.Serialize(new LauncherList(2,[],[review]));
      var signature=Convert.ToBase64String(signer.SignData(System.Text.Encoding.UTF8.GetBytes(body),HashAlgorithmName.SHA256));
      return "{\"payload\":"+body+",\"signature\":\""+signature+"\"}";
     }
     var signed=Signed(fork);
     var item=VerifyList(signed,1,out _,key).Single();
     Assert(item.Api.EndsWith("/tags/v1.2.0"),"approved fork uses reviewed version only");
     Assert(RunnerFeed(item)==item.Api,"pinned fork never switches to release history");
     bool Reject(string message,int minimum=1){try{VerifyList(message,minimum,out _,key);return false;}catch(IOException){return true;}}
     Assert(Reject(signed.Replace("Example Fork","Other"))&&Reject(signed,3)&&Reject(Signed(fork with{StartupPassed=false}))&&Reject(Signed(fork with{ReportsClear=false})),"reject tampering, rollback, untested and flagged forks");
     string RaceSample(string repo,string status="testing",int testers=5,bool playable=true)=>JsonSerializer.Serialize(new{builds=new{sample=new{repo,status,testers,lab=new{score=91.2,playable}}}});
     const string raceHistory="""{"nukedBuilds":[]}""";
     var reviewWindow=new Manager{activeSources=[item],catalogOnline=true,promptVT=false};
     bool Matched(string sample,string exclusions=raceHistory){
      reviewWindow.race=ReadRace(sample,exclusions);
      return reviewWindow.RaceFor(item)!=null;
     }
     Assert(Matched(RaceSample(fork.Repo))&&!Matched(RaceSample("other/reviewed"))&&!Matched(RaceSample("fake.com/"+fork.Repo)),"Portwatch requires an exact approved publisher and host");
     Assert(!Matched(RaceSample(fork.Repo,"retired"))&&reviewWindow.CanFetch(item),"Race retirement suppresses metadata without overriding the signed catalog");
     Assert(!Matched(RaceSample("other/project"))&&reviewWindow.CanFetch(item),"missing Race listing does not block a signed release");
     reviewWindow.race=ReadRace("""{"builds":{"a":{"status":"testing","repo":"git.gtahub.st/ClemEsBot1/vodka-continued","lab":{"score":83,"playable":true},"testers":4},"b":{"status":"testing","repo":"codefloe.com/ClemEsBot1/vodka-continued","lab":{"score":96.5,"playable":true},"testers":199}}}""",raceHistory);
     Assert(reviewWindow.race.Count==1&&reviewWindow.RaceFor(Sources[0])?.Testers==199,"merge matching GTAHub and Race listings without adding scores or users");
     var labData=ReadRace("""{"builds":{"a":{"repo":"example/reviewed","status":"testing","testers":8,"lab":{"score":95},"filters":{"AMD":{"lab":{"playable":true}},"AMD+Windows":{"lab":{"playable":true}},"Intel":{"lab":{"playable":false}},"Linux":{"lab":{"playable":true}}}}}}""",raceHistory)[fork.Repo];
     var dualGpu=new PcHardware(26100,true,true,32,[new("Intel","Integrated",0.25),new("AMD","Radeon",8)]);
     var amdRule=new HardwareRule("Windows",["AMD"],VideoGB:8);
     Assert(Assess(dualGpu,amdRule,null).Match&&Assess(dualGpu,amdRule with{VideoGB=12},null).Blocked,"match dedicated card on hybrid hardware and enforce VRAM");
     Assert(Assess(dualGpu,RuleFor(Sources[8]),null).Blocked&&Assess(dualGpu,RuleFor(item with{Name="PengVIn"}),null).Blocked,"block NVIDIA-only and Linux-only downloads on AMD Windows");
     Assert(!Assess(dualGpu with{Cards=[]},amdRule,null).Match&&!Assess(dualGpu with{Cards=[]},amdRule,null).Blocked,"missing GPUs remain unknown");
     Assert(Assess(dualGpu,amdRule with{RamGB=64},null).Blocked&&Assess(dualGpu with{Avx=false},amdRule with{NeedsAvx2=true},null).Blocked,"memory and CPU requirements");
     Assert(Assess(dualGpu,new(),labData,"win-amd64.zip").Match&&!Assess(dualGpu,new(),labData,"win-nvidia.zip").Match,"package labels distinguish architecture and GPU");
     Assert(ShowHardware(new(),labData,"AMD","Windows")&&!ShowHardware(new(),labData,"AMD","Linux")&&!ShowHardware(new(),labData,"Intel",""),"filter exact playable GPU and platform combinations");
     Assert(Reject(Signed(fork with{Requirements=new HardwareRule("unknown")})),"validate signed hardware requirements");
     Assert(Assess(dualGpu with{Cards=[new("NVIDIA","NVIDIA GeForce RTX 3080 Ti",11.8)]},RuleFor(Sources[8]),null).Match,"RTX passes basic SandBar checks with advanced features unverified");
     Assert(ThisPC.Value.Build>0&&ThisPC.Value.Summary.Length>0,"local Windows detection / "+ThisPC.Value.Summary);
     reviewWindow.race.Clear();
     Assert(reviewWindow.CanFetch(item)&&!reviewWindow.CanFetch(item with{Repo="unknown/repo"}),"Race outage preserves only signed download sources");
     Assert(!Matched(RaceSample(fork.Repo),"""{"nukedBuilds":[{"lab":"sample"}]}""")&&!Matched(RaceSample(fork.Repo),"""{"nukedBuilds":[{"repo":"example/reviewed"}]}"""),"exclude Portwatch takedowns by lab and repository");
     reviewWindow.catalogOnline=false;
     Assert(!reviewWindow.CanFetch(item)&&reviewWindow.Available(item),"pause fork downloads without retiring installed profiles on network failure");
     Assert(RacePublisher(Sources[0])=="codefloe.com/ClemEsBot1/vodka-continued"&&Sources[0].Api.StartsWith("https://git.gtahub.st/"),"Race scores never redirect the approved host");
     var candidate=JsonSerializer.Serialize(new{tag_name=fork.Tag,assets=new[]{new{name=fork.Package,size=100,browser_download_url=item.Site+"/releases/download/"+fork.Tag+"/"+fork.Package}}});
     Assert(BuildRelease(item,candidate).assets.Single().digest=="sha256:"+hash,"pin approved package hash");
     bool mismatch=false;try{CheckExecutables(item,[hash,hash]);}catch(IOException){mismatch=true;}
     Assert(mismatch,"block unreviewed bundled executable");
    }
    var retired=Directory.CreateDirectory(Path.Combine(mock.FullName,"retired")).FullName;
    var legacy=new Profile("Vodka",retired,"Vodka","vodka.exe");
    var runner=Path.Combine(retired,legacy.Exe);
    var front=Path.Combine(retired,"vodka-launcher.exe");
    var progress=Path.Combine(retired,"save.dat");
    foreach(var file in new[]{runner,front,progress})File.WriteAllText(file,"fixture");
    File.WriteAllText(Path.Combine(retired,".al-release.txt"),"url=https://victorybogdy.xyz/git/victory-bogdy/victory-bogdy");
    Assert(window.Identify(new Profile("Bogdy",retired,"VIctory","victory.exe")).source?.Repo=="ByBogdy/victory-bogdy","recognize Americas Bogdy metadata without matching SandBar");
    File.WriteAllText(Path.Combine(retired,".al-release.txt"),"url=https://git.gtahub.st/github/git.vodka.build--skuza--vodka");
    Assert(window.Identify(legacy).source==Sources[1]&&!window.Available(Sources[1])&&window.Available(Sources[0]),"retire original Vodka mirror independently of Continued");
    Assert(Blocked(new HttpRequestException("blocked",null,System.Net.HttpStatusCode.UnavailableForLegalReasons))&&!Blocked(new HttpRequestException("timeout")),"distinguish legal block from temporary failure");
    window.detectedProfiles=[testProfile,legacy];window.RenderBuilds();
    window.OsFilter.SelectedIndex=2;
    Assert(window.BuildCards.Children.OfType<Expander>().Count()==1&&!window.BuildCards.Children.OfType<Border>().Any(),"Linux filter retains retired list");
    window.OsFilter.SelectedIndex=0;
    window.GpuFilter.SelectedIndex=2;
    Assert(window.BuildCards.Children.OfType<Border>().Count()==1,"NVIDIA filter includes SandBar without Race");
    window.GpuFilter.SelectedIndex=0;
    var expander=window.BuildCards.Children.OfType<Expander>().Single();
    Assert(!expander.IsExpanded&&File.Exists(runner)&&File.Exists(front)&&window.BuildCards.Children.Count==Builtins.Length+1,"installed retired launcher remains intact in collapsed list");
    Assert(window.CleanupPlan(legacy).Entries.Length==4&&File.Exists(runner),"preview leaves files untouched");
    window.detectedProfiles.Add(CustomProfile(front));
    bool sharedBlocked=false;try{window.CleanupPlan(legacy);}catch(IOException){sharedBlocked=true;}
    Assert(sharedBlocked,"shared launcher executable protected");
    window.detectedProfiles.RemoveAt(2);
    var legacyPlan=window.CleanupPlan(legacy);
    var removedDir=Path.Combine(mock.FullName,"recycled-legacy");
    void RecycleMock(string folder)=>Directory.Move(folder,removedDir);
    try{window.RemoveFolder(legacy,legacyPlan,"",()=>throw new IOException("mock"),RecycleMock);}catch(IOException){}
    Assert(File.Exists(runner)&&File.Exists(front),"failed persistence leaves folder untouched");
    try{window.RemoveFolder(legacy,legacyPlan,"",()=>{},_=>throw new OperationCanceledException());}catch(OperationCanceledException){}
    Assert(File.Exists(runner)&&File.Exists(progress),"canceling recycle leaves retired build intact");
    window.RemoveFolder(legacy,legacyPlan,"",()=>{},RecycleMock);
    Assert(!Directory.Exists(retired)&&File.Exists(Path.Combine(removedDir,"vodka.exe"))&&File.Exists(Path.Combine(removedDir,"save.dat")),"retired build removes whole folder");
    var activeDir=Directory.CreateDirectory(Path.Combine(mock.FullName,"active-build")).FullName;
    var active=new Profile("Continued",activeDir,"Vodka Continued","vodka-continued.exe");
    window.detectedProfiles=[active];
    var owned=new Dictionary<string,string>(Paths);
    foreach(var k in new[]{active.Exe,"private.dll","changed.dll","options.ini",@"mods\extra.asi"}){
     var file=Path.Combine(activeDir,k);Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,"mock");owned.Add(k,Digest(file));
    }
    File.AppendAllText(Path.Combine(activeDir,"changed.dll"),"edit");
    window.cfg.Builds=[new("mock",activeDir,"v1","test.zip","",owned)];
    window.cfg.Preferred=Identity(active);
    var watched=Path.Combine(activeDir,"data",TitleId,"saves");
    var slotPath=@"0009000000000001\00000000-0000-0000-0000-00007952987a\SARC0000~1234\v23";
    Directory.CreateDirectory(Path.Combine(watched,slotPath));
    File.WriteAllText(Path.Combine(watched,slotPath,"manifest"),"progress");
    window.cfg.SaveSource=watched;
    var outside=Path.Combine(mock.FullName,"backup","saves");
    try{window.CleanupPlan(active,new CancellationToken(true));throw new Exception("scan cancel ignored");}catch(OperationCanceledException){Assert(true,"cancel removal enumeration");}
    var plan22=window.CleanupPlan(active);
    File.WriteAllText(Path.Combine(activeDir,"new.txt"),"new");
    try{window.RemoveFolder(active,plan22,outside,()=>{},RecycleMock);throw new Exception("changed folder allowed");}catch(IOException){}
    Assert(Directory.Exists(activeDir),"changed removal preview blocked");
    var sharedApp=Path.Combine(activeDir,"Vice Forge Launcher.exe");
    File.WriteAllText(sharedApp,"fixture");
    try{window.CleanupPlan(active);throw new Exception("shared folder allowed");}catch(IOException){}
    Assert(File.Exists(sharedApp),"shared application folder protected");
    File.Delete(sharedApp);
    var activeBin=Path.Combine(mock.FullName,"recycled-active");
    window.RemoveFolder(active,window.CleanupPlan(active),outside,()=>{},path=>Directory.Move(path,activeBin));
    Assert(window.cfg.Preferred==""&&window.cfg.Builds.Count==0&&!Directory.Exists(activeDir)&&owned.Keys.All(x=>File.Exists(Path.Combine(activeBin,x))),"active build removes entire folder including mods and settings");
    Assert(window.cfg.SaveSource==outside&&File.ReadAllText(Path.Combine(outside,slotPath,"manifest"))=="progress","watched progress moves to verified external backup");
    // Keep the mock Windows recycle bin out of the subsequent drive discovery test.
    foreach(var stagedExe in new[]{Path.Combine(removedDir,"vodka.exe"),Path.Combine(removedDir,"vodka-launcher.exe"),Path.Combine(activeBin,active.Exe)})
     File.Move(stagedExe,stagedExe+".fixture");
    window.cfg=beforeCfg;window.detectedProfiles=beforeProfiles;window.releasesByBuild.Clear();window.BuildMode(false);window.View(false);
   }
   {
    var prior=window.cfg;
    var priorDetected=window.detectedProfiles;
    var hiddenProfile=new Profile("Vodka Continued",dir.FullName,"Vodka Continued","vodka-continued.exe");
    var otherProfile=hiddenProfile with{Dir=dir.FullName+"-different"};
    window.cfg=new Config{Preferred=Identity(hiddenProfile)};
    window.detectedProfiles=[hiddenProfile,otherProfile];
    window.SetHidden(hiddenProfile,true,()=>{});
    window.cfg=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(window.cfg))!;
    window.ApplyProfileFilter(null,true);
    Assert(window.cfg.Preferred==""&&window.IsHidden(hiddenProfile)&&!window.IsHidden(otherProfile)&&window.Profiles.Items.Count==1&&window.profile==null,"hidden profiles persist without selecting the wrong launcher");
    window.SetHidden(otherProfile,true,()=>{});
    window.ApplyProfileFilter(null,true);
    Assert(window.Profiles.Items.Count==0&&window.HiddenButton.Visibility==Visibility.Visible,"all hidden profiles remain recoverable");
    window.SetHidden(hiddenProfile,false,()=>{});
    window.ApplyProfileFilter(null,true);
    Assert(window.Profiles.Items.Count==1&&window.Profiles.Items.Contains(hiddenProfile),"restore one launcher without unhiding others");
    try{window.SetHidden(hiddenProfile,true,()=>throw new IOException());}catch(IOException){}
    Assert(!window.IsHidden(hiddenProfile),"hide rolls back if preferences cannot be saved");
    window.cfg=prior;window.detectedProfiles=priorDetected;
   }
   var seen=Path.Combine(dir.FullName,"notes");
   int opens=0;
   Assert(!History().Contains("1.0")&&History().All(v=>NotesText(v).Length>0)&&NotesFolder.EndsWith(@"ReleaseNotes\Public"),"offline release history");
   {
    Assert(!Discoverable(new Item{Name="Americas Launcher"})&&!Discoverable(new Item{Repo="isaac-btw/AmericasLauncher"})&&Discoverable(new Item{Name="Americas Launcher Compatibility Patch"}),"Americas manager hidden without hiding related mods");
    Item[] candidates=[new(){Name="Palm",Repo="signup098ezxs/Palm"},new(){Name="Aviary Mod Manager",AvId="manager"},new(){Name="Mangrove",Description="A small mod manager for GTA VI"},new(){Name="VISE Mod Studio | Smart Mod Installer & Manager for VISE"},new(){Name="Vice Launcher",Description="Launcher and mod manager"},new(){Name="Outfit & Body Manager"},new(){Name="Mod Manager Compatibility Patch"},new(){Name="PhoneKit",Description="Install with a mod manager"}];
    var visible=Ranked(candidates,"Name A-Z","All sites","All categories").ToArray();
    Assert(visible.Length==4&&candidates.Skip(4).All(visible.Contains)&&candidates.Length==8,"Discover hides mod managers only and leaves launcher data intact");
   }
   if(File.Exists("obj/index.json")&&File.Exists("obj/portwatch-fixture.json")){
    var bytes=File.ReadAllBytes("obj/index.json");
    var signature=File.ReadAllText("obj/index.json.sig");
    var av=VerifyIndex(bytes,signature);
    {
     const string revision="0123456789abcdef0123456789abcdef01234567";
     var fresh=File.Exists("obj/av102index.json")?File.ReadAllBytes("obj/av102index.json"):bytes;
     var valid=File.Exists("obj/av102index.json")?File.ReadAllText("obj/av102index.json.sig"):signature;
     var stale=valid==signature?Convert.ToBase64String(new byte[64]):signature;
     var oldHttp=Http;var oldCache=window.Cache;
     window.Cache=Path.Combine(dir.FullName,"registry-test");
     try{
      foreach(var mode in new[]{"normal","mismatch","quota","tampered","bad-ref","offline"}){
       var calls=new List<string>();
       using var client=new HttpClient(new TestServer{simulate=url=>{
        calls.Add(url);
        if(mode=="offline")throw new HttpRequestException();
        if(url==RegistryRef){
         if(mode=="quota")return new(System.Net.HttpStatusCode.TooManyRequests);
         return new(){Content=new StringContent(JsonSerializer.Serialize(new{@object=new{sha=mode=="bad-ref"?"../evil":revision}}))};
        }
        var retry=url.Contains(revision)||url.Contains("?refresh=");
        return new(){Content=url.Contains(".sig")?new StringContent(mode=="normal"||retry&&mode!="tampered"?valid:stale):new ByteArrayContent(fresh)};
       }});
       Http=client;
       var task=window.ReadRegistry();Pump(task);
       bool live=mode is "normal" or "mismatch" or "quota";
       Assert(task.Result.Count>0&&task.Result.All(e=>e.Row.Live==live)&&calls.Count==(mode switch{"normal" or "offline"=>2,"bad-ref"=>3,_=>5}),"signed aVIary catalog / "+mode);
       if(mode=="mismatch")Assert(calls.Skip(3).SequenceEqual(new[]{RegistryRoot+revision+"/index.json",RegistryRoot+revision+"/index.json.sig"}),"both files pinned to one revision");
       if(mode=="quota")Assert(calls[3].Contains("?refresh=")&&calls[4]==calls[3].Replace(".json?",".json.sig?"),"shared refresh token after quota");
      }
     }finally{Http=oldHttp;window.Cache=oldCache;}
    }
    var pw=ParseFeed(File.ReadAllText("obj/portwatch-fixture.json"));
    foreach(var entry in av)entry.Row.Live=true;
    foreach(var entry in pw)entry.Live=true;
    var merged=Merge(pw,av);
    Assert(merged.Any(x=>x.Stats.Downloads>0)&&merged.Any(x=>x.Stats.Stars>0)&&merged.Any(x=>x.Stats.Added!=null),"catalog ranking data present");
    var byDownloads=Ranked(merged,"Most downloaded","All sites","All categories").ToList();
    Assert(byDownloads.First().Stats.Downloads==merged.Where(Discoverable).Max(x=>x.Stats.Downloads)&&byDownloads.Last().Stats.Downloads==null,"unknown download counts last");
    Assert(Ranked(merged,"Popular","All sites","All categories").First().Stats.Stars==merged.Where(Discoverable).Max(x=>x.Stats.Stars),"popular by repository stars");
    Assert(Ranked(merged,"Newest","All sites","All categories").First().Stats.Added==merged.Where(Discoverable).Max(x=>x.Stats.Added),"newest first");
    var categoryRows=Ranked(merged,"Recently updated","aVIary","vehicles").ToList();
    Assert(categoryRows.Count>0&&categoryRows.All(x=>x.AvId!=""&&x.Stats.Tags.Contains("vehicles"))&&categoryRows[0].Stats.Updated==categoryRows.Max(x=>x.Stats.Updated),"combined source and category filters");
    Console.WriteLine($"Descriptions {merged.Count(x=>x.Description!="")}/{merged.Count}");
    Assert(merged.Count(x=>x.AvId!="")==av.Count&&merged.Count(x=>x.ListingId!="")==pw.Count&&merged.Count<pw.Count+av.Count,"all catalog identities retained");
    Console.WriteLine($"PW {pw.Count}, AV {av.Count}, install candidates {av.Count(e=>e.Release.assets.Length>0)}, merged {merged.Count}");
    foreach(var group in merged.GroupBy(x=>SearchKey(x.Name)).Where(g=>g.Count()>1)) Console.WriteLine(string.Join(" vs ",group.Select(x=>x.Name+" "+x.Project)));
    bytes[0]^=1;
    try{VerifyIndex(bytes,signature);throw new Exception("accepted tampered registry");}catch(InvalidDataException){}
   }
   Assert(AppVersion=="1.0" ? !History().Any()&&!window.VersionButton.IsHitTestVisible&&!window.VersionButton.Focusable : History().First()==AppVersion&&NotesText().Length>0,"public baseline has no notes and subsequent versions require notes");
   Assert(ShowOnce(seen,AppVersion,()=>opens++)&&!ShowOnce(seen,AppVersion,()=>opens++)&&opens==1,"notes once per version");
   Assert(ShowOnce(seen,"2.3.4",()=>opens++)&&!ShowOnce(seen,AppVersion,()=>opens++)&&opens==2,"new build and rollback");
   Assert(ShowOnce(Path.Combine(seen,"other"),AppVersion,()=>opens++),"independent Windows profile");
   var feedFile=window.Cache;
   if(File.Exists(feedFile)){var rows=ParseFeed(File.ReadAllText(feedFile));using var rawFeed=JsonDocument.Parse(File.ReadAllText(feedFile));var ids=rawFeed.RootElement.GetProperty("mods").EnumerateArray().Select(m=>m.GetProperty("id").ToString()).ToHashSet();Assert(rows.Count==ids.Count&&ids.SetEquals(rows.Select(r=>r.ListingId)),"every live Portwatch ID present");var sprint=rows.Single(i=>i.Name=="Sprint Indoors & Hotel Fast Travel");Assert(GitLab(sprint.Repo)&&MatchMod(new Item{Name="SprintIndoorsHotelFastTravel.asi"},sprint)&&Matches(sprint,"https://portwatch-vi.xyz/mods/#sprint-indoors-hotel-fast-travel"),"Sprint GitLab identity, local match and URL filter");Console.WriteLine($"Actual feed {rows.Count} items, {rows.Count(i=>i.Art!="")} images, {rows.Count(i=>ArtUri(i.Art,i.Repo)!=null)} supported");}
   var testRoot=Environment.GetEnvironmentVariable("VICEFORGE_TEST_ROOT")??"";
   var profiles=Profile.Find(testRoot).ToArray();
   if(profiles.Length>0){
    window.cfg=new Config{Root=testRoot};window.Reload();
    foreach(var profile in profiles){
     window.Profiles.SelectedItem=profile;
     Console.WriteLine(profile.Label+" "+window.installed.Count);
    }
    window.Profiles.SelectedItem=profiles.FirstOrDefault(p=>p.Family=="Vodka")??profiles.First();
    Pump(window.GetArt(window.installed.First()));foreach(var i in window.installed.Where(i=>i.LocalArt!=""))Pump(window.GetArt(i));window.Hero(window.Rows.SelectedItem as Item);window.ShowActivated=false;window.ShowInTaskbar=false;window.Left=-5000;window.WindowStartupLocation=WindowStartupLocation.Manual;window.Show();window.Measure(new Size(1210,865));window.Arrange(new Rect(0,0,1210,865));window.UpdateLayout();

    window.Rows.ScrollIntoView(window.Rows.SelectedItem);window.UpdateLayout();System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);Assert(window.HeroImage.Source!=null&&((Item)window.Rows.SelectedItem).Picture!=null,"local cover and thumbnail");
    var bmp=new RenderTargetBitmap(1210,865,96,96,System.Windows.Media.PixelFormats.Pbgra32);
    bmp.Render(window);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var img=File.Create("preview.png");png.Save(img);
   }
   profiles=[new Profile("Vodka",dir.FullName,"Vodka","vodka.exe"),new Profile("Scarlett",dir.FullName,"Scarlett","scarlett.exe")];
   window.Profiles.ItemsSource=profiles;
   window.Profiles.SelectedItem=profiles[0];
   window.catalog=ParseFeed("""{"mods":[{"repo":"dev/mod-A","gh":{"description":"Drive","lead":"Drive a taxi."},"launchers":["Scarlett"],"cover":"/data/a.jpg"},{"repo":"dev/mod-B","launchers":["Vodka"]}]}""");
   window.View(true);
   Assert(window.DetailsPane.Visibility==Visibility.Visible&&window.DetailsText.Text=="Drive a taxi.","selected mod description");
   foreach(var size in new[]{new Size(930,450),new Size(1170,650)}){
    window.View(false);
    window.Body.Measure(size);window.Body.Arrange(new Rect(size));window.Body.UpdateLayout();
    Assert(window.AllUpdates.ActualWidth>0&&window.AllUpdates.TranslatePoint(new Point(window.AllUpdates.ActualWidth,0),window.Actions).X<=window.ToolsMenu.TranslatePoint(new Point(0,0),window.Actions).X+1,"installed actions fit at "+size);
    window.View(true);
    window.Body.Measure(size);
    window.Body.Arrange(new Rect(size));
    window.Body.UpdateLayout();
    Assert(window.ImportButton.TranslatePoint(new Point(window.ImportButton.ActualWidth,0),window.Body).X<=size.Width+1,"import visible at "+size);
    Assert(window.Rows.ActualWidth>=370&&window.DetailsPane.ActualWidth>=250&&window.Rows.ActualHeight>=120,"details layout at "+size);
   }
   window.Rows.SelectedIndex=1;
   Assert(window.DetailsText.Text.Contains("No description"),"selection clears previous text");
   window.ToggleDetails(window,new());Assert(window.DetailsPane.Visibility==Visibility.Collapsed,"hide details");
   window.ToggleDetails(window,new());
   window.Filter.Text="match-nothing";
   Assert(window.DetailsPane.Visibility==Visibility.Collapsed,"no results hide details");
   window.Filter.Clear();
   Assert(CatalogPage("https://aviary.at/mods/example/","aviary.at")&&CatalogPage("https://portwatch-vi.xyz/mods/#demo","portwatch-vi.xyz")&&!CatalogPage("https://aviary.at.example/mods/","aviary.at")&&!CatalogPage("https://aviary.at/settings","aviary.at")&&!CatalogPage("file:///mods/test","aviary.at"),"viewer restricted to catalog");
   Assert(window.Rows.Items.Count==2&&window.catalog[0].Warning.Contains("May not work on Vodka"),"other launcher visible with warning");
   var reviewRow=window.catalog[0];
   var priorLive=reviewRow.Live;
   reviewRow.Live=true;
   Assert(window.ReviewName(reviewRow.Repo,"download.zip",false)==reviewRow.Name,"review names the catalog mod");
   Assert(window.ReviewName(reviewRow.Repo,"custom.asi",true)=="custom.asi","local review names the selected file");
   reviewRow.Live=priorLive;
   Assert(ArtUri(window.catalog[0].Art,"dev/mod-A")?.Host=="portwatch-vi.xyz"&&ArtUri("https://example.com/test","dev/mod-A")==null,"cover origin restrictions");
   window.Profiles.SelectedItem=profiles.First(p=>p.Family=="Scarlett");
   Assert(window.online&&window.Rows.Items.Count==2&&window.catalog[1].Warning.Contains("May not work on Scarlett"),"switch profiles in catalog");
   window.View(false);
   Assert(window.DetailsPane.Visibility==Visibility.Collapsed,"installed hides details");
   var folder=Directory.CreateDirectory(Path.Combine(dir.FullName,"demo","mods")).FullName;
   File.WriteAllText(Path.Combine(dir.FullName,"demo","vodka.exe"),"fixture");
   var mod=Path.Combine(folder,"Sample.asi");File.WriteAllText(mod,"test plugin");
   Assert(SearchDrives([dir.FullName],default,new Progress<string>()).Count==1,"folder search");
   window.cfg=new Config{Root=dir.FullName};window.Reload();
   Assert(window.installed.Single().Enabled,"fixture detected");
   Console.WriteLine(window.installed.Single().PathName+" to "+window.installed.Single().Key);var b=new Button{DataContext=window.installed.Single()};
   window.Toggle(b,new());
   Console.WriteLine(window.Log.Text);Assert(File.Exists(mod+".disabled")&&!File.Exists(mod),"disable");
   b.DataContext=window.installed.Single();
   window.Toggle(b,new());
   while(window.busy){System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.Background);Thread.Sleep(10);}
   Console.WriteLine(window.Log.Text.Split('\n').LastOrDefault(x=>x!=""));
   Assert(window.Rows.SelectedItem==window.installed.Single(),"selection after toggle");
   Assert(File.Exists(mod)&&File.ReadAllText(mod)=="test plugin","integrity and enable");
   var future=ParseFeed("""{"mods":[{"id":"first","name":"Future","forge":"future","repo":"a/b","repoUrl":"https://future.example/a/b"},{"id":"second","name":"No URL"},{"id":"third","repo":"a/b"},{"id":"fourth","repo":"a/b"}]}""");
   Assert(future.Count==4&&future.Where(x=>x.ListingId=="first"||x.ListingId=="second").All(x=>!ValidRepo(x.Repo)),"new hosts, absent links and shared repos");
   var feed=ParseFeed("""{"mods":[{"name":"Plugin","repo":"author/test"},{"github_url":"https://github.com/author/test/releases"},{"repository":"https://github.com.evil/owner/repo"},{"repo":"https://codeberg.org/test/mod"},{"repo":"other/fork","host":"gitlab"},{"url":"https://github.com/new/mod.git"}],"pending":[{"repo":"bad/test"}]}""");
   Assert(feed.Count==3&&feed.Any(x=>x.Repo=="author/test")&&feed.Any(x=>x.Repo=="new/mod"),"feed URL validation and deduplication");
   Assert(ParseFeed("""[{"repo":"https://github.com/owner/test"}]""").Single().Repo=="owner/test","top-level array");
   Assert(ParseFeed("""{"mods":{"user/project":{"name":"Title"}}}""").Single().Repo=="user/project","repository map");
   try{ParseFeed("""{"mods":[]}""");throw new Exception("Empty feed accepted");}catch(InvalidDataException){}
   Assert(Compare("v1.0","1.2")=="Update 1.2","versions");
   var sha=new string('A',64);
   Assert(ReportSite(Report(sha)) && !ReportSite("https://www.virustotal.com.fake.test/gui/file/a") && !ReportSite("http://www.virustotal.com/gui/file/a") && !ReportSite("file:///gui/file/a"),"report navigation boundary");
   Assert(Report(sha).Contains(sha.ToLowerInvariant()),"manual VirusTotal hash URL");
   var clean="""{"data":{"id":"HASH","attributes":{"last_analysis_date":1700000000,"last_analysis_stats":{"malicious":0,"suspicious":0,"undetected":72,"harmless":0}}}}""".Replace("HASH",sha);
   {
    var compact="""{"data":{"id":"HASH","analysis_date":"2026-12-30T00:00:00Z","last_analysis_stats":{"malicious":2,"suspicious":1,"undetected":60,"harmless":0}}}""".Replace("HASH",sha);
    using var auth=FileReportRequest(sha,"vtai_fixture",true);
    using var classic=FileReportRequest(sha,"fixture",false);
    Assert(auth.RequestUri!.Host=="ai.virustotal.com"&&auth.Headers.Authorization?.Scheme=="Bearer"&&!auth.Headers.Contains("x-apikey")&&classic.RequestUri!.Host=="www.virustotal.com"&&classic.Headers.Authorization==null&&classic.Headers.Contains("x-apikey"),"separate keyless and classic credentials");
    Assert(UploadSite(UploadPage)&&UploadSite(Report(sha))&&!UploadSite("https://www.virustotal.com.fake/gui/home/upload")&&!ReportSite(UploadPage),"submission page isolated from read-only reports");
    var fake=new TestServer();
    using var client=new HttpClient(fake);
    var vt=new Manager{agentCredential="vtai_fixture",testVt=client};
    int requests=0;
    fake.simulate=url=>{requests++;return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(compact)};};
    var report=vt.Lookup(sha,false,true);Pump(report);
    Assert(report.Result.Review&&report.Result.Text.Contains("2026-12-30")&&vt.Lookup(sha.ToLowerInvariant()).Result.Text.StartsWith("Cached")&&requests==1,"keyless summary and case-insensitive report cache preserve review");
    Assert(vt.RecentReport(sha,DateTime.UtcNow.AddHours(2))==null,"old reports expire");
    vt.vtKey="fixture";
    fake.simulate=url=>new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
    var absent=vt.Lookup(sha,false,true,true);Pump(absent);
    Assert(absent.Result.Missing&&absent.Result.Flags==null&&vt.vtCache.Count==0,"404 offers submission without caching a verdict");
    requests=0;
    fake.simulate=url=>++requests==1?new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests){Headers={RetryAfter=new(TimeSpan.FromSeconds(1))}}:new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(clean)};
    var limited=vt.Lookup(sha,false,true);Pump(limited);
    Assert(limited.Result.Flags==0&&requests==2,"429 respects delay and retries hash without uploading");
    fake.simulate=url=>new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests){Headers={RetryAfter=new(TimeSpan.FromHours(1))}};
    var deferred=vt.Lookup(new string('C',64),false,true);
    try{deferred.GetAwaiter().GetResult();throw new Exception("Long quota returned a verdict");}
    catch(Exception e)when(e.Message.Contains("HTTP 429")){Assert(vt.vtResume>DateTime.UtcNow.AddMinutes(59),"long quota defers the batch without submission");}
    vt.ApplyKeys(new("","",""));
    Assert(vt.vtCache.Count==0,"changing API mode invalidates cached reports");
   }
   var sample=new RegistryEntry(new Item{Repo="aviary:sample"},new ReleaseData("1.0","",[])){Previous=[(sha,"1.0")]};
   Assert(ExactLinks([sample],sha).Single().Repo=="aviary:sample"&&ExactLinks([sample],sha+"1").Count==0&&ExactLinks([sample,sample with{Row=new Item{Repo="aviary:other"}}],sha).Count==2,"automatic links require unique binary matches");
   var verifiedAsset=new RegistryAsset("demo","Test.asi","https://git.gtahub.st/team/demo/releases/download/v1/Test.asi",12,sha);
   Assert(Allowed(verifiedAsset,"aviary:demo")&&!Allowed(verifiedAsset,"aviary:other")&&!Allowed(verifiedAsset with{browser_download_url="https://git.gtahub.st.example/team/demo/releases/download/v1/Test.asi"},"aviary:demo"),"registry origin and identity");
   using(var reportData=JsonDocument.Parse("""{"last_analysis_results":{"DemoAV":{"category":"malicious","result":"Generic"}}}"""))
    Assert(Evidence(reportData.RootElement,1,0,70).Contains("DemoAV  /  Generic"),"flagged engine evidence");
   Assert(Verdict(clean,sha).Text.Contains("0/72"),"VT engine summary");
   for(int flags=0;flags<=3;flags++){
    var vtSample=clean.Replace("malicious\":0","malicious\":"+flags/2).Replace("suspicious\":0","suspicious\":"+(flags-flags/2));
    Assert(Verdict(vtSample,sha).Review==(flags>2),"per-file review threshold "+flags);
   }
   foreach(var report in new[]{clean.Replace(sha,"different"),clean.Replace("72","0")}){
    try{Verdict(report,sha);throw new Exception("Invalid VT report accepted");}catch(InvalidDataException){}
   }
   Console.WriteLine("PASS flagged, mismatched and empty VT results blocked");
   var handler=new TestServer();Http=new HttpClient(handler);
   window.Cache=Path.Combine(dir.FullName,"cache.json");
   Pump(window.Load());
   var plugin=window.installed.Single();
   Assert(plugin.Update.Contains("Possible match")&&plugin.Repo=="","candidate shown without automatic trust");
   handler.offline=true;window.catalog.Clear();Pump(window.Load());
   Assert(window.cached&&window.catalog.Single().Repo=="dev/sample","cached catalog on outage");
   plugin.Repo="dev/sample";plugin.Version="1.0";window.catalog.Clear();
   var beta=window.Latest(plugin.Repo,true);Pump(beta);
   Assert(beta.Result.prerelease&&beta.Result.tag_name=="v3-beta","installable prerelease fallback excludes drafts");
   Pump(window.Check());Assert(plugin.Update=="Update 2.0","linked update metadata during Portwatch outage");
   var refreshed=new Item{PathName=plugin.PathName,Key=plugin.Key,Version="1.0",Repo=plugin.Repo};
   window.RestoreUpdate(refreshed);
   Assert(refreshed.Update=="Update 2.0","status retained across installed list refresh");
   refreshed.Version="2.0";refreshed.Update="";
   window.installed.Add(refreshed);window.ApplyReleaseVersions();window.installed.Remove(refreshed);
   Assert(refreshed.Update=="Current","updated version immediately replaces prior update prompt");
   try{Pump(window.Deploy(plugin.Repo,plugin));throw new Exception("Offline install allowed");}catch(Exception ex)when(ex.Message.Contains("Download blocked")){Console.WriteLine("PASS stale downloads blocked");}
   var zip=Path.Combine(dir.FullName,"test.zip");using(var z=ZipFile.Open(zip,ZipArchiveMode.Create))z.CreateEntry("../bad.dll");
   try{Unpack(zip,window.profile!,folder);throw new Exception("bad archive accepted");}catch(InvalidDataException){}
   Console.WriteLine("PASS traversal blocked");
   var fixture=window.profile!;var ini=Path.ChangeExtension(mod,"ini");File.WriteAllText(ini,"settings");
   {
    var qItems=window.installed;var qCfg=window.cfg;
    window.cfg=new();
    Item MakeUpdate(string key,string repo="dev/one")=>new(){Key=key,Name=key,Repo=repo,Version="1.0",Update="Update 2.0",Hash=key};
    var qa=MakeUpdate("a");var qb=MakeUpdate("b");var qc=MakeUpdate("c","dev/two");
    var qCore=MakeUpdate("protected");qCore.Core=true;
    var qCurrent=MakeUpdate("current");qCurrent.Update="Current";
    foreach(var q in new[]{qa,qb})window.cfg.Data[q.Key]=new(q.Repo,q.Version,q.Hash,false,"pair");
    window.installed=[qa,qb,qc,qCore,qCurrent];
    window.SetWorking(fixture,qa,true);
    window.cfg=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(window.cfg))!;
    qa.Version="1.1";
    Assert(window.ConfirmedReview(fixture,qa.Repo,qa,false,"")&&window.ConfirmedHere(fixture,qb),"remember confirmed group after restart and version change");
    Assert(!window.ConfirmedHere(fixture with{Exe="other.exe"},qa)&&!window.ConfirmedHere(fixture with{Dir="other"},qa),"local confirmation isolated by launcher and installation");
    Assert(!window.ConfirmedReview(fixture,qc.Repo,qc,false,"")&&!window.ConfirmedReview(fixture,qa.Repo,qa,true,""),"other mods and imports retain prompts");
    Assert(window.ConfirmedReview(fixture,qa.Repo,null,false,"")&&!window.ConfirmedReview(fixture,qa.Repo,null,false,"other"),"discover review checks selected destination");
    var pairParts=new List<Part>{new("a","a",true){Previous="old"},new("b","b",true){Previous="old"}};
    Assert(window.SameEntries(fixture,qa,pairParts)&&!window.BatchEligible(fixture,qc),"only confirmed batch groups qualify");
    Assert(!window.SameEntries(fixture,qa,[pairParts[0]])&&!window.SameEntries(fixture,qa,[..pairParts,new("c","c",true)]),"changed entry sets require review");
    Assert(!window.BatchEligible(fixture with{Exe="other.exe"},qa),"automatic updates isolated by profile");
    var stableAsset=new Asset("mod.zip","",1,null);
    Assert(SingleBuild(fixture,[stableAsset])&&!SingleBuild(fixture,[stableAsset,stableAsset])&&!SingleBuild(fixture,[stableAsset with{name="VISE-Runner-Bundle-1-windows-x64.zip"}]),"ambiguous builds and runner setup retain review");
    Assert(!SingleBuild(fixture with{Family="Vodka"},[stableAsset with{name="mod-scarlett.zip"}]),"other launcher build requires review");
    window.SetWorking(fixture,qb,false);
    Assert(!window.BatchEligible(fixture,qa),"revoking confirmation disables automatic updates");
    Assert(!window.ConfirmedHere(fixture,qa)&&!window.ConfirmedHere(fixture,qb),"remove confirmation for entire group");
    qa.Version="1.0";
    var qList=window.UpdateQueue();
    Assert(qList.SequenceEqual(new[]{qa,qc}),"queue groups components and excludes protected and current entries");
    int qCalls=0;
    Pump(window.ProcessQueue(fixture,qList,q=>{qCalls++;return Task.CompletedTask;},()=>false));
    Assert(qCalls==1,"stop queue after skipped review");
    var qNext=MakeUpdate("c","dev/two");
    Pump(window.ProcessQueue(fixture,qList,q=>{
     if(q==qa)window.installed=[qa,qb,qNext];
     q.Version="2.0";return Task.CompletedTask;
    },()=>false));
    Assert(qNext.Version=="2.0"&&qc.Version=="1.0","refresh queue targets after a successful update");
    Assert(window.LibraryMenu(true).Items.OfType<MenuItem>().Count()==5&&window.LibraryMenu(false).Items.OfType<MenuItem>().Count()==7,"mod and library actions available");
    Assert(LauncherArtwork.Read(Path.Combine(Environment.SystemDirectory,"notepad.exe"))!=null&&LauncherArtwork.Read(Path.Combine(folder,"missing.exe"))==null,"read embedded icon and handle missing launcher");
    var loader106=MakeUpdate(Path.Combine(fixture.Runner,"vise_core.dll"),"letilav0/VISE");
    loader106.Core=loader106.Enabled=true;
    var sample106=MakeUpdate("hello.asi",loader106.Repo);
    sample106.Enabled=false;
    var other106=MakeUpdate("other.asi","aviary:vise");other106.Enabled=true;
    var oldExpanded=window.expanded;window.expanded=false;
    window.installed=[sample106,other106,loader106,qCurrent];
    Assert(window.VisibleMods().SequenceEqual([loader106,qCurrent])&&window.UpdateQueue().SequenceEqual([loader106]),"VISE runner owns one listing and one update across component states");
    Assert(window.UpdateTarget(sample106)==loader106&&!sample106.Enabled&&window.Members(loader106).Count==1,"disabled VISE sample routes to protected loader without changing ownership");
    window.expanded=true;
    Assert(window.VisibleMods().Count()==4,"Show components reveals bundled plugins");
    window.expanded=false;window.installed=[sample106];
    Assert(window.VisibleMods().Single()==sample106&&window.UpdateTarget(sample106)==null,"missing loader keeps orphan visible without launching setup");
    window.expanded=oldExpanded;
    window.installed=qItems;window.cfg=qCfg;
    void CheckProfileSurface(){
     window.Profiles.ApplyTemplate();
     var surface=window.Profiles.Template.FindName("ProfileSurface",window.Profiles) as Border;
     Assert(surface?.Background is System.Windows.Media.SolidColorBrush brush && brush.Color==System.Windows.Media.Color.FromRgb(16,22,37),"dark runner profile surface, enabled="+window.Profiles.IsEnabled);
    }
    CheckProfileSurface();
    var wait107=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var run107=window.Run(async()=>{
     try{
      window.SetupPhase(fixture,"Waiting for external installer");
      await wait107.Task;
      window.SetupPhase(fixture,"Recording installed files");
      await Task.Yield();
     }finally{window.EndSetup();}
    });
    CheckProfileSurface();
    var action107=window.SetupAction("Remove build",()=>{});
    window.ShowOnline(window,new RoutedEventArgs());
    window.Filter.Text="test";
    Pump(window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.Background).Task);
    Assert(window.online&&window.Body.IsHitTestVisible&&window.Filter.IsEnabled&&window.Rows.IsEnabled&&window.Log.IsEnabled&&window.Busy.IsIndeterminate&&window.SetupStatus.Text.Contains("Waiting for external installer"),"browse and filter while installer waits");
    Assert(!window.Profiles.IsEnabled&&!window.InstallButton.IsEnabled&&!window.LaunchButton.IsEnabled&&!window.ImportButton.IsEnabled&&!action107.IsEnabled&&!window.Detect.IsEnabled,"profile and conflicting installer actions guarded");
    window.ShowBuilds(window,new RoutedEventArgs());
    Assert(window.deferredRunnerCheck,"defer missing runner checks during external setup");
    Assert(window.BuildPage.Visibility==Visibility.Visible&&window.GpuFilter.IsEnabled&&window.profile==fixture,"browse runners without changing install target");
    window.ShowLocal(window,new RoutedEventArgs());
    Assert(!window.online&&window.installed==qItems&&!window.SelectedUpdate.IsEnabled&&!window.AllUpdates.IsEnabled&&window.Rows.IsEnabled&&window.LibraryMenu(false).Items.OfType<MenuItem>().Count(x=>x.IsEnabled)==2,"installed snapshot browsable without rescanning");
    bool nested107=false;
    Pump(window.Run(()=>{nested107=true;return Task.CompletedTask;}));
    wait107.SetResult(true);Pump(run107);
    Assert(!window.deferredRunnerCheck,"leaving Runners clears the pending check after setup");
    CheckProfileSurface();
    Assert(!nested107&&window.SetupIdle&&window.SetupStatus.Visibility==Visibility.Collapsed&&window.Profiles.IsEnabled&&window.ToolsMenu.IsEnabled&&action107.IsEnabled&&!window.busy,"restore controls after tracking and reject concurrent edits");
    Pump(window.Run(async()=>{
     try{window.SetupPhase(fixture,"Preparing installer");await Task.Yield();throw new IOException("expected test failure");}
     finally{window.EndSetup();}
    }));
    Assert(window.SetupIdle&&window.Body.IsHitTestVisible&&window.ImportButton.IsEnabled&&!window.Busy.IsIndeterminate,"installer failure restores navigation and actions");
    CheckProfileSurface();
   }
   {
    var priorRows15=window.installed;
    var console15=new Item{Name="vise-console.asi",Core=Protected("vise-console.asi"),Enabled=false};
    console15.Status();
    window.installed=[console15,new Item{Enabled=true},new Item{Enabled=false},new Item{Core=true,Enabled=true}];
    Assert(console15.State.Contains("Off")&&window.LibrarySummary().Contains("1 active   ·   1 disabled   ·   2 protected (1 off)"),"protected disabled loader counted only once and marked off");
    console15.Enabled=true;console15.Status();
    Assert(console15.State=="Protected"&&!window.LibrarySummary().Contains(" off)"),"protected active status restored");
    var cmd15=InstallerStart(Path.Combine(folder,"Install-VISE.cmd"));
    Assert(Path.GetFileName(cmd15.FileName)=="cmd.exe"&&cmd15.Arguments.Contains("Install-VISE.cmd"),"VISE CMD choice launches original batch file");
    window.installed=priorRows15;
   }
   foreach(var isModMenu in new[]{true,false}){
    var popup15=window.LibraryMenu(isModMenu);
    popup15.ApplyTemplate();
    Assert(popup15.Template==window.FindResource("LibraryPopup")&&popup15.Items.OfType<Separator>().Single().Template==window.FindResource("LibraryDivider"),"library menu uses full-width content and divider "+isModMenu);
   }
   var savedPreference=window.cfg.Preferred;
   window.cfg.Preferred=Identity(fixture);
   Assert(window.IsPreferred(fixture)&&!window.IsPreferred(fixture with{Dir=fixture.Dir+"-other"}),"distinguish default by launcher path");
   window.cfg.Preferred=savedPreference;
   {
    var secondPath=Path.Combine(folder,"SecondPart.asi");
    File.WriteAllText(secondPath,"test companion");
    var componentItem=new Item{Key=secondPath,PathName=secondPath,Name="SecondPart.asi",Enabled=true,Hash=Digest(secondPath)};
    var oldHash=plugin.Hash;
    plugin.Hash=Digest(mod);
    var bundleMatch=new ArchiveMatch(plugin.Key,plugin.Repo,plugin.Version,"both.zip","abc",[new(plugin.Key,plugin.Hash,"Matched",true),new(componentItem.Key,componentItem.Hash,"Matched",true)]);
    var savedConfig=window.cfg;
    window.cfg=new();
    window.cfg.Data[plugin.Key]=new("demo/bundle","1",plugin.Hash);
    window.cfg.Data[componentItem.Key]=new("demo/bundle","1",componentItem.Hash);
    window.cfg.Setups.Add(new(fixture.Runner,"demo/bundle","1","install.cmd",DateTime.UtcNow,0,[new(plugin.Key,plugin.Hash,"Added"),new(componentItem.Key,componentItem.Hash,"Added")]));
    window.installed.Add(componentItem);
    Assert(window.VisibleMods().Count()==1,"legacy setup groups verified entries before ZIP scan");
    window.cfg.Setups.Clear();
    Assert(window.VisibleMods().Count()==2,"same repository alone does not imply same package");
    window.cfg.Data[plugin.Key]=window.cfg.Data[plugin.Key] with{Batch="install"};
    window.cfg.Data[componentItem.Key]=window.cfg.Data[componentItem.Key] with{Batch="install"};
    Assert(window.VisibleMods().Count()==1,"new install batch grouped without ZIP records");
    window.cfg.Data[plugin.Key]=new("demo/bundle","2.0",plugin.Hash,false,"updated");
    window.cfg.Data[componentItem.Key]=new("demo/bundle","1.0",componentItem.Hash,false,"prior");
    var partialUpdate=new SetupLog(fixture.Runner,"demo/bundle","2.0","setup.cmd",DateTime.UtcNow,0,
     [new(plugin.Key,plugin.Hash,"Changed"),new(componentItem.Key,componentItem.Hash,"Already present")]);
    Assert(!window.ReconcileSetup(fixture,partialUpdate with{ExitCode=1}),"failed setup cannot promote unchanged components");
    File.WriteAllText(secondPath,"local edit");
    Assert(!window.ReconcileSetup(fixture,partialUpdate),"preserve edited components");
    File.WriteAllText(secondPath,"test companion");
    window.cfg.Setups.Add(partialUpdate);
    window.cfg.Setups.Add(partialUpdate with{Files=partialUpdate.Files.Select(f=>f with{Change="Already present"}).ToList()});
    Assert(window.RepairSetupGroups(fixture)&&window.cfg.Data[componentItem.Key].Version=="2.0"&&
     window.VisibleMods().Count()==1,"recover split version after unchanged installer retry");
    Assert(!window.RepairSetupGroups(fixture),"setup repair is idempotent");
    window.installed.Remove(componentItem);window.cfg=savedConfig;
    var savedRecords=window.cfg.Comparisons;
    window.cfg.Comparisons=[bundleMatch,bundleMatch with{Key=componentItem.Key}];
    window.installed.Add(componentItem);
    window.RestoreArchiveGroups(fixture);
    Assert(window.VisibleMods().Count()==1,"one row for matching components");
    componentItem.Enabled=false;
    Assert(window.VisibleMods().Count()==2,"mixed component states remain accessible");
    componentItem.Enabled=true;
    Pump(window.ToggleGroup(plugin));
    Assert(File.Exists(mod+".disabled")&&File.Exists(secondPath+".disabled"),"group disables together");
    File.Move(mod+".disabled",mod);File.Delete(secondPath+".disabled");
    window.installed.Remove(componentItem);window.cfg.Comparisons=savedRecords;plugin.Hash=oldHash;
   }
   MoveToTrash(fixture,plugin,VerifyPlugin(fixture,plugin));window.RefreshFiles();
   Assert(!File.Exists(mod)&&window.installed.Count==0&&File.Exists(ini),"delete active plugin only");
   var removed=Deleted(fixture).Single();
   File.WriteAllText(mod,"replacement");
   try{ChangeDeleted(fixture,removed,false);throw new Exception("Overwrite allowed");}catch(IOException){}
   Assert(File.ReadAllText(mod)=="replacement","restore collision refused");File.Delete(mod);
   ChangeDeleted(fixture,removed,false);window.RefreshFiles();
   var disabled=window.installed.Single();Assert(!disabled.Enabled&&File.ReadAllText(disabled.PathName)=="test plugin","restore disabled");
   MoveToTrash(fixture,disabled,VerifyPlugin(fixture,disabled));ChangeDeleted(fixture,Deleted(fixture).Single(),true);
   Assert(Deleted(fixture).Count==0&&File.Exists(ini),"purge disabled plugin only");
   var core=Path.Combine(folder,"ViceHook.dll");File.WriteAllText(core,"core");window.RefreshFiles();
   try{VerifyPlugin(fixture,window.installed.Single());throw new Exception("Protected component accepted");}catch(IOException){}
   Assert(File.Exists(core),"protected plugin retained");
   string MakeZip(string label,params string[] names){
    var home=Directory.CreateDirectory(Path.Combine(dir.FullName,label));
    var path=Path.Combine(home.FullName,"test.zip");
    using var archive=ZipFile.Open(path,ZipArchiveMode.Create);
    foreach(var name in names)archive.CreateEntry(name);
    return path;
   }
   Assert(Importable("Test.ZIP")&&Importable("Test.dll")&&Importable("Test.ASI")&&!Importable("setup.exe"),"local import types");
   Assert(SourceZip("Doloresgotchi-VISE-1.0.0-source.zip")&&!SourceZip("Doloresgotchi-VISE-1.0.0.zip"),"prefer compiled release");
   Assert(InstallerChoices(["INSTALAR-TUDO.ps1",@"motor\compilar.cmd","desinstalar.ps1","test.ps1"]).Single()=="INSTALAR-TUDO.ps1","Leonida setup only");
   using(var metaZip=ZipFile.OpenRead(MakeZip("metatest",".portwatch","folder/.gitattributes","source/.github/workflows/main.yml","Mod.asi")))
    Assert(IndexZip(metaZip).Keys.Single()=="Mod.asi","skip packaging metadata");
   using(var unsafeMeta=ZipFile.OpenRead(MakeZip("badmeta",".github/../mod.asi"))){
    try{IndexZip(unsafeMeta);throw new Exception("traversal accepted");}catch(InvalidDataException){Assert(true,"metadata traversal blocked");}
   }
   var leonidaFixture=Path.GetFullPath("obj/LeonidaViva-2.1-Completo.zip");
   if(File.Exists(leonidaFixture)){
    using var leonidaZip=ZipFile.OpenRead(leonidaFixture);
    Assert(SetupOptions(IndexZip(leonidaZip,true).Keys).Single()==LeonidaSetup&&InstallerStart(Path.Combine(dir.FullName,LeonidaSetup),fixture.Runner).ArgumentList.Last()==fixture.Runner,"Leonida mod-only installer targets chosen runner");
   }
   var toolsZip=MakeZip("setup-tools","bin/plugins/test.asi","bin/scripts/demo.luau","tools/loader.dll","bin/scripts/demo/tools/data.txt");
   var toolParts=Unpack(toolsZip,fixture,folder,null,true);
   Assert(toolParts.Count==3&&toolParts.Count(x=>x.Plugin)==2&&toolParts.Any(x=>x.Key.EndsWith(@"demo\tools\data.txt")),"managed install skips separate tools and keeps script resources");
   var utilityZip=MakeZip("utility-update","Release/Mods/Example.dll","Release/SETUP/helpers/helper.dll","Release/Utilities/config.extra","Release/tools/install.ps1");
   var utilityPlan=Unpack(utilityZip,fixture,folder,null,true);
   using(var fullSetup=ZipFile.OpenRead(utilityZip)){
    var originalEntries=IndexZip(fullSetup,true);
    Assert(utilityPlan.Count==1&&utilityPlan.Single().Key.EndsWith("Example.dll")&&originalEntries.Count==4&&SetupOptions(originalEntries.Keys).Length==1,"skip separate utilities without pruning external installer choices");
   }
   var sampleScript=Path.Combine(fixture.Runner,"scripts","demo.luau");
   Directory.CreateDirectory(Path.GetDirectoryName(sampleScript)!);
   using(var sampleArchive=ZipFile.OpenRead(toolsZip))sampleArchive.GetEntry("bin/scripts/demo.luau")!.ExtractToFile(sampleScript);
   var probe=new Item{Key=sampleScript,PathName=sampleScript,Name="demo.luau"};
   var toolCheck=CompareArchive(fixture,probe,[probe],toolsZip,"demo/tools","1","tools.zip",Digest(toolsZip));
   Assert(toolCheck?.Files.Count==3&&toolCheck.Files.Any(x=>x.Key.EndsWith("data.txt")),"ignore installer tools while retaining in-script tools data");
   File.Delete(sampleScript);
   Assert(Importable("Pack.7Z")&&LabName("Pack.7z")&&SourceZip("Pack-source.7z")&&Allowed(new Asset("Pack.7z","https://github.com/demo/racer/releases/download/v1/Pack.7z",45,null),"demo/racer"),"7z import and release selection");
   var largeZip=MakeZip("large",["Large.asi",..Enumerable.Range(0,2050).Select(i=>"data/"+i+".png")]);
   using(var large=ZipFile.OpenRead(largeZip)){
    var files=IndexZip(large);
    Assert(ArchiveLayout(files,fixture,folder,Path.Combine(dir.FullName,"large-map"),null,true).Count==2051,"large ZIP with 2051 components");
   }
   if(File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"7-Zip","7z.exe"))){
    var sevenWork=Directory.CreateDirectory(Path.Combine(dir.FullName,"seven")).FullName;
    Directory.CreateDirectory(Path.Combine(sevenWork,"assets"));
    File.WriteAllText(Path.Combine(sevenWork,"Mod.asi"),"test fixture");
    File.WriteAllText(Path.Combine(sevenWork,"assets","map.ini"),"settings");
    File.WriteAllText(Path.Combine(sevenWork,"assets","empty.txt"),"");
    var info=new ProcessStartInfo(SevenTool()){WorkingDirectory=sevenWork,UseShellExecute=false,CreateNoWindow=true,ArgumentList={"a","-t7z","-bso0","sample.7z","Mod.asi","assets"}};
    using var pack=Process.Start(info)!;pack.WaitForExit();
    var output=ConvertSeven(Path.Combine(sevenWork,"sample.7z"));
    var extracted=Unpack(output,fixture,folder);
    Assert(extracted.Count==3&&extracted.All(x=>Digest(x.Source)==Digest(Path.Combine(sevenWork,Path.GetRelativePath(Path.Combine(sevenWork,"extracted"),x.Source)))),"solid 7z conversion and extraction preserve exact contents");
   }
   var nested=MakeZip("nested","Release/Mod.asi","Release/Mod.ini");
   using(var outer=ZipFile.Open(nested,ZipArchiveMode.Update)){
    using var stream=outer.CreateEntry("bundles/source.zip").Open();
    using var inner=new ZipArchive(stream,ZipArchiveMode.Create);
    inner.CreateEntry("src/Program.cs");inner.CreateEntry("tools/setup.exe");
   }
   using(var outer=ZipFile.OpenRead(nested)){
    var index=IndexZip(outer);
    var contents=InnerListing(index[@"bundles\source.zip"]);
    Assert(contents.Any(x=>x.Contains("Program.cs"))&&InstallerChoices(index.Keys).Length==0,"preview inner names without selecting inner EXE");
   }
   var importDir=Directory.CreateDirectory(Path.Combine(dir.FullName,"local-import"));
   var staged=StageLocal(nested,importDir.FullName);Pump(staged);
   Assert(staged.Result!=nested&&Digest(staged.Result)==Digest(nested),"import makes a private working copy");
   try{Unpack(staged.Result,fixture,folder);throw new Exception("nested archive silently ignored");}catch(InvalidDataException){}
   var outerParts=Unpack(staged.Result,fixture,folder,null,true);
   Assert(outerParts.Count==2&&outerParts.Any(x=>x.Plugin)&&!Directory.EnumerateFiles(Path.Combine(importDir.FullName,"extracted"),"*",SearchOption.AllDirectories).Any(x=>Nested(x)||Executable(x)),"skip source ZIP, preserve plugin and config");
   window.CleanupImport(importDir);
   Assert(File.Exists(nested)&&!Directory.Exists(importDir.FullName),"import cleanup preserves original");
   Assert(InstallerChoices(["setup/Install.EXE","source.zip"]).Single()=="setup/Install.EXE"&&InstallerChoices(["setup.exe","plugin.asi"]).Length==1&&InstallerChoices(["setup.exe","vise.mod.json"]).Length==1,"installer offered with or without runtime files");
   var exeZip=MakeZip("installer","support/info.txt");
   var sampleExe=Path.Combine(AppContext.BaseDirectory,"ViceForge.exe");
   using(var z=ZipFile.Open(exeZip,ZipArchiveMode.Update))z.CreateEntryFromFile(sampleExe,"bundle/Install.exe");
   using(var z=ZipFile.OpenRead(exeZip)){
    var temp=Directory.CreateTempSubdirectory("ViceForgeTest-");
    try{
     var exe=StageInstaller(IndexZip(z),@"bundle\Install.exe",temp);
     Assert(Digest(exe)==Digest(sampleExe)&&File.ReadAllText(exe+":Zone.Identifier").Contains("ZoneId=3")&&temp.GetFiles("*",SearchOption.AllDirectories).Length==1,"isolated EXE staging with internet zone marker");
    }finally{temp.Delete(true);}
   }
   Assert(InstallerChoices(["update.sh","install.bat","setup.exe","Install-VISE.cmd",@"source\build.bat","test.ps1"]).Length==4,"Windows and Bash choices exclude source tools");
   Assert(AssetPriority(fixture,"VISE-Runner-Bundle-1.2.0-windows-x64.zip")>AssetPriority(fixture,"VISE-Manager-1.2.0-windows-x64.zip")&&AssetPriority(fixture with{Family="Darner"},"Kerosene-0.15.0-alpha-victory-darner.zip")==9,"Windows release preferences");
   foreach(var (bundleName,first,companion) in new[]{("Kerosene-0.15.0-alpha-larp","install.bat",@"mods\ViceHook.dll"),("VISE-Runner-Bundle-1.2.0-windows-x64","Install-VISE.cmd",@"plugins\.disabled\hello.asi")}){
    var archive=Path.Combine("obj",bundleName+".zip");if(!File.Exists(archive))continue;
    using var batch=ZipFile.OpenRead(archive);
    var all=IndexZip(batch,true);
    var selected=InstallerChoices(all.Keys).First();
    var staging=Directory.CreateTempSubdirectory("ViceForgeTest-");
    try{
     var file=StageInstaller(all,selected,staging);
     StageSupport(all,selected,staging);
     Assert(!CanManage(all.Keys)&&Path.GetFileName(selected)==first&&File.Exists(Path.Combine(InstallerStart(file).WorkingDirectory,companion))&&staging.GetFiles("*",SearchOption.AllDirectories).Length==all.Count,bundleName+" complete installer layout");
    }finally{staging.Delete(true);}
   }
   new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
   void CheckInstallerDialog(string button,string? expected){
    var visible=false;
    window.Dispatcher.InvokeAsync(()=>{
     var dialog=window.OwnedWindows.Cast<Window>().First(w=>w.Title=="Choose installation method");
     var panel=(DockPanel)((DockPanel)dialog.Content).Children[1];
     var action=panel.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().FirstOrDefault(b=>(string)b.Content==button);
     if(action==null){dialog.Close();return;}
     visible=action.IsVisible&&action.IsEnabled&&action.ActualWidth>0;
     if(action.IsCancel)dialog.Close();else action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    var selected=window.ChooseInstaller(InstallerChoices(["setup.exe","plugin.asi"]),fixture,true);
    Assert(visible&&selected==expected,"mixed ZIP dialog / "+button);
   }
   CheckInstallerDialog("Run selected installer…","setup.exe");
   CheckInstallerDialog("Skip installers and continue","");
   CheckInstallerDialog("Cancel",null);
   var dummy=MakeZip("installerLayout","folder/Install-VISE.cmd","folder/Install-VISE.sh","folder/plugins/.disabled/hello.asi","folder/vise_core.dll");
   using(var bundle=ZipFile.OpenRead(dummy)){
    var items=IndexZip(bundle,true);
    Assert(InstallerChoices(items.Keys).First()==@"folder\Install-VISE.cmd"&&!CanManage(items.Keys),"loader bundle keeps disabled companions in external staging only");
   }
   var zip106=MakeZip("VISE-Runner-Bundle-1.2.5-windows-x64","folder/Install-VISE.cmd","folder/Install-VISE.sh","folder/plugins/.disabled/vise-console.asi","folder/docs/compat-layer.md","folder/vise_core.dll");
   using(var bundle106=ZipFile.OpenRead(zip106)){
    var entries106=IndexZip(bundle106,true);
    var stage106=Directory.CreateTempSubdirectory("ViceForgeTest-");
    try{
     var cmd106=StageInstaller(entries106,@"folder\Install-VISE.cmd",stage106);
     StageSupport(entries106,@"folder\Install-VISE.cmd",stage106);
     var work106=InstallerStart(cmd106).WorkingDirectory;
     Assert(File.Exists(Path.Combine(work106,@"plugins\.disabled\vise-console.asi"))&&File.Exists(Path.Combine(work106,@"docs\compat-layer.md"))&&stage106.GetFiles("*",SearchOption.AllDirectories).Length==entries106.Count,"VISE 1.2.5 layout keeps disabled and documentation files beside setup");
    }finally{stage106.Delete(true);}
    bool dialog106=false;
    window.Dispatcher.InvokeAsync(()=>{
     var dialog=window.OwnedWindows.Cast<Window>().First(w=>w.Title=="Choose installation method");
     var panel=(DockPanel)((DockPanel)dialog.Content).Children[1];
     dialog106=panel.Children.OfType<ListBox>().Single().SelectedItem as string==@"folder\Install-VISE.cmd"&&!panel.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().Any(b=>b.Content.ToString()!.StartsWith("Skip"));
     dialog.Close();
    },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    var review106=window.ReviewContents(zip106,fixture,"letilav0/VISE","v1.2.5",null,false,[],IndexZip(bundle106,true));
    Pump(review106);
    Assert(dialog106&&!review106.Result,"VISE setup cancellation ends review without manual file placement");
   }
   var emotes=Path.Combine("obj","VI-Emotes-v2.0.1.zip");
   if(File.Exists(emotes)){
    var stagedPoses=Path.Combine(Directory.CreateDirectory(Path.Combine(dir.FullName,"poses")).FullName,"poses.zip");
    File.Copy(emotes,stagedPoses);
    var poses=Unpack(stagedPoses,fixture,folder);
    Assert(poses.Count==651&&poses.Count(x=>x.Key.EndsWith(".vian"))==209&&poses.Any(x=>x.Key.EndsWith(@"scripts\vi_emotes\poses\6foot7foot.vian")),"VI-Emotes full runtime tree");
    foreach(var part in poses)part.Hash=Digest(part.Source);
    window.Plan(poses,"demo/poses",null);
    foreach(var dll in poses.Where(x=>Binary(x.Key)))Validate(dll.Source);
    Assert(poses.Where(x=>x.Plugin).All(x=>x.Dest.EndsWith(".disabled")),"VI-Emotes disabled entries");
   }
   var merge=Unpack(MakeZip("custom","scripts/demo.luau","scripts/demo/effects/color.unlisted","scripts/x.cmd","update.sh"),fixture,folder,null,true);
   Assert(merge.Count==2&&merge.Any(x=>x.Key.EndsWith(@"demo\effects\color.unlisted")),"custom script resources survive managed merge");
   {
    var carbon=MakeZip("carbon","CarbonVI.asi","CarbonVI/player.enabled","CarbonVI/VISE/plugins/vise-menu.asi","CarbonVI/VISE/scripts/phone.luau","CarbonVI/check-port.ps1");
    var carbonParts=Unpack(carbon,fixture,folder,null,true);
    Assert(carbonParts.Count==4&&carbonParts.Single(x=>x.Plugin).Key==Path.Combine(folder,"CarbonVI.asi")&&carbonParts.Any(x=>x.Key==Path.Combine(folder,@"CarbonVI\player.enabled"))&&carbonParts.Any(x=>x.Key==Path.Combine(folder,@"CarbonVI\VISE\plugins\vise-menu.asi")),"Carbon VI marker and private VISE runtime stay under mods");
    var carbonCore=new Part("test",Path.Combine(folder,@"CarbonVI\VISE\vise_core.dll"),false);
    Assert(PrivateCarbonFile(carbonCore,carbonParts)&&!PrivateCarbonFile(carbonCore,[])&&!PrivateCarbonFile(new Part("test",Path.Combine(folder,"vise_core.dll"),false),carbonParts),"Only paired private Carbon runtime files qualify");
    if(Environment.GetEnvironmentVariable("VF_CARBON_FIXTURE") is string duo){
     var duoCopy=Path.Combine(Directory.CreateDirectory(Path.Combine(dir.FullName,"carbon-duo")).FullName,"duo.zip");
     File.Copy(duo,duoCopy);
     var real=Unpack(duoCopy,fixture,folder,null,true);
     foreach(var part in real){part.Hash=Digest(part.Source);if(Binary(part.Key))ValidatePart(part,real);}
     window.Plan(real,"Kertadz/Carbon-VI",null);
     Assert(real.Count(x=>Binary(x.Key))==4&&real.Count(x=>PrivateCarbonFile(x,real))==2&&real.Count(x=>x.Plugin)==1&&real.Any(x=>x.Key.EndsWith("player.enabled")),"Carbon Duo real archive validates and plans all four binaries");
    }
    var phoneZip=MakeZip("phone","dazacode.phone-kit/plugins/phone-kit.asi","dazacode.phone-kit/plugins/PhoneKit/phone-kit-host.exe","dazacode.phone-kit/scripts/phone_kit/index.js","dazacode.phone-kit/scripts/phone_kit/main.luau");
    var phoneRunner=new Profile("test",Path.Combine(dir.FullName,"phone-runner"),"Larp",@"bin\larp.exe");
    var phoneParts=Unpack(phoneZip,phoneRunner,phoneRunner.Plugins,null,true);
    Assert(phoneParts.Count==4&&phoneParts.Single(x=>x.Plugin).Key==Path.Combine(phoneRunner.Plugins,"phone-kit.asi")&&phoneParts.Any(x=>!x.Plugin&&x.Key==Path.Combine(phoneRunner.Plugins,@"PhoneKit\phone-kit-host.exe"))&&phoneParts.Any(x=>x.Key==Path.Combine(phoneRunner.Runner,@"scripts\phone_kit\index.js")),"PhoneKit host staged beside ASI on bin runner, web resources preserved");
    Assert(!PhoneBundle([@"plugins\PhoneKit\phone-kit-host.exe","elsewhere.asi"]),"unrelated EXE is not a companion");
    using var reviewZip=ZipFile.OpenRead(MakeZip("recovery","one/mod.asi","two/mod.asi","unknown.xyz"));
    var entries=IndexZip(reviewZip);
    using(var repair=ZipFile.OpenRead(MakeZip("repair-dialog","demo.asi","demo.cfg","setup.exe","install.cmd"))){
     var repairFiles=IndexZip(repair);
     var map=new Dictionary<string,Part>(Paths);
     var skip=new HashSet<string>(Paths);
     foreach(var button in new[]{"Review destinations","Choose installer…"}){
      window.Dispatcher.InvokeAsync(()=>{
       var dialog=window.OwnedWindows.Cast<Window>().First(w=>w.Title=="Resolve installation");
       var scroll=((DockPanel)dialog.Content).Children.OfType<ScrollViewer>().Single();
       var panel=(StackPanel)scroll.Content;
       var buttons=panel.Children.OfType<WrapPanel>().SelectMany(b=>b.Children.OfType<Button>()).ToArray();
       void Press(string title)=>buttons.Single(b=>(string)b.Content==title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
       panel.Children.OfType<ComboBox>().Single().SelectedItem=fixture.Plugins;
       Press("Assign folder");
       Press(button);
       if(dialog.IsVisible)dialog.Close();
      },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
      var repairPlan=window.RecoverLayout(repairFiles,fixture,folder,"stage",null,new IOException("Conflict / demo.asi"),map,skip);
      Assert(repairPlan!=null&&(button.StartsWith("Review")?repairPlan.Count==2&&repairPlan.Any(x=>x.Key==Path.Combine(fixture.Plugins,"demo.asi")):repairPlan.Count==0&&EligibleInstallers(repairFiles).Length==2),"recovery window / "+button);
     }
    }
    var redirected=RedirectPart(fixture,"stage",@"one\mod.asi",fixture.Plugins,"");
    var routes=new Dictionary<string,Part>(Paths){[@"one\mod.asi"]=redirected};
    Assert(SelectedLayout(entries, routes.Keys,fixture,folder,"stage",null,routes).Single().Key==Path.Combine(fixture.Plugins,"mod.asi"),"guided per-file destination overrides automatic layout");
    Assert(RedirectPart(fixture,"stage","player.enabled",folder,"CarbonVI").Key==Path.Combine(folder,@"CarbonVI\player.enabled"),"guided subfolder retains marker");
    foreach(var (n,r,s) in new[]{("vise_core.dll",folder,""),("setup.exe",folder,""),("tool.cmd",folder,""),("asset.png",folder,@"..\test"),("asset.png",fixture.Dir,"")}){
     try{RedirectPart(fixture,"stage",n,r,s);throw new Exception("bad mapping");}catch(InvalidDataException){Assert(true,"rejected unsafe destination / "+n);}
    }
    var selectedParts=SelectedLayout(entries,[@"one\mod.asi"],fixture,folder,"stage",null);
    Assert(selectedParts.Single().Key==mod.Replace("Sample.asi","mod.asi"),"ZIP recovery picks one variant");
    try{SelectedLayout(entries,[@"..\outside.asi"],fixture,folder,"stage",null);throw new Exception("unsafe choice accepted");}catch(InvalidDataException){Assert(true,"ZIP recovery still rejects traversal");}
    using var github=ApiRequest(new("https://api.github.com/repos/demo/project/releases"),"gh-example","gl-example");
    using var gitlab=ApiRequest(new("https://gitlab.com/api/v4/projects/42"),"gh-example","gl-example");
    Assert(github.Headers.Authorization?.Parameter=="gh-example"&&!github.Headers.Contains("PRIVATE-TOKEN")&&gitlab.Headers.Authorization==null&&gitlab.Headers.GetValues("PRIVATE-TOKEN").Single()=="gl-example","API credentials scoped to correct service");
    foreach(var uri in new[]{"https://github.com/a/b","https://api.github.com.evil.example/repos/a/b","https://gitlab.com/-/project/1/uploads/foo","https://release-assets.githubusercontent.com/test","http://api.github.com/repos/a/b","https://gitlab.com:444/api/v4/projects/42"}){
     using var req=ApiRequest(new(uri),"gh-example","gl-example");
     Assert(!req.Headers.Any(),"credentials omitted / "+uri);
    }
    var keys=new Keys("test-github","test-gitlab",new string('b',64));
    var sealedKeys=Seal(keys);
    Assert(Unseal(sealedKeys)==keys&&!System.Text.Encoding.UTF8.GetString(sealedKeys).Contains("test-github"),"Windows encrypted key round trip");
    using var limited=new HttpResponseMessage((System.Net.HttpStatusCode)429){Headers={RetryAfter=new(TimeSpan.FromMinutes(1))}};
    try{RequireSuccess(limited);throw new Exception("rate limit ignored");}catch(HttpRequestException ex){Assert(ex.Message.Contains("429")&&ex.Message.Contains("60"),"HTTP log reports delay");}
    Assert(!Failure(new IOException("https://example.org/f?token=SECRET")).Contains("SECRET"),"omit signed URL query from failure details");
    var src=new Profile("Source",Path.Combine(dir.FullName,"origin"),"Vodka Continued","vodka-continued.exe");
    var dst=new Profile("Target",Path.Combine(dir.FullName,"dest"),"Larp",@"bin\larp.exe");
    var scriptDir=Directory.CreateDirectory(Path.Combine(src.Runner,"scripts")).FullName;
    var entryPath=Path.Combine(scriptDir,"example.luau");
    var dataPath=Path.Combine(scriptDir,"example.json");
    File.WriteAllText(entryPath+".disabled","example");
    File.WriteAllText(dataPath,"{}");
    var transfer=new Manager{profile=src,cfg=new()};
    transfer.cfg.Resources.Add(new(dataPath,Digest(dataPath),true,[entryPath]));
    transfer.cfg.Data[entryPath]=new("demo/mod","v1",Digest(entryPath+".disabled"));
    transfer.ReadLocal(false);
    var saved=JsonSerializer.Deserialize<ModList>(JsonSerializer.Serialize(transfer.CaptureList(src,"Test",default)))!;
    var savedMod=saved.Mods.Single();
    {
     var shareBytes=JsonSerializer.SerializeToUtf8Bytes(new SharedProfile(1,transfer.CurrentShare().ToArray()),ShareOptions);
     var share=ParseShare(shareBytes);
     var text=System.Text.Encoding.UTF8.GetString(shareBytes);
     Assert(share.Mods.Single() is {Enabled:false,Repo:"demo/mod",Version:"v1"}&&!text.Contains("Source")&&!text.Contains(savedMod.Files[0].Hash)&&!text.Contains("Origin")&&!text.Contains("Files"),"share excludes paths, resources and hashes");
     Assert(ShareEntry(@"C:\private\example.asi","https://example.org/x","C:/private",true)==new SharedMod("example.asi","","",true),"share strips paths and URLs");
     void InvalidShare(byte[] bad){
      try{ParseShare(bad);throw new Exception("invalid profile accepted");}catch(Exception ex)when(ex is JsonException or InvalidDataException){}
     }
     InvalidShare(new byte[ShareLimit+1]);
     foreach(var invalid in new[]{"""{"Format":1,"Mods":[null]}""","""{"Format":1,"Mods":[]}""",text.Replace("demo/mod","https://example.org/bad"),text.Replace("demo/mod","../bad"),text.Replace("\"Format\": 1","\"Format\": 2"),text.Replace("\"Mods\"","\"Path\": \"x\", \"Mods\"")})
      InvalidShare(System.Text.Encoding.UTF8.GetBytes(invalid));
     Assert(true,"reject oversized, null, unknown, URL and traversal profiles");
     var recipient=new Manager{profile=dst,cfg=new()};
     var row=new Item{Repo="demo/mod",AvId="demo",Name="Demo",Live=true};
     recipient.catalog=[row];
     Assert(recipient.PlanShare(share).Queue.Count==0,"disabled shares skip download");
     var active=share.Mods[0] with{Enabled=true};
     var request=new SharedProfile(1,[active,active,active with{Repo="aviary:demo"},active with{Repo="other/unknown"}]);
     Assert(recipient.PlanShare(request).Queue.Single()==("demo/mod","v1"),"shared profile resolves only unique live catalog downloads");
     row.Live=false;Assert(recipient.PlanShare(request).Queue.Count==0,"no shared downloads from cache");row.Live=true;
     recipient.catalog.Add(new(){Repo=row.Repo,Name="Second",Live=true});
     Assert(recipient.PlanShare(new(1,[active])).Queue.Count==0,"skip ambiguous profile matches");
     recipient.catalog=[row];
     recipient.installed=[new(){Repo="demo/mod",Version="v2",Enabled=false},new(){Repo="other/extra",Enabled=true}];
     var compared=recipient.PlanShare(request);
     Assert(compared.Queue.Count==0&&compared.Lines.Any(x=>x.Contains("different on/off state")&&x.Contains("v2"))&&compared.Lines.Any(x=>x.Contains("Extra active")),"show version, state and extra mods without changing existing installs");
     recipient.installed=[];
     recipient.catalog.Add(new(){Repo="other/unknown",Name="Extra",Live=true});
     var queue=recipient.PlanShare(request);
     int attempts=0,refreshes=0;
     Pump(recipient.ReviewSharedQueue(dst,request,queue,()=>dst,(repo,v)=>{attempts++;return Task.CompletedTask;},()=>refreshes++,_=>false));
     Assert(attempts==1&&refreshes==1&&recipient.installed.Count==0,"cancel shared queue without installing");
     Pump(recipient.ReviewSharedQueue(dst,request,queue,()=>dst,(repo,v)=>{
      if(repo=="demo/mod")throw new IOException("test failure");
      recipient.installed.Add(new(){Repo=repo,Version=v,Enabled=true});return Task.CompletedTask;
     },()=>refreshes++,_=>true));
     Assert(recipient.installed.Single() is {Repo:"other/unknown",Version:"v1"}&&refreshes==3&&recipient.PlanShare(request).Queue.Single().Repo=="demo/mod","shared queue continues after failure and reports remaining mod");
     try{Pump(recipient.ReviewSharedQueue(dst,request,queue,()=>src,(_,_)=>throw new Exception(),()=>{},_=>true));throw new Exception("profile switch allowed");}
     catch(IOException){Assert(true,"profile switch stops shared queue");}
    }
    Assert(!savedMod.Enabled&&savedMod.Files.Count==2,"mod list saves disabled state with tracked resources");
    var copy=TransferParts(src,dst,savedMod,default);
    transfer.profile=dst;transfer.ReadLocal(false);
    transfer.Plan(copy,savedMod.Repo,null);ActivateNew(copy,savedMod.Enabled);
    transfer.Commit(copy,savedMod.Repo,savedMod.Version,()=>{});
    transfer.ReadLocal(false);
    Assert(transfer.installed.Single() is {Enabled:false,Version:"v1"}&&File.Exists(Path.Combine(dst.Runner,@"scripts\example.json"))&&File.Exists(entryPath+".disabled"),"apply local list to bin runner with resources and source preserved");
    try{transfer.Plan(copy,savedMod.Repo,null);throw new Exception("existing plugin overwritten");}catch(IOException){Assert(true,"list refuses an existing mod");}
    File.AppendAllText(dataPath,"changed");
    try{TransferParts(src,dst,savedMod,default);throw new Exception("changed source accepted");}catch(IOException){Assert(true,"list detects changed source content");}
   }
   var mixed=MakeZip("mixed","Mod.ASI","setup.exe");
   Assert(Unpack(mixed,fixture,folder,null,true).Single().Plugin,"mixed ZIP excludes executable");
   var deep=MakeZip("deep","cover.png","Build/release/win64/First.asi","Build/release/win64/First.ini","Build/release/win64/First/ui/icon.png","Other/Mods/sub/dist/Second.dll","Other/Mods/sub/dist/data/options.json","Extra/Plugins/wrapper/pack/Third.asi");
   var mapped=Unpack(deep,fixture,folder,Path.Combine(folder,"Second.dll"));
   Assert(mapped.Count==7&&mapped.Any(x=>x.Key==Path.Combine(folder,"First.asi"))&&mapped.Any(x=>x.Key==Path.Combine(folder,"First.ini"))&&mapped.Any(x=>x.Key==Path.Combine(folder,"First","ui","icon.png"))&&mapped.Any(x=>x.Key==Path.Combine(folder,"data","options.json"))&&mapped.Any(x=>x.Key==Path.Combine(fixture.Dir,"plugins","Third.asi")),"branch-specific wrappers with root artwork and nested data");
   void Refuse(string path,string message,string? expected=null){
    try{Unpack(path,fixture,folder,expected);throw new Exception("accepted "+path);}
    catch(InvalidDataException ex){Assert(ex.Message.Contains(message)&&!Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!,"extracted")),"preflight "+message);}
   }
   Refuse(MakeZip("unsafeShortcut","scripts/test.luau","scripts/test/bad.lnk"),"Unsafe script folder");
   Refuse(MakeZip("ambiguous","A/bin/Mod.asi","B/release/mod.ASI"),"Conflicting ZIP entries");
   Refuse(MakeZip("protected","A/mods/B/version.dll"),"Protected plugin");
   Refuse(MakeZip("reserved","ModStore/Release/Test.asi"),"Reserved location");
   Refuse(MakeZip("empty","A/data/config.ini"),"No ASI or DLL");
   Refuse(MakeZip("wrong","A/B/Other.asi"),"Other.asi",Path.Combine(folder,"Missing.asi"));
   var larp=fixture with {Family="Larp",Exe=@"bin\larp.exe"};
   var binMods=Unpack(MakeZip("binmods","Update/bin/mods/x64/Example.asi"),larp,folder);
   Assert(binMods.Single().Key==Path.Combine(fixture.Dir,"bin","mods","Example.asi"),"nested Larp destination");
   Assert(Unpack(MakeZip("loose","mods/a.asi","scripts/main.luau"),fixture,folder).Count==2,"loose script tree");
   Assert(!Protected("vise-more-tiles.asi")&&Protected("vise-luau.asi"),"VISE extensions");
   foreach(var (family,exe,suffix) in new[]{("VIctory","victory.exe",@"victory\mods"),("Darner","darner.exe",@"darner\mods"),("Tequila","tequila.exe","mods"),("VIctory","victory-amd.exe","mods")}){
    var runner=fixture with{Family=family,Exe=exe};
    Assert(runner.Native("").EndsWith(suffix)&&runner.Plugins==Path.Combine(fixture.Dir,"plugins"),exe);
   }
   foreach(var (zipName,suffix) in new[]{("EatMe-1.0.1",@"scripts\eatme.luau"),("LeonidaViva-2.1-Completo",@"plugins\LeonidaMotor.asi"),("Better-Preview-1.0.0",@".pack")}){
    var sampleZip=Path.Combine("obj",zipName+".zip");
    if(!File.Exists(sampleZip))continue;
    var copy=Path.Combine(Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(deep)!,zipName)).FullName,zipName+".zip");
    File.Copy(sampleZip,copy);
    var plan=Unpack(copy,larp,folder);
    Assert(plan.Any(x=>x.Key.EndsWith(suffix))&&plan.All(x=>!SkipTool(x.Key)&&x.Key.StartsWith(larp.Runner+"\\")),zipName);
    foreach(var binary in plan.Where(x=>Binary(x.Key)))Validate(binary.Source);
   }
   var dual=larp with {Dir=Directory.CreateDirectory(Path.Combine(dir.FullName,"dual")).FullName};
   Directory.CreateDirectory(dual.Runner);
   Directory.CreateDirectory(dual.Native(""));
   File.WriteAllText(Path.Combine(dual.Runner,"vise_core.dll"),"");
   File.WriteAllText(Path.Combine(dual.Dir,"mods","ViceHook.dll"),"");
   Assert(dual.ScriptDir(dual.Plugins)==Path.Combine(dual.Runner,"scripts")&&dual.ScriptDir(dual.Native(""))==Path.Combine(dual.Dir,"mods","scripts"),"dual hook Larp routing");
   var scriptPlan=Unpack(MakeZip("rhai","mods/RhaiHook/scripts/demo.rhai"),dual,dual.Native(""));
   Assert(scriptPlan.Single().Key==Path.Combine(dual.Dir,@"mods\RhaiHook\scripts\demo.rhai"),"RhaiHook scripts");
   var viseZip=MakeZip("vise-fixture","Release/packages/demo/scripts/main.luau");
   using(var z=ZipFile.Open(viseZip,ZipArchiveMode.Update)){
    using var writer=new StreamWriter(z.CreateEntry("Release/packages/demo/vise.mod.json").Open());
    writer.Write("""{"schema":"vise.mod.v1","id":"demo","entry":"scripts/main.luau","plugins":["plugins/demo.asi"]}""");
   }
   Refuse(viseZip,"Missing or protected VISE plugin");
   using(var z=ZipFile.Open(viseZip,ZipArchiveMode.Update))z.CreateEntry("Release/packages/demo/plugins/demo.asi");
   var demoParts=Unpack(viseZip,larp,folder);
   Assert(demoParts.Count==3&&demoParts.All(x=>x.Key.StartsWith(Path.Combine(fixture.Dir,"bin","packages","demo")+"\\")),"VISE package beside nested launcher");
   if(File.Exists("obj/atm.zip")){
    var atm=Path.Combine(Directory.CreateDirectory(Path.Combine(dir.FullName,"atm-test")).FullName,"atm.zip");
    File.Copy("obj/atm.zip",atm);
    Assert(Digest(atm)=="561F6A13486516B8FE35D1EBFED2D6DAFB121544388B217B14FCC1826729DAD4","Better ATMs 1.1.1 release checksum");
    Pump(FileHashAsync(atm));
    var packageParts=Unpack(atm,fixture,folder);
    Assert(packageParts.Count==15&&packageParts.Count(x=>Script(x.Key))==13&&packageParts.Count(x=>x.Plugin)==1,"Better ATMs manifest, ASI and scripts");
    foreach(var part in packageParts){var scan=FileHashAsync(part.Source);Pump(scan);part.Hash=scan.Result;if(part.Plugin)Validate(part.Source);}
    const string project="clock-worked/better-atms";
    window.CommitPackage(fixture,packageParts,project,"v1.1.1",null,()=>{});
    window.ReadLocal();
    var atmItem=window.installed.Single(x=>x.PackageId=="atm_mod");
    Assert(!atmItem.Enabled&&atmItem.Repo==project&&atmItem.Version=="1.1.1"&&File.Exists(Path.Combine(Path.GetDirectoryName(atmItem.PathName)!,"scripts","lib","atm_bank.luau")),"Better ATMs tracked disabled with intact script tree");
    var atmMatch=CompareArchive(fixture,atmItem,window.installed,atm,project,"v1.1.1","atm.zip",Digest(atm));
    Assert(atmMatch?.Files.Count(x=>x.State=="Matched")==15,"archived Better ATMs matches all disabled package files");
    Pump(window.TogglePackage(fixture,atmItem));window.ReadLocal();
    var activeAtm=window.installed.Single(x=>x.PackageId=="atm_mod");
    Assert(activeAtm.Enabled&&File.Exists(Path.Combine(fixture.Dir,"packages","atm_mod","plugins","atm-mod.asi")),"enable complete VISE directory");
    Pump(window.TogglePackage(fixture,activeAtm));window.ReadLocal();
    atmItem=window.installed.Single(x=>x.PackageId=="atm_mod");
    Assert(!atmItem.Enabled&&!Directory.Exists(Path.Combine(fixture.Dir,"packages","atm_mod")),"disable complete VISE directory");
    try{window.CommitPackage(fixture,packageParts,project,"v1.1.1",atmItem,()=>throw new IOException("test rollback"));throw new Exception("rollback missed");}catch(IOException e)when(e.Message=="test rollback"){}
    Assert(File.Exists(atmItem.PathName)&&!ArchivedPackages(fixture).Any(),"VISE update rollback restores old folder");
    ArchivePackage(fixture,VerifyPackage(fixture,atmItem),atmItem.PackageId);
    RestorePackage(fixture,ArchivedPackages(fixture).Single(),false);
    Assert(File.Exists(atmItem.PathName),"VISE Trash restore");
    window.CommitPackage(fixture,packageParts,project,"v1.1.1",atmItem,()=>{},true);
    Assert(File.Exists(atmItem.Key)&&!File.Exists(atmItem.PathName),"install VISE enabled at final approval");
    window.ReadLocal();
    Pump(window.TogglePackage(fixture,window.installed.Single(x=>x.PackageId=="atm_mod")));
   }
   var package=Path.Combine(dir.FullName,"multipart.zip");
   using(var archive=ZipFile.Open(package,ZipArchiveMode.Create)){
    void Add(string name,string content){using var writer=new StreamWriter(archive.CreateEntry("Demo-v1/"+name).Open());writer.Write(content);}
    var dll=Path.Combine(Environment.SystemDirectory,"version.dll");
    archive.CreateEntryFromFile(dll,"Demo-v1/mods/Package/bin/Racer.asi");
    archive.CreateEntryFromFile(dll,"Other/win64/plugins/Release/Extra.dll");
    Add("mods/Package/bin/Racer.ini","defaults");
    Add("mods/Racer/ui/theme.json","theme");
    Add("mods/Racer/shared.png","shared contents");
    Add("mods/Racer/existing.ini","replace?");
    Add("mods/common/settings.ini","shared");
    Add("README.md","docs");
   }
   var example=new FileInfo(Path.Combine(Environment.SystemDirectory,"version.dll"));
   Assert(ZipMatches(package,"Racer.asi",example.Length,Digest(example.FullName))&&!ZipMatches(package,"Racer.asi",example.Length,new string('0',64)),"exact ZIP plugin hash required");
   handler.bundle=File.ReadAllBytes(package);
   var asset=new Asset("multi.zip","https://github.com/demo/racer/releases/download/v1/multi.zip",handler.bundle.Length,"sha256:"+Digest(package));
   TestMirrors(window,dir.FullName,handler.bundle,Assert);
   Assert(Allowed(asset,"demo/racer"),"ZIP offered as an installable asset");
   const string labRepo="gitlab.com/team/demo";
   {
    var links=Enumerable.Range(1,20).Select(i=>$"[pack](/uploads/{i:D32}/Example-Pack{i:D2}-Cars.zip)").ToArray();
    using var doc=JsonDocument.Parse(JsonSerializer.Serialize(new{tag_name="v1",description=string.Join("\n",links)+" [bad](https://gitlab.com/-/project/999/uploads/key/x.zip)",assets=new{links=new[]{new{url="https://gitlab.com/team/demo/uploads/"+1.ToString("D32")+"/Example-Pack01-Cars.zip"}}}}));
    var release=LabRelease(labRepo,42,doc.RootElement);
    Assert(release.assets.Length==20&&PackGroup(release.assets,release.assets.Last()).Length==20&&release.assets.All(a=>Allowed(a,labRepo)),"20 GitLab packs, normalized duplicates and foreign project rejected");
    {
     var requests=new Dictionary<string,int>();
     int waited=0;
     var retry=new PackTransfer("19/20",default,_=>{},_=>{}){Delay=(delay,ct)=>{waited+=(int)delay.TotalSeconds;return Task.CompletedTask;}};
     var blocked=((LabAsset)release.assets[18]).Link.AbsoluteUri;
     handler.simulate=url=>{
      int count=requests[url]=requests.GetValueOrDefault(url)+1;
      if(url.StartsWith(blocked)&&count==1)return new HttpResponseMessage((System.Net.HttpStatusCode)429){Headers={RetryAfter=new(TimeSpan.FromSeconds(45))}};
      if(url.EndsWith(".sha256"))return new HttpResponseMessage{Content=new StringContent(Convert.ToHexString(SHA256.HashData(handler.bundle)))};
      return new HttpResponseMessage{Content=new ByteArrayContent(handler.bundle)};
     };
     foreach(LabAsset item in release.assets){
      var pack=item.Link.AbsoluteUri==blocked?item with{Checksum=new Uri(blocked+".sha256")}:item;
      Pump(Download(pack,Path.Combine(dir.FullName,item.name),retry));
     }
     Assert(waited==90&&requests.Count==21&&requests.Sum(x=>x.Value)==23&&requests[blocked]==2&&requests[blocked+".sha256"]==2,"429 on pack 19 and checksum retries each once and finishes all 20");
     var now=DateTimeOffset.UtcNow;
     using var dated=new HttpResponseMessage{Headers={Date=now,RetryAfter=new(now.AddSeconds(76))}};
     Assert(RetrySeconds(dated,0)==76,"HTTP date respects server clock");
     waited=0;
     handler.simulate=_=>new HttpResponseMessage((System.Net.HttpStatusCode)429);
     try{Pump(Download(release.assets[0],Path.Combine(dir.FullName,"limit.zip"),retry));throw new Exception("rate limit ignored");}
     catch(IOException ex){Assert(waited==225&&ex.Message.Contains("429"),"bounded exponential fallback when Retry-After missing");}
     using var stop=new CancellationTokenSource();
     try{Pump(Download(release.assets[0],Path.Combine(dir.FullName,"cancel.zip"),retry with{Token=stop.Token,Delay=(_,ct)=>{stop.Cancel();return Task.FromCanceled(ct);}}));throw new Exception("cancel ignored");}
     catch(OperationCanceledException){Assert(true,"cancel during pack cooldown");}
     handler.simulate=null;
    }
    {
     var multiRoot=Directory.CreateDirectory(Path.Combine(dir.FullName,"twenty-packs")).FullName;
     var multiProfile=new Profile("test",multiRoot,"Vodka Continued","vodka-continued.exe");
     using var packs=new PackSet();
     var zeros=new byte[1024*1024];
     for(int i=1;i<=20;i++){
      var pack=Path.Combine(multiRoot,$"Pack{i:00}-test.zip");
      using(var packZip=ZipFile.Open(pack,ZipArchiveMode.Create)){
       if(i==1)packZip.CreateEntry("scripts/demo.luau");
       using var body=packZip.CreateEntry($"mods/stream/demo/car{i}.zft",CompressionLevel.Fastest).Open();
       for(int n=0;n<108;n++)body.Write(zeros);
      }
      packs.Add(pack);
     }
     Assert(packs.Expanded>int.MaxValue&&packs.Files.Count==21,"20 packs indexed above 2 GiB");
     try{packs.Extract(multiRoot,multiProfile,multiProfile.Plugins,null,new CancellationToken(true));throw new Exception("cancel ignored");}catch(OperationCanceledException){}
     var largeLayout=packs.Extract(multiRoot,multiProfile,multiProfile.Plugins,null);
     Assert(largeLayout.Sum(x=>new FileInfo(x.Source).Length)==2160L*1024*1024&&!File.Exists(Path.Combine(multiRoot,"combined.zip")),"20 packs stream 2160 MiB directly to staging");
     try{packs.Add(Path.Combine(multiRoot,"Pack01-test.zip"));throw new Exception("duplicate accepted");}catch(InvalidDataException){Assert(true,"duplicate pack paths rejected");}
    }
    var packRoot=Environment.GetEnvironmentVariable("VF_PACK_FIXTURE");
    if(!string.IsNullOrEmpty(packRoot)){
     var packDir=Directory.CreateDirectory(Path.Combine(dir.FullName,"pack-real")).FullName;
     var testProfile22=new Profile("fixture",packDir,"Vodka Continued","vodka-continued.exe");
     using var packs22=new PackSet();
     foreach(var suffix in new[]{"01-Core-Audio-Studio","02-Cars-2x"})packs22.Add(Path.Combine(packRoot,"ViceCustomImports-v1.5.0-Pack"+suffix+".zip"));
     var layout=packs22.Extract(packDir,testProfile22,testProfile22.Plugins,null);
     Assert(layout.Count(x=>x.Key.EndsWith(".zft"))==6&&layout.Any(x=>x.Key==Path.Combine(packDir,@"mods\stream\vice-custom-imports\thrax.zft"))&&layout.Any(x=>x.Plugin&&x.Key.EndsWith("vice_custom_imports.luau")),"Vice Custom Imports core and six car assets");
     var mockInstall=new Manager{profile=testProfile22,cfg=new()};
     foreach(var part in layout)part.Hash=Digest(part.Source);
     mockInstall.Plan(layout,labRepo,null);
     mockInstall.Commit(layout,labRepo,"1.5.0",()=>{});
     Assert(layout.All(x=>File.Exists(x.Dest)&&Digest(x.Dest)==x.Hash)&&mockInstall.cfg.Resources.Count(r=>r.Path.EndsWith(".zft")&&r.Owners.Count>0)==6,"real core and cars installed and tracked in temporary profile");
     var altRunner=new Profile("demo",Path.Combine(packDir,"other"),"Larp",@"bin\larp.exe");
     Directory.CreateDirectory(altRunner.Plugins);
     var otherLayout=ArchiveLayout(new(packs22.Files,Paths),altRunner,altRunner.Plugins,Path.Combine(packDir,"stage-alt"),null,true);
     Assert(otherLayout.Any(x=>x.Key==Path.Combine(altRunner.Runner,@"scripts\vice_custom_imports.luau"))&&otherLayout.Count(x=>x.Key.EndsWith(".zft"))==6,"pack layout follows non-Vodka runner");
    }
   }
   window.catalog.Add(new Item{Repo=labRepo});
   var labTask=window.Latest(labRepo);Pump(labTask);
   var lab=(LabAsset)labTask.Result.assets.Single();
   Assert(lab.name=="multi.zip"&&lab.Checksum!=null&&Allowed(lab,labRepo)&&!Allowed(lab,"gitlab.com/team/other"),"GitLab project, package, checksum and origin checks");
   Pump(window.WithDownload(lab,(path,hash)=>{
    Assert(hash==Digest(package)&&Unpack(path,fixture,folder).Count==7,"GitLab ZIP checksum, hash and extraction");
    return Task.CompletedTask;
   }));
   var rejected=false;
   try{Pump(window.WithDownload(lab with {Checksum=new Uri(lab.Link.AbsoluteUri+".bad")},(_,_)=>Task.CompletedTask));}
   catch(InvalidDataException ex){rejected=ex.Message.Contains("checksum mismatch");}
   Assert(rejected,"invalid GitLab checksum blocked");
   string work="";
   foreach(bool fail in new[]{false,true}){
    try{
     Pump(window.WithDownload(asset,(path,hash)=>{
      work=Path.GetDirectoryName(path)!;
      Assert(Unpack(path,fixture,folder).Count==7,"redirected ZIP download and integrity check");
      if(fail)throw new IOException("test failure");
      return Task.CompletedTask;
     }));
    }catch(IOException ex)when(ex.Message=="test failure"){}
    Assert(!Directory.Exists(work),"temporary files removed after "+(fail?"failure":"success"));
   }
   var original=Path.Combine(folder,"Racer","existing.ini");Directory.CreateDirectory(Path.GetDirectoryName(original)!);File.WriteAllText(original,"keep mine");
   var shared=Path.Combine(folder,"Racer","shared.png");
   var stage=Path.Combine(dir.FullName,"extracted");
   Pump(FileHashAsync(package));
   var parts=Unpack(package,fixture,folder);
   Assert(parts.Count==7&&parts.Count(x=>x.Plugin)==2,"multi-binary ZIP with wrapper, mods and plugins");
   foreach(var part in parts){var scan=FileHashAsync(part.Source);Pump(scan);part.Hash=scan.Result;if(part.Plugin)Validate(part.Source);}
   window.Plan(parts,"demo/racer",null);
   try{window.Commit(parts,"demo/racer","1",()=>throw new IOException("injected save failure"));throw new Exception("failure missed");}catch(IOException){}
   Assert(!File.Exists(shared)&&!File.Exists(Path.Combine(folder,"Racer.asi.disabled"))&&File.ReadAllText(original)=="keep mine","rollback and preserve pre-existing config");
   window.Commit(parts,"demo/racer","1",()=>{});window.ReadLocal();
   var racer=window.installed.Single(x=>x.Name=="Racer.asi");
   Assert(!racer.Enabled&&window.installed.Any(x=>x.Name=="Extra.dll"&&!x.Enabled)&&File.ReadAllText(original)=="keep mine","two plugin locations and settings preservation");
   var second=new Part(parts.Single(x=>x.Key==shared).Source,shared,false){Hash=Digest(shared)};
   var secondPlugin=new Part(racer.PathName,Path.Combine(folder,"Second.asi"),true){Hash=Digest(racer.PathName)};
   window.Plan([second,secondPlugin],"demo/second",null);window.Commit([second,secondPlugin],"demo/second","1",()=>{});
   var own=window.Exclusive(fixture,racer);
   Assert(own.Count==2&&!own.Contains(original)&&!own.Contains(shared),"exclude cross-package shared and pre-existing files");
   var settings=Path.Combine(folder,"Racer.ini");File.WriteAllText(settings,"edited");
   window.TrashGroup(fixture,racer,VerifyPlugin(fixture,racer),own,()=>{});
   var trash=Deleted(fixture).Single(x=>x.Name==racer.Name);
   Assert(!File.Exists(settings)&&!Directory.Exists(Path.Combine(folder,"Racer","ui"))&&File.Exists(shared)&&File.Exists(original),"only private files and empty owned directories removed");
   File.WriteAllText(settings,"new");
   try{window.RecoverGroup(fixture,trash,false,()=>{});throw new Exception("conflict missed");}catch(IOException){}
   Assert(File.ReadAllText(settings)=="new"&&!File.Exists(racer.PathName),"restore refuses replacement");
   File.Delete(settings);window.RecoverGroup(fixture,trash,false,()=>{});
   Assert(File.ReadAllText(settings)=="edited"&&File.Exists(racer.PathName)&&File.Exists(shared),"restore config and disabled plugin");
   var direct=new Part(racer.PathName,Path.Combine(folder,"Approved.asi"),true){Hash=Digest(racer.PathName)};
   window.Plan([direct],"demo/approved",null);ActivateNew([direct],true);
   window.Commit([direct],"demo/approved","1",()=>{});
   Assert(File.Exists(direct.Key)&&!File.Exists(direct.Key+".disabled"),"enabled managed install writes active file");
   var matchProfile=fixture with{Dir=Directory.CreateDirectory(Path.Combine(dir.FullName,"comparison")).FullName};
   var compareMods=Directory.CreateDirectory(Path.Combine(matchProfile.Dir,"mods")).FullName;
   var localEntry=Path.Combine(compareMods,"Racer.asi.disabled");
   File.Copy(example.FullName,localEntry);
   var localIni=Path.Combine(compareMods,"Racer.ini");
   File.WriteAllText(localIni,"defaults");
   var changedIni=Path.Combine(Directory.CreateDirectory(Path.Combine(compareMods,"Racer")).FullName,"existing.ini");
   File.WriteAllText(changedIni,"my settings");
   window.cfg=new();window.profile=matchProfile;window.ReadLocal();
   var manual=window.installed.Single();manual.Version="1";
   var candidateRow=new Item{Repo="aviary:racer",AvId="racer",Name="Racer",Live=true};
   var archiveFile=new RegistryAsset("racer","multi.zip",asset.browser_download_url,asset.size,Digest(package));
   var history=new RegistryEntry(candidateRow,new ReleaseData("v2","",[])){Archives=[new ReleaseData("v1","",[archiveFile])]};
   window.catalog=[candidateRow];window.verified=[history];window.cached=false;window.freshUntil=DateTime.UtcNow.AddHours(1);
   var installedFixture=Environment.GetEnvironmentVariable("VICEFORGE_TEST_RUNNER");
   var hustlingZip=Path.GetFullPath("obj/hustling-test.zip");
   if(File.Exists(hustlingZip)){
    var copy15=Path.Combine(Directory.CreateDirectory(Path.Combine(dir.FullName,"vice-update")).FullName,"bundle.zip");
    File.Copy(hustlingZip,copy15);
    var runner15=new Profile("Vodka Continued",dir.FullName,"Vodka Continued","vodka-continued.exe");
    var plan15=Unpack(copy15,runner15,runner15.Plugins,Path.Combine(runner15.Runner,"scripts","drug_cook.luau"),true);
    Assert(plan15.Count==55&&plan15.Count(x=>x.Plugin)==14&&!plan15.Any(x=>Paths.Equals(Path.GetFileName(x.Source),"ViseLoader.dll")),"ViceHustling managed update extracts 55 runtime files and 14 entries without loader utility");
    var original103=new Profile("Original",Path.Combine(dir.FullName,"original-layout"),"Vodka","vodka.exe");
    var files103=new List<ComparedFile>();
    foreach(var part in plan15){
     var dest=Path.Combine(original103.Runner,Path.GetRelativePath(runner15.Runner,part.Key));
     if(!Within(original103.Runner,dest))throw new Exception("Unexpected test path");
     Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
     File.Copy(part.Source,dest);
     files103.Add(new(dest,Digest(dest),"Matched",part.Plugin));
    }
    var primary103=files103.Single(f=>f.Entry&&Binary(f.Key));
    var legacy=new Manager{cfg=new(),profile=original103};
    legacy.cfg.Comparisons.Add(new(primary103.Key,"aviary:vicehustling","1.7.1","bundle.zip",Digest(copy15),files103));
    legacy.cfg.Data[primary103.Key]=new("Sylvester404/VICEHUSTLING","1.7.1",primary103.Hash);
    var before103=JsonSerializer.Serialize(legacy.cfg);
    legacy.ReadLocal(false);legacy.Display();
    var row103=legacy.Rows.Items.Cast<Item>().Single();
    Assert(legacy.Members(row103).Count==14&&row103.DisplayName=="VICEHUSTLING"&&row103.Detail.Contains("14 components")&&legacy.LibrarySummary().Contains("1 active"),"original Vodka / one stored ZIP record recovers all 14 ViceHustling entries");
    legacy.SwitchComponents(legacy,new());Assert(legacy.Rows.Items.Count==14,"expand recovered ViceHustling group");
    legacy.SwitchComponents(legacy,new());Assert(legacy.Rows.Items.Count==1,"collapse recovered ViceHustling group");
    foreach(var i in legacy.installed)i.Update="Update 2.0";
    Assert(legacy.UpdateQueue().Count==1&&legacy.CurrentShare().Count()==1&&legacy.CaptureList(original103,"test",default).Mods.Count==1,"one update, share and saved list entry per recovered bundle");
    Assert(before103==JsonSerializer.Serialize(legacy.cfg),"recovery adds no permanent claims or confirmations");
    legacy.Close();
   }
   {
    var bundles=new Manager{cfg=new()};
    foreach(var (exe,family) in Profile.Runners){
     var p103=new Profile(family,Path.Combine(dir.FullName,"bundle-"+exe),family,family=="Larp"?Path.Combine("bin",exe):exe);
     bundles.profile=p103;
     var a103=Path.Combine(p103.Plugins,"z-example.asi");
     var b103=Path.Combine(p103.Runner,"scripts","companion.luau");
     Directory.CreateDirectory(p103.Plugins);Directory.CreateDirectory(Path.GetDirectoryName(b103)!);
     File.WriteAllText(a103,"anchor");File.WriteAllText(b103,"script");
     var entry103=new ComparedFile(a103,Digest(a103),"Matched",true);
     var peer103=new ComparedFile(b103,Digest(b103),"Matched",true);
     bundles.cfg.Data[a103]=new("demo/group","1.0",entry103.Hash);
     var match103=new ArchiveMatch(a103,"demo/group","v1.0","example.zip","archive",[entry103,peer103]);
     bundles.cfg.Comparisons.Add(match103);
     bundles.ReadLocal(false);
     var group103=bundles.VisibleMods().Single();
     Assert(bundles.Members(group103).Count==2&&group103.Repo=="demo/group"&&group103.Version=="1.0","single-anchor archive recovery / "+exe);
     if(exe!="vodka.exe")continue;
     File.WriteAllText(b103,"edited");bundles.ReadLocal(false);
     Assert(bundles.VisibleMods().Count()==2,"changed companion stays separate");
     File.WriteAllText(b103,"script");
     bundles.cfg.Resources.Add(new(b103,peer103.Hash,true,["other"]));bundles.ReadLocal(false);
     Assert(bundles.VisibleMods().Count()==2,"shared companion stays separate");bundles.cfg.Resources.Clear();
     bundles.cfg.Comparisons.Add(match103 with{Digest="other"});bundles.ReadLocal(false);
     Assert(bundles.VisibleMods().Count()==2,"competing archive claims kept separate");bundles.cfg.Comparisons.RemoveAt(bundles.cfg.Comparisons.Count-1);
     File.Move(b103,b103+".disabled");bundles.ReadLocal(false);
     Assert(bundles.VisibleMods().Count()==2,"mixed recovered states stay visible");
     File.Move(a103,a103+".disabled");bundles.ReadLocal(false);
     Assert(!bundles.VisibleMods().Single().Enabled,"recover disabled bundle after refresh");
    }
    bundles.Close();
   }
   if(!string.IsNullOrEmpty(installedFixture)&&File.Exists(hustlingZip)){
    var testWindow=new Manager{promptVT=false,cfg=new(),profile=new("Vodka Continued",installedFixture,"Vodka Continued","vodka-continued.exe")};
    var realBundle=File.ReadAllBytes(hustlingZip);
    var testAsset=new RegistryAsset("racer","multi.zip",asset.browser_download_url,realBundle.Length,Digest(hustlingZip));
    testWindow.catalog=[candidateRow];testWindow.cached=false;testWindow.freshUntil=DateTime.UtcNow.AddHours(1);
    testWindow.verified=[new RegistryEntry(candidateRow,new ReleaseData("1.7.1","",[testAsset]))];
    testWindow.ReadLocal();
    testWindow.installed.RemoveAll(i=>!i.Name.StartsWith("drug_")&&i.Name!="drug-inv.asi");
    foreach(var i in testWindow.installed)i.Repo=candidateRow.Repo;
    handler.bundle=realBundle;
    try{
     Pump(testWindow.CompareInstalled(true,()=>{}));
     Console.WriteLine(testWindow.Log.Text.Split('\n').TakeLast(4).Aggregate("",(a,b)=>a+b));
     Assert(testWindow.cfg.Comparisons.Count==14&&testWindow.cfg.Comparisons.All(m=>m.Files.Count==55&&m.Files.All(f=>f.State=="Matched"))&&testWindow.Log.Text.Contains("1 mod matched in 14 comparisons"),"Vodka Continued ViceHustling 14 components, 55 matched files, one mod");
    }finally{handler.bundle=File.ReadAllBytes(package);testWindow.Close();}
   }
   var beforeFiles=Snapshot(matchProfile);
   Pump(window.CompareInstalled(true,()=>{}));
   var record=window.cfg.Comparisons.Single();
   Assert(record.Tag=="v1"&&record.Files.Count(f=>f.State=="Matched")==2&&record.Files.Count(f=>f.State=="Missing")==4&&record.Files.Single(f=>f.Key==changedIni).State=="Changed","older aVIary ZIP with disabled plugin, edited settings and missing files");
   Assert(beforeFiles.OrderBy(x=>x.Key).SequenceEqual(Snapshot(matchProfile).OrderBy(x=>x.Key)),"ZIP comparison leaves game files unchanged");
   manual=window.installed.Single();
   Assert(window.Exclusive(matchProfile,manual).SequenceEqual(new[]{localIni}),"recover optional exact private companion");
   File.WriteAllText(localIni,"edited later");
   Assert(window.Exclusive(matchProfile,manual).Count==0,"post-comparison changes protected");
   File.WriteAllText(localIni,"defaults");
   window.cfg.Comparisons.Add(record with{Key="other-owner"});
   Assert(window.Exclusive(matchProfile,manual).Count==0,"cross-archive shared path excluded");
   window.cfg=new Config();window.verified.Clear();window.catalog=[new Item{Name="Racer",Repo="demo/racer",Live=true}];
   window.ReadLocal();
   Pump(window.CompareInstalled(true,()=>{}));
   Assert(window.cfg.Comparisons.Single().Repo=="demo/racer"&&window.cfg.Comparisons.Single().Tag=="v1"&&window.cfg.Data[manual.Key].Version=="","Portwatch release history tracks partial matches without inventing a version");
   {
    var extraEntry=window.cfg.Comparisons.Single().Files.Single(f=>f.Key.EndsWith("Extra.dll")).Key;
    Directory.CreateDirectory(Path.GetDirectoryName(extraEntry)!);
    File.Copy(example.FullName,extraEntry+".disabled");
    window.cfg.Data[extraEntry]=new("demo/racer","",Digest(localEntry));
    window.ReadLocal();
    window.Log.Clear();
    Pump(window.CompareInstalled(true,()=>{}));
    Assert(window.cfg.Comparisons.Count==2&&window.Log.Text.Contains("1 mod matched in 2 comparisons"),"two component comparisons count as one mod");
    File.Delete(extraEntry+".disabled");
    window.cfg.Data.Remove(extraEntry);window.ReadLocal();
   }
   File.WriteAllText(localEntry,"other build");
   Assert(CompareArchive(matchProfile,manual,window.installed,package,"demo/racer","v1","multi.zip",Digest(package))==null,"reject mismatched local entry");
   window.catalog=Enumerable.Range(1,160).Select(n=>new Item{Repo="demo/mod"+n,Name="Demo "+n,Live=true}).ToList();
   window.View(true);window.Filter.Text="Demo";window.Rows.SelectedIndex=95;
   window.Body.Measure(new Size(1170,650));window.Body.Arrange(new Rect(0,0,1170,650));window.Body.UpdateLayout();
   var viewport=ListScroll(window.Rows)!;
   viewport.ScrollToVerticalOffset(83);window.Rows.UpdateLayout();
   var previous=viewport.VerticalOffset;var source=window.Rows.ItemsSource;
   window.RefreshAfterInstall();
   Assert(previous>0&&window.online&&window.Filter.Text=="Demo"&&window.Rows.SelectedIndex==95&&source==window.Rows.ItemsSource&&viewport.VerticalOffset==previous,"installation preserves Discover scroll, selection and query");
   window.RefreshCatalogRows();window.Rows.UpdateLayout();
   Assert(window.Filter.Text=="Demo"&&window.Rows.SelectedIndex==95&&viewport.VerticalOffset==previous,"catalog refresh preserves Discover scroll");
   window.View(false);
   var tracked=fixture with{Dir=Directory.CreateDirectory(Path.Combine(dir.FullName,"track")).FullName};
   var homeMods=Directory.CreateDirectory(Path.Combine(tracked.Runner,"mods")).FullName;
   window.profile=tracked;window.cfg=new();window.catalog.Clear();window.verified.Clear();
   var primary=Path.Combine(homeMods,"Rain.asi");
   var exclusive=Path.Combine(homeMods,"Rain.ini");
   var priorFile=Path.Combine(homeMods,"Rain-old.ini");
   var dependency=Path.Combine(homeMods,"ViceHook.dll");
   File.WriteAllText(priorFile,"original");
   File.WriteAllText(dependency,"loader");
   var beforeSetup=Snapshot(tracked);
   File.WriteAllText(priorFile,"changed");
   File.WriteAllText(primary,"binary");
   File.WriteAllText(exclusive,"config");
   var complete=Snapshot(tracked);
   var payload=complete.Select(kv=>PayloadId(kv.Key,kv.Value)).ToHashSet(Paths);
   var changes=Difference(beforeSetup,complete,payload);
   Assert(changes.Count(x=>x.Change=="Added")==2&&changes.Single(x=>x.Path==priorFile).Change=="Changed"&&changes.Single(x=>x.Path==dependency).Change=="Already present","setup inventory distinguishes additions and replacements");
   window.ReadLocal();
   window.RecordSetup(tracked,new(tracked.Runner,"dev/rain","v1","install.bat",DateTime.UtcNow,0,changes),payload,"dev/rain",()=>{});
   window.cfg=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(window.cfg))!;
   window.ReadLocal();
   var rain=window.installed.Single(x=>x.Key==primary);
   Assert(rain.Repo=="dev/rain"&&rain.Version=="v1"&&rain.Enabled&&window.installed.Single(x=>x.Key==dependency).Core,"external entry source and protection survive restart");
   Assert(window.Exclusive(tracked,rain).SequenceEqual(new[]{exclusive}),"external cleanup excludes pre-existing files");
   File.WriteAllText(exclusive,"personal");
   Assert(window.Exclusive(tracked,rain).Count==0,"external modified settings preserved");
   File.WriteAllText(exclusive,"config");
   var secondLog=Difference(complete,complete,payload);
   window.RecordSetup(tracked,new(tracked.Runner,"dev/another","1","setup.exe",DateTime.UtcNow,0,secondLog),payload,"dev/another",()=>{});
   Assert(window.Exclusive(tracked,rain).Count==0,"shared installer companions retained");
   try{window.GuardShared(rain);throw new Exception("shared guard failed");}catch(IOException){Assert(File.Exists(primary),"shared external plugin protected");}
   var loosePath=Path.Combine(homeMods,"ClearSkies.asi");File.WriteAllText(loosePath,"manual");
   window.ReadLocal();
   var listing=new Item{Live=true,Name="Clear Skies",Repo="dev/clearskies"};
   var looseMod=window.installed.Single(x=>x.Key==loosePath);
   Assert(UniqueListing(looseMod,[listing,new Item{Live=true,Name="Clear Skies",Repo="other/sky"}])==null,"ambiguous links stay unresolved");
   window.catalog=[listing];
   Pump(window.AutoLink(false,()=>{}));
   Assert(window.cfg.Data[loosePath].Inferred&&window.cfg.Data[loosePath].Repo==listing.Repo&&window.cfg.Data[loosePath].Version=="","automatic name link does not invent a version");
   window.verified=[new RegistryEntry(new Item{Repo="aviary:clear"},new ReleaseData("v2","",[])){Previous=[(Digest(loosePath),"v2")]}];
   Pump(window.AutoLink(false,()=>{}));
   Assert(!window.cfg.Data[loosePath].Inferred&&window.cfg.Data[loosePath].Version=="v2","verified hash supersedes a name match");
   bool sawPackageReport=false;
   void ClickDialog(string caption){
    window.Dispatcher.InvokeAsync(()=>{
     var dialog=window.OwnedWindows.Cast<Window>().First(w=>w.IsVisible);
     var controls=((Panel)((DockPanel)dialog.Content).Children[1]).Children.OfType<Panel>().SelectMany(panel=>panel.Children.OfType<Button>());
     sawPackageReport=controls.Any(b=>(string)b.Content=="View package report"&&b.IsVisible&&b.IsEnabled);
     var action=controls.SingleOrDefault(b=>(string)b.Content==caption);
     if(action==null||!action.IsVisible||!action.IsEnabled){dialog.Close();return;}
     action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   }
   var demoLauncher=new LauncherUpdate("v2.0.0",100,"");
   window.checkingLauncher=true;
   Assert(!window.CanOpenHistory(),"launcher update result prevents opening a second history dialog");
   window.checkingLauncher=false;
   Assert(window.CanOpenHistory(),"release history reopens after the check");
   ClickDialog("Later");
   Assert(!window.OfferLauncherUpdate(demoLauncher),"launcher update can be deferred");
   ClickDialog("Download & restart");
   Assert(window.OfferLauncherUpdate(demoLauncher),"launcher update confirmation accepts download and restart");
   var published27=new Asset("runner.zip","https://example.com/runner.zip",123,"sha256:"+sha);
   Assert(PackageHash(published27)==sha&&PackageHash(published27 with{digest="sha256:bad"})==null,"direct runner reports require a full SHA-256");
   ClickDialog("Download & check VirusTotal");
   Assert(window.ReviewDownload("Review only",published27 with{digest=null},true)&&!sawPackageReport,"hashless runner has an explicit VirusTotal download action");
   ClickDialog("Cancel");
   Assert(!window.ReviewDownload("Review",published27,false)&&sawPackageReport,"runner report available before download and cancellation");
   var scanned23=window.WithProgress("Scanning test folder",(token,progress)=>{
    progress.Report(("Reading test entries",null));
    return Directory.EnumerateFileSystemEntries(dir.FullName).Count();
   });
   Assert(scanned23>0,"progress dialog returns background scan result");
   var rows23=Enumerable.Range(0,100000).Select(i=>"Folder / item "+i).ToArray();
   bool virtualized23=false;
   window.Dispatcher.InvokeAsync(()=>{
    var dialog=window.OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
    var body=(DockPanel)((DockPanel)dialog.Content).Children[1];
    var list23=body.Children.OfType<ListBox>().Single();
    virtualized23=list23.Items.Count==100000&&list23.ItemContainerGenerator.ContainerFromIndex(0)!=null&&list23.ItemContainerGenerator.ContainerFromIndex(99999)==null;
    dialog.Close();
   },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   Assert(!window.Preview("Remove folder?","Preview",rows23,"Remove entire folder",false,out _),"large removal preview cancels");
   Assert(virtualized23,"100,000 preview rows render only visible items");
   window.promptVT=true;
   ClickDialog("Continue with unverified files");
   var unverified=window.CheckBatch([("release.zip",sha),("a.dll",sha),("b.asi",new string('B',64))]);
   Pump(unverified);
   Assert(unverified.Result&&window.lastBatch.Count==2&&window.lastBatch.All(r=>r.Result.Flags==null),"mod review groups identical hashes and retains different files");
   ClickDialog("Accept risk and continue");
   Assert(!window.BatchWindow(window,[new("low",sha,new(2,"two")),new("high",sha,new(3,"three"))],true),"3 flags require explicit acknowledgment");
   {
    string fixturePath28=Path.Combine(Environment.SystemDirectory,"notepad.exe");
    var fixtureHash=Digest(fixturePath28);
    var unique=UniqueChecks([("alias",fixtureHash.ToLowerInvariant()),(fixturePath28,fixtureHash),("alias",sha)]);
    Assert(unique.Length==2&&unique[0].Name==fixturePath28&&unique[1].Hash==sha,"hash grouping preserves a usable path, ignores case and keeps same-name distinct files");
    var native28=Sources.Single(s=>s.Name=="Suspect Native");
    var bytes28=File.ReadAllBytes(fixturePath28);
    var file28=new Asset("Suspect-Native-3.2.2.exe",native28.Site+"/releases/download/v3.2.2/Suspect-Native-3.2.2.exe",bytes28.Length,"sha256:"+fixtureHash);
    void RunnerTest(string outcome){
     var dialogs=new HashSet<string>();int downloads=0;int requests28=0;
     handler.simulate=_=>{downloads++;Thread.Sleep(outcome=="cancel"?350:80);return new HttpResponseMessage(outcome=="failure"?System.Net.HttpStatusCode.NotFound:System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(bytes28)};};
     bool proceed=outcome is "success" or "unknown" or "update";
     Profile? existing=null;
     if(outcome=="update"){
      var oldRoot=Directory.CreateDirectory(Path.Combine(dir.FullName,"existing-native")).FullName;
      existing=new Profile("Existing",oldRoot,"Suspect Native","suspect-native.exe");
      File.WriteAllText(LaunchTarget(existing),"previous");
     }
     bool reachedInstall=false,missingButton=false;
     window.vtCache.Remove(fixtureHash);
     using var fake28=new HttpClient(new TestServer{simulate=_=>{requests28++;return outcome is "success" or "update"
      ?new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(clean.Replace(sha,fixtureHash))}
      :new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);}});
     window.agentCredential="vtai_fixture";window.testVt=fake28;
     var poll=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)};
     var seen=new HashSet<Window>();
     poll.Tick+=(_,_)=>{
      var dialog=window.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible);
      if(dialog==null||!seen.Add(dialog))return;
      dialogs.Add(dialog.Title);
      string? caption=dialog.Title switch{
       "Runner / VirusTotal review"=>"Download & check VirusTotal",
       "VirusTotal results" when outcome is "success" or "update"=>"Continue to installation review",
       "VirusTotal results" when outcome is "unknown" or "cancelFolder"=>"Continue with unverified files",
       "VirusTotal results"=>"Cancel",
       "Choose the parent folder for Suspect Native"=>outcome=="cancelFolder"?"Cancel":"Use folder",
       "Confirm runner installation"=>"Cancel",
       "Runner operation stopped"=>"OK",
       "VirusTotal review / Suspect Native" when outcome=="cancel"=>"Cancel",
       _=>null
      };
      if(caption==null)return;
      var content28=((DockPanel)dialog.Content).Children[1];
      var body28=content28 is ScrollViewer scroll28?(Panel)scroll28.Content:(Panel)content28;
      if(dialog.Title.StartsWith("Choose the parent folder"))body28.Children.OfType<TextBox>().Single().Text=dir.FullName;
      var buttons28=body28.Children.OfType<Button>().Concat(body28.Children.OfType<Panel>().SelectMany(p=>p.Children.OfType<Button>())).ToArray();
      if(dialog.Title=="Confirm runner installation")reachedInstall=buttons28.Any(b=>Equals(b.Content,existing==null?"Install":"Update")&&b.IsEnabled)&&buttons28.Any(b=>Equals(b.Content,"VirusTotal results"));
      var action=buttons28.FirstOrDefault(b=>Equals(b.Content,caption)&&b.IsEnabled);
      if(action==null){missingButton=true;dialog.Close();return;}
      action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     };
     poll.Start();
     try{Pump(window.ReviewRunner(native28,"v3.2.2",file28,existing,true));}
     finally{poll.Stop();handler.simulate=null;window.testVt=null;window.agentCredential=null;}
     Assert(!missingButton&&dialogs.Contains("VirusTotal review / Suspect Native")&&dialogs.Contains("Confirm runner installation")==proceed,"runner progress and correct confirmation path / "+outcome);
     Assert(!Directory.Exists(Path.Combine(dir.FullName,"Suspect Native")),"cancel leaves runner destination untouched / "+outcome);
     if(proceed){
      Assert(reachedInstall&&dialogs.Contains("Choose the parent folder for Suspect Native")== (existing==null),"check first reaches correct install or update confirmation / "+outcome);
      if(existing!=null)Assert(File.ReadAllText(LaunchTarget(existing))=="previous","canceling update preserves the existing runner");
      Assert(downloads==1&&requests28==1&&window.lastBatch.Count==1&&window.lastBatch.Single().Hash==fixtureHash&&dialogs.Contains("VirusTotal results"),"runner download and staged copy produce one request and one result");
      Assert(!File.Exists(window.lastBatch.Single().FilePath),"runner temporary file cleaned after results close");
     }else if(outcome=="failure")Assert(requests28==0&&dialogs.Contains("Runner operation stopped")&&window.Log.Text.Contains("HTTP 404"),"runner download failure produces popup and log");
     else if(outcome=="cancelResults"||outcome=="cancelFolder")Assert(dialogs.Contains("VirusTotal results")&&dialogs.Contains("Choose the parent folder for Suspect Native")==(outcome=="cancelFolder")&&!File.Exists(window.lastBatch.Single().FilePath),"cancel discards staging / "+outcome);
     else Assert(!dialogs.Contains("VirusTotal results")&&!dialogs.Contains("VirusTotal check failed")&&requests28==0,"canceling download stops before reports");
    }
    RunnerTest("success");RunnerTest("unknown");RunnerTest("update");RunnerTest("cancelResults");RunnerTest("cancelFolder");RunnerTest("failure");RunnerTest("cancel");
   }
   var demoPacks=new[]{asset with{name="Demo-Pack01-Core-Audio.zip"},asset with{name="Demo-Pack02-Cars.zip"}};
   ClickDialog("Download selected");
   Assert(window.ChoosePacks(demoPacks,demoPacks[1]).Length==2,"optional car pack includes the core");
   foreach(var button in new[]{"Install and enable","Install disabled"}){
    ClickDialog(button);Assert(window.Preview("Review","Test",["demo"],"Install disabled",false,out var enabled,true)&&enabled==(button=="Install and enable"),"activation decision / "+button);
   }
   return 0;
  }catch(Exception ex){Console.WriteLine(ex);return 1;}
  finally{dir.Delete(true);}
 }
}





















