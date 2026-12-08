using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Options;
using MildlyImpressive.Web.Services;

namespace MildlyImpressive.Web.Pages.Account;

[AllowAnonymous]
public sealed class RegisterModel(
    SignInManager<AppUser> signIn,
    UserManager<AppUser> users,
    InviteService invites,
    IOptionsMonitor<AuthOptions> auth) : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();

    public bool Allowed { get; private set; }
    public string? InviteToken { get; private set; }
    public string? InviteEmail { get; private set; }
    public string? InvitePageName { get; private set; }
    public string? InviteReturnUrl => InviteToken is null ? null : "/account/invite/" + InviteToken;
    public IList<AuthenticationScheme> ExternalLogins { get; private set; } = [];

    public sealed class InputModel
    {
        [StringLength(100)] public string? DisplayName { get; set; }
        [Required, EmailAddress] public string Email { get; set; } = "";
        [Required, StringLength(200, MinimumLength = 10)] public string Password { get; set; } = "";
        [Compare(nameof(Password), ErrorMessage = "Passwords don't match.")] public string ConfirmPassword { get; set; } = "";
    }

    public async Task OnGetAsync(string? invite = null)
    {
        await LoadAsync(invite);
        if (InviteEmail is not null) Input.Email = InviteEmail;
    }

    public async Task<IActionResult> OnPostAsync(string? invite = null)
    {
        await LoadAsync(invite);
        if (!Allowed) return Forbid();
        if (InviteEmail is not null) Input.Email = InviteEmail;
        if (!ModelState.IsValid) return Page();

        var user = new AppUser
        {
            UserName = Input.Email.Trim(),
            Email = Input.Email.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(Input.DisplayName) ? null : Input.DisplayName.Trim(),
        };
        var result = await users.CreateAsync(user, Input.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return Page();
        }

        // Local sign-up doesn't verify the email, so only the invite token itself grants access.
        Guid? pageId = null;
        if (InviteToken is not null) pageId = await invites.AcceptAsync(InviteToken, user);

        await signIn.SignInAsync(user, isPersistent: true);
        return LocalRedirect(pageId is { } id ? $"/admin/pages/{id}" : "/admin");
    }

    private async Task LoadAsync(string? token)
    {
        ExternalLogins = (await signIn.GetExternalAuthenticationSchemesAsync()).ToList();
        var localEnabled = auth.CurrentValue.EnableLocalLogin;
        if (!string.IsNullOrWhiteSpace(token) && await invites.GetValidAsync(token) is { } inv)
        {
            InviteToken = inv.Token;
            InviteEmail = inv.Email;
            InvitePageName = inv.Page?.Name;
        }
        Allowed = localEnabled && (auth.CurrentValue.AllowRegistration || InviteToken is not null);
    }
}
