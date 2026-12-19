using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

partial class CodePilotDesktop {
    class StdioMcpClient : IDisposable {
        Process process;
        StreamReader input;
        StreamWriter output;
        int nextId;
        public StdioMcpClient(ProcessStartInfo start) {
            start.UseShellExecute=false; start.CreateNoWindow=true;
            start.RedirectStandardInput=true; start.RedirectStandardOutput=true; start.RedirectStandardError=true;
            process=Process.Start(start);
            process.ErrorDataReceived+=delegate { }; process.BeginErrorReadLine();
            input=new StreamReader(process.StandardOutput.BaseStream,Encoding.UTF8);
            output=new StreamWriter(process.StandardInput.BaseStream,new UTF8Encoding(false)) { AutoFlush=true };
            try {
                var hello=Request("initialize",new {
                    protocolVersion="2025-06-18",capabilities=new { },
                    clientInfo=new { name="CodePilot",version="2.0" }
                }) as Dictionary<string,object>;
                if(hello==null || !hello.ContainsKey("protocolVersion")) throw new Exception("MCP-initialisatie mislukt.");
                output.WriteLine(Json.Serialize(new { jsonrpc="2.0",method="notifications/initialized" }));
            } catch { Dispose(); throw; }
        }
        public object Request(string method,object args) {
            int id=++nextId;
            output.WriteLine(Json.Serialize(new { jsonrpc="2.0",id=id,method=method,@params=args }));
            while(true) {
                var read=input.ReadLineAsync();
                if(!read.Wait(12000)) throw new Exception("MCP antwoordt niet.");
                string line=read.Result;
                if(line==null) throw new Exception("De MCP-verbinding is gesloten.");
                var msg=Json.Deserialize<Dictionary<string,object>>(line);
                object incomingId, incomingMethod;
                if(msg.TryGetValue("method",out incomingMethod)) {
                    if(msg.TryGetValue("id",out incomingId)) {
                        object reply=Convert.ToString(incomingMethod)=="ping"
                            ? (object)new { jsonrpc="2.0",id=incomingId,result=new { } }
                            : new { jsonrpc="2.0",id=incomingId,error=new { code=-32601,message="Method not found" } };
                        output.WriteLine(Json.Serialize(reply));
                    }
                    continue;
                }
                if(!msg.TryGetValue("id",out incomingId) || Convert.ToString(incomingId)!=id.ToString()) continue;
                if(msg.ContainsKey("error")) throw new Exception("De MCP-tool gaf een fout: "+Json.Serialize(msg["error"]));
                object result;
                if(!msg.TryGetValue("result",out result)) throw new Exception("Onverwacht MCP-antwoord.");
                return result;
            }
        }
        public List<Dictionary<string,object>> Tools() {
            var all=new List<Dictionary<string,object>>();
            string cursor="";
            for(int i=0;i<30;i++) {
                object args=cursor.Length==0 ? (object)new { } : new { cursor=cursor };
                var result=Request("tools/list",args) as Dictionary<string,object>;
                if(result==null) throw new Exception("MCP-toollijst ontbreekt.");
                object items;
                if(result.TryGetValue("tools",out items)) {
                    var list=items as System.Collections.IEnumerable;
                    if(list!=null) foreach(object item in list) {
                        var tool=item as Dictionary<string,object>; if(tool!=null) all.Add(tool);
                    }
                }
                cursor=Field(result,"nextCursor"); if(cursor.Length==0) break;
            }
            return all;
        }
        public object Call(string name,Dictionary<string,object> args) {
            return Request("tools/call",new { name=name,arguments=args });
        }
        public void Dispose() {
            if(process==null) return;
            try { if(output!=null) output.Close(); } catch { }
            try { if(!process.WaitForExit(2000)) process.Kill(); } catch { }
            if(input!=null) input.Dispose();
            process.Dispose(); process=null;
        }
    }
    static readonly object RobloxGate=new object();
    static StdioMcpClient robloxClient;
    static List<Dictionary<string,object>> robloxTools=new List<Dictionary<string,object>>();
    static readonly HashSet<string> StudioReadTools=new HashSet<string>(StringComparer.Ordinal) {
        "list_roblox_studios","script_read","script_search","script_grep"
    };
    static StdioMcpClient ConnectStudio() {
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Roblox");
        if(!File.Exists(Path.Combine(folder,"mcp.bat")))
            throw new Exception("Roblox Studio MCP is niet gevonden. Open Studio en schakel de ingebouwde MCP-server in.");
        return new StdioMcpClient(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /c mcp.bat") { WorkingDirectory=folder });
    }
    static void StopRoblox() {
        lock(RobloxGate) {
            if(robloxClient!=null) robloxClient.Dispose();
            robloxClient=null; robloxTools.Clear();
        }
    }
    static object RobloxRoute(string method,string path,Dictionary<string,object> body,out int status) {
        status=200;
        lock(RobloxGate) try {
            if(method=="GET" && path=="/api/roblox")
                return new { connected=robloxClient!=null,tools=robloxTools,executable=Application.ExecutablePath };
            if(method=="POST" && path=="/api/roblox/connect") {
                StopRoblox();
                var client=ConnectStudio();
                try {
                    var tools=client.Tools();
                    foreach(var tool in tools) if(StudioReadTools.Contains(Field(tool,"name"))) robloxTools.Add(tool);
                    robloxClient=client;
                } catch { client.Dispose(); throw; }
                return new { connected=true,tools=robloxTools };
            }
            if(method=="POST" && path=="/api/roblox/disconnect") { StopRoblox(); return new { ok=true }; }
            if(method=="POST" && path=="/api/roblox/call") {
                string name=Field(body,"name");
                if(robloxClient==null) throw new Exception("Verbind eerst met Roblox Studio.");
                bool available=false;
                foreach(var tool in robloxTools) if(Field(tool,"name")==name) available=true;
                if(!available) throw new Exception("Deze Studio-functie is niet beschikbaar.");
                object raw; var args=body.TryGetValue("arguments",out raw) ? raw as Dictionary<string,object> : null;
                return new { result=robloxClient.Call(name,args??new Dictionary<string,object>()) };
            }
            status=404; return new { error="Niet gevonden." };
        } catch(Exception ex) { status=400; return new { error=ex.GetBaseException().Message }; }
    }
    static object McpText(string text,bool error=false) {
        return new { content=new object[]{new { type="text",text=text }},isError=error };
    }
    static object McpToolList() {
        return new { tools=new object[] {
            new { name="codepilot_info",description="CodePilot-versie en mogelijkheden.",inputSchema=new { type="object",properties=new { } } },
            new { name="codepilot_search",description="Zoek voorbeelden in de CodePilot-kennisbank.",inputSchema=new {
                type="object",properties=new { query=new { type="string" } },required=new string[]{"query"} } },
            new { name="roblox_list_studios",description="Toon verbonden Roblox Studio-sessies.",inputSchema=new { type="object",properties=new { } } }
        } };
    }
    static object McpDispatch(string method,Dictionary<string,object> parameters) {
        if(method=="initialize") {
            string requested=Field(parameters,"protocolVersion");
            string version=requested=="2024-11-05" || requested=="2025-03-26" ||
                requested=="2025-06-18" || requested=="2025-11-25" ? requested : "2025-06-18";
            return new { protocolVersion=version,capabilities=new { tools=new { } },
                serverInfo=new { name="CodePilot",version="2.0" } };
        }
        if(method=="ping") return new { };
        if(method=="tools/list") return McpToolList();
        if(method=="tools/call") {
            try {
                string name=Field(parameters,"name");
                object raw; var args=parameters.TryGetValue("arguments",out raw) ? raw as Dictionary<string,object> : null;
                if(args==null) args=new Dictionary<string,object>();
                if(name=="codepilot_info") return McpText("CodePilot 2.0 · kennisbank en Roblox Studio MCP.");
                if(name=="codepilot_search") {
                    string query=Field(args,"query");
                    if(query.Length==0 || query.Length>20000) return McpText("Vul een zoekvraag in.",true);
                    return McpText(SearchOnline(query));
                }
                if(name=="roblox_list_studios") {
                    using(var client=ConnectStudio()) return McpText(Json.Serialize(client.Call("list_roblox_studios",new Dictionary<string,object>())));
                }
                return McpText("Onbekende tool.",true);
            } catch(Exception ex) { return McpText(ex.GetBaseException().Message,true); }
        }
        throw new NotSupportedException();
    }
    static void RunMcpServer() {
        string key=Environment.GetEnvironmentVariable("CODEPILOT_SUPABASE_PUBLISHABLE_KEY")??"";
        if(!PublicProjectConfig.IsPublishable(key)) key=PublicProjectConfig.ReadForApp();
        if(PublicProjectConfig.IsPublishable(key)) publishableKey=key;
        using(var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))
        using(var writer=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)) { AutoFlush=true }) {
            string line;
            while((line=reader.ReadLine())!=null) {
                object id=null;
                try {
                    var msg=Json.Deserialize<Dictionary<string,object>>(line);
                    object method,raw;
                    if(!msg.TryGetValue("method",out method)) continue;
                    if(!msg.TryGetValue("id",out id)) continue;
                    var parameters=msg.TryGetValue("params",out raw) ? raw as Dictionary<string,object> : null;
                    object result=McpDispatch(Convert.ToString(method),parameters??new Dictionary<string,object>());
                    writer.WriteLine(Json.Serialize(new { jsonrpc="2.0",id=id,result=result }));
                } catch(NotSupportedException) {
                    writer.WriteLine(Json.Serialize(new { jsonrpc="2.0",id=id,error=new { code=-32601,message="Method not found" } }));
                } catch {
                    writer.WriteLine(Json.Serialize(new { jsonrpc="2.0",id=id,error=new { code=-32603,message="MCP-aanvraag mislukt." } }));
                }
            }
        }
    }
    static void TestMcpProtocol() {
        var start=new ProcessStartInfo(Application.ExecutablePath,"--mcp-server");
        using(var client=new StdioMcpClient(start)) {
            var tools=client.Tools();
            bool found=false; foreach(var tool in tools) if(Field(tool,"name")=="codepilot_info") found=true;
            if(!found || !Json.Serialize(client.Call("codepilot_info",new Dictionary<string,object>())).Contains("CodePilot"))
                throw new Exception("CodePilot MCP-test mislukt.");
        }
    }
}
