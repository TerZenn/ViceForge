using System.IO.Compression;
using System.Reflection.PortableExecutable;
partial class Manager{
 static bool UserContent(string key)=>key.Split('\\').Any(x=>Regex.IsMatch(x,@"^(data|saves?|profiles|mods?|scripts|plugins|packages|cache|logs?|bindings|settings|shader-cache|userdata)$",RegexOptions.IgnoreCase));
 static Dictionary<string,string> StageBuild(string package,string stage,Source s,CancellationToken token=default){
  Directory.CreateDirectory(stage);
  if(package.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)){
   var name=Path.GetFileName(package);
   if(s.Family=="Suspect Native"){
    if(!Profile.NativeVersion(name))throw new IOException("Unexpected Suspect Native package.");
    name="suspect-native.exe";
   }
   File.Copy(package,Path.Combine(stage,name));
  }
  else{
   using var zip=ZipFile.OpenRead(package);
   foreach(var (key,entry) in IndexZip(zip)){
    token.ThrowIfCancellationRequested();
    if(UserContent(key))continue;
    var dest=Path.Combine(stage,key);
    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
    entry.ExtractToFile(dest);
   }
  }
  var roots=Profile.Find(stage).Where(p=>p.Family==s.Family).Select(p=>p.Dir).Distinct(Paths).ToArray();
  if(roots.Length!=1)throw new IOException("Expected one "+s.Name+" installation. No files changed.");
  var files=Directory.EnumerateFiles(roots[0],"*",SearchOption.AllDirectories).ToDictionary(f=>SafeRelative(Path.GetRelativePath(roots[0],f)),f=>f,Paths);
  foreach(var exe in files.Values.Where(f=>Paths.Equals(Path.GetExtension(f),".exe"))){
   using var pe=new PEReader(File.OpenRead(exe));
   if(pe.PEHeaders.PEHeader==null||pe.PEHeaders.IsDll)throw new IOException("Invalid Windows executable "+Path.GetFileName(exe));
  }
  return files;
 }
 static Dictionary<string,string> Changes(string root,Dictionary<string,string> files,BuildReceipt? prior){
  var result=new Dictionary<string,string>(Paths);
  foreach(var (key,path) in files){
   var dest=Path.Combine(root,SafeRelative(key));Guard(dest);
   if(UserContent(key)||Directory.Exists(dest))throw new IOException("Protected destination "+dest);
   if(File.Exists(dest)){
    if(ConfigFile(key)&&key.ToLowerInvariant() is not ("installed-version.txt" or "build.txt" or "release-manifest.json" or "readme.txt"))continue;
    var old=Digest(dest);
    if(old==Digest(path))continue;
    if(Protected(Path.GetFileName(key))||prior!=null&&(!prior.Files.TryGetValue(key,out var saved)||saved!=old))
     throw new IOException("Shared or locally changed file. Use New copy: "+dest);
   }
   result.Add(key,path);
  }
  return result;
 }
 static void CommitBuild(string root,Dictionary<string,string> changes,string backup,Action save){
  var written=new List<(string dest,string? old)>();
  try{
   foreach(var (key,input) in changes){
    var dest=Path.Combine(root,SafeRelative(key));Guard(dest);
    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
    string? old=null;
    if(File.Exists(dest)){
     old=Path.Combine(backup,key);Directory.CreateDirectory(Path.GetDirectoryName(old)!);
     File.Copy(dest,old);File.Delete(dest);
    }
    written.Add((dest,old));File.Copy(input,dest);
   }
   save();
  }catch{
   foreach(var (dest,old) in written.AsEnumerable().Reverse()){
    if(old!=null)File.Copy(old,dest,true);else File.Delete(dest);
   }
   throw;
  }
 }
 static string? PackageHash(Asset asset)=>asset.digest is string d&&Regex.IsMatch(d,@"\Asha256:[a-fA-F0-9]{64}\z")?d[7..]:null;
 bool ReviewDownload(string details,Asset asset,bool checkFirst){
  var hash=PackageHash(asset);
  var info=hash==null?"No SHA-256 supplied. Download temporarily to check VirusTotal.":"View the package report by publisher SHA-256 without downloading. A package report may not cover its contents.";
  return Notice(this,details+"\n\n"+info+"\n"+(checkFirst?"After checking, cancel or continue to installation review without downloading again.":"You will see the results before deciding whether to install."),
   "Runner / VirusTotal review",MessageBoxButton.YesNo,yes:"Download & check VirusTotal",no:"Cancel",
   reviewLabel:"View package report",review:hash==null?null:w=>ShowReport(w,hash))==MessageBoxResult.Yes;
 }
 async Task ReviewRunner(Source s,string version,Asset asset,Profile? target,bool checkFirst){
  try{await InstallBuild(s,version,asset,target,checkFirst);}
  catch(ProgressCanceled){Say("Canceled review / "+asset.name);}
  catch(Exception ex){
   var reason=ex is OperationCanceledException?"Request timed out. Check your connection and retry.":Failure(ex);
   Say("Stopped / "+asset.name+" / "+reason);
   Notice(this,s.Name+" / "+asset.name+"\n\n"+reason,"Runner operation stopped");
  }
 }
 string? RunnerDestination(Source s,Profile? target){
  string root;
  if(target==null){
   var parent=PickFolder(this,"Choose the parent folder for "+s.Name);
   if(parent==null)return null;
   root=Path.Combine(parent,s.Name);
  }else{
   root=target.Dir;
   if(!File.Exists(LaunchTarget(target))||Identify(target).source!=s)throw new IOException("Rescan this launcher before updating.");
  }
  Guard(root);
  if(target==null)RequireEmptyDestination(root);
  if(root.StartsWith(@"\\")||Paths.Equals(root,Path.GetPathRoot(root)))throw new IOException("Choose a local subfolder.");
  if(cfg.SaveSource!=""&&target==null&&
    (Paths.Equals(root,cfg.SaveSource)||root.StartsWith(cfg.SaveSource+"\\",StringComparison.OrdinalIgnoreCase)||cfg.SaveSource.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)))
    throw new IOException("Choose an installation separate from the watched saves.");
  return root;
 }
 static void RequireEmptyDestination(string root){
  if(File.Exists(root)||Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())
   throw new IOException("Choose another location. Folder already in use: "+root);
 }
 async Task InstallBuild(Source s,string version,Asset asset,Profile? target,bool checkFirst=false){
  if(!CanFetch(s)||checkingBuilds)throw new IOException("Launcher source unavailable.");
  var fit=Assess(ThisPC.Value,RuleFor(s),RaceFor(s),asset.name);
  if(fit.Blocked)throw new IOException(fit.Message);
  var root=checkFirst?null:RunnerDestination(s,target);
  if(!checkFirst&&root==null)return;
  var warning=s.Unreviewed?"UNREVIEWED\n"+RunnerWarning+"\n\n":"";
  var destination=target!=null?"\n\nUpdate location\n"+target.Dir:root==null?"\n\nNew installation / choose a folder after review.":"\n\nDestination\n"+root;
  if(!ReviewDownload($"{warning}{s.Name}  {version}\n{s.Site}\n{asset.name}  ({asset.size/1048576.0:F1} MB)\n\n{fit.Message}{destination}",asset,checkFirst))return;
  var temp=Directory.CreateTempSubdirectory("ViceForgeBuild-");
  try{
   var path=Path.Combine(temp.FullName,SafeRelative(asset.name));
   var prepared=WithWorker("VirusTotal review / "+s.Name,async (token,progress)=>{
    progress.Report(("Checking publisher information for "+asset.name,null));
    var download=await ResolveChecksum(asset,temp.FullName,token);
    token.ThrowIfCancellationRequested();
    Say("Downloading "+download.name);
    int last=-1;
    void Bytes(long count){
     int percent=(int)(100.0*count/Math.Max(1,download.size));
     if(percent==last)return;
     last=percent;
     progress.Report(($"Downloading {percent}%  /  {count/1048576.0:F1} of {download.size/1048576.0:F1} MB  /  {download.name}",percent/100.0));
    }
    Bytes(0);
    await Download(download,path,token:token,transferred:Bytes);
    token.ThrowIfCancellationRequested();
    progress.Report(("Verifying SHA-256 / "+download.name,null));
    if(download.digest!=null)Say("Publisher SHA-256 matched for "+download.name);
    var hash=await FileHashAsync(path);
    if(s.Review!=null&&!Paths.Equals(hash,s.Review.Sha256))throw new IOException("Package does not match the reviewed build.");
    token.ThrowIfCancellationRequested();
    progress.Report(("Inspecting package / "+download.name,null));
    var files=StageBuild(path,Path.Combine(temp.FullName,"stage"),s,token);
    var digests=new Dictionary<string,string>(Paths);
    var checks=new List<(string Name,string Hash)>{(path,hash)};
    foreach(var (key,file) in files){
     token.ThrowIfCancellationRequested();
     if(digests.Count%32==0)progress.Report(($"Hashing file {digests.Count+1} of {files.Count} / {key}",(double)digests.Count/files.Count));
     var digest=Digest(file);
     digests.Add(key,digest);
     if(Binary(key)||Paths.Equals(Path.GetExtension(key),".exe"))checks.Add((file,digest));
    }
    CheckExecutables(s,digests.Where(x=>Paths.Equals(Path.GetExtension(x.Key),".exe")).Select(x=>x.Value));
    return (download,hash,files,digests,checks);
   });
   var (resolved,hash,files,digests,checks)=prepared;
   asset=resolved;
   if(!await CheckBatch(checks,requireReview:true))return;
   var reviewed=lastBatch.ToList();
   root??=RunnerDestination(s,target);
   if(root==null)return;
   var prior=cfg.Builds.FirstOrDefault(b=>Paths.Equals(b.Root,root));
   var changes=await Task.Run(()=>Changes(root,files,prior));
   var conflicts=changes.Keys.Where(key=>File.Exists(Path.Combine(root,key))).ToArray();
   if(target==null&&conflicts.Length!=0)throw new IOException("Installation folder changed.");
   var backup=Path.Combine(Path.GetDirectoryName(Settings)!,"BuildBackups",Guid.NewGuid().ToString("N"));
   var details=conflicts.Length==0?"":$"\nBackup folder\n{backup}\nReplacing {conflicts.Length} files\n"+string.Join("\n",conflicts.Take(8));
   var action=target==null?"Install":"Update";
   if(Notice(this,$"{warning}{action} {s.Name} {version}\n{root}\n\n{changes.Count} {(changes.Count==1?"file":"files")} to write. Close the game and launchers first.\n"+(asset.digest==null?"No publisher checksum provided.":"Publisher SHA-256 matched.")+details+"\n\nNo setup scripts will run.", "Confirm runner installation",MessageBoxButton.YesNo,yes:action,no:"Cancel",reviewLabel:"VirusTotal results",review:w=>BatchWindow(w,reviewed,false))!=MessageBoxResult.Yes)return;
   if(!CanFetch(s)||checkingBuilds)throw new IOException("Launcher source changed. Check updates again.");
   await Task.Run(()=>{
    foreach(var (key,input) in changes)
     if(!Paths.Equals(Digest(input),digests[key]))throw new IOException("File changed after review: "+key);
   });
   EnsureClosed();
   if(target==null)RequireEmptyDestination(root);
   var roots=cfg.LauncherRoots;var records=cfg.Builds;
   try{
    await Task.Run(()=>CommitBuild(root,changes,backup,()=>{
     foreach(var key in changes.Keys)if(Digest(Path.Combine(root,key))!=digests[key])throw new IOException("Installation verification failed.");
     var owned=digests.Where(pair=>changes.ContainsKey(pair.Key)||prior?.Files.GetValueOrDefault(pair.Key)==pair.Value).ToDictionary(x=>x.Key,x=>x.Value,Paths);
     var receipt=new BuildReceipt(s.Repo,root,version,asset.name,hash,owned);
     cfg.Builds=records.Where(b=>!Paths.Equals(root,b.Root)).Append(receipt).ToList();
     cfg.LauncherRoots=roots.Append(root).Distinct(Paths).ToList();Save();
    }));
   }catch{cfg.LauncherRoots=roots;cfg.Builds=records;throw;}
   Reload();Say(s.Name+" "+version+" installed / "+root+details);
   if(target==null&&cfg.SaveSource!=""){
    var added=detectedProfiles.FirstOrDefault(p=>Paths.Equals(p.Dir,root)&&p.Family==s.Family);
    if(added!=null)await SeedProfile(added);else Say("Select the new profile and use Save source to copy progress.");
   }
  }finally{try{temp.Delete(true);}catch{Say("Temporary cleanup pending / "+temp.FullName);}}
 }
}
