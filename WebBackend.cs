using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

partial class CodePilotDesktop {
    static void StreamChat(Stream stream,string body) {
        byte[] head=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/x-ndjson; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
        stream.Write(head,0,head.Length);
        Action<object> emit=delegate(object item) {
            byte[] line=Encoding.UTF8.GetBytes(Json.Serialize(item)+"\n");
            stream.Write(line,0,line.Length); stream.Flush();
        };
        try {
            var input=Json.Deserialize<Dictionary<string,object>>(body);
            string prompt=Field(input,"prompt").Trim();
            if(prompt.Length==0 || prompt.Length>20000) { emit(new { error="Vul een zoekvraag in." }); return; }
            string note;
            string answer=SearchOnline(prompt,out note);
            emit(new { delta=answer }); emit(new { done=true,learning=note });
        } catch { try { emit(new { error="Zoeken in de kennisbank is mislukt." }); } catch { } }
    }
}
