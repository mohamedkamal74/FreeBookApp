using System;
using System.Text.RegularExpressions;
using Xunit;

namespace FreeBook.Tests;

public class BookCoverHelperTests
{
    [Fact]
    public void Resolve_PrefersThumbnailThenImage()
    {
        Assert.Equal("/covers/thumb.png", BookCoverHelper.Resolve("/covers/full.png", "/covers/thumb.png", Guid.NewGuid()));
        Assert.Equal(
            "/covers/full.png",
            BookCoverHelper.Resolve("/covers/full.png", "/covers/thumb.png", Guid.NewGuid(), preferThumbnail: false));
        Assert.Equal(
            "/covers/full.png",
            BookCoverHelper.Resolve("/covers/full.png", null, Guid.NewGuid()));
    }

    [Fact]
    public void Resolve_FallsBackToDeterministicDummyCover()
    {
        var bookId = Guid.NewGuid();

        var first = BookCoverHelper.Resolve(null, null, bookId);
        var second = BookCoverHelper.Resolve("", "  ", bookId);

        Assert.Equal(first, second);
        Assert.Matches(new Regex("^/Images/Books/dummy-cover-[1-6]\\.svg$"), first);
    }

    [Fact]
    public void Resolve_WithoutBookId_StillReturnsDummyCover()
    {
        var cover = BookCoverHelper.Resolve(null, null, null);

        Assert.Matches(new Regex("^/Images/Books/dummy-cover-[1-6]\\.svg$"), cover);
    }
}
