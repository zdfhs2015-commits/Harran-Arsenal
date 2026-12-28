using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
[assembly: AssemblyTitle("哈兰武器库 · 武器开关")]
[assembly: AssemblyProduct("Harran Arsenal for Dying Light 1")]
[assembly: AssemblyDescription("Dying Light 1.55.0 | Chinese | Mod installer and restore tool")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

public sealed partial class Setup : Form {
    sealed class PlanBox : CheckBox {
        protected override void OnPaint(PaintEventArgs e){
            if(Enabled){base.OnPaint(e);return;}
            e.Graphics.Clear(BackColor);
            var state=Checked?System.Windows.Forms.VisualStyles.CheckBoxState.CheckedDisabled:System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled;
            Size size=CheckBoxRenderer.GetGlyphSize(e.Graphics,state);
            CheckBoxRenderer.DrawCheckBox(e.Graphics,new Point(0,(Height-size.Height)/2),state);
            var text=new Rectangle(size.Width+8,0,Width-size.Width-8,Height);
            TextRenderer.DrawText(e.Graphics,Text,Font,text,Color.FromArgb(165,179,190),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
        }
    }
    sealed class SetupButton : Button {
        protected override void OnPaint(PaintEventArgs e) {
            if(Enabled){base.OnPaint(e);return;}
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Color.FromArgb(150,161,173),
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
        }
    }
    readonly Color ink=Color.FromArgb(19,23,28),card=Color.FromArgb(31,37,44),muted=Color.FromArgb(173,186,198),
                   bright=Color.FromArgb(244,246,249),orange=Color.FromArgb(255,136,79),mint=Color.FromArgb(128,220,192);
    float scale;
    TextBox path;
    Label summary,info,percent;
    Panel bar;
    Button browse,verify,install,restore,help,basic;
    CheckBox plans;
    Image hero;
    bool busy;
    string steam;
    int U(float n){return (int)Math.Round(n*scale);}
    Rectangle R(float x,float y,float w,float h){return new Rectangle(U(x),U(y),U(w),U(h));}
    Font Type(float size,bool bold=false,string family="Microsoft YaHei UI"){
        return new Font(family,Math.Max(10,size*scale),bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    Label Caption(string text,int x,int y,int w,int h,Color color,float size,bool bold=false) {
        var c=new Label{Text=text,Bounds=R(x,y,w,h),AutoSize=false,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,
            ForeColor=color,Font=Type(size,bold),BackColor=ink,UseMnemonic=false};
        Controls.Add(c);return c;
    }
    Button ActionButton(string text,int x,int y,int w,int h,bool main,EventHandler onClick) {
        var b=new SetupButton{Text=text,Bounds=R(x,y,w,h),Font=Type(14,true),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderSize=0;
        EventHandler theme=delegate{
            b.BackColor=b.Enabled?(main?orange:Color.FromArgb(49,58,68)):Color.FromArgb(39,45,53);
            b.ForeColor=main&&b.Enabled?ink:bright;
            b.FlatAppearance.MouseOverBackColor=main?Color.FromArgb(255,163,109):Color.FromArgb(66,77,88);
            b.FlatAppearance.MouseDownBackColor=main?Color.FromArgb(218,113,64):Color.FromArgb(57,67,78);
        };b.EnabledChanged+=theme;theme(null,null);
        b.Click+=onClick;Controls.Add(b);return b;
    }
    public Setup() {
        AutoScaleMode=AutoScaleMode.None;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
        var screen=Screen.PrimaryScreen.WorkingArea;
        scale=Math.Min(scale,Math.Min((screen.Width-30)/724f,(screen.Height-64)/634f));
        scale=Math.Max(.75f,scale);
        BackColor=ink;ForeColor=bright;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        ClientSize=new Size(U(724),U(634));StartPosition=FormStartPosition.CenterScreen;DoubleBuffered=true;
        Text="哈兰武器库  /  消逝的光芒 1     ·     桌面版 "+VersionText;
        Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        using(var ms=new MemoryStream(Bundle.Get("preview")))using(var img=Image.FromStream(ms))hero=new Bitmap(img);
        Caption("游戏安装目录",30,166,460,24,bright,14,true);
        var holder=new Panel{Bounds=R(30,196,562,39),BackColor=card};
        path=new TextBox{BorderStyle=BorderStyle.None,BackColor=card,ForeColor=bright,Bounds=R(11,9,538,25),Font=Type(14),AccessibleName="游戏安装目录"};
        holder.Controls.Add(path);Controls.Add(holder);
        browse=ActionButton("浏览…",602,196,92,39,false,delegate{Pick();});
        summary=Caption("等待检查",30,253,530,31,bright,19,true);
        percent=Caption("",585,254,109,29,muted,14);percent.TextAlign=ContentAlignment.MiddleRight;
        var track=new Panel{Bounds=R(30,296,664,5),BackColor=Color.FromArgb(48,57,66)};
        bar=new Panel{Bounds=R(0,0,0,5),BackColor=orange};track.Controls.Add(bar);Controls.Add(track);
        info=Caption("请选择包含 DyingLightGame.exe 的文件夹。",30,305,664,33,muted,14);
        plans=new PlanBox{Text="启用武器库时同时补齐 9 张基础图纸（影响所有存档）",Bounds=R(30,342,656,30),Checked=false,ForeColor=bright,BackColor=ink,Font=Type(14)};
        Controls.Add(plans);
        verify=ActionButton("检查文件",30,393,112,45,false,delegate{Run(0);});
        restore=ActionButton("还原原版",152,393,124,45,false,delegate{Run(2);});
        basic=ActionButton("仅补 9 张图纸",286,393,158,45,false,delegate{Run(3);});
        install=ActionButton("启用武器库",454,393,240,45,true,delegate{Run(1);});
        help=ActionButton("使用说明",590,472,104,37,false,delegate{Guide();});
        ActionButton("模型和试听",462,472,118,37,false,delegate{Preview();});
        Caption("右键功能已集成    /    默认启用",30,463,423,26,bright,14,true);
        Caption("电锯左键连锯、右键横扫。海皇右键遥爆。",30,490,423,26,muted,13);
        Caption("软件更新",30,548,120,24,bright,14,true);
        updateInfo=Caption("可以离线使用",30,575,405,26,muted,13);
        updateButton=ActionButton("检查更新",462,555,118,38,false,delegate{CheckVersion();});
        settingsButton=ActionButton("更新设置",590,555,104,38,false,delegate{Settings();});
        stamp=Caption("v"+VersionText,113,548,244,24,mint,14,true);
        steam=Steam.Root();
        string local=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        path.Text=File.Exists(Path.Combine(local,"DyingLightGame.exe"))?local:options.Game!=""?options.Game:Steam.Game(steam);
        plans.Checked=options.Plans;
        plans.CheckedChanged+=delegate{if(plans.Enabled&&!busy){options.Plans=plans.Checked;SavePreferences();}};
        path.TextChanged+=delegate{if(!busy)ResetStatus();};
        path.KeyDown+=delegate(object sender,KeyEventArgs e){if(!busy&&e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Run(0);}};
        ResetStatus();path.SelectionStart=path.Text.Length;
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;System.Media.SystemSounds.Beep.Play();}};
        Shown+=delegate{if(path.Text.Length>0)Run(0);if(options.Auto)CheckVersion();};
        FormClosed+=delegate{hero.Dispose();};
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);if(hero==null)return;
        var g=e.Graphics;var r=R(0,0,724,151);
        using(var grad=new LinearGradientBrush(r,Color.FromArgb(31,37,44),Color.FromArgb(65,47,43),4f))g.FillRectangle(grad,r);
        using(var p=new Pen(Color.FromArgb(13,255,225,210),1))for(int i=350;i<850;i+=35)g.DrawLine(p,U(i),0,U(i-90),U(150));
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(hero,R(316,2,390,150));
        using(var b=new SolidBrush(orange))g.FillRectangle(b,R(0,0,724,3));
        using(var b=new SolidBrush(card)){g.FillRectangle(b,R(30,450,664,1));g.FillRectangle(b,R(30,530,664,1));}
        var opt=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix;
        using(var f=Type(15,true,"Consolas"))TextRenderer.DrawText(g,"HARRAN ARSENAL  /  "+VersionText,f,R(30,17,319,28),orange,opt);
        using(var f=Type(36,true))TextRenderer.DrawText(g,"哈兰武器库",f,R(28,41,280,56),bright,opt);
        using(var f=Type(14))TextRenderer.DrawText(g,"Steam 简体中文  ·  1.55.0  ·  测试版",f,R(30,102,326,27),Color.FromArgb(206,211,218),opt);
    }
    void ResetStatus(){
        install.Text="启用武器库";install.Enabled=false;restore.Enabled=basic.Enabled=plans.Enabled=false;summary.Text="等待检查";summary.ForeColor=bright;
        info.Text=path.Text.Length==0?"请选择包含 DyingLightGame.exe 的文件夹。":"点击「检查文件」核对本机版本。";
        percent.Text="";bar.Width=0;bar.BackColor=orange;
    }
    void Pick(){
        using(var d=new FolderBrowserDialog{Description="请选择包含 DyingLightGame.exe 的游戏文件夹。",ShowNewFolderButton=false}){
            if(Directory.Exists(path.Text))d.SelectedPath=path.Text;
            if(d.ShowDialog(this)==DialogResult.OK){path.Text=d.SelectedPath;Run(0);}
        }
    }
    void Guide(){
        string content;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Guide"))
        using(var reader=new StreamReader(stream,Encoding.UTF8))content=reader.ReadToEnd();
        content+="\r\n\r\nzlib 1.3.1\r\n"+Encoding.UTF8.GetString(Bundle.Get("license"));
        using(var dlg=new Form{Text="使用说明和许可",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(U(685),U(475)),BackColor=ink,MinimizeBox=false,Icon=Icon,Padding=new Padding(U(16))}){
            var box=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None,ReadOnly=true,WordWrap=true,Dock=DockStyle.Fill,BackColor=ink,ForeColor=bright,Font=Type(14)};
            box.Text=content.Replace("\r\n","\n").Replace("\n","\r\n");dlg.Controls.Add(box);
            dlg.Shown+=delegate{box.Select(0,0);};dlg.ShowDialog(this);
        }
    }
    void Report(int p,string text) {
        if(InvokeRequired){BeginInvoke(new Action<int,string>(Report),p,text);return;}
        bar.Width=U(664*Math.Max(0,Math.Min(100,p))/100f);
        percent.Text=p+"%";info.Text=text;
    }
    public void Display(Status state){
        summary.Text=state.Summary;
        bool good=(state.Installed&&state.CanRestore)||state.CanInstall;
        install.Text=state.Mode==1||state.Mode==2?"武器库已启用":"启用武器库";
        if(state.Mode==1||state.Mode==2)plans.Checked=state.Mode==2;else plans.Checked=options.Plans;
        plans.Enabled=basic.Enabled=state.CanInstall;
        summary.ForeColor=good?mint:orange;bar.BackColor=summary.ForeColor;
        Report(100,state.Message);install.Enabled=state.CanInstall;restore.Enabled=state.CanRestore;
    }
    async void Run(int action){
        if(busy)return;
        string folder=path.Text;
        int mode=action==3?3:action==2?0:plans.Checked?2:1;
        if(action>0) {
            var running=System.Diagnostics.Process.GetProcessesByName("Harran-Arsenal-1.5");
            foreach(var proc in running)proc.Dispose();
            if(running.Length>0){MessageBox.Show(this,"请先退出旧版武器库和右键辅助，再重试。","旧版程序正在运行",MessageBoxButtons.OK,MessageBoxIcon.Information);return;}
            string q=mode==0?"还原本工具替换的游戏资源。存档和备份会保留。":mode==3?"只修改 Data3.pak，提供九张基础图纸。不改模型、音效或按键。":"启用单人武器库，会替换 6 个游戏资源文件。首次启用建议预留 9 GB。电锯左键锯切、右键横扫，海皇右键遥爆。右键会同时触发其他已布置的遥控炸弹，请留意。";
            if(mode>=2)q+="\r\n\r\n医疗包、开锁器、爆竹、流星镖、燃烧瓶和四种强化剂会设为初始拥有，所有存档都受影响，可能提前解锁。还原资源不会撤销游戏已保存的进度。";
            if(mode!=0)q+="\r\n\r\n启用前会备份找到的 Steam 本地存档。请先退出游戏和旧版辅助程序。";
            if(MessageBox.Show(this,q+"\r\n\r\n"+folder+"\r\n\r\n是否继续？","哈兰武器库",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        }
        busy=true;path.ReadOnly=true;verify.Enabled=browse.Enabled=false;ResetStatus();
        summary.Text=action==0?"检查游戏文件":action==1?"正在启用武器库":action==3?"正在准备基础图纸":"正在还原游戏文件";
        Report(0,"正在准备，请不要关闭窗口。");
        try{
            var state=await Task.Run(delegate{
                var engine=new Engine(folder,steam,Report);
                return action==0?engine.Inspect():engine.Change(mode);
            });
            Display(state);
            options.Game=Engine.Normalize(folder);SavePreferences();
            if(action>0){
                string note=action==2?"原版资源文件已还原。游戏存档和备份已保留。对照码为 "+state.Code+"。":state.Summary+"。对照码 "+state.Code+"。\r\n\r\n"+(state.Saves>0?"已备份 "+state.Saves+" 个本地存档。":"未找到 Steam 本地存档。测试前请先确认已有存档备份。");
                MessageBox.Show(this,note,"哈兰武器库",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
        }catch(Exception ex) {
            string text=ex.GetBaseException() is UnauthorizedAccessException && !ex.Message.Contains("回退")?"目录访问受限。请检查游戏目录和写入权限。\r\n"+ex.Message:ex.Message;
            summary.Text=action==0?"文件未通过检查":"操作未完成";summary.ForeColor=orange;
            percent.Text="";bar.Width=0;info.Text=text.Split('\r','\n')[0];
            MessageBox.Show(this,text,"哈兰武器库",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{path.ReadOnly=false;verify.Enabled=browse.Enabled=true;busy=false;}
    }
}
static class Program {
    [STAThread] public static void Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        try{
            try{if(Updates.StartLatest())return;}catch(Exception){Setup.CacheFailed=true;}
            Application.Run(new Setup());
        }catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message,"哈兰武器库",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    }
}
