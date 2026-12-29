using System.IO.Compression;

record ComparedFile(string Key,string Hash,string State,bool Entry);
record ArchiveMatch(string Key,string Repo,string Tag,string Archive,string Digest,List<ComparedFile> Files);
partial class Manager {
 static bool SameTag(string left,string right)=>Paths.Equals(left.TrimStart('v','V'),right.TrimStart('v','V'));
 static string ZipHash(ZipArchiveEntry entry){
  using var data=entry.Open();
  using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
  var buf=new byte[81920];long length=0;int n;
  while((n=data.Read(buf))>0){
   if((length+=n)>entry.Length)throw new InvalidDataException("Unexpected archive entry length.");
   sha.AppendData(buf,0,n);
  }
  if(length!=entry.Length)throw new InvalidDataException("Incomplete archive entry.");
  return Convert.ToHexString(sha.GetHashAndReset());
 }
 static ArchiveMatch? CompareArchive(Profile p,Item mod,List<Item> local,string zipPath,string repo,string tag,string asset,string digest){
  using var zip=ZipFile.OpenRead(zipPath);
  var files=IndexZip(zip,true);
  // Ignore installer tooling outside runtime folders only when the archive declares a runtime tree.
  if(files.Keys.Any(n=>ScriptTree(n)||n.Split('\\').Contains("plugins",Paths))){
   foreach(var name in files.Keys.ToArray()){
    var dirs=name.Split('\\').SkipLast(1).ToArray();
    if(dirs.Contains("tools",Paths)&&!dirs.Any(d=>new[]{"scripts","mods","plugins","packages"}.Contains(d,Paths)))
     files.Remove(name);
   }
  }
  // Loader bundles can ship system proxies and other runtimes. Never claim them.
  foreach(var name in files.Keys.Where(n=>n.Split('\\').Contains(".disabled",Paths)||Binary(n)&&Protected(Path.GetFileName(n))).ToArray())files.Remove(name);
  var stage=Path.Combine(Path.GetDirectoryName(zipPath)!,"map");
  var folder=p.Roots.FirstOrDefault(d=>mod.Key.StartsWith(d+"\\",StringComparison.OrdinalIgnoreCase))??p.Plugins;
  var parts=ArchiveLayout(files,p,folder,stage,mod.Key,true);
  var anchor=parts.SingleOrDefault(x=>Paths.Equals(mod.Key,x.Key));
  if(anchor==null||(!anchor.Plugin&&mod.PackageId==""))return null;
  string Hash(Part x)=>ZipHash(files[Path.GetRelativePath(stage,x.Source)]);
  Guard(mod.PathName);
  var original=Hash(anchor);
  if(mod.Hash!=""&&!Paths.Equals(mod.Hash,original)||!Paths.Equals(original,Digest(mod.PathName)))return null;
  var result=new List<ComparedFile>();
  foreach(var part in parts){
   var path=part.Key;
   if(mod.PackageId!="")path=Path.Combine(Path.GetDirectoryName(mod.PathName)!,Path.GetRelativePath(Path.GetDirectoryName(mod.Key)!,part.Key));
   else if(part.Plugin){
    var hits=local.Where(i=>Paths.Equals(i.Key,part.Key)).ToList();
    if(hits.Count>1)return null;
    if(hits.Count==1)path=hits[0].PathName;
   }
   Guard(path);
   var hash=part==anchor?original:Hash(part);
   var state=!File.Exists(path)?"Missing":Paths.Equals(hash,Digest(path))?"Matched":"Changed";
   if(part==anchor&&state!="Matched")return null;
   result.Add(new(part.Key,hash,state,part.Plugin||part==anchor));
  }
  return new(mod.Key,repo,tag,asset,digest,result);
 }
 record Candidate(string Repo,string Tag,Asset File);
 async Task<List<Candidate>> Candidates(Item row,bool history){
  var items=new List<Candidate>();
  void Add(string key,ReleaseData release){
   if(release.draft||string.IsNullOrWhiteSpace(release.tag_name))return;
   foreach(var file in release.assets.Where(a=>Nested(a.name)&&!SourceZip(a.name)&&Allowed(a,key))){
    if(file is LabAsset lab?lab.Checksum==null:!Regex.IsMatch(file.digest??"",@"^sha256:[a-fA-F0-9]{64}$"))continue;
    items.Add(new(key,release.tag_name,file));
   }
  }
  foreach(var entry in verified.Where(x=>x.Row.Live&&row.Tracks(x.Row.Repo))){
   Add(entry.Row.Repo,entry.Release);
   if(history)foreach(var release in entry.Archives)Add(entry.Row.Repo,release);
  }
  try{
   if(GitLab(row.Repo)){
    foreach(var release in await LabHistory(row.Repo,history?100:1))Add(row.Repo,release);
   }else if(ValidRepo(row.Repo)){
    if(history){
     using var res=await Http.GetAsync("https://api.github.com/repos/"+row.Repo+"/releases?per_page=100");
     res.EnsureSuccessStatusCode();
     foreach(var r in JsonSerializer.Deserialize<ReleaseData[]>(await res.Content.ReadAsStringAsync())!)Add(row.Repo,r);
    }else Add(row.Repo,await Latest(row.Repo));
   }
  }catch(Exception ex){Say(row.Repo+" / archive lookup / "+ex.Message);}
  return items.DistinctBy(x=>(x.File.browser_download_url,x.File.digest,x.Tag)).ToList();
 }
 void StoreComparison(Item mod,ArchiveMatch match){
  cfg.Comparisons.RemoveAll(x=>Paths.Equals(x.Key,mod.Key));
  cfg.Comparisons.Add(match);
  var main=match.Files.Single(x=>Paths.Equals(x.Key,mod.Key));
  // An identical entry can be shipped in more than one version.
  if(mod.Version==""||SameTag(mod.Version,match.Tag)){
   var exact=match.Files.All(x=>x.State=="Matched");
   cfg.Data[mod.Key]=new(mod.Repo==""?match.Repo:mod.Repo,mod.Version==""&&exact?match.Tag:mod.Version,main.Hash,!exact&&cfg.Data.GetValueOrDefault(mod.Key)?.Inferred!=false,cfg.Data.GetValueOrDefault(mod.Key)?.Batch??"");
  }
 }
 bool OtherArchive(string path,string owner)=>cfg.Comparisons.Any(m=>!Paths.Equals(m.Key,owner)&&m.Files.Any(f=>!f.Entry&&Paths.Equals(path,f.Key)));
 IEnumerable<string> RecoveredPrivate(Profile p,Item it,List<string> claims){
  var match=cfg.Comparisons.FirstOrDefault(m=>Paths.Equals(m.Key,it.Key));
  if(match==null||it.PackageId!=""||!match.Files.Any(f=>Paths.Equals(f.Key,it.Key)&&Paths.Equals(f.Hash,it.Hash)))yield break;
  foreach(var f in match.Files.Where(x=>!x.Entry&&x.State=="Matched")){
   var path=f.Key;
   if(!ResourceFile(path)||!PrivatePath(path,it.Key)||!Under(p,path)||!File.Exists(path)||Claim(path,claims))continue;
   if(cfg.Resources.Any(r=>Paths.Equals(r.Path,path))||SharedSetup(path)||OtherArchive(path,it.Key))continue;
   if(cfg.Setups.Any(s=>s.Files.Any(x=>Paths.Equals(x.Path,path)))||installed.Any(i=>i!=it&&PrivatePath(path,i.Key)))continue;
   if(match.Files.Any(x=>x.Entry&&!Paths.Equals(x.Key,it.Key)&&PrivatePath(path,x.Key)))continue;
   Guard(path);
   if(Paths.Equals(f.Hash,Digest(path)))yield return path;
  }
 }
 async void CompareZips(object sender,RoutedEventArgs args)=>await Run(async()=>{
  if(!Confirm("Compare installed mods with published ZIPs? Up to 1 GiB may be downloaded temporarily. No files will be installed, launched or uploaded. Only tracking records will change."))return;
  await CompareInstalled(true);
 });
 async Task CompareInstalled(bool history,Action? persist=null){
  if(profile is not Profile p||!installed.Any(i=>!i.Core))return;
  if(cached||DateTime.UtcNow>=freshUntil)await Load();
  if(cached){Say("Archive comparison needs a live catalog.");return;}
  long budget=history?1073741824:134217728;
  var cache=new Dictionary<string,(string Path,string Hash)>();
  var releases=new Dictionary<string,List<Candidate>>();
  var temp=Directory.CreateTempSubdirectory("ViceForgeCompare-");
  var matches=new HashSet<string>(Paths);
  var found=0;var attempted=0;var limited=false;
  cancel=new();Detect.Content="Cancel scan";
  try{
   var local=installed.ToList();
   foreach(var mod in local.Where(x=>!x.Core)){
    if(cancel.IsCancellationRequested)break;
    if(local.Count(x=>Paths.Equals(x.Key,mod.Key))!=1)continue;
    if(!history&&cfg.Comparisons.Any(m=>Paths.Equals(m.Key,mod.Key)))continue;
    var row=mod.Repo==""?UniqueListing(mod,catalog):catalog.FirstOrDefault(r=>r.Live&&r.Tracks(mod.Repo));
    if(row==null)continue;
    if(!releases.TryGetValue(row.Repo,out var list))releases[row.Repo]=list=await Candidates(row,history);
    var ordered=list.Where(c=>mod.Version==""||SameTag(c.Tag,mod.Version))
     .OrderByDescending(c=>AssetPriority(p,c.File.name)).DistinctBy(c=>c.File.digest??c.File.browser_download_url);
    ArchiveMatch? best=null;
    int Score(ArchiveMatch x)=>x.Files.Count(f=>f.State=="Matched")-x.Files.Count(f=>f.State!="Matched");
    foreach(var candidate in ordered.Take(history?8:2)){
     if(cancel.IsCancellationRequested)break;
     var file=candidate.File;
     var key=file.digest??file.browser_download_url;
     try{
      if(!cache.TryGetValue(key,out var download)){
       if(budget<=0||file.size>budget){limited=true;continue;}
       var path=Path.Combine(temp.FullName,Guid.NewGuid().ToString("N")+".zip");
       Say("Comparing "+mod.Name+" / "+file.name);
       if(file is LabAsset lab){
        try{await DownloadLab(lab,path,budget);}finally{if(File.Exists(path))budget-=new FileInfo(path).Length;}
       }else{budget-=file.size;await Download(file,path);}
       var hash=await FileHashAsync(path);
       if(vtKey!="")await Reputation(hash);
       cache[key]=download=(path,hash);
      }
      attempted++;
      var match=await Task.Run(()=>CompareArchive(p,mod,local,download.Path,candidate.Repo,candidate.Tag,file.name,download.Hash));
      if(match==null)continue;
      if(profile!=p)throw new IOException("Launcher changed.");
      if(best==null||Score(match)>Score(best))best=match;
      if(match.Files.All(f=>f.State=="Matched")){best=match;break;}
     }catch(Exception ex){Say(mod.Name+" / "+file.name+" / "+ex.Message);}
    }
    if(best!=null&&profile==p){
     StoreComparison(mod,best);
     if(!matches.Add(best.Digest))continue;
     found=matches.Count;
     Say($"{best.Repo} / {best.Archive} / {best.Files.Count(x=>x.State=="Matched")} of {best.Files.Count} paths match.");
    }
   }
   if(found>0){
    var key=(Rows.SelectedItem as Item)?.Key;
    (persist??Save)();ReadLocal();
    if(!online){Display();if(Rows.Items.Cast<Item>().FirstOrDefault(x=>x.Key==key) is Item prior)Rows.SelectedItem=prior;}
   }
   Say($"ZIP comparison {(cancel.IsCancellationRequested?"stopped":"finished")} / {found} {(found==1?"mod":"mods")} matched in {attempted} comparisons."+(limited?" Download limit reached.":""));
  }finally{cancel.Dispose();cancel=null;Detect.Content="Find launchers";CleanupImport(temp);}
 }
 void ShowAssociated(object sender,RoutedEventArgs args){
  if(busy||online||Rows.SelectedItem is not Item mod)return;
  var match=cfg.Comparisons.FirstOrDefault(x=>Paths.Equals(x.Key,mod.Key));
  if(match==null){Say("No matching ZIP recorded. Use Compare ZIPs to check published builds.");return;}
  var lines=match.Files.Select(x=>$"{x.State}   /   {x.Key}").ToArray();
  Preview("Associated files",mod.Name+"   /   "+match.Archive+"\n"+match.Repo+"   /   "+match.Tag+"\nSHA-256 "+match.Digest+"\nResults from the last comparison. Paths show enabled locations. Matching files can be shared. Run Compare ZIPs to refresh.",lines,"Done",false,out _);
 }
}
