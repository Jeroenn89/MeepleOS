namespace MeepleOS.Web.Services;

internal static partial class WebAccountEndpoints
{
    internal static void Map(WebApplication app)
    {
        MapAuthentication(app);
        MapMcp(app);
        MapAdministration(app);
    }
}
