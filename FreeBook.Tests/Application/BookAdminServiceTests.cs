using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Resources;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Covers the book rules that live outside the repository: the duplicate-name guard
/// must allow an edit that keeps its own name, a book without a new upload keeps the
/// image it already has, and the flash text follows the create/edit split.
/// </summary>
public class BookAdminServiceTests
{
    [Fact]
    public async Task SaveAsync_WithoutName_ReportsInvalidBook()
    {
        var (service, books, _, flash) = Create();

        await service.SaveAsync(new NewBook
        {
            Name = "   ",
            AuthorId = Guid.NewGuid()
        });

        flash.Verify(x => x.Error("lbNotSave", "lbMsgNotSavedOk"), Times.Once);
        books.Verify(x => x.SaveAsync(It.IsAny<BookCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithoutAuthor_ReportsInvalidBook()
    {
        var (service, _, _, flash) = Create();

        await service.SaveAsync(new NewBook { Name = "A book" });

        flash.Verify(x => x.Error("lbNotSave", "lbMsgNotSavedOk"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WithMalformedId_ReportsInvalidBook()
    {
        var (service, _, _, flash) = Create();

        await service.SaveAsync(new NewBook
        {
            BookId = "not-a-guid",
            Name = "A book",
            AuthorId = Guid.NewGuid()
        });

        flash.Verify(x => x.Error("lbNotSave", "lbMsgNotSavedOk"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WhenTheNameBelongsToAnotherBook_ReportsDuplicateName()
    {
        var (service, books, _, flash) = Create();
        books.Setup(x => x.FindByAsync("Duplicated"))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto
            {
                Id = Guid.NewGuid(),
                Name = "Duplicated"
            }));

        await service.SaveAsync(new NewBook
        {
            Name = "Duplicated",
            AuthorId = Guid.NewGuid()
        });

        flash.Verify(x => x.Error("lbNotSave", "lbMsgDuplicateName"), Times.Once);
        books.Verify(x => x.SaveAsync(It.IsAny<BookCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenEditingABookThatKeepsItsName_SavesAndReportsUpdate()
    {
        var (service, books, _, flash) = Create();
        var bookId = Guid.NewGuid();
        books.Setup(x => x.FindByAsync("Same name"))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto { Id = bookId, Name = "Same name" }));
        books.Setup(x => x.FindByIdAsync(bookId))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto { Id = bookId, Name = "Same name" }));
        books.Setup(x => x.SaveAsync(It.IsAny<BookCommand>(), bookId))
            .ReturnsAsync(Result.Success(true));

        await service.SaveAsync(new NewBook
        {
            BookId = bookId.ToString(),
            Name = "Same name",
            AuthorId = Guid.NewGuid()
        });

        flash.Verify(x => x.Success("lbUpdate", "lbMsgUpdatedOk"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WhenEditingToTakeAnotherBooksName_ReportsDuplicateName()
    {
        var (service, books, _, flash) = Create();
        var bookId = Guid.NewGuid();
        books.Setup(x => x.FindByAsync("Taken"))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto
            {
                Id = Guid.NewGuid(),
                Name = "Taken"
            }));

        await service.SaveAsync(new NewBook
        {
            BookId = bookId.ToString(),
            Name = "Taken",
            AuthorId = Guid.NewGuid()
        });

        flash.Verify(x => x.Error("lbNotUpdate", "lbMsgDuplicateName"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WhenTheEditedBookIsMissing_ReportsNotFound()
    {
        var (service, books, _, flash) = Create();
        books.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<BookDto?>(null));

        await service.SaveAsync(new NewBook
        {
            BookId = Guid.NewGuid().ToString(),
            Name = "Exists only in the form",
            AuthorId = Guid.NewGuid()
        });

        flash.Verify(x => x.Error("lbNotUpdate", "lbMsgNotUpdatedOk"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WithoutANewCover_KeepsTheImagePostedByTheEditForm()
    {
        var (service, books, images, flash) = Create();
        var bookId = Guid.NewGuid();
        BookCommand? saved = null;
        books.Setup(x => x.FindByIdAsync(bookId))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto
            {
                Id = bookId,
                Name = "Unchanged",
                ImagePublicId = "bookify/books/old",
                ImageUrl = "https://cdn/old.jpg"
            }));
        books.Setup(x => x.SaveAsync(It.IsAny<BookCommand>(), bookId))
            .Callback<BookCommand, Guid?>((command, _) => saved = command)
            .ReturnsAsync(Result.Success(true));

        await service.SaveAsync(new NewBook
        {
            BookId = bookId.ToString(),
            Name = "Unchanged",
            AuthorId = Guid.NewGuid(),
            ImagePublicId = "bookify/books/old",
            ImageUrl = "https://cdn/old.jpg"
        });

        flash.Verify(x => x.Success("lbUpdate", "lbMsgUpdatedOk"), Times.Once);
        Assert.Equal("bookify/books/old", saved!.ImagePublicId);
        Assert.Equal("https://cdn/old.jpg", saved.ImageUrl);
        images.Verify(x => x.UploadAsync(It.IsAny<IFormFile>(), It.IsAny<string>()), Times.Never);
        images.Verify(x => x.DeleteAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithAnOversizedCover_ReportsCoverImageInvalid()
    {
        var (service, _, images, flash) = Create();

        await service.SaveAsync(new NewBook
        {
            Name = "Too big",
            AuthorId = Guid.NewGuid(),
            CoverImage = CreateFile(Helper.MaxImageSizeBytes + 1, "cover.png")
        });

        flash.Verify(x => x.Error("lbNotSave", "msgCoverImageInvalid"), Times.Once);
        images.Verify(x => x.UploadAsync(It.IsAny<IFormFile>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithAnUnsupportedExtension_ReportsCoverImageInvalid()
    {
        var (service, _, images, flash) = Create();

        await service.SaveAsync(new NewBook
        {
            Name = "Wrong format",
            AuthorId = Guid.NewGuid(),
            CoverImage = CreateFile(1024, "cover.pdf")
        });

        flash.Verify(x => x.Error("lbNotSave", "msgCoverImageInvalid"), Times.Once);
        images.Verify(x => x.UploadAsync(It.IsAny<IFormFile>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenTheUploadFails_ReportsCoverUploadFailed()
    {
        var (service, books, images, flash) = Create();
        images.Setup(x => x.UploadAsync(It.IsAny<IFormFile>(), "books"))
            .ReturnsAsync(new ImageUploadResult { Success = false, Error = "offline" });

        await service.SaveAsync(new NewBook
        {
            Name = "New book",
            AuthorId = Guid.NewGuid(),
            CoverImage = CreateFile(1024, "cover.png")
        });

        flash.Verify(x => x.Error("lbNotSave", "msgCoverImageUploadFailed"), Times.Once);
        books.Verify(x => x.SaveAsync(It.IsAny<BookCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public void ReportInvalidForm_ReportsTheGenericSaveFailure()
    {
        var (service, _, _, flash) = Create();

        service.ReportInvalidForm();

        flash.Verify(x => x.Error("lbNotSave", "lbMsgNotSavedOk"), Times.Once);
    }

    private static IFormFile CreateFile(long length, string fileName) =>
        new FormFile(new MemoryStream(new byte[length]), 0, length, "CoverImage", fileName);

    private static (
        BookAdminService Service,
        Mock<IBookRepository> Books,
        Mock<IImageService> Images,
        Mock<IFlashMessageService> Flash) Create()
    {
        var books = new Mock<IBookRepository>();
        var authors = new Mock<IServiceRepository<AuthorDto, AuthorCommand>>();
        var categories = new Mock<IServiceRepository<CategoryDto, CategoryCommand>>();
        var subCategories = new Mock<IServiceRepository<SubCategoryDto, SubCategoryCommand>>();
        var images = new Mock<IImageService>();

        books.Setup(x => x.FindByAsync(It.IsAny<string>()))
            .ReturnsAsync(Result.Success<BookDto?>(null));
        books.Setup(x => x.SaveAsync(It.IsAny<BookCommand>(), It.IsAny<Guid?>()))
            .ReturnsAsync(Result.Success(true));
        authors.Setup(x => x.GetAllAsync()).ReturnsAsync(Result.Success(new List<AuthorDto>()));
        categories.Setup(x => x.GetAllAsync()).ReturnsAsync(Result.Success(new List<CategoryDto>()));
        subCategories.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<SubCategoryDto>()));

        var flash = new Mock<IFlashMessageService>();
        var localizer = new KeyLocalizer();
        var presenter = new FlashPresenter(flash.Object, localizer);
        var messages = new BookErrorMessageLocalizer(localizer);

        return (
            new BookAdminService(
                books.Object,
                authors.Object,
                categories.Object,
                subCategories.Object,
                images.Object,
                presenter,
                messages),
            books,
            images,
            flash);
    }

    private sealed class KeyLocalizer : IStringLocalizer<ResourceWeb>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => Array.Empty<LocalizedString>();
    }
}
