using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

partial class Manager{
 const string AgentRoot="https://ai.virustotal.com/api/v3/";
#if DEBUG
 HttpClient? testVt;
#endif
 DateTime nextAgentRead;
 string? agentCredential;
 static string ValidateAgent(string value)=>Regex.IsMatch(value,@"\Avtai_[A-Za-z0-9_-]{1,2048}\z")?value:throw new InvalidDataException("Invalid VirusTotal AI credential.");
 async Task<string> AgentCredential(CancellationToken token=default){
  if(agentCredential!=null)return agentCredential;
  var file=Path.Combine(Path.GetDirectoryName(Settings)!,"vtai.dpapi");
  Guard(file);
  Directory.CreateDirectory(Path.GetDirectoryName(file)!);
  if(File.Exists(file))return agentCredential=ValidateAgent(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser)));
  using var guard=File.Open(file+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
  if(File.Exists(file))throw new IOException("VirusTotal setup in progress. Retry shortly.");
  using var response=await VtClient.PostAsJsonAsync(AgentRoot+"agents/register",new{agent_family="ViceForge",agent_version=typeof(Manager).Assembly.GetName().Version!.ToString(3)},token);
  if(!response.IsSuccessStatusCode)throw new HttpRequestException("VirusTotal AI registration failed / HTTP "+(int)response.StatusCode);
  using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
  var value=ValidateAgent(doc.RootElement.GetProperty("agent_token").GetString()??"");
  var temp=file+"."+Guid.NewGuid().ToString("N");
  try{
   File.WriteAllBytes(temp,ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));
   File.Move(temp,file);
  }finally{File.Delete(temp);}
  return agentCredential=value;
 }
 static HttpRequestMessage FileReportRequest(string hash,string credential,bool agent){
  _=Report(hash);
  var req=new HttpRequestMessage(HttpMethod.Get,(agent?AgentRoot:"https://www.virustotal.com/api/v3/")+"files/"+hash.ToLowerInvariant());
  if(agent)req.Headers.Authorization=new("Bearer",ValidateAgent(credential));
  else req.Headers.Add("x-apikey",credential);
  return req;
 }
}
