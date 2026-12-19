using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

partial class CodePilotDesktop {
    static string LoreSetting(string key) {
        return Convert.ToString(Query("SELECT value FROM settings WHERE key="+Quote(key))[0]["value"]);
    }
    static string LoreName() { return LoreSetting("lore_name"); }
    static object SaveTheme(Dictionary<string,object> body,out int status) {
        string theme=Field(body,"theme");
        if(theme!="light" && theme!="dark") { status=400; return new { error="Kies licht of donker." }; }
        Query("UPDATE settings SET value="+Quote(theme)+" WHERE key='theme'");
        status=200; return new { ok=true };
    }
    static string SpeedSetting() { return LoreSetting("speed"); }
    static bool FastMode() {
        string mode=SpeedSetting();
        return mode=="fast" || mode=="auto";
    }
    static int ContextSize() { return FastMode()?3072:4096; }
    static int OutputLimit() { return FastMode()?768:1024; }
    static int HistoryLimit() { return FastMode()?6:12; }
    static string AssistantInstruction() {
        return "Je bent "+LoreName()+", een behulpzame programmeerassistent. Antwoord in de taal van de gebruiker.";
    }
    static object SaveLore(Dictionary<string,object> body,out int status) {
        string name=Field(body,"name").Trim(), speed=Field(body,"speed");
        if(name.Length<1 || name.Length>32 || !Regex.IsMatch(name,@"\A[\p{L}\p{N} ._-]+\z") ||
           (speed!="auto" && speed!="fast" && speed!="balanced")) {
            status=400; return new { error="Kies een naam van maximaal 32 tekens en een geldige snelheid." };
        }
        Query("UPDATE settings SET value="+Quote(name)+" WHERE key='lore_name'");
        Query("UPDATE settings SET value="+Quote(speed)+" WHERE key='speed'");
        status=200; return new { ok=true };
    }
    static void TestLoreProfile() {
        if(LoreName()!="CodePilot" || !FastMode() || ContextSize()!=3072)
            throw new Exception("Het standaardprofiel klopt niet.");
        int status;
        SaveLore(new Dictionary<string,object>{{"name","CodePilot"},{"speed","balanced"}},out status);
        if(status!=200 || FastMode() || OutputLimit()!=1024) throw new Exception("Snelheidsmodus mislukt.");
        SaveLore(new Dictionary<string,object>{{"name","CodePilot"},{"speed","auto"}},out status);
        if(status!=200 || !FastMode()) throw new Exception("Automatische snelheid mislukt.");
    }
}
