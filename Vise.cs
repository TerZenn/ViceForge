using System.IO.Compression;
partial class Item {
 public string PackageId="";
}
partial class Manager {
 const string Manifest="vise.mod.json";
 static string PackageRoot(Profile p)=>Path.Combine(Path.GetDirectoryName(Path.Combine(p.Dir,p.Exe))!,"packages");
 static string PackageDir(Profile p,string id,bool enabled){
  if(!Regex.IsMatch(id,@"\A[a-zA-Z0-9_-][a-zA-Z0-9_.-]{0,99}\z"))throw new InvalidDataException("Invalid VISE package ID.");
  return Path.Combine(PackageRoot(p),enabled?"":".disabled",SafeRelative(id));
 }
 static bool Script(string file)=>Paths.Equals(Path.GetExtension(file),".luau");
 static JsonElement ReadManifest(Stream stream){
  using var doc=JsonDocument.Parse(stream);
  var m=doc.RootElement;
  if(m.GetProperty("schema").GetString()!="vise.mod.v1")throw new InvalidDataException("Unrecognized VISE package schema.");
  return m.Clone();
 }
 static void CheckContents(JsonElement m,IEnumerable<string> paths){
  var files=paths.ToHashSet(Paths);
  if(m.TryGetProperty("entry",out var main)){
   var script=SafeRelative(main.GetString()??"");
   if(!Script(script)||!files.Contains(script))throw new InvalidDataException("Missing or unsupported VISE entry: "+script);
  }
  var plugins=new HashSet<string>(Paths);
  if(m.TryGetProperty("plugins",out var list))foreach(var node in list.EnumerateArray()){
   var file=SafeRelative(node.GetString()??"");
   if(!Binary(file)||!files.Contains(file)||Protected(Path.GetFileName(file)))throw new InvalidDataException("Missing or protected VISE plugin: "+file);
   plugins.Add(file);
  }
  if(plugins.Count==0&&!m.TryGetProperty("entry",out _))throw new InvalidDataException("VISE manifest has no entry or plugin.");
  if(files.Any(x=>Binary(x)&&!plugins.Contains(x)))throw new InvalidDataException("Unexpected plugin outside the VISE manifest.");
 }
 static List<Part> ViseLayout(Dictionary<string,ZipArchiveEntry> entries,string manifest,Profile p,string stage,string? expected){
  var entry=entries[manifest];
  if(entry.Length>262144)throw new InvalidDataException("Oversized VISE manifest.");
  using var stream=entry.Open();
  var m=ReadManifest(stream);
  var id=m.GetProperty("id").GetString()??"";
  var prefix=Path.GetDirectoryName(manifest)!;
  if(!Paths.Equals(Path.GetFileName(prefix),id)||!Paths.Equals(Path.GetFileName(Path.GetDirectoryName(prefix)),"packages"))
   throw new InvalidDataException("Expected packages/<id>/vise.mod.json matching the manifest ID.");
  var root=PackageDir(p,id,true);
  if(expected!=null&&!Paths.Equals(Path.Combine(root,Manifest),expected))throw new InvalidDataException("VISE package does not match the selected update.");
  var result=new List<Part>();
  foreach(var path in entries.Keys){
   if(!path.StartsWith(prefix+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unexpected file outside the VISE package: "+path);
   var rel=path[(prefix.Length+1)..];
   var key=Path.Combine(root,rel);Guard(key);
   result.Add(new(Path.Combine(stage,path),key,Binary(path)){PackageId=id});
  }
  CheckContents(m,result.Select(x=>Path.GetRelativePath(root,x.Key)));
  return result;
 }
 static IEnumerable<string> PackageFiles(string root,int depth=0){
  Guard(root);
  if(depth>14)throw new IOException("Package path too deep.");
  foreach(var path in Directory.EnumerateFileSystemEntries(root)){
   Guard(path);
   if(Directory.Exists(path)){foreach(var file in PackageFiles(path,depth+1))yield return file;}
   else yield return path;
  }
 }
 void ReadPackages(Profile p){
  foreach(var active in new[]{true,false}){
   var parent=Path.GetDirectoryName(PackageDir(p,"sample",active))!;
   Guard(parent);if(!Directory.Exists(parent))continue;
   foreach(var dir in Directory.EnumerateDirectories(parent)){
    if(Path.GetFileName(dir).StartsWith('.'))continue;
    try{
     var file=Path.Combine(dir,Manifest);Guard(file);
     if(!File.Exists(file)||new FileInfo(file).Length>262144)continue;
     using var stream=File.OpenRead(file);
     var m=ReadManifest(stream);
     var id=m.GetProperty("id").GetString()??"";
     if(!Paths.Equals(dir,PackageDir(p,id,active)))continue;
     var key=Path.Combine(PackageDir(p,id,true),Manifest);
     var info=cfg.Data.GetValueOrDefault(key)??new();
     var version=TextField(m,"version");
     var name=TextField(m,"name");
     var item=new Item{PackageId=id,Name=name==""?id:name,PathName=file,Key=key,Enabled=active,Switch=Visibility.Visible,
      Repo=info.Repo,Version=version==""?info.Version:version,Hash=info.Hash,Detail="VISE   /   "+id+"   /   "+version};
     item.BaseDetail=item.Detail;item.Status();installed.Add(item);
    }catch(Exception ex){Say("VISE package skipped / "+ex.Message);}
   }
  }
 }
 static string PackageTrash(Profile p)=>Path.Combine(TrashRoot(p),"VISE");
 static string ArchivePackage(Profile p,string dir,string id){
  if(!Paths.Equals(dir,PackageDir(p,id,true))&&!Paths.Equals(dir,PackageDir(p,id,false)))throw new IOException("Unexpected package path.");
  var trash=PackageTrash(p);Guard(trash);Guard(dir);
  Directory.CreateDirectory(trash);
  var backup=Path.Combine(trash,Guid.NewGuid().ToString("N")+"-"+id);
  Directory.Move(dir,backup);return backup;
 }
 static IEnumerable<DeletedMod> ArchivedPackages(Profile p){
  var trash=PackageTrash(p);Guard(trash);
  if(!Directory.Exists(trash))yield break;
  foreach(var dir in Directory.EnumerateDirectories(trash)){
   var name=Path.GetFileName(dir);
   if(!Regex.IsMatch(name,@"^[a-f0-9]{32}-[\w.-]+$"))continue;
   Guard(dir);
   yield return new(dir,name[33..],"VISE",Directory.GetLastWriteTime(dir).ToString("yyyy-MM-dd HH:mm:ss"));
  }
 }
 static void RestorePackage(Profile p,DeletedMod row,bool purge){
  if(!ArchivedPackages(p).Contains(row))throw new IOException("Package changed. Refresh Trash.");
  var off=PackageDir(p,row.Name,false);
  if(purge){_ = PackageFiles(row.PathName).Count();Directory.Delete(row.PathName,true);return;}
  if(Directory.Exists(PackageDir(p,row.Name,true))||Directory.Exists(off))throw new IOException("Another copy of this package exists.");
  EnsureParent(off,[]);Directory.Move(row.PathName,off);
 }
 static string VerifyPackage(Profile p,Item item){
  var current=PackageDir(p,item.PackageId,item.Enabled);
  Guard(current);
  if(!Paths.Equals(item.PathName,Path.Combine(current,Manifest))||!File.Exists(item.PathName)||Directory.Exists(PackageDir(p,item.PackageId,!item.Enabled)))
   throw new IOException("Package moved or duplicate detected. Refresh before continuing.");
  return current;
 }
 async Task<bool> ScanPackage(Item item,bool enable,List<(string Name,string Hash)>? batch=null){
  var dir=Path.GetDirectoryName(item.PathName)!;
  var files=PackageFiles(dir).Take(ArchiveEntryLimit+1).ToArray();
  if(files.Length>ArchiveEntryLimit)throw new IOException("Package exceeds scan limit.");
  JsonElement manifest;
  using(var stream=File.OpenRead(item.PathName))manifest=ReadManifest(stream);
  if(!Paths.Equals(TextField(manifest,"id"),item.PackageId))throw new IOException("Package ID changed.");
  CheckContents(manifest,files.Select(x=>Path.GetRelativePath(dir,x)));
  var checkedFiles=new Dictionary<string,string>(Paths);
  foreach(var file in files){
   var hash=await FileHashAsync(file);
   checkedFiles.Add(file,hash);
   if(Paths.Equals(file,item.PathName)&&item.Hash!=""&&!Paths.Equals(hash,item.Hash))throw new IOException("VISE manifest changed.");
   if(!Binary(file))continue;
   Validate(file);
  }
  var native=checkedFiles.Where(x=>Binary(x.Key)||Paths.Equals(x.Key,item.PathName)).Select(x=>(Path.GetFileName(x.Key),x.Value));
  if(batch!=null)batch.AddRange(native);
  else if(!await CheckBatch(native))return false;
  if(!checkedFiles.Keys.ToHashSet(Paths).SetEquals(PackageFiles(dir))||checkedFiles.Any(x=>Digest(x.Key)!=x.Value))throw new IOException("Package changed during scan.");
  return true;
 }
 async Task TogglePackage(Profile p,Item item){
  var dir=VerifyPackage(p,item);
  if(!item.Enabled&&!await ScanPackage(item,true))return;
  if(Ready()!=p||dir!=VerifyPackage(p,item))throw new IOException("Profile changed.");
  var dest=PackageDir(p,item.PackageId,!item.Enabled);
  EnsureParent(dest,[]);Directory.Move(dir,dest);
 }
 void CommitPackage(Profile p,List<Part> parts,string repo,string tag,Item? target,Action save,bool activate=false){
  var id=parts[0].PackageId;
  var root=PackageDir(p,id,true);
  var off=PackageDir(p,id,false);
  var destination=activate?root:off;
  Guard(root);Guard(off);
  if(target==null&&(Directory.Exists(root)||Directory.Exists(off)))throw new IOException("Package already installed. Use Review update.");
  if(target!=null&&(target.PackageId!=id||target.Repo!=repo))throw new IOException("Different package or source.");
  var key=Path.Combine(root,Manifest);
  var prior=cfg.Data.GetValueOrDefault(key);
  var priorMatches=cfg.Comparisons;
  var work=Path.Combine(PackageRoot(p),".disabled",".stage-"+Guid.NewGuid().ToString("N"));
  Guard(work);Directory.CreateDirectory(work);
  string? backup=null,old=null;bool moved=false;
  try{
   foreach(var part in parts){
    var rel=SafeRelative(Path.GetRelativePath(root,part.Key));
    var dest=Path.Combine(work,rel);
    EnsureParent(dest,[]);File.Copy(part.Source,dest);
    if(Digest(dest)!=part.Hash)throw new IOException("Package changed during staging.");
   }
   if(target!=null){
    old=VerifyPackage(p,target);
    if(target.Hash!=""&&!Paths.Equals(Digest(target.PathName),target.Hash))throw new IOException("Modified VISE manifest.");
    backup=ArchivePackage(p,old,id);
   }
   Directory.Move(work,destination);moved=true;
   cfg.Comparisons=priorMatches.Where(m=>!Paths.Equals(m.Key,key)).ToList();
   cfg.Data[key]=new(repo,tag,parts.Single(x=>Paths.Equals(x.Key,key)).Hash);save();
  }catch{
   cfg.Comparisons=priorMatches;
   if(prior!=null)cfg.Data[key]=prior;else cfg.Data.Remove(key);
   if(moved)Directory.Move(destination,work);
   if(backup!=null)Directory.Move(backup,old!);
   throw;
  }finally{if(Directory.Exists(work))Directory.Delete(work,true);}
 }
}
