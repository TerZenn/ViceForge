using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Windows.Shell;

partial class Manager {
 static bool ReportSite(string url) =>
    Uri.TryCreate(url,UriKind.Absolute,out var u) && u.Scheme=="https" && u.IsDefaultPort &&
    u.UserInfo=="" && u.Host=="www.virustotal.com" && u.AbsolutePath.StartsWith("/gui/file/",StringComparison.Ordinal);

 void ShowReport(Window owner,string hash){
  string url=Report(hash);
  var area=SystemParameters.WorkArea;
  var dialog=new Window{
   Owner=owner,Title="ViceForge   /   VirusTotal report",ShowInTaskbar=false,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,
   Width=Math.Min(1240,area.Width),Height=Math.Min(850,area.Height),MinWidth=640,MinHeight=400
  };
  WindowChrome.SetWindowChrome(dialog,new WindowChrome{CaptionHeight=54,GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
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
   status.Text="VirusTotal   /   Connecting...";
   var view=new WebView2{DefaultBackgroundColor=System.Drawing.Color.FromArgb(15,22,38),AllowExternalDrop=false};
   current=view;
   frame.Children.Add(view);
   try{
    var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"G6Manager","ReportBrowser");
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
     e.Cancel=!ReportSite(e.Uri);
     status.Text=e.Cancel?"Only VirusTotal file reports can open here.":"VirusTotal   /   Loading report...";
    };
    web.NavigationCompleted+=(_,e)=>{
     if(current!=view || e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled)return;
     status.Text=e.IsSuccess?"ViceForge   /   VirusTotal   /   Manual review":"Report unavailable. Check your connection and retry.";
    };
    web.Navigate(url);
   }catch(Exception ex){
    if(current!=view)return;
    Release();
    status.Text="Report unavailable. Check Microsoft Edge WebView2 Runtime.";
    status.ToolTip=ex.Message;
   }
  }
  Add("Back",()=>{if(current?.CanGoBack==true)current.GoBack();});
  Add("Retry",Load);
  Add("Maximize",()=>dialog.WindowState=dialog.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
  Add("Close",dialog.Close);
  dialog.Loaded+=(_,_)=>Load();
  dialog.Closed+=(_,_)=>Release();
  dialog.ShowDialog();
 }
}
