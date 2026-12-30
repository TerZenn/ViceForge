using System.IO.Compression;
using System.Reflection.PortableExecutable;

partial class Manager {
 static bool Nested(string name)=>Seven(name)||Paths.Equals(Path.GetExtension(name),".zip");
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
  var picker=new Microsoft.Win32.OpenFileDialog{Title="Import mod files",Filter="Mod files|*.zip;*.7z;*.asi;*.dll",Multiselect=true};
  if(picker.ShowDialog(this)==true)await Run(()=>ImportFiles(picker.FileNames));
 }
 static async Task<string> StageLocal(string source,string temp){
  if(!Importable(source)||!Path.IsPathFullyQualified(source)||source.StartsWith(@"\\")||source[2..].Contains(':'))throw new IOException("Choose a local ZIP, 7z, ASI or DLL file.");
  Guard(source);
  var path=Path.Combine(temp,SafeRelative(Path.GetFileName(source)));
  using var input=File.Open(source,FileMode.Open,FileAccess.Read,FileShare.Read);
  if(input.Length is <=0 or >1073741824)throw new IOException("Choose a nonempty file of at most 1 GiB.");
  using var output=File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
  await input.CopyToAsync(output);
  return path;
 }
 async Task ImportFiles(string[] sources){
  var queue=sources.Distinct(Paths).ToArray();
  foreach(var source in queue){
   if(!EnsureArchiveReader(Path.GetFileName(source)))continue;
   var p=Ready();
   var temp=Directory.CreateTempSubdirectory("ViceForgeImport-");
   try{
    var path=await StageLocal(source,temp.FullName);
    var hash=await FileHashAsync(path);
    var file=new Asset(Path.GetFileName(path),"",new FileInfo(path).Length,"sha256:"+hash);
    var selection=Choose(p,"Local import",file.name,"Local file from "+source+"\nSHA-256 "+hash+"\nOnly install files from authors you trust. Vice Forge Launcher will check for a catalog match.",[file],null,true);
    if(selection==null){if(source!=queue[^1]&&Confirm("Skip this file and continue with the remaining imports?"))continue;return;}
    var folder=selection.Value.Item2;
    
    if(Nested(path)&&vtKey!="")Say(await Reputation(hash));
    await InstallParts(path,hash,p,folder,"","",null);
   }catch(Exception ex)when(source!=queue[^1]){
    Say(Path.GetFileName(source)+" / "+ex.Message);
    if(!Confirm(ex.Message+"\nContinue with the remaining imports?"))return;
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
  if(Seven(entry.Name)){
   var dir=Directory.CreateTempSubdirectory("ViceForgePreview-");
   try{
    var file=Path.Combine(dir.FullName,"preview.7z");
    using(var output=File.Create(file))buffer.CopyTo(output);
    return SevenList(file).Take(500).Select(item=>item.Name+" / "+item.Size+" bytes").ToArray();
   }finally{dir.Delete(true);}
  }
  using var inner=new ZipArchive(buffer,ZipArchiveMode.Read);
  return inner.Entries.Take(500).Select(z=>$"{z.FullName[..Math.Min(300,z.FullName.Length)]}   ({z.Length:N0} bytes)").Append(inner.Entries.Count>500?"Only the first 500 entries are shown.":"End of list").ToArray();
 }
 bool ReviewInner(ZipArchiveEntry entry){
  var dialog=new Window{Owner=this,Title="Nested archive",Background=Background,Foreground=Foreground,Width=660,Height=410,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  var panel=new DockPanel{Margin=new Thickness(20)};dialog.Content=panel;
  var buttons=new WrapPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
  var title=new TextBlock{Text=entry.FullName+"\nThis inner archive will stay out of the game folder. You can inspect its contents without running files.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
  DockPanel.SetDock(title,Dock.Top);panel.Children.Add(title);
  var listing=new TextBox{Text="Choose View contents to list files, or skip this archive and continue installing the outer package.",TextWrapping=TextWrapping.Wrap,IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Style=(Style)FindResource(typeof(TextBox))};panel.Children.Add(listing);
  Button Add(string name){var button=new Button{Content=name,Style=(Style)FindResource(typeof(Button))};buttons.Children.Add(button);return button;}
  var view=Add("View contents");
  view.Click+=(_,_)=>{
   view.IsEnabled=false;
   try{listing.Text=string.Join(Environment.NewLine,InnerListing(entry));}
   catch(Exception e){listing.Text="Preview unavailable / "+e.Message;}
  };
  Add("Skip archive and continue").Click+=(_,_)=>dialog.DialogResult=true;
  Add("Cancel").IsCancel=true;
  return dialog.ShowDialog()==true;
 }
}
