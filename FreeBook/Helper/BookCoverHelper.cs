using System;

namespace FreeBook;

/// <summary>
/// Resolves the cover image shown for a book. Real covers always win; books without
/// an uploaded or linked image fall back to one of the bundled dummy covers, picked
/// deterministically from the book id so a book keeps the same cover across pages.
/// </summary>
public static class BookCoverHelper
{
    public const string FallbackFolder = "/Images/Books";

    private static readonly string[] DummyCovers =
    {
        "dummy-cover-1.svg",
        "dummy-cover-2.svg",
        "dummy-cover-3.svg",
        "dummy-cover-4.svg",
        "dummy-cover-5.svg",
        "dummy-cover-6.svg"
    };

    public static string Resolve(
        string? imageUrl,
        string? imageThumbnailUrl,
        Guid? bookId,
        bool preferThumbnail = true)
    {
        var preferred = preferThumbnail
            ? (string.IsNullOrWhiteSpace(imageThumbnailUrl) ? imageUrl : imageThumbnailUrl)
            : (string.IsNullOrWhiteSpace(imageUrl) ? imageThumbnailUrl : imageUrl);

        if (!string.IsNullOrWhiteSpace(preferred))
        {
            return preferred;
        }

        var bytes = (bookId ?? Guid.Empty).ToByteArray();
        var index = (BitConverter.ToInt32(bytes, 0) & int.MaxValue) % DummyCovers.Length;
        return $"{FallbackFolder}/{DummyCovers[index]}";
    }
}
