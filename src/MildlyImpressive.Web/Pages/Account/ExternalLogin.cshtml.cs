using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using MildlyImpressive.Web.Auth;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Options;
using MildlyImpressive.Web.Services;

namespace MildlyImpressive.Web.Pages.Account;

[AllowAnonymous]
public sealed partial class ExternalLoginModel(
    SignInManager<AppUser> signIn,
    UserManager<AppUser> users,
    BootstrapAdmin bootstrap,
    InviteService invites,
    IOptionsMonitor<AuthOptions> auth,
    ILogger<ExternalLoginModel> logger) : PageModel
{
    public string? ErrorMessage { get; private set; }

    public IActionResult OnGet() => RedirectToPage("./Login");

    public async Task<IActionResult> OnGetCallbackAsync(string? returnUrl = null, string? remoteError = null)
    {
        returnUrl = !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/admin";
        if (remoteError is not null) return Fail($"The sign-in provider reported an error: {remoteError}");

        var info = await signIn.GetExternalLoginInfoAsync();
        if (info is null) return Fail("Sign-in information was missing or expired. Please try again.");

        // Already linked: just sign in (promote first so the cookie carries the admin claim).
        var linked = await users.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
        if (linked is not null && IsEmailTrusted(info)) await PromoteIfBootstrapAsync(linked);
        var result = await signIn.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: true, bypassTwoFactor: true);
        if (result.Succeeded) return LocalRedirect(returnUrl);
        if (result.IsLockedOut) return Fail("This account is locked.");

        var email = AuthSetup.GetExternalEmail(info.Principal);
        if (string.IsNullOrWhiteSpace(email))
            return Fail($"{info.ProviderDisplayName} did not share an email address, so the account could not be matched.");

        var trusted = IsEmailTrusted(info);
        var user = await users.FindByEmailAsync(email);
        if (user is not null)
        {
            if (!trusted)
            {
                return Fail($"An account for {email} already exists. Sign in with your password, then link {info.ProviderDisplayName} from your account settings.");
            }
            var add = await users.AddLoginAsync(user, info);
            if (!add.Succeeded) return Fail(string.Join(" ", add.Errors.Select(e => e.Description)));
            await PromoteIfBootstrapAsync(user);
            await signIn.SignInAsync(user, isPersistent: true, info.LoginProvider);
            return LocalRedirect(returnUrl);
        }

        // No account yet: allowed when registration is open, via an invite link, or (with a verified email) for a pending invite / bootstrap admin.
        var inviteToken = InviteTokenFromReturnUrl(returnUrl);
        var hasInviteLink = inviteToken is not null && await invites.GetValidAsync(inviteToken) is not null;
        var allowed = auth.CurrentValue.AllowRegistration
            || hasInviteLink
            || (trusted && (bootstrap.IsBootstrapEmail(email) || await invites.HasPendingForEmailAsync(email)));
        if (!allowed)
            return Fail($"There is no account for {email}. Ask an administrator to invite you.");

        user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = trusted,
            DisplayName = info.Principal.FindFirstValue("name") ?? info.Principal.FindFirstValue(ClaimTypes.Name),
        };
        var create = await users.CreateAsync(user);
        if (!create.Succeeded) return Fail(string.Join(" ", create.Errors.Select(e => e.Description)));
        await users.AddLoginAsync(user, info);
        if (trusted)
        {
            await PromoteIfBootstrapAsync(user);
            await invites.AcceptAsync(null, user);
        }
        logger.LogInformation("Created user {Email} via {Provider}", email, info.LoginProvider);

        await signIn.SignInAsync(user, isPersistent: true, info.LoginProvider);
        return LocalRedirect(returnUrl);
    }

    /// <summary>
    /// Whether the provider vouches for the email address. Matching accounts by an unverified email
    /// would let someone claim another user's account (e.g. a multi-tenant Entra app with an arbitrary "email").
    /// </summary>
    private bool IsEmailTrusted(ExternalLoginInfo info)
    {
        if (info.LoginProvider == GoogleDefaults.AuthenticationScheme) return true; // Google only issues verified emails
        if (string.Equals(info.Principal.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase)) return true;
        if (info.LoginProvider == AuthSetup.MicrosoftScheme)
        {
            var tenant = auth.CurrentValue.Microsoft.TenantId;
            return Guid.TryParse(tenant, out _); // single-tenant: emails are managed by your own directory
        }
        return false;
    }

    private async Task PromoteIfBootstrapAsync(AppUser user)
    {
        if (user.IsSiteAdmin || !bootstrap.IsBootstrapEmail(user.Email)) return;
        await bootstrap.EnsureAsync(user);
    }

    private static string? InviteTokenFromReturnUrl(string returnUrl)
    {
        var m = InvitePath().Match(returnUrl);
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex(@"^/account/invite/([A-Za-z0-9_-]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex InvitePath();

    private PageResult Fail(string message)
    {
        ErrorMessage = message;
        return Page();
    }
}
