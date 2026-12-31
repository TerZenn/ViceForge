using Org.BouncyCastle.Math.EC.Rfc8032;

partial class Item {
 public string AvId="", Project="", Alias="";
 public List<string> Plugins=[];
 public bool Live;
 public bool Tracks(string key)=>Repo==key||AvId!=""&&key=="aviary:"+AvId;
}
partial class Manager {
 const string RegistryRoot="https://raw.githubusercontent.com/CrumbleCode/aVIary-registry/";
 const string RegistryRef="https://api.github.com/repos/CrumbleCode/aVIary-registry/git/ref/heads/published";
 const string RegistryKey="KKw72u6HhVBbzhwQ3R2Joe+0QqtFpDpha4jct1qmIPM=";
 record RegistryEntry(Item Row,ReleaseData Release){
  public List<(string Hash,string Tag)> Previous=[];
  public List<ReleaseData> Archives=[];
 }
 List<RegistryEntry> verified=[];
 record RegistryAsset(string Id,string FileName,string Link,long Bytes,string Checksum):Asset(FileName,Link,Bytes,"sha256:"+Checksum);
 Dictionary<string,ReleaseData> registry=new();
 static bool Supported(string key)=>ValidRepo(key)||GitLab(key)||key.StartsWith("aviary:",StringComparison.Ordinal);
 static bool RegistryAllowed(Asset a,string key){
  if(a is not RegistryAsset file||key!="aviary:"+file.Id||a.size is <=0 or >1073741824||
     !Regex.IsMatch(a.digest??"",@"\Asha256:[a-fA-F0-9]{64}\z"))return false;
  var match=Regex.Match(a.browser_download_url,@"\Ahttps://(?:github\.com|git\.gtahub\.st)/[\w.-]+/[\w.-]+/releases/download/[\w.+-]+/([a-zA-Z0-9_-][a-zA-Z0-9_.-]*\.(?:zip|7z|dll|asi))\z",RegexOptions.IgnoreCase);
  return match.Success&&match.Groups[1].Value==a.name&&!Regex.IsMatch(a.browser_download_url,@"/\.{1,2}/");
 }
 static List<RegistryEntry> VerifyIndex(byte[] bytes,string signature){
  var sig=Convert.FromBase64String(signature.Trim());
  if(sig.Length!=64||!Ed25519.Verify(sig,0,Convert.FromBase64String(RegistryKey),0,bytes,0,bytes.Length))
   throw new InvalidDataException("Invalid aVIary signature.");
  using var doc=JsonDocument.Parse(bytes);
  var root=doc.RootElement;
  if(root.GetProperty("schema").GetInt32()!=1)throw new InvalidDataException("Unknown registry format.");
  var entries=new List<RegistryEntry>();
  string Field(JsonElement obj,string name)=>obj.ValueKind==JsonValueKind.Object&&obj.TryGetProperty(name,out var field)?field.ToString():"";
  Version Number(JsonElement v)=>Version.TryParse(Regex.Match(Field(v,"version"),@"\d+(?:\.\d+){1,3}").Value,out var n)?n:new Version();
  foreach(var m in root.GetProperty("mods").EnumerateArray()){
   var id=Field(m,"id");
   if(!Regex.IsMatch(id,@"\A[\w-][\w.-]{0,159}\z"))continue;
   var row=new Item{Description=SummaryText(m),AvId=id,Repo="aviary:"+id,Name=Field(m,"name"),State="Listing only",Detail=Field(m,"author")};
   if(m.TryGetProperty("images",out var images)&&images.ValueKind==JsonValueKind.Array)row.Art=images.EnumerateArray().FirstOrDefault().ToString();
   if(m.TryGetProperty("requires",out var deps)&&deps.ValueKind==JsonValueKind.Array)
    row.Hints=string.Join(", ",deps.EnumerateArray().Select(d=>Field(d,"id")+" "+Field(d,"min")));
   var v=m.GetProperty("versions").EnumerateArray().Where(x=>!Field(x,"available").Equals("false",StringComparison.OrdinalIgnoreCase))
    .OrderByDescending(Number).ThenByDescending(x=>Field(x,"released")).FirstOrDefault();
   row.Stats=Ranking.Read(m,v);
   Asset[] assets=[];
   if(v.ValueKind==JsonValueKind.Object&&v.TryGetProperty("asset",out var a)){
    var url=Field(a,"url");
    long.TryParse(Field(a,"size"),out var size);
    var asset=new RegistryAsset(id,url.Split('/').Last(),url,size,Field(a,"sha256"));
    row.Project=Regex.Match(url,@"^https://((?:github\.com|git\.gtahub\.st)/[^/]+/[^/]+)/").Groups[1].Value;
    if(RegistryAllowed(asset,row.Repo)){assets=[asset];row.State=Field(v,"version");}
   }
   var notes=(row.Hints==""?"":"Requires "+row.Hints+"\n")+(v.ValueKind==JsonValueKind.Object&&v.TryGetProperty("changelog",out var log)?Field(log,"en"):"");
   if(v.ValueKind==JsonValueKind.Object&&v.TryGetProperty("install",out var install)&&install.ValueKind==JsonValueKind.Array)
    row.Plugins=install.EnumerateArray().Select(x=>Field(x,"from").Split('/').Last()).Where(n=>Binary(n)||ScriptEntry(n)).ToList();
   var entry=new RegistryEntry(row,new(Field(v,"version"),notes,assets));
   foreach(var version in m.GetProperty("versions").EnumerateArray()){
    if(Field(version,"available").Equals("false",StringComparison.OrdinalIgnoreCase)||!version.TryGetProperty("asset",out var releaseAsset))continue;
    var hash=Field(releaseAsset,"sha256");
    var link=Field(releaseAsset,"url");
    if(Nested(link)&&long.TryParse(Field(releaseAsset,"size"),out var bytesCount)){
     var file=new RegistryAsset(id,link.Split('/').Last(),link,bytesCount,hash);
     if(RegistryAllowed(file,row.Repo))entry.Archives.Add(new(Field(version,"version"),"",[file]));
    }
    if(hash.Length==64&&Binary(Field(releaseAsset,"url")))entry.Previous.Add((hash,Field(version,"version")));
   }
   entries.Add(entry);
  }
  if(entries.Count==0||entries.DistinctBy(x=>x.Row.AvId).Count()!=entries.Count)throw new InvalidDataException("Invalid registry entries.");
  return entries;
 }
 static List<Item> Merge(List<Item> pw,List<RegistryEntry> av){
  string Project(Item x)=>x.Project.TrimEnd('/').ToLowerInvariant() switch{
   "git.gtahub.st/draco/vicex"=>"github.com/dracozs/vicex",
   var path=>path
  };
  string Title(string name)=>SearchKey(Regex.Replace(name,@"(?i)\bGTA\s*(VI|6)\b",""));
  foreach(var x in pw)x.Project=x.Detail;
  var result=pw.ToList();
  var groups=av.GroupBy(e=>Project(e.Row)).ToDictionary(g=>g.Key,g=>g.Count());
  foreach(var entry in av){
   var a=entry.Row;
   var project=Project(a);
   var candidates=pw.Where(x=>project!=""&&Project(x)==project).ToArray();
   bool SameTitle(Item x)=>Title(x.Name)!=""&&Title(x.Name)==Title(a.Name)||SearchKey(x.ListingId)==SearchKey(a.AvId);
   if(candidates.Length>1||groups[project]>1)candidates=candidates.Where(SameTitle).ToArray();
   if(candidates.Length==0&&project!=""){
    var owner=SearchKey(project.Split('/')[1]);
    candidates=pw.Where(x=>SameTitle(x)&&owner!=""&&SearchKey(Project(x).Split('/').ElementAtOrDefault(1)??"")==owner).ToArray();
   }
   if(candidates.Length!=1||candidates[0].AvId!=""){result.Add(a);continue;}
   var p=candidates[0];
   if(p.Description=="")p.Description=a.Description;
   p.Stats=p.Stats.Merge(a.Stats);p.AvId=a.AvId;p.Plugins=a.Plugins;p.Alias=a.Name;
   if(p.Art=="")p.Art=a.Art;
   if(p.Hints=="")p.Hints=a.Hints;
   if((!Supported(p.Repo)||!p.Live)&&a.Live&&entry.Release.assets.Length>0){
    p.Repo=a.Repo;p.State=a.State;p.Live=true;
   }
  }
  foreach(var group in result.GroupBy(x=>SearchKey(x.Name)).Where(g=>g.Count()>1))
   foreach(var x in group){x.Alias=x.Name+" "+x.Alias;x.Name+=" ("+(x.Project.Split('/').ElementAtOrDefault(1)??x.Detail)+")";}
  foreach(var x in result){
   var sources=x.AvId==""?"Portwatch":x.ListingId==""?"aVIary":"Portwatch + aVIary";
   x.Detail=sources+"   /   "+x.Detail;
   if(!x.Live)x.State="Cached";
  }
  return result.OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToList();
 }
 // Branch URLs can be cached independently. Never mix files across attempts.
 static async Task<(byte[] Bytes,string Signature,List<RegistryEntry> Entries)> RegistryPair(System.Net.Http.HttpClient client,string revision,string suffix=""){
  var url=RegistryRoot+revision+"/index.json";
  var index=client.GetByteArrayAsync(url+suffix);
  var signature=client.GetStringAsync(url+".sig"+suffix);
  await Task.WhenAll(index,signature).ConfigureAwait(false);
  var bytes=await index;
  var sig=await signature;
  var entries=await Task.Run(()=>VerifyIndex(bytes,sig)).ConfigureAwait(false);
  return (bytes,sig,entries);
 }
 static async Task<(byte[] Bytes,string Signature,List<RegistryEntry> Entries)> FetchRegistry(System.Net.Http.HttpClient client,Action<string> log){
  try{return await RegistryPair(client,"published");}
  catch(Exception ex) when(ex is InvalidDataException or FormatException){
   log("aVIary verification failed. Retrying both files from one revision.");
  }
  string revision;
  try{
   using var doc=JsonDocument.Parse(await client.GetByteArrayAsync(RegistryRef));
   revision=doc.RootElement.GetProperty("object").GetProperty("sha").GetString()??"";
   if(!Regex.IsMatch(revision,@"\A[0-9a-f]{40}(?:[0-9a-f]{24})?\z"))
    throw new InvalidDataException("Invalid aVIary revision.");
  }catch(Exception ex) when(ex is System.Net.Http.HttpRequestException or TaskCanceledException){
   log("aVIary revision lookup unavailable. Requesting a fresh signed pair.");
   return await RegistryPair(client,"published","?refresh="+Guid.NewGuid().ToString("N"));
  }
  return await RegistryPair(client,revision);
 }
 async Task<List<RegistryEntry>> ReadRegistry(){
  var path=Cache+".aviary";
  try{
   var (bytes,sig,entries)=await FetchRegistry(Http,message=>Say(message));
   foreach(var e in entries)e.Row.Live=true;
   try{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    await File.WriteAllBytesAsync(path,bytes);await File.WriteAllTextAsync(path+".sig",sig);
   }catch(Exception e){Say("Registry cache unavailable / "+e.Message);}
   return entries;
  }catch(Exception e){
   Say("aVIary unavailable / "+e.Message);
   try{if(File.Exists(path)&&new FileInfo(path).Length<=32000000)return await Task.Run(()=>VerifyIndex(File.ReadAllBytes(path),File.ReadAllText(path+".sig")));}
   catch(Exception err){Say("aVIary cache rejected / "+err.Message);}
   return [];
  }
 }
}
