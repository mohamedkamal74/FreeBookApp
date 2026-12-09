using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Resources;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Localization;
using Moq;

namespace FreeBook.Tests;

/// <summary>Covers the create/update split, id handling and flash wording for book copies.</summary>
public class BookCopyAdminServiceTests
{
    [Fact]
    public async Task SaveAsync_WhenCreating_MapsTheCommandAndReportsSave()
    {
        var (service, copies, _, flash) = Create();
        BookCopyCommand? saved = null;
        copies.Setup(x => x.SaveAsync(It.IsAny<BookCopyCommand>(), It.IsAny<Guid?>()))
            .Callback<BookCopyCommand, Guid?>((command, _) => saved = command)
            .ReturnsAsync(Result.Success(true));
        var bookId = Guid.NewGuid();

        await service.SaveAsync(new NewBookCopy
        {
            BookId = bookId,
            EditionNumber = 2,
            SerialNumber = 17,
            IsAvailableForRental = false
        });

        flash.Verify(x => x.Success("lbSave", "lbMsgSavedOk"), Times.Once);
        Assert.Equal(bookId, saved!.BookId);
        Assert.Equal(2, saved.EditionNumber);
        Assert.Equal(17, saved.SerialNumber);
        Assert.False(saved.IsAvailableForRental);
    }

    [Fact]
    public async Task SaveAsync_WithMalformedId_ReportsUpdateFailureWithoutSaving()
    {
        var (service, copies, _, flash) = Create();

        await service.SaveAsync(new NewBookCopy { BookCopyId = "not-a-guid" });

        flash.Verify(x => x.Error("lbNotUpdate", "lbMsgNotUpdatedOk"), Times.Once);
        copies.Verify(x => x.SaveAsync(
            It.IsAny<BookCopyCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdatingAMissingCopy_ReportsUpdateFailure()
    {
        var (service, copies, _, flash) = Create();
        copies.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<BookCopyDto?>(null));

        await service.SaveAsync(new NewBookCopy
        {
            BookCopyId = Guid.NewGuid().ToString()
        });

        flash.Verify(x => x.Error("lbNotUpdate", "lbMsgNotUpdatedOk"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdating_TargetsTheStoredIdAndReportsUpdate()
    {
        var (service, copies, _, flash) = Create();
        var id = Guid.NewGuid();
        copies.Setup(x => x.FindByIdAsync(id))
            .ReturnsAsync(Result.Success<BookCopyDto?>(new BookCopyDto { Id = id }));
        copies.Setup(x => x.SaveAsync(It.IsAny<BookCopyCommand>(), id))
            .ReturnsAsync(Result.Success(true));

        await service.SaveAsync(new NewBookCopy { BookCopyId = id.ToString() });

        flash.Verify(x => x.Success("lbUpdate", "lbMsgUpdatedOk"), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_DelegatesToTheRepository()
    {
        var (service, copies, _, _) = Create();
        var id = Guid.NewGuid();
        copies.Setup(x => x.DeleteAsync(id)).ReturnsAsync(Result.Success(true));

        var result = await service.DeleteAsync(id);

        Assert.True(result.IsSuccess);
        copies.Verify(x => x.DeleteAsync(id), Times.Once);
    }

    [Fact]
    public async Task GetPageAsync_ReturnsEmptyListsWhenQueriesFail()
    {
        var (service, copies, books, _) = Create();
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
        Mock<IServiceRepository<BookDto, BookCommand>> Books,
        Mock<IFlashMessageService> Flash) Create()
    {
        var copies = new Mock<IBookCopyRepository>();
        var books = new Mock<IServiceRepository<BookDto, BookCommand>>();

        var flash = new Mock<IFlashMessageService>();
        var presenter = new FlashPresenter(flash.Object, new KeyLocalizer());

        return (
            new BookCopyAdminService(copies.Object, books.Object, presenter),
            copies,
            books,
            flash);
    }

    private sealed class KeyLocalizer : IStringLocalizer<ResourceWeb>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => Array.Empty<LocalizedString>();
    }
}
