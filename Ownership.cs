partial class Manager{
 static bool Under(Profile p,string path){
  if(!Path.IsPathFullyQualified(path)||!Paths.Equals(path,Path.GetFullPath(path)))return false;
  return p.ManagedFolders().Any(f=>path.StartsWith(Path.Combine(p.Dir,f)+"\\",StringComparison.OrdinalIgnoreCase));
 }
 static bool PrivatePath(string path,string owner){
  var stem=Path.GetFileNameWithoutExtension(owner);
  if(stem.Length<3||Regex.IsMatch(stem,@"^(default|settings|config|common|shared|data|assets|scripts|plugins|mods|textures|locales|resources|lib|bin|cache|logs|stream)$",RegexOptions.IgnoreCase))return false;
  var root=Path.GetDirectoryName(owner)!;
  if(!path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))return false;
  var rel=Path.GetRelativePath(root,path).Split('\\');
  if(rel.Length>1)return Paths.Equals(rel[0],stem);
  var name=Path.GetFileNameWithoutExtension(path);
  return Paths.Equals(name,stem)||name.StartsWith(stem+"-",StringComparison.OrdinalIgnoreCase)||name.StartsWith(stem+".",StringComparison.OrdinalIgnoreCase);
 }
 static List<string> OwnersFor(string path,List<string> owners){
  var matches=owners.Where(o=>PrivatePath(path,o)).ToList();
  return matches.Count==1?matches:owners;
 }
 IEnumerable<string> ForeignClaims(Profile p){
  var file=Path.Combine(p.Dir,@"mods\ModStore\installed.json");
  if(!File.Exists(file))yield break;
  Guard(file);
  using var doc=JsonDocument.Parse(File.ReadAllBytes(file));
  foreach(var mod in doc.RootElement.GetProperty("mods").EnumerateArray()){
   foreach(var entry in mod.GetProperty("files").EnumerateArray())yield return Path.GetFullPath(Path.Combine(p.Dir,"mods",entry.GetProperty("path").GetString()!));
   if(mod.TryGetProperty("folders",out var folders))foreach(var dir in folders.EnumerateArray()){
    var rel=dir.ValueKind==JsonValueKind.String?dir.GetString():dir.GetProperty("path").GetString();
    yield return Path.GetFullPath(Path.Combine(p.Dir,"mods",rel!)).TrimEnd('\\')+"\\";
   }
  }
 }
 List<string> Exclusive(Profile p,Item it){
  var result=new List<string>();
  if(!cfg.Data.TryGetValue(it.Key,out var info)||info.Hash==""||!Paths.Equals(info.Hash,Digest(it.PathName)))return result;
  var claims=ForeignClaims(p).ToList();
  foreach(var record in cfg.Resources){
   var path=record.Path;
   if(OtherArchive(path,it.Key)||SharedSetup(path)||!record.Created||record.Owners.Count!=1||!Paths.Equals(record.Owners[0],it.Key)||!Under(p,path)||!PrivatePath(path,it.Key)||!ResourceFile(path)||!File.Exists(path))continue;
   if(claims.Any(c=>Paths.Equals(c,path)||c.EndsWith('\\')&&path.StartsWith(c,StringComparison.OrdinalIgnoreCase)))continue;
   if(installed.Any(other=>other!=it&&PrivatePath(path,other.Key)))continue;
   Guard(path);
   if((!ConfigFile(path)||cfg.Setups.Any(s=>s.Files.Any(f=>Paths.Equals(f.Path,path))))&&!Paths.Equals(record.Hash,Digest(path)))continue;
   result.Add(path);
  }
  result.AddRange(RecoveredPrivate(p,it,claims));
  return result.Distinct(Paths).OrderBy(x=>x,Paths).ToList();
 }
 static string Side(string token,string path)=>token+"."+ImageKey(path)+".data";
 void TrashGroup(Profile p,Item it,string stamp,List<string> extras,Action save){
  if(extras.Count==0){MoveToTrash(p,it,stamp);return;}
  if(!Exclusive(p,it).SequenceEqual(extras,Paths))throw new IOException("Ownership changed. Review the files again.");
  var token=MoveToTrash(p,it,stamp);
  var moved=new List<string>();
  try{
   foreach(var path in extras){
    Guard(path);File.Move(path,Side(token,path));moved.Add(path);
   }
   cfg.TrashFiles[token]=extras;save();
  }catch{
   cfg.TrashFiles.Remove(token);
   foreach(var path in moved)File.Move(Side(token,path),path);
   File.Move(token,it.PathName);throw;
  }
  TrimEmpty(cfg.CreatedFolders.Where(d=>Under(p,d)&&extras.Any(f=>f.StartsWith(d+"\\",StringComparison.OrdinalIgnoreCase))));
 }
 void RecoverGroup(Profile p,DeletedMod row,bool permanent,Action save){
  var token=row.PathName;Guard(token);
  if(!Deleted(p).Contains(row))throw new IOException("Trash changed.");
  var extras=cfg.TrashFiles.GetValueOrDefault(token)??[];
  var moved=new List<string>();var created=new List<string>();
  try{
   foreach(var path in extras){
    if(!Under(p,path)||!ResourceFile(path))throw new IOException("Unexpected companion path.");
    var source=Side(token,path);Guard(source);
    if(permanent){File.Delete(source);continue;}
    Guard(path);
    if(File.Exists(path)||Directory.Exists(path))throw new IOException("Restore conflict. Keeping existing file: "+path);
    EnsureParent(path,created);File.Move(source,path);moved.Add(path);
   }
   ChangeDeleted(p,row,permanent);
  }catch{
   foreach(var path in moved)File.Move(path,Side(token,path));
   TrimEmpty(created);throw;
  }
  if(cfg.TrashFiles.Remove(token))save();
 }
}
