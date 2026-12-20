using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace MeepleOS.Web.Components.Pages;

public partial class ExpansionProfile
{
    private async Task UploadPhoto(InputFileChangeEventArgs args)
    {
        if (photoBusy)
        {
            return;
        }

        photoBusy = true;
        photoMessage = null;
        try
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
                throw new ArgumentException("De verwerkte afbeelding is te groot.");
            }

            await using var stream = resized.OpenReadStream(BoardgamePhotoService.MaxStoredBytes);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            await Photos.SetOwnAsync(Id, buffer.ToArray());
            photoState = photoState with { HasOwnPhoto = true };
            backgroundPreviewUrl = null;
            photoMessage = "Foto opgeslagen.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Uitbreidingsfoto opslaan mislukt voor {ExpansionId}", Id);
            photoMessage = ex is ArgumentException ? ex.Message : "De afbeelding kon niet worden verwerkt.";
            photoError = true;
        }
        finally
        {
            photoBusy = false;
            photoInputVersion++;
        }
    }

    private async Task RemovePhoto()
    {
        if (photoBusy)
        {
            return;
        }

        photoBusy = true;
        try
        {
            await Photos.RemoveOwnAsync(Id);
            photoState = photoState with { HasOwnPhoto = false };
            backgroundPreviewUrl = null;
            confirmDelete = false;
            photoMessage = photoState.HasDefaultPhoto ? "Standaardafbeelding hersteld." : "Eigen afbeelding verwijderd.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Uitbreidingsfoto verwijderen mislukt voor {ExpansionId}", Id);
            photoMessage = "Foto verwijderen is niet gelukt.";
            photoError = true;
        }
        finally
        {
            photoBusy = false;
            photoInputVersion++;
        }
    }

    private async Task PreviewBackgroundRemoval()
    {
        if (photoBusy || !photoState.HasOwnPhoto)
        {
            return;
        }

        photoBusy = true;
        photoMessage = null;
        try
        {
            var result = await Js.InvokeAsync<BackgroundRemovalResult>("meeplePhotoBackground.remove", PhotoUrl);
            backgroundPreviewUrl = result.Status == "ok" ? result.DataUrl : null;
            photoMessage = result.Status switch
            {
                "ok" => null,
                "no-background" => "Geen egale achtergrond gevonden bij deze foto.",
                "too-much" => "Er zou te veel van de afbeelding verdwijnen.",
                "too-large" => "De transparante afbeelding is te groot. Kies een kleinere foto.",
                _ => throw new InvalidOperationException("Onbekend resultaat van de achtergrondbewerking.")
            };
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Achtergrondbewerking mislukt voor uitbreiding {ExpansionId}", Id);
            photoMessage = "De achtergrond kon niet worden verwijderd.";
            photoError = true;
        }
        finally
        {
            photoBusy = false;
        }
    }

    private void CloseBackgroundPreview() => backgroundPreviewUrl = null;

    private async Task SaveBackgroundRemoval()
    {
        if (photoBusy || backgroundPreviewUrl is null)
        {
            return;
        }

        photoBusy = true;
        photoMessage = null;
        try
        {
            const string prefix = "data:image/png;base64,";
            if (!backgroundPreviewUrl.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new ArgumentException("De bewerkte afbeelding is ongeldig.");
            }

            await Photos.SetOwnWithoutBackgroundAsync(Id,
                Convert.FromBase64String(backgroundPreviewUrl[prefix.Length..]));
            photoInputVersion++;
            backgroundPreviewUrl = null;
            photoMessage = "Achtergrond verwijderd.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Bewerkte uitbreidingsfoto opslaan mislukt voor {ExpansionId}", Id);
            photoMessage = ex is ArgumentException ? ex.Message : "De bewerkte afbeelding kon niet worden opgeslagen.";
            photoError = true;
        }
        finally
        {
            photoBusy = false;
        }
    }

    private sealed record BackgroundRemovalResult(string Status, string? DataUrl);
}
