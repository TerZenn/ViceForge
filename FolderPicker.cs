using System.Windows.Media;
using System.Windows.Input;

partial class Manager{
 static string FolderPath(string input){
  var path=Environment.ExpandEnvironmentVariables(input.Trim().Trim('"'));
  if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||path.StartsWith("//")||path.Substring(2).Contains(':'))
   throw new IOException("Enter a full local folder path including the drive letter.");
  var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
  
  return full;
 }
 static string SaveTarget(string input){
  var path=FolderPath(input);
  Guard(path);
  return Paths.Equals(Path.GetFileName(path),"saves")?path:SaveRoot(path);
 }
 Window ToolWindow(Window owner,string title){
  var win=new Window{Owner=owner,Title=title,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,Width=630,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,MaxHeight=SystemParameters.WorkArea.Height};
  foreach(var type in new[]{typeof(Button),typeof(TextBox)})win.Resources[type]=FindResource(type);
  win.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;win.Close();}};
  return win;
 }
 string? PickFolder(Window owner,string title,string initial=""){
  var win=ToolWindow(owner,title);
  var panel=new StackPanel{Margin=new Thickness(20)};
  win.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var field=new TextBox{Text=initial,Margin=new Thickness(0,8,0,10)};
  var list=new ListBox{Background=field.Background,Foreground=Foreground,Height=265,FontSize=15,BorderBrush=field.BorderBrush};
  var info=new TextBlock{Foreground=Brushes.Turquoise,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,12)};
  var nav=new WrapPanel();var actions=new WrapPanel();
  panel.Children.Add(new TextBlock{Text=title,FontSize=17,TextWrapping=TextWrapping.Wrap});
  panel.Children.Add(field);panel.Children.Add(nav);panel.Children.Add(list);panel.Children.Add(info);panel.Children.Add(actions);
  string? result=null;int request=0;
  async void Show(string input){
   int id=++request;
   list.ItemsSource=null;info.Text="Reading folders…";
   try{
    string path=input==""?"":FolderPath(input);
    field.Text=path;id=request;
    var items=await Task.Run(()=>path==""?Directory.GetLogicalDrives():Directory.GetDirectories(path).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray());
    if(id!=request||!win.IsVisible)return;
    list.ItemsSource=items;
    info.Text="Select a folder and click Use folder. Double-click to look inside.";
   }catch(Exception ex){if(id==request)info.Text=ex.Message;}
  }
  field.TextChanged+=(_,_)=>{request++;list.ItemsSource=null;info.Text="Press Enter to browse or Use folder to accept this path.";};
  void Browse(string path){Show(path);}
  nav.Children.Add(BuildButton("Drives",()=>Browse("")));
  nav.Children.Add(BuildButton("Up",()=>{try{Browse(Directory.GetParent(FolderPath(field.Text))?.FullName??"");}catch(Exception ex){info.Text=ex.Message;}}));
  nav.Children.Add(BuildButton("Go",()=>Browse(field.Text)));
  field.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Browse(field.Text);}};
  list.MouseDoubleClick+=(_,_)=>{if(list.SelectedItem is string selected)Browse(selected);};
  list.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&list.SelectedItem is string selected){e.Handled=true;Browse(selected);}};
  actions.Children.Add(BuildButton("Use folder",()=>{
   try{
    var path=FolderPath(list.SelectedItem as string??field.Text);
    if(!Directory.Exists(path))throw new IOException("Choose an existing folder.");
    result=path;win.DialogResult=true;
   }catch(Exception ex){info.Text=ex.Message;}
  }));
  actions.Children.Add(BuildButton("Cancel",()=>win.Close()));
  win.Loaded+=(_,_)=>{Show(initial);field.Focus();field.SelectAll();};
  return ShowPopup(win)==true?result:null;
 }
}
