record SetupFile(string Path,string Hash,string Change);
record SetupLog(string Runner,string Source,string Version,string Installer,DateTime When,int ExitCode,List<SetupFile> Files);

partial class Manager {
 static Dictionary<string,string> Snapshot(Profile p){
  var result=new Dictionary<string,string>(Paths);
  var seen=new HashSet<string>(Paths);
  void Visit(string dir,int depth,bool top=false){
   Guard(dir);
   if(!Directory.Exists(dir)||!seen.Add(dir))return;
   if(depth>24||seen.Count>20000)throw new IOException("Setup tracking folder limit exceeded.");
   foreach(var file in Directory.EnumerateFileSystemEntries(dir)){
    var attrs=File.GetAttributes(file);
    if(attrs.HasFlag(FileAttributes.ReparsePoint))continue;
    if(attrs.HasFlag(FileAttributes.Directory)){
     if(!top)Visit(file,depth+1);
     continue;
    }
    if(result.Count>=50000)throw new IOException("Setup tracking file limit exceeded.");
    if(top&&!Binary(file)&&!ConfigFile(file))continue;
    result[file]=Digest(file);
   }
  }
  Visit(p.Runner,0,true);
  foreach(var root in p.Roots.Append(p.Plugins).Append(PackageRoot(p)).Append(Path.Combine(p.Runner,"scripts")))Visit(root,0);
  return result;
 }
 static string PayloadId(string path,string digest)=>Path.GetFileName(path)+"|"+digest;
 static List<SetupFile> Difference(Dictionary<string,string> before,Dictionary<string,string> after,HashSet<string> payload){
  var result=new List<SetupFile>();
  foreach(var (path,hash) in after){
   if(!before.TryGetValue(path,out var old))result.Add(new(path,hash,"Added"));
   else if(old!=hash)result.Add(new(path,hash,"Changed"));
   else if(payload.Contains(PayloadId(path,hash)))result.Add(new(path,hash,"Already present"));
  }
  foreach(var (path,hash) in before)if(!after.ContainsKey(path))result.Add(new(path,hash,"Removed by installer"));
  return result;
 }
 static bool Claim(string path,IEnumerable<string> claims)=>claims.Any(c=>Paths.Equals(c,path)||c.EndsWith('\\')&&path.StartsWith(c,StringComparison.OrdinalIgnoreCase));
 bool SharedSetup(string path)=>cfg.Setups.Where(s=>s.Files.Any(f=>Paths.Equals(f.Path,path)&&f.Change!="Removed by installer"))
   .Select(s=>s.Source).Distinct(Paths).Take(2).Count()>1;
 // "Already present" means the installer payload contained the exact name and
 // digest. Only join existing verified entries to a confirmed install batch.
 bool ReconcileSetup(Profile p,SetupLog log){
  if(log.ExitCode!=0||log.Version==""||log.Source==""||!Paths.Equals(log.Runner,p.Runner))return false;
  var entries=installed.Where(i=>!i.Core&&i.PackageId==""&&i.Enabled)
   .Where(i=>installed.Count(x=>Paths.Equals(x.Key,i.Key))==1)
   .ToDictionary(i=>i.PathName,Paths);
  var matched=new List<(SetupFile File,Item Entry,Info Meta)>();
  foreach(var f in log.Files){
   if(!entries.TryGetValue(f.Path,out var i)||!cfg.Data.TryGetValue(i.Key,out var meta)||
      meta.Inferred||!Paths.Equals(meta.Repo,log.Source)||meta.Hash==""||!Paths.Equals(meta.Hash,f.Hash))continue;
   matched.Add((f,i,meta));
  }
  var anchors=matched.Where(m=>m.File.Change is "Added" or "Changed"&&
   m.Meta.Batch!=""&&SameTag(m.Meta.Version,log.Version)).ToList();
  if(anchors.Count==0||anchors.Select(m=>m.Meta.Batch).Distinct().Count()!=1)return false;
  var batch=anchors[0].Meta.Batch;
  var peers=matched.Where(m=>m.File.Change=="Already present"&&m.Meta.Batch!=batch&&
   (SameTag(m.Meta.Version,log.Version)||Compare(m.Meta.Version,log.Version).StartsWith("Update "))).ToList();
  if(peers.Count==0)return false;
  var claims=ForeignClaims(p).ToList();
  foreach(var (file,entry,meta) in anchors.Concat(peers)){
   if(Claim(file.Path,claims)||SharedSetup(file.Path)||
      cfg.Resources.Any(r=>Paths.Equals(r.Path,entry.Key)&&r.Owners.Any(k=>!Paths.Equals(k,entry.Key))))return false;
   Guard(file.Path);
   if(!Paths.Equals(Digest(file.Path),meta.Hash))return false;
  }
  foreach(var (_,entry,meta) in peers)
   cfg.Data[entry.Key]=meta with{Version=log.Version,Batch=batch};
  return true;
 }
 bool RepairSetupGroups(Profile p){
  bool changed=false;
  foreach(var history in cfg.Setups.Where(s=>Paths.Equals(s.Runner,p.Runner)).GroupBy(s=>s.Source,Paths)){
   var latest=history.Last();
   if(latest.ExitCode!=0)continue;
   // A repeat run of the same release may have changed nothing.
   var log=history.Reverse().TakeWhile(s=>s.ExitCode==0&&SameTag(s.Version,latest.Version))
    .FirstOrDefault(s=>s.Files.Any(f=>f.Change is "Added" or "Changed"));
   if(log==null)continue;
   try{changed|=ReconcileSetup(p,log);}
   catch(Exception ex){Say("Could not verify setup group / "+ex.Message);}
  }
  return changed;
 }
 void RecordSetup(Profile p,SetupLog log,HashSet<string> payload,string repo,Action save){
  var batch=Guid.NewGuid().ToString("N");
  cfg.Setups.Add(log);
  save();
  var changes=log.Files.ToDictionary(f=>f.Path,Paths);
  var claims=ForeignClaims(p).ToList();
  var core=Path.Combine(p.Runner,"vise_core.dll");
  if(log.ExitCode==0&&changes.TryGetValue(core,out var hook)&&hook.Change!="Removed by installer"&&
     payload.Contains(PayloadId(core,hook.Hash))&&(Paths.Equals(repo,"letilav0/VISE")||Paths.Equals(repo,"aviary:vise")))
   cfg.Data[core]=new(repo,log.Version,hook.Hash);
  var owners=new List<string>();
  var added=installed.Where(i=>!i.Core&&changes.GetValueOrDefault(i.PathName)?.Change=="Added").ToList();
  foreach(var it in installed.Where(i=>!i.Core)){
   if(!changes.TryGetValue(it.PathName,out var file)||file.Change is not ("Added" or "Changed"))continue;
   if(Claim(file.Path,claims)||SharedSetup(file.Path)||log.ExitCode!=0)continue;
   if(installed.Count(x=>Paths.Equals(x.Key,it.Key))!=1||it.Repo!=""&&!Paths.Equals(it.Repo,repo))continue;
   if(file.Change=="Changed"&&(repo==""||!Paths.Equals(it.Repo,repo)))continue;
   var listing=UniqueListing(it,catalog);
   if(listing!=null&&!listing.Tracks(repo))continue;
   if(!payload.Contains(PayloadId(file.Path,file.Hash))){
    if(repo!=""&&(listing!=null||added.Count==1&&added[0]==it||Paths.Equals(it.Repo,repo)))
     cfg.Data[it.Key]=new(repo,it.Version,file.Hash,true);
    continue;
   }
   if(it.PackageId=="")owners.Add(it.Key);
   cfg.Data[it.Key]=new(repo,repo==""?"":log.Version,file.Hash,false,batch);
  }
  if(repo!="")ReconcileSetup(p,log);
  foreach(var file in log.Files){
   var path=file.Path;
   var existing=cfg.Resources.FirstOrDefault(r=>Paths.Equals(r.Path,path));
   if(existing!=null){
    if(SharedSetup(path)||Claim(path,claims)||file.Change=="Changed"&&!existing.Owners.All(x=>owners.Contains(x,Paths))){
     cfg.Resources.Remove(existing);cfg.Resources.Add(existing with{Created=false});
    }
    continue;
   }
   if(file.Change!="Added"||!ResourceFile(path)||!payload.Contains(PayloadId(file.Path,file.Hash))||Claim(path,claims)||SharedSetup(path))continue;
   var matches=owners.Where(x=>PrivatePath(path,x)).ToList();
   if(matches.Count!=1||installed.Any(x=>!Paths.Equals(x.Key,matches[0])&&PrivatePath(path,x.Key)))continue;
   cfg.Resources.Add(new(path,file.Hash,true,matches));
  }
  save();
 }
 void GuardShared(Item it){
  if(cfg.Resources.Any(x=>Paths.Equals(x.Path,it.Key)&&x.Owners.Any(k=>!Paths.Equals(k,it.Key))))
   throw new IOException("Another mod depends on this entry.");
  if(profile!=null&&cfg.Setups.Any(s=>s.Files.Any(f=>Paths.Equals(f.Path,it.Key)||Paths.Equals(f.Path,it.PathName)))){
   var other=ForeignClaims(profile).ToList();
   if(Claim(it.Key,other)||Claim(it.PathName,other))throw new IOException("This file is also managed by another mod store.");
  }
  if(SharedSetup(it.Key)||SharedSetup(it.PathName))throw new IOException("Multiple installers reference this file. Shared components stay in place.");
  if(it.PackageId!=""&&profile!=null){
   var active=PackageDir(profile,it.PackageId,true)+"\\";
   var off=PackageDir(profile,it.PackageId,false)+"\\";
   bool Inside(string path)=>path.StartsWith(active,StringComparison.OrdinalIgnoreCase)||path.StartsWith(off,StringComparison.OrdinalIgnoreCase);
   if(cfg.Setups.Where(s=>s.Files.Any(f=>Inside(f.Path)&&f.Change!="Removed by installer")).Select(s=>s.Source).Distinct(Paths).Skip(1).Any()
     ||cfg.Resources.Any(r=>Inside(r.Path)&&r.Owners.Any(owner=>!Inside(owner))))
    throw new IOException("This package contains shared installer files.");
  }
 }
 void SetupHistory(object sender,RoutedEventArgs e){
  if((busy&&SetupIdle)||profile==null)return;
  var logs=cfg.Setups.Where(x=>Paths.Equals(x.Runner,profile.Runner)).Reverse().ToList();
  var lines=logs.SelectMany(x=>new[]{$"{x.When.ToLocalTime():g}   {x.Source}   {x.Version}   /   exit {x.ExitCode}",x.Installer}
    .Concat(x.Files.Select(f=>$"{f.Change}   {f.Path}   {f.Hash}")).Append("")).ToArray();
  Preview("External setup history",profile.Runner+"\nChanges observed during setup. Shared components and replacements are not exclusive files.",lines.Length==0?["No recorded setup runs for this runner."]:lines,"Done",false,out _);
 }
}
