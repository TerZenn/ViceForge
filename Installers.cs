using System.IO.Compression;
using System.Reflection.PortableExecutable;

partial class Manager {
 static bool SetupPS(string path)=>Regex.IsMatch(Path.GetFileName(path),@"^(install|instalar|setup)([._ -].*)?\.ps1$",RegexOptions.IgnoreCase);
 static bool Installer(string path)=>SetupPS(path)||Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".cmd" or ".bat" or ".sh";
 static bool Bash(string path)=>Paths.Equals(Path.GetExtension(path),".sh");
 static string[] InstallerChoices(IEnumerable<string> names)=>names
  .Where(x=>Installer(x)&&!SourceTree(x)&&!Regex.IsMatch(Path.GetFileName(x),@"^(compilar|compile|build|uninstall|desinstalar|remove|clean)([._ -]|$)",RegexOptions.IgnoreCase)&&!x.Split('\\').Contains(".disabled",Paths))
  .OrderBy(Bash).ThenBy(x=>!Regex.IsMatch(Path.GetFileName(x),@"^(install|instalar|setup)([._ -]|$)",RegexOptions.IgnoreCase))
  .ThenBy(x=>x.Length).ThenBy(x=>x,Paths).ToArray();

 static string StageInstaller(Dictionary<string,ZipArchiveEntry> files,string choice,DirectoryInfo temp){
  if(!InstallerChoices(files.Keys).Contains(choice,Paths))throw new InvalidDataException("Invalid installer choice.");
  var exe=Path.Combine(temp.FullName,SafeRelative(choice));
  ExtractParts(files,temp.FullName,[new Part(exe,exe,false)]);
  MarkDownload(exe);
  if(Executable(exe)){
   using var handle=File.OpenRead(exe);
   using var pe=new PEReader(handle);
   if(pe.PEHeaders.PEHeader==null||pe.PEHeaders.IsDll)throw new InvalidDataException("Not a Windows application.");
  }
  return exe;
 }
 static void MarkDownload(string path)=>File.WriteAllText(path+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n",System.Text.Encoding.ASCII);
 static void StageSupport(Dictionary<string,ZipArchiveEntry> files,string choice,DirectoryInfo temp){
  var rest=files.Keys.Where(x=>!Paths.Equals(x,choice)).Select(x=>{
   var path=Path.Combine(temp.FullName,SafeRelative(x,true));
   Guard(path);
   return new Part(path,path,false);
  }).ToList();
  ExtractParts(files,temp.FullName,rest);
  foreach(var item in rest)MarkDownload(item.Source);
 }
 const string LeonidaSetup=@"1-leonida-viva\instalar.ps1";
 static string[] SetupOptions(IEnumerable<string> names){
  var options=InstallerChoices(names);
  return options.Contains(LeonidaSetup,Paths)&&options.Contains("INSTALAR-TUDO.ps1",Paths)
   ?options.Where(n=>Paths.Equals(n,LeonidaSetup)).ToArray():options;
 }
 static ProcessStartInfo InstallerStart(string path,string? runner=null){
  var start=new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path)!,UseShellExecute=true};
  if(SetupPS(path)){
   start.FileName=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
   start.ArgumentList.Add("-NoProfile");
   start.ArgumentList.Add("-File");
   start.ArgumentList.Add(path);
   if(runner!=null){start.ArgumentList.Add("-Pasta");start.ArgumentList.Add(runner);}
  }else if(Bash(path)){
   var git=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git","bin","bash.exe");
   if(!File.Exists(git))throw new IOException("SH requires Git Bash in Program Files. Choose the Windows BAT or CMD installer instead, if available.");
   start.FileName=git;
   start.ArgumentList.Add("--");
   start.ArgumentList.Add("./"+Path.GetFileName(path));
  }else if(!Executable(path)){
   var name=Path.GetFileName(path);
   if(!Regex.IsMatch(name,@"\A[\p{L}\p{N}_. -]+\.(bat|cmd)\z",RegexOptions.IgnoreCase))
    throw new IOException("Unsupported batch filename. Check the archive before running it manually.");
   start.FileName=Path.Combine(Environment.SystemDirectory,"cmd.exe");
   start.Arguments="/d /v:off /s /c \"\".\\"+name+"\"\"";
  }
  return start;
 }
 string? ChooseInstaller(string[] choices,Profile p,bool managed){
  var dlg=new Window{Title="Choose installation method",Owner=this,Background=Background,Foreground=Foreground,Width=740,Height=430,MinWidth=530,MinHeight=340,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  var panel=new DockPanel{Margin=new Thickness(20)};dlg.Content=panel;
  var title=new TextBlock{Text=p.Label+"   /   "+p.Runner+"\nSelect one file to review before running it. PS1 uses Windows PowerShell under your execution policy. CMD and BAT run in Command Prompt and can call PowerShell. SH requires Git Bash. External installers control their own destinations and prompts.\n"+(managed?"Skip installers to merge supported mod files with Vice Forge Launcher.":"This bundle requires external setup. Choose the Windows installer for your launcher."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,14)};
  DockPanel.SetDock(title,Dock.Top);panel.Children.Add(title);
  var bar=new WrapPanel{Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
  Button Add(string label){var b=new Button{Content=label,Style=(Style)FindResource(typeof(Button))};bar.Children.Add(b);return b;}
  var list=new ListBox{ItemsSource=choices,Style=(Style)FindResource(typeof(ListBox)),SelectedIndex=0};panel.Children.Add(list);
  string? selected=null;
  Add("Run selected installer…").Click+=(_,_)=>{if(list.SelectedItem is string file){selected=file;dlg.DialogResult=true;}};
  if(managed)Add("Skip installers and continue").Click+=(_,_)=>{selected="";dlg.DialogResult=true;};
  Add("Cancel").IsCancel=true;
  return ShowPopup(dlg)==true?selected:null;
 }
 static bool CanManage(IEnumerable<string> names){
  var utilities=BundledUtilities(names);
  var runtime=names.Where(x=>!utilities.Contains(x)&&!SkipTool(x)).ToArray();
  return !runtime.Any(x=>Binary(x)&&Protected(Path.GetFileName(x)))&&
   runtime.Any(x=>Binary(x)||Script(x)||Rhai(x)||Lua(x)||Paths.Equals(Path.GetFileName(x),Manifest));
 }
 static string[] EligibleInstallers(Dictionary<string,ZipArchiveEntry> files){
  var managed=CanManage(files.Keys);
  var carbon=CarbonBundle(files.Keys);
  return SetupOptions(files.Keys.Where(x=>!PhoneHost(x)&&!(carbon&&CarbonTree(x))).Where(x=>!managed||!x.Split('\\').SkipLast(1).Any(d=>d.EndsWith("_Studio",StringComparison.OrdinalIgnoreCase))));
 }
 async Task<bool> ReviewContents(string path,Profile p,string repo,string tag,Item? target,bool automatic,List<(string Name,string Hash)> checks,Dictionary<string,ZipArchiveEntry> files,bool retry=false){
  var managed=CanManage(files.Keys);
  var phone=PhoneBundle(files.Keys);
  var choices=EligibleInstallers(files);
  var skipSetup=automatic&&managed&&target!=null;
  if(skipSetup&&choices.Length>0){
   try{
    var layout=ArchiveLayout(new(files,Paths),p,Path.GetDirectoryName(target!.Key)!,Path.Combine(Path.GetDirectoryName(path)!,"extracted"),target.Key,true);
    skipSetup=layout.Any(part=>part.Plugin&&Paths.Equals(part.Key,target.Key));
   }catch(InvalidDataException){skipSetup=false;}
  }
  bool bundle=AssetPriority(p,Path.GetFileName(path))==10||ViseSource(repo)&&files.Keys.Any(n=>Paths.Equals(Path.GetFileName(n),"vise_core.dll"));
  if(bundle){
   choices=choices.Where(n=>Regex.IsMatch(Path.GetFileName(n),@"^Install-VISE\.(cmd|sh|bat|ps1|exe)$",RegexOptions.IgnoreCase))
    .OrderBy(n=>!Paths.Equals(Path.GetFileName(n),"Install-VISE.cmd")).ToArray();
   if(choices.Length==0)throw new IOException("No Install-VISE installer found in the runner bundle. Select the full Windows runner ZIP.");
  }
  var choice=choices.Length==0||skipSetup&&!bundle?"":ChooseInstaller(choices,p,!bundle&&(managed||retry));
  if(choice==null)return false;
  if(choice==""){
   foreach(var pair in files.Where(x=>Nested(x.Key)))if(!automatic&&!ReviewInner(pair.Value))return false;
   var utilities=BundledUtilities(files.Keys);
   var skipped=files.Keys.Count(x=>!(phone&&PhoneHost(x))&&(utilities.Contains(x)||SkipTool(x)));
   if(skipped>0)Say($"Skipping {skipped} setup, utility and source files. No installer will run.");
   return true;
  }
  if(target is {Enabled:false})throw new IOException("Enable this mod before using its external updater so it does not create a duplicate active copy.");
  var temp=Directory.CreateTempSubdirectory("ViceForgeInstaller-");
  try{
   var exe=await Task.Run(()=>StageInstaller(files,choice,temp));
   using var handle=File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.Read);
   var hash=await FileHashAsync(exe);
   var start=InstallerStart(exe,Paths.Equals(choice,LeonidaSetup)?p.Runner:null);
   checks.Add((exe,hash));
   if(!await CheckBatch(checks))return false;
   var origin=repo==""?"Local import":repo;
   if(!Preview("External installer",$"{origin} / {Path.GetFileName(path)}\n{p.Label} / {p.Runner}\nThe complete archive will be staged, including any nested ZIPs. The installer can run other files and change your PC. Select the runner shown above. Vice Forge Launcher records changes in its mod folders. Setup can modify other paths and shared files outside ViceForge's control.",
    new[]{choice,"SHA-256 "+hash,lastBatch.Single(x=>Paths.Equals(x.Hash,hash)).Result.Text,"Companion files are not individually verified. Only proceed if you trust the entire bundle.","", "Bundle contents"}.Concat(files.Keys).ToArray(),"Run installer",false,out _))return false;
   SetupPhase(p,"Preparing installer");
   await Task.Run(()=>StageSupport(files,choice,temp));
   if(Ready()!=p||await FileHashAsync(exe)!=hash)throw new IOException("Installer or profile changed.");
   Say("Setup / "+choice+" / "+p.Label+" / "+p.Runner);
   SetupPhase(p,"Recording existing files");
   Say("Recording existing mod files for "+p.Runner);
   var payload=await Task.Run(()=>files.Keys.Select(n=>PayloadId(n,Digest(Path.Combine(temp.FullName,n)))).ToHashSet(Paths));
   var before=await Task.Run(()=>Snapshot(p));
   if(Ready()!=p||await FileHashAsync(exe)!=hash)throw new IOException("Installer or profile changed.");
   using var process=Process.Start(start)??throw new IOException("Installer could not start.");
   Say("Complete setup in the installer window. Vice Forge Launcher will wait.");
   SetupPhase(p,"Waiting for external installer");
   await process.WaitForExitAsync();
   Notice(this,"Wait for all setup windows to finish, then click OK to record changes in "+p.Runner+".","Finish tracking setup",MessageBoxButton.OK,MessageBoxImage.Information);
   SetupPhase(p,"Recording installed files");
   Say("Recording installed files for "+p.Runner);
   var changes=await Task.Run(()=>Difference(before,Snapshot(p),payload));
   ReadLocal(false);
   var log=new SetupLog(p.Runner,repo==""?"Local / "+Path.GetFileName(path):repo,tag,choice,DateTime.UtcNow,process.ExitCode,changes);
   RecordSetup(p,log,payload,repo,Save);
   RefreshAfterInstall();
   Say($"Setup exit {process.ExitCode}. Added {changes.Count(f=>f.Change=="Added")} files. See Setup history for details.");
   if(process.ExitCode!=0)throw new IOException($"External setup failed / {choice} / {p.Runner} / exit {process.ExitCode} (0x{process.ExitCode:X8}). The program supplied no further explanation to Vice Forge. Check its window and Setup history. Changes recorded without cleanup ownership.");
  }finally{
   try{await Task.Run(()=>CleanupImport(temp));}
   finally{EndSetup();}
  }
  return false;
 }
}
