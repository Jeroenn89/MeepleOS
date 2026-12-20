using System.Net;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

internal static partial class WebAccountEndpoints
{
    private static void MapAdminPage(WebApplication app)
    {
        app.MapGet("/accounts", (HttpContext context) => Results.Redirect("/admin" + context.Request.QueryString.Value))
            .RequireAuthorization("Admin");
        app.MapGet("/admin", async (HttpContext context, IAntiforgery antiforgery, MeepleDbContext db,
            UserManager<MeepleUser> userManager) =>
        {
            const int pageSize = 20;
            var search = context.Request.Query["q"].ToString().Trim();
            if (search.Length > 200)
            {
                search = search[..200];
            }

            var roleFilter = context.Request.Query["role"].ToString();
            var showActivity = context.Request.Query["tab"] == "activity" ||
                context.Request.Query.Keys.Any(key => key.StartsWith("log", StringComparison.Ordinal));
            var requestedPage = int.TryParse(context.Request.Query["page"], out var parsedPage) && parsedPage > 0 ? parsedPage : 1;
            var accountQuery = db.Users.AsNoTracking();
            if (search.Length > 0)
            {
                accountQuery = accountQuery.Where(u => u.UserName != null && u.UserName.Contains(search));
            }

            var adminIds = db.UserRoles.Join(db.Roles.Where(role => role.Name == "Admin"),
                assignment => assignment.RoleId, role => role.Id, (assignment, role) => assignment.UserId);
            if (roleFilter == "admin")
            {
                accountQuery = accountQuery.Where(u => adminIds.Contains(u.Id));
            }

            if (roleFilter == "user")
            {
                accountQuery = accountQuery.Where(u => !adminIds.Contains(u.Id));
            }

            var accountCount = await accountQuery.CountAsync();
            var pageCount = Math.Max(1, (int)Math.Ceiling(accountCount / (double)pageSize));
            var page = Math.Min(requestedPage, pageCount);
            var accounts = await accountQuery.OrderBy(u => u.UserName).ThenBy(u => u.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            var players = await db.Players.Where(p => p.AccountId == null)
                .OrderBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync();
            var options = string.Join("", players.Select(p => $"<option value=\"{p.Id}\">{WebUtility.HtmlEncode(p.Name)}</option>"));
            var token = WebUtility.HtmlEncode(antiforgery.GetAndStoreTokens(context).RequestToken) ?? "";
            var accountIds = accounts.Select(u => u.Id).ToList();
            var linked = await db.Players.Where(p => p.AccountId != null && accountIds.Contains(p.AccountId))
                .Select(p => new { p.AccountId, p.Name }).ToDictionaryAsync(p => p.AccountId!);
            var accountRows = new System.Text.StringBuilder();
            foreach (var user in accounts)
            {
                var id = WebUtility.HtmlEncode(user.Id);
                var name = WebUtility.HtmlEncode(user.UserName);
                var playerName = linked.TryGetValue(user.Id, out var player) ? WebUtility.HtmlEncode(player.Name) : "Geen speler gekoppeld";
                var role = await userManager.IsInRoleAsync(user, "Admin") ? "Beheerder" : "Gebruiker";
                accountRows.Append(AccountsPage.RenderAccountRow(id, name, playerName, role,
                    player is null && players.Count > 0, options, token));
            }
            var searchValue = WebUtility.HtmlEncode(search);
            string PageUrl(int target) => "/admin?page=" + target + (search.Length > 0 ? "&q=" + Uri.EscapeDataString(search) : "")
                + (roleFilter is "admin" or "user" ? "&role=" + roleFilter : "");
            var firstResult = accountCount == 0 ? 0 : (page - 1) * pageSize + 1;
            var lastResult = Math.Min(page * pageSize, accountCount);
            var pagination = pageCount > 1 ? $$"""
                <nav class="account-pagination" aria-label="Accountpagina's">
                    {{(page > 1 ? $"<a href=\"{WebUtility.HtmlEncode(PageUrl(page - 1))}\">Vorige</a>" : "")}}
                    <span>Pagina {{page}} van {{pageCount}}</span>
                    {{(page < pageCount ? $"<a href=\"{WebUtility.HtmlEncode(PageUrl(page + 1))}\">Volgende</a>" : "")}}
                </nav>
                """ : "";
            var message = context.Request.Query.ContainsKey("created") ? "<p class=\"auth-message auth-success\" role=\"status\">Account aangemaakt.</p>" :
                context.Request.Query.ContainsKey("updated") ? "<p class=\"auth-message auth-success\" role=\"status\">Account bijgewerkt.</p>" :
                context.Request.Query.ContainsKey("error") ? "<p class=\"auth-message auth-error\" role=\"alert\">Accountbewerking mislukt. Controleer de ingevoerde gegevens.</p>" : "";
            var activityLog = await ActivityLogSection.RenderAsync(db, context.Request.Query);
            var amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
            var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, amsterdam).Date;
            var todayStart = TimeZoneInfo.ConvertTimeToUtc(today, amsterdam);
            var tomorrowStart = TimeZoneInfo.ConvertTimeToUtc(today.AddDays(1), amsterdam);
            var todayLogs = db.ActivityLogs.AsNoTracking().Where(x => x.CreatedAt >= todayStart && x.CreatedAt < tomorrowStart);
            var activityCount = await todayLogs.CountAsync();
            var failureCount = await todayLogs.CountAsync(x => x.Status == "Failed");
            var latestActivity = await db.ActivityLogs.AsNoTracking().OrderByDescending(x => x.CreatedAt)
                .Select(x => (DateTime?)x.CreatedAt).FirstOrDefaultAsync();
            var latestLabel = latestActivity.HasValue
                ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(latestActivity.Value, DateTimeKind.Utc), amsterdam).ToString("dd-MM-yyyy, HH:mm")
                : "Nog geen activiteit";
            var roleValue = roleFilter is "admin" or "user" ? roleFilter : "";
            return AccountsPage.Render(token, options, searchValue, roleValue, accountCount,
                firstResult, lastResult, accountRows.ToString(), pagination, activityLog,
                activityCount, failureCount, latestLabel, showActivity, message);
        }).RequireAuthorization("Admin");
    }
}
