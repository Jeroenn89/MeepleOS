# MeepleOS

MeepleOS beheert lokaal bordspellen, spelers en gespeelde potjes via een MCP-server. Het project gebruikt C#/.NET 10, de officiële MCP C# SDK, Entity Framework Core en SQLite. Statistieken worden op aanvraag berekend uit de geregistreerde potjes.

## Structuur

- `src/MeepleOS.ServerLayer`: MCP-host en twintig tools. De host gebruikt stdio.
- `src/MeepleOS.AiClient`: interactieve Gemini-consoleclient die de bestaande stdio-tools aanroept.
- `src/MeepleOS.Web`: responsive Blazor Web App met dashboard, collectie, profielen, potjes, statistieken, invoer en AI-chat.
- `src/MeepleOS.BusinessLayer`: businesslogica, validatie en opslaginterfaces, zonder afhankelijkheid van EF Core.
- `src/MeepleOS.DataLayer`: EF Core-datalaag met `Data/Models` voor tabelmodellen, `Data/Context` voor de databasecontext, plus repositories en migraties.
- `tests/SmokeTest.ps1`: lokale protocoltest met een tijdelijke database en een tijdelijk MCP-account.
- `tests/MigrationTest`: controleert een upgrade van het bestaande SQLite-schema met bewaarde gegevens.
- `tests/WebFlows`: controleert de handmatige lees-, filter-, profiel- en schrijfstromen op een tijdelijke database.

## Webcode lezen

In `src/MeepleOS.Web/Components` staat de HTML-achtige opmaak in `.razor`-bestanden. De bijbehorende velden, filters en laad- en opslagmethoden staan in de gelijknamige `.razor.cs`-bestanden. `Components/Pages/Manage.razor.cs` bevat de handmatige invoer voor bordspellen, uitbreidingen, spelers en potjes. De eigen vormgeving staat in `wwwroot/app.css`; de gekopieerde bestanden onder `wwwroot/lib` zijn externe Bootstrap-bestanden. `Program.cs` regelt de start, databaseverbinding en dependency injection.

## Website lokaal starten

De website vereist altijd een expliciet databasepad. Een lege testdatabase bevat de spellen en spelers van de normale MCP-server niet. Maak daarom een aparte testkopie met de SQLite-back-upfunctie; die neemt ook wijzigingen uit het WAL-bestand mee en leest de bron alleen. De kopieeropdracht weigert een bestaand doelbestand te overschrijven. `data\meepleos.db` wordt niet gewijzigd.

```powershell
Set-Location X:\MeepleOS
dotnet build MeepleOS.slnx -c Release
if (-not (Test-Path 'data\web-chat-test.db')) {
    dotnet run -c Release --project tools\CloneTestDatabase -- data\meepleos.db data\web-chat-test.db
}
$env:MEEPLEOS_DB_PATH = 'X:\MeepleOS\data\web-chat-test.db'
$env:MEEPLEOS_BOOTSTRAP_USERNAME = 'jeroen'
$securePassword = Read-Host 'Nieuw accountwachtwoord (minimaal 12 tekens, hoofdletter, kleine letter, cijfer en symbool)' -AsSecureString
$env:MEEPLEOS_BOOTSTRAP_PASSWORD = [System.Net.NetworkCredential]::new('', $securePassword).Password
Remove-Variable securePassword
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run -c Release --no-build --no-launch-profile --project src\MeepleOS.Web --urls http://127.0.0.1:5197
```

