using System.IO.Compression;
partial class Manager{
 const string KeysRepo="FiveNine/truekeys";
 const string KeysGameHash="E95020B2FA4A721DB3DF59FDECF75621730AC559D8835252F6C3B658D5A08993";
 static Asset KeysAsset(ReleaseData release){
  if(release.draft||release.prerelease||!Regex.IsMatch(release.tag_name,@"\Av?\d+(\.\d+){1,3}\z"))throw new IOException("Expected a stable TrueKeys release.");
  var assets=release.assets.Where(a=>Allowed(a,KeysRepo)&&a.size<=128*1024*1024&&
   Regex.IsMatch(a.name,@"\Atruekeys-v?\d+(\.\d+){1,3}-windows\.zip\z",RegexOptions.IgnoreCase)&&NumberOf(a.name)==NumberOf(release.tag_name)&&
   a.browser_download_url==$"https://github.com/{KeysRepo}/releases/download/{release.tag_name}/{a.name}"&&
   Regex.IsMatch(a.digest??"",@"\Asha256:[a-fA-F0-9]{64}\z")).ToArray();
  if(assets.Length!=1)throw new IOException("Expected one Windows ZIP with a GitHub SHA-256 digest.");
  return assets[0];
 }
 static string[] ExtractKeys(string zip,string root){
  using var archive=ZipFile.OpenRead(zip);
  if(archive.Entries.Count>100)throw new IOException("Unexpected TrueKeys archive.");
  var files=new Dictionary<string,ZipArchiveEntry>(Paths);
  foreach(var e in archive.Entries){
   if(e.Name=="")continue;
   if(!Regex.IsMatch(e.FullName,@"\A(?:[a-zA-Z0-9_-][a-zA-Z0-9._-]*/)?[a-zA-Z0-9_-][a-zA-Z0-9._-]*\z")||
      e.Length>128*1024*1024||!files.TryAdd(e.Name,e))throw new IOException("Unexpected or duplicate installer file.");
  }
  if(!files.TryGetValue("truekeys.exe",out var exe)||!files.TryGetValue("truekeys.dll",out var dll)||
     Path.GetDirectoryName(exe.FullName)!=Path.GetDirectoryName(dll.FullName))throw new IOException("Missing TrueKeys executable or companion DLL.");
  var pair=new[]{exe,dll};
  if(files.Values.Sum(x=>x.Length)>160L*1024*1024)throw new IOException("TrueKeys package is too large.");
  foreach(var e in files.Values)
   if(!pair.Contains(e)&&Path.GetExtension(e.Name).ToLowerInvariant() is not (".txt" or ".md"))throw new IOException("Extra TrueKeys component. Review this release manually.");
  foreach(var e in files.Values){
   var output=Path.Combine(root,e.Name);Guard(output);
   using var input=e.Open();using var dest=File.Open(output,FileMode.CreateNew,FileAccess.Write);
   var buffer=new byte[65536];int read;
   while((read=input.Read(buffer))!=0){
    if(dest.Length+read>e.Length)throw new IOException("Unexpected installer size.");
    dest.Write(buffer,0,read);
   }
   if(dest.Length!=e.Length)throw new IOException("Incomplete installer.");
  }
  return pair.Select(e=>Path.Combine(root,e.Name)).ToArray();
 }
 static bool KeysInstalled(string root)=>File.Exists(Path.Combine(root,"truekeys.ini"))&&File.Exists(Path.Combine(root,"amd_fidelityfx_loader_xbox_original.dll"));
 static ProcessStartInfo KeysCommand(string exe,string game,bool remove){
  var info=new ProcessStartInfo(exe){WorkingDirectory=Path.GetDirectoryName(exe)!,UseShellExecute=false,CreateNoWindow=true};
  info.ArgumentList.Add(remove?"--uninstall":"--install");info.ArgumentList.Add(game);
  return info;
 }
 static async Task<bool> KeysConsent(Func<bool> download,Func<Task<bool>> review,Func<bool> approve,Func<Task> apply){
  if(!download()||!await review()||!approve())return false;
  await apply();return true;
 }
 async Task OfferTrueKeys(Profile runner){
  var game=PickFolder(this,"Choose the game folder containing game.exe for "+runner.Label,File.Exists(Path.Combine(runner.Runner,"game.exe"))?runner.Runner:runner.Dir);
  if(game==null)return;
  DirectoryInfo? temp=null;
  try{
   var target=Path.Combine(game,"game.exe");
   Guard(target);
   if(game.StartsWith(@"\\")||!File.Exists(target))throw new IOException("Choose the local folder containing the supported game.exe.");
   var installedHere=KeysInstalled(game);
   bool remove=false;
   if(installedHere){
    var prompt=ToolWindow(this,"Manage TrueKeys");
    var choices=new StackPanel{Margin=new Thickness(18)};
    choices.Children.Add(new TextBlock{Text="TrueKeys already exists in "+game+".\nUninstall removes its settings and backups. Save a copy first.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
    var options=new WrapPanel();
    options.Children.Add(BuildButton("Update…",()=>prompt.DialogResult=true));
    options.Children.Add(BuildButton("Uninstall…",()=>{remove=true;prompt.DialogResult=true;}));
    options.Children.Add(BuildButton("Cancel",prompt.Close));
    choices.Children.Add(options);prompt.Content=choices;
    if(ShowPopup(prompt)!=true)return;
   }
   if(!remove&&!Paths.Equals(WithProgress("Checking supported game build",(token,progress)=>Digest(target)),KeysGameHash))throw new IOException("Unsupported game.exe. No download or changes were made.");
   var action=remove?"Uninstall":installedHere?"Update":"Install";
   var context=runner.Label+"\n"+game+"\n\nThis affects ALL runners using this game folder. Close the game before proceeding.";
   var release=WithWorker("Checking TrueKeys release",async (token,progress)=>{
    using var response=await FetchApi("https://api.github.com/repos/"+KeysRepo+"/releases/latest",token);
    RequireSuccess(response);return JsonSerializer.Deserialize<ReleaseData>(await response.Content.ReadAsStringAsync(token))!;
   });
   var asset=KeysAsset(release);
   (string Name,string Hash)[] checks=[];
   var done=await KeysConsent(()=>Confirm($"Download {asset.name} from github.com/{KeysRepo} for VirusTotal review?\n\n{context}\n\nNothing is installed at this step."),async ()=>{
    temp=Directory.CreateTempSubdirectory("ViceForgeKeys-");
    var zip=Path.Combine(temp.FullName,asset.name);
    checks=WithWorker("Downloading and verifying TrueKeys",async (token,progress)=>{
     await Download(asset,zip,token:token,transferred:n=>progress.Report((asset.name,n/(double)asset.size)));
     token.ThrowIfCancellationRequested();
     return ExtractKeys(zip,temp.FullName).Append(zip).Select(path=>(Name:path,Hash:Digest(path))).ToArray();
    });
    return await CheckBatch(checks,requireReview:true);
   },()=>Confirm($"{action} TrueKeys {release.tag_name} now?\n\n{context}\n\nThis runs the external TrueKeys installer. "+(remove?"It removes TrueKeys files, settings and backups and restores the original loader.":"It replaces the game’s FidelityFX loader, keeps the original and writes truekeys.ini. Existing runner input may conflict. No runner bindings will be edited by Vice Forge.")),async ()=>{
    foreach(var file in checks)if(!Paths.Equals(Digest(file.Name),file.Hash))throw new IOException("Reviewed file changed.");
    Guard(target);
    if(!remove&&!Paths.Equals(await Task.Run(()=>Digest(target)),KeysGameHash))throw new IOException("Game changed after review.");
    using var process=Process.Start(KeysCommand(checks[0].Name,game,remove))??throw new IOException("Could not start TrueKeys.");
    SetupPhase(runner,"Waiting for external installer · TrueKeys");
    Say("Waiting for TrueKeys / "+action);await process.WaitForExitAsync();
    SetupPhase(runner,"Verifying TrueKeys files");
    if(process.ExitCode!=0||KeysInstalled(game)==remove)throw new IOException($"TrueKeys exit {process.ExitCode}. Could not verify the resulting game files. Check {game} before retrying.");
   });
   if(done){Say("TrueKeys / "+action+" complete");Notice(this,remove?"TrueKeys removed from "+game:"TrueKeys is installed in "+game+". Restart the game to use it.","TrueKeys");}
   else Say("TrueKeys canceled before installation.");
  }catch(ProgressCanceled){Say("TrueKeys canceled.");}
  catch(Exception ex){Say("TrueKeys / "+Failure(ex));Notice(this,Failure(ex),"TrueKeys stopped");}
  finally{try{if(temp!=null)await Task.Run(()=>CleanupImport(temp));}finally{EndSetup();}}
 }
}
