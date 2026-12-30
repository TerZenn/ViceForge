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
 record VtResult(int? Flags,string Text){
  public bool Review=>Flags>2;
 }
 static VtResult Verdict(string json,string hash){
  using var doc=JsonDocument.Parse(json);
  var data=doc.RootElement.GetProperty("data");
  if(!hash.Equals(data.GetProperty("id").GetString(),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("VirusTotal returned a different hash.");
  var attr=data.GetProperty("attributes");
  var stats=attr.GetProperty("last_analysis_stats");
  int Count(string name)=>stats.GetProperty(name).GetInt32() is >=0 and <=10000 and var n?n:throw new InvalidDataException("Invalid vendor count.");
  int bad=Count("malicious"),sus=Count("suspicious"),other=Count("undetected")+Count("harmless");
  int flags=bad+sus;
  if(other+flags<=0)throw new InvalidDataException("VirusTotal has no completed engine results.");
  var date=DateTimeOffset.FromUnixTimeSeconds(attr.GetProperty("last_analysis_date").GetInt64());
  return new(flags,$"VT {flags}/{flags+other} flagged / {date:yyyy-MM-dd}"+(flags==0?"":"\n"+Evidence(attr,bad,sus,other)));
 }
 async Task<string> Reputation(string hash,bool record=true,bool waitForQuota=false){
  var result=await Lookup(hash,record,waitForQuota);
  if(result.Review)throw new InvalidDataException(result.Text);
  return result.Text;
 }
 async Task<VtResult> Lookup(string hash,bool record=true,bool waitForQuota=false){
  _=Report(hash);
  var now=DateTime.UtcNow;
  while(calls.TryPeek(out var t)&&now-t>TimeSpan.FromMinutes(1))calls.Dequeue();
  if(calls.Count>=4){
   if(!waitForQuota)throw new Exception("VirusTotal rate limit. Retry in a minute.");
   Say("Waiting for VirusTotal quota.");
   await Task.Delay(calls.Peek().AddSeconds(61)-now,cancel?.Token??default);
   return await Lookup(hash,record,true);
  }
  calls.Enqueue(now);
  using var req=new HttpRequestMessage(HttpMethod.Get,"https://www.virustotal.com/api/v3/files/"+hash.ToLowerInvariant());
  req.Headers.Add("x-apikey",vtKey);
  using var res=await VtClient.SendAsync(req);
  if(res.StatusCode==HttpStatusCode.NotFound)throw new Exception("VirusTotal has no report. Reputation unknown.");
  if((int)res.StatusCode==429)throw new Exception("VirusTotal quota reached. Retry later.");
  if(!res.IsSuccessStatusCode)throw new Exception("VirusTotal lookup failed • HTTP "+(int)res.StatusCode);
  var result=Verdict(await res.Content.ReadAsStringAsync(),hash);
  if(record&&result.Flags>0)RecordAlert(hash,result.Text);
  return result;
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
   if(ReportDialog(it?.Name,hash)&&it!=null&&vtKey!="")await Inspect(it);
  });
 }
 bool ReportDialog(string? name,string? hash){
  var win=new Window{Title="Vice Forge Launcher   /   VirusTotal",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,Width=680,MaxHeight=SystemParameters.WorkArea.Height*0.92,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize};
  var panel=new StackPanel{Margin=new Thickness(24)};win.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  void Label(string s,int size=14)=>panel.Children.Add(new TextBlock{Text=s,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
  StackPanel Bar(){var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,14)};panel.Children.Add(row);return row;}
  void ButtonFor(StackPanel row,string text,Action act){
   var b=new Button{Content=text,Style=(Style)FindResource(typeof(Button))};
   b.Click+=(_,_)=>{try{act();}catch(Exception ex){Notice(win,ex.Message);}};row.Children.Add(b);
  }
  void Open(string url)=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
  Label("VirusTotal   /   "+(name??"Settings"),20);
  if(lastBatch.Count>0)ButtonFor(Bar(),"Last scan results",()=>BatchWindow(win,lastBatch,false));
  if(alerts.Count>0)ButtonFor(Bar(),"Scan alerts ("+alerts.Count+")",()=>ReviewAlerts(win));
  if(hash!=null){
   Label("Review the report inside ViceForge. The lookup sends the SHA-256 hash without uploading the file. Manual review does not automatically verify the result.");
   panel.Children.Add(new TextBox{Text=hash,IsReadOnly=true,Style=(Style)FindResource(typeof(TextBox)),FontFamily=new System.Windows.Media.FontFamily("Consolas"),Margin=new Thickness(0,0,0,12)});
   var tools=Bar();ButtonFor(tools,"Open VirusTotal report",()=>ShowReport(win,hash));ButtonFor(tools,"Copy SHA-256",()=>Clipboard.SetText(hash));
  }else {
   Label("Select an installed file or paste its SHA-256 below to view a report without a key.");
   var field=new TextBox{Style=(Style)FindResource(typeof(TextBox)),FontFamily=new System.Windows.Media.FontFamily("Consolas"),Margin=new Thickness(0,0,0,12)};
   panel.Children.Add(field);
   ButtonFor(Bar(),"Open VirusTotal report",()=>ShowReport(win,field.Text.Trim()));
  }
  {
   Label("Optional API credentials",17);
   PasswordBox Secret(string label,string value){
    Label(label);var field=new PasswordBox{Password=value,MaxLength=512,Padding=new Thickness(6),Margin=new Thickness(0,0,0,10)};
    panel.Children.Add(field);return field;
   }
   Label("Use read-only tokens. They apply to API requests, not every download. Hosts can still limit requests. Empty fields use anonymous access.");
   var github=Secret("GitHub token",githubKey);
   var gitlab=Secret("GitLab personal access token",gitlabKey);
   Label("VirusTotal API key",15);
   Label("With a key, Vice Forge Launcher sends hashes during scans, installation and enabling. Three or more malicious or suspicious votes on one file require review. Unavailable reports are unverified. Vice Forge limits automatic lookups to four per minute.");
   var input=new PasswordBox{Password=vtKey,Padding=new Thickness(8),MaxLength=64};panel.Children.Add(input);
   var remember=new CheckBox{Content="Remember keys for this Windows user (encrypted). Uncheck and apply to forget.",IsChecked=File.Exists(KeyStore),Foreground=Foreground,Margin=new Thickness(0,10,0,0)};panel.Children.Add(remember);
   var ask=new CheckBox{Content="Offer manual review before installation and enabling when no key is set",Foreground=Foreground,IsChecked=promptVT,Margin=new Thickness(0,14,0,14)};panel.Children.Add(ask);
   var actions=Bar();
   ButtonFor(actions,"VirusTotal key",()=>Open("https://www.virustotal.com/gui/join-us"));
   ButtonFor(actions,"GitHub",()=>Open("https://github.com/settings/tokens"));
   ButtonFor(actions,"GitLab",()=>Open("https://gitlab.com/-/user_settings/personal_access_tokens"));
   ButtonFor(actions,"Clear all",()=>{github.Clear();gitlab.Clear();input.Clear();});
   ButtonFor(actions,"Apply",()=>{
    if(input.Password!=""&&!Regex.IsMatch(input.Password,@"\A[0-9a-fA-F]{64}\z"))throw new Exception("Enter a 64-character hex key or clear the field.");
    SaveKeys(new(github.Password,gitlab.Password,input.Password),remember.IsChecked==true);promptVT=ask.IsChecked==true;
    VtButton.Content="VirusTotal & keys";
    Say(vtKey==""?"VirusTotal • manual mode.":"VirusTotal • automatic hash checks enabled for this session.");
    win.DialogResult=true;
   });
  }
  return ShowPopup(win)==true;
 }
 Task<bool> Gate(string path,string hash)=>CheckBatch([(Path.GetFileName(path),hash)]);
}

