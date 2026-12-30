using System.IO.Compression;
partial class Manager{
 static Match PackNumber(string name)=>Regex.Match(name,@"^(?<base>.*?)(?:[-_. ]|^)pack[-_. ]?(?<n>\d{1,3})(?=[-_. ]).*\.zip$",RegexOptions.IgnoreCase);
 static Asset[] PackGroup(Asset[] assets,Asset choice){
  var m=PackNumber(choice.name);
  if(!m.Success)return [];
  var same=assets.Select(a=>(a,m:PackNumber(a.name))).Where(x=>x.m.Success&&Paths.Equals(x.m.Groups["base"].Value,m.Groups["base"].Value))
   .Select(x=>(x.a,n:int.Parse(x.m.Groups["n"].Value))).OrderBy(x=>x.n).ToArray();
  if(same.Length==0||same[0].n!=1||same.Select(x=>x.n).Distinct().Count()!=same.Length)return [];
  return same.Select(x=>x.a).ToArray();
 }
 Asset[] ChoosePacks(Asset[] group,Asset selected){
  var w=new Window{Owner=this,Title="Choose release packs",Width=745,Height=575,MinWidth=480,MinHeight=350,Background=Background,Foreground=Foreground,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  var root=new DockPanel{Margin=new Thickness(20)};w.Content=root;
  var label=new TextBlock{Text=$"{group.Length} matching ZIPs  /  Choose the packs to merge into one installation. Existing files are checked before any changes.",TextWrapping=TextWrapping.Wrap,FontSize=15,Margin=new Thickness(0,0,0,12)};
  DockPanel.SetDock(label,Dock.Top);root.Children.Add(label);
  var bar=new WrapPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bar,Dock.Bottom);root.Children.Add(bar);
  var list=new StackPanel();root.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  var core=Regex.IsMatch(group[0].name,@"[-_. ]core[-_. ]",RegexOptions.IgnoreCase);
  var boxes=group.Select(a=>new CheckBox{Content=a.name,Foreground=Foreground,IsEnabled=!core||a!=group[0],IsChecked=a==selected||core&&a==group[0],Margin=new Thickness(6)}).ToArray();
  foreach(var b in boxes)list.Children.Add(b);
  Asset[] Selection()=>group.Where((a,i)=>boxes[i].IsChecked==true).ToArray();
  void All(bool value){foreach(var b in boxes)if(b.IsEnabled)b.IsChecked=value;}
  bar.Children.Add(BuildButton("Select all",()=>All(true)));
  bar.Children.Add(BuildButton(core?"Core only":"Clear",()=>All(false)));
  bar.Children.Add(BuildButton("Download selected",()=>{if(Selection().Length>0)w.DialogResult=true;}));
  bar.Children.Add(BuildButton("Cancel",()=>w.Close()));
  return ShowPopup(w)==true?Selection():[];
 }
 const long PackLimit=16L*1024*1024*1024;
 static void CheckSpace(string path,long required){
  var root=Path.GetPathRoot(Path.GetFullPath(path))!;
  if(root.StartsWith(@"\\")||required<=0)return;
  var free=new DriveInfo(root).AvailableFreeSpace;
  if(free<required+268435456L)throw new IOException($"Insufficient space on {root} / need {required/1048576+256:N0} MiB including reserve, {free/1048576:N0} MiB free.");
 }
 // Keep the original archives open for review and extraction. No combined ZIP
 // is written, and no individual download gets a larger extraction allowance.
 sealed class PackSet:IDisposable{
  readonly List<ZipArchive> opened=[];
  public readonly Dictionary<string,ZipArchiveEntry> Files=new(Paths);
  public long Expanded{get;private set;}
  long downloaded;
  public void Add(string path){
   if((downloaded+=new FileInfo(path).Length)>PackLimit)throw new IOException("Selected downloads exceed 16 GiB. Choose fewer packs.");
   var zip=ZipFile.OpenRead(path);opened.Add(zip);
   foreach(var (name,entry) in IndexZip(zip)){
    if(!Files.TryAdd(name,entry))throw new InvalidDataException("Packs contain the same path. Choose compatible packs: "+name);
    Expanded+=entry.Length;
    if(Files.Count>ArchiveEntryLimit||Expanded>PackLimit)throw new InvalidDataException("Selected packs exceed 65,536 files or 16 GiB extracted. Choose fewer packs.");
   }
  }
  public List<Part> Extract(string temp,Profile p,string folder,string? expected,CancellationToken token=default,IProgress<(string label,double? fraction)>? progress=null){
   if(!p.Roots.Contains(folder,Paths))throw new InvalidDataException("Unknown plugin destination.");
   var stage=Path.Combine(temp,"extracted");
   var layout=ArchiveLayout(new(Files,Paths),p,folder,stage,expected,true);
   var sizes=layout.Select(part=>(part.Key,Size:Files[Path.GetRelativePath(stage,part.Source)].Length)).ToList();
   var tempDrive=Path.GetPathRoot(temp);
   long staged=sizes.Sum(x=>x.Size);
   CheckSpace(temp,staged);
   foreach(var drive in sizes.GroupBy(x=>Path.GetPathRoot(x.Key)!,Paths))
    CheckSpace(drive.Key,drive.Sum(x=>x.Size)+(Paths.Equals(drive.Key,tempDrive)?staged:0));
   return ExtractParts(Files,stage,layout,token,progress);
  }
  public void Dispose(){foreach(var zip in opened)zip.Dispose();}
 }
 async Task InstallPacks(Asset[] chosen,Profile p,string folder,string repo,string tag,Item? target){
  var available=chosen.Count(a=>cfg.SavedPacks.TryGetValue(PackIdentity(repo,tag,a),out var item)&&File.Exists(item.Path));
  var resume=available>0&&Confirm($"Reuse {available} saved pack(s) for {repo} {tag}? Vice Forge will verify their hashes and download missing or changed files. Choose No to download everything again.");
  var temp=Directory.CreateTempSubdirectory("ViceForgePacks-");
  List<(string Name,string Hash)> checks=[];
  string[] Completed()=>checks.Select(x=>Path.Combine(temp.FullName,x.Name)).ToArray();
  try{
   using var packs=new PackSet();
   WithWorker("Downloading selected packs",async (token,progress)=>{
    foreach(var a in chosen){
    token.ThrowIfCancellationRequested();
    var path=Path.Combine(temp.FullName,SafeRelative(a.name));
    var number=$"{checks.Count+1}/{chosen.Length}";
    void Status(string message)=>progress.Report((message,(double)checks.Count/chosen.Length));
    Status($"Pack {number} / {a.name}");
    CheckSpace(temp.FullName,Math.Max(1,a.size));
    var prior=cfg.SavedPacks.GetValueOrDefault(PackIdentity(repo,tag,a));
    if(resume&&await RestorePack(prior,a,path,token))Say($"Reused verified pack {number} / {a.name}");
    else{
     Say($"Downloading pack {number} / {a.name}");
     await Download(a,path,new PackTransfer(number,token,Status,Say));
    }
    token.ThrowIfCancellationRequested();
    checks.Add((a.name,await FileHashAsync(path)));
    packs.Add(path);
    }
    return true;
   });
   Say($"Selected {checks.Count} packs / {packs.Files.Count:N0} files / {packs.Expanded/1048576:N0} MiB expanded.");
   var first=Path.Combine(temp.FullName,chosen[0].name);
   if(!await ReviewContents(first,p,repo,tag,target,false,checks,packs.Files))return;
   List<Part> parts;
   try{parts=WithProgress("Extracting selected packs",(token,progress)=>packs.Extract(temp.FullName,p,folder,target?.Key,token,progress));}
   catch(InvalidDataException ex)when(!Directory.Exists(Path.Combine(temp.FullName,"extracted"))){
    var stage=Path.Combine(temp.FullName,"extracted");
    var layout=RecoverLayout(packs.Files,p,folder,stage,target,ex,Completed());
    if(layout==null)return;
    CheckSpace(temp.FullName,layout.Sum(x=>packs.Files[Path.GetRelativePath(stage,x.Source)].Length));
    parts=WithProgress("Extracting selected files",(token,progress)=>ExtractParts(packs.Files,stage,layout,token,progress));
   }
   await FinishParts(first,checks[0].Hash,p,repo,tag,target,false,checks,parts);
  }catch(OperationCanceledException){Say("Pack installation canceled.");}
  catch(Exception ex){
   KeepArchives(Completed(),ex,folderPath=>{
    foreach(var (name,hash) in checks){
     var asset=chosen.Single(a=>a.name==name);
     cfg.SavedPacks[PackIdentity(repo,tag,asset)]=new(Path.Combine(folderPath,name),hash);
    }
    Save();Say("Choose the same release packs again to reuse these downloads.");
   });
   throw;
  }
  finally{CleanupImport(temp);}
 }
}
