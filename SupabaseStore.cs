using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class CodePilotDesktop {
    class MissingTableId : Exception { }
    const string SupabaseUrl="https://eotvydfeqdqougsynqng.supabase.co";
    static string tableEndpoint=SupabaseUrl+"/rest/v1/lore_knowledge";
    static readonly object ConnectionGate=new object();
    static readonly object CacheGate=new object();
    static string publishableKey="";
    static volatile bool ConnectionChecking=false;
    static volatile string ConnectionMessage="";
    static int connectionRevision;
    static volatile bool LearningEnabled=false;
    static List<Dictionary<string,object>> cachedRows;
    static DateTime cacheUntil;
    static void ClearTableCache() { lock(CacheGate) { cachedRows=null; cacheUntil=DateTime.MinValue; } }
    static bool SupabaseReady() { lock(ConnectionGate) return publishableKey.Length>0; }
    static string CurrentKey() {
        lock(ConnectionGate) {
            if(publishableKey.Length==0) throw new Exception("Verbind eerst Supabase via Beheer.");
            return publishableKey;
        }
    }
    static void RestoreSavedProject() {
        string key=PublicProjectConfig.ReadForApp();
        if(key.Length>0) RestoreSavedProject(PublicProjectConfig.UserDirectory);
    }
    static void RestoreSavedProject(string directory) {
        string key=PublicProjectConfig.ReadInstalled(directory);
        if(key.Length==0) return;
        int revision;
        lock(ConnectionGate) {
            if(ConnectionChecking || publishableKey.Length>0) return;
            revision=++connectionRevision; ConnectionChecking=true; ConnectionMessage="";
        }
        ThreadPool.QueueUserWorkItem(delegate {
            string message="";
            try { ReadRows(TableRequest("GET","?select=id,title,content,source&limit=1",null,key)); }
            catch(Exception ex) { message="Opgeslagen verbinding kon niet worden gemaakt. "+ex.Message; }
            lock(ConnectionGate) {
                if(revision!=connectionRevision) return;
                if(message.Length==0) publishableKey=key;
                ConnectionMessage=message; ConnectionChecking=false;
            }
        });
    }
    static string TableRequest(string method,string query,object data,string key) {
        try {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(tableEndpoint+query);
            request.Method=method;
            request.Headers["apikey"]=key;
            request.Accept="application/json";
            request.Timeout=12000; request.ReadWriteTimeout=12000;
            if(data!=null) {
                byte[] bytes=Encoding.UTF8.GetBytes(Json.Serialize(data));
                request.ContentType="application/json";
                request.Headers["Prefer"]="return=representation";
                request.ContentLength=bytes.Length;
                using(var stream=request.GetRequestStream()) stream.Write(bytes,0,bytes.Length);
            }
            using(var response=(HttpWebResponse)request.GetResponse())
            using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)) return reader.ReadToEnd();
        } catch(WebException ex) {
            var response=ex.Response as HttpWebResponse;
            if(response!=null) {
                int code=(int)response.StatusCode;
                string detail="";
                using(response) {
                    try { using(var reader=new StreamReader(response.GetResponseStream())) detail=reader.ReadToEnd(); } catch { }
                }
                if(code==401 || code==403) throw new Exception("Supabase staat deze bewerking niet toe.");
                if(detail.Contains("23502")) {
                    try {
                        var problem=Json.Deserialize<Dictionary<string,object>>(detail);
                        if(Field(problem,"message").Contains("column \"id\"")) throw new MissingTableId();
                    } catch(MissingTableId) { throw; } catch { }
                }
                if(code==404) throw new Exception("De tabel lore_knowledge is niet gevonden.");
                throw new Exception("Supabase kon de bewerking niet uitvoeren (HTTP "+code+").");
            }
            throw new Exception("Supabase is niet bereikbaar. Controleer je internetverbinding en probeer opnieuw.");
        }
    }
    static List<Dictionary<string,object>> ReadRows(string json) {
        var result=new List<Dictionary<string,object>>();
        var items=Json.DeserializeObject(json) as IList;
        if(items==null) throw new Exception("Supabase gaf een onverwacht antwoord.");
        foreach(object item in items) {
            var row=item as Dictionary<string,object>;
            if(row!=null) {
                if(row.ContainsKey("id")) row["id"]=Convert.ToString(row["id"],CultureInfo.InvariantCulture);
                result.Add(row);
            }
        }
        return result;
    }
    static List<Dictionary<string,object>> RemoteList() {
        lock(CacheGate) {
            string key=CurrentKey();
            if(cachedRows!=null && DateTime.UtcNow<cacheUntil) return cachedRows;
            var all=new List<Dictionary<string,object>>();
            const int pageSize=500;
            while(true) {
                var page=ReadRows(TableRequest("GET","?select=id,created_at,title,content,source&order=created_at.desc,id.desc&limit="+pageSize+"&offset="+all.Count,null,key));
                all.AddRange(page);
                if(page.Count<pageSize) break;
            }
            cachedRows=all;
            cacheUntil=DateTime.UtcNow.AddSeconds(15);
            return cachedRows;
        }
    }
    static Dictionary<string,object> RemoteAdd(string title,string content,string source) {
        if(String.IsNullOrWhiteSpace(title) || title.Length>20000 || String.IsNullOrWhiteSpace(content) || content.Length>40000 || DiscordText(title+" "+content))
            throw new Exception("Vul een geldig voorbeeld zonder Discord-inhoud in.");
        string key=CurrentKey();
        string result;
        try {
            result=TableRequest("POST","",new { title=title,content=content,source=source },key);
        } catch(MissingTableId) {
            long id=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0)&Int64.MaxValue;
            if(id==0) id=1;
            result=TableRequest("POST","",new { id=id,title=title,content=content,source=source },key);
        }
        var rows=ReadRows(result);
        if(rows.Count==0) throw new Exception("Supabase bevestigde het bewaren niet.");
        ClearTableCache();
        return rows[0];
    }
    static void RemoteDelete(string value) {
        long id;
        if(!long.TryParse(value,out id) || id<1) throw new Exception("Ongeldig item.");
        TableRequest("DELETE","?id=eq."+id.ToString(System.Globalization.CultureInfo.InvariantCulture),null,CurrentKey());
        ClearTableCache();
    }
    static object ConnectionRoute(string method,Dictionary<string,object> body,out int status) {
        status=200;
        try {
            if(method=="GET") return new { ready=SupabaseReady(),checking=ConnectionChecking,message=ConnectionMessage,url=SupabaseUrl };
            if(method=="RETRY") {
                RestoreSavedProject();
                return new { ready=SupabaseReady(),checking=ConnectionChecking };
            }
            if(method=="POST") {
                string key=Field(body,"key").Trim();
                if(!PublicProjectConfig.IsPublishable(key))
                    throw new Exception("Vul je Supabase publishable key in.");
                ReadRows(TableRequest("GET","?select=id,title,content,source&limit=1",null,key));
                lock(ConnectionGate) {
                    connectionRevision++; publishableKey=key; ConnectionChecking=false; ConnectionMessage="";
                }
                ClearTableCache();
                bool saved=false;
                if(!selfTesting) {
                    try { PublicProjectConfig.WriteInstalled(PublicProjectConfig.UserDirectory,key); saved=true; }
                    catch { }
                }
                return new { ready=true,saved=saved };
            }
            if(method=="DELETE") {
                StopObserver();
                StopGoogle();
                LearningEnabled=false;
                lock(ConnectionGate) {
                    connectionRevision++; publishableKey=""; ConnectionChecking=false; ConnectionMessage="";
                }
                ClearTableCache();
                return new { ready=false };
            }
            status=404; return new { error="Niet gevonden." };
        } catch(Exception ex) { status=400; return new { error=ex.Message }; }
    }
    static object LearningRoute(Dictionary<string,object> body,out int status) {
        object enabled;
        if(!SupabaseReady() || !body.TryGetValue("enabled",out enabled) || !(enabled is bool)) {
            status=400; return new { error="Verbind eerst Supabase via Beheer." };
        }
        LearningEnabled=(bool)enabled;
        status=200; return new { enabled=LearningEnabled };
    }
    static string RowText(Dictionary<string,object> row,string key) {
        object value;
        return row.TryGetValue(key,out value) ? Convert.ToString(value) ?? "" : "";
    }
    static object SnippetRoute(string method,string path,Dictionary<string,object> body,out int status) {
        status=200;
        try {
            if(method=="GET" && path=="/api/snippets") {
                var snippets=new List<object>();
                foreach(var row in RemoteList()) {
                    string source=RowText(row,"source");
                    if(source.StartsWith("snippet:",StringComparison.Ordinal))
                        snippets.Add(new { id=RowText(row,"id"),title=RowText(row,"title"),language=source.Substring(8),code=RowText(row,"content") });
                }
                return new { snippets=snippets };
            }
            if(method=="POST" && path=="/api/snippets") {
                string title=Field(body,"title").Trim(), language=Field(body,"language").Trim(), code=Field(body,"code");
                if(title.Length==0 || title.Length>120 || language.Length==0 || language.Length>40)
                    throw new Exception("Vul alle velden in.");
                var row=RemoteAdd(title,code,"snippet:"+language);
                status=201; return new { id=RowText(row,"id") };
            }
            if(method=="DELETE" && path.StartsWith("/api/snippets/")) {
                RemoteDelete(path.Substring("/api/snippets/".Length)); return new { ok=true };
            }
            status=404; return new { error="Niet gevonden." };
        } catch(Exception ex) { status=400; return new { error=ex.Message }; }
    }
}
