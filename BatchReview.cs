using System.Windows.Media;
partial class Manager{
 record ScanRow(string Name,string Hash,VtResult Result);
 List<ScanRow> lastBatch=[];
 async Task<bool> CheckBatch(IEnumerable<(string Name,string Hash)> input,bool inspect=false,bool requireReview=false){
  var rows=new List<ScanRow>();
  var lookup=new Dictionary<string,VtResult>(Paths);
  foreach(var (name,hash) in input){
   cancel?.Token.ThrowIfCancellationRequested();
   _=Report(hash);
   if(!lookup.TryGetValue(hash,out var result)){
    if(vtKey=="")result=new(null,"Unverified / no API key");
    else try{result=await Lookup(hash,true,true);}
    catch(OperationCanceledException)when(cancel?.IsCancellationRequested==true){throw;}
    catch(InvalidDataException){throw;}
    catch(Exception e)when(e is not (JsonException or KeyNotFoundException or InvalidOperationException)){
     result=new(null,"Unverified / "+e.Message);
    }
    lookup.Add(hash,result);
   }
   rows.Add(new(name,hash,result));
   Say(name+" / "+result.Text.Split('\n')[0]);
  }
  if(rows.Count==0)return true;
  lastBatch=rows.OrderByDescending(r=>r.Result.Review).ThenByDescending(r=>r.Result.Flags??-1).ToList();
  if(inspect)return BatchWindow(this,lastBatch,false);
  if(requireReview||lastBatch.Any(x=>x.Result.Review||x.Result.Flags==null&&(vtKey!=""||promptVT)))
   return BatchWindow(this,lastBatch,true);
  Say($"VirusTotal / {rows.Count} files. See VirusTotal > Last scan results.");
  return true;
 }
 bool BatchWindow(Window owner,List<ScanRow> rows,bool gate){
  var w=new Window{Owner=owner,Title="VirusTotal results",Width=780,Height=560,MinWidth=500,MinHeight=320,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
  var root=new DockPanel{Margin=new Thickness(20)};w.Content=root;
  int high=rows.Count(r=>r.Result.Review),unknown=rows.Count(r=>r.Result.Flags==null);
  var summary=new TextBlock{Text=$"{rows.Count} files   /   {high} with 3+ flags   /   {unknown} unverified\n"+
   (unknown>0?"Unavailable results are unknown. Open reports by hash or configure a key in VirusTotal for automatic counts.":"The threshold applies to each file separately. Low detection counts do not guarantee safety."),
   FontSize=15,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
  DockPanel.SetDock(summary,Dock.Top);root.Children.Add(summary);
  var bar=new WrapPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bar,Dock.Bottom);root.Children.Add(bar);
  var close=BuildButton(gate?"Cancel":"Close",()=>w.DialogResult=!gate);close.IsCancel=true;bar.Children.Add(close);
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
   var info=new StackPanel();
   info.Children.Add(new TextBlock{Text=r.Name,Foreground=Brushes.WhiteSmoke,FontSize=15,TextWrapping=TextWrapping.Wrap});
   info.Children.Add(new TextBlock{Text=r.Result.Text,Foreground=r.Result.Review?Brushes.LightSalmon:r.Result.Flags==0?Brushes.Turquoise:Brushes.Wheat,TextWrapping=TextWrapping.Wrap});
   info.Children.Add(new TextBlock{Text=r.Hash,ToolTip=r.Hash,TextTrimming=TextTrimming.CharacterEllipsis,FontFamily=new FontFamily("Consolas"),FontSize=11,Foreground=Brushes.LightSteelBlue});
   line.Children.Add(info);list.Items.Add(line);
  }
  return ShowPopup(w)==true;
 }
}