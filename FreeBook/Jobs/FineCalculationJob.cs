using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Hangfire;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Jobs
{
    [Queue("fines")]
    public class FineCalculationJob
    {
        private readonly IRentalRepository _rentalRepo;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscriberRepo;
        private readonly INotificationRepository _notificationRepo;
        private readonly MemberNotificationService _memberNotifications;
        private readonly ISmsService _smsService;
        private readonly FineSettings _fineSettings;
        private readonly ILogger<FineCalculationJob> _logger;

        public FineCalculationJob(
            IRentalRepository rentalRepo,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscriberRepo,
            INotificationRepository notificationRepo,
            MemberNotificationService memberNotifications,
            ISmsService smsService,
            IOptions<FineSettings> fineSettings,
            ILogger<FineCalculationJob> logger)
        {
            _rentalRepo = rentalRepo;
            _subscriberRepo = subscriberRepo;
            _notificationRepo = notificationRepo;
            _memberNotifications = memberNotifications;
            _smsService = smsService;
            _fineSettings = fineSettings.Value;
            _logger = logger;
        }

        public async Task CalculateDailyFinesAsync()
        {
            try
            {
                _logger.LogInformation("Starting daily fine calculation job");

                var outstandingResult = await _rentalRepo.GetRentalsWithOutstandingFinesAsync();
                if (!outstandingResult.IsSuccess)
                {
                    _logger.LogError("Failed to get rentals with outstanding fines: {Error}", outstandingResult.Error?.Message);
                    return;
                }

                var rentals = outstandingResult.Value ?? new List<RentalDto>();
                var now = DateTime.UtcNow;
                int finesApplied = 0;

                foreach (var rental in rentals)
                {
                    if (rental.PenaltyPaid)
                        continue;

                    // Recalculate the whole rental from its copies. The previous
                    // implementation added daysOverdue * rate on every run, which
                    // compounded the fine and defeated MaxFinePerBook.
                    var totalFine = 0m;
                    var copyFines = new List<CopyFine>();

                    foreach (var copy in rental.RentalCopies)
                    {
                        var effectiveEnd = copy.ReturnDate ?? now;
                        var daysOverdue = (effectiveEnd - copy.EndDate).Days - _fineSettings.GracePeriodDays;
                        if (daysOverdue <= 0)
                            continue;

                        var fine = daysOverdue * _fineSettings.DailyRate;
                        if (fine > _fineSettings.MaxFinePerBook)
                            fine = _fineSettings.MaxFinePerBook;
                        if (fine <= 0)
                            continue;

                        totalFine += fine;
                        copyFines.Add(new CopyFine(copy, daysOverdue, fine));
                    }

                    if (copyFines.Count == 0)
                        continue;

                    // A legacy row can already have the right TotalFine but no
                    // FineAppliedOn. Stamp it once so the timeline can order fines
                    // by the day they were first charged instead of the rental date.
                    var shouldSave = rental.TotalFine != totalFine ||
                        (totalFine > 0 && rental.FineAppliedOn is null);
                    if (shouldSave)
                    {
                        var command = ToCommand(rental);
                        command.TotalFine = totalFine;
                        if (totalFine > 0)
                        {
                            command.FineAppliedOn = rental.FineAppliedOn ?? now;
                        }
                        var saveResult = await _rentalRepo.SaveAsync(command, rental.Id);
                        if (!saveResult.IsSuccess)
                        {
                            _logger.LogWarning("Failed to save rental {RentalId}: {Error}", rental.Id, saveResult.Error?.Message);
                            continue;
                        }
                        if (rental.TotalFine != totalFine)
                        {
                            finesApplied++;
                        }
                    }

                    var subscriberResult = await _subscriberRepo.FindByIdAsync(rental.SubscriberId);
                    if (!subscriberResult.IsSuccess || subscriberResult.Value is null)
                        continue;

                    var subscriber = subscriberResult.Value;
                    foreach (var item in copyFines)
                    {
                        var bookTitle = item.Copy.BookCopy?.Book?.Name ?? string.Empty;
                        var saved = await _notificationRepo.UpsertAsync(new NotificationCommand
                        {
                            Type = NotificationKindDto.FineApplied,
                            DedupeKey = $"fine:{rental.Id}:{item.Copy.BookCopyId}",
                            SubscriberName = subscriber.FullName,
                            BookTitle = bookTitle,
                            Days = item.Days,
                            Amount = item.Fine,
                            TargetUrl = "/Admin/Rentals/Rentals"
                        });
                        if (!saved.IsSuccess)
                        {
                            _logger.LogWarning("Failed to save fine notification: {Error}", saved.Error?.Message);
                            continue;
                        }

                        // The member inbox row is refreshed on every run so the amount stays
                        // current; the outbox dedupe key keeps the email to one per fine.
                        await _memberNotifications.FineAppliedAsync(
                            subscriber,
                            rental.Id,
                            item.Copy.BookCopyId,
                            bookTitle,
                            item.Days,
                            item.Fine);

                        // A daily re-run updates the existing notification; only the
                        // first run should actually message the subscriber by SMS.
                        if (!saved.Value)
                            continue;

                        if (subscriber.HasWhatsApp && !string.IsNullOrEmpty(subscriber.MobileNumber))
                        {
                            await _smsService.SendAsync(subscriber.MobileNumber,
                                $"Bookify: غرامة {item.Fine} على كتاب متأخر. يرجى الدفع.");
                        }
                    }
                }

                _logger.LogInformation("Fine calculation job completed. Fines applied: {Count}", finesApplied);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in fine calculation job");
                throw;
            }
        }

        private static RentalCommand ToCommand(RentalDto rental)
        {
            var command = new RentalCommand
            {
                SubscriberId = rental.SubscriberId,
                StartDate = rental.StartDate,
                PenaltyPaid = rental.PenaltyPaid,
                TotalFine = rental.TotalFine,
                FineAppliedOn = rental.FineAppliedOn,
                PenaltyPaidOn = rental.PenaltyPaidOn
            };

            foreach (var copy in rental.RentalCopies)
            {
                command.RentalCopies.Add(new RentalCopyCommand
                {
                    BookCopyId = copy.BookCopyId,
                    RentalDate = copy.RentalDate,
                    EndDate = copy.EndDate,
                    ReturnDate = copy.ReturnDate,
                    ExtendedOn = copy.ExtendedOn
                });
            }

            return command;
        }

        private sealed record CopyFine(RentalCopyDto Copy, int Days, decimal Fine);
    }
}
