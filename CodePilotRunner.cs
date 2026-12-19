using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CSharp;

partial class CodePilotDesktop {
    static string RunCSharp(string source) {
        string directory=Path.Combine(Path.GetTempPath(),"CodePilotRun-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            if(!Regex.IsMatch(source,@"\bstatic\s+(void|int|Task)\s+Main\s*\(")) {
                var imports=new StringBuilder("using System;\n");
                source=Regex.Replace(source,@"(?m)^\s*using\s+[\w.]+\s*;",delegate(Match m) {
                    imports.AppendLine(m.Value); return "";
                });
                source=imports.ToString()+"\nclass Program { static void Main(string[] args) {\n"+source+"\n} }";
            }
            string exe=Path.Combine(directory,"Program.exe");
            using(var provider=new CSharpCodeProvider()) {
                var parameters=new CompilerParameters(new string[]{"System.dll","System.Core.dll"},exe);
                parameters.GenerateExecutable=true; parameters.GenerateInMemory=false;
                var result=provider.CompileAssemblyFromSource(parameters,source);
                if(result.Errors.HasErrors) {
                    var errors=new StringBuilder();
                    foreach(CompilerError error in result.Errors) if(!error.IsWarning) errors.AppendLine(error.ToString());
                    return "Compilatie mislukt:\r\n"+errors;
                }
            }
            using(var process=new Process()) {
                process.StartInfo=new ProcessStartInfo(exe) {
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true,
                    RedirectStandardError=true, WorkingDirectory=directory
                };
                process.Start();
                var output=process.StandardOutput.ReadToEndAsync();
                var errors=process.StandardError.ReadToEndAsync();
                if(!process.WaitForExit(10000)) {
                    try { process.Kill(); } catch { }
                    return "Uitvoering gestopt na 10 seconden.";
                }
                output.Wait(1000); errors.Wait(1000);
                string text=(output.IsCompleted?output.Result:"")+(errors.IsCompleted?errors.Result:"");
                return text.Length==0?"Geen uitvoer. Afsluitcode: "+process.ExitCode:text;
            }
        } finally { try { Directory.Delete(directory,true); } catch { } }
    }
}
