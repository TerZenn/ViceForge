using System.Globalization;
partial class Item {
 public Ranking Stats=new();
}
record Ranking(long? Stars=null,long? Downloads=null,DateTimeOffset? Added=null,DateTimeOffset? Updated=null,string[]? Categories=null){
 public string[] Tags=>Categories??[];
 public string Label=>string.Join("   /   ",new[]{Stars.HasValue?$"{Stars:N0} stars":null,Downloads.HasValue?$"{Downloads:N0} downloads":null,Updated.HasValue?$"Updated {Updated:MMM d, yyyy}":null}.Where(s=>s!=null));
 public Ranking Merge(Ranking other)=>new(Stars??other.Stars,Downloads??other.Downloads,Added??other.Added,
  Updated==null||other.Updated>Updated?other.Updated:Updated,Tags.Union(other.Tags,StringComparer.OrdinalIgnoreCase).ToArray());
 public static Ranking Read(JsonElement row,JsonElement version=default){
  JsonElement Get(JsonElement node,string key)=>node.ValueKind==JsonValueKind.Object&&node.TryGetProperty(key,out var found)?found:default;
  long? Number(JsonElement node,string key)=>long.TryParse(Get(node,key).ToString(),out var n)&&n>=0?n:null;
  DateTimeOffset? Date(JsonElement node,string key)=>DateTimeOffset.TryParse(Get(node,key).ToString(),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var date)?date:null;
  var gh=Get(row,"gh");
  var category=Get(row,"category");
  string[] tags=category.ValueKind==JsonValueKind.Array?category.EnumerateArray().Select(x=>x.ToString()).ToArray():[category.ToString()];
  return new(Number(row,"stars")??Number(gh,"stars"),Number(row,"downloads")??Number(gh,"downloads"),
   Date(row,"listedAt")??Date(row,"repo_created")??Date(row,"createdAt"),
   Date(version,"released")??Date(Get(gh,"release"),"at")??Date(gh,"pushedAt"),
   tags.Where(s=>s.Length is >0 and <40).ToArray());
 }
}
partial class Manager {
 string order="Name A-Z",siteFilter="All sites",categoryFilter="All categories";
 // Presentation only. Preserve the underlying feeds for launcher detection and installed updates.
 static bool Discoverable(Item row){
  if(SearchKey(row.Name)=="americaslauncher"||SearchKey(row.AvId)=="americaslauncher"||SearchKey(row.ListingId)=="americaslauncher")return false;
  if(row.Repo.ToLowerInvariant() is "isaac-btw/americaslauncher" or "signup098ezxs/palm" or "crumblecode/aviary" or "blackpaw21/mangrove-release"
    or "triksterismm/vise-mod-studio" or "black-crow-dev/modstore6" or "wildhalfling22/gta6-mod-manager")return false;
  const string manager=@"(?<![a-z])mods?[\s_-]*(?:manager|installer\s*(?:&|and)\s*manager)\b";
  if(Regex.IsMatch(row.Name,manager,RegexOptions.IgnoreCase)&&!Regex.IsMatch(row.Name,@"\b(?:patch|fix|theme|skin|addon|extension|compatibility|plugin|launcher)\b",RegexOptions.IgnoreCase))return false;
  return !Regex.IsMatch(row.Description??"",@"^\s*(?:(?:a|an|the|free|small|lightweight|simple|portable|open-source|desktop|windows|standalone)[, ]+)*"+manager+@"\s+(?:for|to)\b",RegexOptions.IgnoreCase);
 }
 static IEnumerable<Item> Ranked(IEnumerable<Item> items,string order,string source,string category){
  var filtered=items.Where(Discoverable).Where(x=>(source=="All sites"||source=="Portwatch"&&x.ListingId!=""||source=="aVIary"&&x.AvId!="")&&
   (category=="All categories"||x.Stats.Tags.Contains(category,Paths)));
  var byName=filtered.OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase);
  return order switch{
   "Newest"=>byName.OrderByDescending(x=>x.Stats.Added),
   "Popular"=>byName.OrderByDescending(x=>x.Stats.Stars),
   "Most downloaded"=>byName.OrderByDescending(x=>x.Stats.Downloads),
   "Recently updated"=>byName.OrderByDescending(x=>x.Stats.Updated),
   _=>byName
  };
 }
 void FilterMenu(object sender,RoutedEventArgs args){
  var button=(Button)sender;
  string[] choices=button==OrderButton?["Name A-Z","Newest","Popular","Most downloaded","Recently updated"]:
   button==SiteButton?["All sites","Portwatch","aVIary"]:
   ["All categories",..catalog.Where(Discoverable).SelectMany(x=>x.Stats.Tags).Distinct(Paths).OrderBy(x=>x)];
  var menu=new ContextMenu{PlacementTarget=button,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
  foreach(var option in choices){
   var entry=new MenuItem{Header=option,IsChecked=option==(button==OrderButton?order:button==SiteButton?siteFilter:categoryFilter)};
   entry.Click+=(_,_)=>{
    if(button==OrderButton)order=option;else if(button==SiteButton)siteFilter=option;else categoryFilter=option;
    button.Content=option+"  \u25be";Display();
   };
   menu.Items.Add(entry);
  }
  menu.IsOpen=true;
 }
 void ResetFilters(object sender,RoutedEventArgs args){
  order="Name A-Z";siteFilter="All sites";categoryFilter="All categories";
  OrderButton.Content=order+"  \u25be";SiteButton.Content=siteFilter+"  \u25be";CategoryButton.Content=categoryFilter+"  \u25be";Filter.Clear();Display();
 }
}
