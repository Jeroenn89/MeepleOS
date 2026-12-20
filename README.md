# MeepleOS

MeepleOS is een bordspellenapp voor het bijhouden van een collectie, spelers en gespeelde potjes. Je kunt gegevens handmatig beheren in de Blazor-website, statistieken bekijken en via Meeple Companion opdrachten in gewone taal geven. Het project laat zien hoe een webapp, een MCP-server en een AI-client dezelfde spelregels en SQLite-database gebruiken.

De website heeft pagina's voor bordspellen, uitbreidingen, spelers, potjes, statistieken en beheer. Accounts zien hun eigen collectie en gekoppelde potjes. De AI-chat en de losse consoleclient gebruiken MCP-tools om gegevens te lezen en te wijzigen. Gemini maakt een actieplan; de applicatie controleert dat plan voordat zij MCP-tools aanroept. Tavily kan ontbrekende spelinformatie en fotovoorstellen zoeken wanneer een API-sleutel is ingesteld.

## Spelcatalogus en mijn collectie

De **spelcatalogus** toont de bordspellen die een beheerder zichtbaar heeft gemaakt. Je kunt zoeken en filteren op spelersaantal, speelduur en of een spel al in je collectie staat. Met **+ Toevoegen aan mijn collectie** verschijnt een spel direct in **Mijn collectie** en is het beschikbaar voor potjes en de bestaande spelfuncties. Met **Verwijderen uit mijn collectie** kun je dit op dezelfde kaart ongedaan maken. De kaart blijft tijdens deze handeling op zijn plaats; de gekozen filters worden bij een nieuwe zoek- of filteractie opnieuw toegepast. Een spel kan niet dubbel worden toegevoegd.

Gebruikers kunnen via **Bewerken** nog steeds zelf een bordspel invoeren. MeepleOS hergebruikt een bestaand spel wanneer naam én spelgegevens overeenkomen; anders wordt een nieuw centraal record aangemaakt. Zo blijven verschillende uitvoeringen mogelijk. Nieuwe spellen worden niet automatisch in de catalogus getoond. De beheerder ziet ze via **Admin → Spelcatalogus**, kan algemene gegevens aanpassen, en kan ze tonen of verbergen. Afbeeldingen worden met het bestaande fotobeheer aangepast.

De tabel `Boardgames` bevat algemene spelgegevens, de catalogusstatus en bij nieuwe spellen het account dat het spel als eerste invoerde. In het adminoverzicht kun je op die herkomst zoeken door een accountnaam te typen en een suggestie te kiezen. Van oudere spellen is de herkomst niet betrouwbaar bekend; die krijgen **Onbekend**. `AccountBoardgames` koppelt een account aan een spel en heeft een unieke sleutel voor die combinatie. Persoonlijke foto's en bezit blijven bij die koppeling. Een spel uit de catalogus halen of uit een persoonlijke collectie verwijderen laat het centrale spel, andere collecties, uitbreidingen en gespeelde potjes bestaan. Bestaande spellen beginnen na de schema-upgrade ongepubliceerd; de beheerder kan ze gericht beoordelen.

## Technologie

- **C# en .NET 10:** applicatiecode, services en MCP-server.
- **Blazor Web App:** pagina's en interactieve onderdelen van de website. CSS en kleine JavaScript-bestanden staan in `wwwroot`.
- **Entity Framework Core en SQLite:** opslag, repositories en schema-upgrades via migraties.
- **ASP.NET Core Identity:** accounts, wachtwoorden en rollen.
- **Model Context Protocol (MCP):** de server biedt tools aan via stdio.
- **Gemini en Tavily:** taalinterpretatie en, indien nodig, zoeken naar bordspelinformatie.

## Wegwijs in de solution

