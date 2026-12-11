using CityScript.Api.Infrastructure.Uploads;

namespace CityScript.Api.Features.Locations.Shared;

/// <summary>
/// Файли фото, які адміністратор завантажує в <c>uploads/locations/&lt;id&gt;/admin_*.jpg|png</c> (spec §4.4a).
/// Шлях у <c>photo_paths</c> — відносний до теки uploads, як у кураторського імпорту й Serper.
/// </summary>
public sealed class LocationPhotoStore(IHostEnvironment environment, IConfiguration configuration)
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public const string AdminPrefix = "admin_";

    private readonly string _root = UploadsSetup.ResolvePath(environment, configuration);

    /// <summary>Розширення за сигнатурою файлу: JPEG або PNG; інакше null.</summary>
    public static string? DetectExtension(ReadOnlySpan<byte> head) =>
        head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF ? ".jpg"
        : head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? ".png"
        : null;

    /// <summary>Зберігає вміст і повертає відносний шлях для <c>photo_paths</c>.</summary>
    public async Task<string> SaveAsync(Guid locationId, byte[] content, string extension, CancellationToken ct)
    {
        var relative = $"locations/{locationId}/{AdminPrefix}{Guid.NewGuid():N}{extension}";
        var full = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, content, ct);
        return relative;
    }

    /// <summary>
    /// Видаляє файл, лише якщо його завантажив адміністратор: кураторські фото й фото Serper лишаються на диску,
    /// бо скрипти імпорту на них спираються.
    /// </summary>
    public void DeleteIfAdminUpload(Guid locationId, string relative)
    {
        if (!relative.StartsWith($"locations/{locationId}/{AdminPrefix}", StringComparison.Ordinal) || relative.Contains(".."))
        {
            return;
        }

        var full = Path.Combine(_root, relative);
        if (File.Exists(full))
        {
            File.Delete(full);
        }
    }
}
