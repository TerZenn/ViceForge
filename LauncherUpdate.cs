using System.Net;
using System.Net.Http;
using System.Text;

partial class Manager {
 const string LatestLauncher="https://api.github.com/repos/TerZenn/ViceForge/releases/latest";
 const string LauncherAsset="Vice.Forge.Launcher.exe";
 const long LauncherLimit=256L*1024*1024;
 bool checkingLauncher;
 sealed record LauncherUpdate(string Tag,long Size,string Hash){
  public string Url=>"https://github.com/TerZenn/ViceForge/releases/download/"+Tag+"/"+LauncherAsset;
  public byte[] Payload=>Encoding.UTF8.GetBytes(FormattableString.Invariant($"ViceForge/win-x64/v1\n{Tag}\n{LauncherAsset}\n{Size}\n{Hash}"));
 }
 static LauncherUpdate? ReadLauncherUpdate(string json,string installed,string publicKey=CatalogKey){
  using var doc=JsonDocument.Parse(json);
  var release=doc.RootElement;
  if(release.GetProperty("draft").GetBoolean()||release.GetProperty("prerelease").GetBoolean())return null;
  string tag=release.GetProperty("tag_name").GetString()??"";
  if(!Regex.IsMatch(tag,@"\Av[0-9]{1,5}\.[0-9]{1,5}(\.[0-9]{1,5})?\z"))throw new InvalidDataException("Unrecognized launcher version.");
  static Version Numeric(string v)=>Version.Parse(v.Count(c=>c=='.')==1?v+".0":v);
  if(Numeric(tag[1..])<=Numeric(installed))return null;
  var assets=release.GetProperty("assets").EnumerateArray().Where(a=>a.GetProperty("name").GetString()==LauncherAsset).ToArray();
  if(assets.Length!=1)throw new InvalidDataException("Expected one Windows launcher download.");
  var asset=assets[0];
  string digest=asset.GetProperty("digest").GetString()??"";
  if(!Regex.IsMatch(digest,@"\Asha256:[a-fA-F0-9]{64}\z"))throw new InvalidDataException("Missing release checksum.");
  var update=new LauncherUpdate(tag,asset.GetProperty("size").GetInt64(),digest[7..].ToLowerInvariant());
  if(update.Size is <=0 or >LauncherLimit||asset.GetProperty("browser_download_url").GetString()!=update.Url)
   throw new InvalidDataException("Unexpected launcher download address or size.");
  var match=Regex.Match(release.GetProperty("body").GetString()??"", @"<!-- ViceForge-Signature: ([A-Za-z0-9+/]{86}==) -->");
  using var verifier=ECDsa.Create();
  verifier.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey),out _);
  if(!match.Success||!verifier.VerifyData(update.Payload,Convert.FromBase64String(match.Groups[1].Value),HashAlgorithmName.SHA256))
   throw new InvalidDataException("The launcher release signature is missing or invalid. No files changed.");
  return update;
 }

 static void VerifyLauncherProduct(string path,string tag){
  var candidate=FileVersionInfo.GetVersionInfo(path);
  if(candidate.ProductName!="Vice Forge Launcher"||"v"+candidate.ProductVersion!=tag)
   throw new InvalidDataException("The signed executable does not match the advertised launcher version.");
 }
 static async Task DownloadLauncher(HttpClient client,LauncherUpdate update,string stage,CancellationToken token,IProgress<(string,double?)> progress){
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
  timeout.CancelAfter(TimeSpan.FromMinutes(12));
  var ct=timeout.Token;
  var url=new Uri(update.Url);
  for(int hop=0;hop<5;hop++){
   using var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,ct);
   if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){
    var next=response.Headers.Location;
    if(next==null||!next.IsAbsoluteUri||next.Scheme!="https"||!next.IsDefaultPort||next.UserInfo!=""||
       next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
     throw new IOException("Blocked unexpected launcher redirect.");
    url=next;
    continue;
   }
   RequireSuccess(response);
   if(response.StatusCode!=HttpStatusCode.OK||response.Content.Headers.ContentLength is long size&&size!=update.Size)
    throw new IOException("Wrong launcher download size.");
   await using var source=await response.Content.ReadAsStreamAsync(ct);
   await using var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true);
   byte[] buffer=new byte[131072];
   long total=0;
   using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
   int previous=-1;
   while(await source.ReadAsync(buffer.AsMemory(),ct) is int count&&count>0){
    total+=count;
    if(total>update.Size)throw new IOException("Launcher download exceeds the signed size.");
    hash.AppendData(buffer,0,count);
    await output.WriteAsync(buffer.AsMemory(0,count),ct);
    int percent=(int)(100*total/update.Size);
    if(percent!=previous)progress.Report(($"Downloading {update.Tag} / {percent}%",percent/100d));
    previous=percent;
   }
   ct.ThrowIfCancellationRequested();
   if(total!=update.Size||Convert.ToHexStringLower(hash.GetHashAndReset())!=update.Hash)
    throw new IOException("Launcher download is incomplete or failed SHA-256 verification.");
   output.Flush(true);
   return;
  }
  throw new IOException("Too many launcher download redirects.");
 }

 // Keep the old image running until the replacement reaches managed startup.
 static bool CompleteLauncherRestart(string[] args){
  if(args.Length==0||args[0]!="--launcher-restart")return true;
  if(args.Length!=3||!int.TryParse(args[1],out int pid)||!Guid.TryParseExact(args[2],"N",out _))return false;
  try{
   using var parent=Process.GetProcessById(pid);
   using var ready=EventWaitHandle.OpenExisting(@"Local\ViceForgeReady-"+args[2]);
   ready.Set();
   return parent.WaitForExit(60000);
  }catch{return false;}
 }
 static void RestartLauncher(string current){
  string id=Guid.NewGuid().ToString("N");
  using var ready=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ViceForgeReady-"+id);
  var start=new ProcessStartInfo(current){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(current)!,
    ArgumentList={"--launcher-restart",Environment.ProcessId.ToString(),id}};
  using var child=Process.Start(start)??throw new IOException("Could not restart Vice Forge.");
  for(int i=0;i<300;i++){
   if(ready.WaitOne(100))return;
   if(child.HasExited)break;
  }
  throw new IOException("The new launcher did not start.");
 }
 static string ReplaceLauncher(string current,string stage,LauncherUpdate update,Action<string> start){
  Guard(current);Guard(stage);
  string backup=current+"."+AppVersion+"."+Guid.NewGuid().ToString("N")[..8]+".bak";
  File.Move(current,backup);
  bool placed=false;
  try{
   File.Move(stage,current);
   placed=true;
   using var locked=File.Open(current,FileMode.Open,FileAccess.Read,FileShare.Read);
   if(locked.Length!=update.Size||Convert.ToHexStringLower(SHA256.HashData(locked))!=update.Hash)
    throw new IOException("The update changed after download.");
   start(current);
   return backup;
  }catch{
   try{
    if(placed)File.Move(current,stage);
    File.Move(backup,current);
   }catch(Exception ex){throw new IOException("Restore the previous launcher from "+backup,ex);}
   throw;
  }
 }

 bool OfferLauncherUpdate(LauncherUpdate update)=>Notice(this,
  $"Vice Forge Launcher {update.Tag} is available. You have v{AppVersion}.\n\nDownload {update.Size/1048576d:F1} MB, verify the signed release and restart Vice Forge? A backup of the current EXE will remain in the same folder. Your profiles, mods and saves stay in place.",
  "Launcher update",MessageBoxButton.YesNo,yes:"Download & restart",no:"Later")==MessageBoxResult.Yes;

 async Task CheckLauncherUpdate(bool manual){
  if(checkingLauncher)return;
  checkingLauncher=true;
  VersionButton.IsEnabled=false;
  try{
   Say("Checking for Vice Forge Launcher updates.");
   var update=ReadLauncherUpdate(await ReleaseJson(LatestLauncher),AppVersion);
   if(!IsVisible)return;
   if(update==null){
    Say("Vice Forge Launcher v"+AppVersion+" is current.");
    if(manual)Notice(this,"You have the latest stable launcher version (v"+AppVersion+").","Launcher updates");
    return;
   }
   VersionLabel.Text="v"+AppVersion+"  ↑ "+update.Tag;
   Say("Vice Forge Launcher "+update.Tag+" available. Click the version number to check again.");
   while(IsVisible&&(busy||!IsEnabled||OwnedWindows.Cast<Window>().Any(w=>w.IsVisible)))await Task.Delay(500);
   if(!IsVisible||!OfferLauncherUpdate(update))return;
   if(busy){Notice(this,"Finish the current operation and try again from the version number.");return;}
   string current=Environment.ProcessPath??throw new IOException("Unable to locate the running EXE.");
   // Self-extracting .NET bundles can report a DLL under the extraction cache.
   // Always replace the actual launcher process, never the loaded DLL or dotnet.exe.
   var running=FileVersionInfo.GetVersionInfo(current);
   if(!Path.GetExtension(current).Equals(".exe",StringComparison.OrdinalIgnoreCase)||
      running.ProductName!="Vice Forge Launcher"||running.ProductVersion!=AppVersion)
    throw new IOException("In-app updates require the standalone Windows release.");
   Guard(current);
   string stage=current+"."+Guid.NewGuid().ToString("N")+".download";
   bool restart=false;
   busy=true;
   try{
    WithWorker("Updating Vice Forge Launcher",async (token,progress)=>{
     await DownloadLauncher(Http,update,stage,token,progress);
     VerifyLauncherProduct(stage,update.Tag);
     return true;
    });
    // The swap cannot be canceled once it begins.
    IsEnabled=false;
    Say("Verified download. Restarting Vice Forge Launcher.");
    await Task.Run(()=>ReplaceLauncher(current,stage,update,RestartLauncher));
    restart=true;
   }finally{
    busy=false;
    try{File.Delete(stage);}catch{Say("Could not remove temporary update file "+stage);}
    if(restart)Application.Current.Shutdown();
    else IsEnabled=true;
   }
  }catch(ProgressCanceled){Say("Launcher update canceled.");}
  catch(Exception ex){
   var detail="Launcher update failed / "+Failure(ex);
   Say(detail);
   if(IsVisible&&(manual||VersionLabel.Text.Contains('↑')))Notice(this,detail,"Launcher updates");
  }finally{checkingLauncher=false;VersionButton.IsEnabled=true;}
 }
}