Open op de computer `http://127.0.0.1:5197/`. Je wordt doorgestuurd naar `/login`. De eerste start maakt een Identity-account aan, koppelt de bestaande speler Jeroen op naam en koppelt alle bestaande bordspellen en potjes uit deze **testkopie** aan dat account. De kopieeropdracht weigert een bestaand doelbestand te overschrijven. Gebruik de bootstrap-variabelen alleen bij de eerste start; verwijder ze daarna uit de PowerShell-sessie met `Remove-Item Env:MEEPLEOS_BOOTSTRAP_USERNAME,Env:MEEPLEOS_BOOTSTRAP_PASSWORD`. Extra accounts kun je als beheerder via `/accounts` aanmaken en desgewenst aan een bestaande speler koppelen. Het daar ingestelde tijdelijke wachtwoord kan de nieuwe gebruiker na inloggen via `Wachtwoord wijzigen` in het menu vervangen. Daarvoor is het huidige wachtwoord vereist. De website en haar MCP-kindproces gebruiken hetzelfde databasepad. `GEMINI_API_KEY` is voor de website optioneel; zonder sleutel blijven alle handmatige functies beschikbaar. De AI-chat gebruikt server-side Gemini 3.5 Flash-Lite. Stel de sleutel, indien gewenst, alleen in de huidige PowerShell-sessie in:

Een tweede `dotnet run` kan niet bouwen zolang een eerdere `MeepleOS.Web.exe` nog dezelfde Debug- of Release-bestanden gebruikt. Stop de vorige instantie met Ctrl+C in het bijbehorende terminalvenster voordat je opnieuw bouwt of start. Bij een achtergebleven instantie toont `Get-Process MeepleOS.Web` de proces-ID's.

Bij een bestaande database controleren de website en MCP-server eerst of er werkelijk EF-migraties openstaan. Een gewone start neemt daardoor geen migratievergrendeling. Sluit DB Browser for SQLite voordat je een schema-upgrade uitvoert en werk voor inspecties liever op een SQLite-back-upkopie. Verwijder `-wal` en `-shm` nooit handmatig; zij kunnen nog niet-gecheckpointte gegevens bevatten.

```powershell
$secureKey = Read-Host 'Gemini API-sleutel' -AsSecureString
$env:GEMINI_API_KEY = [System.Net.NetworkCredential]::new('', $secureKey).Password
Remove-Variable secureKey
```

Voor toegang vanaf een telefoon is HTTPS vereist; de webapp weigert een niet-lokaal HTTP-adres. De vroegere instelling `MEEPLEOS_WEB_PASSWORD` wordt niet meer gebruikt.

Een gepubliceerde Release-versie start je vanuit de publicatiemap. Bouw eerst ook de MCP-server in Release voor de AI-chat:

```powershell
Set-Location X:\MeepleOS
dotnet build src\MeepleOS.ServerLayer -c Release
dotnet publish src\MeepleOS.Web\MeepleOS.Web.csproj -c Release -o data\web-publish
$env:MEEPLEOS_DB_PATH = 'X:\MeepleOS\data\web-chat-test.db'
$env:MEEPLEOS_ROOT = 'X:\MeepleOS'
$env:ASPNETCORE_ENVIRONMENT = 'Production'
Set-Location X:\MeepleOS\data\web-publish
dotnet MeepleOS.Web.dll --urls http://127.0.0.1:5198
```

Open dan `http://127.0.0.1:5198/`. Start de DLL vanuit deze map, zodat de website de gepubliceerde CSS- en Blazor-bestanden en de bijbehorende configuratie laadt.

Start de lokale en gepubliceerde website niet tegelijk met hetzelfde testdatabasebestand. Gebruik voor een tweede instantie een andere testkopie. Gebruik de echte database pas als je bewust van test naar productie overstapt.

De pagina's zijn: `/` (dashboard), `/games` en `/games/{id}` (bordspellen en spelprofiel), `/players` en `/players/{id}` (spelers), `/sessions` en `/sessions/{id}` (potjes), `/statistics` (combineerbare filters), `/updates` (gedateerde updates en patches), `/manage` (toevoegen, wijzigen en bevestigd verwijderen) en `/chat` (AI). Onder **Account** staat de ingelogde gebruikersnaam; beheerders zien op `/accounts` alle accounts en kunnen namen en wachtwoorden beheren en nog ongekoppelde spelers koppelen. Alle functies zijn op telefoon en desktop beschikbaar. De AI-chat vraagt voor verwijderingen en wijzigingen een extra bevestiging; de bestaande opdrachtverwerker voorkomt dubbele AI-registraties met hetzelfde spel, dezelfde datum en dezelfde deelnemers en meldt reeds opgeslagen deelstappen.

