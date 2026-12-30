using System.Windows.Media;
partial class Manager{
 const long UploadLimit=650_000_000;
 static string? UploadSizeProblem(long size)=>size>UploadLimit?$"File exceeds the 650 MB VirusTotal upload limit ({size/1000000.0:N1} MB). Hash lookup only.":size==0?"Empty file. Submission unavailable.":null;
 static string? UploadProblem(string? path){
  if(path==null)return "Original file unavailable for submission.";
  try{
   var f=new FileInfo(path);
   if(!f.Exists)return "File no longer available for submission.";
   return UploadSizeProblem(f.Length);
  }catch{return "Cannot read file size for submission.";}
 }
 record ScanRow(string Name,string Hash,VtResult Result,string? FilePath=null);
 List<ScanRow> lastBatch=[];
 static (string Name,string Hash)[] UniqueChecks(IEnumerable<(string Name,string Hash)> input){
  return input.GroupBy(x=>x.Hash,Paths).Select(group=>{
   var first=group.First();
   _=Report(first.Hash);
   if(group.Count()==1)return first;
   foreach(var item in group)
    if(Path.IsPathFullyQualified(item.Name)&&File.Exists(item.Name))return item;
   return first;
  }).ToArray();
 }
 async Task<bool> CheckBatch(IEnumerable<(string Name,string Hash)> input,bool inspect=false,bool requireReview=false){
  var files=UniqueChecks(input);
  if(files.Length==0){lastBatch=[];return true;}
  bool refresh=false;
  while(true){
   async Task<List<ScanRow>> Collect(CancellationToken token,IProgress<(string label,double? fraction)>? progress){
    string? failure=null;
    var rows=new List<ScanRow>();
    var lookup=new Dictionary<string,VtResult>(Paths);
    if(refresh)foreach(var previous in lastBatch.Where(x=>x.Result.Flags!=null))lookup[previous.Hash]=previous.Result;
    foreach(var (source,hash) in files){
     var path=Path.IsPathFullyQualified(source)?source:null;
     var name=path==null?source:Path.GetFileName(path);
     token.ThrowIfCancellationRequested();
     var index=rows.Count+1;
     void Status(string label)=>progress?.Report(($"{index}/{files.Length}  {label}",(index-1.0)/files.Length));
     Status("Checking "+name);
     if(!lookup.TryGetValue(hash,out var result)){
      if(failure!=null)result=new(null,"Not checked / "+failure);
      else try{result=await Lookup(hash,true,true,refresh,token,Status);}
      catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
      catch(InvalidDataException){throw;}
      catch(Exception e){
       var problem=e is OperationCanceledException?"VirusTotal timeout":e.Message;
       if((vtKey==""&&agentCredential==null)||vtResume>DateTime.UtcNow||problem.Contains("access denied"))failure=problem;
       result=new(null,"Unverified / "+problem);
      }
      lookup.Add(hash,result);
     }
     token.ThrowIfCancellationRequested();
     rows.Add(new(name,hash,result,path));
     Say(name+" / "+result.Text.Split('\n')[0]);
    }
    return rows;
   }
   var rows=requireReview?WithWorker<List<ScanRow>>("Checking VirusTotal reports",Collect,onUI:true)
    :await Collect(cancel?.Token??default,null);
   if(rows.Count==0)return true;
   lastBatch=rows.OrderByDescending(r=>r.Result.Review).ThenByDescending(r=>r.Result.Flags??-1).ToList();
   if(refresh||inspect||requireReview||lastBatch.Any(x=>x.Result.Review||x.Result.Flags==null&&(vtKey!=""||promptVT))){
    bool again=false;
    var accepted=BatchWindow(this,lastBatch,!inspect,()=>again=true);
    if(!again)return accepted;
    refresh=true;
    continue;
   }
   Say($"VirusTotal / {rows.Count} files. See VirusTotal > Last scan results.");
   return true;
  }
 }
 bool BatchWindow(Window owner,List<ScanRow> rows,bool gate,Action? retry=null){
  var w=new Window{Owner=owner,Title="VirusTotal results",Width=920,Height=620,MinWidth=500,MinHeight=320,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
  var root=new DockPanel{Margin=new Thickness(20)};w.Content=root;
  int high=rows.Count(r=>r.Result.Review),unknown=rows.Count(r=>r.Result.Flags==null);
  var summary=new TextBlock{Text=$"{rows.Count} unique {(rows.Count==1?"file":"files")}   /   {high} with 3+ flags   /   {unknown} unverified\n"+
   (unknown>0?"Unverified files may be unsafe. Files without reports can be submitted if available and within the upload limit.":"The threshold applies to each file separately. Low detection counts do not guarantee safety."),
   FontSize=15,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
  DockPanel.SetDock(summary,Dock.Top);root.Children.Add(summary);
  if(vtKey==""){
   var note=new TextBlock{Text="Keyless checks show VirusTotal summaries. Add a personal API key in VirusTotal & keys for automatic retrieval of detailed vendor reports.",Foreground=Brushes.Wheat,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};
   DockPanel.SetDock(note,Dock.Top);root.Children.Add(note);
  }
  var bar=new WrapPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bar,Dock.Bottom);root.Children.Add(bar);
  var close=BuildButton(gate?"Cancel":"Close",()=>w.DialogResult=!gate);close.IsCancel=true;bar.Children.Add(close);
  if(retry!=null&&unknown>0)bar.Children.Add(BuildButton("Refresh unverified",()=>{retry();w.DialogResult=false;}));
  if(gate){
   var proceed=BuildButton(high>0?"Accept risk and continue":unknown>0?"Continue with unverified files":"Continue to installation review",()=>w.DialogResult=true);
   if(high>0){
    var ack=new CheckBox{Content="I reviewed the flagged files and accept the risk",Foreground=Brushes.Wheat,Margin=new Thickness(0,10,0,0)};
    DockPanel.SetDock(ack,Dock.Bottom);root.Children.Add(ack);proceed.IsEnabled=false;
    ack.Click+=(_,_)=>proceed.IsEnabled=ack.IsChecked==true;
   }
   bar.Children.Add(proceed);
  }
  var list=new ListBox{Style=(Style)FindResource(typeof(ListBox)),HorizontalContentAlignment=HorizontalAlignment.Stretch};
  ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
  root.Children.Add(list);
  foreach(var r in rows){
   var line=new DockPanel{Margin=new Thickness(6)};
   var open=BuildButton("Report",()=>ShowReport(w,r.Hash));open.VerticalAlignment=VerticalAlignment.Top;
   DockPanel.SetDock(open,Dock.Right);line.Children.Add(open);
   var problem=r.Result.Missing?UploadProblem(r.FilePath):null;
   if(r.Result.Missing&&r.FilePath is {} path&&problem==null){
    var submit=BuildButton("Submit file…",()=>OfferSubmission(w,path,r.Hash));
    submit.VerticalAlignment=VerticalAlignment.Top;
    DockPanel.SetDock(submit,Dock.Right);line.Children.Add(submit);
   }
   var info=new StackPanel();
   info.Children.Add(new TextBlock{Text=r.Name,ToolTip=r.FilePath,Foreground=Brushes.WhiteSmoke,FontSize=15,TextWrapping=TextWrapping.Wrap});
   info.Children.Add(new TextBlock{Text=r.Result.Text,Foreground=r.Result.Review?Brushes.LightSalmon:r.Result.Flags==0?Brushes.Turquoise:Brushes.Wheat,TextWrapping=TextWrapping.Wrap});
   if(problem!=null)info.Children.Add(new TextBlock{Text=problem,Foreground=Brushes.Wheat,TextWrapping=TextWrapping.Wrap});
   info.Children.Add(new TextBlock{Text=r.Hash,ToolTip=r.Hash,TextTrimming=TextTrimming.CharacterEllipsis,FontFamily=new FontFamily("Consolas"),FontSize=11,Foreground=Brushes.LightSteelBlue});
   line.Children.Add(info);list.Items.Add(line);
  }
  return ShowPopup(w)==true;
 }
}