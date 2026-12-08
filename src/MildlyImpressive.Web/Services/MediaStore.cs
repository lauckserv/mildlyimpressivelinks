using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Options;

namespace MildlyImpressive.Web.Services;

/// <summary>Stores uploaded images on disk (a PVC in Kubernetes) with metadata in the database.</summary>
public sealed class MediaStore(IDbContextFactory<AppDbContext> dbFactory, IOptions<MediaOptions> options, ILogger<MediaStore> logger)
{
    public long MaxBytes => options.Value.MaxUploadBytes;

    public async Task<MediaAsset> SaveAsync(Guid pageId, Stream content, string? originalFileName, CancellationToken ct = default)
    {
        // Buffer so we can sniff the real type rather than trusting the client.
        using var buffer = new MemoryStream();
        await CopyLimitedAsync(content, buffer, MaxBytes, ct);
        var bytes = buffer.ToArray();

        var (contentType, ext) = SniffImageType(bytes)
            ?? throw new PageValidationException(["Only PNG, JPEG, GIF, WebP and ICO images are supported."]);

        var asset = new MediaAsset
        {
            PageId = pageId,
            ContentType = contentType,
            OriginalFileName = Truncate(Path.GetFileName(originalFileName), 300),
            Size = bytes.LongLength,
        };
        asset.StoredFileName = $"{pageId:N}/{asset.Id:N}{ext}";

        var fullPath = FullPath(asset.StoredFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, bytes, ct);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.MediaAssets.Add(asset);
        await db.SaveChangesAsync(ct);
        return asset;
    }

    public async Task<MediaAsset?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.MediaAssets.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
    }

    public async Task<List<MediaAsset>> ListAsync(Guid pageId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.MediaAssets.AsNoTracking().Where(m => m.PageId == pageId).OrderByDescending(m => m.CreatedAt).ToListAsync(ct);
    }

    public async Task DeleteAsync(Guid pageId, Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var asset = await db.MediaAssets.FirstOrDefaultAsync(m => m.Id == id && m.PageId == pageId, ct);
        if (asset is null) return;
        db.MediaAssets.Remove(asset);
        await db.SaveChangesAsync(ct);
        try
        {
            File.Delete(FullPath(asset.StoredFileName));
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Could not delete media file {File}", asset.StoredFileName);
        }
    }

    public string FullPath(string storedFileName)
    {
        var root = Path.GetFullPath(options.Value.Path);
        var full = Path.GetFullPath(Path.Combine(root, storedFileName));
        if (!full.StartsWith(root, StringComparison.Ordinal)) throw new InvalidOperationException("Invalid media path.");
        return full;
    }

    private static string? Truncate(string? s, int max) => s is null || s.Length <= max ? s : s[..max];

    public static string Url(Guid? id) => id is null ? "" : $"/media/{id:N}";

    internal static (string ContentType, string Ext)? SniffImageType(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return ("image/png", ".png");
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ("image/jpeg", ".jpg");
        if (b.Length >= 6 && (b[..6].SequenceEqual("GIF87a"u8) || b[..6].SequenceEqual("GIF89a"u8))) return ("image/gif", ".gif");
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return ("image/webp", ".webp");
        if (b.Length >= 4 && b[0] == 0 && b[1] == 0 && b[2] == 1 && b[3] == 0) return ("image/x-icon", ".ico");
        return null;
    }

    private static async Task CopyLimitedAsync(Stream source, Stream dest, long max, CancellationToken ct)
    {
        var buf = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buf, ct)) > 0)
        {
            total += read;
            if (total > max) throw new PageValidationException([$"Images must be {max / (1024 * 1024)} MB or smaller."]);
            await dest.WriteAsync(buf.AsMemory(0, read), ct);
        }
    }
}