`Boardgames` is de gezamenlijke catalogus. `AccountBoardgames` bevat uitsluitend bezit; gespeelde spellen zijn zichtbaar via gekoppelde potjes. Het bordspellenoverzicht markeert niet-bezeten spellen en kan ze verbergen. Het spelrad gebruikt alleen bezit. Via de profielknop of MCP-tool `add_boardgame_to_collection` wordt een gespeeld spel alsnog bezit. `add_boardgame` hergebruikt een bestaande catalogustitel. Bestaande collectiekoppelingen worden niet automatisch verwijderd, omdat hun herkomst niet eenduidig vaststaat.

Op een spelerprofiel kan het ingelogde account een profielfoto toevoegen, vervangen of verwijderen. Voor het opslaan kan de foto in een rond kader worden verschoven en ingezoomd. MeepleOS bewaart de uitsnede als een afbeelding van 512 × 512 pixels. Afbeeldingen tot 25 MB kunnen worden gekozen. De foto staat op de koppeling tussen account en speler (`AccountPlayers`), zodat verschillende accounts voor dezelfde speler elk een eigen foto zien, ook in de rivaliteitskaarten. Zonder foto verschijnt de beginletter.

Op een bordspelprofiel kan ieder account optioneel een eigen afbeelding van de doos toevoegen, wijzigen of verwijderen. De browser verkleint de gekozen afbeelding voor opslag; op de collectiekaart staat een kleine afbeelding naast de naam en op het profiel een grotere. Zonder afbeelding blijft de gewone kaart zichtbaar; de namenweergave toont geen afbeeldingen. Afbeeldingen worden per account in `AccountBoardgames` opgeslagen en Meeple Companion zoekt geen afbeeldingen bij het toevoegen van een spel.

Wanneer MeepleCompanion een voor het account onbekend bordspel aan de collectie toevoegt, zoekt hij eerst op exacte titel in de gedeelde catalogus. Een treffer gebruikt de bestaande spelgegevens en maakt alleen een nieuwe collectiekoppeling; pas bij een ontbrekende titel kan de online zoekroute starten.

Bij een duidelijk genoemde nieuwe deelnemer voegt de AI-chat eerst die speler toe en gebruikt daarna het nieuwe ID voor het potje. Bij een onbekend bordspel gebruikt de chat eerst eventuele spelersaantallen en speelduur uit je opdracht. Als gegevens ontbreken en `TAVILY_API_KEY` is ingesteld, zoekt hij eerst vrij op de opgegeven naam met `bordspel` of `dobbelspel`, zonder aanhalingstekens. Een volledige, passende bron van een uitgever of bordspellendatabase volstaat om het spel meteen toe te voegen, onder de officiële Nederlandse titel en met bronvermelding. Als het eerste fragment onvolledig is, zoekt hij opnieuw op de officiële titel uit die bron. `en` en `&` tellen als dezelfde titel. De opdrachtverwerker controleert de gevonden getallen tegen de zoekresultaten voordat hij de bestaande MCP-tools laat schrijven. Een bekend spel of een nieuw spel met alle gegevens in je opdracht veroorzaakt geen Tavily-verzoek. Bij ontbrekende of onbevestigde gegevens vraagt de chat gericht door. Een kort antwoord op die vervolgvraag wordt bij de oorspronkelijke opdracht gevoegd; een nieuwe zelfstandige opdracht begint opnieuw. Met `annuleer` wis je de openstaande vervolgvraag. De opdrachtverwerker controleert het hele plan vóór de eerste schrijfactie; de alleen-lezenstand voegt nooit gegevens toe.

