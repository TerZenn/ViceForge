using System.IO.Compression;
using System.Windows.Media;
record PackageFile(string Path,string Hash,bool Created,List<string> Owners);
partial class Manager{
 static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;
 static bool ConfigFile(string name)=>Regex.IsMatch(name,@"\.(ini|cfg|conf|config|toml|json|jsonc|xml|yml|yaml|properties|txt|csv)$",RegexOptions.IgnoreCase);
 static bool ResourceFile(string name)=>ConfigFile(name)||Regex.IsMatch(name,@"\.(png|jpg|jpeg|gif|webp|dds|bmp|ttf|otf|wav|ogg|mp3|dat|bin|meta|ytd|ydr|yft|ymap|ytyp|ybn|ycd|ypt|awc|rpf|gfx|pak|loc|gxt2|lang|db)$",RegexOptions.IgnoreCase);
 static string SafeRelative(string name){
  var parts=name.Replace('/','\\').Split('\\');
  if(name.Length>210||parts.Length>14||parts.Any(s=>s.Length==0||s.Length>140||s.Trim()!=s||s.EndsWith('.')||s.StartsWith('.')||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||s.Contains('~')||Regex.IsMatch(s,@"^(con|nul|aux|prn|com[0-9¹²³]|lpt[0-9¹²³]|conin\$|conout\$)(\.|$)",RegexOptions.IgnoreCase)))throw new InvalidDataException("Unsafe ZIP path: "+name);
  return Path.Combine(parts);
 }
 record Part(string Source,string Key,bool Plugin){
  public string Hash="",Dest="",Previous="";
  public bool Keep;
 }
 static List<Part> Unpack(string path,Profile profile,string folder){
  if(!profile.Folders.Any(f=>Paths.Equals(Path.Combine(profile.Dir,f),folder)))throw new InvalidDataException("Unknown plugin destination.");
  if(Binary(path))return [new(path,Path.Combine(folder,SafeRelative(Path.GetFileName(path))),true)];
  using var zip=ZipFile.OpenRead(path);
  if(zip.Entries.Count>1024)throw new InvalidDataException("ZIP exceeds 1,024 entries.");
  var files=new Dictionary<string,ZipArchiveEntry>(Paths);
  long total=0;
  foreach(var z in zip.Entries){
   var name=SafeRelative(z.FullName.TrimEnd('/','\\'));
   if(((z.ExternalAttributes>>16)&0xf000)==0xa000||(z.ExternalAttributes&1024)!=0)throw new InvalidDataException("ZIP links blocked.");
   if(z.Name==""||z.FullName.EndsWith('\\'))continue;
   if(z.Length>1073741824||(total+=z.Length)>2147483648L)throw new InvalidDataException("ZIP exceeds extraction limit.");
   if(Regex.IsMatch(Path.GetFileName(name),@"^(readme|license|changelog|instructions|credits|install)([ ._-].*)?$",RegexOptions.IgnoreCase)&&!Binary(name))continue;
   if(Path.GetExtension(name).Equals(".md",StringComparison.OrdinalIgnoreCase))continue;
   if(!Binary(name)&&!ResourceFile(name))throw new InvalidDataException("Unsupported ZIP component: "+name);
   if(!files.TryAdd(name,z))throw new InvalidDataException("Duplicate ZIP path: "+name);
  }
  if(!files.Keys.Any(Binary))throw new InvalidDataException("No DLL or ASI found in ZIP.");
  string[] roots=["mods","plugins"];
  var skip=0;
  while(files.Keys.All(n=>n.Split('\\').Length>skip+1)){
   var first=files.Keys.First().Split('\\')[skip];
   if(roots.Contains(first,Paths)||files.Keys.Any(n=>!Paths.Equals(n.Split('\\')[skip],first)))break;
   skip++;
  }
  var result=new List<Part>();
  var seen=new HashSet<string>(Paths);
  var stage=Path.Combine(Path.GetDirectoryName(path)!,"extracted");Directory.CreateDirectory(stage);
  foreach(var (name,entry) in files){
   var parts=name.Split('\\').Skip(skip).ToArray();
   var root=folder;
   if(roots.Contains(parts[0],Paths)){
    var match=profile.Folders.FirstOrDefault(f=>Paths.Equals(f,parts[0]));
    if(match==null)throw new InvalidDataException("Launcher does not use "+parts[0]+". Choose the correct build.");
    root=Path.Combine(profile.Dir,match);parts=parts.Skip(1).ToArray();
   }
   if(parts.Length==0||parts.Any(n=>Paths.Equals(n,"ModStore")))throw new InvalidDataException("Reserved location.");
   var plugin=Binary(name);
   if(plugin&&(parts.Length!=1||Protected(parts[0])))throw new InvalidDataException("Nested or protected binary needs manual review: "+name);
   var key=Path.Combine(root,Path.Combine(parts));Guard(key);
   if(!seen.Add(key))throw new InvalidDataException("Two entries map to "+key);
   var file=Path.Combine(stage,name);Directory.CreateDirectory(Path.GetDirectoryName(file)!);
   using(var input=entry.Open())
   using(var output=File.Open(file,FileMode.CreateNew,FileAccess.Write)){
    byte[] buffer=new byte[81920];int n;
    while((n=input.Read(buffer))>0){
     if(output.Length+n>entry.Length)throw new InvalidDataException("Unexpected ZIP length.");
     output.Write(buffer,0,n);
    }
    if(output.Length!=entry.Length)throw new InvalidDataException("Truncated ZIP entry.");
   }
   result.Add(new(file,key,plugin));
  }
  return result;
 }
 void Plan(List<Part> parts,string repo,Item? target){
  if(target!=null&&!parts.Any(x=>x.Plugin&&Paths.Equals(x.Key,target.Key)))throw new IOException("Update does not contain the selected plugin.");
  foreach(var part in parts){
   var key=part.Key;Guard(key);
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
     if(File.Exists(key)||File.Exists(key+".disabled")||installed.Any(i=>Paths.Equals(i.Name,Path.GetFileName(key))))throw new IOException("Existing plugin conflict: "+key);
     part.Dest=key+".disabled";
    }
   }else{
    part.Dest=key;
    if(File.Exists(key)){
     part.Previous=Digest(key);
     var record=cfg.Resources.FirstOrDefault(r=>Paths.Equals(r.Path,key));
     var ours=record!=null&&record.Created&&record.Owners.All(o=>parts.Any(x=>x.Plugin&&Paths.Equals(x.Key,o))&&cfg.Data.TryGetValue(o,out var info)&&Paths.Equals(info.Repo,repo))&&record.Hash==part.Previous;
     part.Keep=ConfigFile(key)||part.Hash==part.Previous;
     if(!part.Keep&&!ours)throw new IOException("Existing shared or modified file differs: "+key);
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
 void Commit(List<Part> parts,string repo,string tag,Action save){
  var snapshot=JsonSerializer.Serialize(cfg);
  var done=new List<(string dest,string? backup)>();var dirs=new List<string>();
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
    if(part.Plugin){cfg.Data[part.Key]=new(repo,tag,part.Hash);continue;}
    var old=cfg.Resources.FirstOrDefault(x=>Paths.Equals(x.Path,dest));
    if(old!=null)cfg.Resources.Remove(old);
    cfg.Resources.Add(new(dest,part.Keep?part.Previous:part.Hash,!part.Keep||old?.Created==true,(old?.Owners??[]).Union(OwnersFor(dest,owners),Paths).ToList()));
   }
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
 bool Preview(string title,string summary,string[] lines,string action,bool optional,out bool include){
  var w=new Window{Owner=this,Title=title,Width=720,Height=510,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
  var panel=new DockPanel{Margin=new Thickness(22)};w.Content=panel;
  var info=new TextBlock{Text=summary,TextWrapping=TextWrapping.Wrap,FontSize=15,Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(info,Dock.Top);panel.Children.Add(info);
  var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
  var check=new CheckBox{Foreground=Foreground,Margin=new Thickness(0,0,0,12),IsEnabled=lines.Length>0,Content=lines.Length>0?"Include the exclusive files below and remove empty mod folders":"No verified exclusive files. Existing settings and folders will stay."};
  if(optional){DockPanel.SetDock(check,Dock.Top);panel.Children.Add(check);}
  var list=new TextBox{Style=(Style)FindResource(typeof(TextBox)),Text=string.Join(Environment.NewLine,lines),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};panel.Children.Add(list);
  var cancelButton=new Button{Content="Cancel",IsCancel=true,Style=(Style)FindResource(typeof(Button))};
  var ok=new Button{Content=action,Style=(Style)FindResource(typeof(Button)),Background=optional?Brushes.Maroon:Brushes.SteelBlue};
  ok.Click+=(_,_)=>w.DialogResult=true;bar.Children.Add(cancelButton);bar.Children.Add(ok);
  var yes=w.ShowDialog()==true;include=check.IsChecked==true;return yes;
 }
 async Task InstallParts(string path,string hash,Profile p,string folder,string repo,string tag,Item? target){
  var parts=await Task.Run(()=>Unpack(path,p,folder));
  var index=0;
  foreach(var part in parts){
   Say($"Checking {++index}/{parts.Count} • {Path.GetFileName(part.Key)}");
   part.Hash=part.Source==path?hash:await ScanChecked(part.Source);
   if(part.Plugin){
    Validate(part.Source);
    if(vtKey!=""&&calls.Count>=4){
     var wait=calls.Peek().AddSeconds(61)-DateTime.UtcNow;
     if(wait>TimeSpan.Zero){Say("Waiting for VirusTotal quota.");await Task.Delay(wait);}
    }
    if(!await Gate(part.Source,part.Hash))return;
   }
  }
  await Task.Run(()=>Plan(parts,repo,target));
  var lines=parts.Select(x=>(x.Keep?"Keep existing":x.Previous!=""?"Update with backup":x.Plugin?"Install disabled":"Add")+"   •   "+x.Dest).ToArray();
  if(!Preview("Review installation",$"{repo}   /   {tag}\nDefender found no threats. Check each destination. New plugins start disabled. Existing settings are preserved.",lines,"Install",false,out _))return;
  if(Ready()!=p)throw new IOException("Profile changed.");
  await Task.Run(()=>Commit(parts,repo,tag,Save));
  ReadLocal();View(false);Say($"Installed {parts.Count(x=>!x.Keep)} files. Kept {parts.Count(x=>x.Keep)} existing files.");
 }
}

