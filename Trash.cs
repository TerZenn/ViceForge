using System.Windows.Media;
partial class Manager{
 record DeletedMod(string PathName,string Name,string Folder,string Time){
  public override string ToString()=>$"{Time}     {Folder}     {Name}";
 }
 static IEnumerable<string> PluginFolders(Profile p){
  foreach(var part in p.ManagedFolders()){
   var root=Path.Combine(p.Dir,part);
   yield return root;
   yield return Path.Combine(root,".disabled");
   if(Paths.Equals(root,p.Plugins))yield return root+"-off";
  }
 }
 static string TrashSlot(Profile p,string folder){
  var relative=p.Relative(folder);
  return Path.IsPathRooted(relative)?Path.Combine("external",ImageKey(folder.ToLowerInvariant())):relative;
 }
 static string TrashRoot(Profile p)=>Path.Combine(p.Dir,".G6-Trash");
 static string VerifyPlugin(Profile p,Item item){
  if(item.Core||(!Binary(item.Name)&&!ScriptEntry(item.Name))||Protected(item.Name)||Path.GetFileName(item.Name)!=item.Name)throw new IOException("Protected or invalid plugin.");
  var file=item.PathName;
  Guard(file);
  if(!File.Exists(file)||!PluginFolders(p).Contains(Path.GetDirectoryName(file),StringComparer.OrdinalIgnoreCase)||
    !(Path.GetFileName(file)==item.Name||Path.GetFileName(file)==item.Name+".disabled"))throw new IOException("Plugin changed or outside this profile. Refresh and try again.");
  return Stamp(file);
 }
 static string MoveToTrash(Profile p,Item item,string stamp){
  if(VerifyPlugin(p,item)!=stamp)throw new IOException("The file changed. Refresh before deleting.");
  var folder=TrashSlot(p,Path.GetDirectoryName(item.PathName)!);
  var bin=Path.Combine(TrashRoot(p),folder);
  Guard(bin);Directory.CreateDirectory(bin);Guard(bin);
  var token=DateTime.UtcNow.ToString("yyyyMMddHHmmss")+"-"+Guid.NewGuid().ToString("N");
  var dest=Path.Combine(bin,token+"-"+item.Name+".removed");
  File.Move(item.PathName,dest);return dest;
 }
 static List<DeletedMod> Deleted(Profile p){
  var rows=new List<DeletedMod>();
  foreach(var folder in PluginFolders(p)){
   var relative=TrashSlot(p,folder);
   var bin=Path.Combine(TrashRoot(p),relative);
   Guard(bin);if(!Directory.Exists(bin))continue;
   foreach(var path in Directory.EnumerateFiles(bin,"*.removed")){
    var m=Regex.Match(Path.GetFileName(path),@"^(\d{14})-[a-f0-9]{32}-(.+\.(?:asi|dll|luau|lua|rhai))\.removed$",RegexOptions.IgnoreCase);
    if(!m.Success||Protected(m.Groups[2].Value)||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))continue;
    if(!DateTime.TryParseExact(m.Groups[1].Value,"yyyyMMddHHmmss",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.AssumeUniversal,out var when))continue;
    rows.Add(new(path,m.Groups[2].Value,relative,when.ToString("yyyy-MM-dd HH:mm:ss")));
   }
  }
  return rows.Concat(ArchivedPackages(p)).OrderByDescending(x=>x.Time).ToList();
 }
 static void ChangeDeleted(Profile p,DeletedMod row,bool permanently){
  Guard(row.PathName);
  if(!Deleted(p).Contains(row))throw new IOException("This Trash entry has changed.");
  if(permanently){File.Delete(row.PathName);return;}
  var folder=PluginFolders(p).First(f=>Paths.Equals(TrashSlot(p,f),row.Folder));Guard(folder);
  if(!Directory.Exists(folder))throw new IOException("Original folder missing. Restore canceled.");
  var original=Path.Combine(folder,row.Name);
  if(File.Exists(original)||File.Exists(original+".disabled"))throw new IOException("A copy already exists. Nothing was overwritten.");
  var off=p.ManagedFolders().Contains(p.Relative(folder),Paths)?".disabled":"";
  File.Move(row.PathName,original+off);
 }
 void RefreshFiles(){
  var filter=Filter.Text;ReadLocal();View(false);Filter.Text=filter;Rows.SelectedItem=null;
 }
 async void DeleteMod(object sender,RoutedEventArgs e)=>await Run(async()=>{
  var p=Ready();var it=Pick();
  if(online||!installed.Contains(it))throw new IOException("Select an installed mod.");
  if(!expanded&&Members(it).Count>1){expanded=true;Display();MessageBox.Show(this,"Components are now visible. Select the individual file to delete. Shared companions stay protected.");return;}
  GuardShared(it);
  if(it.PackageId!=""){
   var dir=VerifyPackage(p,it);
   if(Confirm("Move the entire VISE package, including its private settings, to Trash?\n"+dir)&&Ready()==p){
    ArchivePackage(p,VerifyPackage(p,it),it.PackageId);RefreshFiles();
   }
   return;
  }
  var stamp=VerifyPlugin(p,it);
  List<string> extras=[];
  try{if(cfg.Resources.Any(r=>r.Owners.Contains(it.Key,Paths))||cfg.Comparisons.Any(m=>Paths.Equals(m.Key,it.Key)))extras=await Task.Run(()=>Exclusive(p,it));}
  catch(Exception ex){Say("Companion cleanup unavailable • "+ex.Message);}
  if(!Preview("Delete mod",$"Move {it.Name} to {p.Label} Trash?\n{it.PathName}\n\nCheck the optional list, including private ZIP matches. Shared and uncertain companions stay in place. Restored plugins start disabled.",extras.ToArray(),"Move to Trash",true,out var include))return;
  if(Ready()!=p)throw new IOException("Profile changed.");
  await Task.Run(()=>TrashGroup(p,it,stamp,include?extras:[],Save));
  Say(it.Name+" moved to Trash with "+(include?extras.Count:0)+" companion files.");RefreshFiles();
 });
 async void ViewTrash(object sender,RoutedEventArgs e)=>await Run(()=>{
  var p=profile??throw new IOException("Select a launcher first.");
  var win=new Window{Owner=this,Title="Vice Forge Launcher   /   Trash",Background=Background,Foreground=Foreground,Width=690,Height=440,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  var panel=new DockPanel{Margin=new Thickness(22)};win.Content=panel;
  var title=new TextBlock{Text="Trash   /   "+p.Label,FontSize=21,Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(title,Dock.Top);panel.Children.Add(title);
  var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
  var note=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0),Foreground=Brushes.LightSteelBlue};DockPanel.SetDock(note,Dock.Bottom);panel.Children.Add(note);
  var list=new ListBox{Style=(Style)FindResource(typeof(ListBox)),ItemContainerStyle=(Style)FindResource(typeof(ListBoxItem))};panel.Children.Add(list);
  Button ActionButton(string text,string color){
   var b=new Button{Content=text,Style=(Style)FindResource(typeof(Button)),Background=(Brush)new BrushConverter().ConvertFromString(color)!};bar.Children.Add(b);return b;
  }
  var restore=ActionButton("Restore disabled","#155EA9");var purge=ActionButton("Delete permanently","#763445");var close=ActionButton("Close","#26374B");
  void ReloadTrash(){
   list.ItemsSource=Deleted(p);restore.IsEnabled=purge.IsEnabled=false;
   note.Text=list.Items.Count==0?"Trash is empty.":"Restored plugins stay disabled until you enable them. Trash uses disk space until you delete files permanently.";
  }
  void Apply(bool permanent){
   if(list.SelectedItem is not DeletedMod row)return;
   try{
    if(Ready()!=p)throw new IOException("Profile changed.");
    if(permanent&&row.Folder=="VISE"&&!Confirm("Permanently delete this entire archived VISE folder and all its contents?\n"+row.PathName))return;
    if(permanent&&row.Folder!="VISE"&&MessageBox.Show(win,$"Permanently delete {row.Name} and {cfg.TrashFiles.GetValueOrDefault(row.PathName)?.Count??0} companion files?\n\n{row.PathName}\n\nThis cannot be undone.","Vice Forge Launcher Trash",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    if(row.Folder=="VISE")RestorePackage(p,row,permanent);else RecoverGroup(p,row,permanent,Save);Say(row.Name+(permanent?" permanently deleted.":" restored disabled."));ReloadTrash();RefreshFiles();
   }catch(Exception ex){note.Text=ex.Message;}
  }
  list.SelectionChanged+=(_,_)=>{restore.IsEnabled=purge.IsEnabled=list.SelectedItem!=null;if(list.SelectedItem is DeletedMod row)note.Text=$"{cfg.TrashFiles.GetValueOrDefault(row.PathName)?.Count??0} companion files • Restored plugins start disabled.";};
  restore.Click+=(_,_)=>Apply(false);purge.Click+=(_,_)=>Apply(true);close.Click+=(_,_)=>win.Close();
  ReloadTrash();win.ShowDialog();return Task.CompletedTask;
 });
}
