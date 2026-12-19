using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

partial class CodePilotDesktop {
    static readonly HashSet<string> SearchStops=new HashSet<string>(new string[]{
        "de","het","een","en","van","voor","met","wat","hoe","dat","dit","kan","maak","mij","me","ik","in","is","op","om","te","aan","the","a","an","to","of","and","for","with","how","what","code","schrijf","geef","zoek","toon"
    });
    static HashSet<string> KnowledgeWords(string text) {
        var words=new HashSet<string>();
        foreach(Match m in Regex.Matches((text??"").ToLowerInvariant(),@"[\p{L}\p{N}_+#.]{2,}"))
            if(!SearchStops.Contains(m.Value)) words.Add(m.Value);
        return words;
    }
    static bool DiscordText(string text) { return Regex.IsMatch(text??"","discord",RegexOptions.IgnoreCase); }
    static int KnowledgeScore(HashSet<string> words,Dictionary<string,object> row) {
        var titleWords=KnowledgeWords(RowText(row,"title"));
        var textWords=KnowledgeWords(RowText(row,"content"));
        int score=0;
        foreach(string word in words) {
            if(titleWords.Contains(word)) score+=3;
            if(textWords.Contains(word)) score++;
        }
        return score;
    }
    static object KnowledgeRoute(string method,string path,Dictionary<string,object> body,out int status) {
        status=200;
        try {
            if(method=="GET" && path=="/api/knowledge") return new { entries=RemoteList() };
            if(method=="POST" && path=="/api/knowledge/add") {
                string q=Field(body,"question").Trim(), a=Field(body,"answer").Trim();
                RemoteAdd(q,a,"manual"); return new { ok=true };
            }
            if(method=="POST" && path=="/api/knowledge/delete") {
                RemoteDelete(Field(body,"id")); return new { ok=true };
            }
            if(method=="GET" && path=="/api/knowledge/legacy") {
                return new { count=LegacyRows().Count };
            }
            if(method=="POST" && path=="/api/knowledge/import") {
                var existing=new HashSet<string>();
                foreach(var row in RemoteList()) existing.Add(RowText(row,"source")+"\0"+RowText(row,"title")+"\0"+RowText(row,"content"));
                int added=0, skipped=0;
                foreach(var row in LegacyRows()) {
                    string title=RowText(row,"title"), content=RowText(row,"content"), source=RowText(row,"source");
                    if(!existing.Add(source+"\0"+title+"\0"+content)) { skipped++; continue; }
                    try { RemoteAdd(title,content,source); added++; }
                    catch(Exception ex) { return new { ok=false,added=added,skipped=skipped,error=ex.Message }; }
                }
                return new { ok=true,added=added,skipped=skipped };
            }
            status=404; return new { error="Niet gevonden." };
        } catch(Exception ex) { status=400; return new { error=ex.Message }; }
    }
    static List<Dictionary<string,object>> LegacyRows() {
        var rows=new List<Dictionary<string,object>>();
        Action<string,string,string> add=delegate(string title,string content,string source) {
            if(!String.IsNullOrWhiteSpace(title) && !String.IsNullOrWhiteSpace(content) && title.Length<=20000 && content.Length<=40000 && !DiscordText(title+" "+content))
                rows.Add(new Dictionary<string,object>{{"title",title},{"content",content},{"source",source}});
        };
        foreach(var row in Query("SELECT question,answer FROM knowledge WHERE approved=1 ORDER BY id"))
            add(RowText(row,"question"),RowText(row,"answer"),"manual");
        foreach(var row in Query("SELECT title,code,language FROM snippets ORDER BY id"))
            add(RowText(row,"title"),RowText(row,"code"),"snippet:"+RowText(row,"language"));
        foreach(var row in Query("SELECT title,content FROM screen_samples ORDER BY id"))
            add(RowText(row,"title"),RowText(row,"content"),"editor");
        return rows;
    }
    static string RankKnowledge(string prompt,List<Dictionary<string,object>> rows) {
        if(DiscordText(prompt)) return "Discord-inhoud wordt niet opgezocht of opgeslagen.";
        var words=KnowledgeWords(prompt);
        bool recent=Regex.IsMatch(prompt,@"\b(recent|recentste|laatste)\b",RegexOptions.IgnoreCase);
        var ranked=new List<KeyValuePair<int,string>>();
        foreach(var row in rows) {
            string title=RowText(row,"title"), text=RowText(row,"content");
            if(DiscordText(title+" "+text)) continue;
            int score=KnowledgeScore(words,row);
            if(score==0 && !recent) continue;
            if(text.Length>3500) text=text.Substring(0,3500);
            ranked.Add(new KeyValuePair<int,string>(score,"### "+title+"\n\n"+text));
        }
        ranked.Sort(delegate(KeyValuePair<int,string> a,KeyValuePair<int,string> b) { return b.Key.CompareTo(a.Key); });
        if(ranked.Count==0) return "Geen passende code in je eigen kennisbank gevonden. Zet Meekijken aan of voeg een voorbeeld toe bij Kennisbank.";
        var result=new StringBuilder("Gevonden in je eigen kennisbank.\n\n");
        for(int i=0;i<Math.Min(3,ranked.Count);i++) result.Append(ranked[i].Value).Append("\n\n");
        return result.ToString().Trim();
    }
    static string SearchOnline(string prompt) {
        string note;
        return SearchOnline(prompt,out note);
    }
    static string SearchOnline(string prompt,out string note) {
        note="";
        if(DiscordText(prompt)) return "Discord-inhoud wordt niet opgezocht of opgeslagen.";
        var rows=RemoteList();
        string result=RankKnowledge(prompt,rows);
        if(LearningEnabled && !Regex.IsMatch(prompt,@"\b(recent|recentste|laatste)\b",RegexOptions.IgnoreCase)) {
            var words=KnowledgeWords(prompt);
            Dictionary<string,object> best=null;
            int highest=0;
            foreach(var row in rows) {
                if(DiscordText(RowText(row,"title")+" "+RowText(row,"content"))) continue;
                int score=KnowledgeScore(words,row);
                if(score>highest) { highest=score; best=row; }
            }
            if(best!=null) {
                string text=RowText(best,"content");
                bool exists=false;
                foreach(var row in rows)
                    if(RowText(row,"source")=="learned" && RowText(row,"title")==prompt && RowText(row,"content")==text) exists=true;
                if(!exists && text.Length<=40000) {
                    try { RemoteAdd(prompt,text,"learned"); note="Zoekvraag aan voorbeeld gekoppeld."; }
                    catch(Exception) { note="Zoekvraag kon niet worden bewaard."; }
                }
            }
        }
        return result;
    }
    static void TestKnowledge() {
        var rows=new List<Dictionary<string,object>> {
            new Dictionary<string,object>{{"title","JavaScript array sorteren"},{"content","Gebruik array.sort."}}
        };
        if(!RankKnowledge("JavaScript sorteren",rows).Contains("array.sort")) throw new Exception("Zoeken mislukt.");
        if(!DiscordText("Discord")) throw new Exception("Discord-filter mislukt.");
    }
}
