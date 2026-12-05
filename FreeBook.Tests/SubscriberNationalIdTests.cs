using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// The subscriber NationalId identifies one person, so ServicesSubscriber.SaveAsync
/// owns the uniqueness rule. Every caller (create, edit, blacklist toggle) shares it.
/// </summary>
public class SubscriberNationalIdTests
{
    [Fact]
    public async Task SaveAsync_RejectsDuplicateNationalIdOnCreate()
    {
        using var context = CreateContext();
        var subscribers = CreateService(context);

        Assert.True((await subscribers.SaveAsync(Command("1234567890", "first@test.local"))).IsSuccess);

        var duplicate = await subscribers.SaveAsync(Command("1234567890", "second@test.local"));

        Assert.False(duplicate.IsSuccess);
        Assert.Equal("NATIONAL_ID_DUPLICATE", duplicate.Error?.Code);
        Assert.Single(await context.Subscribers.ToListAsync());
    }

    [Fact]
    public async Task SaveAsync_AllowsUpdateThatKeepsOwnNationalId()
    {
        using var context = CreateContext();
        var subscribers = CreateService(context);
        await subscribers.SaveAsync(Command("1234567890", "first@test.local"));
        var existing = await context.Subscribers.SingleAsync();

        var update = Command("1234567890", "updated@test.local");
        update.FirstName = "Updated";
        var result = await subscribers.SaveAsync(update, existing.Id);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var stored = await context.Subscribers.SingleAsync();
        Assert.Equal("Updated", stored.FirstName);
        Assert.Equal("1234567890", stored.NationalId);
    }

    [Fact]
    public async Task SaveAsync_RejectsUpdateToAnotherSubscribersNationalId()
    {
        using var context = CreateContext();
        var subscribers = CreateService(context);
        await subscribers.SaveAsync(Command("1234567890", "first@test.local"));
        await subscribers.SaveAsync(Command("0987654321", "second@test.local"));
        var second = await context.Subscribers.SingleAsync(x => x.NationalId == "0987654321");

        var result = await subscribers.SaveAsync(Command("1234567890", "second@test.local"), second.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal("NATIONAL_ID_DUPLICATE", result.Error?.Code);
        Assert.Equal("0987654321", (await context.Subscribers.SingleAsync(x => x.Id == second.Id)).NationalId);
    }

    [Fact]
    public async Task SaveAsync_TrimsNationalIdBeforeStoringAndComparing()
    {
        using var context = CreateContext();
        var subscribers = CreateService(context);

        Assert.True((await subscribers.SaveAsync(Command("  1234567890  ", "first@test.local"))).IsSuccess);
        Assert.Equal("1234567890", (await context.Subscribers.SingleAsync()).NationalId);

        var duplicate = await subscribers.SaveAsync(Command("1234567890", "second@test.local"));

        Assert.False(duplicate.IsSuccess);
        Assert.Equal("NATIONAL_ID_DUPLICATE", duplicate.Error?.Code);
        Assert.Single(await context.Subscribers.ToListAsync());
    }

    private static FreeBookDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseInMemoryDatabase($"FreeBookTests_{Guid.NewGuid():N}")
            .Options);

    private static ServicesSubscriber CreateService(FreeBookDbContext context) =>
        new(context, Mock.Of<ILogger<ServicesSubscriber>>());

    private static SubscriberCommand Command(string nationalId, string email) => new()
    {
        FirstName = "Test",
        LastName = "Subscriber",
        DateOfBirth = new DateTime(1990, 1, 1),
        NationalId = nationalId,
        MobileNumber = "01000000000",
        Email = email,
        AreaId = Guid.NewGuid(),
        GovernorateId = Guid.NewGuid()
    };
}
