using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

partial class CodePilotDesktop {
    delegate bool WindowVisitor(IntPtr hwnd,IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor,IntPtr parameter);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int length);
    [StructLayout(LayoutKind.Sequential)] struct WindowRect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out WindowRect rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
    static readonly object ObserverGate=new object();
    static readonly HashSet<string> EditorProcesses=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "Code","Code - Insiders","VSCodium","Codium","Cursor","devenv","rider64","idea64","pycharm64","webstorm64","sublime_text","Windsurf"
    };
    static int observerGeneration;
    static bool observerActive;
    static string observerStatus="Uitgeschakeld", observerTitle="";
    static Process observerOcr;
    static bool EditorWindow(IntPtr hwnd,out string title) {
        title="";
        try {
            if(hwnd==IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;
            uint pid; GetWindowThreadProcessId(hwnd,out pid);
            using(var process=Process.GetProcessById((int)pid))
                if(!EditorProcesses.Contains(process.ProcessName)) return false;
            var text=new StringBuilder(512); GetWindowText(hwnd,text,text.Capacity);
            title=text.ToString();
            return title.Length>0 && !Regex.IsMatch(title,"discord",RegexOptions.IgnoreCase);
        } catch { return false; }
    }
    static List<object> EditorWindows() {
        var result=new List<object>();
        EnumWindows(delegate(IntPtr hwnd,IntPtr unused) {
            string title;
            if(EditorWindow(hwnd,out title)) result.Add(new { id=hwnd.ToInt64().ToString(),title=title });
            return true;
        },IntPtr.Zero);
        return result;
    }
    static byte[] CaptureEditor(IntPtr hwnd) {
        WindowRect rect;
        if(!GetWindowRect(hwnd,out rect)) return null;
        int width=rect.Right-rect.Left, height=rect.Bottom-rect.Top;
        if(width<100 || height<80 || width>5000 || height>5000) return null;
        using(var bitmap=new Bitmap(width,height,PixelFormat.Format32bppArgb)) {
            using(var graphics=Graphics.FromImage(bitmap)) {
                IntPtr dc=graphics.GetHdc(); bool printed;
                try { printed=PrintWindow(hwnd,dc,2); } finally { graphics.ReleaseHdc(dc); }
                if(!printed) return null;
            }
            if(Math.Max(width,height)<=2500) {
                using(var output=new MemoryStream()) { bitmap.Save(output,ImageFormat.Png); return output.ToArray(); }
            }
            double scale=2500.0/Math.Max(width,height);
            using(var resized=new Bitmap(bitmap,(int)(width*scale),(int)(height*scale)))
            using(var output=new MemoryStream()) { resized.Save(output,ImageFormat.Png); return output.ToArray(); }
        }
    }
    static Process StartOcr() {
        string script;
        using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ocr.ps1"))
        using(var reader=new StreamReader(source,Encoding.UTF8)) script=reader.ReadToEnd();
        string encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var start=new ProcessStartInfo("powershell.exe","-NoProfile -NonInteractive -EncodedCommand "+encoded) {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        var process=Process.Start(start);
        process.ErrorDataReceived+=delegate { }; process.BeginErrorReadLine();
        return process;
    }
    static void StopObserver() {
        lock(ObserverGate) {
            observerGeneration++; observerActive=false; observerStatus="Uitgeschakeld"; observerTitle="";
            if(observerOcr!=null) {
                try { if(!observerOcr.HasExited) observerOcr.Kill(); } catch { }
            }
        }
    }
    static void StartObserver(IntPtr hwnd) {
        string title;
        if(!EditorWindow(hwnd,out title)) throw new Exception("Kies een geopend codevenster.");
        if(!SupabaseReady()) throw new Exception("Verbind eerst Supabase via Beheer.");
        uint selectedPid; GetWindowThreadProcessId(hwnd,out selectedPid);
        StopObserver();
        int generation;
        lock(ObserverGate) {
            generation=observerGeneration; observerActive=true; observerStatus="Wacht op codevenster"; observerTitle=title;
        }
        var worker=new Thread(delegate() {
            Process ocr=null;
            var saved=new HashSet<string>();
            try {
                while(true) {
                    lock(ObserverGate) if(!observerActive || generation!=observerGeneration) break;
                    string currentTitle;
                    uint currentPid; GetWindowThreadProcessId(hwnd,out currentPid);
                    if(currentPid!=selectedPid || !EditorWindow(hwnd,out currentTitle)) break;
                    if(GetForegroundWindow()!=hwnd) {
                        lock(ObserverGate) if(generation==observerGeneration) observerStatus="Gepauzeerd buiten codevenster";
                        Thread.Sleep(1500); continue;
                    }
                    byte[] image=CaptureEditor(hwnd);
                    if(image==null || GetForegroundWindow()!=hwnd || !EditorWindow(hwnd,out currentTitle)) {
                        lock(ObserverGate) if(generation==observerGeneration) observerStatus="Venster kon niet worden gelezen";
                        Thread.Sleep(8000); continue;
                    }
                    if(ocr==null || ocr.HasExited) {
                        if(ocr!=null) ocr.Dispose();
                        ocr=StartOcr();
                        lock(ObserverGate) {
                            if(generation!=observerGeneration) break;
                            observerOcr=ocr;
                        }
                        if(ocr.StandardOutput.ReadLine()!="READY") throw new Exception("Windows OCR is niet beschikbaar.");
                    }
                    ocr.StandardInput.WriteLine(Convert.ToBase64String(image)); ocr.StandardInput.Flush();
                    image=null;
                    string line=ocr.StandardOutput.ReadLine();
                    if(line==null || line=="ERROR") throw new Exception("Windows kon dit venster niet uitlezen.");
                    string text=Encoding.UTF8.GetString(Convert.FromBase64String(line)).Trim();
                    lock(ObserverGate) {
                        if(!observerActive || generation!=observerGeneration) break;
                        if(GetForegroundWindow()!=hwnd || Regex.IsMatch(currentTitle+"\n"+text,"discord",RegexOptions.IgnoreCase)) {
                            observerStatus="Overgeslagen";
                        } else if(text.Length<12) observerStatus="Geen leesbare code gevonden";
                        else {
                            if(text.Length>16000) text=text.Substring(0,16000);
                            string hash;
                            using(var sha=SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");
                            if(!saved.Contains(hash)) {
                                RemoteAdd(currentTitle,text,"editor");
                                saved.Add(hash);
                            }
                            observerStatus="Code online bewaard"; observerTitle=currentTitle;
                        }
                    }
                    Thread.Sleep(8000);
                }
            } catch(Exception ex) {
                lock(ObserverGate) if(generation==observerGeneration) observerStatus="Meekijken gestopt. "+ex.Message;
            } finally {
                lock(ObserverGate) {
                    if(generation==observerGeneration) { observerActive=false; observerOcr=null; }
                }
                if(ocr!=null) { try { if(!ocr.HasExited) ocr.Kill(); } catch { } ocr.Dispose(); }
            }
        });
        worker.IsBackground=true; worker.Start();
    }
    static void TestObserver() {
        int status;
        var state=ObserverRoute("GET","/api/observer",new Dictionary<string,object>(),out status);
        if(status!=200 || observerActive) throw new Exception("Meekijken moet standaard uit staan.");
        try { StartObserver(IntPtr.Zero); throw new Exception("Ongeldig venster geaccepteerd."); }
        catch(Exception ex) { if(ex.Message!="Kies een geopend codevenster.") throw; }
        using(var bitmap=new Bitmap(700,160))
        using(var graphics=Graphics.FromImage(bitmap))
        using(var font=new Font("Consolas",26)) {
            graphics.Clear(Color.White);
            graphics.DrawString("function add(a, b) { return a + b; }",font,Brushes.Black,10,20);
            using(var image=new MemoryStream()) {
                bitmap.Save(image,ImageFormat.Png);
                using(var process=StartOcr()) {
                    try {
                        if(process.StandardOutput.ReadLine()!="READY") throw new Exception("Windows OCR ontbreekt.");
                        process.StandardInput.WriteLine(Convert.ToBase64String(image.ToArray()));
                        process.StandardInput.Flush();
                        string line=process.StandardOutput.ReadLine();
                        if(String.IsNullOrEmpty(line) || line=="ERROR" ||
                           !Encoding.UTF8.GetString(Convert.FromBase64String(line)).Contains("return"))
                            throw new Exception("Windows OCR herkende de testcode niet.");
                    } finally { try { if(!process.HasExited) process.Kill(); } catch { } }
                }
            }
        }
    }
    static object ObserverRoute(string method,string path,Dictionary<string,object> body,out int status) {
        status=200;
        try {
            if(method=="GET" && path=="/api/observer/windows") return new { windows=EditorWindows() };
            if(method=="GET" && path=="/api/observer") {
                lock(ObserverGate) return new { active=observerActive,status=observerStatus,title=observerTitle };
            }
            if(method=="POST" && path=="/api/observer/start") {
                long id; if(!long.TryParse(Field(body,"id"),out id)) throw new Exception("Kies een codevenster.");
                StartObserver(new IntPtr(id)); return new { ok=true };
            }
            if(method=="POST" && path=="/api/observer/stop") { StopObserver(); return new { ok=true }; }
            status=404; return new { error="Niet gevonden." };
        } catch(Exception ex) { status=400; return new { error=ex.Message }; }
    }
}