```text
src/
  MeepleOS.Web/             Blazor-pagina's, webservices, routes en statische bestanden
    Components/Pages/       Pagina's per onderwerp: Admin, Boardgames, Catalog, Collection,
                            Expansions, Players, Sessions en Statistics
    Services/Accounts/      Inloggen, MCP-token, accountbeheer en activiteitenlog
    Services/Catalog/       Zoeken, tonen en beheren van de centrale spelcatalogus
    Services/Chat/          Gespreksstatus en verbinding met de AI-client
    Services/Photos/        Foto-opslag, zoeken, achtergrondtaken en gescheiden foto-endpoints
    Services/Charts/        Gegevens voor grafieken
  MeepleOS.BusinessLayer/   Validatie, spelregels, statistieken en repository-interfaces
    Services/              Bordspel-, uitbreiding-, speler-, potjes- en statistiekservices
    Contracts/             Resultaattypes en account- en potjescontracten
    Rules/                 Berekeningen, filters en regels voor potjes en statistieken
  MeepleOS.DataLayer/       EF Core-context, tabelmodellen, repositories en migraties
    Data/Models/            Tabelmodellen per onderwerp: Accounts, Boardgames, Photos,
                            Players en Sessions
    Repositories/          Lees- en schrijfcode voor potjes in aparte deelbestanden
  MeepleOS.ServerLayer/     MCP-host en tools per onderwerp in Tools/
    Infrastructure/        Accountcontext en activiteitenlog voor MCP
  MeepleOS.AiClient/        Consoleclient, planner, opdrachtverwerker en zoekcode
    Commands/              Opdrachtverwerking met aparte bestanden voor validatie, onderzoek en uitvoering
    Sources/               Spelgegevens uit bronnen halen en bronnen beoordelen
tests/                      Zelfstandige testprogramma's, JavaScript-tests en MCP-rooktest
  AiClientTests/             AI-scenario's met testdubbels in een apart bestand
tools/CloneTestDatabase/    Maakt een SQLite-kopie voor lokaal testen
```

`MeepleOS.slnx` bevat de vijf applicatieprojecten, `AiClientTests`, `WebFlows` en `CloneTestDatabase`. Andere tests onder `tests/` staan niet in de solution en moeten afzonderlijk worden gestart. De EF-migraties zijn gegenereerde geschiedenis van het schema; bewerk die niet tijdens een code-refactor.

De mappen binnen `BusinessLayer` en `DataLayer` helpen bij het vinden van een onderwerp. De bestaande C#-namespaces en publieke contracten zijn daarbij behouden. Blazor-pagina's staan per onderwerp bij elkaar; hun routes blijven in de pagina's zelf vastgelegd.

### Hoe de onderdelen samenwerken

De website en de MCP-server gebruiken de services uit `BusinessLayer`. Die services gebruiken repository-interfaces; `DataLayer` levert de EF Core-implementaties. De website roept de services voor handmatige invoer direct aan. De webroutes voor inloggen, MCP-tokens en accountbeheer staan in afzonderlijke `WebAccountEndpoints`-deelbestanden onder `Services/Accounts`. Voor de chat gebruikt de website AI-clientcode, die via een tijdelijk accounttoken een MCP-proces aanroept. De zelfstandige consoleclient gebruikt dezelfde MCP-server. Zowel de website als MCP lezen uit de SQLite-database die via `MEEPLEOS_DB_PATH` is gekozen. De website en de MCP-server voeren openstaande EF-migraties uit bij een normale start.

De `.editorconfig` legt vast dat C#-voorwaarden en lussen accolades gebruiken. Daarmee blijft de stijl ook bij nieuwe code leesbaar en consistent.

MCP-tools staan per onderwerp in `src/MeepleOS.ServerLayer/Tools`: bordspellen, uitbreidingen, spelers, potjes, accounts en statistieken. De server gebruikt **stdio**; standaarduitvoer is voor het protocol gereserveerd. De toolnamen en invoervelden zijn onderdeel van de bestaande koppeling met clients.

## Lokaal ontwikkelen

Installeer de .NET 10 SDK. Start opdrachten vanuit de projectmap. Gebruik voor handmatig testen een aparte database: `CloneTestDatabase` kopieert een bestaande SQLite-database inclusief WAL-wijzigingen en overschrijft geen bestaand doelbestand. De website vereist een expliciet databasepad. Bij een bestaande database zonder accounts kun je de bootstrap-route gebruiken. Die verwacht precies één nog ongekoppelde speler `Jeroen`.

```powershell
dotnet build MeepleOS.slnx
dotnet run --project tools/CloneTestDatabase -- data/meepleos.db data/web-test.db
$env:MEEPLEOS_DB_PATH = (Resolve-Path 'data/web-test.db').Path
$env:MEEPLEOS_BOOTSTRAP_USERNAME = 'jeroen'
$env:MEEPLEOS_BOOTSTRAP_PASSWORD = Read-Host 'Tijdelijk wachtwoord'
dotnet run --no-launch-profile --project src/MeepleOS.Web --urls http://127.0.0.1:5197
```

Open `http://127.0.0.1:5197/` en log in. Verwijder de twee bootstrap-variabelen na de eerste start uit je sessie. Gebruik ze alleen als de database nog geen accounts heeft. Voor een lege database of een andere accountinrichting is deze bootstrap-opdracht niet passend. Een beheerder kan daarna via `/accounts` accounts toevoegen. De webapp weigert een extern HTTP-adres; voor toegang vanaf een ander apparaat is HTTPS nodig.

