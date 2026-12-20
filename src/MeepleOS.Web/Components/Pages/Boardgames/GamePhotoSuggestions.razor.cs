using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
namespace MeepleOS.Web.Components.Pages;

public partial class GamePhotoSuggestions
{
    private List<PhotoSearchItem> items = [];
    private bool isExpansion;
    private List<AccountPhotoSuggestion> localSources = [];
    private bool busy;
    private bool hasSearchKey;
    private bool isError;
    private string? message;
    private readonly CancellationTokenSource refreshCancellation = new();
    private Task? refreshTask;
    private bool initialized;

    protected override async Task OnParametersSetAsync()
    {
        var expansionRoute = Navigation.ToBaseRelativePath(Navigation.Uri)
            .StartsWith("admin/expansion-photos/search", StringComparison.OrdinalIgnoreCase);
        if (initialized && isExpansion == expansionRoute)
        {
            return;
        }

        isExpansion = expansionRoute;
        initialized = true;
        hasSearchKey = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TAVILY_API_KEY"));
        items = await GetItemsAsync();
        localSources = isExpansion ? [] : await Defaults.GetAllSourcesAsync();
        if (refreshTask is null)
        {
            refreshTask = RefreshLoop();
        }
    }

    private async Task RefreshLoop()
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(8));
            while (await timer.WaitForNextTickAsync(refreshCancellation.Token))
            {
                try
                {
                    var updated = await GetItemsAsync();
                    List<AccountPhotoSuggestion> updatedSources = isExpansion ? [] : await Defaults.GetAllSourcesAsync();
                    await InvokeAsync(() => { items = updated; localSources = updatedSources; StateHasChanged(); });
                }
                catch (Exception) when (!refreshCancellation.IsCancellationRequested)
                {
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task Queue()
    {
        if (busy || !hasSearchKey)
        {
            return;
        }

        busy = true;
        try
        {
            var count = isExpansion ? await ExpansionSearch.QueueMissingAsync() : await Search.QueueMissingAsync();
            items = await GetItemsAsync();
            var noun = isExpansion ? "uitbreidingen" : "spellen";
            message = count == 0 ? $"Geen nieuwe {noun} aan de wachtrij toegevoegd. Eerder mislukte of overgeslagen {noun} kun je apart opnieuw zoeken."
                : $"{count} {noun} toegevoegd aan de zoektaak.";
            isError = false;
        }
        catch (Exception)
        {
            message = "De zoektaak kon niet worden gestart.";
            isError = true;
        }
        finally
        {
            busy = false;
        }
    }

    private async Task Apply(int boardGameId, long candidateId)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        try
        {
            if (isExpansion)
            {
                await ExpansionSearch.ApplyAsync(boardGameId, candidateId);
            }
            else
            {
                await Search.ApplyAsync(boardGameId, candidateId);
            }

            items = await GetItemsAsync();
            message = "Afbeelding toegevoegd.";
            isError = false;
        }
        catch (Exception ex)
        {
            message = ex is ArgumentException or InvalidOperationException
                ? ex.Message : "De afbeelding kon niet worden opgehaald. Kies een andere.";
            isError = true;
        }
        finally
        {
            busy = false;
        }
    }

    private async Task UseLocal(int boardGameId, string accountId)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        try
        {
            await Defaults.CopyFromAccountAsync(boardGameId, accountId);
            items = await GetItemsAsync();
            message = "Bestaande spelersfoto als standaardafbeelding opgeslagen. De foto van de speler is behouden.";
            isError = false;
        }
        catch (Exception ex)
        {
            message = ex is ArgumentException ? ex.Message : "De afbeelding kon niet worden ingesteld.";
            isError = true;
        }
        finally
        {
            busy = false;
        }
    }

    private async Task Dismiss(int boardGameId)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        try
        {
            if (isExpansion)
            {
                await ExpansionSearch.DismissAsync(boardGameId);
            }
            else
            {
                await Search.DismissAsync(boardGameId);
            }

            items = await GetItemsAsync();
        }
        finally
        {
            busy = false;
        }
    }

    private async Task RetryUnmatched()
    {
        if (busy)
        {
            return;
        }

        busy = true;
        try
        {
            var count = isExpansion ? await ExpansionSearch.RetryUnmatchedAsync() : await Search.RetryUnmatchedAsync();
            items = await GetItemsAsync();
            message = $"{count} {(isExpansion ? "uitbreidingen" : "spellen")} opnieuw in de wachtrij gezet.";
            isError = false;
        }
        catch (Exception)
        {
            message = "Opnieuw zoeken is niet gelukt.";
            isError = true;
        }
        finally
        {
            busy = false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await refreshCancellation.CancelAsync();
        if (refreshTask is not null)
        {
            await refreshTask;
        }

        refreshCancellation.Dispose();
    }

    private Task<List<PhotoSearchItem>> GetItemsAsync() =>
        isExpansion ? ExpansionSearch.GetItemsAsync() : Search.GetItemsAsync();
}
