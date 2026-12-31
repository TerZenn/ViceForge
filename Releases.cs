using System.Net;
using System.Net.Http;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
partial class Manager{
 const string Feed="https://portwatch-vi.xyz/data/mods.json";
 static HttpClient Http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.All}){Timeout=TimeSpan.FromSeconds(25),MaxResponseContentBufferSize=32_000_000,DefaultRequestHeaders={{"User-Agent","ViceForge/"+AppVersion}}};
 static readonly Regex RepoId=new(@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_.-]{1,100}\z");
 static bool ValidRepo(string id)=>RepoId.IsMatch(id)&&!id.EndsWith("/.")&&!id.EndsWith("/..");
 static string? RepoValue(string raw,bool shorthand){
  string id=raw.Trim();
  if(Uri.TryCreate(id,UriKind.Absolute,out var u)){
   if(u.Scheme!="https"||u.Host!="github.com"||u.UserInfo!=""||!u.IsDefaultPort)return null;
   var parts=u.AbsolutePath.Trim('/').Split('/');
   if(parts.Length<2||(parts.Length>2&&parts[2]!="releases"))return null;
   id=parts[0]+"/"+parts[1];
  }else if(!shorthand)return null;
  id=Regex.Replace(id,@"\.git$","",RegexOptions.IgnoreCase);
  return ValidRepo(id)?id:null;
 }
 static List<Item> ParseFeed(string json){
  using var doc=JsonDocument.Parse(json.TrimStart('\uFEFF'));
  var found=new Dictionary<string,Item>(StringComparer.OrdinalIgnoreCase);
  string Field(JsonElement obj,params string[] names){
   if(obj.ValueKind==JsonValueKind.Object)foreach(var f in obj.EnumerateObject())
    if(f.Value.ValueKind==JsonValueKind.String&&names.Contains(f.Name,StringComparer.OrdinalIgnoreCase))return f.Value.GetString()??"";
   return "";
  }
  void Visit(JsonElement node,int depth,string? mapKey=null){
   if(depth>7)return;
   if(node.ValueKind==JsonValueKind.Array){foreach(var x in node.EnumerateArray())Visit(x,depth+1);return;}
   if(node.ValueKind!=JsonValueKind.Object)return;
   var host=Field(node,"host","forge","provider","platform");
   var listingId=Field(node,"id","slug");
   var title=Field(node,"name","title","displayName");
   var url=Field(node,"repoUrl","repo_url","repositoryUrl","repository_url","url","link");
   var project=Field(node,"repo","repository","github","fullName","full_name");
   if(listingId!=""||title!=""){
    if(project==""&&mapKey!=null&&ValidRepo(mapKey))project=mapKey;
    if(listingId=="")listingId="entry-"+found.Count;
    var item=Listing(node,listingId,title,host,url,project);
    found.TryAdd("id:"+listingId,item);
    return;
   }
   if(host!=""&&!host.Equals("github",StringComparison.OrdinalIgnoreCase))return;
   string? repo=null;
   foreach(var key in new[]{"github","github_repo","githubRepo","github_url","githubUrl","repo_url","repoUrl","repository_url","repositoryUrl","repository","repo","full_name","fullName","url","source","link"}){
    var raw=Field(node,key);
    if(raw=="")continue;
    repo=RepoValue(raw,key is "github" or "githubRepo" or "github_repo" or "repo" or "repository" or "full_name" or "fullName");
    if(repo!=null)break;
   }
   if(repo==null&&mapKey!=null&&depth<=3)repo=RepoValue(mapKey,true);
   if(repo!=null){
    var name=Field(node,"name","title","displayName");
    found.TryAdd(repo,new Item{Stats=Ranking.Read(node),Description=PortText(node),Art=CoverField(node),Hints=Targets(node),Repo=repo,Name=name.Length is >0 and <120?name:repo.Split('/')[1],Detail="github.com/"+repo,State="Portwatch"});
    return;
   }
   foreach(var prop in node.EnumerateObject()){
    if(Regex.IsMatch(prop.Name,@"^(releases?|assets?|dependencies|authors?|links|comments?|reports?|pending|rejected|unlisted|waiting|screenshots|images|testers|endorsements|builds|compatibility)$",RegexOptions.IgnoreCase))continue;
    Visit(prop.Value,depth+1,prop.Name);
   }
  }
  var root=doc.RootElement;
  if(root.ValueKind==JsonValueKind.Object&&root.TryGetProperty("mods",out var mods))root=mods;
  Visit(root,0);
  if(found.Count==0)throw new InvalidDataException("Portwatch returned JSON without mod entries.");
  return found.Values.OrderBy(i=>i.Name).ToList();
 }
 string Cache=Path.Combine(Path.GetDirectoryName(Settings)!,"portwatch.json");
  bool cached;
 DateTime freshUntil;
 static bool MatchMod(Item mod,Item row){
  string Clean(string input)=>Regex.Replace(input.ToLowerInvariant(),"[^a-z0-9]","");
  var name=Clean(mod.PackageId!=""?mod.PackageId:Paths.Equals(mod.Name,"main.lua")&&mod.Key!=""?Path.GetFileName(Path.GetDirectoryName(mod.Key))??"":Path.GetFileNameWithoutExtension(mod.Name));
  if(mod.PackageId!=""&&SearchKey(mod.Name)==SearchKey(row.Name)&&SearchKey(mod.Name).Length>=4)return true;
  if(name is "main" or "init" or "index" or "plugin" or "mod" or "loader" or "config")return false;
  return row.Plugins.Contains(mod.Name,Paths)||name.Length>=3&&(name==Clean(row.ListingId)||name==Clean(row.Alias)||name==Clean(row.AvId)||name==Clean(row.Name)||name==Clean(row.Repo.Split('/').Last()));
 }
 void Suggestions(){
  foreach(var mod in installed.Where(m=>!m.Core&&m.Repo=="")){
   mod.Update=catalog.Any(row=>MatchMod(mod,row))?"Possible match • link":"Unlinked";mod.Status();
  }
  
 }
 async Task Load(){
  Say("Fetching both catalogs");var avTask=ReadRegistry();catalog=[];registry.Clear();
  try{
   var json=await Http.GetStringAsync(Feed);
   var rows=await Task.Run(()=>ParseFeed(json));
   foreach(var x in rows)x.Live=true;images.Clear();catalog=rows;cached=false;freshUntil=DateTime.UtcNow.AddHours(2);
   try{
    Directory.CreateDirectory(Path.GetDirectoryName(Cache)!);
    await File.WriteAllTextAsync(Cache+".tmp",json);File.Move(Cache+".tmp",Cache,true);
   }catch(Exception e){Say("Cache write failed • "+e.Message);}
   Say($"Portwatch • {rows.Count} listings loaded.");
  }catch(Exception ex){
   cached=true;
   Say("Portwatch feed failed • "+(ex is TaskCanceledException?"Timed out":ex.Message));
   try{if(File.Exists(Cache)&&new FileInfo(Cache).Length<32000000)catalog=ParseFeed(await File.ReadAllTextAsync(Cache));}catch{Say("Portwatch cache unavailable.");}
   foreach(var row in catalog)row.State="Cached";
   if(catalog.Count>0)Say("Offline catalog • "+File.GetLastWriteTime(Cache)+" • downloads require a live listing.");
   else Say("No cached catalog yet. Previously linked mods can still check GitHub.");
  }
  var entries=await avTask;
  verified=entries.Where(e=>e.Row.Live).ToList();
  foreach(var e in verified)registry.Add(e.Row.Repo,e.Release);
  catalog=Merge(catalog,entries);cached=!catalog.Any(x=>x.Live);
  freshUntil=DateTime.UtcNow.AddHours(2);
  Say($"Discover Mods / {catalog.Count(Discoverable)} rows, {entries.Count} aVIary listings");
  if(autoReady&&linking==null)await AutoLink(false);
  Describe();Suggestions();RefreshCatalogRows();
 }
 async void Catalog(object s,RoutedEventArgs e)=>await Run(Load);
 async void Link(object s,RoutedEventArgs e)=>await Run(async()=>{
  var it=Pick();if(it.Core)throw new Exception("Protected component.");
  linking=it;View(true);if(cached||DateTime.UtcNow>=freshUntil)await Load();
 });
 async void Pair(object s,RoutedEventArgs e)=>await Run(async()=>{
  var it=linking??throw new Exception("Choose an installed mod and click Link to mod first.");
  if(!Pick().Live||DateTime.UtcNow>=freshUntil)throw new Exception("Refresh Discover Mods before linking a new mod.");var repo=Pick().Repo;if(!Supported(repo))throw new Exception("This host supports display only.");
  if(!Confirm($"Track {repo} for {it.Name}? Verify the creator and project name. This only changes tracking."))return;
  cfg.Data[it.Key]=new(repo,it.Version,it.Hash);Save();linking=null;ReadLocal();View(false);await Check(it.Key);
 });
 record Asset(string name,string browser_download_url,long size,string? digest);
 record ReleaseData(string tag_name,string? body,Asset[] assets){
  [System.Text.Json.Serialization.JsonIgnore] public Uri? PublisherImage{get;init;}
  public bool prerelease{get;init;}
  public bool draft{get;init;}
  public DateTimeOffset? published_at{get;init;}
 }
 async Task<ReleaseData> Published(string repo,bool previewsOnly){
  using var res=await FetchApi("https://api.github.com/repos/"+repo+"/releases?per_page=100");
  RequireSuccess(res);
  var rows=JsonSerializer.Deserialize<ReleaseData[]>(await res.Content.ReadAsStringAsync())!;
  return rows.Where(r=>!r.draft&&(!previewsOnly||r.prerelease)&&r.assets?.Any(a=>Allowed(a,repo))==true)
   .OrderByDescending(r=>r.published_at).FirstOrDefault()??throw new Exception("No supported published download for "+repo);
 }
 static bool Allowed(Asset a,string repo){
  if(a is RegistryAsset)return RegistryAllowed(a,repo);
  if(a is LabAsset lab)return lab.Project==repo&&GitLab(repo)&&LabUrl(new Uri(lab.browser_download_url),repo,lab.Id)&&LabName(lab.name);
  return a.size is >0 and <=1073741824&&Regex.IsMatch(a.name,@"^[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\.(zip|7z|dll|asi)$",RegexOptions.IgnoreCase)
   &&Uri.TryCreate(a.browser_download_url,UriKind.Absolute,out var uri)&&uri.AbsoluteUri.StartsWith("https://github.com/"+repo+"/releases/download/",StringComparison.OrdinalIgnoreCase)&&uri.Segments.Last()==a.name;
 }
 async Task<ReleaseData> Latest(string repo,bool install=false){
  if((!Supported(repo))||(!installed.Any(i=>i.Repo==repo)&&!catalog.Any(i=>i.Repo==repo)))throw new Exception("Unknown repository.");
  if(repo.StartsWith("aviary:"))return registry.TryGetValue(repo,out var release)&&release.tag_name!=""?release:throw new Exception("No live aVIary release.");
  if(GitLab(repo))return await GitLabLatest(repo);
  if(IncludePreviews.IsChecked==true)return await Published(repo,false);
  using var response=await FetchApi("https://api.github.com/repos/"+repo+"/releases/latest");
  if(response.StatusCode==HttpStatusCode.NotFound)return await Published(repo,true);
  RequireSuccess(response);var json=await response.Content.ReadAsStringAsync();
  var r=JsonSerializer.Deserialize<ReleaseData>(json)!;
  if(install&&!r.assets.Any(a=>Allowed(a,repo)))return await Published(repo,true);
  Say(repo+" • "+r.tag_name+" • "+string.Join(", ",r.assets.Select(a=>a.name)));
  return r;
 }
 async void Release(object s,RoutedEventArgs e)=>await ReadOnlyAction(async()=>{
  var it=Pick();if(!Supported(it.Repo)){Say("Listing only • "+it.Detail);return;}var r=await Latest(it.Repo);it.State=(r.prerelease?"Prerelease ":"")+r.tag_name;Say((r.body??"No release notes.")[..Math.Min(1800,(r.body??"No release notes.").Length)]);
 });
 static string Compare(string a,string b){
  if(a=="")return "Latest "+b;
  a=a.TrimStart('v','V');b=b.TrimStart('v','V');
  if(a==b)return "Current";
  if(Version.TryParse(a,out var old)&&Version.TryParse(b,out var next))return next>old?"Update "+b:next==old?"Current":"Local newer";
  return "Compare "+b;
 }
 readonly Dictionary<string,ReleaseData> knownVersions=new(Paths);
 readonly Dictionary<string,(string Stamp,string Repo,string Version,string Status)> statuses=new(Paths);
 void RestoreUpdate(Item i){
  if(i.Repo=="")return;
  if(ViseCompanion(i)){i.Update="Bundled with VISE";i.Status();return;}
  if(statuses.TryGetValue(i.Key,out var prior)&&prior.Repo==i.Repo&&prior.Version==i.Version&&prior.Stamp==Stamp(i.PathName)){
   i.Update=prior.Status;i.Status();
  }
 }
 static string ReleaseStatus(Item i,ReleaseData r)=>Compare(i.Version,r.tag_name)+(r.prerelease?" (prerelease)":"");
 void ApplyReleaseVersions(){
  foreach(var item in installed.Where(i=>i.Update==""&&!ViseCompanion(i)))
   if(knownVersions.TryGetValue(item.Repo,out var release)){
    item.Update=ReleaseStatus(item,release);item.Status();
   }
 }
 async Task Check(string? key=null){
  if(installed.Any(i=>i.Repo.StartsWith("aviary:"))&&DateTime.UtcNow>=freshUntil)await Load();
  if(key!=null&&installed.FirstOrDefault(i=>Paths.Equals(i.Key,key)) is {} selected&&ViseCompanion(selected))
   key=UpdateTarget(selected)?.Key??key;
  foreach(var companion in installed.Where(ViseCompanion))RestoreUpdate(companion);
  var groups=installed.Where(x=>x.Repo!=""&&!ViseCompanion(x)&&(key==null||Paths.Equals(x.Key,key))).GroupBy(x=>x.Repo,Paths).ToList();
  foreach(var group in groups){
   ReleaseData? release=null;
   try{release=await Latest(group.Key);knownVersions[group.Key]=release;}
   catch(Exception ex){knownVersions.Remove(group.Key);Say("Release check / "+group.Key+" / "+ex.Message);}
   foreach(var i in group){
    try{
     var stamp=Stamp(i.PathName);
     i.Update=release==null?"Check failed":ReleaseStatus(i,release);
     if(release!=null&&i.Hash!=""&&!Paths.Equals(i.Hash,await Task.Run(()=>Digest(i.PathName))))i.Update="Modified / "+release.tag_name;
     statuses[i.Key]=(stamp,i.Repo,i.Version,i.Update);
    }catch(Exception ex){i.Update="Check failed";Say(i.Name+" / "+ex.Message);}
    i.Status();
   }
  }
  UpdateControls();
  Say($"Checked {groups.Count} linked sources. {UpdateQueue().Count} available for update.");
 }
 async void Updates(object s,RoutedEventArgs e)=>await Run(async()=>{
  if(installed.Any(NeedsLink)){
   if(cached||DateTime.UtcNow>=freshUntil)await Load();
   await AutoLink();
  }
  await CompareInstalled(false);
  await Check();if(catalog.Count>0)Suggestions();Say("Update check finished. Use Link to mod for unmatched files.");
 });
 async void Review(object s,RoutedEventArgs e)=>await Run(()=>ReviewOne(Pick()));
 async void Install(object s,RoutedEventArgs e)=>await Run(async()=>{
  if(linking!=null)throw new Exception("Use Link selected to track this file, or click Discover Mods to leave linking mode.");
  await Deploy(Pick().Repo,null);
 });
 bool Confirm(string text)=>Notice(this,text,"Vice Forge Launcher",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
 sealed record PackTransfer(string Number,CancellationToken Token,Action<string> Status,Action<string> Log){
  public Func<TimeSpan,CancellationToken,Task> Delay {get;init;}=Task.Delay;
 }
 static int RetrySeconds(HttpResponseMessage response,int attempt){
  var header=response.Headers.RetryAfter;
  var wait=header?.Delta??(header?.Date-(response.Headers.Date??DateTimeOffset.UtcNow));
  if(wait==null||wait.Value<=TimeSpan.Zero)return 15<<attempt;
  return (int)Math.Min(int.MaxValue,Math.Ceiling(wait.Value.TotalSeconds));
 }
 // Retry only before reading the body. An already downloaded ZIP stays intact
 // if the host rate-limits its separate checksum request.
 static async Task<HttpResponseMessage> AssetResponse(Uri url,CancellationTokenSource timeout,PackTransfer? pack){
  const int retries=4;
  for(int attempt=0;;attempt++){
   timeout.CancelAfter(TimeSpan.FromMinutes(5));
   var response=await FetchApi(url.AbsoluteUri,timeout.Token,true);
   if(pack==null||response.StatusCode!=HttpStatusCode.TooManyRequests)return response;
   int seconds;
   using(response)seconds=RetrySeconds(response,attempt);
   timeout.CancelAfter(Timeout.InfiniteTimeSpan);
   if(attempt>=retries||seconds>900)
    throw new IOException($"Pack {pack.Number} / {url.Host} is still rate limiting downloads (HTTP 429). Try again in {seconds:N0} seconds or later.");
   pack.Log($"Pack {pack.Number} / {url.Host} rate limit (HTTP 429). Retrying in {seconds}s ({attempt+1}/{retries}).");
   for(int left=seconds;left>0;left--){
    pack.Status($"Pack {pack.Number} / Rate limited. Retrying in {left}s ({attempt+1}/{retries}).");
    await pack.Delay(TimeSpan.FromSeconds(1),pack.Token);
   }
   pack.Status($"Retrying pack {pack.Number} / {attempt+1} of {retries}");
  }
 }
 static async Task Download(Asset asset,string path,PackTransfer? pack=null,CancellationToken token=default,Action<long>? transferred=null){
  if(asset is LabAsset lab){
   await DownloadLab(lab,path,pack:pack);
   return;
  }
  var url=new Uri(asset.browser_download_url);
  for(int k=0;k<4;k++){
   using var timeout=CancellationTokenSource.CreateLinkedTokenSource(pack?.Token??default,token);
   using var res=await AssetResponse(url,timeout,pack);
   if((int)res.StatusCode is >=300 and <400&&res.Headers.Location!=null){
    var next=new Uri(url,res.Headers.Location);
    if(!TrustedRedirect(asset,next))throw new InvalidDataException($"Blocked {asset.name} redirect from {url.Host} to {next.Host} (HTTP {(int)res.StatusCode}). Download host or release identity did not match.");
    url=next;
    continue;
   }
   RequireSuccess(res);
   using(var file=File.Open(path,FileMode.CreateNew,FileAccess.Write)){
    using var stream=await res.Content.ReadAsStreamAsync(timeout.Token);byte[] buf=new byte[81920];int n;
    while((n=await stream.ReadAsync(buf,timeout.Token))>0){if(file.Length+n>asset.size)throw new Exception("Unexpected download size.");await file.WriteAsync(buf.AsMemory(0,n),timeout.Token);transferred?.Invoke(file.Length);}
    if(file.Length!=asset.size)throw new Exception("Incomplete download.");
   }
   if(asset.digest!=null&&!asset.digest.Equals("sha256:"+await Task.Run(()=>Digest(path)),StringComparison.OrdinalIgnoreCase))throw new Exception("Release checksum mismatch.");
   return;
  }
  throw new Exception("Too many redirects.");
 }
 static void Validate(string file){
  if(Protected(Path.GetFileName(file))||Regex.IsMatch(Path.GetFileName(file),@"^(con|aux|nul|prn|com\d|lpt\d)\.",RegexOptions.IgnoreCase))throw new Exception("Reserved component name.");
  ValidateX64Dll(file);
 }
 static void ValidateX64Dll(string file){
  using var pe=new PEReader(File.OpenRead(file));
  if(!pe.PEHeaders.IsDll||pe.PEHeaders.CoffHeader.Machine!=Machine.Amd64)throw new Exception("Expected a Windows x64 plugin.");
 }
 static bool SourceZip(string name)=>Regex.IsMatch(name,@"(?:^|[._-])(?:source(?:[-_.]?code)?|src)(?:[._-].*)?\.(?:zip|7z)$",RegexOptions.IgnoreCase);
 static int AssetPriority(Profile p,string name){
  if(Regex.IsMatch(name,@"^VISE-Runner-Bundle-.+-windows-x64\.zip$",RegexOptions.IgnoreCase))return 10;
  if(name.StartsWith("Kerosene-",StringComparison.OrdinalIgnoreCase)){
   var suffix=p.Family is "VIctory" or "ReVIctory" or "Darner"?"-victory-darner.zip":"-larp.zip";
   return name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)?9:0;
  }
  if(name.Contains("-hotfix",StringComparison.OrdinalIgnoreCase))return 0;
  return name.Contains(p.Family,StringComparison.OrdinalIgnoreCase)?2:1;
 }
 async Task Deploy(string repo,Item? target,string? upgradingFrom=null,string? sharedVersion=null){
  if(!Supported(repo))throw new Exception("Automatic installation is unavailable for this host.");
  var p=Ready();if(cached||DateTime.UtcNow>=freshUntil)await Load();
  if(cached||!catalog.Any(i=>i.Live&&i.Tracks(repo)))throw new Exception("Download blocked. No current listing for "+repo);
  var r=await Latest(repo,true);
  if(sharedVersion!=null&&(sharedVersion==""||Compare(sharedVersion,r.tag_name)!="Current")&&
     !Confirm($"{repo}\nShared version / {(sharedVersion==""?"unknown":sharedVersion)}\nAvailable version / {r.tag_name}\nMatching versions may be required for multiplayer. Review this release anyway?"))return;
  if(upgradingFrom!=null&&!Compare(upgradingFrom,r.tag_name).StartsWith("Update "))throw new IOException("No newer release confirmed for "+repo);
  knownVersions[repo]=r;
  if(r.prerelease&&!Confirm($"Install prerelease {r.tag_name} from {repo}? This preview may be unstable."))return;
  var notes=r.body??"";
  var assets=r.assets.Where(a=>Allowed(a,repo)&&!SourceZip(a.name)).OrderByDescending(a=>AssetPriority(p,a.name)).ToArray();
  if(ViseSource(repo)){
   assets=assets.Where(a=>AssetPriority(p,a.name)==10).ToArray();
   if(assets.Length==0)throw new IOException("No Windows VISE runner bundle in this release. Manager and SDK packages cannot update the loader.");
  }
  if(assets.Length==0)throw new Exception(GitLab(repo)?"No supported project download matched the GitLab attachments or release notes. See the release page for external links, installers or source archives.":"No supported ZIP, 7z, ASI or DLL release assets.");
  var automatic=upgradingFrom!=null&&target!=null&&!r.prerelease&&SingleBuild(p,assets)&&BatchEligible(p,target);
  (Asset,string)? chosen=automatic?(assets[0],Path.GetDirectoryName(target!.Key)!):Choose(p,repo,r.tag_name,notes,assets,target);
  if(automatic)Say("Updating locally confirmed mod / "+repo+" / "+r.tag_name);
  if(chosen==null)return;
  var (asset,folder)=chosen.Value;
  if(!p.Roots.Contains(folder,Paths))folder=p.Roots.FirstOrDefault(x=>target?.Key.StartsWith(x+"\\",StringComparison.OrdinalIgnoreCase)==true)??p.Plugins;
  var group=PackGroup(assets,asset);
  if(group.Length>1){
   var selected=ChoosePacks(group,asset);
   if(selected.Length==0)return;
   await InstallPacks(selected,p,folder,repo,r.tag_name,target);return;
  }
  if(!EnsureArchiveReader(asset.name))return;
  await WithDownload(asset,async (path,hash)=>await InstallParts(path,hash,p,folder,repo,r.tag_name,target,automatic),automatic);
 }
 async Task WithDownload(Asset asset,Func<string,string,Task> process,bool automatic=false){
  var dir=Directory.CreateTempSubdirectory("ViceForgeScan-");
  try{
   if(SafeRelative(asset.name)!=Path.GetFileName(asset.name)||Regex.IsMatch(asset.name,@"^(con|aux|nul|prn|com\d|lpt\d)\.",RegexOptions.IgnoreCase))throw new Exception("Invalid asset name.");var path=Path.Combine(dir.FullName,asset.name);
   Say("Download / "+new Uri(asset.browser_download_url).Host+" / "+asset.name);
   await Download(asset,path);
   var hash=await FileHashAsync(path);Say(asset.name+" • SHA-256 • "+hash);

   await process(path,hash);
  }catch(Exception ex){Say(asset.name+" / "+Failure(ex));throw;}
  finally{
   for(int attempt=0;attempt<4;attempt++){
    try{if(dir.Exists)dir.Delete(true);break;}
    catch(Exception ex){if(attempt==3)Say("Temporary cleanup failed • "+dir.FullName+" • "+ex.Message);else await Task.Delay(300);}
   }
  }
 }
 string ReviewName(string repo,string file,bool local){
  if(!local){
   var names=catalog.Where(x=>x.Live&&x.Tracks(repo)).Select(x=>x.Name).Where(n=>!string.IsNullOrWhiteSpace(n)).Distinct(Paths).Take(2).ToArray();
   if(names.Length==1)return names[0];
  }
  return Path.GetFileName(file);
 }
 (Asset,string)? Choose(Profile p,string repo,string tag,string notes,Asset[] assets,Item? target,bool local=false){
  var win=new Window{Owner=this,Title="Review release",Width=680,Height=605,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,FontSize=14};
  var panel=new StackPanel{Margin=new Thickness(22)};win.Content=panel;
  panel.Children.Add(new TextBlock{Text=p.Label+"   /   "+repo+"   /   "+tag,FontSize=17,TextWrapping=TextWrapping.Wrap});
  var files=new ComboBox{ItemsSource=assets,DisplayMemberPath="name",SelectedIndex=0,Margin=new Thickness(0,12,0,8),Padding=new Thickness(8)};
  var destinations=p.Roots;
  var packageOnly=target?.PackageId.Length>0||destinations.Length==0;
  var folders=new ComboBox{ItemsSource=packageOnly?new[]{PackageRoot(p)+" (VISE packages only)"}:target!=null?new[]{Path.GetDirectoryName(target.Key)!}:destinations,SelectedIndex=0,Padding=new Thickness(8)};
  panel.Children.Add(files);panel.Children.Add(folders);
  var destinationNote=new TextBlock{FontSize=12,Margin=new Thickness(0,5,0,0),TextWrapping=TextWrapping.Wrap};
  panel.Children.Add(destinationNote);
  var info=new TextBox{Height=195,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Text=notes,Margin=new Thickness(0,10,0,10)};
  panel.Children.Add(info);
  var hint=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(hint);
  var ack=new CheckBox{Content="I understand the compatibility risk and checked the folder and dependencies.",Foreground=Foreground,Margin=new Thickness(0,12,0,12)};
  panel.Children.Add(ack);var go=new Button{Content=local?"Review import":"Download and review"};panel.Children.Add(go);
  void Update(){
   ack.IsChecked=false;
   var family=p.Family=="Vodka"?"Vodka|vise":p.Family;
   var name=((Asset)files.SelectedItem).name;
   bool bundle=AssetPriority(p,name)==10;
   folders.Visibility=bundle?Visibility.Collapsed:Visibility.Visible;
   destinationNote.Text=bundle?"The VISE installer handles file placement. Confirm this runner in setup: "+p.Runner:"VISE packages use the packages folder beside the launcher automatically.";
   var conflict=AssetPriority(p,name)<9&&Regex.IsMatch(name,"vodka|vise|victory|larp|scarlett|americas|pengvin",RegexOptions.IgnoreCase)&&!Regex.IsMatch(name,family,RegexOptions.IgnoreCase);
   hint.Text=conflict?$"Warning • This file targets another launcher and may not work on {p.Family}.":WarningFor(p.Family,name+" "+notes);
   hint.Text=ReviewName(repo,name,local)+"  •  "+(AssetPriority(p,name)==10?"Windows runner bundle. Install-VISE.cmd can call PowerShell. If blocked, choose Install-VISE.sh with Git Bash when offered. Target folder: "+p.Runner:AssetPriority(p,name)==9?"Windows setup uses install.bat. Confirm your runner in setup.":hint.Text);
   var confirmed=ConfirmedReview(p,repo,target,local,folders.SelectedItem as string);
   ack.Visibility=confirmed?Visibility.Collapsed:Visibility.Visible;
   if(confirmed&&AssetPriority(p,name)<9)
    hint.Text=ReviewName(repo,name,local)+"  •  Confirmed by you on "+p.Family;
   hint.Foreground=confirmed?System.Windows.Media.Brushes.LightSeaGreen:System.Windows.Media.Brushes.Wheat;
   go.IsEnabled=folders.SelectedItem!=null&&(!packageOnly||Nested(name));
  }
  void Suggest(){if(target==null&&files.SelectedItem is Asset a)folders.SelectedItem=Suggested(p,a.name,catalog.FirstOrDefault(x=>x.Tracks(repo))?.Hints??"");}
  files.SelectionChanged+=(_,_)=>{Suggest();Update();};folders.SelectionChanged+=(_,_)=>Update();Suggest();Update();
  go.Click+=(_,_)=>{if(ack.IsChecked==true||ConfirmedReview(p,repo,target,local,folders.SelectedItem as string))win.DialogResult=true;else hint.Text="Confirm compatibility above before downloading.";};
  return ShowPopup(win)==true?((Asset)files.SelectedItem,(string)folders.SelectedItem):null;
 }
}
