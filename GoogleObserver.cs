using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

partial class CodePilotDesktop {
    static readonly object GoogleGate=new object();
    static readonly HashSet<string> BrowserProcesses=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "chrome","msedge","firefox","brave","opera","opera_gx","vivaldi"
    };
    static int googleGeneration;
    static bool googleActive;
    static string googleStatus="Uitgeschakeld";
    static Process googleOcr;
    static bool GoogleTitle(string title,out string query) {
        query="";
        if(String.IsNullOrEmpty(title) || DiscordText(title)) return false;
        var match=Regex.Match(title,@"^(?<query>.+?)\s+[-–—]\s+Google (?:Search|Zoeken)(?:\s+[-–—].*)?$",RegexOptions.IgnoreCase);
        if(!match.Success) return false;
        query=match.Groups["query"].Value.Trim();
        return query.Length>=2 && query.Length<=300;
    }
    static bool GoogleWindow(IntPtr hwnd,out string query) {
        query="";
        try {
            if(hwnd==IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;
            uint pid; GetWindowThreadProcessId(hwnd,out pid);
            using(var process=Process.GetProcessById((int)pid))
                if(!BrowserProcesses.Contains(process.ProcessName)) return false;
            var title=new StringBuilder(512); GetWindowText(hwnd,title,title.Capacity);
            return GoogleTitle(title.ToString(),out query);
        } catch { return false; }
    }
    static List<object> GoogleWindows() {
        var result=new List<object>();
        EnumWindows(delegate(IntPtr hwnd,IntPtr unused) {
            string query;
            if(GoogleWindow(hwnd,out query)) result.Add(new { id=hwnd.ToInt64().ToString(),title=query });
            return true;
        },IntPtr.Zero);
        return result;
    }
    static void StopGoogle() {
        lock(GoogleGate) {
            googleGeneration++; googleActive=false; googleStatus="Uitgeschakeld";
            if(googleOcr!=null) try { if(!googleOcr.HasExited) googleOcr.Kill(); } catch { }
        }
    }
    static void StartGoogle(IntPtr hwnd) {
        string query;
        if(!GoogleWindow(hwnd,out query)) throw new Exception("Open eerst een Google-zoekresultaat in een ondersteunde browser.");
        if(!SupabaseReady()) throw new Exception("Verbind eerst Supabase via Beheer.");
        uint selectedPid; GetWindowThreadProcessId(hwnd,out selectedPid);
        StopGoogle();
        int generation;
        lock(GoogleGate) { generation=googleGeneration; googleActive=true; googleStatus="Wacht op Google-zoekresultaten"; }
        var thread=new Thread(delegate() {
            Process ocr=null;
            var saved=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try {
                while(true) {
                    lock(GoogleGate) if(!googleActive || generation!=googleGeneration) break;
                    uint pid; GetWindowThreadProcessId(hwnd,out pid);
                    if(pid!=selectedPid) break;
                    string current;
                    if(GetForegroundWindow()!=hwnd || !GoogleWindow(hwnd,out current) || saved.Contains(current)) {
                        Thread.Sleep(1500); continue;
                    }
                    byte[] image=CaptureEditor(hwnd);
                    string after;
                    if(image==null || GetForegroundWindow()!=hwnd || !GoogleWindow(hwnd,out after) || current!=after) {
                        Thread.Sleep(1500); continue;
                    }
                    if(ocr==null || ocr.HasExited) {
                        if(ocr!=null) ocr.Dispose();
                        ocr=StartOcr();
                        lock(GoogleGate) {
                            if(generation!=googleGeneration) break;
                            googleOcr=ocr;
                        }
                        if(ocr.StandardOutput.ReadLine()!="READY") throw new Exception("Windows OCR is niet beschikbaar.");
                    }
                    ocr.StandardInput.WriteLine(Convert.ToBase64String(image)); ocr.StandardInput.Flush(); image=null;
                    string line=ocr.StandardOutput.ReadLine();
                    if(String.IsNullOrEmpty(line) || line=="ERROR") throw new Exception("Google-resultaten konden niet worden gelezen.");
                    string text=Encoding.UTF8.GetString(Convert.FromBase64String(line)).Trim();
                    lock(GoogleGate) {
                        if(!googleActive || generation!=googleGeneration) break;
                        if(GetForegroundWindow()==hwnd && GoogleWindow(hwnd,out after) && current==after &&
                           !DiscordText(text) && text.Length>=20) {
                            if(text.Length>6000) text=text.Substring(0,6000);
                            RemoteAdd("Google: "+current,text,"google");
                            saved.Add(current); googleStatus="Zoekresultaat online bewaard: "+current;
                        } else {
                            saved.Add(current); googleStatus="Resultaat overgeslagen";
                        }
                    }
                    Thread.Sleep(8000);
                }
            } catch(Exception ex) {
                lock(GoogleGate) if(generation==googleGeneration) googleStatus="Gestopt. "+ex.Message;
            } finally {
                lock(GoogleGate) if(generation==googleGeneration) { googleActive=false; googleOcr=null; }
                if(ocr!=null) { try { if(!ocr.HasExited) ocr.Kill(); } catch { } ocr.Dispose(); }
            }
        });
        thread.IsBackground=true; thread.Start();
    }
    static object GoogleObserverRoute(string method,string path,Dictionary<string,object> body,out int status) {
        status=200;
        try {
            if(method=="GET" && path=="/api/google-observer/windows") return new { windows=GoogleWindows() };
            if(method=="GET" && path=="/api/google-observer") {
                lock(GoogleGate) return new { active=googleActive,status=googleStatus };
            }
            if(method=="POST" && path=="/api/google-observer/start") {
                long id; if(!long.TryParse(Field(body,"id"),out id)) throw new Exception("Kies een Google-venster.");
                StartGoogle(new IntPtr(id)); return new { ok=true };
            }
            if(method=="POST" && path=="/api/google-observer/stop") { StopGoogle(); return new { ok=true }; }
            status=404; return new { error="Niet gevonden." };
        } catch(Exception ex) { status=400; return new { error=ex.Message }; }
    }
    static void TestGoogleTitles() {
        string query;
        if(!GoogleTitle("Luau tabel - Google Search - Google Chrome",out query) || query!="Luau tabel" ||
           !GoogleTitle("Lua tabellen - Google Zoeken - Microsoft Edge",out query) ||
           GoogleTitle("Discord - Google Search - Google Chrome",out query) ||
           GoogleTitle("Discord | Friends - Google Chrome",out query) ||
           GoogleTitle("example - Other Site - Google Chrome",out query))
            throw new Exception("Google-vensterherkenning mislukt.");
    }
}
