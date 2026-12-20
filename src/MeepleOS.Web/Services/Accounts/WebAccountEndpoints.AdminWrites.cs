using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

internal static partial class WebAccountEndpoints
{
    private static void MapAdminWrites(WebApplication app)
    {
        app.MapPost("/accounts", async (HttpContext context, IAntiforgery antiforgery, MeepleDbContext db,
            UserManager<MeepleUser> users, ManualActivityLogger activity) =>
        {
            await antiforgery.ValidateRequestAsync(context);
            var form = await context.Request.ReadFormAsync();
            var name = form["username"].ToString().Trim();
            var password = form["password"].ToString();
            var playerText = form["playerId"].ToString();
            int? playerId = null;
            if (!string.IsNullOrEmpty(playerText))
            {
                if (!int.TryParse(playerText, out var parsed) || !await db.Players.AnyAsync(p => p.Id == parsed && p.AccountId == null))
                {
                    return Results.Redirect("/admin?error=1");
                }

                playerId = parsed;
            }
            await using var transaction = await db.Database.BeginTransactionAsync();
            var user = new MeepleUser { UserName = name };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                return Results.Redirect("/admin?error=1");
            }

            if (playerId.HasValue)
            {
                var player = await db.Players.SingleAsync(p => p.Id == playerId.Value && p.AccountId == null);
                player.AccountId = user.Id;
                db.AccountPlayers.Add(new() { AccountId = user.Id, PlayerId = player.Id });
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT OR IGNORE INTO AccountGameSessions (AccountId, GameSessionId) SELECT {user.Id}, GameSessionId FROM SessionPlayers WHERE PlayerId = {player.Id}");
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT OR IGNORE INTO AccountPlayers (AccountId, PlayerId) SELECT {user.Id}, other.PlayerId FROM SessionPlayers own JOIN SessionPlayers other ON other.GameSessionId = own.GameSessionId WHERE own.PlayerId = {player.Id}");
            }
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            await activity.LogAsync(users.GetUserId(context.User)!, "create_account",
                new { accountId = user.Id, username = name, playerId });
            return Results.Redirect("/admin?created=1");
        }).RequireAuthorization("Admin");
        app.MapPost("/accounts/{id}/rename", async (string id, HttpContext context, IAntiforgery antiforgery,
            UserManager<MeepleUser> users, ManualActivityLogger activity) =>
        {
            await antiforgery.ValidateRequestAsync(context);
            var user = await users.FindByIdAsync(id);
            if (user is null)
            {
                return Results.NotFound();
            }

            var form = await context.Request.ReadFormAsync();
            var name = form["username"].ToString().Trim();
            if (name.Length is < 1 or > 200)
            {
                return Results.Redirect("/admin?error=1");
            }

            var result = await users.SetUserNameAsync(user, name);
            await activity.LogAsync(users.GetUserId(context.User)!, "rename_account",
                new { accountId = id, username = name }, result.Succeeded ? "Success" : "Failed",
                result.Succeeded ? null : "IdentityValidationFailed");
            return Results.Redirect(result.Succeeded ? "/admin?updated=1" : "/admin?error=1");
        }).RequireAuthorization("Admin");
        app.MapPost("/accounts/{id}/reset-password", async (string id, HttpContext context, IAntiforgery antiforgery,
            UserManager<MeepleUser> users, ManualActivityLogger activity) =>
        {
            await antiforgery.ValidateRequestAsync(context);
            var user = await users.FindByIdAsync(id);
            if (user is null)
            {
                return Results.NotFound();
            }

            var form = await context.Request.ReadFormAsync();
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var result = await users.ResetPasswordAsync(user, token, form["password"].ToString());
            await activity.LogAsync(users.GetUserId(context.User)!, "reset_password",
                new { accountId = id }, result.Succeeded ? "Success" : "Failed",
                result.Succeeded ? null : "IdentityValidationFailed");
            return Results.Redirect(result.Succeeded ? "/admin?updated=1" : "/admin?error=1");
        }).RequireAuthorization("Admin");
        app.MapPost("/accounts/{id}/link-player", async (string id, HttpContext context, IAntiforgery antiforgery,
            MeepleDbContext db, ManualActivityLogger activity) =>
        {
            await antiforgery.ValidateRequestAsync(context);
            var form = await context.Request.ReadFormAsync();
            if (!int.TryParse(form["playerId"], out var playerId))
            {
                return Results.Redirect("/admin?error=1");
            }

            await using var transaction = await db.Database.BeginTransactionAsync();
            if (!await db.Users.AnyAsync(u => u.Id == id) || await db.Players.AnyAsync(p => p.AccountId == id))
            {
                return Results.Redirect("/admin?error=1");
            }

            var player = await db.Players.SingleOrDefaultAsync(p => p.Id == playerId && p.AccountId == null);
            if (player is null)
            {
                return Results.Redirect("/admin?error=1");
            }

            player.AccountId = id;
            if (!await db.AccountPlayers.AnyAsync(a => a.AccountId == id && a.PlayerId == playerId))
            {
                db.AccountPlayers.Add(new() { AccountId = id, PlayerId = playerId });
            }

            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT OR IGNORE INTO AccountGameSessions (AccountId, GameSessionId) SELECT {id}, GameSessionId FROM SessionPlayers WHERE PlayerId = {playerId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT OR IGNORE INTO AccountPlayers (AccountId, PlayerId) SELECT {id}, other.PlayerId FROM SessionPlayers own JOIN SessionPlayers other ON other.GameSessionId = own.GameSessionId WHERE own.PlayerId = {playerId}");
            await transaction.CommitAsync();
            await activity.LogAsync(context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value,
                "link_player", new { accountId = id, playerId });
            return Results.Redirect("/admin?updated=1");
        }).RequireAuthorization("Admin");
    }
}
