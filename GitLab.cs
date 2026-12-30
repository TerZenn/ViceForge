using System.Net;
using System.Net.Http;
partial class Manager {
 static bool LabPath(string path)=>path.Length<=255 && path.Contains('/') &&
  path.Split('/').All(s=>Regex.IsMatch(s,@"\A[A-Za-z0-9_][A-Za-z0-9_.-]*\z"));
 static bool LabName(string name)=>Regex.IsMatch(name,@"\A[a-z0-9_-][a-z0-9_ .()-]{0,135}\.(zip|7z|dll|asi)\z",RegexOptions.IgnoreCase);
 record LabAsset(string Project,long Id,Uri Link,Uri? Checksum)
  :Asset(Uri.UnescapeDataString(Link.Segments.Last()),Link.AbsoluteUri,0,null);

 static bool LabUrl(Uri u,string repo,long id){
  if(id<=0||u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo!=""||u.Host!="gitlab.com"||u.Fragment!="")return false;
  var path=u.AbsolutePath;
  if(Regex.IsMatch(path,@"%(?!20)",RegexOptions.IgnoreCase))return false;
  return path.StartsWith($"/api/v4/projects/{id}/packages/generic/",StringComparison.Ordinal)
   ||path.StartsWith($"/-/project/{id}/uploads/",StringComparison.Ordinal)
   ||path.StartsWith("/"+repo[11..]+"/-/uploads/",StringComparison.OrdinalIgnoreCase)
   ||path.StartsWith("/"+repo[11..]+"/-/raw/",StringComparison.OrdinalIgnoreCase);
 }
 static ReleaseData LabRelease(string repo,long id,JsonElement root){
  var tag=root.GetProperty("tag_name").GetString()??throw new InvalidDataException("Missing GitLab release tag.");
  var description=root.TryGetProperty("description",out var desc)?desc.ToString():"";
  var urls=new HashSet<Uri>();
  void Add(string raw){
   raw=raw.Trim();
   if(raw.StartsWith("/uploads/",StringComparison.Ordinal))raw=$"https://gitlab.com/-/project/{id}"+raw;
   else if(raw.StartsWith("/")&&!raw.StartsWith("//"))raw="https://gitlab.com"+raw;
   if(!Uri.TryCreate(raw,UriKind.Absolute,out var u)||u.Scheme!="https"||u.Host!="gitlab.com"||!u.IsDefaultPort||u.UserInfo!=""||u.Fragment!="")return;
   foreach(var prefix in new[]{"/"+repo[11..]+"/uploads/","/"+repo[11..]+"/-/uploads/"}){
    if(u.AbsolutePath.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
     u=new Uri($"https://gitlab.com/-/project/{id}/uploads/"+u.AbsolutePath[prefix.Length..]);
   }
   if(LabUrl(u,repo,id))urls.Add(u);
  }
  if(root.TryGetProperty("assets",out var assets)&&assets.TryGetProperty("links",out var links)&&links.ValueKind==JsonValueKind.Array)
   foreach(var link in links.EnumerateArray()){
    Add(FieldOf(link,"url"));Add(FieldOf(link,"direct_asset_url"));
   }
  foreach(Match m in Regex.Matches(description,@"(?:\]\(\s*<?|href\s*=\s*[""']|(?<!\S)<)(?<url>(?:https://gitlab\.com/|/(?!/))[^""'<>\s)]+)",RegexOptions.IgnoreCase))
   Add(m.Groups["url"].Value);
  var files=urls.Where(u=>LabName(Uri.UnescapeDataString(u.Segments.Last())))
   .Select(u=>new LabAsset(repo,id,u,urls.FirstOrDefault(c=>c.AbsolutePath==u.AbsolutePath+".sha256"))).ToArray();
  return new ReleaseData(tag,description,files);
 }
 async Task<ReleaseData> GitLabLatest(string repo)=>(await LabHistory(repo,1))[0];
 async Task<ReleaseData[]> LabHistory(string repo,int limit){
  var project=Uri.EscapeDataString(repo[11..]);
  const string api="https://gitlab.com/api/v4/projects/";
  using var info=await Http.GetAsync(api+project);
  info.EnsureSuccessStatusCode();
  using var doc=JsonDocument.Parse(await info.Content.ReadAsStreamAsync());
  var id=doc.RootElement.GetProperty("id").GetInt64();
  if(id<=0||!string.Equals(doc.RootElement.GetProperty("path_with_namespace").GetString(),repo[11..],StringComparison.OrdinalIgnoreCase))
   throw new InvalidDataException("GitLab project does not match Portwatch.");
  using var res=await Http.GetAsync(api+id+"/releases?per_page="+limit);
  if(res.StatusCode==HttpStatusCode.NotFound)throw new Exception("No public GitLab release for "+repo);
  res.EnsureSuccessStatusCode();
  using var release=JsonDocument.Parse(await res.Content.ReadAsStreamAsync());
  if(release.RootElement.GetArrayLength()==0)throw new InvalidDataException("No public GitLab releases for "+repo);
  return release.RootElement.EnumerateArray().Select(x=>LabRelease(repo,id,x)).ToArray();
 }
 static async Task FetchLab(LabAsset file,Uri url,Stream output,long limit,PackTransfer? pack){
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(pack?.Token??default);
  var ct=timeout.Token;
  if(!LabUrl(url,file.Project,file.Id))throw new InvalidDataException("Unexpected GitLab asset URL.");
  for(int hop=0;hop<4;hop++){
   using var res=await AssetResponse(url,timeout,pack);
   if((int)res.StatusCode is >=300 and <400 && res.Headers.Location!=null){
    url=new Uri(url,res.Headers.Location);
    if(!LabUrl(url,file.Project,file.Id))throw new InvalidDataException("Unapproved GitLab redirect to "+url.Host);
    continue;
   }
   res.EnsureSuccessStatusCode();
   var length=res.Content.Headers.ContentLength;
   if(res.StatusCode!=HttpStatusCode.OK||length>limit||res.Content.Headers.ContentType?.MediaType=="text/html")
    throw new InvalidDataException("Invalid GitLab response or oversized download.");
   using var stream=await res.Content.ReadAsStreamAsync(ct);
   var buffer=new byte[81920];
   int n;
   while((n=await stream.ReadAsync(buffer,ct))>0){
    if(output.Length+n>limit)throw new InvalidDataException("GitLab download exceeds size limit.");
    await output.WriteAsync(buffer.AsMemory(0,n),ct);
   }
   if(output.Length==0||length.HasValue&&length!=output.Length)throw new InvalidDataException("Incomplete GitLab download.");
   return;
  }
  throw new InvalidDataException("Too many GitLab redirects.");
 }
 static async Task DownloadLab(LabAsset file,string path,long limit=1073741824,PackTransfer? pack=null){
  if(!Allowed(file,file.Project))throw new InvalidDataException("Invalid GitLab asset.");
  using(var output=File.Open(path,FileMode.CreateNew,FileAccess.Write))
   await FetchLab(file,file.Link,output,limit,pack);
  if(file.Checksum==null)return;
  using var checksum=new MemoryStream();
  await FetchLab(file,file.Checksum,checksum,4096,pack);
  var expected=System.Text.Encoding.UTF8.GetString(checksum.ToArray()).Trim().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
  if(!string.Equals(expected,await Task.Run(()=>Digest(path)),StringComparison.OrdinalIgnoreCase))
   throw new InvalidDataException("GitLab release checksum mismatch.");
 }
}
