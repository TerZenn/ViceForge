using System.IO.Compression;
using System.Windows.Media;
record PackageFile(string Path,string Hash,bool Created,List<string> Owners);
partial class Manager{
 static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;
 static bool ConfigFile(string name)=>Regex.IsMatch(name,@"\.(ini|cfg|conf|config|toml|json|jsonc|xml|yml|yaml|properties|txt|csv)$",RegexOptions.IgnoreCase);
 static bool ResourceFile(string name)=>ConfigFile(name)||Regex.IsMatch(name,@"\.(png|jpg|jpeg|gif|webp|dds|bmp|ttf|otf|wav|ogg|mp3|pack|dat|bin|meta|ytd|ydr|zft|yft|ymap|ytyp|ybn|ycd|ypt|awc|rpf|gfx|pak|loc|gxt2|lang|db)$",RegexOptions.IgnoreCase);
 static string SafeRelative(string name,bool staging=false){
  var parts=name.Replace('/','\\').Split('\\');
  if(name.Length>210||parts.Length>14||parts.Any(s=>s.Length==0||s.Length>140||s.Trim()!=s||s.EndsWith('.')||(s.StartsWith('.')&&!(staging&&Paths.Equals(s,".disabled")))||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||s.Contains('~')||Regex.IsMatch(s,@"^(con|nul|aux|prn|com[0-9¹²³]|lpt[0-9¹²³]|conin\$|conout\$)(\.|$)",RegexOptions.IgnoreCase)))throw new InvalidDataException("Unsafe ZIP path: "+name);
  return Path.Combine(parts);
 }
 record Part(string Source,string Key,bool Plugin){
  public string Hash="",Dest="",Previous="";
  public bool Keep;
  public string PackageId="";
 }
 const int ArchiveEntryLimit=65536;
 static Dictionary<string,ZipArchiveEntry> IndexZip(ZipArchive zip,bool staging=false){
  if(zip.Entries.Count>ArchiveEntryLimit)throw new InvalidDataException("ZIP exceeds 65,536 entries.");
  var files=new Dictionary<string,ZipArchiveEntry>(Paths);
  long total=0;
  foreach(var z in zip.Entries){
   var raw=z.FullName.TrimEnd('/','\\').Replace('/','\\');
   var segments=raw.Split('\\');
   // Validate every segment, even for metadata we never extract.
   bool Meta(string s)=>s.ToLowerInvariant() is ".portwatch" or ".github" or ".gitattributes" or ".gitignore";
   var metadata=segments.Any(Meta);
   var name=SafeRelative(metadata?string.Join('\\',segments.Select(s=>Meta(s)?"_"+s[1..]:s)):raw,staging);
   if(((z.ExternalAttributes>>16)&0xf000)==0xa000||(z.ExternalAttributes&1024)!=0)throw new InvalidDataException("ZIP links blocked.");
   if(z.Name==""||z.FullName.EndsWith('\\'))continue;
   if(z.Length>1073741824||(total+=z.Length)>2147483648L)throw new InvalidDataException("ZIP exceeds extraction limit.");
   if(metadata)continue;
   if(!files.TryAdd(name,z))throw new InvalidDataException("Duplicate ZIP path: "+name);
  }
  return files;
 }
 static List<Part> Unpack(string path,Profile profile,string folder,string? expected=null,bool nestedReviewed=false){
  if(!profile.Folders.Any(f=>Paths.Equals(Path.Combine(profile.Dir,f),folder)))throw new InvalidDataException("Unknown plugin destination.");
  if(Binary(path)&&ViseName(path)&&expected==null)folder=profile.Plugins;
  if(Binary(path))return [new(path,Path.Combine(folder,SafeRelative(Path.GetFileName(path))),true)];
  using var zip=ZipFile.OpenRead(path);
  var files=IndexZip(zip);
  var stage=Path.Combine(Path.GetDirectoryName(path)!,"extracted");
  var layout=ArchiveLayout(files,profile,folder,stage,expected,nestedReviewed);
  return ExtractParts(files,stage,layout);
 }
 static List<Part> ArchiveLayout(Dictionary<string,ZipArchiveEntry> files,Profile profile,string folder,string stage,string? expected,bool nestedReviewed){
  if(CarbonBundle(files.Keys))return CarbonLayout(files,profile,folder,stage,expected);
  bool phone=PhoneBundle(files.Keys);
  var count=files.Count;
  var utilities=BundledUtilities(files.Keys);
  foreach(var name in files.Keys.ToArray()){
   if(phone&&PhoneHost(name))continue;
   if(Nested(name)||Executable(name)){
    if(!nestedReviewed)throw new InvalidDataException("Review extra archive files first: "+name);
    files.Remove(name);continue;
   }
   if(utilities.Contains(name)||SkipTool(name)||(!ScriptTree(name)&&Documentation(name))){files.Remove(name);continue;}
   if(ScriptTree(name)){
    if(phone&&Regex.IsMatch(name,@"(^|\\)scripts\\phone_kit\\.+\.js$",RegexOptions.IgnoreCase))continue;
    if(Regex.IsMatch(name,@"\.(com|scr|sys|cpl|lnk|url|pif|hta|msi|msp|reg|vbs|vbe|js|jse|wsf|wsh|psd1|scf|disabled)$",RegexOptions.IgnoreCase))throw new InvalidDataException("Unsafe script folder component: "+name);
    continue;
   }
   if(!Binary(name)&&!ResourceFile(name)&&!Script(name)&&!Lua(name)&&!Rhai(name))throw new InvalidDataException("Unsupported ZIP component: "+name);
  }
  var manifests=files.Keys.Where(n=>Paths.Equals(Path.GetFileName(n),Manifest)).ToList();
  if(manifests.Count>1)throw new InvalidDataException("Multiple VISE packages. Choose one build.");
  if(manifests.Count==1)return ViseLayout(files,manifests[0],profile,stage,expected);
  if(files.Keys.Any(x=>x.Split('\\').Contains("packages",Paths)))throw new InvalidDataException("A VISE package requires a valid vise.mod.json.");
  if(files.Keys.Any(x=>ScriptTree(x)||Script(x)||Lua(x)||Rhai(x))){
   if(files.Keys.Any(x=>Script(x)&&!ScriptTree(x)&&x.Contains('\\')))throw new InvalidDataException("Expected scripts/ or a valid vise.mod.json.");
   return LooseLayout(files,profile,folder,stage,expected);
  }
  // Resolve each branch independently. Data beneath a plugin keeps its relative path.
  var anchors=new HashSet<string>(Paths);
  foreach(var name in files.Keys.Where(Binary)){
   if(Protected(Path.GetFileName(name)))throw new InvalidDataException("Protected plugin in ZIP: "+name);
   for(var dir=Path.GetDirectoryName(name);!string.IsNullOrEmpty(dir);dir=Path.GetDirectoryName(dir))
    anchors.Add(dir);
  }
  if(!files.Keys.Any(Binary))throw new InvalidDataException($"Checked all {count} ZIP entries. No ASI or DLL was found.");

  var result=new List<Part>();
  var seen=new Dictionary<string,string>(Paths);
  foreach(var name in files.Keys){
   var parts=name.Split('\\');
   if(parts.Any(n=>Paths.Equals(n,"ModStore")))throw new InvalidDataException("Reserved location: "+name);
   if(Regex.IsMatch(name,@"(^|\\)mods\\a6\\",RegexOptions.IgnoreCase))throw new InvalidDataException("Audacity A6 subfolders require manual installation. No files were changed.");
   var root=ViseName(name)?profile.Plugins:folder;
   var start=0;
   for(int i=0;i<parts.Length-1;i++){
    if(!Paths.Equals(parts[i],"mods")&&!Paths.Equals(parts[i],"plugins"))continue;
    if(start!=0)throw new InvalidDataException("Multiple launcher folders in one ZIP path: "+name);
    root=Paths.Equals(parts[i],"plugins")?profile.Plugins:
     i>0&&Paths.Equals(parts[i-1],"bin")&&profile.Family=="Larp"?Path.Combine(profile.Runner,"mods"):profile.Native(folder);
    start=i+1;
   }
   // Stop at the deepest common directory with a plugin, never inside its resource-only subtree.
   for(int depth=parts.Length-1;depth>start;depth--){
    if(!anchors.Contains(Path.Combine(parts[..depth])))continue;
    start=depth;break;
   }
   var key=Path.Combine(root,Path.Combine(parts[start..]));Guard(key);
   if(!seen.TryAdd(key,name))throw new InvalidDataException($"Conflicting ZIP entries {seen[key]} and {name} both map to {key}. Choose one build.");
   result.Add(new(Path.Combine(stage,name),key,Binary(name)));
  }
  foreach(var part in result){
   for(var parent=Path.GetDirectoryName(part.Key);parent!=null;parent=Path.GetDirectoryName(parent))
    if(seen.ContainsKey(parent))throw new InvalidDataException("ZIP file conflicts with a folder: "+parent);
  }
  if(expected!=null&&!result.Any(x=>x.Plugin&&Paths.Equals(x.Key,expected))){
   var found=string.Join(", ",result.Where(x=>x.Plugin).Select(x=>Path.GetRelativePath(profile.Dir,x.Key)).Take(10));
   throw new InvalidDataException($"Checked all {count} entries for {Path.GetRelativePath(profile.Dir,expected)}. Found {found}. Check the selected build and folder.");
  }
  return result;
 }
 static List<Part> ExtractParts(Dictionary<string,ZipArchiveEntry> files,string stage,List<Part> result,CancellationToken token=default,IProgress<(string label,double? fraction)>? progress=null){
  long total=progress==null?0:result.Sum(x=>files[Path.GetRelativePath(stage,x.Source)].Length);
  long written=0;var timer=Stopwatch.StartNew();
  var buffer=new byte[81920];
  foreach(var part in result){
   token.ThrowIfCancellationRequested();
   var file=part.Source;
   var entry=files[Path.GetRelativePath(stage,file)];
   Directory.CreateDirectory(Path.GetDirectoryName(file)!);
   using(var input=entry.Open())
   using(var output=File.Open(file,FileMode.CreateNew,FileAccess.Write)){
    int n;
    while((n=input.Read(buffer))>0){
     token.ThrowIfCancellationRequested();
     written+=n;
     if(progress!=null&&timer.ElapsedMilliseconds>=100){
      progress.Report(($"Extracting / {written/1048576:N0} of {total/1048576:N0} MiB",(double)written/Math.Max(1,total)));timer.Restart();
     }
     if(output.Length+n>entry.Length)throw new InvalidDataException("Unexpected ZIP length.");
     output.Write(buffer,0,n);
    }
    if(output.Length!=entry.Length)throw new InvalidDataException("Truncated ZIP entry.");
   }

  }
  return result;
 }
 void Plan(List<Part> parts,string repo,Item? target){
  if(target!=null&&!parts.Any(x=>x.Plugin&&Paths.Equals(x.Key,target.Key)))throw new IOException("Update does not contain the selected plugin.");
  var resources=cfg.Resources.ToDictionary(x=>x.Path,Paths);
  foreach(var part in parts){
   var key=part.Key;Guard(key);
   if(SharedSetup(key)&&part.Plugin)throw new IOException("Shared setup file: "+key);
   if(part.Plugin){
    var all=installed.Where(i=>Paths.Equals(i.Key,key)).ToList();
    if(all.Count>1)throw new IOException("Multiple copies exist: "+key);
    var old=all.SingleOrDefault();
    if(old!=null){
     if(target==null||old.Core||!Paths.Equals(old.Repo,repo)||(!Paths.Equals(old.Key,target.Key)&&old.Hash==""))throw new IOException("Existing plugin conflict: "+key);
     Guard(old.PathName);part.Previous=Digest(old.PathName);
     if(old.Hash!=""&&!Paths.Equals(part.Previous,old.Hash))throw new IOException("Modified plugin: "+key);
     part.Dest=old.PathName;
    }else{
     if(File.Exists(key)||File.Exists(key+".disabled")||Binary(key)&&installed.Any(i=>Paths.Equals(i.Name,Path.GetFileName(key))))throw new IOException("Existing plugin conflict: "+key);
     part.Dest=key+".disabled";
    }
   }else{
    part.Dest=key;
    if(File.Exists(key)){
     part.Previous=Digest(key);
     var record=resources.GetValueOrDefault(key);
     var ours=record!=null&&record.Created&&record.Owners.All(o=>parts.Any(x=>x.Plugin&&Paths.Equals(x.Key,o))&&cfg.Data.TryGetValue(o,out var info)&&Paths.Equals(info.Repo,repo))&&record.Hash==part.Previous;
     part.Keep=ConfigFile(key)||part.Hash==part.Previous;
     if(!part.Keep&&(!ours||SharedSetup(key)))throw new IOException("Existing shared or modified file differs: "+key);
    }
   }
   Guard(part.Dest);
   if(Directory.Exists(part.Dest))throw new IOException("Directory conflict: "+part.Dest);
  }
 }
 static void EnsureParent(string path,List<string> created){
  var folder=Path.GetDirectoryName(path)!;Guard(folder);
  if(Directory.Exists(folder))return;
  EnsureParent(folder,created);Directory.CreateDirectory(folder);Guard(folder);created.Add(folder);
 }
 static void TrimEmpty(IEnumerable<string> dirs){
  foreach(var d in dirs.Distinct(Paths).OrderByDescending(d=>d.Length))try{Guard(d);Directory.Delete(d,false);}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 static void ActivateNew(List<Part> parts,bool enableNew){
  if(enableNew)foreach(var entry in parts.Where(x=>x.Plugin&&x.Previous==""))entry.Dest=entry.Key;
  if(parts.Select(x=>x.Dest).Distinct(Paths).Count()!=parts.Count)throw new IOException("Conflicting file destinations.");
 }
 void Commit(List<Part> parts,string repo,string tag,Action save){
  var snapshot=JsonSerializer.Serialize(cfg);
  var resources=cfg.Resources.ToDictionary(x=>x.Path,Paths);
  var done=new List<(string dest,string? backup)>();var dirs=new List<string>();
  var batch=Guid.NewGuid().ToString("N");
  var owners=parts.Where(x=>x.Plugin).Select(x=>x.Key).ToList();
  try{
   foreach(var part in parts.OrderBy(x=>x.Plugin)){
    var dest=part.Dest;Guard(dest);
    if(part.Previous!=""&&part.Previous!=Digest(dest))throw new IOException("File changed: "+dest);
    if(!part.Keep){
     EnsureParent(dest,dirs);
     var pending=Path.Combine(Path.GetDirectoryName(dest)!,Guid.NewGuid()+".pending");
     try{
      File.Copy(part.Source,pending);
      if(Digest(pending)!=part.Hash)throw new IOException("Staged content changed.");
      string? backup=null;
      if(part.Previous=="")File.Move(pending,dest);
      else{backup=dest+"."+Guid.NewGuid()+".backup";File.Replace(pending,dest,backup);}
      done.Add((dest,backup));
     }finally{File.Delete(pending);}
    }
    if(part.Plugin){cfg.Data[part.Key]=new(repo,tag,part.Hash,false,batch);continue;}
    var old=resources.GetValueOrDefault(dest);
    resources[dest]=new(dest,part.Keep?part.Previous:part.Hash,!part.Keep||old?.Created==true,(old?.Owners??[]).Union(OwnersFor(dest,owners),Paths).ToList());
   }
   cfg.Resources=resources.Values.ToList();
   cfg.Comparisons.RemoveAll(m=>owners.Contains(m.Key,Paths));
   cfg.CreatedFolders=cfg.CreatedFolders.Union(dirs,Paths).ToList();
   save();
  }catch{
   cfg=JsonSerializer.Deserialize<Config>(snapshot)!;
   foreach(var (dest,backup) in done.AsEnumerable().Reverse()){
    try{if(backup==null)File.Delete(dest);else File.Replace(backup,dest,null);}
    catch(Exception e){Say("Rollback needs review: "+dest+" "+e.Message);}
   }
   TrimEmpty(dirs);throw;
  }
 }
 bool Preview(string title,string summary,string[] lines,string action,bool optional,out bool include,bool activation=false){
  var w=new Window{Owner=this,Title=title,Width=720,Height=510,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
  var panel=new DockPanel{Margin=new Thickness(22)};w.Content=panel;
  var info=new TextBlock{Text=summary,TextWrapping=TextWrapping.Wrap,FontSize=15,Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(info,Dock.Top);panel.Children.Add(info);
  var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
  var check=new CheckBox{Foreground=Foreground,Margin=new Thickness(0,0,0,12),IsEnabled=lines.Length>0,Content=lines.Length>0?"Include the exclusive files below and remove empty mod folders":"No verified exclusive files. Existing settings and folders will stay."};
  if(optional){DockPanel.SetDock(check,Dock.Top);panel.Children.Add(check);}
  panel.Children.Add(PreviewRows(lines));
  var cancelButton=new Button{Content="Cancel",IsCancel=true,Style=(Style)FindResource(typeof(Button))};
  var ok=new Button{Content=action,Style=(Style)FindResource(typeof(Button)),Background=optional?Brushes.Maroon:Brushes.SteelBlue};
  ok.Click+=(_,_)=>w.DialogResult=true;bar.Children.Add(cancelButton);bar.Children.Add(ok);
  if(activation){
   var enable=new Button{Content="Install and enable",Style=(Style)FindResource(typeof(Button)),Background=Brushes.Teal};
   enable.Click+=(_,_)=>{check.IsChecked=true;w.DialogResult=true;};bar.Children.Add(enable);
  }
  var yes=ShowPopup(w)==true;include=check.IsChecked==true;return yes;
 }
 async Task InstallParts(string path,string hash,Profile p,string folder,string repo,string tag,Item? target,bool automatic=false){
  using var locked=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
  if(!Paths.Equals(hash,await FileHashAsync(path)))throw new IOException("File changed after review.");
  var original=path;
  if(Seven(path)){
   Say("Reading 7z / "+Path.GetFileName(path));
   path=await Task.Run(()=>ConvertSeven(original));
  }
  using var converted=original==path?null:File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
  var checks=new List<(string Name,string Hash)>();
  if(!Binary(path))checks.Add((Path.GetFileName(original),hash));
  List<Part> parts;
  try{
   Say($"Review / {Path.GetFileName(original)} / {p.Label} / {p.Runner}");
   if(!Binary(path)&&!await ReviewArchive(path,p,repo,tag,target,automatic,checks))return;
   if(Binary(path))parts=Unpack(path,p,folder,target?.Key,true);
   else{
    using var zip=ZipFile.OpenRead(path);
    var files=IndexZip(zip);
    var stage=Path.Combine(Path.GetDirectoryName(path)!,"extracted");
    List<Part>? layout;
    try{layout=await Task.Run(()=>ArchiveLayout(new(files,Paths),p,folder,stage,target?.Key,true));}
    catch(InvalidDataException ex){
     automatic=false;
     layout=RecoverLayout(files,p,folder,stage,target,ex,[original]);
     if(layout==null)return;
    }
    parts=await Task.Run(()=>ExtractParts(files,stage,layout));
   }
   await FinishParts(path,hash,p,repo,tag,target,automatic,checks,parts);
  }catch(Exception ex)when(ex is not OperationCanceledException){
   if(Nested(original))KeepArchives([original],ex);
   throw;
  }
 }
 async Task FinishParts(string path,string hash,Profile p,string repo,string tag,Item? target,bool automatic,List<(string Name,string Hash)> checks,List<Part> parts){
  foreach(var part in parts){
   part.Hash=part.Source==path?hash:await FileHashAsync(part.Source);
   if(Executable(part.Source)){
    ValidateHost(part.Source);
    checks.Add((Path.GetFileName(part.Source),part.Hash));
   }
   if(Binary(part.Source)){
    try{Validate(part.Source);}catch(Exception ex){throw new InvalidDataException("Binary validation failed / "+Path.GetFileName(part.Source),ex);}
    checks.Add((Path.GetFileName(part.Source),part.Hash));
   }
  }
  if(!await CheckBatch(checks))return;
  if(lastBatch.Any(r=>r.Result.Flags==null||r.Result.Review))automatic=false;
  if(parts.Any(x=>Executable(x.Source))){
   automatic=false;
   Say("Companion EXE included. Vice Forge will copy it without launching it. The mod can run it in game.");
  }
  if(parts[0].PackageId!=""){
   var id=parts[0].PackageId;
   var root=PackageDir(p,id,true);
   var preview=parts.Select(x=>Path.GetRelativePath(Path.Combine(Path.GetDirectoryName(path)!,"extracted"),x.Source)+"  ->  "+x.Key).ToArray();
   if(!Preview("Review VISE package",$"{id} requires VISE. Luau scripts are included and can run in-game. VirusTotal plugin checks cover ASI and DLL files. Paths shown are for enabled installation. Disabled packages go under packages/.disabled."+(target==null?"":" The previous folder, including settings, moves to Trash."),preview,"Install disabled",false,out var activate,true))return;
   if(Ready()!=p)throw new IOException("Profile changed.");
   await Task.Run(()=>CommitPackage(p,parts,repo,tag,target,Save,activate));RefreshAfterInstall();Say("Installed VISE package "+(activate?"enabled":"disabled")+" / "+id);return;
  }
  if(target?.PackageId.Length>0)throw new IOException("Expected a VISE package.");
  Say($"Checking {parts.Count:N0} file destinations / {p.Runner}");
  await Task.Run(()=>Plan(parts,repo,target));
  var lines=parts.Select(x=>(x.Source==path?Path.GetFileName(path):Path.GetRelativePath(Path.Combine(Path.GetDirectoryName(path)!,"extracted"),x.Source))+"  ->  "+(x.Keep?"Keep existing":x.Previous!=""?"Update with backup":x.Plugin?"New entry":"Add")+"   •   "+(x.Plugin&&x.Previous==""?x.Key:x.Dest)).ToArray();
  bool enableNew=false;
  if(!(automatic&&target!=null&&SameEntries(p,target,parts))&&!Preview("Review installation",$"{(repo==""?"Local import":repo)}   {tag}\nCheck each destination. Disabled installs add .disabled to new entries. Existing entries keep their state. Scripts can execute in game. Existing settings are preserved.",lines,target==null?"Install disabled":"Update • new entries off",false,out enableNew,parts.Any(x=>x.Plugin&&x.Previous=="")))return;
  if(Ready()!=p)throw new IOException("Profile changed.");
  ActivateNew(parts,enableNew);
  Say($"Installing {parts.Count(x=>!x.Keep):N0} files / {p.Label} / {repo} {tag}");
  await Task.Run(()=>Commit(parts,repo,tag,Save));
  RefreshAfterInstall();Say($"Installed {parts.Count(x=>!x.Keep)} files. Kept {parts.Count(x=>x.Keep)} existing files.");
 }
}

