partial class Item {
 public string Description="";
}
partial class Manager {
 bool detailsOpen=true;
 static string TextField(JsonElement node,string key){
  if(node.ValueKind!=JsonValueKind.Object||!node.TryGetProperty(key,out var value))return "";
  if(value.ValueKind==JsonValueKind.Object)return TextField(value,"en");
  if(value.ValueKind!=JsonValueKind.String)return "";
  var text=value.GetString()!.Trim();
  return text.Length<=12000?text:text[..12000]+"…";
 }
 static string SummaryText(JsonElement node){
  var text=TextField(node,"summary");
  return text!=""?text:TextField(node,"description");
 }
 static string PortText(JsonElement node){
  var text=SummaryText(node);
  if(!node.TryGetProperty("gh",out var gh))return text;
  var lead=TextField(gh,"lead");
  if(text=="")text=TextField(gh,"description");
  if(lead=="")return text;
  if(lead.Contains(text,StringComparison.OrdinalIgnoreCase))return lead;
  if(text.Contains(lead,StringComparison.OrdinalIgnoreCase))return text;
  return text+"\n\n"+lead;
 }
 void FitDetails(object sender,SizeChangedEventArgs e){
  DetailsPane.Width=Math.Clamp(e.NewSize.Width*.36,250,410);
  FitBanner(e.NewSize.Height);
 }
 void FitBanner(double height)=>Banner.Visibility=online&&height<575?Visibility.Collapsed:Visibility.Visible;
 void ToggleDetails(object sender,RoutedEventArgs e){
  detailsOpen=!detailsOpen;
  UpdateDetails();
 }
 void UpdateDetails(){
  FitBanner(((FrameworkElement)Banner.Parent).ActualHeight);
  var item=Rows.SelectedItem as Item;
  var show=online&&item!=null;
  DetailsToggle.Visibility=show?Visibility.Visible:Visibility.Collapsed;
  DetailsToggle.Content=detailsOpen?"Hide details":"Details";
  DetailsPane.Visibility=show&&detailsOpen?Visibility.Visible:Visibility.Collapsed;
  if(!show||item==null){DetailsText.Text=DetailsTitle.Text=DetailsSource.Text=DetailsWarning.Text="";return;}
  DetailsSource.Text=item.AvId==""?"PORTWATCH":item.ListingId==""?"aVIary":"PORTWATCH   +   aVIary";
  DetailsTitle.Text=item.Name;
  DetailsStats.Text=item.Stats.Label+(order=="Most downloaded"&&item.Stats.Downloads==null?"  Downloads unavailable":"")+(order=="Newest"&&item.Stats.Added.HasValue?$"  Added {item.Stats.Added:MMM d, yyyy}":"");
  DetailsText.Text=item.Description==""?"No description supplied. Select Mod page below to read the listing inside Vice Forge Launcher.":item.Description;
  DetailsWarning.Text=item.Warning;
  DetailsScroll.ScrollToTop();
 }
}
