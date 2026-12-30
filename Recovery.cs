using System.IO.Compression;
record SavedPack(string Path,string Hash);
partial class Manager{
 static string PackIdentity(string repo,string tag,Asset asset){
  var binding=string.Join("\n",repo,tag,asset.name,asset.browser_download_url,asset.digest,asset.size.ToString(System.Globalization.CultureInfo.InvariantCulture));
  return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(binding)));
 }
 static async Task<bool> RestorePack(SavedPack? saved,Asset asset,string path,CancellationToken token){
  if(saved==null||!Paths.Equals(Path.GetFileName(saved.Path),asset.name)||!File.Exists(saved.Path))return false;
  Guard(saved.Path);
  var length=new FileInfo(saved.Path).Length;
  if(length is <=0 or >1073741824||asset.size>0&&asset.size!=length)return false;
  if(asset.digest!=null&&!Paths.Equals(asset.digest,"sha256:"+saved.Hash))return false;
  using(var input=File.OpenRead(saved.Path))
  using(var output=File.Open(path,FileMode.CreateNew,FileAccess.Write))
   await input.CopyToAsync(output,token);
  if(Paths.Equals(await FileHashAsync(path),saved.Hash))return true;
  File.Delete(path);return false;
 }

 void KeepArchives(IEnumerable<string> paths,Exception problem,Action<string>? saved=null){
  var files=paths.Where(x=>Nested(x)&&File.Exists(x)).ToArray();
  Say("Installation stopped / "+Failure(problem));
  if(files.Length==0||!Confirm($"{problem.Message}\n\nKeep {files.Length} completed archive(s) in a folder you choose? Canceling discards the temporary downloads."))return;
  while(true){
   var dir=PickFolder(this,"Save completed archives");
   if(dir==null)return;
   try{
    WithProgress("Saving archives",(token,progress)=>{
     Guard(dir);
     foreach(var file in files){
      token.ThrowIfCancellationRequested();
      var dest=Path.Combine(dir,SafeRelative(Path.GetFileName(file)));
      Guard(dest);
      if(File.Exists(dest)&&Digest(dest)==Digest(file))continue;
      File.Copy(file,dest,false);MarkDownload(dest);
     }
     return true;
    });
    saved?.Invoke(dir);Say("Saved archives / "+dir);return;
   }catch(OperationCanceledException){return;}
   catch(Exception ex){if(!Confirm(ex.Message+"\nChoose another folder?"))return;}
  }
 }
 static List<Part> SelectedLayout(Dictionary<string,ZipArchiveEntry> files,IEnumerable<string> selection,Profile p,string folder,string stage,string? expected){
  if(!p.Roots.Contains(folder,Paths))throw new InvalidDataException("Choose a supported mod folder.");
  var subset=new Dictionary<string,ZipArchiveEntry>(Paths);
  foreach(var key in selection){
   SafeRelative(key);
   if(!files.TryGetValue(key,out var entry))throw new InvalidDataException("Unexpected ZIP selection.");
   subset.Add(key,entry);
  }
  if(subset.Count==0)throw new InvalidDataException("Select files to install.");
  return ArchiveLayout(subset,p,folder,stage,expected,true);
 }
 List<Part>? RecoverLayout(Dictionary<string,ZipArchiveEntry> files,Profile p,string folder,string stage,Item? target,Exception issue,string[] archives){
  Say("ZIP mapping / "+p.Runner+" / "+Failure(issue));
  var w=ToolWindow(this,"Review ZIP contents");w.Width=820;
  var panel=new StackPanel{Margin=new Thickness(20)};
  w.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var error=new TextBlock{Text=issue.Message,Foreground=System.Windows.Media.Brushes.Wheat,TextWrapping=TextWrapping.Wrap};
  panel.Children.Add(error);
  panel.Children.Add(new TextBlock{Text="Choose the files for one build, including required resources. Ctrl or Shift selects several. Explicit folders in the ZIP still control placement. Safety checks and final review still apply.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,10)});
  var root=new ComboBox{ItemsSource=p.Roots,SelectedItem=folder,Padding=new Thickness(6)};panel.Children.Add(root);
  var names=files.Keys.OrderBy(n=>n,Paths).ToArray();
  var list=PreviewRows(names);list.SelectionMode=SelectionMode.Extended;
  list.Height=Math.Min(355,SystemParameters.WorkArea.Height*0.45);panel.Children.Add(list);
  var bar=new WrapPanel{Margin=new Thickness(0,10,0,0)};panel.Children.Add(bar);
  List<Part>? result=null;bool keep=false;
  bar.Children.Add(BuildButton("Select all",list.SelectAll));
  bar.Children.Add(BuildButton("Clear",list.UnselectAll));
  bar.Children.Add(BuildButton("Review selected",()=>{
   try{
    result=SelectedLayout(files,list.SelectedItems.Cast<string>(),p,root.SelectedItem as string??"",stage,target?.Key);
    w.DialogResult=true;
   }catch(Exception e){error.Text=e.Message;Say("ZIP selection / "+Failure(e));}
  }));
  bar.Children.Add(BuildButton("Save archives",()=>{keep=true;w.Close();}));
  bar.Children.Add(BuildButton("Cancel",w.Close));
  ShowPopup(w);
  if(keep)KeepArchives(archives,issue);
  return result;
 }
}
