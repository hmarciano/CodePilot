# CodePilot Studio

Windows-desktopapp voor CodePilot Studio. De bronbestanden en de webinterface staan in deze map. De bijbehorende bibliotheken staan in `vendor.zip`.

## Bouwen en publiceren

Elke push naar `main` start **CodePilot release**. De workflow bouwt de Windows-app, voert de zelftest uit en bewaart de geteste installer en updatebestanden bij de run onder **Actions**. Het versienummer wordt automatisch `2.2.<buildnummer>`.

Daarna probeert de workflow de bestanden als GitHub-release te publiceren. Bij de eerste runs weigerde GitHub de publicatie met HTTP 403. Zolang die weigering bestaat, verschijnt er geen automatische release. De geteste bestanden blijven 30 dagen bij de Actions-run beschikbaar.

CodePilot controleert periodiek op releases en past een gedownloade update toe bij de volgende start. Oudere installaties zonder updater moeten eenmalig met de nieuwe installer worden geïnstalleerd. De eerste release staat bij **Releases**.

## Gedeelde Supabase-configuratie

Voor een gedeelde installer kan de eigenaar de Actions-variabele `CODEPILOT_SUPABASE_PUBLISHABLE_KEY` invullen met de openbare Supabase Publishable key (`sb_publishable_`). Zonder deze waarde kan de beheerder in de installer een gedeelde installer maken via **Gedeelde installer maken**.

## Lokaal bouwen

Gebruik Windows x64, de .NET Framework-compiler en de .NET 8 SDK. De workflow compileert `Build-Release.cs` samen met `PublicProjectConfig.cs` en start het programma met een versienummer. Kies voor elke lokale build een nieuw nummer.
