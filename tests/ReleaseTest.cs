using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

internal static class ReleaseTest {
    static void Assert(bool good,string what){if(!good)throw new Exception(what);}
    static void Reject(Action a){
        try{a();}catch{return;}
        throw new Exception("Invalid input accepted");
    }
    static void Ready(Control c){c.CreateControl();var h=c.Handle;foreach(Control k in c.Controls)Ready(k);}
    [STAThread] static int Main(string[] args){
        try {
            string area=Path.Combine("build","check-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(area);
            var current=Updates.Current;
            var prior=new Version(1,5,9,0);
            var stamp=Updates.Stamp.Parse(File.ReadAllText(@"channel\latest.txt"));
            var zip=File.ReadAllBytes(Path.Combine("channel",Updates.Archive));
            byte[] exe;
            var release=Updates.Validate(zip,stamp,out exe);
            Assert(release.Version==current,"wrong version");
            Assert(Bundle.Hash(exe)==Bundle.HashFile(Path.Combine("build",Updates.EntryName)),"wrong program");
            string dest=Path.Combine(area,"latest.zip");
            string[] from={Path.GetFullPath(area),Path.GetFullPath("channel")};
            Assert(Updates.Check(from,dest,current,x=>{})==current&&!File.Exists(dest),"unexpected update");
            Assert(Updates.Check(from,dest,prior,x=>{})==current,"missing new version");
            Assert(Updates.Materialize(dest,area,current)==null,"bootstrap loop");
            var path=Updates.Materialize(dest,area,prior);
            Assert(Bundle.HashFile(path)==release.Hash,"extracted program changed");
            File.WriteAllText(path,"invalid");
            Assert(Bundle.HashFile(Updates.Materialize(dest,area,prior))==release.Hash,"cache repair failed");
            Reject(delegate{Updates.Save(zip,null,dest,current);});
            Reject(delegate{Updates.Stamp.Parse(stamp.Text.Replace(current.ToString(4),"9.9.9.9"));});
            var corrupt=(byte[])zip.Clone();corrupt[corrupt.Length-11]^=1;
            Reject(delegate{Updates.Save(corrupt,null,dest,prior);});
            corrupt=(byte[])zip.Clone();corrupt[corrupt.Length/2]^=8;
            Reject(delegate{Updates.Save(corrupt,null,dest,prior);});
            Assert(Bundle.Hash(zip)==Bundle.HashFile(dest),"bad update modified current version");
            Assert(!Updates.ValidSource("http://invalid.example/")&&!Updates.ValidSource("https://u:x@example.org/"),"untrusted source");
            Assert(Updates.ValidSource("https://example.org/packages")&&Updates.ValidSource(Path.GetFullPath(area)),"valid mirror rejected");
            Console.WriteLine("PASS signed ZIP, version, mirror fallback, bootstrap, recovery, integrity and downgrade tests");
            if(args.Length>0 && args[0]=="online"){
                var online=Path.Combine(area,"online.zip");
                string[] routes=Updates.Sources("");
                if(args.Length>1&&args[1]=="direct")routes=new[]{routes[0]};
                var v=Updates.Check(routes,online,prior,Console.WriteLine);
                Assert(v==current && Bundle.HashFile(online)==Bundle.Hash(zip),"online upgrade mismatch");
                Console.WriteLine("PASS online update to "+v);
            }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var form=new Setup()){
                Ready(form);
                foreach(Control x in form.Controls){
                    if(x.Text=="可以离线使用")x.Text="已是最新版本";
                    foreach(Control y in x.Controls)if(y is TextBox)y.Text=@"D:\SteamLibrary\steamapps\common\Dying Light";
                }
                form.Display(new Status{Summary="已关闭 · 原版文件匹配",Message="已核对 9 个文件  ·  对照码 A476-4682-95F2",CanInstall=true,Clean=true,Mode=0});
                using(var image=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(image,new Rectangle(0,0,form.Width,form.Height));
                    image.Save(@"build\ui.png");
                }
            }
            Console.WriteLine("PASS desktop UI");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