De lokale configuratie komt vooral uit omgevingsvariabelen:

| Variabele | Gebruik |
| --- | --- |
| `MEEPLEOS_DB_PATH` | Pad naar de SQLite-database; verplicht voor de website. |
| `MEEPLEOS_ROOT` | Projectroot voor de gepubliceerde website, onder meer om de MCP-server voor chat te vinden. |
| `MEEPLEOS_BOOTSTRAP_USERNAME` / `MEEPLEOS_BOOTSTRAP_PASSWORD` | Eenmalige migratie van een bestaande database zonder accounts. |
| `GEMINI_API_KEY` | Meeple Companion en de interactieve AI-consoleclient. Handmatige webfuncties werken zonder deze sleutel. |
| `TAVILY_API_KEY` | Online spelonderzoek en fotovoorstellen. |
| `MEEPLEOS_AUTH_TOKEN` | Tijdelijk accounttoken voor een losse MCP-client. |

Bewaar sleutels en tokens buiten Git. De webchat maakt zelf een tijdelijk MCP-token voor de ingelogde gebruiker. Voor een losse client haal je na inloggen een token op via `/mcp-token`; dit is tien minuten geldig. Een wachtwoordwijziging maakt eerder uitgegeven tokens ongeldig.

### MCP-server en AI-consoleclient

Een los MCP-proces heeft `MEEPLEOS_DB_PATH` en `MEEPLEOS_AUTH_TOKEN` nodig en communiceert via stdio. Richt je MCP-client op het project `src/MeepleOS.ServerLayer`. De AI-consoleclient start dat proces zelf. Voor een snelle leescontrole zonder Gemini-sleutel:

```powershell
$env:MEEPLEOS_DB_PATH = (Resolve-Path 'data/web-test.db').Path
$env:MEEPLEOS_AUTH_TOKEN = Read-Host 'Token van /mcp-token'
dotnet run --project src/MeepleOS.AiClient -- --read-only --check-connect
```

`--read-only --list` toont bordspellen, spelers en uitbreidingen. Zonder deze opties start de interactieve client en is `GEMINI_API_KEY` nodig. De alleen-lezenstand opent SQLite zonder schrijfrechten en slaat migraties over. De consoleclient houdt zijn eigen Gemini-verzoeken bij in het genegeerde `data/gemini-requests.json`.

### Database en tests

De context staat in `src/MeepleOS.DataLayer/Data/Context`; tabelmodellen staan in `Data/Models`, repositories in `Repositories` en migraties in `Migrations`. Controleer een schema-upgrade eerst op een databasekopie. Verwijder SQLite-bestanden met de suffix `-wal` of `-shm` niet handmatig.

```powershell
dotnet build MeepleOS.slnx
dotnet run --project tests/AiClientTests
dotnet run --project tests/WebFlows
dotnet run --project tests/MigrationTest
dotnet run --project tests/ActivityLogTests
dotnet run --project tests/ChatContextTests
dotnet run --project tests/TranslatedGameTests
dotnet run --project tests/SmokeAuth
powershell -ExecutionPolicy Bypass -File tests/SmokeTest.ps1
node --test tests/collection-covers.test.js tests/photo-background.test.js
```

De testprogramma's zijn consoleapplicaties; `dotnet test` alleen voert ze niet uit. Sommige tests starten processen of gebruiken tijdelijke SQLite-databases. De rooktest controleert het MCP-protocol.

## Publicatie en Raspberry Pi

In deze repository staan geen Raspberry Pi-servicebestanden, reverseproxyconfiguratie of uitrolscript. De vorige README vermeldde dat de Pi nog niet was bijgewerkt; er is hier dus geen controleerbare productie-updateprocedure. Publiceer de website met `dotnet publish src/MeepleOS.Web -c Release` en bouw de MCP-server eveneens in Release voor de chat. Een gepubliceerde website start vanuit zijn publicatiemap met `MEEPLEOS_DB_PATH` en `MEEPLEOS_ROOT` ingesteld. Zorg op de Pi voor een passende .NET 10-runtime en HTTPS voor externe toegang. Test account- en databasemigraties eerst op een kopie van de Pi-database en zet geen lokale testdatabase over productiegegevens heen.

De applicatiegegevens zitten in SQLite; accountfoto's en fotovoorstellen worden ook daar opgeslagen. `data/` en lokale configuratiebestanden zijn genegeerd door Git. De bestaande code bevat geen automatische back-up of rollback van een productie-uitrol.
