using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

partial class CodePilotDesktop {
    static void TestSupabaseStore() {
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        int testPort=((IPEndPoint)server.LocalEndpoint).Port;
        var rows=new List<Dictionary<string,object>>();
        var worker=new Thread(delegate() {
            try {
                while(true) using(var client=server.AcceptTcpClient()) using(var stream=client.GetStream()) {
                    var header=new List<byte>(); int b;
                    while((b=stream.ReadByte())!=-1) {
                        header.Add((byte)b);
                        int n=header.Count;
                        if(n>=4 && header[n-4]==13 && header[n-3]==10 && header[n-2]==13 && header[n-1]==10) break;
                        if(n>32768) throw new Exception("Testaanvraag te groot.");
                    }
                    string[] lines=Encoding.ASCII.GetString(header.ToArray()).Split(new string[]{"\r\n"},StringSplitOptions.None);
                    string[] first=lines[0].Split(' ');
                    int length=0;
                    foreach(string line in lines)
                        if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase)) int.TryParse(line.Substring(15).Trim(),out length);
                    byte[] data=new byte[length]; int offset=0;
                    while(offset<length) { int got=stream.Read(data,offset,length-offset); if(got==0) throw new EndOfStreamException(); offset+=got; }
                    string response; string status="200 OK";
                    if(first[0]=="POST") {
                        var row=Json.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(data));
                        if(!row.ContainsKey("id")) {
                            status="400 Bad Request";
                            response=Json.Serialize(new { code="23502",message="null value in column \"id\" violates not-null constraint" });
                        } else {
                            row["created_at"]="2026-01-01T00:00:00Z"; rows.Add(row);
                            response=Json.Serialize(new object[]{row});
                        }
                    } else if(first[0]=="DELETE") {
                        string id=first[1].Substring(first[1].LastIndexOf("eq.")+3);
                        rows.RemoveAll(r=>Convert.ToString(r["id"],CultureInfo.InvariantCulture)==id);
                        response="[]";
                    } else response=Json.Serialize(rows);
                    byte[] output=Encoding.UTF8.GetBytes(response);
                    byte[] head=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: application/json\r\nContent-Length: "+output.Length+"\r\nConnection: close\r\n\r\n");
                    stream.Write(head,0,head.Length); stream.Write(output,0,output.Length);
                }
            } catch(SocketException) { } catch(ObjectDisposedException) { }
        });
        worker.IsBackground=true; worker.Start();
        string original=tableEndpoint;
        try {
            tableEndpoint="http://127.0.0.1:"+testPort+"/rest/v1/lore_knowledge";
            int status;
            string savedFolder=Path.Combine(dataDir,"saved-project-test");
            PublicProjectConfig.WriteInstalled(savedFolder,"sb_publishable_test1234567890");
            RestoreSavedProject(savedFolder);
            if(!SpinWait.SpinUntil(delegate { return !ConnectionChecking; },15000) || !SupabaseReady())
                throw new Exception("Opgeslagen verbinding kon niet worden hersteld.");
            ConnectionRoute("DELETE",new Dictionary<string,object>(),out status);
            ConnectionRoute("POST",new Dictionary<string,object>{{"key","sb_publishable_test1234567890"}},out status);
            if(status!=200 || !SupabaseReady()) throw new Exception("Testverbinding mislukt.");
            var row=RemoteAdd("JavaScript sorteren","const x = [2, 1].sort();","manual");
            if(RemoteList().Count!=1 || !SearchOnline("JavaScript sorteren").Contains(".sort"))
                throw new Exception("Online voorbeelden zoeken mislukt.");
            LearningRoute(new Dictionary<string,object>{{"enabled",true}},out status);
            if(status!=200) throw new Exception("Leren inschakelen mislukt.");
            string note;
            SearchOnline("JavaScript sorteren",out note);
            var learned=RemoteList();
            if(learned.Count!=2 || note.Length==0) throw new Exception("Leren van zoekvragen mislukt.");
            SearchOnline("JavaScript sorteren",out note);
            if(RemoteList().Count!=2) throw new Exception("Dubbele zoekvraag bewaard.");
            RemoteDelete(RowText(row,"id"));
            foreach(var item in learned) if(RowText(item,"source")=="learned") RemoteDelete(RowText(item,"id"));
            if(RemoteList().Count!=0) throw new Exception("Online verwijderen mislukt.");
            ConnectionRoute("DELETE",new Dictionary<string,object>(),out status);
            if(SupabaseReady()) throw new Exception("Verbinding verbreken mislukt.");
        } finally {
            lock(ConnectionGate) publishableKey="";
            LearningEnabled=false;
            ClearTableCache();
            tableEndpoint=original; server.Stop(); worker.Join(2000);
        }
    }
}
