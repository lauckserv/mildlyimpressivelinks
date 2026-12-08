namespace MildlyImpressive.Web.Options;

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Public base URL of the site (e.g. https://mildlyimpressive.link), used in emailed and copied links. Defaults to the request URL.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Whether non-admin users may create new pages.</summary>
    public bool AllowUsersToCreatePages { get; set; }

    /// <summary>Trust X-Forwarded-For/Proto from any proxy (typical behind a Kubernetes ingress). Ignored when <see cref="KnownNetworks"/> is set.</summary>
    public bool TrustAllProxies { get; set; } = true;

    /// <summary>Comma-separated CIDR ranges of the proxies to trust (e.g. the ingress controller's pod network), instead of trusting every proxy.</summary>
    public string? KnownNetworks { get; set; }
}

public sealed class AuthOptions
{
    public const string Section = "Auth";

    public bool AllowRegistration { get; set; }
    /// <summary>
    /// This email is always a site admin. With <see cref="BootstrapAdminPassword"/> the local account is created at
    /// startup; without it, the admin flag is granted on first sign-in through a provider with a verified email.
    /// </summary>
    public string? BootstrapAdminEmail { get; set; }
    public string? BootstrapAdminPassword { get; set; }
    public bool EnableLocalLogin { get; set; } = true;

    public ExternalProviderOptions Google { get; set; } = new();
    public MicrosoftProviderOptions Microsoft { get; set; } = new();
    public OidcProviderOptions Oidc { get; set; } = new();
}

public class ExternalProviderOptions
{
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

public sealed class MicrosoftProviderOptions : ExternalProviderOptions
{
    /// <summary>Entra tenant id, or "common" / "organizations" for multi-tenant.</summary>
    public string TenantId { get; set; } = "common";
}

public sealed class OidcProviderOptions : ExternalProviderOptions
{
    public string? Authority { get; set; }
    public string DisplayName { get; set; } = "Single sign-on";
    public new bool IsConfigured => base.IsConfigured && !string.IsNullOrWhiteSpace(Authority);
}

public sealed class MetricsOptions
{
    public const string Section = "Metrics";

    public int RawRetentionDays { get; set; } = 90;
    public int RollupIntervalMinutes { get; set; } = 10;

    /// <summary>Optional request header carrying an ISO country code (e.g. CF-IPCountry).</summary>
    public string? CountryHeader { get; set; }
}

public sealed class MediaOptions
{
    public const string Section = "Media";

    public string Path { get; set; } = "/data/media";
    public long MaxUploadBytes { get; set; } = 5 * 1024 * 1024;
}

public sealed class SmtpOptions
{
    public const string Section = "Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "no-reply@localhost";
    /// <summary>Require an encrypted connection: TLS on port 465, STARTTLS on any other port. When false, use whatever the server offers, which may be plain text.</summary>
    public bool UseStartTls { get; set; } = true;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}
