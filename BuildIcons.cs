using System.Windows.Media;
using System.Windows.Media.Imaging;
partial class Manager{
 static Uri? PublisherImage(Source source,JsonElement release){
  if(!release.TryGetProperty("author",out var author)||author.ValueKind!=JsonValueKind.Object)return null;
  var url=FieldOf(author,"avatar_url");
  var pattern=source.Hub?@"\Ahttps://git\.gtahub\.st/avatars/[a-fA-F0-9]{32,64}\z":@"\Ahttps://avatars\.githubusercontent\.com/u/[0-9]+(?:\?v=[0-9]+)?\z";
  return Regex.IsMatch(url,pattern)?new Uri(url):null;
 }
 static async Task<BitmapSource?> LoadPublisherImage(Uri uri){
  try{
   var bytes=await ArtHttp.GetByteArrayAsync(uri);
   return await Task.Run(()=>Decode(bytes));
  }catch{return null;}
 }
 Border BuildIcon(Profile? profile,string title,Uri? publisher){
  var badge=new Border{Width=36,Height=36,CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,10,0),
   Background=new SolidColorBrush(Color.FromRgb(41,57,86)),VerticalAlignment=VerticalAlignment.Center};
  void Display(ImageSource source,string label){
   badge.Child=new Image{Source=source,Width=32,Height=32,Stretch=Stretch.Uniform};
   badge.ToolTip=label;
  }
  if(profile!=null&&(LauncherArtwork.Read(LaunchTarget(profile))??profile.LauncherIcon) is {} image){
   Display(image,"Installed launcher icon");return badge;
  }
  badge.Child=new TextBlock{Text=title.Length==0?"?":title[..1],Foreground=Brushes.Turquoise,FontSize=18,
   HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  if(publisher!=null)badge.Loaded+=async (_,_)=>{
   var key=publisher.AbsoluteUri;
   if(!images.TryGetValue(key,out var task)){
    if(images.Count>60)images.Clear();
    images[key]=task=LoadPublisherImage(publisher);
   }
   if(await task is {} art)Display(art,"Release publisher avatar");
  };
  return badge;
 }
}