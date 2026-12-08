using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MildlyImpressive.Web.Services;

namespace MildlyImpressive.Web.Metrics;

/// <summary>
/// Produces an anonymous per-day visitor id: HMAC(daily random salt, ip + user agent).
/// Salts live in the database (shared by replicas) and are deleted after two days,
/// after which hashes can no longer be linked back to an IP. Raw IPs are never stored.
/// </summary>
public sealed class VisitorHasher(SiteSettings settings)
{
    public const string SaltPrefix = "metrics.salt.";
    private readonly ConcurrentDictionary<DateOnly, byte[]> _salts = new();

    public async Task<string> HashAsync(DateTimeOffset when, string? ip, string? userAgent, CancellationToken ct = default)
    {
        var day = DateOnly.FromDateTime(when.UtcDateTime);
        var salt = await GetSaltAsync(day, ct);
        return Compute(salt, ip, userAgent);
    }

    internal static string Compute(byte[] salt, string? ip, string? userAgent)
    {
        var data = Encoding.UTF8.GetBytes($"{ip}|{userAgent}");
        var hash = HMACSHA256.HashData(salt, data);
        return Convert.ToHexStringLower(hash.AsSpan(0, 16));
    }

    private async Task<byte[]> GetSaltAsync(DateOnly day, CancellationToken ct)
    {
        if (_salts.TryGetValue(day, out var cached)) return cached;
        var key = SaltPrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var value = await settings.GetOrCreateAsync(key, () => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), ct);
        var salt = Convert.FromBase64String(value);
        foreach (var old in _salts.Keys.Where(k => k < day.AddDays(-1))) _salts.TryRemove(old, out _);
        _salts[day] = salt;
        return salt;
    }

    public static bool IsExpiredSaltKey(string key, DateOnly today) =>
        key.StartsWith(SaltPrefix, StringComparison.Ordinal) &&
        DateOnly.TryParseExact(key[SaltPrefix.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) &&
        d < today.AddDays(-1);
}
