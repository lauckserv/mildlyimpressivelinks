using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MildlyImpressive.Web.Data;

namespace MildlyImpressive.Web.Pages.Account;

[Authorize]
public sealed class ManageModel(UserManager<AppUser> users, SignInManager<AppUser> signIn) : PageModel
{
    public string Email { get; private set; } = "";
    public string? DisplayName { get; private set; }
    public bool HasPassword { get; private set; }
    public IList<UserLoginInfo> CurrentLogins { get; private set; } = [];
    public IList<AuthenticationScheme> OtherLogins { get; private set; } = [];
    public bool CanRemoveLogin => HasPassword || CurrentLogins.Count > 1;

    [TempData] public string? StatusMessage { get; set; }
    [TempData] public bool StatusIsError { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        await LoadAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostProfileAsync(string? displayName)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        user.DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim()[..Math.Min(100, displayName.Trim().Length)];
        await users.UpdateAsync(user);
        await signIn.RefreshSignInAsync(user);
        return Status("Profile saved.");
    }

    public async Task<IActionResult> OnPostPasswordAsync(string? currentPassword, string newPassword)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        var result = await users.HasPasswordAsync(user)
            ? await users.ChangePasswordAsync(user, currentPassword ?? "", newPassword)
            : await users.AddPasswordAsync(user, newPassword);
        if (!result.Succeeded) return Status(string.Join(" ", result.Errors.Select(e => e.Description)), error: true);
        await signIn.RefreshSignInAsync(user);
        return Status("Password updated.");
    }

    public async Task<IActionResult> OnPostRemoveLoginAsync(string loginProvider, string providerKey)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        await LoadAsync(user);
        if (!CanRemoveLogin) return Status("Set a password before unlinking your only sign-in method.", error: true);
        var result = await users.RemoveLoginAsync(user, loginProvider, providerKey);
        if (!result.Succeeded) return Status("Could not unlink that provider.", error: true);
        await signIn.RefreshSignInAsync(user);
        return Status("Provider unlinked.");
    }

    public async Task<IActionResult> OnPostLinkLoginAsync(string provider)
    {
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        var redirectUrl = Url.Page("./Manage", "LinkLoginCallback");
        var props = signIn.ConfigureExternalAuthenticationProperties(provider, redirectUrl, users.GetUserId(User));
        return new ChallengeResult(provider, props);
    }

    public async Task<IActionResult> OnGetLinkLoginCallbackAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        var info = await signIn.GetExternalLoginInfoAsync(user.Id.ToString());
        if (info is null) return Status("Could not load the provider's sign-in information.", error: true);
        var result = await users.AddLoginAsync(user, info);
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        if (!result.Succeeded) return Status("That provider account is already linked to another user.", error: true);
        return Status($"{info.ProviderDisplayName} linked.");
    }

    private async Task LoadAsync(AppUser user)
    {
        Email = user.Email ?? "";
        DisplayName = user.DisplayName;
        HasPassword = await users.HasPasswordAsync(user);
        CurrentLogins = await users.GetLoginsAsync(user);
        var schemes = await signIn.GetExternalAuthenticationSchemesAsync();
        OtherLogins = schemes.Where(s => CurrentLogins.All(l => l.LoginProvider != s.Name)).ToList();
    }

    private RedirectToPageResult Status(string message, bool error = false)
    {
        StatusMessage = message;
        StatusIsError = error;
        return RedirectToPage();
    }
}
