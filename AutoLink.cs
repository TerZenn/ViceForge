using System.IO.Compression;

partial class Manager {
 static bool DigestMatches(Asset file,string hash)=>string.Equals(file.digest,"sha256:"+hash,StringComparison.OrdinalIgnoreCase);
 static bool ZipMatches(string path,string name,long length,string hash){
  using var zip=ZipFile.OpenRead(path);
  if(zip.Entries.Count>2048||length>64*1024*1024)return false;
  var candidates=zip.Entries.Where(x=>Paths.Equals(x.Name,name)&&x.Length==length).Take(2).ToArray();
  if(candidates.Length!=1)return false;
  using var input=candidates[0].Open();
  using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
  byte[] block=new byte[81920];long total=0;int read;
  while((read=input.Read(block))>0){
   if((total+=read)>length)return false;
   digest.AppendData(block,0,read);
  }
  return total==length&&Paths.Equals(Convert.ToHexString(digest.GetHashAndReset()),hash);
 }
 static List<(string Repo,string Tag)> ExactLinks(IEnumerable<RegistryEntry> entries,string hash)=>
  entries.SelectMany(e=>e.Previous.Where(p=>Paths.Equals(p.Hash,hash)).Select(p=>(e.Row.Repo,p.Tag))).Distinct().ToList();
 bool autoReady,linkQueued,matching,linkPending;
 bool NeedsLink(Item m)=>!m.Core&&(m.Repo==""||cfg.Data.GetValueOrDefault(m.Key)?.Inferred==true);
 void QueueLinks(){
  if(!autoReady||linkQueued||matching||!installed.Any(NeedsLink))return;
  if(busy){linkPending=true;return;}
  linkQueued=true;
  Dispatcher.InvokeAsync(async ()=>{
   linkQueued=false;
   if(busy){linkPending=true;return;}
   if(profile==null||!installed.Any(NeedsLink))return;
   await Run(async ()=>{
    if(DateTime.UtcNow>=freshUntil)await Load();
    else await AutoLink(false);
   });
  },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
 }
 static Item? UniqueListing(Item mod,IEnumerable<Item> source){
  var rows=source.Where(r=>r.Live&&Supported(r.Repo)&&MatchMod(mod,r)).ToList();
  var named=rows.Where(r=>r.Plugins.Contains(mod.Name,Paths)).ToList();
  var candidates=named.Count>0?named:rows;
  return candidates.Count==1?candidates[0]:null;
 }
 async Task AutoLink(bool deep=true,Action? persist=null){
  if(matching)return;
  matching=true;
  try{
  long budget=128*1024*1024;
  int linked=0,inferred=0;
  foreach(var mod in installed.Where(NeedsLink).ToList()){
   try{
    Guard(mod.PathName);
    using var handle=File.Open(mod.PathName,FileMode.Open,FileAccess.Read,FileShare.Read);
    var hash=Convert.ToHexString(await SHA256.HashDataAsync(handle));
    if(mod.Hash!=""&&!Paths.Equals(mod.Hash,hash))continue;
    var matches=ExactLinks(verified,hash);
    if(installed.Count(x=>Paths.Equals(x.Key,mod.Key))!=1)continue;
    if(matches.Count==0){
     var row=UniqueListing(mod,catalog);
     if(row==null)continue;
     if(mod.Repo==""){
      cfg.Data[mod.Key]=new(row.Repo,mod.Version,hash,true);
      mod.Repo=row.Repo;mod.Hash=hash;inferred++;
      Say($"Auto-linked {mod.Name} to {row.Repo} by name. Version not verified.");
     }
     if(!deep||mod.PackageId!="")continue;
     var key=registry.ContainsKey("aviary:"+row.AvId)?"aviary:"+row.AvId:row.Repo;
     var release=await Latest(key);
     foreach(var asset in release.assets.Where(a=>Allowed(a,key))){
      if(Binary(asset.name)&&DigestMatches(asset,hash)){matches.Add((key,release.tag_name));break;}
      if(!asset.name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||asset.digest==null||asset.size>budget)continue;
      budget-=asset.size;
      var temp=Directory.CreateTempSubdirectory("ViceForgeCompare-");
      try{
       var path=Path.Combine(temp.FullName,"package.zip");
       await Download(asset,path);
       if(vtKey!="")await Reputation(await FileHashAsync(path));
       if(await Task.Run(()=>ZipMatches(path,mod.Name,handle.Length,hash))){matches.Add((key,release.tag_name));break;}
      }finally{temp.Delete(true);}
     }
    }
    if(installed.Count(x=>Paths.Equals(x.Key,mod.Key))!=1||matches.Count!=1||matches[0].Tag=="")continue;
    var match=matches[0];
    cfg.Data[mod.Key]=new(match.Repo,match.Tag,hash);
    mod.Repo=match.Repo;mod.Version=match.Tag;mod.Hash=hash;
    linked++;Say($"Linked {mod.Name} to {match.Repo} {match.Tag} by SHA-256.");
   }catch(Exception e){Say("Could not match "+mod.Name+" / "+e.Message);}
  }
  if(linked+inferred>0){
   var selected=(Rows.SelectedItem as Item)?.Key;
   (persist??Save)();ReadLocal();Display();
   if(!online&&Rows.Items.Cast<Item>().FirstOrDefault(x=>x.Key==selected) is Item prior)Rows.SelectedItem=prior;
  }
  if(deep||linked+inferred>0)Say($"Matched {linked} by SHA-256. {installed.Count(x=>cfg.Data.GetValueOrDefault(x.Key)?.Inferred==true)} name matches awaiting verification.");
  }finally{matching=false;}
 }
}
