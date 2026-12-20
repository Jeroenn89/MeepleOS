using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
namespace MeepleOS.Web.Components.Pages;

public partial class AdminGamePhotos
{
    private const int PageSize = 24;
    private AdminGamePhotoPage pageData = new([], 0);
    private List<AccountPhotoSource> sources = [];
    private string query = "";
    private string filter = "all";
    private string? message;
    private string? backgroundPreviewUrl;
    private string? backgroundOriginalUrl;
    private int? backgroundGameId;
    private bool error;
    private bool busy;
    private bool loading;
    private bool confirmRemove;
    private int? selectedGameId;
    private int currentPage = 1;
    private int searchGeneration;
    private int loadGeneration;
    private long imageVersion;
    private int PageCount => Math.Max(1, (pageData.TotalCount + PageSize - 1) / PageSize);

    protected override Task OnInitializedAsync() => LoadPage();

    private async Task SearchChanged()
    {
        var generation = ++searchGeneration;
        await Task.Delay(250);
        if (generation != searchGeneration)
        {
            return;
        }

        currentPage = 1;
        selectedGameId = null;
        await LoadPage();
    }

    private async Task FilterChanged()
    {
        searchGeneration++;
        currentPage = 1;
        selectedGameId = null;
        await LoadPage();
    }

    private async Task GoToPage(int next)
    {
        if (next < 1 || next > PageCount)
        {
            return;
        }

        currentPage = next;
        selectedGameId = null;
        await LoadPage();
    }

    private async Task LoadPage()
    {
        var request = ++loadGeneration;
        loading = true;
        try
        {
            var result = await Defaults.GetCatalogPageAsync(query, filter, currentPage, PageSize);
            if (request != loadGeneration)
            {
                return;
            }

            if (currentPage > 1 && result.Items.Count == 0 && result.TotalCount > 0)
            {
                currentPage = Math.Max(1, (result.TotalCount + PageSize - 1) / PageSize);
                result = await Defaults.GetCatalogPageAsync(query, filter, currentPage, PageSize);
                if (request != loadGeneration)
                {
                    return;
                }
            }
            pageData = result;
        }
        finally
        {
            if (request == loadGeneration)
            {
                loading = false;
            }
        }
    }

    private async Task ToggleGame(int id)
    {
        CloseBackgroundPreview();
        if (selectedGameId == id)
        {
            selectedGameId = null;
            sources = [];
            return;
        }
        selectedGameId = id;
        confirmRemove = false;
        sources = [];
        if (pageData.Items.First(x => x.Id == id).AccountPhotoCount > 0)
        {
            var loaded = await Defaults.GetSourcesAsync(id);
            if (selectedGameId == id)
            {
                sources = loaded;
            }
        }
    }

    private async Task UseSource(int id, string accountId) => await Run(async () =>
    {
        await Defaults.CopyFromAccountAsync(id, accountId);
        message = "Spelersfoto ingesteld als standaard. De eigen foto van de speler is behouden.";
    });

    private async Task Remove(int id) => await Run(async () =>
    {
        await Defaults.RemoveAsync(id);
        confirmRemove = false;
        message = "Standaardafbeelding verwijderd.";
    });

    private async Task PreviewBackgroundRemoval(int id)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        message = null;
        error = false;
        try
        {
            var originalUrl = $"/admin/photos/default/{id}?v={imageVersion}";
            var result = await Js.InvokeAsync<BackgroundRemovalResult>("meeplePhotoBackground.remove", originalUrl);
            if (selectedGameId != id)
            {
                return;
            }

            if (result.Status == "ok")
            {
                backgroundGameId = id;
                backgroundOriginalUrl = originalUrl;
                backgroundPreviewUrl = result.DataUrl;
            }
            else
            {
                message = result.Status switch
                {
                    "no-background" => "Geen egale achtergrond gevonden bij deze foto.",
                    "too-much" => "Er zou te veel van de afbeelding verdwijnen.",
                    "too-large" => "De transparante afbeelding is te groot. Kies een kleinere foto.",
                    _ => throw new InvalidOperationException("Onbekend resultaat van de achtergrondbewerking.")
                };
            }
        }
        catch (Exception)
        {
            message = "De achtergrond kon niet worden verwijderd.";
            error = true;
        }
        finally
        {
            busy = false;
        }
    }

    private void CloseBackgroundPreview()
    {
        backgroundPreviewUrl = null;
        backgroundOriginalUrl = null;
        backgroundGameId = null;
    }

    private async Task SaveBackgroundRemoval()
    {
        if (busy || backgroundGameId is not int id || backgroundPreviewUrl is null)
        {
            return;
        }

        var preview = backgroundPreviewUrl;
        await Run(async () =>
        {
            const string prefix = "data:image/png;base64,";
            if (!preview.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new ArgumentException("De bewerkte afbeelding is ongeldig.");
            }

            await Defaults.SetWithoutBackgroundAsync(id, Convert.FromBase64String(preview[prefix.Length..]));
            CloseBackgroundPreview();
            message = "Achtergrond van de standaardafbeelding verwijderd en opgeslagen.";
        });
    }

    private async Task Upload(int id, InputFileChangeEventArgs args) => await Run(async () =>
    {
        if (args.File.Size > BoardgamePhotoService.MaxUploadBytes)
        {
            throw new ArgumentException("Kies een afbeelding van maximaal 25 MB.");
        }

        var type = args.File.ContentType is "image/png" or "image/webp" ? "image/png" : "image/jpeg";
        IBrowserFile? resized = null;
        foreach (var side in new[] { 900, 750, 600, 450 })
        {
            var candidate = await args.File.RequestImageFileAsync(type, side, side);
            if (candidate.Size > BoardgamePhotoService.MaxStoredBytes)
            {
                continue;
            }

            resized = candidate;
            break;
        }
        if (resized is null)
        {
            throw new ArgumentException("De afbeelding is na verkleinen nog te groot.");
        }

        await using var stream = resized.OpenReadStream(BoardgamePhotoService.MaxStoredBytes);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        await Defaults.SetAsync(id, buffer.ToArray());
        message = "Standaardafbeelding opgeslagen.";
    });

    private async Task Run(Func<Task> action)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        message = null;
        error = false;
        try
        {
            await action();
            await LoadPage();
            imageVersion++;
        }
        catch (Exception ex)
        {
            message = ex is ArgumentException ? ex.Message : "Bewerking mislukt.";
            error = true;
        }
        finally
        {
            busy = false;
        }
    }

    private sealed record BackgroundRemovalResult(string Status, string? DataUrl);
}
