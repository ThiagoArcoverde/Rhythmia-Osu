namespace Rhythmia.Persistence;

/// <summary>
/// Beatmap covers and player avatars on disk. Losing the folders is harmless: images are downloaded again.
/// </summary>
public sealed class ImageCache(string directory, TimeSpan maxUnused, long maxBytes, TimeProvider? timeProvider = null)
{
    public static readonly TimeSpan AvatarMaxAge = TimeSpan.FromHours(24);
    private static readonly TimeSpan AbandonedWrite = TimeSpan.FromHours(1);
    private const string Extension = ".img";
    private const string TemporaryExtension = ".img.tmp";

    private readonly string covers = Path.Combine(Path.GetFullPath(directory), "covers");
    private readonly string avatars = Path.Combine(Path.GetFullPath(directory), "avatars");
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    public byte[]? ReadCover(long setId, string variant)
    {
        var path = CoverPath(setId, variant);
        var image = Read(path);
        // The write time doubles as the last use, which is what the clean-up looks at.
        if (image is not null) Touch(path);
        return image;
    }

    public void SaveCover(long setId, string variant, byte[] image) => Write(CoverPath(setId, variant), image);

    /// <summary>Fresh is false when the picture should be downloaded again, but still works as a fallback.</summary>
    public (byte[]? Image, bool Fresh) ReadAvatar(long userId)
    {
        var path = AvatarPath(userId);
        var image = Read(path);
        return (image, image is not null && clock.GetUtcNow() - LastWrite(path) < AvatarMaxAge);
    }

    public void SaveAvatar(long userId, byte[] image) => Write(AvatarPath(userId), image);

    /// <summary>Removes images nobody asked for lately, then the least recently used ones above the size limit.</summary>
    public int Clean()
    {
        var now = clock.GetUtcNow();
        var removed = 0;
        var kept = new List<FileInfo>();
        foreach (var file in Files())
        {
            var unused = now - new DateTimeOffset(file.LastWriteTimeUtc);
            var temporary = file.Name.EndsWith(TemporaryExtension, StringComparison.Ordinal);
            if (unused <= (temporary ? AbandonedWrite : maxUnused))
            {
                if (!temporary) kept.Add(file);
            }
            else if (Delete(file)) removed++;
        }
        var total = kept.Sum(file => file.Length);
        foreach (var file in kept.OrderBy(file => file.LastWriteTimeUtc))
        {
            if (total <= maxBytes) break;
            var length = file.Length;
            if (!Delete(file)) continue;
            total -= length;
            removed++;
        }
        return removed;
    }

    private IEnumerable<FileInfo> Files() => new[] { covers, avatars }
        .Select(path => new DirectoryInfo(path))
        .Where(folder => folder.Exists)
        .SelectMany(folder => folder.GetFiles())
        .Where(file => file.Name.EndsWith(Extension, StringComparison.Ordinal) ||
            file.Name.EndsWith(TemporaryExtension, StringComparison.Ordinal));

    private string CoverPath(long setId, string variant) => Path.Combine(covers, $"{setId}-{variant}{Extension}");
    private string AvatarPath(long userId) => Path.Combine(avatars, $"{userId}{Extension}");
    private static DateTimeOffset LastWrite(string path) => new(File.GetLastWriteTimeUtc(path));

    // A broken disk only costs the cache, never the card.
    private static byte[]? Read(string path)
    {
        try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
        catch (Exception exception) when (IsDiskFailure(exception)) { return null; }
    }

    private void Touch(string path)
    {
        try { File.SetLastWriteTimeUtc(path, clock.GetUtcNow().UtcDateTime); }
        catch (Exception exception) when (IsDiskFailure(exception)) { }
    }

    private void Write(string path, byte[] image)
    {
        // Written aside and moved, so that a reader never sees half an image.
        var temporary = $"{path[..^Extension.Length]}-{Guid.NewGuid():N}{TemporaryExtension}";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temporary, image);
            File.SetLastWriteTimeUtc(temporary, clock.GetUtcNow().UtcDateTime);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception exception) when (IsDiskFailure(exception))
        {
            Console.Error.WriteLine($"Imagem não guardada em disco: {exception.GetType().Name}");
        }
    }

    private static bool Delete(FileInfo file)
    {
        try { file.Delete(); return true; }
        catch (Exception exception) when (IsDiskFailure(exception)) { return false; }
    }

    private static bool IsDiskFailure(Exception exception) => exception is IOException or UnauthorizedAccessException;
}