De webchat leest `TAVILY_API_KEY` uit de serveromgeving. Laat de sleutel daar staan en zet `MEEPLEOS_DB_PATH` bij het testen uitsluitend op een aparte testkopie. Tavily Search gebruikt geen Extract, Research, automatische parameterkeuze of betaalde fallback. Als zoeken geen betrouwbaar volledig resultaat geeft, wordt niets voor dat bordspel opgeslagen. Een opdracht gebruikt normaal één Gemini-verzoek; bij onvolledige zoekresultaten kan een tweede verzoek nodig zijn om de bronnen in het plan te verwerken. Er is geen automatische herhaling bij een Tavily-limiet.

Op `/games/photos` kan een ingelogde gebruiker met `TAVILY_API_KEY` eenmalig alle spellen zonder afbeelding in een zoektaak zetten. De taak draait op de server, bewaart de voortgang in SQLite en blijft na het sluiten van de pagina of een herstart doorgaan. MeepleOS heeft geen eigen dag- of maandlimiet voor deze taak; als Tavily een limiet meldt, pauzeert de taak. YouTube-bronnen worden uitgesloten. MeepleOS haalt gevonden afbeeldingen eerst zelf op en bewaart alleen bereikbare PNG-, JPEG- en WebP-afbeeldingen als tijdelijke voorstellen. De voorbeeldweergave en het toepassen gebruiken deze opgeslagen kopie, zodat externe hotlinkblokkades geen kapotte afbeeldingen of latere 403-fouten veroorzaken. Oude voorstellen worden bij een herstart gecontroleerd zonder nieuwe Tavily-zoekopdracht. Resultaten hebben een bronlink en worden pas na een keuze als foto op het eigen account opgeslagen; de tijdelijke kopieën worden dan verwijderd. Handmatig ingestelde foto's worden niet overschreven. Afbeeldingen van externe sites hebben mogelijk gebruiksbeperkingen; controleer de bron voordat je er een kiest. Zonder passend voorstel kan een foto nog steeds handmatig worden toegevoegd.

Bij de afbeeldingsknoppen op een bordspelprofiel verwijdert een klein gum-icoon een egale, vanaf de rand verbonden witte achtergrond. Het resultaat wordt als transparante PNG naast het origineel getoond en pas met `Bewaren` opgeslagen. Annuleren behoudt de bestaande foto; bewaren vervangt die foto in het eigen account.

De bordspelcollectie toont eerst 24 kaarten en voegt er bij het scrollen telkens 24 toe. De collectie leest voor de omslagen alleen aanwezige spel-ID's; elke zichtbare afbeelding wordt apart en accountgebonden via `/games/cover/{id}` opgehaald. Daardoor worden de fotoblobs niet als één groot Blazor-bericht geladen. De namenweergave haalt geen omslagen op.

De automatische fotoselectie zoekt specifiek naar een bordspeldoos en gebruikt de afbeeldingsbeschrijving en bestandsnaam om andere spellen en speelscènes uit te sluiten. Per bron worden meerdere afbeeldingen geprobeerd, zodat een geblokkeerde link niet meteen het hele resultaat afwijst. Ook afbeeldingen zonder bronpagina kunnen als voorstel verschijnen wanneer hun eigen beschrijving duidelijk de juiste speldoos noemt. Bij JPEG en PNG krijgt een egale achtergrond voorrang; andere bereikbare beelden, waaronder WebP, blijven ter beoordeling beschikbaar. De uiteindelijke keuze blijft bij de gebruiker. Spellen zonder voorstel kunnen op de afbeeldingenpagina opnieuw worden gezocht.

