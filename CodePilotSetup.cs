using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

class CodePilotSetup : Form {
    readonly Color dark=Color.FromArgb(25,27,51), purple=Color.FromArgb(99,78,211), ink=Color.FromArgb(32,36,58), muted=Color.FromArgb(103,110,135);
    readonly JavaScriptSerializer json=new JavaScriptSerializer { MaxJsonLength=4000000 };
    Panel content, rail;
    Label heading, description, detail;
    ProgressBar progress;
    Button next, cancel;
    CheckBox desktop;
    string packagedKey="";
    bool busy, finished, cancelled;
    string installDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodePilotStudio");
    string InstalledApp { get { return Path.Combine(installDir,"current","CodePilot.exe"); } }

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct FileInfoTrust { public uint cbStruct; public string filePath; public IntPtr hFile; public IntPtr knownSubject; }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct TrustData {
        public uint cbStruct; public IntPtr policy; public IntPtr sip; public uint ui; public uint revocation;
        public uint choice; public IntPtr file; public uint stateAction; public IntPtr stateData; public string url;
        public uint flags; public uint context; public IntPtr settings;
    }
    [DllImport("wintrust.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
    static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);
    static void CheckPublisher(string path,bool microsoft=false) {
        var file=new FileInfoTrust { cbStruct=(uint)Marshal.SizeOf(typeof(FileInfoTrust)), filePath=path };
        IntPtr ptr=Marshal.AllocHGlobal(Marshal.SizeOf(file));
        try {
            Marshal.StructureToPtr(file,ptr,false);
            var data=new TrustData { cbStruct=(uint)Marshal.SizeOf(typeof(TrustData)), ui=2, choice=1, file=ptr };
            Guid action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            if(WinVerifyTrust(new IntPtr(-1),ref action,ref data)!=0) throw new Exception("De handtekening van de installer kon niet worden bevestigd.");
            using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(path))) {
                string publisher=microsoft?@"(^|,\s*)O=Microsoft Corporation(,|$)":@"(^|,\s*)O=Ollama Inc\.(,|$)";
                if(!Regex.IsMatch(cert.Subject,publisher)) throw new Exception("De uitgever van de installer is onverwacht.");
            }
        } finally { Marshal.DestroyStructure(ptr,typeof(FileInfoTrust)); Marshal.FreeHGlobal(ptr); }
    }
    Label LabelAt(string text,float size,Color color,FontStyle style,int x,int y) {
        var l=new Label { Text=text, Font=new Font("Segoe UI",size,style), ForeColor=color, AutoSize=true, Location=new Point(x,y) };
        return l;
    }
    Button ButtonAt(string text,bool primary) {
        var b=new Button { Text=text, FlatStyle=FlatStyle.Flat, BackColor=primary?purple:Color.White,
            ForeColor=primary?Color.White:ink, Font=new Font("Segoe UI",10,FontStyle.Bold), Size=new Size(130,38), Cursor=Cursors.Hand };
        b.FlatAppearance.BorderColor=primary?purple:Color.FromArgb(218,222,235); return b;
    }
    public CodePilotSetup() {
        packagedKey=PublicProjectConfig.ReadInstaller(Application.ExecutablePath);
        Text="CodePilot Studio installeren"; Size=new Size(790,480); MinimumSize=Size; MaximumSize=Size;
        StartPosition=FormStartPosition.CenterScreen; FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        BackColor=Color.FromArgb(247,248,252); Font=new Font("Segoe UI",10);
        rail=new Panel { Dock=DockStyle.Left, Width=205, BackColor=dark };
        Controls.Add(rail);
        rail.Controls.Add(LabelAt("◈",36,Color.FromArgb(166,145,255),FontStyle.Bold,20,20));
        rail.Controls.Add(LabelAt("CodePilot",19,Color.White,FontStyle.Bold,21,88));
        rail.Controls.Add(LabelAt("S T U D I O",9,Color.FromArgb(166,169,200),FontStyle.Bold,23,124));
        rail.Controls.Add(LabelAt("INSTALLATIE",8,Color.FromArgb(166,169,200),FontStyle.Bold,23,195));
        rail.Controls.Add(LabelAt("01   Welkom\r\n\r\n02   Installeren\r\n\r\n03   Gereed",10,Color.FromArgb(220,218,250),FontStyle.Regular,23,224));
        content=new Panel { Dock=DockStyle.Fill, BackColor=Color.FromArgb(247,248,252) };
        Controls.Add(content); content.BringToFront();
        heading=LabelAt("Welkom bij CodePilot",23,ink,FontStyle.Bold,28,26); content.Controls.Add(heading);
        description=LabelAt("Installeer CodePilot met je online codekennisbank.",10,muted,FontStyle.Regular,30,77); content.Controls.Add(description);
        desktop=new CheckBox { Text="Snelkoppeling op het bureaublad maken", Checked=true, AutoSize=true, Location=new Point(30,125) };
        content.Controls.Add(desktop);
        var note=LabelAt(packagedKey.Length>0
            ? "Gedeelde Supabase-instelling inbegrepen.\r\nCodePilot verbindt automatisch na installatie."
            : "Voor een gedeelde versie vul je de Publishable key in.\r\nMaak daarna een installer voor alle gebruikers.",10,muted,FontStyle.Regular,30,170);
        note.Name="note"; content.Controls.Add(note);
        var share=ButtonAt("Gedeelde installer maken…",false);
        share.Size=new Size(220,36); share.Location=new Point(30,228); share.Name="share";
        content.Controls.Add(share);
        share.Click+=delegate { MakeSharedInstaller(); };
        detail=LabelAt("",10,muted,FontStyle.Regular,30,215); detail.Visible=false; content.Controls.Add(detail);
        progress=new ProgressBar { Location=new Point(30,252), Size=new Size(510,15), Visible=false }; content.Controls.Add(progress);
        next=ButtonAt("Installeren",true); next.Location=new Point(410,350); content.Controls.Add(next);
        AcceptButton=next;
        cancel=ButtonAt("Annuleren",false); cancel.Location=new Point(270,350); content.Controls.Add(cancel);
        next.Click += async delegate {
            if(finished) { try { Process.Start(InstalledApp); } catch(Exception ex) { MessageBox.Show(ex.Message); } Close(); return; }
            if(!busy) await Install();
        };
        cancel.Click += delegate {
            if(busy) { cancelled=true; cancel.Enabled=false; detail.Text="Annuleren na de huidige stap…"; }
            else Close();
        };
        FormClosing += delegate(object sender,FormClosingEventArgs e) { if(busy) { e.Cancel=true; cancelled=true; cancel.Enabled=false; } };
    }
    void MakeSharedInstaller() {
        using(var dialog=new Form { Text="Gedeelde CodePilot-installer",Size=new Size(550,250),
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false,MinimizeBox=false,Font=new Font("Segoe UI",10) }) {
            var label=LabelAt("Supabase Publishable key",10,ink,FontStyle.Bold,20,18);
            dialog.Controls.Add(label);
            var key=new TextBox { Location=new Point(22,51),Width=485,Text=packagedKey };
            dialog.Controls.Add(key);
            dialog.Controls.Add(LabelAt("Deze openbare instelling wordt opgenomen in de gedeelde installer.",9,muted,FontStyle.Regular,22,88));
            var save=ButtonAt("Opslaan…",true); save.Location=new Point(377,137);
            dialog.Controls.Add(save); dialog.AcceptButton=save;
            save.Click+=delegate {
                string value=key.Text.Trim();
                if(!PublicProjectConfig.IsPublishable(value)) {
                    MessageBox.Show(dialog,"Vul een Publishable key in die begint met sb_publishable_.","CodePilot");
                    return;
                }
                using(var file=new SaveFileDialog { Filter="Windows-installer (*.exe)|*.exe",
                    FileName="CodePilot-Gedeelde-Installer.exe",OverwritePrompt=true }) {
                    if(file.ShowDialog(dialog)!=DialogResult.OK) return;
                    try {
                        PublicProjectConfig.MakeInstaller(Application.ExecutablePath,file.FileName,value);
                        packagedKey=value;
                        MessageBox.Show(dialog,"De gedeelde installer is opgeslagen. Deel dit bestand met je gebruikers.","CodePilot");
                        dialog.Close();
                    } catch(Exception ex) { MessageBox.Show(dialog,ex.Message,"CodePilot"); }
                }
            };
            dialog.ShowDialog(this);
        }
    }
    void Report(string text,int percent) {
        if(IsDisposed) return;
        BeginInvoke((Action)delegate { detail.Text=text; progress.Value=Math.Max(0,Math.Min(100,percent)); });
    }
    void CancelCheck() { if(cancelled) throw new OperationCanceledException(); }
    bool WebViewInstalled() {
        const string key=@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        foreach(var hive in new RegistryHive[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine}) {
            foreach(var view in new RegistryView[]{RegistryView.Registry32,RegistryView.Registry64}) {
                try {
                    using(var root=RegistryKey.OpenBaseKey(hive,view))
                    using(var sub=root.OpenSubKey(key)) {
                        Version version;
                        if(sub!=null && Version.TryParse(Convert.ToString(sub.GetValue("pv")),out version) && version>new Version(0,0)) return true;
                    }
                } catch { }
            }
        }
        return false;
    }
    void InstallWebView() {
        if(WebViewInstalled()) return;
        Report("Windows-webcomponent downloaden…",1);
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        string file=Path.Combine(Path.GetTempPath(),"CodePilot-WebView-"+Guid.NewGuid().ToString("N")+".exe");
        try {
            using(var client=new WebClient()) client.DownloadFile("https://go.microsoft.com/fwlink/p/?LinkId=2124703",file);
            CancelCheck(); CheckPublisher(file,true);
            Report("Windows-webcomponent installeren…",2);
            using(var p=Process.Start(new ProcessStartInfo(file,"/silent /install") { UseShellExecute=true })) {
                p.WaitForExit(); if(p.ExitCode!=0) throw new Exception("WebView2-installatie mislukt ("+p.ExitCode+").");
            }
            if(!WebViewInstalled()) throw new Exception("WebView2 is nog niet beschikbaar. Probeer opnieuw.");
        } finally { try { if(File.Exists(file)) File.Delete(file); } catch { } }
    }
    void ExtractApplication(string directory) {
        Directory.CreateDirectory(directory);
        foreach(string name in new string[]{"CodePilot.exe","Velopack.dll","Newtonsoft.Json.dll"}) {
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using(var dest=File.Create(Path.Combine(directory,name))) src.CopyTo(dest);
        }
    }
    void InstallApp(bool shortcut) {
        Report("CodePilot installeren…",94);
        string key=packagedKey.Length>0 ? packagedKey : PublicProjectConfig.ReadForApp();
        if(key.Length>0) PublicProjectConfig.WriteInstalled(PublicProjectConfig.UserDirectory,key);
        string temporary=Path.Combine(Path.GetTempPath(),"CodePilot-Setup-"+Guid.NewGuid().ToString("N")+".exe");
        try {
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("CodePilot-vpk-Setup.exe"))
            using(var dest=File.Create(temporary)) src.CopyTo(dest);
            using(var process=Process.Start(new ProcessStartInfo(temporary,"--silent") { UseShellExecute=true })) {
                process.WaitForExit();
                if(process.ExitCode!=0) throw new Exception("CodePilot-installatie mislukt ("+process.ExitCode+").");
            }
            if(!File.Exists(InstalledApp)) throw new Exception("De geïnstalleerde app werd niet gevonden.");
            if(shortcut) MakeShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"CodePilot Studio.lnk"));
        } finally { try { if(File.Exists(temporary)) File.Delete(temporary); } catch { } }
    }
    void CheckAppClosed() {
        string app=InstalledApp;
        if(!File.Exists(app)) return;
        try { using(var file=File.Open(app,FileMode.Open,FileAccess.Read,FileShare.None)) { } }
        catch(IOException) { throw new Exception("Sluit CodePilot Studio en probeer opnieuw."); }
    }
    void MakeShortcut(string path) {
        Type type=Type.GetTypeFromProgID("WScript.Shell");
        object shell=Activator.CreateInstance(type);
        object link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
        Type lt=link.GetType();
        lt.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{InstalledApp});
        lt.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(InstalledApp)});
        lt.InvokeMember("Description",BindingFlags.SetProperty,null,link,new object[]{"CodePilot Studio"});
        lt.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
        Marshal.ReleaseComObject(link); Marshal.ReleaseComObject(shell);
    }
    async Task Install() {
        busy=true; cancelled=false;
        bool shortcut=desktop.Checked;
        heading.Text="Installatie bezig"; description.Text="Houd dit venster open tijdens de installatie.";
        desktop.Visible=false; content.Controls["note"].Visible=false; content.Controls["share"].Visible=false;
        detail.Visible=true; progress.Visible=true; next.Enabled=false;
        try {
            await Task.Run(delegate {
                CheckAppClosed(); InstallWebView(); CancelCheck(); InstallApp(shortcut);
            });
            finished=true; heading.Text="Installatie voltooid"; description.Text="CodePilot Studio staat klaar voor gebruik.";
            detail.Text="De snelkoppeling staat in het Startmenu."; progress.Value=100;
            next.Text="CodePilot openen"; next.Enabled=true; cancel.Text="Sluiten";
        } catch(Exception ex) {
            heading.Text="Installatie onderbroken"; description.Text="Je kunt de installatie opnieuw proberen.";
            detail.Text=ex is OperationCanceledException?"De installatie is geannuleerd.":ex.GetBaseException().Message;
            next.Text="Opnieuw"; next.Enabled=true; cancel.Text="Sluiten";
        } finally { busy=false; cancel.Enabled=true; }
    }
    [STAThread]
    static void Main(string[] args) {
        if(args.Length==2 && args[0]=="--self-test") {
            try {
                using(var form=new CodePilotSetup())
                using(var app=Assembly.GetExecutingAssembly().GetManifestResourceStream("CodePilot.exe")) {
                    if(app==null || app.Length<1000) throw new Exception("App ontbreekt.");
                    using(var installer=Assembly.GetExecutingAssembly().GetManifestResourceStream("CodePilot-vpk-Setup.exe"))
                        if(installer==null || installer.Length<1000) throw new Exception("Update-installer ontbreekt.");
                    if(form.detail==null || form.progress==null) throw new Exception("Installatiewizard onvolledig.");
                    string folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1])),"setup-payload-test-"+Guid.NewGuid().ToString("N"));
                    form.ExtractApplication(folder);
                    string configured=Path.Combine(folder,"configured-installer.exe");
                    string sample="sb_publishable_test1234567890";
                    PublicProjectConfig.MakeInstaller(Application.ExecutablePath,configured,sample);
                    if(PublicProjectConfig.ReadInstaller(configured)!=sample) throw new Exception("Gedeelde installer kon niet worden gemaakt.");
                    string testData=Path.Combine(folder,"test-data");
                    var start=new ProcessStartInfo(Path.Combine(folder,"CodePilot.exe"),"--self-test \""+testData+"\"") {
                        UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
                    };
                    using(var process=Process.Start(start)) {
                        if(!process.WaitForExit(90000)) { process.Kill(); throw new Exception("Test van de uitgepakte app duurde te lang."); }
                    }
                    string result=File.ReadAllText(Path.Combine(testData,"test-result.txt"));
                    if(!result.StartsWith("PASS:")) throw new Exception(result);
                    File.WriteAllText(args[1],"PASS: wizard, uitgepakte app en interfacetest.");
                }
            } catch(Exception ex) { File.WriteAllText(args[1],"FAIL: "+ex); }
            return;
        }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new CodePilotSetup());
    }
}
