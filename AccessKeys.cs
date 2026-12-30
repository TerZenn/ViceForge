using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

partial class Manager {
 static string githubKey="",gitlabKey="";
 static string KeyStore=>Path.Combine(Path.GetDirectoryName(Settings)!,"access.dpapi");
 record Keys(string GitHub,string GitLab,string VirusTotal);
 static void ValidateKeys(Keys keys){
  foreach(var token in new[]{keys.GitHub,keys.GitLab})
   if(token.Length>512||token.Any(c=>c<'!'||c>'~'))throw new ArgumentException("Use a token without spaces or line breaks.");
  if(keys.VirusTotal!=""&&!Regex.IsMatch(keys.VirusTotal,@"\A[0-9a-fA-F]{64}\z"))throw new ArgumentException("Enter a 64-character hex VirusTotal key or clear the field.");
 }
 static byte[] Seal(Keys keys)=>ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(keys),null,DataProtectionScope.CurrentUser);
 static Keys Unseal(byte[] data)=>JsonSerializer.Deserialize<Keys>(ProtectedData.Unprotect(data,null,DataProtectionScope.CurrentUser))!;
 void ApplyKeys(Keys keys){
  ValidateKeys(keys);
  if(vtKey!=keys.VirusTotal)vtCache.Clear();
  (githubKey,gitlabKey,vtKey)=(keys.GitHub,keys.GitLab,keys.VirusTotal);
 }
 void LoadKeys(){
  try{Guard(KeyStore);if(File.Exists(KeyStore))ApplyKeys(Unseal(File.ReadAllBytes(KeyStore)));}
  catch{Say("Saved credentials unavailable. Open VirusTotal & keys to replace them.");}
 }
 void SaveKeys(Keys keys,bool remember){
  ValidateKeys(keys);Guard(KeyStore);
  if(remember&&keys!=new Keys("","","")){
   Directory.CreateDirectory(Path.GetDirectoryName(KeyStore)!);
   var temp=KeyStore+"."+Guid.NewGuid().ToString("N");
   try{File.WriteAllBytes(temp,Seal(keys));File.Move(temp,KeyStore,true);}
   finally{File.Delete(temp);}
  }else if(File.Exists(KeyStore))File.Delete(KeyStore);
  ApplyKeys(keys);
 }
 static HttpRequestMessage ApiRequest(Uri url,string github,string gitlab){
  var request=new HttpRequestMessage(HttpMethod.Get,url);
  if(url.Scheme!="https"||!url.IsDefaultPort||url.UserInfo!="")return request;
  if(github!=""&&url.Host=="api.github.com"&&url.AbsolutePath.StartsWith("/repos/",StringComparison.Ordinal))
   request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",github);
  if(gitlab!=""&&url.Host=="gitlab.com"&&url.AbsolutePath.StartsWith("/api/v4/projects/",StringComparison.Ordinal))
   request.Headers.Add("PRIVATE-TOKEN",gitlab);
  return request;
 }
 static async Task<HttpResponseMessage> FetchApi(string url,CancellationToken token=default,bool stream=false){
  var uri=new Uri(url);
  using var request=ApiRequest(uri,githubKey,gitlabKey);
  try{return await Http.SendAsync(request,stream?HttpCompletionOption.ResponseHeadersRead:HttpCompletionOption.ResponseContentRead,token);}
  catch(OperationCanceledException)when(!token.IsCancellationRequested){throw new TimeoutException(uri.Host+" did not respond in time. Check your connection and retry.");}
  catch(HttpRequestException ex){throw new HttpRequestException(uri.Host+" / "+ex.HttpRequestError+" / "+ex.Message,ex,ex.StatusCode);}
 }
 static void RequireSuccess(HttpResponseMessage response){
  if(response.IsSuccessStatusCode)return;
  var code=(int)response.StatusCode;
  string Header(string name)=>response.Headers.TryGetValues(name,out var values)?values.FirstOrDefault()??"":"";
  var reason=code switch{
   401=>"Authentication failed. Check your token in VirusTotal & keys.",
   403 when Header("X-RateLimit-Remaining")!="0"=>"Access denied. Check repository access and token permissions.",
   403 or 429=>"Request limit reached. Wait for the host to reset your quota.",
   404=>"Release or asset unavailable. Check whether it moved or requires access.",
   451=>"Unavailable for legal reasons.",
   >=500=>"The host reported a server error. Retry later.",
   _=>"Unexpected response from the download host."
  };
  if(response.Headers.RetryAfter is {} delay)reason+=" Retry-After "+delay+".";
  if(long.TryParse(Header("X-RateLimit-Reset"),out var epoch)&&epoch is >0 and <253402300800)
   reason+=" Reset "+DateTimeOffset.FromUnixTimeSeconds(epoch).ToLocalTime().ToString("g")+".";
  throw new HttpRequestException($"{response.RequestMessage?.RequestUri?.Host} / HTTP {code} / {reason}",null,response.StatusCode);
 }
 static async Task<string> ReleaseJson(string url){
  using var response=await FetchApi(url);
  RequireSuccess(response);return await response.Content.ReadAsStringAsync();
 }
 static string Failure(Exception ex){
  var detail=ex.GetType().Name+" / "+ex.Message;
  if(ex.InnerException!=null)detail+=" / "+ex.InnerException.Message;
  if(ex is IOException)detail+=$" / 0x{ex.HResult:X8}";
  return Regex.Replace(detail,@"https?://[^\s?]+\?\S+","[temporary URL omitted]",RegexOptions.IgnoreCase);
 }
}
