using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Windows.Shell;

partial class Manager {
 static bool ReportSite(string url) =>
    Uri.TryCreate(url,UriKind.Absolute,out var u) && u.Scheme=="https" && u.IsDefaultPort &&
    u.UserInfo=="" && u.Host=="www.virustotal.com" && u.AbsolutePath.StartsWith("/gui/file/",StringComparison.Ordinal);

 const string UploadPage="https://www.virustotal.com/gui/home/upload";
 static bool UploadSite(string url)=>ReportSite(url)||url==UploadPage||
  (Uri.TryCreate(url,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo==""&&u.Host=="www.virustotal.com"&&u.AbsolutePath.StartsWith("/gui/file-analysis/",StringComparison.Ordinal));
 async void OfferSubmission(Window owner,string path,string hash){
  try{
   Guard(path);
   if(UploadProblem(path) is {} problem)throw new IOException(problem);
   if(Notice(owner,$"Submit {Path.GetFileName(path)} for public analysis?\n\n{path}\nSHA-256 {hash}\n\nVirusTotal may share the entire file with security partners and the community. A report for an archive may not cover every file inside. Never submit private files. Choose the file and confirm on VirusTotal, then return and refresh unverified results. Open the upload page?","VirusTotal submission",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   using var locked=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
   string actual;
   owner.IsEnabled=false;
   try{actual=await FileHashAsync(path);}finally{owner.IsEnabled=true;}
   if(!owner.IsVisible)return;
   if(!Paths.Equals(actual,hash))throw new IOException("File changed since review. Run a new check.");
   ShowPage(owner,UploadPage,"VirusTotal","ReportBrowser",UploadSite,uploadPath:path);
  }catch(Exception e){if(owner.IsVisible)Notice(owner,e.Message);}
 }
 void ShowReport(Window owner,string hash)=>ShowPage(owner,Report(hash),"VirusTotal","ReportBrowser",ReportSite);
 static bool CatalogPage(string address,string host)=>
  Uri.TryCreate(address,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.UserInfo==""&&u.IsDefaultPort&&
  host is "aviary.at" or "portwatch-vi.xyz"&&u.Host==host&&
  (u.AbsolutePath=="/mods"||u.AbsolutePath.StartsWith("/mods/",StringComparison.Ordinal));
 void ShowPage(Window owner,string url,string site,string storage,Func<string,bool> allowed,Action<bool>? proceed=null,string? uploadPath=null){
  if(!allowed(url))throw new InvalidDataException("Unapproved page.");
  var area=SystemParameters.WorkArea;
  var dialog=new Window{
   Owner=owner,Title="Vice Forge Launcher   /   "+site,ShowInTaskbar=false,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,
   Width=Math.Min(1240,area.Width),Height=Math.Min(850,area.Height),MinWidth=640,MinHeight=400
  };

  var frame=new DockPanel{Margin=new Thickness(8)};
  dialog.Content=frame;
  var bar=new DockPanel{Height=46};
  DockPanel.SetDock(bar,Dock.Top);
  frame.Children.Add(bar);
  var buttons=new StackPanel{Orientation=Orientation.Horizontal};
  WindowChrome.SetIsHitTestVisibleInChrome(buttons,true);
  DockPanel.SetDock(buttons,Dock.Right);
  bar.Children.Add(buttons);
  var status=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,6,0),FontSize=15,TextTrimming=TextTrimming.CharacterEllipsis};
  bar.Children.Add(status);
  void Add(string caption,Action action){
   var button=new Button{Content=caption,Style=(Style)FindResource(typeof(Button))};
   button.Click+=(_,_)=>action();
   buttons.Children.Add(button);
  }
  if(uploadPath!=null){
   var prompt=new TextBlock{Text="Use Copy file path, then paste it into the file picker for "+Path.GetFileName(uploadPath)+". Confirm only the intended file.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10)};
   DockPanel.SetDock(prompt,Dock.Top);frame.Children.Add(prompt);
   Add("Copy file path",()=>{try{Clipboard.SetText(uploadPath);}catch(Exception e){Notice(dialog,e.Message);}});
  }
  if(proceed!=null){
   var actions=new WrapPanel{Margin=new Thickness(6)};
   DockPanel.SetDock(actions,Dock.Bottom);frame.Children.Add(actions);
   void Choice(string name,bool answer){
    var button=new Button{Content=name,Style=(Style)FindResource(typeof(Button))};
    button.Click+=(_,_)=>{proceed(answer);dialog.Close();};actions.Children.Add(button);
   }
   Choice("Reviewed • Continue",true);
   Choice("Skip review and continue",false);
  }
  WebView2? current=null;
  void Release(){
   var old=current;
   current=null;
   if(old==null)return;
   frame.Children.Remove(old);
   old.Dispose();
  }
  async void Load(){
   Release();
   status.Text=site+"   /   Connecting...";
   var view=new WebView2{DefaultBackgroundColor=System.Drawing.Color.FromArgb(15,22,38),AllowExternalDrop=false};
   current=view;
   frame.Children.Add(view);
   try{
    var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"G6Manager",storage);
    var env=await CoreWebView2Environment.CreateAsync(null,folder);
    if(current!=view)return;
    var options=env.CreateCoreWebView2ControllerOptions();
    options.IsInPrivateModeEnabled=true;
    await view.EnsureCoreWebView2Async(env,options);
    if(current!=view)return;
    var web=view.CoreWebView2;
    web.Profile.PreferredColorScheme=CoreWebView2PreferredColorScheme.Dark;
    var settings=web.Settings;
    settings.AreHostObjectsAllowed=false;
    settings.IsWebMessageEnabled=false;
    settings.AreDefaultContextMenusEnabled=false;
    settings.AreDevToolsEnabled=false;
    settings.AreBrowserAcceleratorKeysEnabled=false;
    settings.IsPasswordAutosaveEnabled=false;
    settings.IsGeneralAutofillEnabled=false;
    web.NewWindowRequested+=(_,e)=>e.Handled=true;
    web.DownloadStarting+=(_,e)=>e.Cancel=true;
    web.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
    web.LaunchingExternalUriScheme+=(_,e)=>e.Cancel=true;
    web.NavigationStarting+=(_,e)=>{
     e.Cancel=!allowed(e.Uri);
     status.Text=e.Cancel?"Only "+site+" pages can open here.":site+"   /   Loading...";
    };
    web.NavigationCompleted+=(_,e)=>{
     if(current!=view || e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled)return;
     status.Text=e.IsSuccess?"Vice Forge Launcher   /   "+site+(uploadPath==null?"   /   Read only":"   /   Public submission"):"Page unavailable. Check your connection and retry.";
    };
    web.Navigate(url);
   }catch(Exception ex){
    if(current!=view)return;
    Release();
    status.Text="Page unavailable. Check Microsoft Edge WebView2 Runtime.";
    status.ToolTip=ex.Message;
   }
  }
  Add("Back",()=>{if(current?.CanGoBack==true)current.GoBack();});
  Add("Retry",Load);

  dialog.Loaded+=(_,_)=>Load();
  dialog.Closed+=(_,_)=>Release();
  ShowPopup(dialog);
 }
}
