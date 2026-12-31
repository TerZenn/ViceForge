using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Net.Http;
using System.Text;
partial class Item{
 BitmapSource? picture;
 public BitmapSource? Picture{get=>picture;set{picture=value;PropertyChanged?.Invoke(this,new(nameof(Picture)));}}
 public string Art="",Hints="",LocalArt="";
 public string Warning{get;set;}="";
 public string Initials=>new string(Regex.Matches(Name,@"[A-Za-z0-9]").Select(x=>x.Value[0]).Take(2).ToArray()).ToUpperInvariant();
 public string Tint=>new[]{"#53345E","#255064","#453370","#12545F","#334C69"}[Name.Length%5];
 public Visibility WarnVisible=>Warning==""?Visibility.Collapsed:Visibility.Visible;
}
partial class Manager{
 static string ImageKey(string key)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
 static string ArtDir=>Path.Combine(Path.GetDirectoryName(Settings)!,"Covers");
 static string Custom(Item it)=>Path.Combine(ArtDir,ImageKey(it.Key!=""?it.Key:it.Repo)+".png");
 static string CoverField(JsonElement node){
  if(node.TryGetProperty("gh",out var gh)&&gh.ValueKind==JsonValueKind.Object&&gh.TryGetProperty("image",out var img)&&img.ValueKind==JsonValueKind.String&&img.GetString() is {Length:>0 and <2000} address)return address;
  foreach(var key in new[]{"cover","cover_url","coverUrl","banner","image","image_url","imageUrl","thumbnail","thumbnail_url","og_image","ogImage","images","screenshots","preview","icon"}){
   if(!node.TryGetProperty(key,out var val))continue;
   if(val.ValueKind==JsonValueKind.Array)val=val.EnumerateArray().FirstOrDefault();
   if(val.ValueKind==JsonValueKind.Object&&val.TryGetProperty("url",out var url))val=url;
   if(val.ValueKind==JsonValueKind.String&&val.GetString() is { Length:>0 and <2000 } s)return s;
  }
  return "";
 }
 static string Targets(JsonElement node)=>string.Join(" ",node.EnumerateObject().Where(f=>Regex.IsMatch(f.Name,"^(works|launcher|launchers|builds|runner|runners|platforms|supported_launchers|tags|topics|description|summary)$",RegexOptions.IgnoreCase)).Select(f=>f.Value.ToString()));
 static string WarningFor(string family,string hints){
  if(family=="")return "Select a launcher to check compatibility.";
  var terms=Regex.Matches(hints,@"vodka|scarlett|victory|larp|americas|pengvin|shadder|tequila|darner|revictory|vesper|aura|minixs|suspect|\blmb\b",RegexOptions.IgnoreCase).Select(m=>m.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  if(terms.Length>0&&!terms.Contains(family,StringComparer.OrdinalIgnoreCase))return $"May not work on {family} • mentions {string.Join(", ",terms)}";
  if(terms.Length==0)return $"May not work on {family} • support unknown";
  return $"{family} mentioned • compatibility unverified";
 }
 void LocalCovers(){
  if(profile==null)return;
  var root=Path.Combine(profile.Dir,@"mods\ModStore");
  var idx=Path.Combine(root,@"cache\index.json");var manifest=Path.Combine(root,"installed.json");
  if(!File.Exists(idx)||!File.Exists(manifest))return;
  try{
   Guard(idx);Guard(manifest);
   if(new FileInfo(idx).Length>32000000||new FileInfo(manifest).Length>4000000)return;
   using var store=JsonDocument.Parse(File.ReadAllBytes(idx));using var data=JsonDocument.Parse(File.ReadAllBytes(manifest));
   var mods=data.RootElement.GetProperty("mods").EnumerateArray().ToDictionary(m=>m.GetProperty("id").ToString());
   foreach(var entry in store.RootElement.GetProperty("mods").EnumerateArray()){
    if(!mods.TryGetValue(entry.GetProperty("id").ToString(),out var mod)||!entry.TryGetProperty("images",out var images)||images.ValueKind!=JsonValueKind.Array)continue;
    foreach(var url in images.EnumerateArray()){
     var art=Path.Combine(root,"cache","pictures",ImageKey(url.ToString())[..32]+".img");
     if(!File.Exists(art))continue;
     foreach(var file in mod.GetProperty("files").EnumerateArray())
      foreach(var i in installed.Where(i=>i.Key.Equals(Path.Combine(profile.Dir,"mods",file.GetProperty("path").ToString()),StringComparison.OrdinalIgnoreCase)))i.LocalArt=art;
     break;
    }
   }
  }catch(Exception){Say("Local artwork unavailable. Using default covers.");}
 }
 static BitmapSource Decode(byte[] bytes){
  if(bytes.Length>8_000_000||bytes.Length<16||!(bytes[0]==255&&bytes[1]==216||bytes[0]==137&&bytes[1]==80||bytes[0]==82&&bytes[1]==73&&Encoding.ASCII.GetString(bytes,8,4)=="WEBP"))throw new InvalidDataException("Choose a PNG or JPEG up to 8 MB.");
  using var stream=new MemoryStream(bytes);
  var frame=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
  if(frame.PixelWidth<1||frame.PixelHeight<1||(long)frame.PixelWidth*frame.PixelHeight>24000000||frame.PixelHeight>frame.PixelWidth*6)throw new InvalidDataException("Image dimensions unsupported.");
  var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=new MemoryStream(bytes);bmp.DecodePixelWidth=Math.Min(frame.PixelWidth,840);bmp.EndInit();bmp.Freeze();return bmp;
 }
 static BitmapSource ReadArt(string path){
  Guard(path);if(new FileInfo(path).Length>8000000)throw new InvalidDataException("Image exceeds 8 MB.");
  return Decode(File.ReadAllBytes(path));
 }
 static Uri? ArtUri(string s,string repo){
  if(string.IsNullOrWhiteSpace(s)||!Uri.TryCreate(new Uri("https://portwatch-vi.xyz/"),s,out var u)||!u.IsDefaultPort||u.UserInfo!=""||u.Scheme!="https")return null;
  if(u.Host=="portwatch-vi.xyz"||u.Host=="user-images.githubusercontent.com"||u.Host=="private-user-images.githubusercontent.com"||u.Host=="opengraph.githubassets.com")return u;
  if(u.Host=="raw.githubusercontent.com"&&u.AbsolutePath.StartsWith("/"+repo+"/",StringComparison.OrdinalIgnoreCase))return u;
  if(u.Host=="github.com"&&Regex.IsMatch(u.AbsolutePath,@"^/user-attachments/assets/[a-fA-F0-9-]{36}$"))return u;
  if(u.Host=="github.com"&&u.AbsolutePath.StartsWith("/"+repo+"/blob/",StringComparison.OrdinalIgnoreCase))return new Uri("https://raw.githubusercontent.com/"+repo+"/"+u.AbsolutePath[(repo.Length+7)..]);
  return null;
 }
 static readonly HttpClient ArtHttp=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(9),MaxResponseContentBufferSize=8000000};
 readonly SemaphoreSlim slots=new(3);
 readonly Dictionary<string,Task<BitmapSource?>> images=new();
 async Task<BitmapSource?> FetchArt(Item item){
  await slots.WaitAsync();
  try{
   var from=catalog.FirstOrDefault(r=>r.Tracks(item.Repo));
   foreach(var path in new[]{Custom(item),from==null?"":Custom(from),item.LocalArt}){
    if(File.Exists(path))try{return await Task.Run(()=>ReadArt(path));}catch{}
   }
   var project=from?.Project??item.Project;
   var repo=project.StartsWith("github.com/")?project[11..]:item.Repo;
   if(!ValidRepo(repo))return null;
   var source=ArtUri(from?.Art??item.Art,repo);
   foreach(var uri in new[]{source,new Uri("https://opengraph.githubassets.com/g6/"+repo)}){
    if(uri==null)continue;
    var path=Path.Combine(ArtDir,ImageKey(uri.AbsoluteUri)+".img");
    try{
     if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddDays(-7))return await Task.Run(()=>ReadArt(path));
     using var response=await ArtHttp.GetAsync(uri);
     byte[] bytes;
     if(uri.Host=="github.com"&&response.Headers.Location is Uri redirect&&redirect.IsAbsoluteUri&&redirect.Scheme=="https"&&redirect.IsDefaultPort&&redirect.UserInfo==""&&redirect.Host is "private-user-images.githubusercontent.com" or "user-attachments.githubusercontent.com" or "github-production-user-asset-6210df.s3.amazonaws.com")bytes=await ArtHttp.GetByteArrayAsync(redirect);
     else{response.EnsureSuccessStatusCode();bytes=await response.Content.ReadAsByteArrayAsync();}
     var result=await Task.Run(()=>Decode(bytes));
     try{Directory.CreateDirectory(ArtDir);await File.WriteAllBytesAsync(path,bytes);}catch{}
     return result;
    }catch{}
   }
   return null;
  }finally{slots.Release();}
 }
 Task<BitmapSource?> GetArt(Item i){
  var key=i.Key==""?i.Repo:i.Key+"|"+i.Repo;
  if(!images.TryGetValue(key,out var task)){
   if(images.Count>60)images.Clear();
   images[key]=task=FetchArt(i);
  }
  return task;
 }
 async void Thumbnail(object sender,RoutedEventArgs e){
  var image=(Image)sender;
  if(image.DataContext is Item item){
   var art=await GetArt(item);
   await Dispatcher.InvokeAsync(()=>item.Picture=art);
  }
 }
 async void Hero(Item? i){
  HeroImage.Source=null;HeroCode.Text=i?.Initials??"VF";HeroTitle.Text=i?.DisplayName??"No mods to display";
  HeroDetail.Text=i==null?"Select a profile or change your search.":online?i.Warning:i.Detail;
  HeroDetail.Foreground=online?Brushes.Wheat:Brushes.LightSteelBlue;
  HeroTag.Text=(profile?.Family??"VF").ToUpperInvariant()+(online?"    /    DISCOVER":"    /    LIBRARY");
  CoverButton.IsEnabled=SetupIdle&&i!=null;
  if(i!=null){var art=await GetArt(i);await Dispatcher.InvokeAsync(()=>{i.Picture=art;if(Rows.SelectedItem==i)HeroImage.Source=art;});}
 }
 async void SetCover(object sender,RoutedEventArgs e)=>await Run(async()=>{
  var item=Pick();var picker=new Microsoft.Win32.OpenFileDialog{Filter="Cover images|*.png;*.jpg;*.jpeg;*.webp"};
  if(picker.ShowDialog(this)!=true)return;
  var pic=await Task.Run(()=>ReadArt(picker.FileName));Directory.CreateDirectory(ArtDir);
  var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(pic));
  using(var stream=File.Create(Custom(item)))enc.Save(stream);
  images.Clear();item.Picture=pic;Hero(item);
 });
}
