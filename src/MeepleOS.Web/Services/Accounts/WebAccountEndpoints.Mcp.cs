using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace MeepleOS.Web.Services;

internal static partial class WebAccountEndpoints
{
    private static void MapMcp(WebApplication app)
    {
        app.MapGet("/mcp-token", async (HttpContext context, IDataProtectionProvider protection,
            UserManager<MeepleUser> users) =>
        {
            var user = await users.GetUserAsync(context.User) ?? throw new UnauthorizedAccessException();
            var token = protection.CreateProtector("MeepleOS.McpAccount.v1")
                .ToTimeLimitedDataProtector().Protect(new McpAuthPayload(user.Id, user.SecurityStamp!).Serialize(), TimeSpan.FromMinutes(10));
            context.Response.Headers.CacheControl = "no-store";
            return Results.Text(token);
        }).RequireAuthorization();
    }
}
