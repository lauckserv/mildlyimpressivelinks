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
public sealed class LoginModel(
    SignInManager<AppUser> signIn,
    IOptionsMonitor<AuthOptions> auth,
    IAppEmailSender email) : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();

    public IList<AuthenticationScheme> ExternalLogins { get; private set; } = [];
    public string? ReturnUrl { get; private set; }
    public bool LocalEnabled => auth.CurrentValue.EnableLocalLogin;
    public bool CanRegister => auth.CurrentValue.AllowRegistration && LocalEnabled;
    public bool CanReset => email.IsConfigured && LocalEnabled;

    [TempData] public string? ErrorMessage { get; set; }

    public sealed class InputModel
    {
        [Required, EmailAddress] public string Email { get; set; } = "";
        [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
        public bool RememberMe { get; set; } = true;
    }

    public async Task OnGetAsync(string? returnUrl = null)
    {
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        await LoadAsync(returnUrl);
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        await LoadAsync(returnUrl);
        if (!LocalEnabled) return Forbid();
        if (!ModelState.IsValid) return Page();

        var result = await signIn.PasswordSignInAsync(Input.Email.Trim(), Input.Password, Input.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded) return LocalRedirect(ReturnUrl!);
        if (result.IsLockedOut)
        {
            ModelState.AddModelError("", "This account is locked. Try again later or ask an administrator.");
            return Page();
        }
        ModelState.AddModelError("", "Incorrect email or password.");
        return Page();
    }

    public IActionResult OnPostExternal(string provider, string? returnUrl = null)
    {
        var redirectUrl = Url.Page("./ExternalLogin", "Callback", new { returnUrl = SafeReturnUrl(returnUrl) });
        var props = signIn.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
        return Challenge(props, provider);
    }

    private async Task LoadAsync(string? returnUrl)
    {
        ReturnUrl = SafeReturnUrl(returnUrl);
        ExternalLogins = (await signIn.GetExternalAuthenticationSchemesAsync()).ToList();
    }

    private string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/admin";
}
