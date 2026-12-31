#if DEBUG
using System.Net.Http;
partial class Manager {
 static int ProbeLauncherRestart(string[] args){
  string current=Environment.ProcessPath!;
  if(Path.GetFileName(current)!="Restart probe.exe"||!Path.GetFileName(Path.GetDirectoryName(current))!.StartsWith("G6Tests-"))return 2;
  if(args is ["--probe"]){
   var stage=current+".download";
   File.Copy(current,stage);
   var update=new LauncherUpdate("v2.0.0",new FileInfo(stage).Length,Digest(stage).ToLowerInvariant());
   ReplaceLauncher(current,stage,update,RestartLauncher);
   return 0;
  }
  if(args.Length!=3||!CompleteLauncherRestart(args))return 3;
  File.WriteAllText(current+".ready","ok");
  return 0;
 }
 static void TestLauncherUpdates(string dir,Action<bool,string> check){
  using var signer=ECDsa.Create(ECCurve.NamedCurves.nistP256);
  string key=Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo());
  byte[] bytes="signed fixture"u8.ToArray();
  var plan=new LauncherUpdate("v1.0.10",bytes.Length,Convert.ToHexStringLower(SHA256.HashData(bytes)));
  string signature=Convert.ToBase64String(signer.SignData(plan.Payload,HashAlgorithmName.SHA256));
  var asset=new{name=LauncherAsset,browser_download_url=plan.Url,size=plan.Size,digest="sha256:"+plan.Hash};
  string json=JsonSerializer.Serialize(new{tag_name=plan.Tag,draft=false,prerelease=false,assets=new[]{asset},body="<!-- ViceForge-Signature: "+signature+" -->"});
  check(ReadLauncherUpdate(json,"1.0.9",key)==plan,"signed launcher update compares versions numerically");
  check(ReadLauncherUpdate(json,"1.0.10",key)==null&&ReadLauncherUpdate(json,"2.0",key)==null,"no reinstall or downgrade");
  check(ReadLauncherUpdate(json.Replace("false","true"),"1.0",key)==null,"skip draft and preview");
  check(ReadLauncherUpdate("""{"tag_name":"v1.0","draft":false,"prerelease":false}""","1.0.1",key)==null,"public 1.0 without signature is older");
  bool Reject(string input){
   try{ReadLauncherUpdate(input,"1.0",key);return false;}catch(InvalidDataException){return true;}
  }
  check(Reject(json.Replace("ViceForge-Signature","Other"))&&Reject(json.Replace(plan.Tag,"v1.0.11"))&&Reject(json.Replace(plan.Hash,new string('a',64))),"require signature bound to exact release");
  check(Reject(json.Replace("github.com","example.org"))&&Reject(json.Replace(LauncherAsset,"Other.exe")),"reject foreign launcher assets");

  var exe=Path.Combine(dir,"renamed launcher.exe");
  string stage=exe+".download";
  File.WriteAllText(exe,"old");
  string redirect="https://release-assets.githubusercontent.com/fixture";
  bool Download(byte[] payload,string destination,CancellationToken token=default){
   using var mock=new HttpClient(new TestServer{simulate=url=>url==plan.Url
    ?new HttpResponseMessage(System.Net.HttpStatusCode.Found){Headers={Location=new Uri(destination)}}
    :new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(payload)}});
   try{
    Task.Run(()=>DownloadLauncher(mock,plan,stage,token,new Progress<(string,double?)>())).GetAwaiter().GetResult();
    return true;
   }catch(Exception ex)when(ex is IOException or OperationCanceledException){File.Delete(stage);return false;}
  }
  check(!Download(bytes,"https://foreign.example/test")&&!Download(bytes,redirect,new CancellationToken(true))&&!File.Exists(stage),"redirect rejection and cancellation leave no update");
  check(!Download(bytes[1..],redirect)&&!Download(new byte[bytes.Length],redirect)&&File.ReadAllText(exe)=="old","reject incomplete and changed downloads");
  check(Download(bytes,redirect),"download and verify signed launcher");
  bool rolled=false;
  try{ReplaceLauncher(exe,stage,plan,_=>throw new IOException("simulated failure"));}catch(IOException){rolled=true;}
  check(rolled&&File.ReadAllText(exe)=="old"&&File.Exists(stage),"restart failure restores original launcher");
  File.WriteAllBytes(stage,new byte[bytes.Length]);
  try{ReplaceLauncher(exe,stage,plan,_=>throw new Exception("changed binary started"));}catch(IOException){}
  check(File.ReadAllText(exe)=="old","recheck staged bytes before launch");
  File.WriteAllBytes(stage,bytes);
  bool started=false;
  string old=ReplaceLauncher(exe,stage,plan,p=>started=p==exe);
  check(started&&File.ReadAllText(old)=="old"&&File.ReadAllBytes(exe).SequenceEqual(bytes),"preserve original name and previous backup");

  // Exercise a running Windows apphost replacing itself without loading user settings.
  string probe=Path.Combine(dir,"Restart probe.exe");
  foreach(var ext in new[]{".dll",".deps.json",".runtimeconfig.json",".exe"}){
   var name="ViceForge"+ext;
   File.Copy(Path.Combine(AppContext.BaseDirectory,name),ext==".exe"?probe:Path.Combine(dir,name));
  }
  var start=new ProcessStartInfo(probe){UseShellExecute=false,WorkingDirectory=dir,CreateNoWindow=true,ArgumentList={"--probe"}};
  VerifyLauncherProduct(probe,"v"+AppVersion);
  bool rejectedVersion=false;
  try{VerifyLauncherProduct(probe,"v99.9.9");}catch(InvalidDataException){rejectedVersion=true;}
  check(rejectedVersion,"renamed launcher accepted only for matching product version");
  start.Environment["VF_RESTART_TEST"]=probe;
  using var process=Process.Start(start)!;
  check(process.WaitForExit(45000)&&process.ExitCode==0&&SpinWait.SpinUntil(()=>File.Exists(probe+".ready"),5000),"Windows running executable swap, readiness signal and restart");
  SpinWait.SpinUntil(()=>{try{using var handle=File.Open(probe,FileMode.Open,FileAccess.ReadWrite,FileShare.None);return true;}catch(IOException){return false;}},5000);
 }
}
#endif
