using System;
using System.Text;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public class Status {
    public int Mode=-1;
    public bool Legacy;
    public bool Installed, Clean, CanRestore, CanInstall;
    public string Code="", Message="", Summary="";
    public int Saves=-1;
    internal string[] Digests;internal bool[] IsMod=new bool[9], BackedUp=new bool[9];
}
public static class Steam {
    public static string Root() {
        foreach(string key in new[]{@"HKEY_CURRENT_USER\Software\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam"}) {
            try{
                string s=Registry.GetValue(key,key.StartsWith("HKEY_CURRENT")?"SteamPath":"InstallPath","") as string;
                if(!String.IsNullOrWhiteSpace(s)&&Directory.Exists(s))return Path.GetFullPath(s);
            }catch{}
        }
        return "";
    }
    public static string Game(string steam) {
        if(String.IsNullOrEmpty(steam))return "";
        var paths=new List<string>{steam};
        string vdf=Path.Combine(steam,"steamapps","libraryfolders.vdf");
        try{
            if(File.Exists(vdf))foreach(string line in File.ReadAllLines(vdf)) {
                var m=Regex.Match(line,"^\\s*\"path\"\\s+\"([^\"]+)\"",RegexOptions.IgnoreCase);
                if(m.Success)paths.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
            }
        }catch{}
        foreach(string lib in paths) {
            try{
                string apps=Path.Combine(lib,"steamapps"),file=Path.Combine(apps,"appmanifest_239140.acf");
                string name="Dying Light";
                if(File.Exists(file)){
                    var m=Regex.Match(File.ReadAllText(file),"\"installdir\"\\s+\"([^\"]+)\"",RegexOptions.IgnoreCase);
                    if(m.Success&&Path.GetFileName(m.Groups[1].Value)==m.Groups[1].Value)name=m.Groups[1].Value;
                }
                string g=Path.Combine(apps,"common",name);
                if(File.Exists(Path.Combine(g,"DyingLightGame.exe"))&&Directory.Exists(Path.Combine(g,"DW")))return g;
            }catch{}
        }
        return "";
    }
}
public sealed class Engine {
    public readonly string Game, Backup;
    readonly string dw, original, steam;
    readonly Action<int,string> say;
    readonly Entry[] t=Bundle.Table;
    static void Check(bool ok,string why){Bundle.Require(ok,why);}
    static string Join(string a,string b){return Path.Combine(a,b);}
    static void Safe(string path){
        if(Directory.Exists(path)||File.Exists(path))Check((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"目录或文件是链接，已停止。\r\n"+path);
    }
    public static string Normalize(string path) {
        path=path.Trim().Trim('"').TrimEnd('\\','/');
        Check(path.Length>2 && Path.IsPathRooted(path),"请选择 Dying Light 游戏文件夹。");
        path=Path.GetFullPath(path);
        if(String.Equals(Path.GetFileName(path),"DW",StringComparison.OrdinalIgnoreCase))path=Path.GetDirectoryName(path);
        Check(path!=null&&File.Exists(Join(path,"DyingLightGame.exe"))&&Directory.Exists(Join(path,"DW")),"找不到 DyingLightGame.exe 和 DW 文件夹。请选择《消逝的光芒 1》的安装目录。");
        return path;
    }
    public Engine(string game,string steamPath,Action<int,string> update) {
        Game=Normalize(game);steam=steamPath;say=update??delegate{};
        dw=Join(Game,"DW");Backup=Join(Game,"Salamander_Backup_155");original=Join(Backup,"Original");
        Safe(Game);Safe(dw);Safe(Join(dw,"Data"));Safe(Backup);Safe(original);Safe(Join(original,"Data"));
    }
    string Live(int i){return Join(dw,t[i].FileName);}
    string Saved(int i){return Join(original,t[i].FileName);}
    public static void CheckStopped(){
        var procs=Process.GetProcessesByName("DyingLightGame");
        foreach(var p in procs)p.Dispose();
        Check(procs.Length==0,"游戏仍在运行。请退出游戏后重试。");
    }
    static string Code(string[] hashes){
        var s=Bundle.Hash(Encoding.ASCII.GetBytes(String.Join("",hashes))).Substring(0,12).ToUpperInvariant();
        return s.Substring(0,4)+"-"+s.Substring(4,4)+"-"+s.Substring(8,4);
    }
    // Only the known R5 language and script files changed in R6.
    static bool OldFile(int index,string id) {
        return (index==6 && id=="a331a79f31224339d01f8b2727d39f481680f82b49e180f285cfdc3850f60fb4") ||
            (index==7 && (id=="05df55b03b037a1621ff320c3da5bbb2cfbbe9d939b71efafb82ca52ac4271e5" || id=="981b89453e28e2383e96334b6dc0f0b84038f4f8d73b8600aeacb3e7df0b20a3"));
    }
    public Status Inspect(){return Inspect(0,100);}
    Status Inspect(int start,int length) {
        var state=new Status();var ids=new string[t.Length];var missing=new List<string>();int mods=0;
        for(int i=0;i<t.Length;i++){
            var e=t[i];string file=Live(i);Safe(file);
            say(start+length*i/15,"正在核对  "+Path.GetFileName(file));
            Check(File.Exists(file),"缺少 "+e.FileName+"。请核对游戏目录及语言。");
            long size=new FileInfo(file).Length;
            string issue=e.FileName+" 与适配版本不符。\r\n请先用旧版工具还原 R4 及其调校，再检查游戏版本与其他模组。未覆盖该文件。";
            Check(size==e.OriginalSize||size==e.ModSize||size==e.PreSize||size==e.BasicSize||(i==6 && size==916171)||(i==7 && (size==128578||size==141945)),issue);
            string id=ids[i]=Bundle.HashFile(file);
            if(id==e.Original)continue;
            Check(i>=3,issue);
            if(OldFile(i,id))state.Legacy=true;
            Check(OldFile(i,id)||id==e.Mod || (i==7 && (id==e.Pre || id==e.Basic)),issue);
            mods++;state.IsMod[i]=true;
        }
        for(int i=3;i<t.Length;i++){
            var file=Saved(i);Safe(file);say(start+length*(i+6)/15,"正在检查原件备份  "+Path.GetFileName(file));
            if(File.Exists(file)){
                if(new FileInfo(file).Length==t[i].OriginalSize&&Bundle.HashFile(file)==t[i].Original)state.BackedUp[i]=true;
                else missing.Add(t[i].FileName+" 备份不匹配");
            }else if(state.IsMod[i])missing.Add(t[i].FileName+" 缺少备份");
        }
        state.Digests=ids;state.Code=Code(ids);
        state.Clean=mods==0;
        if(state.Clean)state.Mode=0;
        else if(mods==1 && ids[7]==t[7].Basic)state.Mode=3;
        else if(mods==6 && ids[7]==t[7].Pre)state.Mode=2;
        else if(mods==6 && ids[7]==t[7].Mod)state.Mode=1;
        state.Installed=state.Mode>0;
        state.CanRestore=mods>0 && missing.Count==0;
        state.CanInstall=state.Clean && missing.Count==0;
        state.Summary=state.Clean?"已关闭 · 原版文件匹配":state.Mode==3?"已启用 · 仅基础图纸":state.Mode==2?"已启用 · 武器库和基础图纸":state.Mode==1?"已启用 · 仅武器库":"部分资源已更改";
        state.Message=(state.Installed||state.Clean)?"已核对 9 个文件  ·  对照码 "+state.Code+(state.Installed?"  ·  切换前请先还原":""):"资源混合，请先还原。";
        if(state.Legacy){state.Mode=-1;state.Installed=false;state.Summary="检测到 R5 资源";state.Message="请先还原原版，再启用新版武器库。";}
        if(missing.Count!=0){state.Message=missing[0]+"。请保留现有备份。";state.Summary="原版备份未通过检查";}
        say(start+length,state.Message);
        return state;
    }
    int BackupSaves(){
        if(String.IsNullOrWhiteSpace(steam))return 0;
        var users=Join(steam,"userdata");
        if(!Directory.Exists(users))return 0;
        string dest=Join(Backup,"Saves_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N").Substring(0,6));
        int total=0;
        foreach(string account in Directory.GetDirectories(users)){
            string id=Path.GetFileName(account);
            if(!Regex.IsMatch(id,@"^\d+$"))continue;
            Safe(account);
            string source=account;
            foreach(string dir in new[]{"239140","remote","out"}){source=Join(source,dir);Safe(source);}
            foreach(string part in new[]{"save","profiles"}){
                string folder=Join(source,part);
                if(!Directory.Exists(folder))continue;
                Safe(folder);
                string ext=part=="save"?".sav":".pro";
                foreach(string name in Directory.GetFiles(folder,"*"+ext)) {
                    if(!String.Equals(Path.GetExtension(name),ext,StringComparison.OrdinalIgnoreCase))continue;
                    Safe(name);
                    string copy=Path.Combine(dest,id,"239140","remote","out",part,Path.GetFileName(name));
                    Directory.CreateDirectory(Path.GetDirectoryName(copy));File.Copy(name,copy,false);
                    Check(Bundle.HashFile(name)==Bundle.HashFile(copy),"存档备份校验失败，已停止安装。");
                    if(part=="save")total++;
                }
            }
        }
        return total;
    }
    public Status Change(int mode){
        Check(mode>=0&&mode<=3,"未知选项。");
        CheckStopped();
        using(var gate=new Mutex(false,@"Local\DL1_Salamander_Bundle_v1")){
            bool acquired;
            try{acquired=gate.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
            Check(acquired,"另一个安装器正在工作，请等待完成。");
            try{return Apply(mode);}finally{gate.ReleaseMutex();}
        }
    }
    static void RemoveFile(string file){try{if(File.Exists(file))File.Delete(file);}catch{}}
    static void EmptyDir(string dir){try{if(Directory.Exists(dir))Directory.Delete(dir,false);}catch{}}
    Status Apply(int mode) {
        bool restore=mode==0;
        var before=Inspect(0,18);
        Check(restore?before.CanRestore:before.CanInstall,"无法执行此次操作。"+before.Summary+"。"+before.Message);
        var drive=new DriveInfo(Path.GetPathRoot(Game));
        long needed=512L<<20;
        var todo=new List<int>();
        for(int i=3;i<t.Length;i++){
            if((restore&&!before.IsMod[i]) || (mode==3&&i!=7))continue;
            todo.Add(i);
            needed+=restore?t[i].OriginalSize:(mode==3?t[i].BasicSize:mode==2?t[i].PreSize:t[i].ModSize)+(before.BackedUp[i]?0:t[i].OriginalSize);
        }
        Check(drive.AvailableFreeSpace>=needed,"游戏所在磁盘空间不足。首次启用建议预留 9 GB，还原建议预留 5 GB。");
        Safe(Backup);Directory.CreateDirectory(Backup);
        string stage=Join(Backup,"stage_"+Guid.NewGuid().ToString("N"));
        Check(!Directory.Exists(stage),"暂存目录已存在。");
        Directory.CreateDirectory(stage);
        string[] temp=new string[t.Length],old=new string[t.Length],copies=new string[t.Length];
        var committed=new List<int>();bool keep=false;int saves=-1;
        try{
            if(!restore) {
                say(19,"正在备份本机 Steam 存档");
                saves=BackupSaves();
                Directory.CreateDirectory(Join(original,"Data"));
            }
            using(Codec codec=restore?null:new Codec()){
                for(int j=0;j<todo.Count;j++){
                    int i=todo[j];string leaf=Path.GetFileName(t[i].FileName);
                    temp[i]=Join(stage,i+".new");old[i]=Join(stage,i+".rollback");copies[i]=Join(stage,i+".backup");
                    int k=20+(60*j/todo.Count);
                    if(!restore&&!before.BackedUp[i]){
                        say(k,"正在备份  "+leaf);
                        File.Copy(Live(i),copies[i],false);
                        Check(Bundle.HashFile(copies[i])==t[i].Original,"原文件备份校验失败。");
                        File.Move(copies[i],Saved(i));
                    }
                    say(k+1,(restore?"正在准备还原  ":"正在生成  ")+leaf);
                    if(restore)File.Copy(Saved(i),temp[i],false);
                    else Delta.Write(codec,(i==7&&mode>1)?mode+4:i-3,Saved(i),temp[i],Live(0),p=>say(k+1+Math.Min(9,p*9/100),"正在生成  "+leaf+"   "+p+"%"));
                    say(k+10,"正在核对新文件  "+leaf);
                    Check(Bundle.HashFile(temp[i])==(restore?t[i].Original:mode==3?t[i].Basic:mode==2?t[i].Pre:t[i].Mod),leaf+" 生成后校验失败。原文件未替换。");
                }
            }
            CheckStopped();
            say(81,"正在复核游戏文件");
            for(int i=0;i<t.Length;i++){
                Safe(Live(i));
                Check(Bundle.HashFile(Live(i))==before.Digests[i],"游戏文件在操作期间发生变化。已停止。");
            }
            CheckStopped();
            foreach(var i in todo){
                say(85,"正在替换  "+Path.GetFileName(t[i].FileName));
                File.Replace(temp[i],Live(i),old[i]);committed.Add(i);
            }
            var after=Inspect(87,13);
            Check(after.Mode==mode && (restore||after.CanRestore),"替换后的校验未通过。");
            after.Saves=saves;return after;
        }catch(Exception ex){
            for(int j=committed.Count-1;j>=0;j--){
                int i=committed[j];
                try{
                    File.Replace(old[i],Live(i),null);
                    if(Bundle.HashFile(Live(i))!=before.Digests[i])keep=true;
                }catch{keep=true;}
            }
            foreach(int i in todo)if(old[i]!=null&&File.Exists(old[i]))keep=true;
            if(keep)throw new IOException("未能完全回退。不要启动游戏，请保留备份以及以下文件夹。\r\n"+stage+"\r\n"+ex.Message,ex);
            if(committed.Count>0)throw new IOException("安装器已回退本次替换。\r\n"+ex.Message,ex);
            throw;
        }finally{
            if(!keep){
                foreach(int i in todo){RemoveFile(temp[i]);RemoveFile(old[i]);RemoveFile(copies[i]);}
                EmptyDir(stage);
            }
        }
    }
}
