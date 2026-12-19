using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

static class PublicProjectConfig {
    static readonly byte[] Marker=Encoding.ASCII.GetBytes("CP_PUBLIC_CFG_V1");
    const string FileName="codepilot-publishable.txt";
    public static string UserDirectory {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodePilot"); }
    }
    public static string ReadForApp() {
        string key=ReadInstalled(UserDirectory);
        if(key.Length>0) return key;
        key=ReadInstalled(AppDomain.CurrentDomain.BaseDirectory);
        if(key.Length==0) key=ReadInstalled(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","CodePilot Studio"));
        if(key.Length>0) {
            try { WriteInstalled(UserDirectory,key); } catch { }
        }
        return key;
    }
    public static bool IsPublishable(string key) {
        return key!=null && Regex.IsMatch(key,@"\Asb_publishable_[A-Za-z0-9_-]{8,480}\z");
    }
    public static string ReadInstalled(string directory) {
        try {
            string path=Path.Combine(directory,FileName);
            if(!File.Exists(path)) return "";
            string key=File.ReadAllText(path,Encoding.UTF8).Trim();
            return IsPublishable(key) ? key : "";
        } catch { return ""; }
    }
    public static void WriteInstalled(string directory,string key) {
        if(!IsPublishable(key)) throw new Exception("Gebruik een Supabase Publishable key.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory,FileName),key,new UTF8Encoding(false));
    }
    static long PayloadStart(FileStream stream,out string key) {
        key="";
        long length=stream.Length;
        if(length<Marker.Length+4) return length;
        stream.Position=length-Marker.Length;
        byte[] marker=new byte[Marker.Length];
        if(stream.Read(marker,0,marker.Length)!=marker.Length) return length;
        for(int i=0;i<marker.Length;i++) if(marker[i]!=Marker[i]) return length;
        stream.Position=length-Marker.Length-4;
        int size;
        using(var reader=new BinaryReader(stream,Encoding.UTF8,true)) size=reader.ReadInt32();
        if(size<1 || size>500 || length<Marker.Length+4+size) return length;
        long start=length-Marker.Length-4-size;
        stream.Position=start;
        byte[] bytes=new byte[size];
        if(stream.Read(bytes,0,size)!=size) return length;
        string value=Encoding.UTF8.GetString(bytes);
        if(!IsPublishable(value)) return length;
        key=value;
        return start;
    }
    public static string ReadInstaller(string path) {
        using(var file=File.OpenRead(path)) {
            string key;
            PayloadStart(file,out key);
            return key;
        }
    }
    public static void MakeInstaller(string source,string destination,string key) {
        if(!IsPublishable(key)) throw new Exception("Gebruik een Supabase Publishable key.");
        if(String.Equals(Path.GetFullPath(source),Path.GetFullPath(destination),StringComparison.OrdinalIgnoreCase))
            throw new Exception("Kies een andere bestandsnaam.");
        using(var input=File.OpenRead(source)) {
            string previous;
            long originalLength=PayloadStart(input,out previous);
            input.Position=0;
            using(var output=File.Create(destination)) {
                byte[] buffer=new byte[81920];
                long remaining=originalLength;
                while(remaining>0) {
                    int count=input.Read(buffer,0,(int)Math.Min(buffer.Length,remaining));
                    if(count==0) throw new EndOfStreamException();
                    output.Write(buffer,0,count); remaining-=count;
                }
                byte[] bytes=Encoding.UTF8.GetBytes(key);
                output.Write(bytes,0,bytes.Length);
                using(var writer=new BinaryWriter(output,Encoding.UTF8,true)) {
                    writer.Write(bytes.Length); writer.Write(Marker);
                }
            }
        }
    }
}
