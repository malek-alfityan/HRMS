using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;

namespace HRMS.Infrastructure.Employees;

/// <summary>
/// Photo files on disk, in a folder outside wwwroot, so no address leads to them directly.
/// Files get a random name; nothing from the uploaded file name is used.
/// </summary>
internal sealed class PhotoStore(string folder)
{
    public const int MaxBytes = 2 * 1024 * 1024;

    private static readonly (byte[] FirstBytes, string Extension, string ContentType)[] Types =
    [
        ([0xFF, 0xD8, 0xFF], ".jpg", "image/jpeg"),
        ([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], ".png", "image/png"),
    ];

    /// <returns>The name to keep in the database.</returns>
    public async Task<string> SaveAsync(PhotoUpload photo, CancellationToken cancellationToken)
    {
        if (photo.Content.Length > MaxBytes)
        {
            throw new DomainException(UserMessages.PhotoTooLarge, "Photo");
        }

        // The name and type sent by the browser can be anything, so the file itself is checked.
        var start = new byte[8];
        var length = await photo.Content.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken);
        var extension = Types.FirstOrDefault(type => start.AsSpan(0, length).StartsWith(type.FirstBytes)).Extension
            ?? throw new DomainException(UserMessages.PhotoNotSupported, "Photo");
        photo.Content.Position = 0;

        Directory.CreateDirectory(folder);
        var name = $"{Guid.NewGuid():N}{extension}";
        await using var file = new FileStream(Path.Combine(folder, name), FileMode.CreateNew);
        await photo.Content.CopyToAsync(file, cancellationToken);
        return name;
    }

    /// <returns>Null when the file is missing.</returns>
    public PhotoFile? Open(string name)
    {
        var path = Path.Combine(folder, name);
        return File.Exists(path)
            ? new PhotoFile(File.OpenRead(path), Types.Single(type => type.Extension == Path.GetExtension(name)).ContentType)
            : null;
    }

    public void Delete(string name) => File.Delete(Path.Combine(folder, name));
}
