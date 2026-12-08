using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Http;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Covers the book rules that live outside the repository: the duplicate-name guard
/// must allow an edit that keeps its own name, and a book without a new upload keeps
/// the image it already has.
/// </summary>
public class BookAdminServiceTests
{
    [Fact]
    public async Task SaveAsync_WithoutName_ReturnsInvalidBook()
    {
        var (service, books, _) = Create();

        var result = await service.SaveAsync(new NewBook
        {
            Name = "   ",
            AuthorId = Guid.NewGuid()
        });

        Assert.Equal(ErrorCodes.InvalidBook, result.Error?.Code);
        books.Verify(x => x.SaveAsync(It.IsAny<BookCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithoutAuthor_ReturnsInvalidBook()
    {
        var (service, _, _) = Create();

        var result = await service.SaveAsync(new NewBook { Name = "A book" });

        Assert.Equal(ErrorCodes.InvalidBook, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WithMalformedId_ReturnsInvalidBook()
    {
        var (service, _, _) = Create();

        var result = await service.SaveAsync(new NewBook
        {
            BookId = "not-a-guid",
            Name = "A book",
            AuthorId = Guid.NewGuid()
        });

        Assert.Equal(ErrorCodes.InvalidBook, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WhenTheNameBelongsToAnotherBook_ReturnsDuplicateName()
    {
        var (service, books, _) = Create();
        books.Setup(x => x.FindByAsync("Duplicated"))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto
            {
                Id = Guid.NewGuid(),
                Name = "Duplicated"
            }));

        var result = await service.SaveAsync(new NewBook
        {
            Name = "Duplicated",
            AuthorId = Guid.NewGuid()
        });

        Assert.Equal(ErrorCodes.DuplicateName, result.Error?.Code);
        books.Verify(x => x.SaveAsync(It.IsAny<BookCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenEditingABookThatKeepsItsName_Saves()
    {
        var (service, books, _) = Create();
        var bookId = Guid.NewGuid();
        books.Setup(x => x.FindByAsync("Same name"))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto { Id = bookId, Name = "Same name" }));
        books.Setup(x => x.FindByIdAsync(bookId))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto { Id = bookId, Name = "Same name" }));
        books.Setup(x => x.SaveAsync(It.IsAny<BookCommand>(), bookId))
            .ReturnsAsync(Result.Success(true));

        var result = await service.SaveAsync(new NewBook
        {
            BookId = bookId.ToString(),
            Name = "Same name",
            AuthorId = Guid.NewGuid()
        });

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task SaveAsync_WhenEditingToTakeAnotherBooksName_ReturnsDuplicateName()
    {
        var (service, books, _) = Create();
        var bookId = Guid.NewGuid();
        books.Setup(x => x.FindByAsync("Taken"))
            .ReturnsAsync(Result.Success<BookDto?>(new BookDto
            {
                Id = Guid.NewGuid(),
                Name = "Taken"
            }));

        var result = await service.SaveAsync(new NewBook
        {
            BookId = bookId.ToString(),
            Name = "Taken",
            AuthorId = Guid.NewGuid()
        });

        Assert.Equal(ErrorCodes.DuplicateName, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WhenTheEditedBookIsMissing_ReturnsNotFound()
    {
        var (service, books, _) = Create();
        books.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<BookDto?>(null));

        var result = await service.SaveAsync(new NewBook
        {
            BookId = Guid.NewGuid().ToString(),
            Name = "Exists only in the form",
            AuthorId = Guid.NewGuid()
        });

        Assert.Equal(ErrorCodes.NotFound, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WithoutANewCover_KeepsTheImagePostedByTheEditForm()
    {
        var (service, books, images) = Create();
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

        var result = await service.SaveAsync(new NewBook
        {
            BookId = bookId.ToString(),
            Name = "Unchanged",
            AuthorId = Guid.NewGuid(),
            ImagePublicId = "bookify/books/old",
            ImageUrl = "https://cdn/old.jpg"
        });

        Assert.True(result.IsSuccess);
        Assert.Equal("bookify/books/old", saved!.ImagePublicId);
        Assert.Equal("https://cdn/old.jpg", saved.ImageUrl);
        images.Verify(x => x.UploadAsync(It.IsAny<IFormFile>(), It.IsAny<string>()), Times.Never);
        images.Verify(x => x.DeleteAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithAnOversizedCover_ReturnsCoverImageInvalid()
    {
        var (service, _, images) = Create();

        var result = await service.SaveAsync(new NewBook
        {
            Name = "Too big",
            AuthorId = Guid.NewGuid(),
            CoverImage = CreateFile(Helper.MaxImageSizeBytes + 1, "cover.png")
        });

        Assert.Equal(ErrorCodes.CoverImageInvalid, result.Error?.Code);
        images.Verify(x => x.UploadAsync(It.IsAny<IFormFile>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithAnUnsupportedExtension_ReturnsCoverImageInvalid()
    {
        var (service, _, images) = Create();

        var result = await service.SaveAsync(new NewBook
        {
            Name = "Wrong format",
            AuthorId = Guid.NewGuid(),
            CoverImage = CreateFile(1024, "cover.pdf")
        });

        Assert.Equal(ErrorCodes.CoverImageInvalid, result.Error?.Code);
        images.Verify(x => x.UploadAsync(It.IsAny<IFormFile>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenTheUploadFails_ReturnsCoverUploadFailed()
    {
        var (service, books, images) = Create();
        images.Setup(x => x.UploadAsync(It.IsAny<IFormFile>(), "books"))
            .ReturnsAsync(new ImageUploadResult { Success = false, Error = "offline" });

        var result = await service.SaveAsync(new NewBook
        {
            Name = "New book",
            AuthorId = Guid.NewGuid(),
            CoverImage = CreateFile(1024, "cover.png")
        });

        Assert.Equal(ErrorCodes.CoverUploadFailed, result.Error?.Code);
        books.Verify(x => x.SaveAsync(It.IsAny<BookCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    private static IFormFile CreateFile(long length, string fileName) =>
        new FormFile(new MemoryStream(new byte[length]), 0, length, "CoverImage", fileName);

    private static (
        BookAdminService Service,
        Mock<IBookRepository> Books,
        Mock<IImageService> Images) Create()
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

        return (
            new BookAdminService(
                books.Object,
                authors.Object,
                categories.Object,
                subCategories.Object,
                images.Object),
            books,
            images);
    }
}
