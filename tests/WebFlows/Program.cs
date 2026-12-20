using System.Text.Json;
using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using MeepleOS.DataLayer.Repositories;
using MeepleOS.Web.Services;
using Microsoft.EntityFrameworkCore;
using StbImageSharp;

var path = Path.Combine(Path.GetTempPath(), $"meepleos-webflows-{Guid.NewGuid():N}.db");
var migrationPath = Path.Combine(Path.GetTempPath(), $"meepleos-expansion-ownership-{Guid.NewGuid():N}.db");
try
{
    Check(PlayDurationFilter.Matches(15, PlayDurationCategory.Short)
        && PlayDurationFilter.Matches(29, PlayDurationCategory.Short)
        && !PlayDurationFilter.Matches(30, PlayDurationCategory.Short)
        && PlayDurationFilter.Matches(30, PlayDurationCategory.Medium)
        && PlayDurationFilter.Matches(31, PlayDurationCategory.Medium)
        && PlayDurationFilter.Matches(59, PlayDurationCategory.Medium)
        && !PlayDurationFilter.Matches(60, PlayDurationCategory.Medium)
        && PlayDurationFilter.Matches(60, PlayDurationCategory.Long)
        && PlayDurationFilter.Matches(90, PlayDurationCategory.Long)
        && PlayDurationFilter.Matches(91, PlayDurationCategory.Long)
        && !PlayDurationFilter.Matches(0, PlayDurationCategory.Short)
        && PlayDurationFilter.Matches(null, PlayDurationCategory.All)
        && !PlayDurationFilter.Matches(null, PlayDurationCategory.Long),
        "speelduurcategorieën hanteren de juiste grenzen en onbekende duur");
    var durationSessions = new List<GameSessionResult>
    {
        new(1, 1, "Kort spel", new DateOnly(2026, 1, 1), null,
            [new(1, 1, "Jeroen", null, null, true), new(2, 2, "Roan", null, null, false)], []),
        new(2, 2, "Lang spel", new DateOnly(2026, 1, 2), null,
            [new(3, 1, "Jeroen", null, null, false), new(4, 2, "Roan", null, null, true)], []),
        new(3, 3, "Onbekend", new DateOnly(2026, 1, 3), null,
            [new(5, 1, "Jeroen", null, null, true)], [])
    };
    var durations = new Dictionary<int, int> { [1] = 29, [2] = 60 };
    var shortSessions = PlayDurationFilter.Apply(durationSessions, durations, PlayDurationCategory.Short);
    Check(PlayDurationFilter.Apply(durationSessions, durations, PlayDurationCategory.All).Count == 3
        && shortSessions.Select(session => session.Id).SequenceEqual([1])
        && PlayDurationFilter.Apply(durationSessions, durations, PlayDurationCategory.Long)
            .Select(session => session.Id).SequenceEqual([2]),
        "alle potjes blijven zichtbaar zonder duurfilter en onbekende duur valt buiten categorieën");
    var shortRivalry = RivalryCalculator.Calculate(1, shortSessions).Single();
    Check(shortRivalry.SharedPlays == 1 && shortRivalry.PlayerWins == 1 && shortRivalry.RivalWins == 0,
        "rivaliteit gebruikt uitsluitend potjes in de geselecteerde categorie");
    var shortStatistics = StatisticsService.CalculateFilteredStatistics(shortSessions,
        [new PlayerResult(1, "Jeroen"), new PlayerResult(2, "Roan")], null, "month");
    Check(shortStatistics.TotalPlays == 1 && shortStatistics.Wins == 1
        && shortStatistics.MostPlayedBoardgames.Single().BoardGameId == 1,
        "statistieken gebruiken uitsluitend gefilterde potjes");
    var migrationOptions = new DbContextOptionsBuilder<MeepleDbContext>()
        .UseSqlite($"Data Source={migrationPath}").Options;
    await using (var db = new MeepleDbContext(migrationOptions))
    {
        await db.Database.MigrateAsync("20261208080000_AddAccountExpansionPhotos");
        db.Users.AddRange(new MeepleUser { Id = "owned-account", UserName = "owned" },
            new MeepleUser { Id = "other-account", UserName = "other" });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("INSERT INTO Boardgames (Id, Name, MinPlayers, EstimatedMinutes, LowestScoreWins) VALUES (999, 'Bestaand spel', 2, 30, 0)");
        await db.Database.ExecuteSqlRawAsync("INSERT INTO GameExpansions (BoardGameId, Name, NormalizedName) VALUES (999, 'Bestaande uitbreiding', 'BESTAANDE UITBREIDING')");
        await db.Database.ExecuteSqlRawAsync("INSERT INTO AccountBoardgames (AccountId, BoardGameId, IsOwned, PhotoMarginsChecked) VALUES ('owned-account', 999, 1, 0), ('other-account', 999, 0, 0)");
        await db.Database.MigrateAsync();
        var ownership = await db.AccountExpansions.OrderBy(x => x.AccountId).ToListAsync();
        Check(ownership.Count == 2 && !ownership[0].IsOwned && ownership[1].IsOwned,
            "migratie neemt bestaande bezitstatus per account van het basisspel over");
        Check(!(await db.Boardgames.SingleAsync(x => x.Id == 999)).IsPublishedInCatalog
            && (await db.Boardgames.SingleAsync(x => x.Id == 999)).CreatedByAccountId is null
            && await db.AccountBoardgames.CountAsync(x => x.BoardGameId == 999) == 2,
            "catalogusmigratie behoudt bestaande collecties en publiceert spellen niet automatisch");
    }
    var coverPixels = new byte[100 * 100 * 4];
    for (var y = 35; y < 65; y++)
    {
        for (var x = 35; x < 65; x++)
        {
            var offset = (y * 100 + x) * 4;
            coverPixels[offset] = 255;
            coverPixels[offset + 3] = 255;
        }
    }

    var transparentDisplaySource = CoverDisplayImage.EncodePng(coverPixels, 100, 100);
    var croppedCover = CoverDisplayImage.CropTransparentMargins(transparentDisplaySource, "image/png");
    Check(croppedCover is not null, "transparante omslagranden worden op de server uitgesneden");
    using (var stream = new MemoryStream(croppedCover!))
    {
        var croppedInfo = ImageInfo.FromStream(stream);
        Check(croppedInfo is { Width: 38, Height: 38 }, "serveruitsnede bewaart een kleine marge rond de doos");
        stream.Position = 0;
        var croppedPixels = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        Check(croppedPixels.Data[((19 * 38 + 19) * 4)] == 255
            && croppedPixels.Data[((19 * 38 + 19) * 4) + 3] == 255,
            "uitgesneden PNG bevat de oorspronkelijke doos");
    }
    for (var index = 3; index < coverPixels.Length; index += 4)
    {
        coverPixels[index] = 255;
    }

    Check(CoverDisplayImage.CropTransparentMargins(CoverDisplayImage.EncodePng(coverPixels, 100, 100), "image/png") is null,
        "gewone omslagen blijven intact");
    Check(BoardgameCoverCandidateFilter.MatchesBoxDescription("Codenames",
        "https://example.com/images/codenames-box-front.jpg", "Codenames board game box"),
        "doosfoto met passende spelnaam wordt herkend");
    Check(!BoardgameCoverCandidateFilter.MatchesBoxDescription("Codenames",
        "https://example.com/images/other-game-box.jpg", "Other game box on Codenames page")
        && !BoardgameCoverCandidateFilter.MatchesBoxDescription("Codenames",
            "https://example.com/images/codenames-gameplay.jpg", "Codenames gameplay on table"),
        "ander spel en open spel worden geweigerd, ook op passende pagina");
    Check(BoardgameCoverCandidateFilter.MatchesBoxDescription("Codenames",
        "https://example.com/images/codenames.jpg", "Codenames board game"),
        "spelafbeelding zonder expliciet woord box blijft beoordeelbaar");
    Check(!BoardgameCoverCandidateFilter.MatchesBoxDescription("Codenames",
            "https://example.com/images/codenames-open-box.jpg", "Codenames box with all cards laid out")
        && !BoardgameCoverCandidateFilter.MatchesBoxDescription("Codenames",
            "https://example.com/images/codenames-cover.jpg", "Codenames review article with text beside image")
        && BoardgameCoverCandidateFilter.MatchesBoxDescription("Codenames",
            "https://example.com/images/codenames-box-front.jpg", "Codenames box front on a white background"),
        "open dozen en redactionele afbeeldingen vallen af, vrijstaande voorkanten blijven over");
    var linkedImages = await new BoardgamePhotoSearchWorker(null!,
        new TestHttpClientFactory(new HttpClient(new TestPhotoSearchHandler("""
            {"results":[{"title":"Codenames board game","url":"https://example.com/games/codenames",
            "images":[{"url":"https://example.com/codenames-box.jpg"},
                      {"url":"https://example.com/codenames-front.jpg"},
                      {"url":"https://example.com/codenames-gameplay.jpg"}]}]}
            """))),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<BoardgamePhotoSearchWorker>.Instance)
        .SearchAsync("Codenames", CancellationToken.None);
    Check(linkedImages.Count == 2, "meerdere passende links per bron blijven beschikbaar na een geblokkeerde download");
    var topLevelImages = await new BoardgamePhotoSearchWorker(null!,
        new TestHttpClientFactory(new HttpClient(new TestPhotoSearchHandler("""
            {"results":[],"images":[{"url":"https://example.com/codenames-box.jpg",
            "description":"Codenames board game box"}]}
            """))),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<BoardgamePhotoSearchWorker>.Instance)
        .SearchAsync("Codenames", CancellationToken.None);
    Check(topLevelImages.Single().SourceUrl == topLevelImages.Single().ImageUrl,
        "afbeelding met herkenbare titel uit algemene zoekresultaten krijgt eigen bronlink");
    var expansionSearchHandler = new TestPhotoSearchHandler("""
        {"results":[
            {"title":"Catan Seafarers expansion box","url":"https://example.com/catan-seafarers",
             "images":[{"url":"https://example.com/catan-seafarers-box.jpg"},
                       {"url":"https://example.com/catan-box.jpg","description":"Catan base game box"}]},
            {"title":"Catan board game","url":"https://example.com/catan",
             "images":[{"url":"https://example.com/catan-seafarers-alt-box.jpg"}]}
        ]}
        """);
    var expansionImages = await new BoardgamePhotoSearchWorker(null!,
        new TestHttpClientFactory(new HttpClient(expansionSearchHandler)),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<BoardgamePhotoSearchWorker>.Instance)
        .SearchExpansionAsync("Catan", "Seafarers", CancellationToken.None);
    Check(expansionImages.Count == 1 && expansionImages[0].ImageUrl.EndsWith("catan-seafarers-box.jpg")
        && expansionSearchHandler.LastRequestBody?.Contains("Catan Seafarers board game expansion") == true,
        "uitbreidingszoekopdracht bevat basisspel en uitbreiding; alleen de passende doos blijft over");
    var prefixedExpansionImages = await new BoardgamePhotoSearchWorker(null!,
        new TestHttpClientFactory(new HttpClient(expansionSearchHandler)),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<BoardgamePhotoSearchWorker>.Instance)
        .SearchExpansionAsync("Catan", "Catan: Seafarers", CancellationToken.None);
    Check(prefixedExpansionImages.Count == 1 &&
        expansionSearchHandler.LastRequestBody?.Contains("Catan Seafarers board game expansion") == true,
        "spelnaam wordt niet dubbel in de uitbreidingszoekopdracht geplaatst");
    var flatBackground = BoardgameCoverCandidateFilter.HasPlainBackground(
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "box-flat.png")));
    var tableBackground = BoardgameCoverCandidateFilter.HasPlainBackground(
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "box-table.png")));
    Check(flatBackground && !tableBackground,
        $"egale achtergrond wordt onderscheiden van tafeltextuur (vlak={flatBackground}, tafel={tableBackground})");
    var options = new DbContextOptionsBuilder<MeepleDbContext>().UseSqlite($"Data Source={path}").Options;
    IDbContextFactory<MeepleDbContext> factory = new TestFactory(options);
    await using (var db = await factory.CreateDbContextAsync())
    {
        await db.Database.MigrateAsync();
        db.Users.Add(new MeepleUser { Id = "test-account", UserName = "test" });
        await db.SaveChangesAsync();
    }
    var account = new TestAccountContext("test-account");
    var boardgames = new BoardgameService(new BoardgameRepository(factory, account));
    var playerRepository = new PlayerRepository(factory, account);
    var players = new PlayerService(playerRepository);
    var expansions = new GameExpansionService(new GameExpansionRepository(factory, account), new BoardgameRepository(factory, account));
    var sessions = new GameSessionService(new GameSessionRepository(factory, account));
    var stats = new StatisticsService(new GameSessionRepository(factory, account), playerRepository, new BoardgameRepository(factory, account));
    var game = await boardgames.AddAsync("Testspel", 2, 4, 45);
    var jeroen = await players.AddAsync("Jeroen"); var pallas = await players.AddAsync("Pallas");
    await using (var db = await factory.CreateDbContextAsync())
    {
        (await db.Players.SingleAsync(p => p.Id == jeroen.Id)).AccountId = "test-account";
        await db.SaveChangesAsync();
    }
    var legacyPlayer = await playerRepository.AddOrGetAsync("ada", "ADA");
    var lowercasePlayer = await players.AddAsync("bert");
    Check(lowercasePlayer.Name == "Bert" && (await playerRepository.GetByIdAsync(lowercasePlayer.Id))?.Name == "Bert", "nieuwe spelersnaam met hoofdletter opgeslagen");
    Check((await players.GetAllAsync()).Take(2).Select(player => player.Name).SequenceEqual(["ada", "Bert"]), "spelers alfabetisch ongeacht hoofdletters");
    Check((await players.UpdateAsync(lowercasePlayer.Id, "bram")).Name == "Bram", "gewijzigde spelersnaam met hoofdletter opgeslagen");
    var expansion = await expansions.AddAsync(game.Id, "Testuitbreiding");
    await using (var db = await factory.CreateDbContextAsync())
    {
        db.ExpansionPhotoSearches.Add(new ExpansionPhotoSearch
        {
            AccountId = "test-account",
            ExpansionId = expansion.Id
        });
        await db.SaveChangesAsync();
        Check(await db.ExpansionPhotoSearches.AnyAsync(x => x.ExpansionId == expansion.Id),
            "uitbreidingsfotozoekopdrachten worden na migratie opgeslagen");
    }
    var date = new DateOnly(2026, 11, 11);
    var session = await sessions.RecordAsync(game.Id, date, [new(pallas.Id, 30, 2), new(jeroen.Id, 42, 1)], [jeroen.Id], "Test", [expansion.Id]);
    Check((await expansions.GetAllAsync()).Single().IsOwned, "nieuwe uitbreiding staat in de eigen collectie");
    Check(!(await expansions.RemoveFromCollectionAsync(expansion.Id)).IsOwned
        && !(await expansions.GetAllAsync()).Single().IsOwned
        && (await sessions.GetByIdAsync(session.Id))!.Expansions.Single().Id == expansion.Id,
        "uitbreiding buiten de collectie blijft zichtbaar en gekoppeld aan potjes");
    Check((await expansions.AddToCollectionAsync(expansion.Id)).IsOwned,
        "uitbreiding kan opnieuw aan de collectie worden toegevoegd");
    Check((await sessions.GetPlayCountsByBoardgameAsync()).GetValueOrDefault(game.Id) == 1,
        "spelbeurten per bordspel worden in de database geteld");
    Check((await sessions.GetByIdAsync(session.Id))?.Players.Count == 2,
        "een potje is rechtstreeks op ID beschikbaar");
    Check((await sessions.GetDashboardPlaysAsync()).Single().Winners.Single().PlayerId == jeroen.Id
        && (await sessions.GetRecentAsync(6)).Single().Id == session.Id,
        "dashboard krijgt lichte speelgegevens en recente volledige potjes");
    Check(session.Players.Select(player => player.PlayerId).SequenceEqual([jeroen.Id, pallas.Id]),
        "positie 1 staat bovenaan, ook bij omgekeerde invoervolgorde");
    var originalPlayerIds = session.Players.Select(player => player.Id).ToArray();
    var changedNotes = await sessions.UpdateNotesAsync(session.Id, "  Nieuwe opmerking  ");
    Check(changedNotes.Notes == "Nieuwe opmerking"
        && changedNotes.Players.Select(player => player.Id).SequenceEqual(originalPlayerIds)
        && changedNotes.Expansions.Single().Id == expansion.Id, "opmerking bewerken behoudt deelnemers en uitbreidingen");
    Check((await sessions.UpdateNotesAsync(session.Id, null)).Notes is null, "opmerking verwijderen");
    Check((await sessions.UpdateNotesAsync(session.Id, "Opnieuw toegevoegd")).Notes == "Opnieuw toegevoegd", "opmerking toevoegen");
    var withoutExpansion = await sessions.UpdateExpansionsAsync(session.Id, []);
    Check(withoutExpansion.Expansions.Count == 0 && withoutExpansion.Notes == "Opnieuw toegevoegd"
        && withoutExpansion.Players.Select(player => player.Id).SequenceEqual(originalPlayerIds),
        "uitbreiding verwijderen behoudt opmerking en deelnemers");
    var withExpansion = await sessions.UpdateExpansionsAsync(session.Id, [expansion.Id]);
    Check(withExpansion.Expansions.Single().Id == expansion.Id, "uitbreiding toevoegen");
    Check((await sessions.GetAllAsync(game.Id, jeroen.Id, date, date)).Single().Expansions.Single().Id == expansion.Id, "potje en filters");
    Check((await stats.GetPlayerStatisticsAsync(jeroen.Id, game.Id)).Single().WinPercentage == 100, "profielstatistiek");
    Check((await stats.GetPlayStatisticsAsync("month", StatisticsPeriod.Create(year: 2026, month: 11))).TotalPlays == 1, "periode en grafiek");
    var filtered = await stats.GetFilteredStatisticsAsync(jeroen.Id, game.Id, "week", StatisticsPeriod.Create(year: 2026, week: 46));
    Check(filtered.TotalPlays == 1 && filtered.Wins == 1 && filtered.Players.Single().WinPercentage == 100 && filtered.PlaysByPeriod.Single().Plays == 1, "gecombineerde statistiekfilters");
    var automatic = await sessions.RecordAsync(game.Id, date.AddDays(1), [new(jeroen.Id, 20), new(pallas.Id, 40)]);
    Check(automatic.Players.Single(p => p.PlayerId == pallas.Id).IsWinner, "automatische winnaar uit scores");
    Check(automatic.Players.Select(player => player.PlayerId).SequenceEqual([pallas.Id, jeroen.Id]),
        "zonder posities staat de hoogste score bovenaan");
    var explicitWinner = await sessions.RecordAsync(game.Id, date.AddDays(2), [new(jeroen.Id, 20), new(pallas.Id, 40)], [jeroen.Id]);
    Check(explicitWinner.Players.Single(p => p.PlayerId == jeroen.Id).IsWinner, "expliciete winnaar krijgt voorrang");
    var sharedWinner = explicitWinner with
    {
        Id = -1,
        Players = explicitWinner.Players.Select(player => player with { IsWinner = true }).ToList()
    };
    var thirdWinner = explicitWinner with
    {
        Id = -2,
        Players = [.. explicitWinner.Players.Select(player => player with { IsWinner = false }),
            new SessionPlayerResult(-1, -1, "Derde speler", null, null, true)]
    };
    var rivalry = RivalryCalculator.Calculate(jeroen.Id,
        (await sessions.GetAllAsync(playerId: jeroen.Id)).Concat([sharedWinner, thirdWinner]))
        .Single(result => result.RivalPlayerId == pallas.Id);
    Check(rivalry.SharedPlays == 5 && rivalry.PlayerWins == 2 && rivalry.RivalWins == 1
        && rivalry.SharedWins == 1 && rivalry.OtherWins == 1,
        "rivaliteit telt gedeelde en onderlinge winst correct");
    await sessions.UpdateAsync(session.Id, JsonSerializer.SerializeToElement(new { notes = "Bijgewerkt", expansionIds = Array.Empty<int>() }));
    Check((await sessions.GetAllAsync()).Single(s => s.Id == session.Id).Expansions.Count == 0, "potje wijzigen");
    await sessions.UpdateAsync(session.Id, JsonSerializer.SerializeToElement(new { players = new[] { new { playerId = jeroen.Id, score = (int?)55, position = (int?)2 }, new { playerId = pallas.Id, score = (int?)60, position = (int?)1 } }, winnerPlayerIds = new[] { pallas.Id } }));
    var changed = (await sessions.GetAllAsync()).Single(s => s.Id == session.Id);
    Check(changed.Players.Count == 2 && changed.Players.Single(p => p.PlayerId == pallas.Id).IsWinner && changed.Players.Single(p => p.PlayerId == jeroen.Id).Score == 55, "meerdere deelnemers en winnaar wijzigen");
    Check(changed.Players.Select(player => player.PlayerId).SequenceEqual([pallas.Id, jeroen.Id]),
        "gewijzigde eindposities bepalen de volgorde");
    await expansions.UpdateAsync(expansion.Id, JsonSerializer.SerializeToElement(new { name = "Hernoemd" }));
    await players.UpdateAsync(pallas.Id, "Roan");
    await boardgames.UpdateAsync(game.Id, JsonSerializer.SerializeToElement(new { estimatedMinutes = 50 }));
    Check((await boardgames.GetAllAsync()).Single().EstimatedMinutes == 50, "bordspel wijzigen");
    Check(!(await boardgames.RemoveFromCollectionAsync(game.Id)).IsOwned
        && !(await boardgames.GetAllAsync()).Single().IsOwned
        && (await boardgames.GetCollectionAsync()).Count == 0
        && (await sessions.GetAllAsync(game.Id)).Count == 3,
        "bezit uitzetten behoudt spel en potjes");
    Check((await boardgames.AddToCollectionAsync(game.Id)).IsOwned
        && (await boardgames.GetCollectionAsync()).Single().Id == game.Id,
        "bezit weer aanzetten");
    await using (var db = await factory.CreateDbContextAsync())
    {
        db.Users.Add(new MeepleUser { Id = "roan-account", UserName = "roan" });
        (await db.Players.SingleAsync(p => p.Id == pallas.Id)).AccountId = "roan-account";
        db.AccountPlayers.Add(new AccountPlayer { AccountId = "roan-account", PlayerId = pallas.Id });
        foreach (var oldSessionId in await db.SessionPlayers.Where(p => p.PlayerId == pallas.Id).Select(p => p.GameSessionId).ToListAsync())
        {
            db.AccountGameSessions.Add(new AccountGameSession { AccountId = "roan-account", GameSessionId = oldSessionId });
        }

        await db.SaveChangesAsync();
    }
    var roanContext = new TestAccountContext("roan-account");
    var myPhotos = new PlayerPhotoService(factory, account);
    var roanPhotos = new PlayerPhotoService(factory, roanContext);
    var firstPhoto = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1 };
    var secondPhoto = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 2 };
    await myPhotos.SetAsync(pallas.Id, firstPhoto);
    string firstPlayerPhotoVersion;
    await using (var db = await factory.CreateDbContextAsync())
    {
        firstPlayerPhotoVersion = (await db.AccountPlayers.SingleAsync(x => x.AccountId == "test-account" && x.PlayerId == pallas.Id)).PhotoVersion!;
    }

    Check(!string.IsNullOrEmpty(firstPlayerPhotoVersion), "spelersfoto krijgt een cacheversie");
    Check(await roanPhotos.GetAsync(pallas.Id) is null, "foto in eigen account blijft afgeschermd");
    Check((await myPhotos.GetAvailablePlayerIdsAsync()).SetEquals([pallas.Id])
        && (await roanPhotos.GetAvailablePlayerIdsAsync()).Count == 0,
        "spelersfoto-overzicht toont alleen eigen foto's");
    await roanPhotos.SetAsync(pallas.Id, secondPhoto);
    await myPhotos.SetAsync(pallas.Id, secondPhoto);
    await using (var db = await factory.CreateDbContextAsync())
    {
        Check((await db.AccountPlayers.SingleAsync(x => x.AccountId == "test-account" && x.PlayerId == pallas.Id)).PhotoVersion != firstPlayerPhotoVersion,
            "gewijzigde spelersfoto krijgt een nieuwe cacheversie");
    }

    await myPhotos.SetAsync(pallas.Id, firstPhoto);
    Check((await myPhotos.GetAsync(pallas.Id)) == $"data:image/png;base64,{Convert.ToBase64String(firstPhoto)}"
        && (await roanPhotos.GetAsync(pallas.Id)) == $"data:image/png;base64,{Convert.ToBase64String(secondPhoto)}",
        "wijzigen van Roans foto in mijn account verandert zijn account niet");
    await myPhotos.RemoveAsync(pallas.Id);
    Check(await myPhotos.GetAsync(pallas.Id) is null && await roanPhotos.GetAsync(pallas.Id) is not null,
        "verwijderen van Roans foto in mijn account behoudt zijn foto");
    var roanSessions = new GameSessionService(new GameSessionRepository(factory, roanContext));
    var roanPlayers = new PlayerService(new PlayerRepository(factory, roanContext));
    var roanGames = new BoardgameService(new BoardgameRepository(factory, roanContext));
    var roanExpansions = new GameExpansionService(new GameExpansionRepository(factory, roanContext),
        new BoardgameRepository(factory, roanContext));
    Check(!(await roanExpansions.GetAllAsync()).Single().IsOwned
        && (await roanExpansions.AddToCollectionAsync(expansion.Id)).IsOwned
        && (await expansions.GetAllAsync()).Single().IsOwned,
        "bezit van uitbreidingen is per account gescheiden");
    await roanExpansions.RemoveFromCollectionAsync(expansion.Id);
    Check((await roanGames.GetAllAsync()).Single().Id == game.Id && !(await roanGames.GetAllAsync()).Single().IsOwned,
        "gespeeld bordspel is zichtbaar zonder bezit");
    Check((await roanGames.GetCollectionAsync()).Count == 0, "gespeeld bordspel staat niet in eigen collectie of spelrad");
    var myGamePhotos = new BoardgamePhotoService(factory, account);
    var roanGamePhotos = new BoardgamePhotoService(factory, roanContext);
    var myCover = new byte[] { 255, 216, 255, 1 };
    var roanCover = new byte[] { 255, 216, 255, 2 };
    await myGamePhotos.SetAsync(game.Id, myCover);
    string firstPhotoVersion;
    await using (var db = await factory.CreateDbContextAsync())
    {
        firstPhotoVersion = (await db.AccountBoardgames.SingleAsync(x => x.AccountId == "test-account" && x.BoardGameId == game.Id)).PhotoVersion!;
    }

    Check(!string.IsNullOrWhiteSpace(firstPhotoVersion), "bordspelfoto krijgt een cacheversie");
    Check(await roanGamePhotos.GetAsync(game.Id) is null, "bordspelfoto is per account afgeschermd");
    Check((await myGamePhotos.GetAvailableGameIdsAsync()).SetEquals([game.Id])
        && (await roanGamePhotos.GetAvailableGameIdsAsync()).Count == 0,
        "collectie leest foto-ID's zonder fotodata en per account");
    await roanGamePhotos.SetAsync(game.Id, roanCover);
    await using (var db = await factory.CreateDbContextAsync())
    {
        Check((await db.AccountBoardgames.SingleAsync(x => x.AccountId == "roan-account" && x.BoardGameId == game.Id)).PhotoVersion != firstPhotoVersion,
            "fotoversies zijn per account verschillend");
    }

    Check((await roanGamePhotos.GetAsync(game.Id)) == $"data:image/jpeg;base64,{Convert.ToBase64String(roanCover)}"
        && (await myGamePhotos.GetAsync(game.Id)) == $"data:image/jpeg;base64,{Convert.ToBase64String(myCover)}"
        && (await roanGames.GetCollectionAsync()).Count == 0,
        "eigen foto van gespeeld bordspel verandert bezit of ander account niet");
    await myGamePhotos.SetWithoutBackgroundAsync(game.Id, transparentDisplaySource);
    await using (var db = await factory.CreateDbContextAsync())
    {
        var stored = await db.AccountBoardgames.SingleAsync(x => x.AccountId == "test-account" && x.BoardGameId == game.Id);
        Check(stored.PhotoVersion != firstPhotoVersion && stored.PhotoMarginsChecked
            && stored.Photo!.SequenceEqual(croppedCover!),
            "fotobewerking bewaart de uitgesneden omslag permanent met nieuwe cacheversie");
    }
    Check(await myGamePhotos.GetAsync(game.Id) == $"data:image/png;base64,{Convert.ToBase64String(croppedCover!)}"
        && await roanGamePhotos.GetAsync(game.Id) == $"data:image/jpeg;base64,{Convert.ToBase64String(roanCover)}",
        "achtergrondbewerking verandert alleen de foto van het eigen account");
    await myGamePhotos.RemoveAsync(game.Id);
    await using (var db = await factory.CreateDbContextAsync())
    {
        Check((await db.AccountBoardgames.SingleAsync(x => x.AccountId == "test-account" && x.BoardGameId == game.Id)).PhotoVersion is null,
            "foto verwijderen wist de cacheversie");
    }

    Check(await myGamePhotos.GetAsync(game.Id) is null && await roanGamePhotos.GetAsync(game.Id) is not null,
        "foto verwijderen behoudt foto in ander account");
    await using (var db = await factory.CreateDbContextAsync())
    {
        db.Roles.Add(new Microsoft.AspNetCore.Identity.IdentityRole { Id = "admin-role", Name = "Admin", NormalizedName = "ADMIN" });
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = "test-account", RoleId = "admin-role" });
        await db.SaveChangesAsync();
    }
    var defaults = new BoardgameDefaultPhotoService(factory, account);
    var roanDefaults = new BoardgameDefaultPhotoService(factory, roanContext);
    Check((await defaults.GetSourcesAsync(game.Id)).Single().AccountId == "roan-account",
        "beheerder ziet bestaande accountfoto als bron");
    var deniedDefault = false;
    try { await roanDefaults.CopyFromAccountAsync(game.Id, "roan-account"); }
    catch (UnauthorizedAccessException) { deniedDefault = true; }
    Check(deniedDefault, "gewone speler kan geen standaardafbeelding instellen");
    await defaults.CopyFromAccountAsync(game.Id, "roan-account");
    Check((await defaults.GetStateAsync(game.Id)) == new BoardgamePhotoState(false, true)
        && (await roanDefaults.GetStateAsync(game.Id)) == new BoardgamePhotoState(true, true)
        && await roanGamePhotos.GetAsync(game.Id) is not null,
        "standaardafbeelding deelt bestaande foto zonder persoonlijke foto te wijzigen");
    await defaults.RemoveAsync(game.Id);
    var mySearch = new BoardgamePhotoSearchService(factory, account, defaults,
        Microsoft.Extensions.Logging.Abstractions.NullLogger<BoardgamePhotoSearchService>.Instance);
    var roanSearch = new BoardgamePhotoSearchService(factory, roanContext, roanDefaults,
        Microsoft.Extensions.Logging.Abstractions.NullLogger<BoardgamePhotoSearchService>.Instance);
    Check(await mySearch.QueueMissingAsync() == 1 && await mySearch.QueueMissingAsync() == 0,
        "beheerder zoekt een ontbrekende standaardafbeelding eenmaal");
    var deniedSearch = false;
    try { await roanSearch.QueueMissingAsync(); }
    catch (UnauthorizedAccessException) { deniedSearch = true; }
    Check(deniedSearch, "Tavily-zoektaak is serverzijdig alleen voor beheerders");
    long candidateId;
    await using (var db = await factory.CreateDbContextAsync())
    {
        var search = await db.BoardgamePhotoSearches.SingleAsync(x => x.AccountId == "test-account");
        search.Status = "suggested";
        var candidate = new BoardgamePhotoCandidate
        {
            AccountId = "test-account",
            BoardGameId = game.Id,
            SourceUrl = "https://example.com/game",
            Image = myCover,
            ContentType = "image/jpeg"
        };
        db.BoardgamePhotoCandidates.Add(candidate);
        await db.SaveChangesAsync();
        candidateId = candidate.Id;
    }
    Check((await mySearch.GetItemsAsync()).Single().Candidates.Single().Id == candidateId,
        "beheerder ziet het bewaarde externe voorstel");
    await mySearch.ApplyAsync(game.Id, candidateId);
    Check((await defaults.GetStateAsync(game.Id)).HasDefaultPhoto
        && await myGamePhotos.GetAsync(game.Id) is null
        && await roanGamePhotos.GetAsync(game.Id) is not null
        && (await mySearch.GetItemsAsync()).Single().Status == "with-photo",
        "extern voorstel wordt standaardfoto zonder eigen foto's te overschrijven");
    var expansionPhotos = new ExpansionPhotoService(factory, account, defaults);
    var expansionSearch = new ExpansionPhotoSearchService(factory, account, defaults, expansionPhotos);
    var roanExpansionSearch = new ExpansionPhotoSearchService(factory, roanContext, roanDefaults,
        new ExpansionPhotoService(factory, roanContext, roanDefaults));
    Check((await expansionSearch.GetItemsAsync()).Single(x => x.TargetId == expansion.Id).Status == "pending",
        "beheerder ziet de uitbreidingszoektaak");
    var deniedExpansionSearch = false;
    try { await roanExpansionSearch.QueueMissingAsync(); }
    catch (UnauthorizedAccessException) { deniedExpansionSearch = true; }
    Check(deniedExpansionSearch, "gewone speler kan geen uitbreidingsfoto's via Tavily zoeken");
    long expansionCandidateId;
    await using (var db = await factory.CreateDbContextAsync())
    {
        (await db.ExpansionPhotoSearches.SingleAsync(x => x.ExpansionId == expansion.Id)).Status = "suggested";
        var candidate = new ExpansionPhotoCandidate
        {
            AccountId = "test-account",
            ExpansionId = expansion.Id,
            SourceUrl = "https://example.com/expansion",
            Image = myCover,
            ContentType = "image/jpeg"
        };
        db.ExpansionPhotoCandidates.Add(candidate);
        await db.SaveChangesAsync();
        expansionCandidateId = candidate.Id;
    }
    Check((await expansionSearch.GetItemsAsync()).Single(x => x.TargetId == expansion.Id)
        .Candidates.Single().Id == expansionCandidateId,
        "beheerder ziet het bewaarde uitbreidingsvoorstel");
    await expansionSearch.ApplyAsync(expansion.Id, expansionCandidateId);
    var roanExpansionPhotos = new ExpansionPhotoService(factory, roanContext, roanDefaults);
    Check((await expansionSearch.GetItemsAsync()).Single(x => x.TargetId == expansion.Id).Status == "with-photo"
        && await expansionPhotos.GetStateAsync(expansion.Id) == new ExpansionPhotoState(false, true)
        && await roanExpansionPhotos.GetStateAsync(expansion.Id) == new ExpansionPhotoState(false, true)
        && (await expansionPhotos.GetAvailableIdsAsync()).Contains(expansion.Id),
        "gekozen Tavily-voorstel wordt een gedeelde standaardfoto zonder eigen foto");
    await expansionPhotos.SetOwnAsync(expansion.Id, roanCover);
    Check(await expansionPhotos.GetStateAsync(expansion.Id) == new ExpansionPhotoState(true, true)
        && await roanExpansionPhotos.GetStateAsync(expansion.Id) == new ExpansionPhotoState(false, true)
        && (await expansionPhotos.GetCatalogPageAsync(null, "ready", 1)).Items.Single(x => x.Id == expansion.Id).HasPhoto,
        "persoonlijke uitbreidingsfoto overschrijft de standaardfoto niet");
    await expansionPhotos.SetOwnWithoutBackgroundAsync(expansion.Id, transparentDisplaySource);
    await using (var db = await factory.CreateDbContextAsync())
    {
        Check((await db.AccountExpansionPhotos.SingleAsync(x => x.AccountId == "test-account"
                && x.ExpansionId == expansion.Id)).Photo.SequenceEqual(croppedCover!)
            && (await db.GameExpansions.SingleAsync(x => x.Id == expansion.Id)).Photo!.SequenceEqual(myCover),
            "gum bewerkt alleen de eigen uitbreidingsfoto en bewaart de standaardfoto");
    }

    await expansionPhotos.RemoveOwnAsync(expansion.Id);
    Check(await expansionPhotos.GetStateAsync(expansion.Id) == new ExpansionPhotoState(false, true),
        "na verwijderen van de eigen foto blijft de standaardfoto beschikbaar");
    await using (var db = await factory.CreateDbContextAsync())
    {
        db.Users.Add(new MeepleUser { Id = "unrelated-account", UserName = "unrelated" });
        await db.SaveChangesAsync();
    }
    var unrelatedPhotos = new PlayerPhotoService(factory, new TestAccountContext("unrelated-account"));
    Check(await unrelatedPhotos.GetAsync(pallas.Id) is null && (await unrelatedPhotos.GetAllAsync()).Count == 0
        && (await unrelatedPhotos.GetAvailablePlayerIdsAsync()).Count == 0,
        "ander account ziet geen spelersfoto's");
    var photoAccessDenied = false;
    try { await unrelatedPhotos.SetAsync(pallas.Id, firstPhoto); }
    catch (InvalidOperationException) { photoAccessDenied = true; }
    Check(photoAccessDenied, "ander account kan spelersfoto niet wijzigen");
    Check(await roanPhotos.GetAsync(pallas.Id) is not null, "afgewezen wijziging behoudt bestaande foto");
    var unrelatedGames = new BoardgameService(new BoardgameRepository(factory, new TestAccountContext("unrelated-account")));
    var unrelatedGamePhotos = new BoardgamePhotoService(factory, new TestAccountContext("unrelated-account"));
    var deniedGamePhoto = false;
    try { await unrelatedGamePhotos.SetAsync(game.Id, myCover); }
    catch (InvalidOperationException) { deniedGamePhoto = true; }
    Check(deniedGamePhoto && await unrelatedGamePhotos.GetAsync(game.Id) is null,
        "onbekend bordspel kan geen foto krijgen via ID");
    Check((await unrelatedGames.GetAllAsync()).Count == 0, "andere accounts zien het bordspel niet");
    var deniedCollection = false;
    try { await unrelatedGames.AddToCollectionAsync(game.Id); }
    catch (ArgumentException) { deniedCollection = true; }
    Check(deniedCollection, "ongezien bordspel kan niet op ID worden geclaimd");
    Check(await unrelatedGames.FindInCatalogAsync("testspel") is null,
        "ongepubliceerd spel is niet via de catalogus te vinden");
    Check((await unrelatedGames.AddAsync("testspel", 2, 4, 50)).Id == game.Id
        && (await unrelatedGames.GetCollectionAsync()).Single().Id == game.Id,
        "bestaand spel wordt bij eigen invoer gekoppeld zonder dubbel record");
    await using (var db = await factory.CreateDbContextAsync())
    {
        Check(await db.Boardgames.CountAsync() == 1, "catalogusspel blijft één record na tweede collectie");
    }

    await using (var db = await factory.CreateDbContextAsync())
    {
        db.AccountBoardgames.Remove(await db.AccountBoardgames.SingleAsync(x => x.AccountId == "unrelated-account"));
        await db.SaveChangesAsync();
    }
    var oldRoanCount = (await roanSessions.GetAllAsync()).Count;
    Check(oldRoanCount == 3 && (await roanPlayers.GetAllAsync()).Select(p => p.Id).SequenceEqual([pallas.Id]),
        "historische gedeelde potjes en afgeschermde spelerslijst");
    var shared = await sessions.RecordAsync(game.Id, date.AddDays(3), [new(jeroen.Id), new(pallas.Id)], [pallas.Id]);
    Check((await roanSessions.GetAllAsync()).Count == oldRoanCount + 1, "nieuw potje zichtbaar bij beide accounts");
    Check((await roanGames.GetCollectionAsync()).Count == 0, "nieuw gedeeld potje geeft geen bezit");
    var reused = await roanGames.AddAsync("testspel", 2, 4, 50);
    Check(reused.Id == game.Id && (await roanGames.GetCollectionAsync()).Single().Id == game.Id,
        "bestaand catalogusspel kan aan tweede collectie worden toegevoegd");
    await using (var db = await factory.CreateDbContextAsync())
    {
        Check(await db.Boardgames.CountAsync() == 1, "catalogusspel is niet gedupliceerd");
    }

    Check((await roanPlayers.GetAllAsync()).Any(p => p.Id == jeroen.Id), "medespeler beschikbaar bij gedeeld potje");
    Check((await new StatisticsService(new GameSessionRepository(factory, roanContext), new PlayerRepository(factory, roanContext),
        new BoardgameRepository(factory, roanContext)).GetPlayStatisticsAsync()).TotalPlays == oldRoanCount + 1,
        "gedeeld potje telt eenmaal mee in Roans statistiek");
    var deniedSharedRuleUpdate = false;
    try { await boardgames.UpdateAsync(game.Id, JsonSerializer.SerializeToElement(new { lowestScoreWins = true })); }
    catch (InvalidOperationException) { deniedSharedRuleUpdate = true; }
    Check(deniedSharedRuleUpdate, "gewone collectiebeheerder kan algemene scoreregel van gedeeld spel niet wijzigen");
    await new BoardgameCatalogService(factory, account).UpdateAsync(game.Id, game.Name, 2, 4, 50, null, true);
    Check((await boardgames.GetAllAsync()).Single(g => g.Id == game.Id).LowestScoreWins
        && (await roanGames.GetAllAsync()).Single(g => g.Id == game.Id).LowestScoreWins,
        "scoreregel van gedeeld bordspel is voor beide accounts bijgewerkt");
    var sharedScoreSession = await sessions.RecordAsync(game.Id, date.AddDays(5),
        [new(jeroen.Id, 12), new(pallas.Id, 23)]);
    Check(sharedScoreSession.Players.Single(p => p.PlayerId == jeroen.Id).IsWinner,
        "gewijzigde scoreregel bepaalt de winnaar van een nieuw potje");
    await sessions.DeleteAsync(sharedScoreSession.Id);
    var deniedSharedDetailsUpdate = false;
    try { await boardgames.UpdateAsync(game.Id, JsonSerializer.SerializeToElement(new { name = "Ander spel" })); }
    catch (InvalidOperationException) { deniedSharedDetailsUpdate = true; }
    Check(deniedSharedDetailsUpdate, "andere gegevens van gedeeld bordspel blijven beschermd");
    var deniedUnrelatedGameUpdate = false;
    try { await unrelatedGames.UpdateAsync(game.Id, JsonSerializer.SerializeToElement(new { lowestScoreWins = false })); }
    catch (ArgumentException) { deniedUnrelatedGameUpdate = true; }
    Check(deniedUnrelatedGameUpdate, "account zonder bordspel kan de scoreregel niet wijzigen");
    var deniedDelete = false;
    try { await roanSessions.DeleteAsync(shared.Id); }
    catch (ArgumentException) { deniedDelete = true; }
    Check(deniedDelete, "deelnemer kan potje van ander account niet verwijderen");
    var roanOwned = await roanSessions.RecordAsync(game.Id, date.AddDays(4), [new(jeroen.Id), new(pallas.Id)], [jeroen.Id]);
    Check((await sessions.GetAllAsync()).Any(s => s.Id == roanOwned.Id), "potje van Roan zichtbaar bij Jeroen");
    var unrelatedSessions = new GameSessionService(new GameSessionRepository(factory, new TestAccountContext("unrelated-account")));
    await using (var db = await factory.CreateDbContextAsync())
    {
        // Een losse AccountGameSession-koppeling bewijst geen deelname.
        db.AccountGameSessions.Add(new AccountGameSession { AccountId = "unrelated-account", GameSessionId = roanOwned.Id });
        await db.SaveChangesAsync();
    }
    Check((await unrelatedSessions.GetAllAsync()).All(s => s.Id != roanOwned.Id), "derde account ziet gedeeld potje niet");
    Check(await new GameSessionRepository(factory, new TestAccountContext("unrelated-account")).GetByIdAsync(roanOwned.Id) is null,
        "derde account kan gedeeld potje niet direct ophalen");
    var deniedUpdate = false;
    try { await unrelatedSessions.UpdateAsync(roanOwned.Id, JsonSerializer.SerializeToElement(new { notes = "Ongewenst" })); }
    catch (ArgumentException) { deniedUpdate = true; }
    Check(deniedUpdate, "derde account kan gedeeld potje niet direct wijzigen");
    var deniedNotesUpdate = false;
    try { await unrelatedSessions.UpdateNotesAsync(roanOwned.Id, "Ongewenst"); }
    catch (ArgumentException) { deniedNotesUpdate = true; }
    Check(deniedNotesUpdate, "derde account kan opmerking niet wijzigen");
    var deniedExpansionsUpdate = false;
    try { await unrelatedSessions.UpdateExpansionsAsync(roanOwned.Id, [expansion.Id]); }
    catch (ArgumentException) { deniedExpansionsUpdate = true; }
    Check(deniedExpansionsUpdate, "derde account kan uitbreidingen van potje niet wijzigen");
    await sessions.UpdateAsync(roanOwned.Id, JsonSerializer.SerializeToElement(new { notes = "Door Jeroen bijgewerkt", playerChanges = new[] { new { playerId = jeroen.Id, score = 77 } } }));
    Check((await sessions.GetAllAsync()).Single(s => s.Id == roanOwned.Id).Notes == "Door Jeroen bijgewerkt"
        && (await roanSessions.GetAllAsync()).Single(s => s.Id == roanOwned.Id).Players.Single(p => p.PlayerId == jeroen.Id).Score == 77,
        "Jeroen wijzigt hetzelfde potje en beide accounts zien de wijziging");
    await using (var db = await factory.CreateDbContextAsync())
    {
        Check(await db.GameSessions.CountAsync(s => s.Id == roanOwned.Id) == 1
            && await db.AccountGameSessions.CountAsync(a => a.GameSessionId == roanOwned.Id) == 2,
            "gedeeld potje blijft een record met alleen bevoegde accountkoppelingen");
    }

    Check((await unrelatedSessions.GetAllAsync()).All(s => s.Id != roanOwned.Id), "derde account blijft afgeschermd na wijziging");
    await roanSessions.DeleteAsync(roanOwned.Id);
    await sessions.DeleteAsync(shared.Id);
    await using (var db = await factory.CreateDbContextAsync())
    {
        db.AccountBoardgames.Remove(await db.AccountBoardgames.SingleAsync(x => x.AccountId == "roan-account"));
        db.AccountPlayers.RemoveRange(await db.AccountPlayers.Where(x => x.AccountId == "roan-account").ToListAsync());
        (await db.Players.SingleAsync(p => p.Id == pallas.Id)).AccountId = null;
        await db.SaveChangesAsync();
    }
    var lowGame = await boardgames.AddAsync("Laagste wint", 2, 4, 30, lowestScoreWins: true);
    Check((await boardgames.GetAllAsync()).Single(g => g.Id == lowGame.Id).LowestScoreWins,
        "scoreregel wordt bij het bordspel opgeslagen");
    var lowSession = await sessions.RecordAsync(lowGame.Id, date,
        [new(jeroen.Id, 12), new(lowercasePlayer.Id, 23)]);
    Check(lowSession.Players.Single(p => p.PlayerId == jeroen.Id).IsWinner
        && lowSession.Players.First().PlayerId == jeroen.Id,
        "laagste score wint automatisch en staat bovenaan");
    await boardgames.UpdateAsync(lowGame.Id, JsonSerializer.SerializeToElement(new { lowestScoreWins = false }));
    Check(!(await boardgames.GetAllAsync()).Single(g => g.Id == lowGame.Id).LowestScoreWins,
        "scoreregel kan worden gewijzigd");
    await sessions.DeleteAsync(lowSession.Id);
    await boardgames.DeleteAsync(lowGame.Id);
    await sessions.DeleteAsync(session.Id); await sessions.DeleteAsync(automatic.Id); await sessions.DeleteAsync(explicitWinner.Id); await expansions.DeleteAsync(expansion.Id); await players.DeleteAsync(pallas.Id); await players.DeleteAsync(legacyPlayer.Id); await players.DeleteAsync(lowercasePlayer.Id); await boardgames.DeleteAsync(game.Id);
    Check((await sessions.GetAllAsync()).Count == 0, "verwijderen");
    var unplayed = await boardgames.AddAsync("Ongespeeld", 1, 4, 30);
    await boardgames.RemoveFromCollectionAsync(unplayed.Id);
    Check((await boardgames.GetAllAsync()).Single() is { IsOwned: false }
        && (await boardgames.GetCollectionAsync()).Count == 0,
        "ongespeeld bordspel blijft zichtbaar zonder bezit");
    Check((await boardgames.AddToCollectionAsync(unplayed.Id)).IsOwned,
        "ongespeeld bordspel kan weer in bezit");
    await boardgames.DeleteAsync(unplayed.Id);
    var catalogOnly = await roanGames.AddAsync("Alleen bij Roan", 2, 4, 30);
    var catalog = new BoardgameCatalogService(factory, account);
    var roanCatalog = new BoardgameCatalogService(factory, roanContext);
    Check((await catalog.GetAdminAsync("Alleen bij Roan", "all")).Items.Single().OriginName == "roan"
        && (await catalog.FindOriginsAsync("ro")).Any(x => x.AccountId == "roan-account")
        && (await catalog.GetAdminAsync(null, "all", originSearch: "roan")).Items.Any(x => x.Id == catalogOnly.Id)
        && !(await catalog.GetAdminAsync(null, "all", originAccountId: "test-account")).Items.Any(x => x.Id == catalogOnly.Id),
        "beheerder ziet herkomst en kan accounts typen en erop filteren");
    Check(!(await catalog.GetPublishedAsync(null, null, null)).Items.Any(x => x.Id == catalogOnly.Id)
        && (await catalog.GetAdminAsync(null, "unpublished")).Items.Any(x => x.Id == catalogOnly.Id),
        "nieuw gebruikersspel is alleen zichtbaar voor catalogusbeheer");
    try { await roanCatalog.SetPublishedAsync(catalogOnly.Id, true); throw new Exception("Gebruiker mocht publiceren."); }
    catch (UnauthorizedAccessException) { }
    await catalog.SetPublishedAsync(catalogOnly.Id, true);
    Check((await roanCatalog.GetPublishedAsync("Alleen bij Roan", 2, 60)).Items.Single().Id == catalogOnly.Id,
        "beheerder publiceert en gebruiker vindt het spel met filters");
    Check((await catalog.GetPublishedAsync(null, null, null, collectionFilter: "missing")).Items.Any(x => x.Id == catalogOnly.Id)
        && (await roanCatalog.GetPublishedAsync(null, null, null, collectionFilter: "owned")).Items.Any(x => x.Id == catalogOnly.Id),
        "spelcatalogus filtert op eigen collectie");
    Check(await catalog.AddToCollectionAsync(catalogOnly.Id) && !await catalog.AddToCollectionAsync(catalogOnly.Id)
        && (await boardgames.GetCollectionAsync()).Any(x => x.Id == catalogOnly.Id),
        "spel komt één keer in de eigen collectie en gebruikt het centrale record");
    await boardgames.RemoveFromCollectionAsync(catalogOnly.Id);
    Check(!(await boardgames.GetCollectionAsync()).Any(x => x.Id == catalogOnly.Id)
        && (await roanGames.GetCollectionAsync()).Any(x => x.Id == catalogOnly.Id),
        "spel kan direct uit de eigen collectie zonder andere accounts te raken");
    await catalog.AddToCollectionAsync(catalogOnly.Id);
    await catalog.UpdateAsync(catalogOnly.Id, "Alleen bij Roan", 2, 4, 35, "Gedeeld spel", false);
    Check((await roanGames.GetByIdAsync(catalogOnly.Id))?.EstimatedMinutes == 35,
        "centrale gegevens werken door in bestaande collectie");
    await catalog.SetPublishedAsync(catalogOnly.Id, false);
    Check(!(await catalog.GetPublishedAsync(null, null, null)).Items.Any(x => x.Id == catalogOnly.Id)
        && (await roanGames.GetCollectionAsync()).Any(x => x.Id == catalogOnly.Id),
        "verbergen behoudt bestaande collecties");
    await boardgames.DeleteAsync(catalogOnly.Id);
    Check((await roanGames.GetCollectionAsync()).Any(x => x.Id == catalogOnly.Id),
        "verwijderen uit persoonlijke collectie behoudt andere accounts");
    Check((await boardgames.GetAllAsync()).All(x => x.Id != catalogOnly.Id)
        && (await defaults.GetCatalogAsync()).Any(x => x.Id == catalogOnly.Id),
        "beheerder ziet ook spellen buiten de eigen collectie in de catalogus");
    await defaults.SetAsync(catalogOnly.Id, myCover);
    Check((await roanDefaults.GetStateAsync(catalogOnly.Id)) == new BoardgamePhotoState(false, true),
        "standaardafbeelding werkt voor een spel dat de beheerder niet bezit");
    var secondCatalogGame = await roanGames.AddAsync("Zonder standaard", 2, 4, 30);
    var firstPhotoPage = await defaults.GetCatalogPageAsync(null, "all", 1, 1);
    var secondPhotoPage = await defaults.GetCatalogPageAsync(null, "all", 2, 1);
    Check(firstPhotoPage.TotalCount >= 2 && firstPhotoPage.Items.Count == 1
        && secondPhotoPage.Items.Count == 1 && firstPhotoPage.Items[0].Id != secondPhotoPage.Items[0].Id,
        "beheerpagina toont volledige catalogus via kleine pagina's");
    Check((await defaults.GetCatalogPageAsync("Zonder standaard", "missing", 1)).Items.Any(x => x.Id == secondCatalogGame.Id)
        && (await defaults.GetCatalogPageAsync("Zonder standaard", "ready", 1)).Items.Count == 0,
        "zoeken en fotostatusfilter werken in de database");
    await roanGames.DeleteAsync(secondCatalogGame.Id);
    await roanGames.DeleteAsync(catalogOnly.Id);
    Console.WriteLine("WebFlows: toevoegen, lezen, filteren, profielen, wijzigen en verwijderen geslaagd; alleen tijdelijke database.");
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    foreach (var file in new[] { path, migrationPath })
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            if (File.Exists(file + suffix))
            {
                File.Delete(file + suffix);
            }
        }
    }
}
static void Check(bool condition, string label)
{
    if (!condition)
    {
        throw new Exception($"Mislukt: {label}");
    }
}
sealed class TestFactory(DbContextOptions<MeepleDbContext> options) : IDbContextFactory<MeepleDbContext>
{
    public MeepleDbContext CreateDbContext() => new(options);
}
sealed class TestAccountContext(string id) : IAccountContext
{
    public Task<string> GetAccountIdAsync() => Task.FromResult(id);
}
sealed class TestHttpClientFactory(HttpClient client) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => client;
}
sealed class TestPhotoSearchHandler(string response) : HttpMessageHandler
{
    public string? LastRequestBody { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(response) };
    }
}
