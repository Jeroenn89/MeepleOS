using System.Net;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace MeepleOS.Web.Services;

internal static partial class WebAccountEndpoints
{
    private static void MapAuthentication(WebApplication app)
    {
        app.MapGet("/login", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var token = antiforgery.GetAndStoreTokens(context).RequestToken;
            var error = context.Request.Query.ContainsKey("error") ? "<p class=\"auth-message auth-error\" role=\"alert\">Inloggen mislukt.</p>" : "";
            return AuthPage.Render("Inloggen", "Log in om je collectie en potjes te bekijken.", $$"""
                <form method="post" action="/login"><input type="hidden" name="__RequestVerificationToken" value="{{WebUtility.HtmlEncode(token)}}">
                <label>Gebruikersnaam<input name="username" autocomplete="username" required></label>
                <label>Wachtwoord<input name="password" type="password" autocomplete="current-password" required></label>
                <button type="submit">Inloggen</button></form>
                """, error, showBackLink: false);
        }).AllowAnonymous();
        app.MapPost("/login", async (HttpContext context, IAntiforgery antiforgery, SignInManager<MeepleUser> signIn) =>
        {
            await antiforgery.ValidateRequestAsync(context);
            var form = await context.Request.ReadFormAsync();
            var userName = form["username"].ToString();
            var password = form["password"].ToString();
            var result = await signIn.PasswordSignInAsync(userName, password, false, lockoutOnFailure: true);
            return Results.Redirect(result.Succeeded ? "/" : "/login?error=1");
        }).AllowAnonymous();
        app.MapGet("/change-password", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var token = WebUtility.HtmlEncode(antiforgery.GetAndStoreTokens(context).RequestToken);
            var message = context.Request.Query.ContainsKey("changed") ? "<p class=\"auth-message auth-success\" role=\"status\">Je wachtwoord is gewijzigd.</p>" :
                context.Request.Query.ContainsKey("mismatch") ? "<p class=\"auth-message auth-error\" role=\"alert\">De nieuwe wachtwoorden komen niet overeen.</p>" :
                context.Request.Query.ContainsKey("error") ? "<p class=\"auth-message auth-error\" role=\"alert\">Wachtwoord wijzigen mislukt. Controleer je huidige wachtwoord en de eisen voor het nieuwe wachtwoord.</p>" : "";
            return AuthPage.Render("Wachtwoord wijzigen", "Kies een nieuw wachtwoord voor je account.", $$"""
                <form method="post" action="/change-password"><input type="hidden" name="__RequestVerificationToken" value="{{token}}">
                <label>Huidig wachtwoord<input name="currentPassword" type="password" autocomplete="current-password" required></label>
                <label>Nieuw wachtwoord<input name="newPassword" type="password" autocomplete="new-password" minlength="12" required></label>
                <label>Herhaal nieuw wachtwoord<input name="confirmPassword" type="password" autocomplete="new-password" minlength="12" required></label>
                <p class="auth-hint">Minimaal 12 tekens, met een hoofdletter, kleine letter, cijfer en symbool.</p>
                <button type="submit">Wachtwoord wijzigen</button></form>
                """, message);
        }).RequireAuthorization();
        app.MapPost("/change-password", async (HttpContext context, IAntiforgery antiforgery,
            UserManager<MeepleUser> users, SignInManager<MeepleUser> signIn, ManualActivityLogger activity) =>
        {
            await antiforgery.ValidateRequestAsync(context);
            var form = await context.Request.ReadFormAsync();
            var current = form["currentPassword"].ToString();
            var next = form["newPassword"].ToString();
            if (next != form["confirmPassword"].ToString())
            {
                return Results.Redirect("/change-password?mismatch=1");
            }

            var user = await users.GetUserAsync(context.User);
            if (user is null)
            {
                return Results.Challenge();
            }

            var result = await users.ChangePasswordAsync(user, current, next);
            await activity.LogAsync(user.Id, "change_password", new { accountId = user.Id },
                result.Succeeded ? "Success" : "Failed", result.Succeeded ? null : "IdentityValidationFailed");
            if (!result.Succeeded)
            {
                return Results.Redirect("/change-password?error=1");
            }

            await signIn.RefreshSignInAsync(user);
            return Results.Redirect("/change-password?changed=1");
        }).RequireAuthorization();
        app.MapPost("/logout", async (HttpContext context, IAntiforgery antiforgery, SignInManager<MeepleUser> signIn) =>
        {
            await antiforgery.ValidateRequestAsync(context);
            await signIn.SignOutAsync();
            return Results.Redirect("/login");
        }).RequireAuthorization();
    }
}
