using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;

namespace MeepleOS.Web.Components.Pages;

public partial class GameCatalog
{
    private CatalogPage pageData = new([], 0);
    private string? search;
    private string? message;
    private string? error;
    private int? players;
    private int? minutes;
    private string collectionFilter = "all";
    private int page = 1;
    private int generation;
    private bool busy;

    private int PageCount => Math.Max(1, (pageData.TotalCount + 23) / 24);

    protected override Task OnInitializedAsync() => Load();

    private async Task Load()
    {
        var current = ++generation;
        var result = await CatalogService.GetPublishedAsync(search, players, minutes, page, collectionFilter: collectionFilter);
        if (current == generation)
        {
            pageData = result;
        }
    }

    private async Task SearchChanged()
    {
        page = 1;
        var current = ++generation;
        await Task.Delay(250);
        if (current == generation)
        {
            await Load();
        }
    }

    private Task FiltersChanged()
    {
        page = 1;
        return Load();
    }

    private Task ChangePage(int next)
    {
        page = next;
        return Load();
    }

    private async Task ToggleCollection(int id, bool isOwned)
    {
        if (busy)
        {
            return;
        }
        busy = true;
        error = null;
        message = null;
        try
        {
            if (isOwned)
            {
                await GameService.RemoveFromCollectionAsync(id);
            }
            else
            {
                await CatalogService.AddToCollectionAsync(id);
            }

            pageData = pageData with { Items = pageData.Items.Select(game => game.Id == id ? game with { IsOwned = !isOwned } : game).ToList() };
            message = isOwned ? "Spel uit mijn collectie gehaald." : "Spel toegevoegd aan mijn collectie.";
        }
        catch (Exception ex)
        {
            error = ex is ArgumentException ? ex.Message : "Bijwerken van je collectie is niet gelukt.";
        }
        finally
        {
            busy = false;
        }
    }
}
