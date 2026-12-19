# CodePilot Studio

Windows-desktopapp voor CodePilot Studio. De bronbestanden en de webinterface
staan in deze map. De bijbehorende bibliotheken staan in `vendor.zip`.

## Automatisch publiceren

Elke push naar `main` start de workflow **CodePilot release**. Die bouwt de app,
voert de zelftest uit en publiceert een GitHub-release met de installer en
updatebestanden. Het versienummer wordt automatisch `2.2.<buildnummer>`.
Een mislukte build of test wordt niet gepubliceerd. Bekijk het resultaat onder
**Actions** op GitHub en de bestanden onder **Releases**.

CodePilot controleert periodiek op releases en past een gedownloade update toe
bij de volgende start. Oudere installaties zonder updater moeten eenmalig met
de nieuwe installer worden geïnstalleerd.

## Gedeelde Supabase-configuratie

Voor een gedeelde installer kan de eigenaar op GitHub een Actions-variabele
`CODEPILOT_SUPABASE_PUBLISHABLE_KEY` invullen met de Supabase Publishable key.
Gebruik hiervoor uitsluitend de openbare `sb_publishable_`-waarde. De build neemt
die op in de installer. Zonder deze variabele kan de eigenaar in de installer
zelf een gedeelde installer maken via **Gedeelde installer maken**.

## Lokaal bouwen

Gebruik Windows x64, de .NET Framework-compiler en de .NET 8 SDK. De workflow
compileert `Build-Release.cs` samen met `PublicProjectConfig.cs` en start het
programma met het versienummer als argument. De uitvoer staat in
`build/2.2.1` en `releases/2.2.1`. Kies een nieuw versienummer voor een volgende
lokale build.
