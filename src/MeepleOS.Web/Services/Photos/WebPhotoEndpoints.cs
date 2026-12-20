namespace MeepleOS.Web.Services;

internal static partial class WebPhotoEndpoints
{
    internal static void Map(WebApplication app)
    {
        MapCovers(app);
        MapPreviewsAndSources(app);
    }
}
