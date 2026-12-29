using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

// Only an authenticated, newer copy of this product may be launched from the cache.
internal static class Updates {
    public const string Project="zdfhs2015-commits/Harran-Arsenal";
    public const string Archive="Harran-Arsenal.zip";
    public const string EntryName="哈兰武器库.exe";
    public const int Limit=32*1024*1024;
    public static readonly Version Current=Assembly.GetExecutingAssembly().GetName().Version;
    public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HarranArsenal");
    public static string Cache { get {return Path.Combine(Root,"current.zip");} }
    public static string Content(string name) {
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var sr=new StreamReader(s,Encoding.UTF8))return sr.ReadToEnd();
    }
    static void Must(bool ok){if(!ok)throw new InvalidDataException("更新未通过校验，已保留当前版本。");}
    public static void Store(string dest,byte[] bytes){
        string folder=Path.GetDirectoryName(dest);Directory.CreateDirectory(folder);
        string tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
        try {
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){fs.Write(bytes,0,bytes.Length);fs.Flush(true);}
            if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal sealed class Stamp {
        internal string Hash,Text;
        internal int Size;
        internal Version Version;
        internal static Stamp Parse(string text){
            Must(text.Length<2048);var f=text.Trim().Split('|');
            Must(f.Length==5 && f[0]=="HarranArsenal.Win64.v1");
            var signed=Encoding.ASCII.GetBytes(String.Join("|",f,0,4));
            using(var rsa=new RSACryptoServiceProvider(new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})){
                rsa.PersistKeyInCsp=false;
                rsa.FromXmlString(Content("PublicKey"));
                Must(rsa.KeySize>=3072 && rsa.VerifyData(signed,"SHA256",Convert.FromBase64String(f[4])));
            }
            var r=new Stamp{Hash=f[3],Size=Int32.Parse(f[2]),Version=new Version(f[1]),Text=text.Trim()};
            Must(r.Size>0 && r.Size<=Limit && r.Hash.Length==64 && r.Version.ToString(4)==f[1]);
            return r;
        }
    }
    static byte[] Read(Stream s,int max){
        using(var ms=new MemoryStream()){
            byte[] buffer=new byte[65536];int n;
            while((n=s.Read(buffer,0,buffer.Length))>0){Must(n+ms.Length<=max);ms.Write(buffer,0,n);}
            return ms.ToArray();
        }
    }
    public static byte[] Local(string file,int max) {
        using(var fs=File.OpenRead(file)){Must(fs.Length<=max);return Read(fs,max);}
    }
    // The ZIP comment travels with a manually shared ZIP. No adjacent files are required.
    internal static Stamp Validate(byte[] zip,Stamp expected,out byte[] exe){
        Must(zip.Length<=Limit);
        int p=zip.Length-22;
        while(p>=0 && p>=zip.Length-2070 && (BitConverter.ToUInt32(zip,p)!=0x06054b50 || p+22+BitConverter.ToUInt16(zip,p+20)!=zip.Length))p--;
        Must(p>=0 && p>=zip.Length-2070);
        var stamp=Stamp.Parse(Encoding.ASCII.GetString(zip,p+22,zip.Length-p-22));
        Must(expected==null || stamp.Text==expected.Text);
        using(var z=new ZipArchive(new MemoryStream(zip,false),ZipArchiveMode.Read)){
            Must(z.Entries.Count==1 && z.Entries[0].FullName==EntryName && z.Entries[0].Length==stamp.Size);
            using(var s=z.Entries[0].Open())exe=Read(s,stamp.Size);
        }
        Must(exe.Length==stamp.Size && Bundle.Hash(exe)==stamp.Hash);
        return stamp;
    }
    internal static Version Save(byte[] zip,Stamp expected,string dest,Version current){
        byte[] exe;var stamp=Validate(zip,expected,out exe);
        if(stamp.Version<=current)throw new InvalidDataException("当前已是相同或更高版本。");
        using(var gate=new System.Threading.Mutex(false,@"Local\HarranArsenal.Update.v1")){
            try{if(!gate.WaitOne(5000))throw new IOException("另一窗口正在更新。");}
            catch(System.Threading.AbandonedMutexException){}
            try{
                Stamp old=null;
                if(File.Exists(dest))try{old=Validate(Local(dest,Limit),null,out exe);}catch(InvalidDataException){}catch(CryptographicException){}catch(FormatException){}
                if(old!=null && old.Version>=stamp.Version)return old.Version;
                Store(dest,zip);return stamp.Version;
            }finally{gate.ReleaseMutex();}
        }
    }
    internal static string Materialize(string cache,string root,Version current){
        byte[] exe;var stamp=Validate(Local(cache,Limit),null,out exe);
        if(stamp.Version<=current)return null;
        string target=Path.Combine(root,"versions",stamp.Hash,EntryName);
        if(!File.Exists(target)||Bundle.HashFile(target)!=stamp.Hash)Store(target,exe);
        Must(Bundle.HashFile(target)==stamp.Hash);
        Must(new Version(FileVersionInfo.GetVersionInfo(target).FileVersion)==stamp.Version);
        return target;
    }
    public static bool StartLatest(){
        if(!File.Exists(Cache))return false;
        string file=Materialize(Cache,Root,Current);
        if(file==null)return false;
        using(var locked=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Must(Bundle.HashFile(file)==new DirectoryInfo(Path.GetDirectoryName(file)).Name);
            using(var p=Process.Start(new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)}))return p!=null;
        }
    }
    const string Api="https://api.github.com/repos/"+Project+"/contents/channel";
    static byte[] Fetch(string root,string name,int limit,Version signedVersion=null){
        if(Path.IsPathRooted(root))return Local(Path.Combine(root,name),limit);
        string suffix="";
        if(root.TrimEnd('/')==Api) {
            // Read the channel by branch and the payload by the signed, immutable release tag.
            suffix=signedVersion==null?"?ref=main&check="+(DateTime.UtcNow.Ticks/(5*TimeSpan.TicksPerMinute)):
                "?ref=v"+signedVersion.ToString(3);
        }
        Uri url=new Uri(root.TrimEnd('/')+"/"+name+suffix);
        for(int i=0;i<5;i++){
            Must(url.Scheme=="https"&&url.UserInfo.Length==0);
            var req=(HttpWebRequest)WebRequest.Create(url);
            if(root==Api)req.Proxy=null;
            req.UserAgent="Harran-Arsenal/"+Current.ToString(3);
            req.Accept="application/vnd.github.raw+json";
            req.AllowAutoRedirect=false;req.Timeout=limit==Limit?16000:5500;
            req.ReadWriteTimeout=12000;req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            using(var resp=(HttpWebResponse)req.GetResponse()){
                if((int)resp.StatusCode>=300 && (int)resp.StatusCode<400){
                    url=new Uri(url,resp.Headers["Location"]);continue;
                }
                Must(resp.StatusCode==HttpStatusCode.OK && resp.ContentLength<=limit);
                using(var stream=resp.GetResponseStream())return Read(stream,limit);
            }
        }
        throw new IOException("更新地址重定向次数过多。");
    }
    internal static bool ValidSource(string source){
        if(source=="")return true;
        Uri u;
        if(!Uri.TryCreate(source,UriKind.Absolute,out u))return false;
        if(u.IsFile)return !u.IsUnc && Path.IsPathRooted(source) && source.Length>2 && source[1]==':';
        return u.Scheme=="https" && u.UserInfo=="" && u.Query=="" && u.Fragment=="";
    }
    internal static string[] Sources(string mirror){
        var paths=new List<string>();
        if(mirror!=""&&ValidSource(mirror))paths.Add(mirror);
        // Use the public API directly, then fall back to the Windows network settings.
        paths.Add(Api);
        var url=new Uri(Api);
        if(WebRequest.DefaultWebProxy!=null&&!WebRequest.DefaultWebProxy.IsBypassed(url))paths.Add(Api+"/");
        paths.Add("https://raw.githubusercontent.com/"+Project+"/main/channel");
        paths.Add("https://github.com/"+Project+"/releases/latest/download");
        return paths.ToArray();
    }
    internal static Version Check(string[] roots,string dest,Version current,Action<string> report){
        // The legacy Framework compiler can otherwise default to SSL3/TLS 1.0.
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var sources=new List<string>();Stamp best=null;bool rejected=false;
        var scans=new List<Task<Stamp>>();
        foreach(var path in roots){
            string root=path;
            scans.Add(Task.Run(delegate{
                try{return Stamp.Parse(Encoding.ASCII.GetString(Fetch(root,"latest.txt",2048)));}
                catch(Exception e){if(!(e is WebException || e is FileNotFoundException || e is DirectoryNotFoundException))throw;return null;}
            }));
        }
        for(int i=0;i<roots.Length;i++){
            Stamp s;
            try{s=scans[i].GetAwaiter().GetResult();}catch{rejected=true; continue;}
            if(s==null)continue;
            if(best==null||s.Version>best.Version){best=s;sources.Clear();}
            if(best.Text==s.Text)sources.Add(roots[i]);
        }
        if(best==null)throw new IOException(rejected?"版本信息未通过校验，继续使用本地版。":"更新源暂不可用，可离线使用或导入更新包。");
        if(best.Version<=current)return current;
        report("正在下载 "+best.Version.ToString(3)+" 并校验签名…");
        foreach(string root in roots)if(!sources.Contains(root))sources.Add(root);
        foreach(string root in sources){
            try{return Save(Fetch(root,Archive,Limit,best.Version),best,dest,current);}
            catch(Exception){ }
        }
        throw new IOException("下载或校验未完成，当前版本未变。可导入原始 ZIP。");
    }
}
internal sealed class Options {
    internal string Mirror="",Game="";
    internal bool Auto=true,Plans;
    static string FileName {get{return Path.Combine(Updates.Root,"preferences.txt");}}
    internal static Options Load(){
        var p=new Options();
        try {
            var lines=File.ReadAllLines(FileName,Encoding.UTF8);
            if(lines.Length==4){
                p.Auto=lines[0]!="0";p.Plans=lines[1]=="1";
                if(Updates.ValidSource(lines[2]))p.Mirror=lines[2];
                if(Directory.Exists(lines[3]))p.Game=lines[3];
            }
        }catch{}
        return p;
    }
    internal void Save(){
        Updates.Store(FileName,Encoding.UTF8.GetBytes(String.Join("\n",new[]{Auto?"1":"0",Plans?"1":"0",Mirror,Game})+"\n"));
    }
}