Test de functie met een nieuw spel in de testdatabase via `/chat`, bijvoorbeeld `Voeg bordspel Cascadia toe.` Controleer daarna op `/games` of minimum, maximum en speelduur zijn opgeslagen. Vraag vervolgens hetzelfde spel opnieuw op: dat gebruikt de database en zoekt niet opnieuw. Wil je ook een potje testen, noem dan de deelnemers, winnaar en datum, bijvoorbeeld `Ik speelde Cascadia op 2026-11-12 met Pallas; ik won.` `ik` verwijst naar Jeroen. De geautomatiseerde AI-tests hieronder gebruiken een gemockte Tavily-respons en versturen geen echte API-verzoeken.

Een duidelijke tikfout van maximaal één teken in een unieke bestaande spelnaam, zoals `munckin` voor `Munchkin`, wordt in de chat naar de catalogusnaam omgezet. Als meerdere spellen passen, vraagt de chat om verduidelijking.

Controle zonder echte Gemini-verzoeken:

```powershell
dotnet run -c Release --project tests\WebFlows\WebFlows.csproj
dotnet run -c Release --project tests\AiClientTests\AiClientTests.csproj
```

De Raspberry Pi is nog niet bijgewerkt. Test de accountmigratie later eerst op een kopie van de Pi-database. Voor uitrol zijn de .NET 10-runtime voor Linux ARM64, een HTTPS-reverseproxy en afgeschermde database- en sleutelbestanden nodig. Kopieer geen lokale testdatabase naar de Pi.

De tools roepen services in `MeepleOS.BusinessLayer` aan. Die services valideren invoer en gebruiken opslaginterfaces. `MeepleOS.DataLayer` implementeert die interfaces met SQLite. De host registreert de implementaties via dependency injection.

## Bouwen en starten

```powershell
dotnet build MeepleOS.slnx
```

Start de website met een expliciet databasepad zoals hierboven. De MCP-server gebruikt stdio en weigert te starten zonder `MEEPLEOS_AUTH_TOKEN`; de webchat verzorgt dit automatisch. De website voert openstaande EF-migraties uit. Gebruik bij de eerste test uitsluitend een kopie van de lokale database.

