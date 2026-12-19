using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

partial class CodePilotDesktop {
    static void TestWebInterface(string root) {
        Exception problem=null;
        using(var form=new Form { ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
            Location=new System.Drawing.Point(-3000,-3000),Size=new System.Drawing.Size(1100,760) })
        using(var web=new WebView2 { Dock=DockStyle.Fill }) {
            form.Controls.Add(web);
            form.Shown+=async delegate {
                try {
                    var environment=await CoreWebView2Environment.CreateAsync(null,Path.Combine(dataDir,"UiTestWebView"));
                    await web.EnsureCoreWebView2Async(environment);
                    web.Source=new Uri(root+"/");
                    Func<string,Task> waitFor=async delegate(string script) {
                        for(int i=0;i<150;i++) {
                            try { if(await web.ExecuteScriptAsync(script)=="true") return; } catch { }
                            await Task.Delay(100);
                        }
                        throw new Exception("Een onderdeel van de interface reageerde niet.");
                    };
                    await waitFor("!!document.querySelector('#open-admin')");
                    await waitFor("!!document.querySelector('#updates-button svg')");
                    await web.ExecuteScriptAsync("document.querySelector('#updates-button').click()");
                    await waitFor("document.querySelector('#updates-dialog').open");
                    await waitFor("document.querySelector('#updates-status').textContent.includes('update-installer')");
                    await web.ExecuteScriptAsync("document.querySelector('#updates-close').click()");
                    await waitFor("!document.querySelector('#updates-dialog').open");
                    await web.ExecuteScriptAsync("document.querySelector('#theme-toggle').click()");
                    await waitFor("document.documentElement.dataset.theme==='dark'");
                    await web.ExecuteScriptAsync("document.querySelector('#theme-toggle').click()");
                    await waitFor("document.documentElement.dataset.theme==='light'");
                    await web.ExecuteScriptAsync("document.querySelector('button[data-view=admin]').click()");
                    await waitFor("!!document.querySelector('#publishable-key') && !!document.querySelector('#learn')");
                    await web.ExecuteScriptAsync("document.querySelector('button[data-view=snippets]').click()");
                    await waitFor("!!document.querySelector('#snippet-code') && !!document.querySelector('#run-csharp')");
                    await web.ExecuteScriptAsync("document.querySelector('button[data-view=knowledge]').click()");
                    await waitFor("!!document.querySelector('#open-admin')");
                    await web.ExecuteScriptAsync("document.querySelector('button[data-view=observer]').click()");
                    await waitFor("!!document.querySelector('#editor-window') && !!document.querySelector('#google-window')");
                    await web.ExecuteScriptAsync("document.querySelector('button[data-view=roblox]').click()");
                    await waitFor("!!document.querySelector('#roblox-connect') && !!document.querySelector('#mcp-config').value");
                } catch(Exception ex) { problem=ex; }
                finally { form.Close(); }
            };
            Application.Run(form);
        }
        if(problem!=null) throw new Exception("Interfacetest mislukt.",problem);
    }
}
