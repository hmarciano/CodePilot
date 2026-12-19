using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;
using Velopack;

partial class CodePilotDesktop {
    static readonly object Gate = new object();
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 32000000 };
    static IntPtr db;
    static TcpListener listener;
    static int port = 3210;
    static string dataDir;
    static bool selfTesting=false;

    [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_open(byte[] name, out IntPtr database);
    [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_close(IntPtr database);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int RowCallback(IntPtr context, int count, IntPtr values, IntPtr names);
    [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_exec(IntPtr database, byte[] sql, RowCallback callback, IntPtr context, out IntPtr error);
    [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern void sqlite3_free(IntPtr ptr);
    static byte[] Utf(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
    static string ReadUtf(IntPtr ptr) {
        if (ptr == IntPtr.Zero) return "";
        int n = 0;
        while (Marshal.ReadByte(ptr, n) != 0) n++;
        byte[] bytes = new byte[n];
        Marshal.Copy(ptr, bytes, 0, n);
        return Encoding.UTF8.GetString(bytes);
    }
    static string Quote(string s) { return "'" + (s ?? "").Replace("'", "''").Replace("\0", "") + "'"; }
    static List<Dictionary<string, object>> Query(string sql) {
        lock (Gate) {
            var rows = new List<Dictionary<string, object>>();
            RowCallback callback = delegate(IntPtr ctx, int count, IntPtr values, IntPtr names) {
                var row = new Dictionary<string, object>();
                for (int i=0; i<count; i++) {
                    string key = ReadUtf(Marshal.ReadIntPtr(names, i * IntPtr.Size));
                    string value = ReadUtf(Marshal.ReadIntPtr(values, i * IntPtr.Size));
                    long number;
                    row[key] = (key == "id" && long.TryParse(value, out number)) ? (object)number : value;
                }
                rows.Add(row);
                return 0;
            };
            IntPtr error;
            int rc = sqlite3_exec(db, Utf(sql), callback, IntPtr.Zero, out error);
            if (rc != 0) {
                string message = ReadUtf(error);
                if (error != IntPtr.Zero) sqlite3_free(error);
                throw new Exception(message);
            }
            return rows;
        }
    }
    static void InitDb() {
        Directory.CreateDirectory(dataDir);
        if (sqlite3_open(Utf(Path.Combine(dataDir, "codepilot.db")), out db) != 0) throw new Exception("Database openen mislukt.");
        Query(@"
        CREATE TABLE IF NOT EXISTS snippets(id INTEGER PRIMARY KEY,title TEXT NOT NULL,language TEXT NOT NULL,code TEXT NOT NULL,created TEXT DEFAULT CURRENT_TIMESTAMP);
        CREATE TABLE IF NOT EXISTS messages(id INTEGER PRIMARY KEY,role TEXT NOT NULL,content TEXT NOT NULL,created TEXT DEFAULT CURRENT_TIMESTAMP);
        CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY,value TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS knowledge(id INTEGER PRIMARY KEY,question TEXT NOT NULL,answer TEXT NOT NULL,approved INTEGER NOT NULL DEFAULT 0,UNIQUE(question,answer));
        CREATE TABLE IF NOT EXISTS screen_samples(id INTEGER PRIMARY KEY,hash TEXT NOT NULL UNIQUE,title TEXT NOT NULL,content TEXT NOT NULL,created TEXT DEFAULT CURRENT_TIMESTAMP);
        INSERT OR IGNORE INTO settings VALUES('lore_name','CodePilot');
        UPDATE settings SET value='CodePilot' WHERE key='lore_name';
        INSERT OR IGNORE INTO settings VALUES('theme','light');
        INSERT OR IGNORE INTO settings VALUES('speed','auto');");
    }
    static string Field(Dictionary<string,object> b, string key) {
        object value;
        return b.TryGetValue(key, out value) ? value as string ?? "" : "";
    }
    static object Route(string method, string path, string body, out int status) {
        status = 200;
        var b = String.IsNullOrEmpty(body) ? new Dictionary<string,object>() : Json.Deserialize<Dictionary<string,object>>(body);
        if(path=="/api/connection") return ConnectionRoute(method,b,out status);
        if(path.StartsWith("/api/updates")) return UpdateRoute(method,path,out status);
        if(method=="POST" && path=="/api/connection/retry") return ConnectionRoute("RETRY",b,out status);
        if(method=="POST" && path=="/api/theme") return SaveTheme(b,out status);
        if(path.StartsWith("/api/google-observer")) return GoogleObserverRoute(method,path,b,out status);
        if(path.StartsWith("/api/roblox")) return RobloxRoute(method,path,b,out status);
        if(method=="POST" && path=="/api/learning") return LearningRoute(b,out status);
        if(path.StartsWith("/api/snippets")) return SnippetRoute(method,path,b,out status);
        if(path.StartsWith("/api/knowledge")) return KnowledgeRoute(method,path,b,out status);
        if(path.StartsWith("/api/observer")) return ObserverRoute(method,path,b,out status);
        if(method=="POST" && path=="/api/lore") return SaveLore(b,out status);
        if (method == "GET" && path == "/api/state") return new {
            storage = "supabase", supabaseReady=SupabaseReady(), supabaseUrl=SupabaseUrl, learning=LearningEnabled,
            supabaseChecking=ConnectionChecking, supabaseMessage=ConnectionMessage,
            loreName = LoreName(), theme=LoreSetting("theme"), speed = SpeedSetting(), fast = FastMode(),
            legacyCount = LegacyRows().Count
        };
        if (method == "DELETE" && path == "/api/messages") { Query("DELETE FROM messages"); return new { ok=true }; }
        status=404; return new { error="Niet gevonden." };
    }
    static void Handle(object state) {
        using (var client = (TcpClient)state) {
            try {
                client.ReceiveTimeout = 10000;
                using (var stream = client.GetStream()) {
                    var header = new List<byte>();
                    int c;
                    while ((c = stream.ReadByte()) != -1) {
                        header.Add((byte)c);
                        int n=header.Count;
                        if (n >= 4 && header[n-4]==13 && header[n-3]==10 && header[n-2]==13 && header[n-1]==10) break;
                        if (n > 32768) return;
                    }
                    string[] lines = Encoding.ASCII.GetString(header.ToArray()).Split(new string[]{"\r\n"}, StringSplitOptions.None);
                    string[] first = lines[0].Split(' ');
                    if (first.Length < 2) return;
                    string method=first[0], path=first[1].Split('?')[0];
                    int length=0;
                    foreach (string line in lines) if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(line.Substring(15).Trim(), out length);
                    if (length < 0 || length > 800000) return;
                    byte[] input = new byte[length];
                    int offset=0;
                    while (offset < length) { int got=stream.Read(input,offset,length-offset); if (got==0) return; offset+=got; }
                    if(method=="POST" && path=="/api/chat-stream") {
                        StreamChat(stream,Encoding.UTF8.GetString(input));
                        return;
                    }
                    int status=200;
                    string type="application/json; charset=utf-8";
                    byte[] output;
                    string resource = path == "/" ? "index.html" : path == "/app.js" ? "app.js" : path == "/style.css" ? "style.css" : path == "/connection.css" ? "connection.css" : path == "/theme.css" ? "theme.css" : null;
                    if (method == "GET" && resource != null) {
                        type = resource.EndsWith(".js") ? "text/javascript; charset=utf-8" : resource.EndsWith(".css") ? "text/css; charset=utf-8" : "text/html; charset=utf-8";
                        using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                        using (var mem = new MemoryStream()) { src.CopyTo(mem); output=mem.ToArray(); }
                    } else {
                        object result;
                        try { result=Route(method,path,Encoding.UTF8.GetString(input),out status); }
                        catch { status=400; result=new { error="Er ging iets mis met de aanvraag." }; }
                        output=Encoding.UTF8.GetBytes(Json.Serialize(result));
                    }
                    byte[] head=Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " " + (status==200 ? "OK" : status==201 ? "Created" : "Error") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + output.Length + "\r\nConnection: close\r\n\r\n");
                    stream.Write(head,0,head.Length); stream.Write(output,0,output.Length);
                }
            } catch { }
        }
    }
    static void Listen() {
        try { while (true) ThreadPool.QueueUserWorkItem(Handle, listener.AcceptTcpClient()); }
        catch (SocketException) { } catch (ObjectDisposedException) { }
    }
    static void OpenBrowser() {
        try { Process.Start(new ProcessStartInfo("http://127.0.0.1:" + port + "/") { UseShellExecute=true }); } catch { }
    }
    static void SelfTest(string directory) {
        string report = "";
        try {
            selfTesting=true;
            dataDir=directory;
            InitDb();
            if(!RunCSharp("Console.WriteLine(\"Testuitvoer\");").Contains("Testuitvoer"))
                throw new Exception("C#-uitvoering mislukt.");
            TestKnowledge();
            TestPublicProjectConfig(directory);
            TestSupabaseStore();
            TestLoreProfile();
            TestObserver();
            listener=new TcpListener(IPAddress.Loopback,0);
            listener.Start();
            port=((IPEndPoint)listener.LocalEndpoint).Port;
            var thread=new Thread(Listen); thread.IsBackground=true; thread.Start();
            string root="http://127.0.0.1:" + port;
            using (var client=new WebClient()) {
                string page=client.DownloadString(root + "/");
                if (!page.Contains("CodePilot Studio")) throw new Exception("Interface ontbreekt.");
                client.Headers[HttpRequestHeader.ContentType]="application/json";
                string state=client.DownloadString(root + "/api/state");
                if (!state.Contains("CodePilot")) throw new Exception("Versienaam ontbreekt.");
                client.DownloadString(root + "/app.js");
                client.DownloadString(root + "/style.css");
                client.DownloadString(root + "/connection.css");
                client.DownloadString(root + "/theme.css");
            }
            ExtractUiComponents();
            TestWebInterface(root);
            TestGoogleTitles();
            TestMcpProtocol();
            listener.Stop();
            sqlite3_close(db);
            report="PASS: interface, thema’s, MCP, Google-herkenning, Supabase-testserver, OCR en instellingen.";
        } catch (Exception ex) { report="FAIL: " + ex.ToString(); }
        File.WriteAllText(Path.Combine(directory,"test-result.txt"),report);
    }
    [STAThread]
    static void Main(string[] args) {
        VelopackApp.Build().SetAutoApplyOnStartup(args.Length==0).Run();
        if(args.Length==1 && args[0]=="--mcp-server") { RunMcpServer(); return; }
        if (args.Length == 2 && args[0]=="--self-test") { SelfTest(args[1]); return; }
        dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodePilot");
        for (int i=0; i<args.Length; i++) {
            if (args[i]=="--port" && i+1<args.Length) port=int.Parse(args[++i]);
            else if (args[i]=="--data" && i+1<args.Length) dataDir=args[++i];
        }
        try {
            InitDb();
            RestoreSavedProject();
            StartUpdateChecks();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            StartWebStudio();
            sqlite3_close(db);
        } catch (Exception ex) {
            MessageBox.Show(ex.Message, "CodePilot Studio");
        }
    }
}
