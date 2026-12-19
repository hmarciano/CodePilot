using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

class BuildRelease {
    static string Quote(string value) { return "\"" + value.Replace("\"", "\\\"") + "\""; }
    static void Run(string program, IEnumerable<string> args) {
        using (var process = Process.Start(new ProcessStartInfo(program, String.Join(" ", args.Select(Quote))) { UseShellExecute=false })) {
            process.WaitForExit();
            if (process.ExitCode != 0) throw new Exception("Bouwstap mislukt met code " + process.ExitCode + ".");
        }
    }
    static int Main(string[] args) {
        try {
            if (args.Length != 1 || !Regex.IsMatch(args[0], @"\A\d+\.\d+\.\d+\z")) throw new Exception("Geef een versie zoals 2.2.1 op.");
            string version=args[0], root=AppDomain.CurrentDomain.BaseDirectory;
            string build=Path.Combine(root,"build",version), release=Path.Combine(root,"releases",version);
            if (Directory.Exists(build) || Directory.Exists(release)) throw new Exception("Deze versie bestaat al.");
            string vendor=Path.Combine(root,"vendor");
            if (!Directory.Exists(vendor)) ZipFile.ExtractToDirectory(Path.Combine(root,"vendor.zip"),vendor);
            string pack=Path.Combine(build,"app"), wv=Path.Combine(vendor,"webview2-sdk");
            Directory.CreateDirectory(pack); Directory.CreateDirectory(release);
            string cc=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
            string vp=Path.Combine(vendor,@"velopack-deps\sdk\lib\net472\Velopack.dll");
            string nj=Path.Combine(vendor,@"velopack-deps\newtonsoft\lib\net45\Newtonsoft.Json.dll");
            var compile=new List<string> { "/nologo","/target:winexe","/platform:x64","/out:"+Path.Combine(pack,"CodePilot.exe"),
                "/reference:System.dll","/reference:System.Core.dll","/reference:System.Drawing.dll","/reference:System.Windows.Forms.dll",
                "/reference:System.Web.Extensions.dll","/reference:System.Net.Http.dll","/reference:System.IO.Compression.dll","/reference:Microsoft.CSharp.dll",
                "/reference:"+Path.Combine(wv,@"lib\net462\Microsoft.Web.WebView2.Core.dll"),
                "/reference:"+Path.Combine(wv,@"lib\net462\Microsoft.Web.WebView2.WinForms.dll"),"/reference:"+vp,"/reference:"+nj };
            foreach (string file in new [] {"index.html","app.js","style.css","connection.css","theme.css","Ocr.ps1"}) compile.Add("/resource:"+Path.Combine(root,file)+","+file);
            foreach (string[] pair in new [] {
                new [] {@"lib\net462\Microsoft.Web.WebView2.Core.dll","Microsoft.Web.WebView2.Core.dll"},
                new [] {@"lib\net462\Microsoft.Web.WebView2.WinForms.dll","Microsoft.Web.WebView2.WinForms.dll"},
                new [] {@"runtimes\win-x64\native\WebView2Loader.dll","WebView2Loader.dll"},
                new [] {"LICENSE.txt","WebView2-LICENSE.txt"},new [] {"NOTICE.txt","WebView2-NOTICE.txt"} })
                compile.Add("/resource:"+Path.Combine(wv,pair[0])+","+pair[1]);
            foreach (string file in new [] {"CodePilotDesktop.cs","CodePilotRunner.cs","WebBackend.cs","WebStudio.cs","Knowledge.cs","LoreProfile.cs",
                "LocalObserver.cs","GoogleObserver.cs","SupabaseStore.cs","SupabaseTest.cs","UiTest.cs","RobloxMcp.cs","PublicProjectConfig.cs","PublicProjectConfigTest.cs","AppUpdates.cs"})
                compile.Add(Path.Combine(root,file));
            Run(cc,compile);
            File.Copy(vp,Path.Combine(pack,"Velopack.dll")); File.Copy(nj,Path.Combine(pack,"Newtonsoft.Json.dll"));
            File.Copy(Path.Combine(vendor,@"velopack-deps\sdk\LICENSE.txt"),Path.Combine(pack,"Velopack-LICENSE.txt"));
            File.Copy(Path.Combine(vendor,@"velopack-deps\newtonsoft\LICENSE.md"),Path.Combine(pack,"Newtonsoft.Json-LICENSE.md"));
            string tools=Path.Combine(root,".tools"), vpk=Path.Combine(tools,"vpk.exe");
            if (!File.Exists(vpk)) Run("dotnet",new [] {"tool","install","vpk","--version","1.2.161","--tool-path",tools});
            Run(vpk,new [] {"pack","--skip-updates","--runtime","win-x64","--packId","CodePilotStudio","--packVersion",version,"--packDir",pack,
                "--mainExe","CodePilot.exe","--packTitle","CodePilot Studio","--shortcuts","StartMenuRoot","--outputDir",release});
            string wrapper=Path.Combine(build,"CodePilot-Updates-Setup.exe"), baseWrapper=Path.Combine(build,"base-setup.exe");
            Run(cc,new [] {"/nologo","/target:winexe","/platform:x64","/out:"+baseWrapper,"/reference:System.dll","/reference:System.Core.dll",
                "/reference:System.Drawing.dll","/reference:System.Windows.Forms.dll","/reference:System.Web.Extensions.dll",
                "/resource:"+Path.Combine(pack,"CodePilot.exe")+",CodePilot.exe","/resource:"+vp+",Velopack.dll","/resource:"+nj+",Newtonsoft.Json.dll",
                "/resource:"+Path.Combine(release,"CodePilotStudio-win-Setup.exe")+",CodePilot-vpk-Setup.exe",
                Path.Combine(root,"CodePilotSetup.cs"),Path.Combine(root,"PublicProjectConfig.cs")});
            string key=Environment.GetEnvironmentVariable("CODEPILOT_SUPABASE_PUBLISHABLE_KEY");
            if (String.IsNullOrWhiteSpace(key)) File.Move(baseWrapper,wrapper);
            else PublicProjectConfig.MakeInstaller(baseWrapper,wrapper,key.Trim());
            Console.WriteLine("CodePilot " + version + " is gebouwd.");
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
