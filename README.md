# moodleskema.exe

Et lille ikon ved uret i Windows, der viser din næste time, dit lokale og dine deadlines fra Moodle.

Version 1.0.0 · Windows 10 og 11 · data fra din egen Moodle-kalender · ingen login, ingen konto

Uofficiel app. Den læser kun den kalender, du selv eksporterer fra Moodle.

## Hvad den gør

- **Ikonet** viser timen for din næste undervisning i dag (fx **10**). Det er lilla, når der er mere undervisning i dag, orange kort før en time, grønt med **nu** under en time, rødt med **!** når en deadline er under et døgn væk, og gråt med **–**, når du har fri resten af dagen.
- **Klik på ikonet** for et panel med det, der foregår nu eller kommer næste, med tid og lokale, resten af dagens timer, næste skoledag og dine deadlines de næste 7 dage.
- **Hold musen over ikonet** for næste time og lokale.
- **Windows giver besked** før hver time (15 minutter før som standard), når en time bliver flyttet, aflyst eller skifter lokale, når der kommer en ny time eller deadline, og når en deadline er under et døgn væk.

## Installation

Hent `moodleskema.exe` under [Releases](https://github.com/Bilmpz/moodleskema.exe/releases), og dobbeltklik. Der er intet at installere.

Første gang viser Windows måske "Windows beskyttede din pc", fordi filen ikke er signeret. Klik **Flere oplysninger** og derefter **Kør alligevel**.

## Forbind din kalender

1. Gå til Moodle → **Kalender** → **Importér eller eksportér kalendere** → **Eksportér kalender**.
2. Vælg alle begivenheder og den længste periode (**Recent and next 60 days**).
3. Tryk **Hent kalender-URL** (**Get calendar URL**), og kopiér linket.
4. Højreklik på ikonet → **Indstillinger**, indsæt linket, og tryk **Test** og derefter **Gem**.

På AAU ligger skemaet i Moodle-kalenderen, så kalenderen viser både undervisning og afleveringer. Mangler en time, så tjek, at du er tilmeldt kurset eller rummet i Moodle.

Linket er personligt. Moodleskema gemmer det krypteret for din Windows-bruger i `%APPDATA%\Moodleskema` og skriver det aldrig i loggen.

Ikonet kan være gemt under pilen ved uret. Træk det ud på proceslinjen, så det altid er synligt. Moodleskema starter selv med Windows. Det slås fra i højrekliksmenuen.

## Indstillinger

| Indstilling | Standard |
| --- | --- |
| Besked før hver time | 15 minutter før |
| Besked ved flyttet, aflyst eller nyt lokale | til |
| Besked når en deadline er under et døgn væk | til |
| Deadlines i panelet | 7 dage frem |

Kalenderen hentes hvert kvarter, og når computeren vågner. Ikon og påmindelser opdateres hvert halve minut ud fra det, der allerede er hentet.

## Byg selv

Kræver .NET 8 SDK.

```powershell
dotnet test tests/Moodleskema.Tests/Moodleskema.Tests.csproj --filter "Category!=Live"
dotnet publish src/Moodleskema/Moodleskema.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

Testen mod din rigtige kalender kører kun, når linket er sat:

```powershell
$env:MOODLESKEMA_ICS_URL = "<dit kalenderlink>"; dotnet test tests/Moodleskema.Tests/Moodleskema.Tests.csproj --filter "Category=Live" --logger "console;verbosity=detailed"
```

Et tag som `v1.0.0` bygger `moodleskema.exe` og lægger den under Releases.

## Licens

MIT