Voor een lokale test:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/SmokeTest.ps1
dotnet run --project tests/MigrationTest/MigrationTest.csproj
```

## Gemini-consoleclient

Bouw de oplossing en stel de sleutel alleen in voor de huidige PowerShell-sessie:

```powershell
$secureKey = Read-Host 'Gemini API-sleutel' -AsSecureString
$env:GEMINI_API_KEY = [System.Net.NetworkCredential]::new('', $secureKey).Password
Remove-Variable secureKey
dotnet build MeepleOS.slnx
$env:MEEPLEOS_AUTH_TOKEN = Read-Host 'MCP-token van /mcp-token na inloggen (10 minuten geldig)'
dotnet run --no-build --project src/MeepleOS.AiClient
```

De sleutel wordt niet naar een bestand geschreven of gelogd. Bewaar hem niet in Git. De client gebruikt `gemini-3.5-flash-lite`.

Je echte collectie veilig bekijken, zonder Gemini-sleutel of wijzigingen aan de database:

```powershell
dotnet build MeepleOS.slnx -c Release --no-restore
$env:MEEPLEOS_DB_PATH = (Resolve-Path 'data\meepleos.db').Path
$env:MEEPLEOS_AUTH_TOKEN = Read-Host 'MCP-token van /mcp-token na inloggen (10 minuten geldig)'
dotnet run -c Release --no-build --project src/MeepleOS.AiClient -- --read-only --list
```

`--list` toont bordspellen, spelers en uitbreidingen van het ingelogde account. `--read-only` laat de MCP-server SQLite alleen-lezen openen, slaat migraties over en blokkeert alle schrijfacties in de client. Voor interactieve vragen gebruik je dezelfde opdracht zonder `--list`, met `GEMINI_API_KEY` ingesteld. `--check-connect` controleert alleen MCP-leestools en heeft geen Gemini-sleutel nodig, maar wel een MCP-token.

Per opdracht leest de client bordspellen, spelers en uitbreidingen één keer, vraagt Gemini één gestructureerd actieplan, valideert het hele plan en voert de bestaande MCP-tools in volgorde uit. Bevestigingen komen uit MCP-resultaten, zonder tweede Gemini-aanroep. Bij ontbrekende gegevens verschijnt één gerichte vraag. Na elke opdracht staat het aantal verstuurde Gemini-verzoeken; MCP-aanroepen tellen niet mee. De lokale teller staat in de genegeerde `data/gemini-requests.json` en begrenst standaard op 15 verzoeken per minuut en 500 per Amsterdamse dag. Pas dit eventueel aan met `GEMINI_RPM_LIMIT` en `GEMINI_RPD_LIMIT`. Deze teller houdt alleen verzoeken van MeepleOS bij, ook als Gemini HTTP 429 teruggeeft. Google AI Studio toont de werkelijke limiet voor je project; ander gebruik van dezelfde projectlimiet staat niet in de MeepleOS-teller. Bij HTTP 429 wordt niet automatisch opnieuw geprobeerd.

Geautomatiseerde tests gebruiken mocks en een aparte tijdelijke SQLite-database; ze verbruiken geen Gemini-verzoeken en raken `data\meepleos.db` niet:

```powershell
dotnet run --project tests/AiClientTests/AiClientTests.csproj
```

De client hergebruikt de MCP-server en diens bestaande SQLite-database. Gebruik zo nodig `MEEPLEOS_DB_PATH` om expliciet dezelfde database te kiezen. De Blazor-website hergebruikt de planner, MCP-adapter en opdrachtverwerker als aparte C#-klassen.

## Verbinden met Codex

De oude Codex-registratie met alleen een databasepad werkt niet meer: de stdio-server weigert zonder accounttoken te starten. Log in op de website en haal via `/mcp-token` een token op dat tien minuten geldig is. De webchat geeft automatisch een token van het ingelogde account door. Een wachtwoordwijziging maakt eerder uitgegeven MCP-tokens ongeldig. Een los MCP-proces moet `MEEPLEOS_DB_PATH` en `MEEPLEOS_AUTH_TOKEN` meekrijgen. Bewaar de token niet in Git of in een blijvende Codex-configuratie. Voor langdurige Codex-verbindingen is een afzonderlijke OAuth/HTTP-koppeling nodig.

Beschikbare tools:

- Account: `get_my_account` (geauthenticeerde accountnaam en gekoppelde speler).
- Bordspellen: `add_boardgame`, `get_boardgames` (bezit en gespeeld, met `isOwned`), `get_my_collection` (alleen bezit), `find_boardgame_in_catalog` (exacte titel, zonder accountgegevens), `add_existing_boardgame_to_collection`, `add_boardgame_to_collection`, `update_boardgame`, `delete_boardgame`.
- Uitbreidingen: `add_game_expansion`, `get_game_expansions`, `update_game_expansion`, `delete_game_expansion`.
- Spelers: `add_player`, `get_players`, `update_player`, `delete_player`.
- Potjes: `record_game_session`, `get_game_sessions`, `update_game_session`, `delete_game_session`.
- Statistieken: `get_player_statistics`, `get_boardgame_statistics`, `get_leaderboard`, `get_play_statistics`.

`add_player` geeft bij een bestaande naam dezelfde speler terug; hoofdletters en spaties aan het begin of einde tellen niet als verschil.

`add_game_expansion` verwacht `boardGameId`, `name` en optioneel `description`. Namen zijn per basisspel uniek, ongeacht hoofdletters. `get_game_expansions` toont ook de naam van het basisspel en kan met `boardGameId` filteren. `update_game_expansion` verwacht `id` en een `changes`-object met optioneel `name` en/of `description`; `description: null` wist de beschrijving. `delete_game_expansion` weigert uitbreidingen die in gespeelde potjes voorkomen. Een basisspel met uitbreidingen kan evenmin worden verwijderd.

`GameExpansions.BoardGameId` verwijst naar `Boardgames.Id`. `GameSessionExpansions` koppelt potjes aan hun gebruikte uitbreidingen via `GameSessionId` en `GameExpansionId`; samen vormen ze de primaire sleutel, zodat een uitbreiding maar eenmaal per potje voorkomt. Een potje mag alleen uitbreidingen van zijn eigen basisspel gebruiken. Potjes zonder uitbreidingen hebben geen koppelrijen. De koppeltabel bewaart de gegevens voor latere uitbreidingsstatistieken; die statistieken zijn nog niet geïmplementeerd.

`record_game_session` verwacht `boardGameId`, `playedAt` (bijvoorbeeld `2026-11-11`), `players` (een lijst met `playerId` en optioneel `score` en `position`) en `winnerPlayerIds` (één of meer deelnemende spelers). `notes` is optioneel. Zo kan een potje zonder scores worden opgeslagen; gedeelde winst is ook mogelijk. `get_game_sessions` accepteert optioneel `boardGameId`, `playerId`, `from` en `to`. De datums in het filter zijn inclusief.

Geef bij `record_game_session` optioneel `expansionIds` op, bijvoorbeeld `[3, 4]`. Zonder deze parameter wordt het potje zonder uitbreidingen opgeslagen. `get_game_sessions` bevat per potje een `expansions`-lijst, ook als die leeg is. De server controleert of iedere uitbreiding bestaat en bij het gekozen basisspel hoort.

Voorbeeld via Codex: vraag eerst "Welke uitbreidingen zijn er voor El Dorado?" en daarna "Voeg uitbreiding Helden toe aan El Dorado." Codex kan met `get_boardgames` het bordspel-ID bepalen en met `add_game_expansion` de uitbreiding toevoegen. Vraag vervolgens "Registreer dat Jeroen en Roan op 2026-11-11 El Dorado met Helden speelden; Jeroen won." Codex zoekt de speler- en uitbreiding-ID's op en geeft het uitbreiding-ID mee aan `record_game_session`.

## Wijzigen en verwijderen

`add_boardgame` verwacht `name`, `minPlayers`, `maxPlayers` en `estimatedMinutes`. `minPlayers` is minimaal 1. Geef voor `maxPlayers` een getal van minstens `minPlayers` op, of expliciet `null` als het spel geen vast spelersmaximum heeft. Een onbekend maximum is geen reden om `null` te gebruiken. `get_boardgames` geeft het maximum eveneens als getal of `null` terug.

`update_boardgame` verwacht `id` en een `changes`-object met `name`, `minPlayers`, `maxPlayers` en/of `estimatedMinutes`. Een weggelaten veld blijft gelijk; `maxPlayers: null` verwijdert een bestaand maximum. Bijvoorbeeld: `changes: { "maxPlayers": null }`. `update_player` verwacht `id` en `name`. De speler houdt hetzelfde ID en blijft daardoor zichtbaar in bestaande potjes.

`update_game_session` verwacht `id` en een object `changes`. Ondersteunde velden daarin zijn `boardGameId`, `playedAt`, `notes`, `players`, `winnerPlayerIds` en `playerChanges`. Weggelaten velden blijven gelijk. `notes: null` wist opmerkingen. `players` vervangt de volledige deelnemerslijst; geef dan zo nodig ook nieuwe `winnerPlayerIds` op. `playerChanges` wijzigt `score` en/of `position` van bestaande deelnemers op basis van `playerId`; een weggelaten waarde blijft gelijk en `null` wist de waarde. Gebruik `players` en `playerChanges` niet tegelijk. Een potje moet minstens één bestaande deelnemer en één deelnemende winnaar hebben. De wijziging wordt in één databasetransactie opgeslagen.

Voor uitbreidingen accepteert `changes` ook `expansionIds` (vervangt de hele lijst; `[]` maakt haar leeg), `expansionIdsToAdd` en `expansionIdsToRemove`. Laat deze velden weg om de koppelingen te behouden. Gebruik `expansionIds` niet samen met de toevoeg- of verwijdervelden. Als het basisspel wijzigt, moeten de behouden of opgegeven uitbreidingen bij het nieuwe basisspel horen. Alle wijzigingen van het potje worden in dezelfde transactie opgeslagen. Bij `delete_game_session` verdwijnen de koppelingen, terwijl de uitbreidingen geregistreerd blijven.

De drie `delete_`-tools verwachten `id` en zijn met de MCP SDK als destructief gemarkeerd. Hun beschrijvingen vragen de AI-client om vooraf bevestiging; of de client die bevestiging daadwerkelijk toont, hangt van die client af. De server blokkeert zelf het verwijderen van bordspellen en spelers die in gespeelde potjes voorkomen. `delete_game_session` verwijdert alleen het potje en zijn deelnameregistraties, en laat spelers, bordspellen en andere potjes staan.

Voorbeelden van opdrachten aan Codex:

- “Wijzig bordspel 3 met `update_boardgame`: zet `changes.estimatedMinutes` op 60.”
- “Hernoem speler 2 naar ‘Alexandra’ met `update_player`.”
- “Gebruik `update_game_session` voor potje 5 met `changes: { "notes": null, "playerChanges": [{ "playerId": 2, "score": null }] }`.”
- “Gebruik `update_game_session` voor potje 5 met `changes: { "players": [{ "playerId": 2 }, { "playerId": 4 }], "winnerPlayerIds": [4] }`.”
- “Verwijder potje 5 met `delete_game_session`, na mijn bevestiging.”

## Statistieken

De vier statistiektools accepteren dezelfde optionele periodeparameters: `year` voor een kalenderjaar; `year` met `month` voor een maand; `year` met `week` voor een ISO-week (maandag tot en met zondag); of `from` en/of `to` als inclusieve grens in `YYYY-MM-DD`-vorm. Laat alles weg voor alle geregistreerde potjes. Combineer deze periodevormen niet. Potjes buiten de periode tellen niet mee; spelers en bordspellen zonder potjes blijven met nulwaarden zichtbaar.

- `get_player_statistics`: optioneel `playerId`, `boardGameId` en periode. Geeft potjes, overwinningen en winstpercentage per speler.
- `get_boardgame_statistics`: optioneel `boardGameId` en periode. Geeft potjes, unieke spelers en alle spelers die het vaakst wonnen.
- `get_leaderboard`: optioneel `sortBy` (`wins` of `winPercentage`, standaard `wins`), `boardGameId` en periode. Geeft ook potjes per speler.
- `get_play_statistics`: optioneel `groupBy` (`week`, `month` of `year`, standaard `month`) en periode. Geeft totaal, aantallen per periode en bordspellen op volgorde van aantal potjes. Alleen periodes met potjes staan in de reeks.

De BusinessLayer telt een overwinning voor iedere deelnemer met `IsWinner = true`, ook bij een gedeelde winst. Scores en eindposities spelen daarbij geen rol. Het winstpercentage is `wins / plays × 100` en is nul bij geen potjes. Dezelfde `StatisticsService` is later rechtstreeks vanuit een website aan te roepen zonder MCP.

Voorbeelden van vragen aan Codex na het verbinden van de server:

- “Gebruik `get_player_statistics` voor speler 1 in november 2026 (`playerId=1`, `year=2026`, `month=11`).”
- “Gebruik `get_boardgame_statistics` voor bordspel 2 in ISO-week 46 van 2026 (`boardGameId=2`, `year=2026`, `week=46`).”
- “Gebruik `get_leaderboard` op winstpercentage voor bordspel 2 sinds 2026-01-01 (`sortBy=winPercentage`, `boardGameId=2`, `from=2026-01-01`).”
- “Gebruik `get_play_statistics` per maand voor 2026 (`groupBy=month`, `year=2026`).”
