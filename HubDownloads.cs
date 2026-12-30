using System.Net.Http;
partial class Manager{
 record HubFile(string Name,string Url,long Bytes,string? Checksum,long Id,HubFile? Sums=null):Asset(Name,Url,Bytes,Checksum);
 static long HubId(JsonElement node)=>long.TryParse(FieldOf(node,"id"),out long id)&&id>0?id:0;
 static HubFile? FindSums(Source s,JsonElement release,string tag){
  if(!s.Hub)return null;
  foreach(var a in release.GetProperty("assets").EnumerateArray()){
   var name=FieldOf(a,"name");
   if(!Paths.Equals(name,"SHA256SUMS.txt")&&!Paths.Equals(name,"SHA256SUMS"))continue;
   var link=s.Site+"/releases/download/"+tag+"/"+name;
   if(FieldOf(a,"browser_download_url")==link&&HubId(a)>0&&long.TryParse(FieldOf(a,"size"),out long size)&&size is >0 and <=131072)
    return new(name,link,size,null,HubId(a));
  }
  return null;
 }
 static string? BodyHash(string body,string name){
  var match=Regex.Match(body,@"(?im)^\s*[*]*sha-?256 of [\x60*]*"+Regex.Escape(name)+@"[\x60*]*\s*:\s*[\x60*]*([0-9a-f]{64})(?![0-9a-f])");
  return match.Success?"sha256:"+match.Groups[1].Value:null;
 }
 static async Task<Asset> ResolveChecksum(Asset file,string temp,CancellationToken token=default){
  if(file is not HubFile {Sums:{} sums}||file.digest!=null)return file;
  var path=Path.Combine(temp,"publisher-checksums.txt");
  await Download(sums,path,token:token);
  var matches=File.ReadLines(path).Select(line=>Regex.Match(line,@"^\s*([0-9a-fA-F]{64})\s+\*?(?:\./)?"+Regex.Escape(file.name)+@"\s*$"))
   .Where(m=>m.Success).ToArray();
  if(matches.Length!=1)throw new InvalidDataException("Expected one publisher checksum for "+file.name+". Download stopped.");
  return file with{digest="sha256:"+matches[0].Groups[1].Value};
 }
 static bool TrustedRedirect(Asset asset,Uri next){
  if(next.Scheme!="https"||!next.IsDefaultPort||next.UserInfo!=""||next.Fragment!="")return false;
  var original=new Uri(asset.browser_download_url);
  if(original.Host=="github.com")return next.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com";
  if(original.Host!="git.gtahub.st")return false;
  if(next.Host==original.Host)return next.AbsolutePath==original.AbsolutePath;
  if(next.Host!="lucia.st")return false;
  var parts=original.AbsolutePath.Split('/');
  if(parts.Length!=7||parts[3]!="releases"||parts[4]!="download"||Uri.UnescapeDataString(parts[6])!=asset.name)return false;
  var segments=next.AbsolutePath.Split('/');
  if(segments.Length!=7||!Regex.IsMatch(segments[5],@"\A[1-9][0-9]{0,18}\z"))return false;
  if(asset is HubFile hub){
   if(hub.Id<=0||segments[5]!=hub.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))return false;
  }else if(asset is not RegistryAsset||asset.digest==null)return false;
  return next.AbsolutePath==$"/git/{parts[1]}/{parts[2]}/{parts[5]}/{segments[5]}/{parts[6]}";
 }
}