using System.IO.Compression;
using System.Text;

partial class Manager {
 bool EnsureArchiveReader(string name){
  if(!Seven(name))return true;
  try{SevenTool();return true;}
  catch(IOException){
   Say("Skipped "+name+" / 7-Zip is required.");
   if(MessageBox.Show(this,name+"\n\nThis archive requires 7-Zip. Install it in Program Files, then retry. No mod files have been downloaded or installed for this archive.\n\nOpen the official 7-Zip download page?","7-Zip required",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)
    Process.Start(new ProcessStartInfo("https://www.7-zip.org/download.html"){UseShellExecute=true});
   return false;
  }
 }
 static bool Seven(string path)=>Paths.Equals(Path.GetExtension(path),".7z");
 static string SevenTool()=>new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}
  .Select(root=>Environment.GetFolderPath(root)).Where(Path.IsPathFullyQualified)
  .Select(root=>Path.Combine(root,"7-Zip","7z.exe")).FirstOrDefault(File.Exists)
  ??throw new IOException("Install 7-Zip from 7-zip.org in Program Files to open .7z archives, or choose a ZIP release.");
 static void ReadSeven(string file,bool listing,Action<Stream> read){
  var exe=SevenTool();
  var info=new ProcessStartInfo(exe){WorkingDirectory=Path.GetDirectoryName(exe)!,UseShellExecute=false,CreateNoWindow=true,
   RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
  foreach(var arg in (listing?new[]{"l","-slt","-ba"}:new[]{"x","-so","-bso0","-bsp0"}))info.ArgumentList.Add(arg);
  foreach(var arg in new[]{"-t7z","-sccUTF-8","-pNoEncryptedArchives","--",Path.GetFullPath(file)})info.ArgumentList.Add(arg);
  using var proc=Process.Start(info)??throw new IOException("Could not start 7-Zip.");
  proc.StandardInput.Close();
  var errors=proc.StandardError.BaseStream.CopyToAsync(Stream.Null);
  using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(5));
  void Stop(){try{if(!proc.HasExited)proc.Kill();}catch(InvalidOperationException){}}
  using var registration=timeout.Token.Register(Stop);
  try{
   read(proc.StandardOutput.BaseStream);
   proc.WaitForExit();errors.GetAwaiter().GetResult();
   if(proc.ExitCode!=0)throw new InvalidDataException("7-Zip could not read this archive. Check for damage, encryption or missing volumes.");
  }finally{Stop();}
 }
 record SevenEntry(string Name,long Size,uint Crc);
 static List<SevenEntry> SevenList(string file){
  var result=new List<SevenEntry>();
  ReadSeven(file,true,stream=>{
   using var bytes=new MemoryStream();
   byte[] block=new byte[65536];int n;
   while((n=stream.Read(block))>0){
    if(bytes.Length+n>32*1024*1024)throw new InvalidDataException("7z listing too large.");
    bytes.Write(block,0,n);
   }
   var listing=new UTF8Encoding(false,true).GetString(bytes.ToArray()).Replace("\r\n","\n");
   long total=0;
   var seen=new HashSet<string>(Paths);
   foreach(var record in listing.Split("\n\n",StringSplitOptions.RemoveEmptyEntries)){
    var fields=new Dictionary<string,string>();
    foreach(var line in record.Split('\n',StringSplitOptions.RemoveEmptyEntries)){
     int split=line.IndexOf(" = ",StringComparison.Ordinal);
     if(split<=0||!fields.TryAdd(line[..split],line[(split+3)..]))throw new InvalidDataException("Malformed 7z listing.");
    }
    var name=fields["Path"];
    var attr=fields.GetValueOrDefault("Attributes","");
    if(fields.GetValueOrDefault("Encrypted")=="+"||fields.Keys.Any(k=>k.Contains("Link"))||Regex.IsMatch(attr,@"(^| )l[rwx-]|^[A-Z]*L"))
     throw new InvalidDataException("Encrypted files and links are unsupported in 7z archives.");
    if(!seen.Add(name.Replace('/','\\'))||seen.Count>ArchiveEntryLimit)throw new InvalidDataException("Duplicate path or too many 7z entries.");
    if(!long.TryParse(fields["Size"],out var size)||size is <0 or >1073741824||(total+=size)>2147483648L)throw new InvalidDataException("7z exceeds extraction limit.");
    bool dir=attr.StartsWith('D')||fields.GetValueOrDefault("Folder")=="+";
    uint crc=0;
    if(size>0&&(dir||!uint.TryParse(fields.GetValueOrDefault("CRC"),System.Globalization.NumberStyles.HexNumber,null,out crc)))throw new InvalidDataException("Missing 7z checksum.");
    result.Add(new(name+(dir?"/":""),size,crc));
   }
  });
  return result;
 }
 static readonly uint[] CrcTable=Enumerable.Range(0,256).Select(i=>{
  uint value=(uint)i;for(int j=0;j<8;j++)value=(value>>1)^((value&1)==1?0xedb88320u:0u);return value;
 }).ToArray();
 // Stream to a private ZIP. 7-Zip never chooses output paths on disk.
 static string ConvertSeven(string file){
  using var held=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
  var entries=SevenList(file);
  var dest=Path.Combine(Path.GetDirectoryName(file)!,Guid.NewGuid().ToString("N")+".zip");
  try{
   using var zip=ZipFile.Open(dest,ZipArchiveMode.Create);
   ReadSeven(file,false,stream=>{
    byte[] buffer=new byte[81920];
    foreach(var entry in entries){
     using var output=zip.CreateEntry(entry.Name,CompressionLevel.NoCompression).Open();
     long left=entry.Size;uint crc=uint.MaxValue;
     while(left>0){
      int n=stream.Read(buffer,0,(int)Math.Min(left,buffer.Length));
      if(n==0)throw new InvalidDataException("Incomplete 7z data.");
      for(int i=0;i<n;i++)crc=CrcTable[(byte)(crc^buffer[i])]^(crc>>8);
      output.Write(buffer,0,n);left-=n;
     }
     if(~crc!=entry.Crc)throw new InvalidDataException("7z checksum mismatch. No files installed.");
    }
    if(stream.ReadByte()!=-1)throw new InvalidDataException("Unexpected 7z data.");
   });
   return dest;
  }catch{File.Delete(dest);throw;}
 }
}
