using System.Text;
using System.Net;
partial class Manager{
 const string CatalogKey="MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEDjdxad/jf36ggIbQbehF43FWMLwm87lOWmqnYr0gbbho3ek5bnDaPxmOx7Zr04L2nGLuqSRRitAtsdRthx7D0Q==";
 const string CatalogUrl="https://raw.githubusercontent.com/TerZenn/ViceForge-Catalog/main/launchers.json";
 record ForkReview(string Name,string Repo,string Family,string Tag,string Package,string Sha256,string[] ExeHashes,DateOnly Reviewed,string Test,bool StartupPassed,bool ReportsClear,HardwareRule? Requirements=null);
 record LauncherList(int Revision,string[] Enabled,ForkReview[] Forks);
 static Source[] Builtins=>Sources.Where(s=>s.Repo is "ClemEsBot1/vodka-continued" or "larp-more-better/larp-more-better" or "TrustNo1/Darner" or "SandBar-developer/VIctory-SandBar").ToArray();
 static Source[] VerifyList(string json,int minimum,out int revision,string key=CatalogKey){
  using var doc=JsonDocument.Parse(json);
  var raw=doc.RootElement.GetProperty("payload");
  using var verifier=ECDsa.Create();
  verifier.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key),out _);
  if(!verifier.VerifyData(Encoding.UTF8.GetBytes(raw.GetRawText()),doc.RootElement.GetProperty("signature").GetBytesFromBase64(),HashAlgorithmName.SHA256))
   throw new IOException("Invalid launcher list signature.");
  var list=raw.Deserialize<LauncherList>()!;
  revision=list.Revision;
  if(revision<minimum||list.Forks.Length>50)throw new IOException("Outdated or oversized launcher list.");
  var result=Builtins.Where(x=>list.Enabled.Contains(x.Repo)).ToList();
  if(result.Count!=list.Enabled.Length)throw new IOException("Unknown built-in launcher.");
  foreach(var f in list.Forks){
   bool Hex(string value)=>Regex.IsMatch(value,@"\A[0-9a-fA-F]{64}\z");
   if(f.Requirements is {Valid:false}||!f.StartupPassed||!f.ReportsClear||string.IsNullOrWhiteSpace(f.Test)||f.Reviewed==default||f.Reviewed>DateOnly.FromDateTime(DateTime.UtcNow)||
      !Hex(f.Sha256)||f.ExeHashes.Length is 0 or >64||!f.ExeHashes.All(Hex)||
      !Regex.IsMatch(f.Name,@"\A[A-Za-z0-9][A-Za-z0-9 _-]{1,55}[A-Za-z0-9]\z")||
      !Regex.IsMatch(f.Repo,@"\A[A-Za-z0-9_-]+/[A-Za-z0-9_-][A-Za-z0-9_.-]*\z")||
      !Regex.IsMatch(f.Tag,@"\A[vV0-9a-zA-Z][\w.+-]{0,99}\z")||
      !Regex.IsMatch(f.Package,@"\A[A-Za-z0-9][A-Za-z0-9._ ()+-]{0,120}\.(zip|exe)\z",RegexOptions.IgnoreCase)||
      !Profile.Runners.Values.Contains(f.Family)||Sources.Concat(result).Any(s=>Paths.Equals(s.Repo,f.Repo)||Paths.Equals(s.Name,f.Name)))
    throw new IOException("Incomplete or conflicting launcher review.");
   result.Add(new Source(f.Name,f.Repo,f.Family,Regex.Escape(f.Package),false,f));
  }
  return result.ToArray();
 }
 Source[] activeSources=Builtins;
 readonly HashSet<Source> blockedSources=new();
 int catalogRevision;
 bool catalogOnline;
 const string RunnerWarning="Vice Forge has not verified this runner for malware. Check the VirusTotal results and install only if you trust the publisher. You can cancel and choose another runner.";
 static Source[] OptionalRunners=>Sources.Where(s=>s.Unreviewed).ToArray();
 Source[] RunnerSources=>activeSources.Concat(OptionalRunners.Where(o=>!activeSources.Any(a=>Paths.Equals(a.Site,o.Site)))).ToArray();
 bool Available(Source s)=>(s.Unreviewed?OptionalRunners.Contains(s):activeSources.Contains(s))&&!blockedSources.Contains(s);
 static bool Blocked(Exception ex)=>ex is System.Net.Http.HttpRequestException{StatusCode:HttpStatusCode.UnavailableForLegalReasons};
 async Task RefreshCatalog(){
  string cache=Path.Combine(Path.GetDirectoryName(Settings)!,"launchers.signed.json");
  catalogOnline=false;
  if(catalogRevision==0&&File.Exists(cache)){
   try{
    Guard(cache);
    if(new FileInfo(cache).Length>262144)throw new IOException("Oversized launcher list.");
    var cached=VerifyList(File.ReadAllText(cache),1,out var revision);
    activeSources=cached;catalogRevision=revision;
   }catch(Exception ex){Say("Ignoring invalid cached launcher list / "+ex.Message);}
  }
  try{
   using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
   var json=await Http.GetStringAsync(CatalogUrl,timeout.Token);
   if(Encoding.UTF8.GetByteCount(json)>262144)throw new IOException("Oversized launcher list.");
   var next=VerifyList(json,Math.Max(1,catalogRevision),out var revision);
   if(revision>catalogRevision){
    activeSources=next;catalogRevision=revision;
    Guard(cache);Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
    var temp=cache+"."+Guid.NewGuid().ToString("N");
    try{File.WriteAllText(temp,json);File.Move(temp,cache,true);}finally{if(File.Exists(temp))File.Delete(temp);}
   }
   catalogOnline=true;
  }catch(Exception ex){Say("Launcher list unavailable / "+ex.Message+" / Fork downloads paused.");}
  foreach(var s in releasesByBuild.Keys.Where(s=>!Available(s)||s.Review!=null&&!catalogOnline).ToArray())releasesByBuild.Remove(s);
  foreach(var s in buildErrors.Keys.Where(s=>!Available(s)).ToArray())buildErrors.Remove(s);
 }
 static void CheckExecutables(Source s,IEnumerable<string> hashes){
  if(s.Review is {} review&&!hashes.OrderBy(x=>x,Paths).SequenceEqual(review.ExeHashes.OrderBy(x=>x,Paths),Paths))
   throw new IOException("Launcher executables differ from the reviewed build.");
 }
}
