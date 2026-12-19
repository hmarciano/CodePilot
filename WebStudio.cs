using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

partial class CodePilotDesktop {
    static void ExtractUiComponents() {
        string directory=Path.GetDirectoryName(Application.ExecutablePath);
        foreach(string name in new string[]{"Microsoft.Web.WebView2.Core.dll","Microsoft.Web.WebView2.WinForms.dll","WebView2Loader.dll","WebView2-LICENSE.txt","WebView2-NOTICE.txt"}) {
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) {
                if(src==null) throw new Exception("Windows-interface ontbreekt.");
                string path=Path.Combine(directory,name);
                if(File.Exists(path) && new FileInfo(path).Length==src.Length) continue;
                using(var dest=File.Create(path)) src.CopyTo(dest);
            }
        }
    }
    static void StartWebStudio() { ExtractUiComponents(); RunWebStudio(); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void RunWebStudio() {
        listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start(); port=((IPEndPoint)listener.LocalEndpoint).Port;
        var thread=new Thread(Listen); thread.IsBackground=true; thread.Start();
        try { Application.Run(new WebStudioWindow("http://127.0.0.1:"+port+"/")); }
        finally { StopObserver(); StopGoogle(); StopRoblox(); listener.Stop(); }
    }
    class WebStudioWindow : Form {
        readonly string url;
        readonly WebView2 web;
        public WebStudioWindow(string address) {
            url=address; Text="CodePilot Studio"; Width=1200; Height=810;
            MinimumSize=new System.Drawing.Size(850,590);
            StartPosition=FormStartPosition.CenterScreen;
            BackColor=System.Drawing.Color.FromArgb(246,247,251);
            web=new WebView2 { Dock=DockStyle.Fill }; Controls.Add(web);
            Shown += async delegate {
                try {
                    var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(dataDir,"WebView"));
                    await web.EnsureCoreWebView2Async(env);
                    web.CoreWebView2.DocumentTitleChanged += delegate { Text=web.CoreWebView2.DocumentTitle; };
                    web.CoreWebView2.Settings.AreDefaultContextMenusEnabled=false;
                    web.CoreWebView2.Settings.AreDevToolsEnabled=false;
                    web.CoreWebView2.NavigationStarting += delegate(object sender,CoreWebView2NavigationStartingEventArgs e) {
                        if(!e.Uri.StartsWith(url,StringComparison.Ordinal)) e.Cancel=true;
                    };
                    web.CoreWebView2.WebMessageReceived += async delegate(object sender,CoreWebView2WebMessageReceivedEventArgs e) {
                        if(!e.Source.StartsWith(url,StringComparison.Ordinal)) return;
                        try {
                            var msg=Json.Deserialize<Dictionary<string,object>>(e.WebMessageAsJson);
                            if(Field(msg,"type")=="publish-release") {
                                Process.Start(new ProcessStartInfo(ReleaseRepository+"/releases/new") { UseShellExecute=true });
                                return;
                            }
                            if(Field(msg,"type")=="restart-for-update") {
                                try { RestartForUpdate(); }
                                catch(Exception ex) {
                                    if(!IsDisposed) web.CoreWebView2.PostWebMessageAsJson(Json.Serialize(new { type="update-restart-error",message=ex.Message }));
                                }
                                return;
                            }
                            if(Field(msg,"type")!="run") return;
                            string source=Field(msg,"code"); if(source.Length>20000) return;
                            string output=await Task.Run(delegate { return RunCSharp(source); });
                            if(!IsDisposed) web.CoreWebView2.PostWebMessageAsJson(Json.Serialize(new { type="run-result",output=output }));
                        } catch(Exception ex) {
                            if(!IsDisposed) web.CoreWebView2.PostWebMessageAsJson(Json.Serialize(new { type="run-result",output=ex.Message }));
                        }
                    };
                    web.Source=new Uri(url);
                } catch(Exception ex) {
                    MessageBox.Show(this,"De Windows-interface kon niet starten.\r\n"+ex.Message,"CodePilot Studio"); Close();
                }
            };
        }
    }
}
