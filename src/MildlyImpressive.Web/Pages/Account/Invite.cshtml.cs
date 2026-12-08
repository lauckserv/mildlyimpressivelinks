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
public sealed class InviteModel(
    InviteService invites,
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    IOptionsMonitor<AuthOptions> auth) : PageModel
{
    public Invite? Invite { get; private set; }
    public IList<AuthenticationScheme> ExternalLogins { get; private set; } = [];
    public bool LocalEnabled => auth.CurrentValue.EnableLocalLogin;
    public string? ReturnPath => Request.Path.Value;

    public async Task OnGetAsync(string token)
    {
        Invite = await invites.GetValidAsync(token);
        ExternalLogins = (await signIn.GetExternalAuthenticationSchemesAsync()).ToList();
    }

    public async Task<IActionResult> OnPostAsync(string token)
    {
        if (User.Identity?.IsAuthenticated != true) return Challenge();
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        if (await invites.GetValidAsync(token) is null)
        {
            await OnGetAsync(token);
            return Page();
        }
        var pageId = await invites.AcceptAsync(token, user);
        return LocalRedirect(pageId is { } id ? $"/admin/pages/{id}" : "/admin");
    }
}
