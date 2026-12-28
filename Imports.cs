using System.IO.Compression;
using System.Reflection.PortableExecutable;

partial class Manager {
 static bool Nested(string name)=>Paths.Equals(Path.GetExtension(name),".zip");
 static bool Executable(string name)=>Paths.Equals(Path.GetExtension(name),".exe");
 static bool Documentation(string name)=>!Binary(name)&&!Executable(name)&&!Script(name)&&
  (Paths.Equals(Path.GetExtension(name),".md")||Regex.IsMatch(Path.GetFileName(name),@"^(readme|license|changelog|instructions|credits|install)([ ._-].*)?$",RegexOptions.IgnoreCase));
 static bool Importable(string path)=>Binary(path)||Nested(path);
 static string[] Dropped(DragEventArgs e)=>e.Data.GetData(DataFormats.FileDrop,false) as string[]??[];
 void DragMod(object sender,DragEventArgs e){
  if(!e.Data.GetDataPresent(DataFormats.FileDrop,false))return;
  var files=Dropped(e);
  e.Effects=!busy&&files.Length>0&&files.All(Importable)&&(e.AllowedEffects&DragDropEffects.Copy)!=0?DragDropEffects.Copy:DragDropEffects.None;
  e.Handled=true;
 }
 async void DropMod(object sender,DragEventArgs e){
  if(!e.Data.GetDataPresent(DataFormats.FileDrop,false))return;
  e.Handled=true;
  var paths=Dropped(e);
  await Run(()=>ImportFiles(paths));
 }
 async void ImportMod(object sender,RoutedEventArgs e){
  if(busy)return;
  var picker=new Microsoft.Win32.OpenFileDialog{Title="Import mod files",Filter="Mod files|*.zip;*.asi;*.dll",Multiselect=true};
  if(picker.ShowDialog(this)==true)await Run(()=>ImportFiles(picker.FileNames));
 }
 static async Task<string> StageLocal(string source,string temp){
  if(!Importable(source)||!Path.IsPathFullyQualified(source)||source.StartsWith(@"\\")||source[2..].Contains(':'))throw new IOException("Choose a local ZIP, ASI or DLL file.");
  Guard(source);
  var path=Path.Combine(temp,SafeRelative(Path.GetFileName(source)));
  using var input=File.Open(source,FileMode.Open,FileAccess.Read,FileShare.Read);
  if(input.Length is <=0 or >1073741824)throw new IOException("Choose a nonempty file of at most 1 GiB.");
  using var output=File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
  await input.CopyToAsync(output);
  return path;
 }
 async Task ImportFiles(string[] sources){
  foreach(var source in sources.Distinct(Paths)){
   var p=Ready();
   var temp=Directory.CreateTempSubdirectory("ViceForgeImport-");
   try{
    var path=await StageLocal(source,temp.FullName);
    var hash=await FileHashAsync(path);
    var file=new Asset(Path.GetFileName(path),"",new FileInfo(path).Length,"sha256:"+hash);
    var selection=Choose(p,"Local import",file.name,"Local file from "+source+"\nSHA-256 "+hash+"\nOnly install files from authors you trust. This import starts unlinked.",[file],null,true);
    if(selection==null)return;
    var folder=selection.Value.Item2;
    
    if(Nested(path)&&vtKey!="")Say(await Reputation(hash));
    await InstallParts(path,hash,p,folder,"","",null);
   }finally{CleanupImport(temp);}
  }
 }
 void CleanupImport(DirectoryInfo temp){
  try{temp.Delete(true);}catch(Exception e){Say("Temporary files still in use / "+temp.FullName+" / "+e.Message);}
 }
 static string[] InnerListing(ZipArchiveEntry entry){
  if(entry.Length>64*1024*1024)throw new InvalidDataException("Nested ZIP too large to preview (64 MiB maximum).");
  using var buffer=new MemoryStream();
  using var stream=entry.Open();
  var block=new byte[81920];
  int n;
  while((n=stream.Read(block))>0){
   if(buffer.Length+n>entry.Length)throw new InvalidDataException("Unexpected nested archive size.");
   buffer.Write(block,0,n);
  }
  buffer.Position=0;
  using var inner=new ZipArchive(buffer,ZipArchiveMode.Read);
  return inner.Entries.Take(500).Select(z=>$"{z.FullName[..Math.Min(300,z.FullName.Length)]}   ({z.Length:N0} bytes)").Append(inner.Entries.Count>500?"Only the first 500 entries are shown.":"End of list").ToArray();
 }
 bool ReviewInner(ZipArchiveEntry entry){
  var dialog=new Window{Owner=this,Title="Nested ZIP",Background=Background,Foreground=Foreground,Width=660,Height=410,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  var panel=new DockPanel{Margin=new Thickness(20)};dialog.Content=panel;
  var buttons=new WrapPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
  var title=new TextBlock{Text=entry.FullName+"\nThis inner archive will stay out of the game folder. You can inspect its contents without running files.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
  DockPanel.SetDock(title,Dock.Top);panel.Children.Add(title);
  var listing=new TextBox{Text="Choose View contents to list files, or skip this ZIP and continue installing the outer package.",TextWrapping=TextWrapping.Wrap,IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Style=(Style)FindResource(typeof(TextBox))};panel.Children.Add(listing);
  Button Add(string name){var button=new Button{Content=name,Style=(Style)FindResource(typeof(Button))};buttons.Children.Add(button);return button;}
  var view=Add("View contents");
  view.Click+=(_,_)=>{
   view.IsEnabled=false;
   try{listing.Text=string.Join(Environment.NewLine,InnerListing(entry));}
   catch(Exception e){listing.Text="Preview unavailable / "+e.Message;}
  };
  Add("Skip ZIP and continue").Click+=(_,_)=>dialog.DialogResult=true;
  Add("Cancel").IsCancel=true;
  return dialog.ShowDialog()==true;
 }
 static string[] InstallerChoices(IEnumerable<string> files){
  var names=files.ToArray();
  if(names.Any(x=>Binary(x)||Script(x)||Lua(x)||Rhai(x)||Paths.Equals(Path.GetFileName(x),Manifest)))return [];
  return names.Where(Executable).ToArray();
 }
 static string StageInstaller(Dictionary<string,ZipArchiveEntry> files,string choice,DirectoryInfo temp){
   if(!InstallerChoices(files.Keys).Contains(choice,Paths))throw new InvalidDataException("Invalid installer choice.");
   var exe=Path.Combine(temp.FullName,Path.GetFileName(choice));
   var selected=new Dictionary<string,ZipArchiveEntry>(Paths){[Path.GetFileName(choice)]=files[choice]};
   ExtractParts(selected,temp.FullName,[new Part(exe,exe,false)]);
   File.WriteAllText(exe+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n",System.Text.Encoding.ASCII);
   using var handle=File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.Read);
   using(var pe=new PEReader(handle,PEStreamOptions.LeaveOpen)){
    if(pe.PEHeaders.PEHeader==null||pe.PEHeaders.IsDll)throw new InvalidDataException("Not a Windows application.");
   }
   return exe;
 }
 async Task<bool> ReviewArchive(string path,Profile p,string repo){
  using var zip=ZipFile.OpenRead(path);
  var files=IndexZip(zip);
  foreach(var pair in files.Where(x=>Nested(x.Key)))if(!ReviewInner(pair.Value))return false;
  var excluded=files.Keys.Where(SkipTool).ToArray();
  if(excluded.Length>0)Say($"Skipping {excluded.Length} build, source or installer files. No shell scripts will run.");
  var choices=InstallerChoices(files.Keys.Where(x=>!SkipTool(x)));
  if(choices.Length==0){
   var extras=files.Keys.Where(Executable).ToArray();
   return extras.Length==0||Preview("Extra applications","This package includes plugins. The following EXEs will be excluded and will not run.",extras,"Skip EXEs and continue",false,out _);
  }
  var choice=choices[0];
  if(choices.Length>1){
   var dlg=new Window{Title="Choose one installer",Owner=this,Background=Background,Foreground=Foreground,Width=620,Height=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
   var panel=new DockPanel{Margin=new Thickness(20)};dlg.Content=panel;
   var next=new Button{Content="Review selected installer",Style=(Style)FindResource(typeof(Button)),IsEnabled=false};
   DockPanel.SetDock(next,Dock.Bottom);panel.Children.Add(next);
   var list=new ListBox{ItemsSource=choices,Style=(Style)FindResource(typeof(ListBox))};panel.Children.Add(list);
   list.SelectionChanged+=(_,_)=>next.IsEnabled=list.SelectedIndex>=0;
   next.Click+=(_,_)=>dlg.DialogResult=true;
   if(dlg.ShowDialog()!=true)return false;
   choice=(string)list.SelectedItem;
  }
  var temp=Directory.CreateTempSubdirectory("ViceForgeInstaller-");
  try{
   var exe=await Task.Run(()=>StageInstaller(files,choice,temp));
   using var handle=File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.Read);
   var hash=await FileHashAsync(exe);
   if(vtKey!=""){Say(await Reputation(hash));}
   else if(!ReportDialog(Path.GetFileName(exe),hash,true))return false;
   var origin=repo==""?"Local import":repo;
   if(!Preview("External installer",$"{origin} / {Path.GetFileName(path)}\nThis ZIP contains an installer instead of a plugin. Running it can change your computer outside ViceForge. Only continue if you trust the publisher. You control all setup prompts. ViceForge cannot undo these changes.",
    [choice,"SHA-256 "+hash,vtKey==""?"VirusTotal was not verified automatically.":"VirusTotal reported no detections.","Only the selected EXE will be launched. No setup arguments will be supplied."],"Run installer",false,out _))return false;
   if(Ready()!=p||await FileHashAsync(exe)!=hash)throw new IOException("Installer or profile changed.");
   using var process=Process.Start(new ProcessStartInfo(exe){UseShellExecute=true,WorkingDirectory=temp.FullName})??throw new IOException("Installer could not start.");
   Say("Complete the external setup yourself. ViceForge will wait.");
   await process.WaitForExitAsync();
   ReadLocal();View(false);Say($"Installer closed with exit code {process.ExitCode}. Verify the installation in the selected profile.");
  }finally{CleanupImport(temp);}
  return false;
 }
}
