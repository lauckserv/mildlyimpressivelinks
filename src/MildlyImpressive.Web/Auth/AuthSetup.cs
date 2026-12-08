using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Options;

namespace MildlyImpressive.Web.Auth;

public static partial class AuthSetup
{
    public const string SiteAdminPolicy = "SiteAdmin";
    public const string SiteAdminClaim = "site_admin";
    public const string MicrosoftScheme = "Microsoft";
    public const string OidcScheme = "Oidc";

    public static void AddAppAuthentication(this WebApplicationBuilder builder)
    {
        var auth = builder.Configuration.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();

        builder.Services
            .AddIdentity<AppUser, IdentityRole<Guid>>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.SignIn.RequireConfirmedAccount = false;
                o.Password.RequiredLength = 10;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireDigit = false;
                o.Lockout.MaxFailedAccessAttempts = 8;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

        builder.Services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = "mildlyimpressive.auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.LoginPath = "/account/login";
            o.LogoutPath = "/account/logout";
            o.AccessDeniedPath = "/account/accessdenied";
            o.ExpireTimeSpan = TimeSpan.FromDays(14);
            o.SlidingExpiration = true;
        });

        // Re-check the security stamp often so admin/lockout changes take effect quickly.
        builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(2));

        var authBuilder = builder.Services.AddAuthentication();

        if (auth.Google.IsConfigured)
        {
            authBuilder.AddGoogle(o =>
            {
                o.ClientId = auth.Google.ClientId!;
                o.ClientSecret = auth.Google.ClientSecret!;
                o.CallbackPath = "/signin-google";
            });
        }

        if (auth.Microsoft.IsConfigured)
        {
            authBuilder.AddOpenIdConnect(MicrosoftScheme, "Microsoft", o =>
            {
                var tenant = string.IsNullOrWhiteSpace(auth.Microsoft.TenantId) ? "common" : auth.Microsoft.TenantId;
                ConfigureOidc(o, $"https://login.microsoftonline.com/{tenant}/v2.0", auth.Microsoft, "/signin-microsoft");
                if (tenant is "common" or "organizations" or "consumers")
                {
                    // Multi-tenant: the issuer contains the user's tenant id, so validate its shape instead of an exact value.
                    o.TokenValidationParameters.IssuerValidator = (issuer, _, _) =>
                        EntraIssuer().IsMatch(issuer) ? issuer : throw new SecurityTokenInvalidIssuerException($"Unexpected issuer {issuer}");
                }
            });
        }

        if (auth.Oidc.IsConfigured)
        {
            authBuilder.AddOpenIdConnect(OidcScheme, auth.Oidc.DisplayName, o =>
                ConfigureOidc(o, auth.Oidc.Authority!, auth.Oidc, "/signin-oidc"));
        }

        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(SiteAdminPolicy, p => p.RequireAuthenticatedUser().RequireClaim(SiteAdminClaim, "true"));
    }

    private static void ConfigureOidc(OpenIdConnectOptions o, string authority, ExternalProviderOptions p, string callbackPath)
    {
        o.SignInScheme = IdentityConstants.ExternalScheme;
        o.Authority = authority;
        o.ClientId = p.ClientId;
        o.ClientSecret = p.ClientSecret;
        o.ResponseType = OpenIdConnectResponseType.Code;
        o.UsePkce = true;
        o.CallbackPath = callbackPath;
        o.SignedOutCallbackPath = callbackPath + "-signout";
        o.Scope.Clear();
        o.Scope.Add("openid");
        o.Scope.Add("profile");
        o.Scope.Add("email");
        o.GetClaimsFromUserInfoEndpoint = true;
        o.SaveTokens = false;
        o.TokenValidationParameters.NameClaimType = "name";
    }

    [GeneratedRegex(@"^https://login\.microsoftonline\.com/[0-9a-fA-F-]{36}/v2\.0$")]
    private static partial Regex EntraIssuer();

    /// <summary>Best-effort email from an external login (Entra may only send preferred_username).</summary>
    public static string? GetExternalEmail(ClaimsPrincipal principal)
    {
        var email = principal.FindFirstValue(ClaimTypes.Email) ?? principal.FindFirstValue("email");
        if (!string.IsNullOrWhiteSpace(email)) return email;
        var upn = principal.FindFirstValue("preferred_username") ?? principal.FindFirstValue(ClaimTypes.Upn);
        return upn is not null && upn.Contains('@') ? upn : null;
    }
}

public sealed class AppClaimsPrincipalFactory(
    UserManager<AppUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser, IdentityRole<Guid>>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.IsSiteAdmin) identity.AddClaim(new Claim(AuthSetup.SiteAdminClaim, "true"));
        if (!string.IsNullOrWhiteSpace(user.DisplayName)) identity.AddClaim(new Claim("display_name", user.DisplayName));
        return identity;
    }
}

/// <summary>Applies the configured bootstrap admin email.</summary>
public sealed class BootstrapAdmin(IOptionsMonitor<AuthOptions> options, UserManager<AppUser> users)
{
    public bool IsBootstrapEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) &&
        !string.IsNullOrWhiteSpace(options.CurrentValue.BootstrapAdminEmail) &&
        string.Equals(email.Trim(), options.CurrentValue.BootstrapAdminEmail.Trim(), StringComparison.OrdinalIgnoreCase);

    public async Task EnsureAsync(AppUser user)
    {
        if (!user.IsSiteAdmin && IsBootstrapEmail(user.Email))
        {
            user.IsSiteAdmin = true;
            await users.UpdateAsync(user);
        }
    }
}
