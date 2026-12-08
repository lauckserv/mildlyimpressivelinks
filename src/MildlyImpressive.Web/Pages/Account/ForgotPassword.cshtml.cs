using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Options;
using MildlyImpressive.Web.Services;

namespace MildlyImpressive.Web.Pages.Account;

[AllowAnonymous]
public sealed class ForgotPasswordModel(UserManager<AppUser> users, IAppEmailSender email, IOptionsMonitor<AppOptions> app) : PageModel
{
    [BindProperty, Required, EmailAddress] public string Email { get; set; } = "";
    public bool Sent { get; private set; }
    public bool EmailEnabled => email.IsConfigured;

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!EmailEnabled || !ModelState.IsValid) return Page();
        var user = await users.FindByEmailAsync(Email.Trim());
        if (user is not null && !await users.IsLockedOutAsync(user))
        {
            // Prefer the configured address: the request's Host is chosen by the client.
            var baseUrl = app.CurrentValue.BaseUrl ?? $"{Request.Scheme}://{Request.Host}";
            var link = await BuildResetLinkAsync(users, user, baseUrl);
            await email.SendAsync(user.Email!, "Reset your password",
                $"<p>Use this link to choose a new password:</p><p><a href=\"{WebUtility.HtmlEncode(link)}\">Reset password</a></p>");
        }
        Sent = true; // same response either way, so accounts can't be enumerated
        return Page();
    }

    public static async Task<string> BuildResetLinkAsync(UserManager<AppUser> users, AppUser user, string baseUrl)
    {
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(await users.GeneratePasswordResetTokenAsync(user)));
        return $"{baseUrl.TrimEnd('/')}/account/resetpassword?email={Uri.EscapeDataString(user.Email!)}&code={code}";
    }
}
