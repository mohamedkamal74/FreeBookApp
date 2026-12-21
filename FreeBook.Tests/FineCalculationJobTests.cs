using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Jobs;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace FreeBook.Tests;

public class FineCalculationJobTests
{
    private static FreeBookDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseInMemoryDatabase($"FreeBookFineJob_{Guid.NewGuid():N}")
            .Options);

    private static FineCalculationJob CreateJob(
        FreeBookDbContext context,
        Mock<IRentalRepository> rentals,
        Mock<INotificationRepository> notifications,
        Mock<IServiceRepository<SubscriberDto, SubscriberCommand>> subscribers,
        Mock<ISmsService> sms,
        FineSettings? settings = null)
    {
        var memberNotifications = new MemberNotificationService(
            new ServicesMemberNotification(context, Mock.Of<ILogger<ServicesMemberNotification>>()),
            new ServicesEmailOutbox(context, Mock.Of<ILogger<ServicesEmailOutbox>>()),
            Options.Create(new EmailSettings()),
            Options.Create(settings ?? new FineSettings()),
            Mock.Of<ILogger<MemberNotificationService>>());

        return new FineCalculationJob(
            rentals.Object,
            subscribers.Object,
            notifications.Object,
            memberNotifications,
            sms.Object,
            Options.Create(settings ?? new FineSettings { DailyRate = 1m, GracePeriodDays = 0, MaxFinePerBook = 50m }),
            Mock.Of<ILogger<FineCalculationJob>>());
    }
    [Fact]
    public async Task CalculateDailyFines_IsIdempotentAndCapsEachCopy()
    {
        var now = DateTime.UtcNow;
        var rental = new RentalDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = Guid.NewGuid(),
            StartDate = now.AddDays(-30),
            RentalCopies = new List<RentalCopyDto>
            {
                new() { BookCopyId = Guid.NewGuid(), RentalDate = now.AddDays(-130), EndDate = now.AddDays(-120) },
                new() { BookCopyId = Guid.NewGuid(), RentalDate = now.AddDays(-115), EndDate = now.AddDays(-100) }
            }
        };

        var rentals = new Mock<IRentalRepository>();
        rentals.Setup(r => r.GetRentalsWithOutstandingFinesAsync())
            .ReturnsAsync(Result.Success(new List<RentalDto> { rental }));

        RentalCommand? saved = null;
        var saveCount = 0;
        rentals.Setup(r => r.SaveAsync(It.IsAny<RentalCommand>(), It.IsAny<Guid?>()))
            .Callback<RentalCommand, Guid?>((command, _) =>
            {
                saved = command;
                saveCount++;
            })
            .ReturnsAsync(Result.Success(true));

        var subscribers = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        subscribers.Setup(s => s.FindByIdAsync(rental.SubscriberId))
            .ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto
            {
                Id = rental.SubscriberId,
                FirstName = "Fine",
                LastName = "Tester",
                HasWhatsApp = true,
                MobileNumber = "0000000000"
            }));

        var notifications = new Mock<INotificationRepository>();
        var seenKeys = new HashSet<string>();
        notifications.Setup(n => n.UpsertAsync(It.IsAny<NotificationCommand>()))
            .ReturnsAsync((NotificationCommand command) =>
                Result.Success(seenKeys.Add(command.DedupeKey)));

        var sms = new Mock<ISmsService>();
        using var context = CreateContext();
        var job = CreateJob(context, rentals, notifications, subscribers, sms);

        await job.CalculateDailyFinesAsync();

        Assert.NotNull(saved);
        Assert.Equal(100m, saved!.TotalFine);
        Assert.NotNull(saved.FineAppliedOn);
        Assert.Equal(1, saveCount);
        sms.Verify(s => s.SendAsync("0000000000", It.IsAny<string>()), Times.Exactly(2));

        // Simulate the persisted value and run the same day's job again.
        rental.TotalFine = saved.TotalFine;
        rental.FineAppliedOn = saved.FineAppliedOn;
        await job.CalculateDailyFinesAsync();

        Assert.Equal(1, saveCount);
        sms.Verify(s => s.SendAsync("0000000000", It.IsAny<string>()), Times.Exactly(2));
    }

    [Fact]
    public async Task CalculateDailyFines_BackfillsAppliedOnForLegacyRental()
    {
        var endDate = DateTime.UtcNow.AddDays(-10);
        var rental = new RentalDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = Guid.NewGuid(),
            StartDate = endDate.AddDays(-7),
            TotalFine = 3m,
            RentalCopies = new List<RentalCopyDto>
            {
                new()
                {
                    BookCopyId = Guid.NewGuid(),
                    RentalDate = endDate.AddDays(-7),
                    EndDate = endDate,
                    ReturnDate = endDate.AddDays(3)
                }
            }
        };

        var rentals = new Mock<IRentalRepository>();
        rentals.Setup(r => r.GetRentalsWithOutstandingFinesAsync())
            .ReturnsAsync(Result.Success(new List<RentalDto> { rental }));

        RentalCommand? saved = null;
        var saveCount = 0;
        rentals.Setup(r => r.SaveAsync(It.IsAny<RentalCommand>(), It.IsAny<Guid?>()))
            .Callback<RentalCommand, Guid?>((command, _) =>
            {
                saved = command;
                saveCount++;
            })
            .ReturnsAsync(Result.Success(true));

        var subscribers = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        subscribers.Setup(s => s.FindByIdAsync(rental.SubscriberId))
            .ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto
            {
                Id = rental.SubscriberId,
                FirstName = "Legacy",
                LastName = "Fine"
            }));
        var notifications = new Mock<INotificationRepository>();
        notifications.Setup(n => n.UpsertAsync(It.IsAny<NotificationCommand>()))
            .ReturnsAsync(Result.Success(true));

        using var context = CreateContext();
        var job = CreateJob(
            context,
            rentals,
            notifications,
            subscribers,
            new Mock<ISmsService>());

        await job.CalculateDailyFinesAsync();

        Assert.NotNull(saved);
        Assert.Equal(3m, saved!.TotalFine);
        Assert.NotNull(saved.FineAppliedOn);
        Assert.Equal(1, saveCount);

        rental.FineAppliedOn = saved.FineAppliedOn;
        await job.CalculateDailyFinesAsync();

        Assert.Equal(1, saveCount);
    }

    [Fact]
    public async Task CalculateDailyFines_ChargesLateReturnedCopies()
    {
        var now = DateTime.UtcNow;
        var endDate = now.AddDays(-10);
        var rental = new RentalDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = Guid.NewGuid(),
            StartDate = endDate.AddDays(-7),
            RentalCopies = new List<RentalCopyDto>
            {
                new()
                {
                    BookCopyId = Guid.NewGuid(),
                    RentalDate = endDate.AddDays(-7),
                    EndDate = endDate,
                    ReturnDate = endDate.AddDays(3)
                }
            }
        };

        var rentals = new Mock<IRentalRepository>();
        rentals.Setup(r => r.GetRentalsWithOutstandingFinesAsync())
            .ReturnsAsync(Result.Success(new List<RentalDto> { rental }));

        RentalCommand? saved = null;
        rentals.Setup(r => r.SaveAsync(It.IsAny<RentalCommand>(), It.IsAny<Guid?>()))
            .Callback<RentalCommand, Guid?>((command, _) => saved = command)
            .ReturnsAsync(Result.Success(true));

        var subscribers = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        subscribers.Setup(s => s.FindByIdAsync(rental.SubscriberId))
            .ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto
            {
                Id = rental.SubscriberId,
                FirstName = "Late",
                LastName = "Return"
            }));

        var notifications = new Mock<INotificationRepository>();
        notifications.Setup(n => n.UpsertAsync(It.IsAny<NotificationCommand>()))
            .ReturnsAsync(Result.Success(true));

        using var context = CreateContext();
        var job = CreateJob(
            context,
            rentals,
            notifications,
            subscribers,
            new Mock<ISmsService>());

        await job.CalculateDailyFinesAsync();

        Assert.NotNull(saved);
        Assert.Equal(3m, saved!.TotalFine);
    }

    [Fact]
    public async Task CalculateDailyFines_SkipsSettledRentals()
    {
        var rental = new RentalDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = Guid.NewGuid(),
            PenaltyPaid = true,
            TotalFine = 25m,
            RentalCopies = new List<RentalCopyDto>
            {
                new()
                {
                    BookCopyId = Guid.NewGuid(),
                    RentalDate = DateTime.UtcNow.AddDays(-30),
                    EndDate = DateTime.UtcNow.AddDays(-20)
                }
            }
        };

        var rentals = new Mock<IRentalRepository>();
        rentals.Setup(r => r.GetRentalsWithOutstandingFinesAsync())
            .ReturnsAsync(Result.Success(new List<RentalDto> { rental }));

        using var context = CreateContext();
        var notifications = new Mock<INotificationRepository>();
        var job = CreateJob(
            context,
            rentals,
            notifications,
            new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>(),
            new Mock<ISmsService>());

        await job.CalculateDailyFinesAsync();

        rentals.Verify(r => r.SaveAsync(It.IsAny<RentalCommand>(), It.IsAny<Guid?>()), Times.Never);
        notifications.Verify(n => n.UpsertAsync(It.IsAny<NotificationCommand>()), Times.Never);
    }

    [Fact]
    public async Task CalculateDailyFines_DoesNotChargeCopiesInsideGracePeriod()
    {
        var rental = new RentalDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = Guid.NewGuid(),
            RentalCopies = new List<RentalCopyDto>
            {
                new()
                {
                    BookCopyId = Guid.NewGuid(),
                    RentalDate = DateTime.UtcNow.AddDays(-10),
                    EndDate = DateTime.UtcNow.AddDays(-2)
                }
            }
        };

        using var context = CreateContext();
        var rentals = new Mock<IRentalRepository>();
        rentals.Setup(r => r.GetRentalsWithOutstandingFinesAsync())
            .ReturnsAsync(Result.Success(new List<RentalDto> { rental }));

        var job = CreateJob(
            context,
            rentals,
            new Mock<INotificationRepository>(),
            new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>(),
            new Mock<ISmsService>(),
            new FineSettings { DailyRate = 1m, GracePeriodDays = 3, MaxFinePerBook = 50m });

        await job.CalculateDailyFinesAsync();

        rentals.Verify(r => r.SaveAsync(It.IsAny<RentalCommand>(), It.IsAny<Guid?>()), Times.Never);
    }
}
