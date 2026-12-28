partial class Manager {
 sealed class ScanFailure(string hash,string message):Exception(message){public string Hash=>hash;}
 readonly List<(string Hash,string Text)> alerts=[];
 void RecordAlert(string hash,string text){
  alerts.Insert(0,(hash,$"{DateTime.Now:g}   /   SHA-256\n{hash}\n\n{text}\n\nKeep the file disabled. A false positive requires confirmation from the detecting vendor. Check a newer report for the same hash before retrying."));
  if(alerts.Count>30)alerts.RemoveAt(30);
  Say("Review this result under VirusTotal / Scan alerts.");
 }
 async Task<string> ScanChecked(string file){
  try{return await Scan(file);}
  catch(ScanFailure ex){
   var result="No API key. Open the hash report for manual review.";
   if(vtKey!="")try{result=await Reputation(ex.Hash,false);}catch(Exception e){result=e.Message;}
   RecordAlert(ex.Hash,Path.GetFileName(file)+"\n"+ex.Message+"\n\n"+result);
   throw;
  }
 }
 static string Evidence(JsonElement attr,int bad,int sus,int other){
  var labels=new List<string>();
  if(attr.TryGetProperty("last_analysis_results",out var results)&&results.ValueKind==JsonValueKind.Object)
   foreach(var engine in results.EnumerateObject()){
    var value=engine.Value;
    if(value.TryGetProperty("category",out var category)&&category.ToString() is "malicious" or "suspicious")
     labels.Add(engine.Name+"  /  "+(value.TryGetProperty("result",out var label)?label.ToString():category.ToString()));
   }
  var date=attr.TryGetProperty("last_analysis_date",out var d)&&d.TryGetInt64(out var seconds)?DateTimeOffset.FromUnixTimeSeconds(seconds).ToString("yyyy-MM-dd"):"unknown";
  var assessment=bad+sus>1?"Multiple engines flagged the file. Treat as high risk.":"Isolated alert. A false positive is possible but unverified.";
  return $"VirusTotal blocked this file. Analysis date {date}\n{bad} malicious, {sus} suspicious, {other} without a detection.\n{assessment}\n"+string.Join("\n",labels);
 }
 void ReviewAlerts(Window owner){
  var win=new Window{Owner=owner,Title="Scan alerts / current session",Background=Background,Foreground=Foreground,Width=640,Height=490,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  var panel=new DockPanel{Margin=new Thickness(20)};win.Content=panel;
  var bar=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
  var body=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Style=(Style)FindResource(typeof(TextBox)),Height=double.NaN};
  panel.Children.Add(body);
  int i=0;
  void Show(int pos){i=(pos+alerts.Count)%alerts.Count;body.Text=$"{i+1} of {alerts.Count}   /   "+alerts[i].Text;body.ScrollToHome();}
  void Add(string name,Action click){
   var button=new Button{Content=name,Style=(Style)FindResource(typeof(Button))};
   button.Click+=(_,_)=>click();bar.Children.Add(button);
  }
  Add("Newer",()=>Show(i-1));Add("Older",()=>Show(i+1));Add("Open hash report",()=>ShowReport(win,alerts[i].Hash));Show(0);win.ShowDialog();
 }
}
