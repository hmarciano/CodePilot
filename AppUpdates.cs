using System;
using System.Collections.Generic;
using System.Threading;
using Velopack;
using Velopack.Sources;

partial class CodePilotDesktop {
    const string ReleaseRepository="https://github.com/hmarciano/CodePilot";
    static readonly object UpdateGate=new object();
    static string updateStatus="Nog niet gecontroleerd";
    static bool updateBusy, updateReady;
    static Timer updateTimer;
    static void StartUpdateChecks() {
        CheckUpdates();
        updateTimer=new Timer(delegate { CheckUpdates(); },null,TimeSpan.FromMinutes(15),TimeSpan.FromMinutes(15));
    }
    static void CheckUpdates() {
        lock(UpdateGate) {
            if(updateBusy || updateReady) return;
            updateBusy=true; updateStatus="Controleren op updates…";
        }
        ThreadPool.QueueUserWorkItem(async delegate {
            string message;
            bool ready=false;
            try {
                var manager=new UpdateManager(new GithubSource(ReleaseRepository,null,false));
                if(!manager.IsInstalled) message="Installeer CodePilot met de nieuwe update-installer.";
                else {
                    if(manager.UpdatePendingRestart!=null) {
                        ready=true; message="Update staat klaar. Herstart CodePilot.";
                    } else {
                        var release=await manager.CheckForUpdatesAsync();
                        if(release==null) message="Je gebruikt de nieuwste gevonden versie.";
                        else {
                            lock(UpdateGate) updateStatus="Update downloaden…";
                            await manager.DownloadUpdatesAsync(release);
                            ready=true; message="Update staat klaar. Herstart CodePilot.";
                        }
                    }
                }
            } catch {
                message="Updates konden niet worden opgehaald. Controleer of de GitHub-repository en release openbaar zijn.";
            }
            lock(UpdateGate) { updateReady=ready; updateStatus=message; updateBusy=false; }
        });
    }
    static void RestartForUpdate() {
        lock(UpdateGate) {
            if(!updateReady) throw new InvalidOperationException("Er staat nog geen update klaar.");
        }
        var manager=new UpdateManager(new GithubSource(ReleaseRepository,null,false));
        var pending=manager.UpdatePendingRestart;
        if(!manager.IsInstalled || pending==null) throw new InvalidOperationException("De gedownloade update is niet meer beschikbaar.");
        manager.ApplyUpdatesAndRestart(pending);
    }
    static object UpdateRoute(string method,string path,out int status) {
        status=200;
        if(method=="POST" && path=="/api/updates/check") CheckUpdates();
        else if(method!="GET" || path!="/api/updates") { status=404; return new { error="Niet gevonden." }; }
        lock(UpdateGate) return new { status=updateStatus,busy=updateBusy,ready=updateReady,repository=ReleaseRepository };
    }
}
