using System;
using System.IO;
using System.Windows.Forms;

partial class CodePilotDesktop {
    static void TestPublicProjectConfig(string directory) {
        string first=Path.Combine(directory,"configured-test.exe");
        string second=Path.Combine(directory,"reconfigured-test.exe");
        string key="sb_publishable_test1234567890", next="sb_publishable_test9876543210";
        PublicProjectConfig.MakeInstaller(Application.ExecutablePath,first,key);
        if(PublicProjectConfig.ReadInstaller(first)!=key) throw new Exception("Gedeelde instelling ontbreekt.");
        PublicProjectConfig.MakeInstaller(first,second,next);
        if(PublicProjectConfig.ReadInstaller(second)!=next) throw new Exception("Bijwerken van gedeelde instelling mislukt.");
        string folder=Path.Combine(directory,"installed-config-test");
        PublicProjectConfig.WriteInstalled(folder,key);
        if(PublicProjectConfig.ReadInstalled(folder)!=key || PublicProjectConfig.IsPublishable("not-a-public-key"))
            throw new Exception("Bewaren van de openbare projectinstelling mislukt.");
    }
}
