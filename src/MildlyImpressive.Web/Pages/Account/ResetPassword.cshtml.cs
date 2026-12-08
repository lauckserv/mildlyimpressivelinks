using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using MildlyImpressive.Web.Data;

namespace MildlyImpressive.Web.Pages.Account;

[AllowAnonymous]
public sealed class ResetPasswordModel(UserManager<AppUser> users) : PageModel
{
    [BindProperty(SupportsGet = true), Required] public string Email { get; set; } = "";
    [BindProperty(SupportsGet = true), Required] public string Code { get; set; } = "";
    [BindProperty, Required, StringLength(200, MinimumLength = 10)] public string Password { get; set; } = "";
    public bool Done { get; private set; }

    public void OnGet() => ModelState.Clear();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var user = await users.FindByEmailAsync(Email);
        if (user is null)
        {
            ModelState.AddModelError("", "This reset link is invalid.");
            return Page();
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(Code));
        }
        catch (FormatException)
        {
            ModelState.AddModelError("", "This reset link is invalid.");
            return Page();
        }

        var result = await users.ResetPasswordAsync(user, token, Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return Page();
        }
        await users.SetLockoutEndDateAsync(user, null);
        Done = true;
        return Page();
    }
}
