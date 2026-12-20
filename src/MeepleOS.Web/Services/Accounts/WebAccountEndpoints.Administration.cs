namespace MeepleOS.Web.Services;

internal static partial class WebAccountEndpoints
{
    private static void MapAdministration(WebApplication app)
    {
        MapAdminPage(app);
        MapAdminWrites(app);
    }
}
