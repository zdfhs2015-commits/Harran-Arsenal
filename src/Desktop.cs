using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed partial class Setup {
    readonly Options options=Options.Load();
    static string VersionText {get{return Updates.Current.ToString(3);}}
    Label stamp,updateInfo;
    Button updateButton,settingsButton;
    bool downloading,restart;
    public static bool CacheFailed;
    void SavePreferences(){
        try{options.Save();}catch{updateInfo.Text="未能保存设置，请检查用户目录权限。";}
    }
    void Preview(){
        try{
            string file=Path.Combine(Updates.Root,"preview","guide-"+VersionText+".html");
            using(var content=Assembly.GetExecutingAssembly().GetManifestResourceStream("Media"))
            using(var unpack=new GZipStream(content,CompressionMode.Decompress))
                Updates.Store(file,Bundle.ReadAll(unpack));
            Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"无法打开预览");}
    }
    void Settings(){
        using(var d=new Form{StartPosition=FormStartPosition.CenterParent,Icon=Icon,FormBorderStyle=FormBorderStyle.FixedDialog,
             Text="更新设置",BackColor=ink,ForeColor=bright,ClientSize=new Size(U(566),U(370)),MaximizeBox=false,MinimizeBox=false}){
            var auto=new CheckBox{Text="启动时自动检查并下载新版",Checked=options.Auto,Font=Type(15,true),Bounds=R(24,19,518,34)};
            var hint=new Label{Text="新版在下次启动时生效。不会自动改动游戏文件。\r\n默认使用 GitHub。可另填 HTTPS 目录或本地同步文件夹。",Bounds=R(23,62,530,59),Font=Type(14),ForeColor=muted};
            var label=new Label{Text="备用更新源（可留空）",Bounds=R(23,131,510,25),Font=Type(14,true)};
            var mirror=new TextBox{Text=options.Mirror,Font=Type(14),Bounds=R(25,163,426,32),BackColor=card,ForeColor=bright,BorderStyle=BorderStyle.FixedSingle};
            var tip=new Label{Text="目录里需包含发布者提供的 latest.txt 和 Harran-Arsenal.zip。\r\n无法联网时，直接导入未重新压缩的正式 ZIP。",Bounds=R(23,212,520,63),Font=Type(13),ForeColor=muted};
            d.Controls.AddRange(new Control[]{auto,hint,label,mirror,tip});
            var pick=DialogButton(d,"文件夹",462,158,80);
            pick.Click+=delegate{using(var dlg=new FolderBrowserDialog{ShowNewFolderButton=false})if(dlg.ShowDialog(d)==DialogResult.OK)mirror.Text=dlg.SelectedPath;};
            var offline=DialogButton(d,"导入本地 ZIP",24,302,145);
            var cancel=DialogButton(d,"取消",320,302,94);
            var save=DialogButton(d,"保存设置",423,302,119);
            save.BackColor=orange;save.ForeColor=ink;
            d.CancelButton=cancel;d.AcceptButton=save;cancel.DialogResult=DialogResult.Cancel;
            string file=null;
            offline.Click+=delegate{
                using(var pickFile=new OpenFileDialog{Filter="武器库更新包|*.zip",CheckFileExists=true}){
                    if(pickFile.ShowDialog(d)==DialogResult.OK){file=pickFile.FileName;d.DialogResult=DialogResult.Retry;}
                }
            };
            save.Click+=delegate{
                var value=mirror.Text.Trim().Trim('"');
                if(!Updates.ValidSource(value)){MessageBox.Show(d,"请填 HTTPS 目录或本地文件夹。不要填写账号密码或查询参数。");return;}
                options.Mirror=value;options.Auto=auto.Checked;SavePreferences();d.DialogResult=DialogResult.OK;
            };
            DialogResult result=d.ShowDialog(this);
            if(result==DialogResult.Retry && file!=null)CheckVersion(file);
            else if(result==DialogResult.OK && !restart){
                if(options.Auto)CheckVersion();else updateInfo.Text="已关闭自动检查，可手动检查或导入 ZIP。";
            }
        }
    }
    Button DialogButton(Form d,string text,int x,int y,int w){
        var b=new Button{Text=text,Font=Type(14,true),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
            Bounds=R(x,y,w,37),BackColor=Color.FromArgb(49,58,68),ForeColor=bright};
        b.FlatAppearance.BorderSize=0;d.Controls.Add(b);return b;
    }
    async void CheckVersion(string file=null){
        if(downloading)return;
        if(restart && file==null){
            if(busy){updateInfo.Text="请等游戏文件操作完成后再重启软件。";return;}
            try{if(Updates.StartLatest()){Close();return;}}catch{}
            restart=false;updateButton.Text="检查更新";
        }
        downloading=true;updateButton.Enabled=settingsButton.Enabled=false;
        updateInfo.Text=file==null?"正在检查更新…":"正在验证本地签名…";
        try{
            string mirror=options.Mirror;
            IProgress<string> step=new Progress<string>(delegate(string message){if(!IsDisposed)updateInfo.Text=message;});
            var v=await Task.Run(delegate{
                if(file!=null)return Updates.Save(Updates.Local(file,Updates.Limit),null,Updates.Cache,Updates.Current);
                return Updates.Check(Updates.Sources(mirror),Updates.Cache,Updates.Current,step.Report);
            });
            if(IsDisposed)return;
            if(v>Updates.Current){
                stamp.Text="v"+VersionText+"  →  "+v.ToString(3);
                restart=true;updateButton.Text="重启更新";
                updateInfo.Text="新版已校验，下次启动自动生效。";
            }else updateInfo.Text=CacheFailed?"缓存不可用，已回到本地版。可重新导入更新。":"已是最新版本";
        }catch(Exception ex){
            if(!IsDisposed)updateInfo.Text=ex is IOException?ex.Message:"未能验证更新包，当前版本未变。";
        }finally{
            downloading=false;
            if(!IsDisposed)updateButton.Enabled=settingsButton.Enabled=true;
        }
    }
}
