using System.IO.Compression;
partial class Manager{
 static string[] RecoveryRoots(Profile p)=>p.Roots.Append(Path.Combine(p.Runner,"scripts")).Distinct(Paths).ToArray();
 static Part RedirectPart(Profile p,string stage,string name,string root,string sub){
  if(!RecoveryRoots(p).Contains(root,Paths))throw new InvalidDataException("Choose a folder in this launcher.");
  var file=Path.GetFileName(SafeRelative(name));
  bool binary=Binary(name),script=Script(name)||Lua(name)||Rhai(name);
  bool scripts=Paths.Equals(root,Path.Combine(p.Runner,"scripts"));
  if(Protected(file)||Paths.Equals(file,Manifest)||SkipTool(name)||name.Split('\\').Any(x=>Paths.Equals(x,"packages")||Paths.Equals(x,"ModStore"))||
    !(binary||script||ResourceFile(file)||Regex.IsMatch(file,@"\.(enabled|vian)$",RegexOptions.IgnoreCase)))
   throw new InvalidDataException("Cannot redirect this component. Use a supported installer or exclude it / "+name);
  if(binary&&(scripts||sub!="")||script&&!scripts)
   throw new InvalidDataException("Choose a top-level mod folder for binaries and the scripts folder for scripts.");
  var rel=SafeRelative(sub==""?file:Path.Combine(SafeRelative(sub),file));
  if(rel.Split('\\').Any(n=>Paths.Equals(n,"ModStore")||Paths.Equals(n,"packages")||Paths.Equals(n,"a6")))throw new InvalidDataException("Reserved destination.");
  var dest=Path.Combine(root,rel);Guard(dest);
  return new(Path.Combine(stage,name),dest,binary||ScriptEntry(file));
 }
 static List<Part> SelectedLayout(Dictionary<string,ZipArchiveEntry> files,IEnumerable<string> selection,Profile p,string folder,string stage,string? expected,Dictionary<string,Part>? routes=null){
  if(!p.Roots.Contains(folder,Paths))throw new InvalidDataException("Choose a supported mod folder.");
  var subset=new Dictionary<string,ZipArchiveEntry>(Paths);
  var manual=new List<Part>();
  foreach(var key in selection){
   SafeRelative(key);
   if(!files.TryGetValue(key,out var entry))throw new InvalidDataException("Unexpected ZIP selection.");
   if(routes!=null&&routes.TryGetValue(key,out var route)){
    manual.Add(route);
    if(Binary(key))subset.Add(key,entry);
   }
   else subset.Add(key,entry);
  }
  if(manual.Count==0&&subset.Count==0)throw new InvalidDataException("Select files to install.");
  if(manual.Count>0&&subset.Keys.Any(x=>Paths.Equals(Path.GetFileName(x),Manifest)))throw new InvalidDataException("VISE package paths must match their manifest.");
  var parts=subset.Count==0?new List<Part>():ArchiveLayout(subset,p,folder,stage,manual.Count==0?expected:null,true);
  var moved=manual.Select(x=>x.Source).ToHashSet(Paths);
  parts.RemoveAll(x=>moved.Contains(x.Source));
  parts.AddRange(manual);
  if(!parts.Any(x=>x.Plugin||x.PackageId!=""))throw new InvalidDataException("Include a supported mod entry point.");
  if(expected!=null&&!parts.Any(x=>Paths.Equals(x.Key,expected)||x.PackageId!=""))throw new InvalidDataException("The selected update must retain its original entry.");
  var destinations=new HashSet<string>(Paths);
  foreach(var part in parts)if(!destinations.Add(part.Key))throw new InvalidDataException("Duplicate destination / "+part.Key);
  foreach(var part in parts)for(var parent=Path.GetDirectoryName(part.Key);parent!=null;parent=Path.GetDirectoryName(parent))
   if(destinations.Contains(parent))throw new InvalidDataException("File conflicts with folder / "+parent);
  return parts;
 }
 async Task GuidedInstall(string path,Profile p,string folder,string repo,string tag,Item? target,bool automatic,List<(string Name,string Hash)> checks,Dictionary<string,ZipArchiveEntry> files,bool packs){
  var temp=Path.GetDirectoryName(path)!;
  Exception? failure=null;
  var routes=new Dictionary<string,Part>(Paths);
  var excluded=new HashSet<string>(Paths);
  while(true){
   if(Ready()!=p)throw new IOException("Profile changed.");
   var stage=Path.Combine(temp,"extracted");
   bool commit=false,extracting=false,reviewingInstaller=false;
   try{
    List<Part>? layout=null;
    if(failure!=null){
     automatic=false;
     layout=RecoverLayout(files,p,folder,stage,target,failure,routes,excluded);
     if(layout==null)return;
    }
    if(layout==null||layout.Count==0){
     reviewingInstaller=true;
     if(!await ReviewContents(path,p,repo,tag,target,automatic,new(checks),files,failure!=null))return;
     reviewingInstaller=false;
     foreach(var name in files.Keys)SafeRelative(name);
     layout=await Task.Run(()=>ArchiveLayout(new(files,Paths),p,folder,stage,target?.Key,true));
    }
    var sizes=layout.Select(x=>(x.Key,Size:files[Path.GetRelativePath(stage,x.Source)].Length)).ToArray();
    long expanded=sizes.Sum(x=>x.Size);
    CheckSpace(temp,expanded);
    foreach(var drive in sizes.GroupBy(x=>Path.GetPathRoot(x.Key)!,Paths))
     CheckSpace(drive.Key,drive.Sum(x=>x.Size)+(Paths.Equals(drive.Key,Path.GetPathRoot(temp))?expanded:0));
    if(Directory.Exists(stage))throw new IOException("Staging folder already exists.");
    extracting=true;
    var parts=packs?WithProgress("Extracting selected files",(token,progress)=>ExtractParts(files,stage,layout,token,progress)):
     await Task.Run(()=>ExtractParts(files,stage,layout));
    await FinishParts(path,checks[0].Hash,p,repo,tag,target,automatic,new(checks),parts,()=>commit=true);
    return;
   }catch(Exception ex)when(!commit&&!reviewingInstaller&&ex is InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){
    Say("Install review / "+p.Runner+" / "+Failure(ex));
    failure=ex;
    if(extracting&&Directory.Exists(stage)){
     Guard(stage);
     await Task.Run(()=>CleanupImport(new DirectoryInfo(stage)));
     if(Directory.Exists(stage))throw;
    }
   }
  }
 }
 List<Part>? RecoverLayout(Dictionary<string,ZipArchiveEntry> files,Profile p,string folder,string stage,Item? target,Exception issue,Dictionary<string,Part> routes,HashSet<string> excluded){
  var w=ToolWindow(this,"Resolve installation");w.Width=920;
  var panel=new StackPanel{Margin=new Thickness(18)};
  w.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var error=new TextBlock{Text=Failure(issue),Foreground=System.Windows.Media.Brushes.Wheat,TextWrapping=TextWrapping.Wrap};
  panel.Children.Add(error);
  panel.Children.Add(new TextBlock{Text=p.Label+" / Select files with Ctrl or Shift. Assign a folder to place the highlighted files there by filename. Other files keep automatic placement unless excluded. Cancel clears temporary downloads. Check Setup history for changes from failed installers.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)});
  var names=files.Keys.OrderBy(n=>n,Paths).ToArray();
  var list=PreviewRows([]);list.SelectionMode=SelectionMode.Extended;
  list.Height=Math.Min(340,SystemParameters.WorkArea.Height*0.4);panel.Children.Add(list);
  void Update(){
   var index=list.SelectedIndex;
   list.ItemsSource=names.Select(n=>excluded.Contains(n)?"Skip / "+n:routes.TryGetValue(n,out var x)?n+" → "+x.Key:"Auto / "+n).ToArray();
   if(index>=0){list.SelectedIndex=index;list.ScrollIntoView(list.SelectedItem);}
  }
  Update();
  var reason=Failure(issue);
  var bad=Array.FindIndex(names,n=>reason.Contains(n,StringComparison.OrdinalIgnoreCase));
  if(bad<0)bad=Array.FindIndex(names,n=>reason.Contains(Path.GetFileName(n),StringComparison.OrdinalIgnoreCase));
  if(bad>=0){list.SelectedIndex=bad;list.ScrollIntoView(list.SelectedItem);}
  var root=new ComboBox{ItemsSource=RecoveryRoots(p),SelectedItem=folder,Padding=new Thickness(6),Margin=new Thickness(0,8,0,6)};panel.Children.Add(root);
  panel.Children.Add(new TextBlock{Text="Optional subfolder inside the selected destination"});
  var sub=new TextBox{MaxLength=160,Margin=new Thickness(0,4,0,6)};panel.Children.Add(sub);
  var bar=new WrapPanel();panel.Children.Add(bar);
  List<Part>? result=null;
  void Button(string label,Action act)=>bar.Children.Add(BuildButton(label,()=>{
   try{act();}catch(Exception ex){error.Text=Failure(ex);Say("ZIP selection / "+Failure(ex));}
  }));
  string[] Selected(){
   var selected=list.SelectedItems.Cast<string>().ToHashSet();
   if(selected.Count==0)throw new InvalidDataException("Highlight one or more files first.");
   return list.Items.Cast<string>().Select((s,i)=>(s,i)).Where(x=>selected.Contains(x.s)).Select(x=>names[x.i]).ToArray();
  }
  Button("Assign folder",()=>{
   var mapped=Selected().ToDictionary(n=>n,n=>RedirectPart(p,stage,n,root.SelectedItem as string??"",sub.Text.Trim()),Paths);
   foreach(var (n,x) in mapped){routes[n]=x;excluded.Remove(n);}
   Update();
  });
  Button("Exclude",()=>{excluded.UnionWith(Selected());Update();});
  Button("Include only selection",()=>{var selected=Selected();excluded.Clear();excluded.UnionWith(names.Except(selected,Paths));Update();});
  Button("Reset all",()=>{routes.Clear();excluded.Clear();Update();});
  bar=new WrapPanel{Margin=new Thickness(0,8,0,0)};panel.Children.Add(bar);
  Button("Review destinations",()=>{
   result=SelectedLayout(files,names.Where(n=>!excluded.Contains(n)),p,folder,stage,target?.Key,routes);
   w.DialogResult=true;
  });
  if(EligibleInstallers(files).Length>0)Button("Choose installer…",()=>{result=[];w.DialogResult=true;});
  Button("Cancel",w.Close);
  return ShowPopup(w)==true?result:null;
 }
}
