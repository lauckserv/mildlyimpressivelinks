using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Options;

namespace MildlyImpressive.Web.Auth;

public static class AdminSeeder
{
    /// <summary>Creates (or promotes) the bootstrap admin from configuration.</summary>
    public static async Task SeedAsync(IServiceProvider services, ILogger logger)
    {
        using var scope = services.CreateScope();
        var o = scope.ServiceProvider.GetRequiredService<IOptions<AuthOptions>>().Value;
        if (string.IsNullOrWhiteSpace(o.BootstrapAdminEmail)) return;

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var email = o.BootstrapAdminEmail.Trim();
        var user = await users.FindByEmailAsync(email);

        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(o.BootstrapAdminPassword)) return; // granted on trusted SSO sign-in instead
            user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, IsSiteAdmin = true, DisplayName = "Administrator" };
            var result = await users.CreateAsync(user, o.BootstrapAdminPassword);
            if (!result.Succeeded)
            {
                logger.LogError("Could not create bootstrap admin {Email}: {Errors}", email, string.Join("; ", result.Errors.Select(e => e.Description)));
                return;
            }
            logger.LogInformation("Created bootstrap admin {Email}", email);
        }
        else if (!user.IsSiteAdmin)
        {
            user.IsSiteAdmin = true;
            await users.UpdateAsync(user);
            await users.UpdateSecurityStampAsync(user);
            logger.LogInformation("Promoted {Email} to site admin", email);
        }
    }
}
