using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Moq;

namespace FreeBook.Tests;

/// <summary>Covers the create/update split and id handling for book copies.</summary>
public class BookCopyAdminServiceTests
{
    [Fact]
    public async Task SaveAsync_WhenCreating_ReturnsTrueAndMapsTheCommand()
    {
        var (service, copies, _) = Create();
        BookCopyCommand? saved = null;
        copies.Setup(x => x.SaveAsync(It.IsAny<BookCopyCommand>(), It.IsAny<Guid?>()))
            .Callback<BookCopyCommand, Guid?>((command, _) => saved = command)
            .ReturnsAsync(Result.Success(true));
        var bookId = Guid.NewGuid();

        var result = await service.SaveAsync(new NewBookCopy
        {
            BookId = bookId,
            EditionNumber = 2,
            SerialNumber = 17,
            IsAvailableForRental = false
        });

        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
        Assert.Equal(bookId, saved!.BookId);
        Assert.Equal(2, saved.EditionNumber);
        Assert.Equal(17, saved.SerialNumber);
        Assert.False(saved.IsAvailableForRental);
    }

    [Fact]
    public async Task SaveAsync_WithMalformedId_ReturnsInvalidRequest()
    {
        var (service, copies, _) = Create();

        var result = await service.SaveAsync(new NewBookCopy { BookCopyId = "not-a-guid" });

        Assert.Equal(ErrorCodes.InvalidRequest, result.Error?.Code);
        copies.Verify(x => x.SaveAsync(
            It.IsAny<BookCopyCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdatingAMissingCopy_ReturnsNotFound()
    {
        var (service, copies, _) = Create();
        copies.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<BookCopyDto?>(null));

        var result = await service.SaveAsync(new NewBookCopy
        {
            BookCopyId = Guid.NewGuid().ToString()
        });

        Assert.Equal(ErrorCodes.NotFound, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdating_ReturnsFalseAndTargetsTheStoredId()
    {
        var (service, copies, _) = Create();
        var id = Guid.NewGuid();
        copies.Setup(x => x.FindByIdAsync(id))
            .ReturnsAsync(Result.Success<BookCopyDto?>(new BookCopyDto { Id = id }));
        copies.Setup(x => x.SaveAsync(It.IsAny<BookCopyCommand>(), id))
            .ReturnsAsync(Result.Success(true));

        var result = await service.SaveAsync(new NewBookCopy { BookCopyId = id.ToString() });

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task DeleteAsync_DelegatesToTheRepository()
    {
        var (service, copies, _) = Create();
        var id = Guid.NewGuid();
        copies.Setup(x => x.DeleteAsync(id)).ReturnsAsync(Result.Success(true));

        var result = await service.DeleteAsync(id);

        Assert.True(result.IsSuccess);
        copies.Verify(x => x.DeleteAsync(id), Times.Once);
    }

    [Fact]
    public async Task GetPageAsync_ReturnsEmptyListsWhenQueriesFail()
    {
        var (service, copies, books) = Create();
        copies.Setup(x => x.GetFilteredAsync(
                It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>()))
            .ReturnsAsync(Result.Failure<List<BookCopyDto>>(ErrorCodes.FindError, "boom"));
        books.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Failure<List<BookDto>>(ErrorCodes.FindError, "boom"));

        var model = await service.GetPageAsync();

        Assert.Empty(model.BookCopies);
        Assert.Empty(model.Books);
        Assert.NotNull(model.NewBookCopy);
    }

    private static (
        BookCopyAdminService Service,
        Mock<IBookCopyRepository> Copies,
        Mock<IServiceRepository<BookDto, BookCommand>> Books) Create()
    {
        var copies = new Mock<IBookCopyRepository>();
        var books = new Mock<IServiceRepository<BookDto, BookCommand>>();

        return (
            new BookCopyAdminService(copies.Object, books.Object),
            copies,
            books);
    }
}
