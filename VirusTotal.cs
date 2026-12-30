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
 record VtResult(int? Flags,string Text,bool Missing=false){
  public bool Review=>Flags>2;
 }
 static VtResult Verdict(string json,string hash){
  using var doc=JsonDocument.Parse(json);
  var data=doc.RootElement.GetProperty("data");
  if(!hash.Equals(data.GetProperty("id").GetString(),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("VirusTotal returned a different hash.");
  var classic=data.TryGetProperty("attributes",out var attr);
  if(!classic)attr=data;
  var stats=attr.GetProperty("last_analysis_stats");
  int Count(string name)=>stats.GetProperty(name).GetInt32() is >=0 and <=10000 and var n?n:throw new InvalidDataException("Invalid vendor count.");
  int bad=Count("malicious"),sus=Count("suspicious"),other=Count("undetected")+Count("harmless");
  int flags=bad+sus;
  if(other+flags<=0)throw new InvalidDataException("VirusTotal has no completed engine results.");
  if(!classic){
   var stamp=attr.TryGetProperty("analysis_date",out var d)&&d.ValueKind==JsonValueKind.String&&d.TryGetDateTimeOffset(out var dt)?dt.UtcDateTime.ToString("yyyy-MM-dd"):"date unavailable";
   return new(flags,$"VT {flags}/{flags+other} flagged / {stamp} / VTAI"+(flags==0?"":$"\n{bad} malicious, {sus} suspicious. Review the full report."));
  }
  var date=DateTimeOffset.FromUnixTimeSeconds(attr.GetProperty("last_analysis_date").GetInt64());
  return new(flags,$"VT {flags}/{flags+other} flagged / {date:yyyy-MM-dd}"+(flags==0?"":"\n"+Evidence(attr,bad,sus,other)));
 }
 async Task<string> Reputation(string hash,bool record=true,bool waitForQuota=false){
  var result=await Lookup(hash,record,waitForQuota);
  if(result.Review)throw new InvalidDataException(result.Text);
  return result.Text;
 }
 readonly Dictionary<string,(DateTime At,VtResult Result)> vtCache=new(Paths);
 DateTime vtResume;
 static TimeSpan RetryDelay(System.Net.Http.Headers.RetryConditionHeaderValue? header,DateTime now){
  var wait=header?.Delta??(header?.Date-new DateTimeOffset(now))??TimeSpan.FromSeconds(61);
  return wait<TimeSpan.FromSeconds(1)?TimeSpan.FromSeconds(1):wait;
 }
 void RememberReport(string hash,VtResult result,DateTime now){
  if(result.Flags==null)return;
  if(vtCache.Count>=1024)vtCache.Remove(vtCache.MinBy(x=>x.Value.At).Key);
  vtCache[hash]=(now,result);
 }
 VtResult? RecentReport(string hash,DateTime now){
  if(!vtCache.TryGetValue(hash,out var entry)||now<entry.At||now-entry.At>=TimeSpan.FromHours(1))return null;
  return entry.Result with{Text=$"Cached {entry.At.ToLocalTime():HH:mm} / "+entry.Result.Text};
 }
 async Task<VtResult> Lookup(string hash,bool record=true,bool waitForQuota=false,bool refresh=false,CancellationToken? scanToken=null,Action<string>? status=null){
  _=Report(hash);
  if(!refresh&&RecentReport(hash,DateTime.UtcNow) is {} cached)return cached;
  bool agent=vtKey=="";
  var client=VtClient;
#if DEBUG
  if(Environment.GetCommandLineArgs().Contains("--test")){
   if(testVt==null)return new(null,"Offline test");
   client=testVt;
  }
#endif
  var token=scanToken??cancel?.Token??default;
  var credential=agent?await AgentCredential(token):vtKey;
  for(int retry=0;;){
   token.ThrowIfCancellationRequested();
   var now=DateTime.UtcNow;
   if(vtResume>now)throw new Exception($"Rate limited / retry after {vtResume.ToLocalTime():g}");
   while(calls.TryPeek(out var t)&&now-t>=TimeSpan.FromSeconds(61))calls.Dequeue();
   if(agent&&now<nextAgentRead){
    if(!waitForQuota)throw new Exception("VirusTotal rate limit. Retry shortly.");
    await Task.Delay(nextAgentRead-now+TimeSpan.FromMilliseconds(5),token);
    continue;
   }
   if(!agent&&calls.Count>=4){
    if(!waitForQuota)throw new Exception("VirusTotal rate limit. Retry in a minute.");
    status?.Invoke("Waiting for VirusTotal quota until "+calls.Peek().AddSeconds(61).ToLocalTime().ToString("T"));
    Say("Waiting for VirusTotal quota.");
    await Task.Delay(calls.Peek().AddSeconds(61)-now,token);
    continue;
   }
   if(agent)nextAgentRead=now.AddMilliseconds(1100);else calls.Enqueue(now);
   using var req=FileReportRequest(hash,credential,agent);
   using var res=await client.SendAsync(req,token);
   if(res.StatusCode==HttpStatusCode.NotFound){
    vtCache.Remove(hash);
    return new(null,"No existing report / SHA-256 not found",true);
   }
   if((int)res.StatusCode==429){
    now=DateTime.UtcNow;
    var delay=RetryDelay(res.Headers.RetryAfter,now);
    vtResume=now+delay;
    if(!waitForQuota||retry++>=2||delay>TimeSpan.FromSeconds(120))
     throw new Exception($"Rate limited / HTTP 429. Retry after {vtResume.ToLocalTime():g}");
    status?.Invoke($"VirusTotal rate limited. Retrying in {Math.Ceiling(delay.TotalSeconds)} seconds.");
    Say($"VirusTotal rate limited / HTTP 429. Retry {retry}/2 in {Math.Ceiling(delay.TotalSeconds)} seconds.");
    await Task.Delay(delay+TimeSpan.FromMilliseconds(100),token);
    continue;
   }
   if(res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)throw new Exception("API access denied. Check VirusTotal & keys.");
   if(!res.IsSuccessStatusCode)throw new Exception("VirusTotal lookup failed / HTTP "+(int)res.StatusCode);
   var result=Verdict(await res.Content.ReadAsStringAsync(token),hash);
   RememberReport(hash,result,DateTime.UtcNow);
   if(record&&result.Flags>0)RecordAlert(hash,result.Text);
   return result;
  }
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
   if(ReportDialog(it?.Name,hash)&&it!=null)await Inspect(it);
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
   Label("Automatic retrieval of detailed vendor reports requires a personal API key. Keyless checks provide summaries. Checks send SHA-256 hashes only. Without a personal key, Vice Forge registers once with VirusTotal AI and saves its encrypted token for this Windows user. A personal key uses the classic API at up to four requests per minute. Three or more flags require review.");
   var input=new PasswordBox{Password=vtKey,Padding=new Thickness(8),MaxLength=64};panel.Children.Add(input);
   var remember=new CheckBox{Content="Remember keys for this Windows user (encrypted). Uncheck and apply to forget.",IsChecked=File.Exists(KeyStore),Foreground=Foreground,Margin=new Thickness(0,10,0,0)};panel.Children.Add(remember);
   var ask=new CheckBox{Content="Review unavailable results when using keyless checks",Foreground=Foreground,IsChecked=promptVT,Margin=new Thickness(0,14,0,14)};panel.Children.Add(ask);
   var actions=Bar();
   ButtonFor(actions,"VirusTotal key",()=>Open("https://www.virustotal.com/gui/join-us"));
   ButtonFor(actions,"GitHub",()=>Open("https://github.com/settings/tokens"));
   ButtonFor(actions,"GitLab",()=>Open("https://gitlab.com/-/user_settings/personal_access_tokens"));
   ButtonFor(actions,"Clear all",()=>{github.Clear();gitlab.Clear();input.Clear();});
   ButtonFor(actions,"Apply",()=>{
    if(input.Password!=""&&!Regex.IsMatch(input.Password,@"\A[0-9a-fA-F]{64}\z"))throw new Exception("Enter a 64-character hex key or clear the field.");
    SaveKeys(new(github.Password,gitlab.Password,input.Password),remember.IsChecked==true);promptVT=ask.IsChecked==true;
    VtButton.Content="VirusTotal & keys";
    Say(vtKey==""?"VirusTotal • automatic keyless hash checks enabled.":"VirusTotal • automatic hash checks enabled for this session.");
    win.DialogResult=true;
   });
  }
  return ShowPopup(win)==true;
 }
 Task<bool> Gate(string path,string hash)=>CheckBatch([(path,hash)]);
}

