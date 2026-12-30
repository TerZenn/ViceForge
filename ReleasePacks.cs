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
 static void MergePacks(IEnumerable<string> paths,string output){
  using var result=ZipFile.Open(output,ZipArchiveMode.Create);
  var seen=new HashSet<string>(Paths);long total=0;
  foreach(var path in paths){
   using var input=ZipFile.OpenRead(path);
   foreach(var (name,file) in IndexZip(input)){
    if(!seen.Add(name))throw new InvalidDataException("Packs contain the same path. Choose compatible packs: "+name);
    if(seen.Count>ArchiveEntryLimit||(total+=file.Length)>2147483648L)throw new InvalidDataException("Selected packs exceed the extraction limit.");
    using var read=file.Open();
    using var write=result.CreateEntry(name.Replace('\\','/'),CompressionLevel.NoCompression).Open();
    var buffer=new byte[81920];long copied=0;int n;
    while((n=read.Read(buffer))>0){
     if((copied+=n)>file.Length)throw new InvalidDataException("Pack entry exceeds its declared size.");
     write.Write(buffer,0,n);
    }
    if(copied!=file.Length)throw new InvalidDataException("Truncated pack entry.");
   }
  }
 }
 async Task InstallPacks(Asset[] chosen,Profile p,string folder,string repo,string tag,Item? target){
  var temp=Directory.CreateTempSubdirectory("ViceForgePacks-");
  try{
   List<(string Name,string Hash)> checks=[];List<string> paths=[];long total=0;
   foreach(var a in chosen){
    var path=Path.Combine(temp.FullName,SafeRelative(a.name));
    Say($"Downloading pack {paths.Count+1}/{chosen.Length} / {a.name}");
    await Download(a,path);
    if((total+=new FileInfo(path).Length)>2147483648L)throw new IOException("Combined downloads exceed 2 GiB.");
    checks.Add((a.name,await FileHashAsync(path)));paths.Add(path);
   }
   var merged=Path.Combine(temp.FullName,"combined.zip");
   await Task.Run(()=>MergePacks(paths,merged));
   await InstallParts(merged,await FileHashAsync(merged),p,folder,repo,tag,target,false,checks);
  }finally{CleanupImport(temp);}
 }
}