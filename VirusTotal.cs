using System.Net.Http;
using System.Net;
partial class Manager{
 string vtKey="";
 bool promptVT=true;
 static readonly HttpClient VtClient=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(20),MaxResponseContentBufferSize=8_000_000};
 readonly Queue<DateTime> calls=new();
 static string Report(string hash){
  if(!Regex.IsMatch(hash,@"\A[0-9a-fA-F]{64}\z"))throw new InvalidDataException("Invalid SHA-256.");
  return "https://www.virustotal.com/gui/file/"+hash.ToLowerInvariant()+"/detection";
 }
 static string Verdict(string json,string hash){
  using var doc=JsonDocument.Parse(json);
  var data=doc.RootElement.GetProperty("data");
  if(!hash.Equals(data.GetProperty("id").GetString(),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("VirusTotal returned a different hash.");
  var attr=data.GetProperty("attributes");
  var stats=attr.GetProperty("last_analysis_stats");
  int Count(string name)=>stats.GetProperty(name).GetInt32();
  int bad=Count("malicious"),sus=Count("suspicious"),other=Count("undetected")+Count("harmless");
  if(bad!=0||sus!=0)throw new InvalidDataException(Evidence(attr,bad,sus,other));
  if(other<=0)throw new InvalidDataException("VirusTotal has no completed engine results.");
  var date=DateTimeOffset.FromUnixTimeSeconds(attr.GetProperty("last_analysis_date").GetInt64());
  return $"VT 0/{other} flagged • {date:yyyy-MM-dd}";
 }
 async Task<string> Reputation(string hash,bool record=true,bool waitForQuota=false){
  _=Report(hash);
  var now=DateTime.UtcNow;
  while(calls.TryPeek(out var t)&&now-t>TimeSpan.FromMinutes(1))calls.Dequeue();
  if(calls.Count>=4){
   if(!waitForQuota)throw new Exception("VirusTotal rate limit. Retry in a minute.");
   Say("Waiting for VirusTotal quota.");
   await Task.Delay(calls.Peek().AddSeconds(61)-now);
   return await Reputation(hash,record,true);
  }
  calls.Enqueue(now);
  using var req=new HttpRequestMessage(HttpMethod.Get,"https://www.virustotal.com/api/v3/files/"+hash.ToLowerInvariant());
  req.Headers.Add("x-apikey",vtKey);
  using var res=await VtClient.SendAsync(req);
  if(res.StatusCode==HttpStatusCode.NotFound)throw new Exception("VirusTotal has no report. Reputation unknown.");
  if((int)res.StatusCode==429)throw new Exception("VirusTotal quota reached. Retry later.");
  if(!res.IsSuccessStatusCode)throw new Exception("VirusTotal lookup failed • HTTP "+(int)res.StatusCode);
  try{return Verdict(await res.Content.ReadAsStringAsync(),hash);}
  catch(InvalidDataException e){if(record)RecordAlert(hash,e.Message);throw;}
 }
 async void VirusTotal(object sender,RoutedEventArgs e){
  if(busy)return;
  await Run(async()=>{
   var it=online?null:Rows.SelectedItem as Item;
   string? hash=null;
   if(it!=null){
    Guard(it.PathName);
    hash=await Task.Run(()=>Digest(it.PathName));
   }
   if(ReportDialog(it?.Name,hash,false)&&it!=null&&vtKey!="")await Inspect(it);
  });
 }
 bool ReportDialog(string? name,string? hash,bool gate)=>ReportDialog(name,hash,gate,out _);
 bool ReportDialog(string? name,string? hash,bool gate,out bool reviewed){
  bool accepted=false;
  var win=new Window{Title="Vice Forge Launcher   /   VirusTotal",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,Width=660,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize};
  var panel=new StackPanel{Margin=new Thickness(24)};win.Content=panel;
  void Label(string s,int size=14)=>panel.Children.Add(new TextBlock{Text=s,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
  StackPanel Bar(){var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,14)};panel.Children.Add(row);return row;}
  void ButtonFor(StackPanel row,string text,Action act){
   var b=new Button{Content=text,Style=(Style)FindResource(typeof(Button))};
   b.Click+=(_,_)=>{try{act();}catch(Exception ex){MessageBox.Show(win,ex.Message);}};row.Children.Add(b);
  }
  void Open(string url)=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
  Label("VirusTotal   /   "+(name??"Settings"),20);
  if(!gate&&alerts.Count>0)ButtonFor(Bar(),"Scan alerts ("+alerts.Count+")",()=>ReviewAlerts(win));
  if(hash!=null){
   Label("Review the report inside ViceForge. The lookup sends the SHA-256 hash without uploading the file. Manual review does not automatically verify the result.");
   panel.Children.Add(new TextBox{Text=hash,IsReadOnly=true,Style=(Style)FindResource(typeof(TextBox)),FontFamily=new System.Windows.Media.FontFamily("Consolas"),Margin=new Thickness(0,0,0,12)});
   var tools=Bar();ButtonFor(tools,"Open VirusTotal report",()=>{
    if(!gate){ShowReport(win,hash);return;}
    bool? answer=null;
    ShowPage(win,Report(hash),"VirusTotal","ReportBrowser",ReportSite,b=>answer=b);
    if(answer.HasValue){accepted=answer.Value;Say((answer.Value?"Manual review accepted / ":"VirusTotal review skipped / ")+name);win.DialogResult=true;}
   });ButtonFor(tools,"Copy SHA-256",()=>Clipboard.SetText(hash));
  }else {
   Label("Select an installed file or paste its SHA-256 below to view a report without a key.");
   var field=new TextBox{Style=(Style)FindResource(typeof(TextBox)),FontFamily=new System.Windows.Media.FontFamily("Consolas"),Margin=new Thickness(0,0,0,12)};
   panel.Children.Add(field);
   ButtonFor(Bar(),"Open VirusTotal report",()=>ShowReport(win,field.Text.Trim()));
  }
  if(gate){
   Label("VirusTotal has not been verified automatically. Cancel if the report is missing, suspicious or unclear.");
   Label("Continue to the next step to confirm installation or activation. Skipping does not verify the file.");
   var actions=Bar();ButtonFor(actions,"Reviewed • Continue",()=>{accepted=true;Say("Manual review accepted / "+name);win.DialogResult=true;});
   ButtonFor(actions,"Skip review and continue",()=>{Say("VirusTotal review skipped / "+name);win.DialogResult=true;});
   ButtonFor(actions,"Cancel",()=>win.DialogResult=false);
  }else{
   Label("Automatic checks   /   optional personal API key",17);
   Label("With a key, Vice Forge Launcher sends hashes during scans, installation and enabling. Flagged, missing or failed results block those changes. Free personal accounts allow 4 requests per minute. The key stays in memory until you close Vice Forge Launcher.");
   var input=new PasswordBox{Password=vtKey,Padding=new Thickness(8),MaxLength=64};panel.Children.Add(input);
   var ask=new CheckBox{Content="Offer manual review before installation and enabling when no key is set",Foreground=Foreground,IsChecked=promptVT,Margin=new Thickness(0,14,0,14)};panel.Children.Add(ask);
   var actions=Bar();
   ButtonFor(actions,"Get a free key",()=>Open("https://www.virustotal.com/gui/join-us"));
   ButtonFor(actions,"Clear key",()=>input.Clear());
   ButtonFor(actions,"Apply",()=>{
    if(input.Password!=""&&!Regex.IsMatch(input.Password,@"\A[0-9a-fA-F]{64}\z"))throw new Exception("Enter a 64-character hex key or clear the field.");
    vtKey=input.Password;promptVT=ask.IsChecked==true;
    VtButton.Content=vtKey==""?"VirusTotal":"VirusTotal • API";
    Say(vtKey==""?"VirusTotal • manual mode.":"VirusTotal • automatic hash checks enabled for this session.");
    win.DialogResult=true;
   });
  }
  var ok=win.ShowDialog()==true;reviewed=accepted;return ok;
 }
 async Task<bool> Gate(string path,string hash){
  if(vtKey!=""){Say(Path.GetFileName(path)+" • "+await Reputation(hash));return true;}
  Say("VirusTotal • no automatic verdict for "+Path.GetFileName(path));
  return !promptVT||ReportDialog(Path.GetFileName(path),hash,true);
 }
}

