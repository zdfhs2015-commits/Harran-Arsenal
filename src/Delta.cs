using System;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

public class Entry {
    public string FileName, Original, Mod, Pre, Basic;
    public long OriginalSize, ModSize, PreSize, BasicSize;
}
public static class Bundle {
    public static Entry[] Table;
    static Dictionary<string,byte[]> parts=new Dictionary<string,byte[]>();
    public static byte[] Get(string name) { return parts[name]; }
    public static void Require(bool ok, string why){if(!ok)throw new InvalidDataException(why);}
    static string Hex(byte[] data){ return BitConverter.ToString(data).Replace("-","").ToLowerInvariant(); }
    public static string Hash(byte[] bytes){using(var c=new SHA256CryptoServiceProvider())return Hex(c.ComputeHash(bytes));}
    public static string HashFile(string name) {
        using(var f=new FileStream(name,FileMode.Open,FileAccess.Read,FileShare.Read,1<<20,FileOptions.SequentialScan))
        using(var c=new SHA256CryptoServiceProvider()){
            byte[] block=new byte[1<<21]; int n;
            while((n=f.Read(block,0,block.Length))>0)c.TransformBlock(block,0,n,null,0);
            c.TransformFinalBlock(block,0,0);return Hex(c.Hash);
        }
    }
    public static byte[] ReadAll(Stream s) {
        using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}
    }
    public static BinaryReader Reader(string key){return new BinaryReader(new MemoryStream(Get(key),false));}
    public static byte[] Blob(BinaryReader r){int n=r.ReadInt32();byte[] b=r.ReadBytes(n);Require(b.Length==n,"补丁数据不完整。");return b;}
    public static string Field(BinaryReader r){return Encoding.UTF8.GetString(Blob(r));}
    static Bundle(){
        byte[] data;
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Bundle"))data=ReadAll(s);
        Require(Hash(data)=="b92f4cac9af94139c46a09cfdd26605ea53441eeae43a6bbf22895c363ea9eaa","安装包损坏，请重新解压。");
        using(var z=new ZipArchive(new MemoryStream(data,false),ZipArchiveMode.Read)) {
            foreach(var e in z.Entries)using(var s=e.Open())parts.Add(e.FullName,ReadAll(s));
        }
        using(var r=Reader("index")) {
            Table=new Entry[r.ReadInt32()];
            for(int i=0;i<Table.Length;i++)Table[i]=new Entry{FileName=Field(r).Replace('/','\\'),Original=Field(r),Mod=Field(r),OriginalSize=r.ReadInt64(),ModSize=r.ReadInt64(),Pre=Field(r),PreSize=r.ReadInt64(),Basic=Field(r),BasicSize=r.ReadInt64()};
        }
    }
}
internal sealed class Codec : IDisposable {
    [DllImport("kernel32.dll",EntryPoint="LoadLibraryExW",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module,string name);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Compress([Out]byte[] d,ref uint n,[In]byte[] s,uint count,int level);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Decompress([Out]byte[] d,ref uint n,[In]byte[] s,uint count);
    string dir, dll;
    IntPtr module;
    Compress zip;
    Decompress unzip;
    public Codec() {
        try {
            dir=Path.Combine(Path.GetTempPath(),"Salamander-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            dll=Path.Combine(dir,"zlib1.dll");
            var bytes=Bundle.Get("codec");
            using(var fs=new FileStream(dll,FileMode.CreateNew,FileAccess.Write))fs.Write(bytes,0,bytes.Length);
            using(var guard=File.Open(dll,FileMode.Open,FileAccess.Read,FileShare.Read)){
                Bundle.Require(Bundle.HashFile(dll)=="cb7ab3788d10940df874acd97b1821bbb5ee4a91f3eec11982bb5bf7a3c96443","压缩组件校验失败。");
                module=LoadLibraryEx(dll,IntPtr.Zero,0x800);
                Bundle.Require(module!=IntPtr.Zero,"不能加载压缩组件。系统错误 "+Marshal.GetLastWin32Error());
                zip=(Compress)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module,"compress2"),typeof(Compress));
                unzip=(Decompress)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module,"uncompress"),typeof(Decompress));
            }
        }catch{Dispose();throw;}
    }
    public byte[] Inflate(byte[] input,int size) {
        uint n=(uint)size;var output=new byte[size];
        Bundle.Require(unzip(output,ref n,input,(uint)input.Length)==0 && n==size,"无法解压游戏数据块。");
        return output;
    }
    public void Pack(Stream dst,byte[] input,int level,bool deflate) {
        uint n=checked((uint)(input.Length+input.Length/100+128));var output=new byte[n];
        Bundle.Require(zip(output,ref n,input,(uint)input.Length,level)==0,"无法压缩游戏数据块。");
        dst.Write(output,deflate?2:0,(int)n-(deflate?6:0));
    }
    public void Dispose(){
        if(module!=IntPtr.Zero){FreeLibrary(module);module=IntPtr.Zero;}
        try{if(dll!=null)File.Delete(dll);if(dir!=null)Directory.Delete(dir,false);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
internal static class Delta {
    static byte[] Slice(byte[] a,int off,int len){var b=new byte[len];Buffer.BlockCopy(a,off,b,0,len);return b;}
    static void Put(Stream dst,byte[] b){dst.Write(b,0,b.Length);}
    static byte[] ReadBytes(Stream s,int n) {
        var b=new byte[n];int at=0;
        while(at<n){int k=s.Read(b,at,n-at);if(k==0)throw new EndOfStreamException();at+=k;}
        return b;
    }
    static byte[] Diff(BinaryReader r,byte[] original) {
        using(var dst=new MemoryStream()) {
            int n=r.ReadInt32();
            for(int i=0;i<n;i++){
                int offset=r.ReadInt32(),count=r.ReadInt32();
                if(offset<0)Put(dst,ReadBytes(r.BaseStream,count));else dst.Write(original,offset,count);
            }
            return dst.ToArray();
        }
    }
    static void CompressedChunk(Codec codec,BinaryReader r,Stream src,Stream dst,int size,int unpacked) {
        var raw=codec.Inflate(ReadBytes(src,size),unpacked);
        var extra=Diff(r,Slice(raw,r.ReadInt32(),r.ReadInt32()));
        Array.Resize(ref raw,checked(unpacked+extra.Length));
        Buffer.BlockCopy(extra,0,raw,unpacked,extra.Length);
        codec.Pack(dst,raw,2,false);
    }
    static void Rpack(Codec codec,BinaryReader r,Stream src,Stream dst,Action<int> report){
        Put(dst,Diff(r,ReadBytes(src,r.ReadInt32())));
        int n=r.ReadInt32();byte[] buf=new byte[1<<22];
        for(int i=0;i<n;i++) {
            byte mode=r.ReadByte();long off=r.ReadInt64(),size=r.ReadInt64(),unpacked=r.ReadInt64(),target=r.ReadInt64();
            src.Position=off;long start=dst.Position;
            if(mode==0){
                long left=size;
                while(left>0) {
                    int m=src.Read(buf,0,(int)Math.Min(buf.Length,left));
                    if(m==0)throw new EndOfStreamException();
                    dst.Write(buf,0,m); left-=m;
                    if(left>0 && (size-left)%(1<<26)==0)report((int)(100*src.Position/src.Length));
                }
                Put(dst,Bundle.Blob(r));
            }else if(mode==1)Put(dst,Diff(r,ReadBytes(src,checked((int)size))));
            else if(mode==2){
                CompressedChunk(codec,r,src,dst,checked((int)size),checked((int)unpacked));
                if(unpacked>50000000)GC.Collect();
            }else throw new InvalidDataException("未知数据块。");
            Bundle.Require(dst.Position-start==target,"模型数据块大小不符。");
            report((int)(100*src.Position/src.Length));
        }
    }
    static void Index(BinaryReader r,Stream src,Stream dst) {
        var raw=Bundle.ReadAll(src);Put(dst,Diff(r,Slice(raw,0,784)));dst.Write(raw,784,raw.Length-784);
        for(int i=0;i<2;i++)Put(dst,Diff(r,Slice(raw,r.ReadInt32(),r.ReadInt32())));
    }
    static byte[] Member(ZipArchive z,string path) {
        var e=z.GetEntry(path);Bundle.Require(e!=null,"游戏文件缺少 "+path);
        using(var s=e.Open())return Bundle.ReadAll(s);
    }
    static void Pak(Codec codec,BinaryReader r,Stream src,Stream dst,string data0) {
        using(var source=new ZipArchive(src,ZipArchiveMode.Read,true))
        using(var original=ZipFile.OpenRead(data0)){
            int n=r.ReadInt32();
            for(int i=0;i<n;i++) {
                Put(dst,Bundle.Blob(r));string path=Bundle.Field(r);int mode=r.ReadByte();
                byte[] b=Member(mode>=2?original:source,path);
                if(mode==3)b=Diff(r,b);
                else if(mode==1) {
                    byte[] v=Bundle.Blob(r);int len=b.Length;
                    Array.Resize(ref b,len+v.Length-4);
                    Buffer.BlockCopy(v,0,b,4,4);Buffer.BlockCopy(v,4,b,len,v.Length-4);
                }else if(mode==2){
                    int pos=r.ReadInt32();byte[] add=Bundle.Blob(r);int len=b.Length;
                    Array.Resize(ref b,len+add.Length);
                    Buffer.BlockCopy(b,pos,b,pos+add.Length,len-pos);Buffer.BlockCopy(add,0,b,pos,add.Length);
                }
                codec.Pack(dst,b,6,true);
            }
            Put(dst,Bundle.Blob(r));
        }
    }
    public static void Write(Codec codec,int index,string from,string to,string data0,Action<int> report){
        using(var r=Bundle.Reader("delta"+index))
        using(var src=File.OpenRead(from))
        using(var dst=new FileStream(to,FileMode.CreateNew,FileAccess.Write,FileShare.None,1<<20)) {
            if(index<2)Rpack(codec,r,src,dst,report);
            else if(index==2)Index(r,src,dst);
            else if(index==5){
                Put(dst,Diff(r,ReadBytes(src,r.ReadInt32())));
                src.CopyTo(dst,1<<20);
                Put(dst,Bundle.Blob(r));
            }else Pak(codec,r,src,dst,data0);
            Bundle.Require(r.BaseStream.Position==r.BaseStream.Length,"补丁末尾校验失败。");
            dst.Flush(true);
        }
    }
}

