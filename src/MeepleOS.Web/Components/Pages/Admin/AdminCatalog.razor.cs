using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;

namespace MeepleOS.Web.Components.Pages;

public partial class AdminCatalog
{
    private CatalogPage pageData = new([], 0);
    private CatalogGame? editing;
    private string? search;
    private string? message;
    private string? error;
    private string? editDescription;
    private string filter = "all";
    private string editName = "";
    private string originText = "";
    private string? originAccountId;
    private List<CatalogOrigin> originSuggestions = [];
    private int originGeneration;
    private int page = 1;
    private int generation;
    private int editMin;
    private int editMinutes;
    private int? editMax;
    private bool editLowest;
    private bool busy;

    private int PageCount => Math.Max(1, (pageData.TotalCount + 23) / 24);

    protected override Task OnInitializedAsync() => Load();

    private async Task Load()
    {
        var current = ++generation;
        var result = await CatalogService.GetAdminAsync(search, filter, page,
            originSearch: originText, originAccountId: originAccountId);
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

    private async Task OriginInput(ChangeEventArgs args)
    {
        originText = args.Value?.ToString() ?? "";
        originAccountId = null;
        originSuggestions = [];
        page = 1;
        var current = ++originGeneration;
        await Task.Delay(250);
        if (current != originGeneration)
        {
            return;
        }
        originSuggestions = await CatalogService.FindOriginsAsync(originText);
        await Load();
    }
    private async Task ChooseOrigin(CatalogOrigin origin)
    {
        originGeneration++;
        originText = origin.Name;
        originAccountId = origin.AccountId;
        originSuggestions = [];
        page = 1;
        await Load();
    }
    private async Task ClearOrigin()
    {
        originGeneration++;
        originText = "";
        originAccountId = null;
        originSuggestions = [];
        page = 1;
        await Load();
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

    private void Edit(CatalogGame game)
    {
        editing = game;
        editName = game.Name;
        editMin = game.MinPlayers;
        editMax = game.MaxPlayers;
        editMinutes = game.EstimatedMinutes;
        editDescription = game.Description;
        editLowest = game.LowestScoreWins;
    }

    private void CloseEdit() => editing = null;

    private async Task SaveEdit()
    {
        if (busy || editing is null)
        {
            return;
        }
        busy = true;
        error = null;
        message = null;
        try
        {
            await CatalogService.UpdateAsync(editing.Id, editName, editMin, editMax, editMinutes, editDescription, editLowest);
            editing = null;
            await Load();
            message = "Bordspel bijgewerkt.";
        }
        catch (Exception ex)
        {
            error = ex is ArgumentException ? ex.Message : "Bewerken is niet gelukt.";
        }
        finally
        {
            busy = false;
        }
    }
    private async Task Publish(CatalogGame game)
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
            await CatalogService.SetPublishedAsync(game.Id, !game.IsPublished);
            await Load();
            message = game.IsPublished
                ? "Spel verborgen. Bestaande collecties en potjes blijven behouden."
                : "Spel is zichtbaar in de catalogus.";
        }
        catch
        {
            error = "Publicatiestatus aanpassen is niet gelukt.";
        }
        finally
        {
            busy = false;
        }
    }
}
