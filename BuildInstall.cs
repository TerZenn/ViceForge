using System.IO.Compression;
using System.Reflection.PortableExecutable;
partial class Manager{
 static bool UserContent(string key)=>key.Split('\\').Any(x=>Regex.IsMatch(x,@"^(data|saves?|profiles|mods?|scripts|plugins|packages|cache|logs?|bindings|settings|shader-cache|userdata)$",RegexOptions.IgnoreCase));
 static Dictionary<string,string> StageBuild(string package,string stage,Source s){
  Directory.CreateDirectory(stage);
  if(package.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))File.Copy(package,Path.Combine(stage,Path.GetFileName(package)));
  else{
   using var zip=ZipFile.OpenRead(package);
   foreach(var (key,entry) in IndexZip(zip)){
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
 async Task<bool> BuildReview(string file,string hash){
  var name=Path.GetFileName(file);
  Say(name+" / SHA-256 "+hash);
  if(vtKey=="")return ReportDialog(name,hash,true);
  try{Say(name+" / "+await Reputation(hash,true,true));return true;}
  catch(Exception ex){
   Say(ex.Message);
   if(Confirm(name+"\n"+ex.Message+"\nInstallation blocked. Open the VirusTotal report?"))ShowReport(this,hash);
   return false;
  }
 }
 async Task InstallBuild(Source s,string version,Asset asset,Profile? target){
  if(!CanFetch(s)||checkingBuilds)throw new IOException("Launcher source unavailable.");
  var fit=Assess(ThisPC.Value,RuleFor(s),RaceFor(s),asset.name);
  if(fit.Blocked)throw new IOException(fit.Message);
  string root;
  if(target==null){
   var parent=PickFolder(this,"Choose the parent folder for "+s.Name);
   if(parent==null)return;
   root=Path.Combine(parent,s.Name);
   if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Choose another location. Folder already in use: "+root);
  }else{
   root=target.Dir;
   if(!File.Exists(LaunchTarget(target))||Identify(target).source!=s)throw new IOException("Rescan this launcher before updating.");
  }
  Guard(root);
  if(root.StartsWith(@"\\")||Paths.Equals(root,Path.GetPathRoot(root)))throw new IOException("Choose a local subfolder.");
  if(cfg.SaveSource!=""&&target==null&&
    (Paths.Equals(root,cfg.SaveSource)||root.StartsWith(cfg.SaveSource+"\\",StringComparison.OrdinalIgnoreCase)||cfg.SaveSource.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)))
    throw new IOException("Choose an installation separate from the watched saves.");
  if(!Confirm($"{s.Name}  {version}\n{s.Site}\n{asset.name}  ({asset.size/1048576.0:F1} MB)\n\n{fit.Message}\n\nDestination\n{root}\n\nDownload for review?"))return;
  var temp=Directory.CreateTempSubdirectory("ViceForgeBuild-");
  try{
   var path=Path.Combine(temp.FullName,SafeRelative(asset.name));
   if(asset is HubFile {Sums:not null,digest:null})Say("Checking publisher SHA-256 list for "+asset.name);
   asset=await ResolveChecksum(asset,temp.FullName);
   Say("Downloading "+asset.name);await Download(asset,path);
   if(asset.digest!=null)Say("Publisher SHA-256 matched for "+asset.name);
   var hash=await FileHashAsync(path);
   if(s.Review!=null&&!Paths.Equals(hash,s.Review.Sha256))throw new IOException("Package does not match the reviewed build.");
   if(!await BuildReview(path,hash))return;
   var stage=Path.Combine(temp.FullName,"stage");
   var files=await Task.Run(()=>StageBuild(path,stage,s));
   var digests=await Task.Run(()=>files.ToDictionary(f=>f.Key,f=>Digest(f.Value),Paths));
   CheckExecutables(s,digests.Where(x=>Paths.Equals(Path.GetExtension(x.Key),".exe")).Select(x=>x.Value));
   foreach(var (key,file) in files.Where(f=>Paths.Equals(Path.GetExtension(f.Key),".exe")))
    if(hash!=digests[key]&&!await BuildReview(file,digests[key]))return;
   var prior=cfg.Builds.FirstOrDefault(b=>Paths.Equals(b.Root,root));
   var changes=await Task.Run(()=>Changes(root,files,prior));
   var conflicts=changes.Keys.Where(key=>File.Exists(Path.Combine(root,key))).ToArray();
   if(target==null&&conflicts.Length!=0)throw new IOException("Installation folder changed.");
   var backup=Path.Combine(Path.GetDirectoryName(Settings)!,"BuildBackups",Guid.NewGuid().ToString("N"));
   var details=conflicts.Length==0?"":$"\nBackup folder\n{backup}\nReplacing {conflicts.Length} files\n"+string.Join("\n",conflicts.Take(8));
   if(!Confirm($"Install {s.Name} {version} to\n{root}\n\n{changes.Count} files to write. Close the game and launchers first.\n"+(asset.digest==null?"No publisher checksum provided.":"Publisher SHA-256 matched.")+details+"\n\nNo setup scripts will run. Continue?"))return;
   if(!CanFetch(s)||checkingBuilds)throw new IOException("Launcher source changed. Check updates again.");
   EnsureClosed();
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
