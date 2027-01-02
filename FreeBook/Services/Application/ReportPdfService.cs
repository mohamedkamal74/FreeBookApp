using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FreeBook.Resources;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Localization;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Query values supplied by the report page when requesting a PDF export.
    /// </summary>
    public sealed class ReportPdfRequest
    {
        public string Report { get; set; } = string.Empty;
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }
        public Guid? CategoryId { get; set; }
        public Guid? AuthorId { get; set; }
        public Guid? SubscriberId { get; set; }
        public FinePaymentStatus? PaymentStatus { get; set; }
        public bool AvailableOnly { get; set; }
        public int Days { get; set; } = Domin.Entity.Helper.ExpiringSubscriptionWindowDays;
    }

    /// <summary>
    /// Generated PDF payload and the file name suggested to the browser.
    /// </summary>
    public sealed class ReportPdfResult
    {
        public byte[] Content { get; init; } = Array.Empty<byte>();
        public string FileName { get; init; } = string.Empty;
    }

    /// <summary>
    /// Builds downloadable PDF files for the admin report pages. The PDF reuses the
    /// same filtered report queries as the on-screen tables and relies on QuestPDF's
    /// RTL and Arabic shaping support with the bundled Amiri font.
    /// </summary>
    public sealed class ReportPdfService
    {
        private const string FontFamily = "Amiri";

        private readonly ReportAdminService _reports;
        private readonly IStringLocalizer<ResourceWeb> _localizer;

        static ReportPdfService()
        {
            QuestPDF.Settings.License = LicenseType.Community;
            FontManager.RegisterFontFromEmbeddedResource(
                typeof(ReportPdfService).Assembly,
                "FreeBook.Fonts.Amiri-Regular.ttf");
            FontManager.RegisterFontFromEmbeddedResource(
                typeof(ReportPdfService).Assembly,
                "FreeBook.Fonts.Amiri-Bold.ttf");
        }

        public ReportPdfService(ReportAdminService reports, IStringLocalizer<ResourceWeb> localizer)
        {
            _reports = reports;
            _localizer = localizer;
        }

        public async Task<ReportPdfResult?> ExportAsync(ReportPdfRequest request)
        {
            var isRtl = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
                .Equals("ar", StringComparison.OrdinalIgnoreCase);

            var slug = request.Report.Trim().ToLowerInvariant();
            var canonicalName = slug switch
            {
                "overduebooks" => "OverdueBooks",
                "popularbooks" => "PopularBooks",
                "activesubscribers" => "ActiveSubscribers",
                "expiringsubscriptions" => "ExpiringSubscriptions",
                "rentalhistory" => "RentalHistory",
                "booksbycategory" => "BooksByCategory",
                "booksbyauthor" => "BooksByAuthor",
                "books" => "Books",
                "fines" => "Fines",
                _ => null
            };

            if (canonicalName == null)
            {
                return null;
            }

            var model = slug switch
            {
                "overduebooks" => await BuildOverdueBooksAsync(isRtl),
                "popularbooks" => await BuildPopularBooksAsync(request, isRtl),
                "activesubscribers" => await BuildActiveSubscribersAsync(isRtl),
                "expiringsubscriptions" => await BuildExpiringSubscriptionsAsync(request, isRtl),
                "rentalhistory" => await BuildRentalHistoryAsync(request, isRtl),
                "booksbycategory" => await BuildBooksByCategoryAsync(isRtl),
                "booksbyauthor" => await BuildBooksByAuthorAsync(isRtl),
                "books" => await BuildBooksAsync(request, isRtl),
                _ => await BuildFinesAsync(request, isRtl)
            };

            var content = BuildDocument(model);
            var fileName = $"{canonicalName}-{DateTime.UtcNow:yyyyMMdd-HHmm}.pdf";
            return new ReportPdfResult { Content = content, FileName = fileName };
        }

        private async Task<PdfReportModel> BuildOverdueBooksAsync(bool isRtl)
        {
            var rows = await _reports.GetOverdueBooksAsync();
            var model = CreateModel(_localizer["lbOverdueBooks"].Value, isRtl);

            model.Columns.AddRange(new[]
            {
                new PdfColumn(_localizer["lbSubscriber"].Value, 2.4f),
                new PdfColumn(_localizer["lbBookName"].Value, 2.4f),
                new PdfColumn(_localizer["lbRentalDate"].Value, 1.1f),
                new PdfColumn(_localizer["lbEndDate"].Value, 1.1f),
                new PdfColumn(_localizer["lbDaysOverdue"].Value, 1f),
                new PdfColumn(_localizer["lbPenaltyPaid"].Value, 1.1f)
            });

            var now = DateTime.UtcNow;
            foreach (var row in rows)
            {
                var daysOverdue = (now - row.EndDate).Days;
                model.Rows.Add(new[]
                {
                    Value(row.SubscriberName),
                    Value(row.BookName),
                    FormatDate(row.RentalDate),
                    FormatDate(row.EndDate),
                    $"{daysOverdue} {L("lbDays")}",
                    row.PenaltyPaid ? L("lbPaid") : L("lbPending")
                });
            }

            return model;
        }

        private async Task<PdfReportModel> BuildPopularBooksAsync(ReportPdfRequest request, bool isRtl)
        {
            var data = await _reports.GetPopularBooksAsync(new PopularBooksReportFilter
            {
                DateFrom = request.DateFrom,
                DateTo = request.DateTo,
                CategoryId = request.CategoryId,
                AuthorId = request.AuthorId
            });

            var model = CreateModel(_localizer["lbPopularBooks"].Value, isRtl);
            AddFilter(model.Filters, L("lbDateFrom"), FormatOptionalDate(request.DateFrom));
            AddFilter(model.Filters, L("lbDateTo"), FormatOptionalDate(request.DateTo));
            AddFilter(model.Filters, L("lbCategory"), OptionName(data.Filter.Categories, request.CategoryId));
            AddFilter(model.Filters, L("lbAuthor"), OptionName(data.Filter.Authors, request.AuthorId));

            model.Summary.Add(new PdfSummaryItem(L("lbTotalRentals"), data.TotalRentals.ToString(CultureInfo.InvariantCulture)));
            model.Columns.AddRange(new[]
            {
                new PdfColumn(L("lbRank"), 0.6f),
                new PdfColumn(L("lbBookName"), 3f),
                new PdfColumn(L("lbAuthor"), 2f),
                new PdfColumn(L("lbCategory"), 2f),
                new PdfColumn(L("lbRentalCount"), 1f)
            });

            var rank = 1;
            foreach (var row in data.Rows)
            {
                model.Rows.Add(new[]
                {
                    rank.ToString(CultureInfo.InvariantCulture),
                    Value(row.BookName),
                    Value(row.AuthorName),
                    Value(row.CategoryName),
                    row.RentalCount.ToString(CultureInfo.InvariantCulture)
                });
                rank++;
            }

            return model;
        }

        private async Task<PdfReportModel> BuildActiveSubscribersAsync(bool isRtl)
        {
            var rows = await _reports.GetActiveSubscribersAsync();
            var model = CreateModel(_localizer["lbActiveSubscribers"].Value, isRtl);

            model.Columns.AddRange(new[]
            {
                new PdfColumn(L("lbSubscriber"), 2.2f),
                new PdfColumn(L("lbNationalId"), 1.4f),
                new PdfColumn(L("lbMobileNumber"), 1.4f),
                new PdfColumn(L("lbEmail"), 2.2f),
                new PdfColumn(L("lbArea"), 1.4f),
                new PdfColumn(L("lbGovernorate"), 1.4f),
                new PdfColumn(L("lbSubscriptionEnd"), 1.4f)
            });

            foreach (var row in rows)
            {
                model.Rows.Add(new[]
                {
                    Value(row.FullName),
                    Value(row.NationalId),
                    Value(row.MobileNumber),
                    Value(row.Email),
                    Value(row.AreaName),
                    Value(row.GovernorateName),
                    FormatOptionalDate(row.ActiveSubscriptionEndDate)
                });
            }

            return model;
        }

        private async Task<PdfReportModel> BuildExpiringSubscriptionsAsync(ReportPdfRequest request, bool isRtl)
        {
            var data = await _reports.GetExpiringSubscriptionsAsync(request.Days);
            var model = CreateModel(_localizer["lbExpiringSubscriptions"].Value, isRtl);
            AddFilter(model.Filters, L("lbDays"), data.Days.ToString(CultureInfo.InvariantCulture));

            model.Columns.AddRange(new[]
            {
                new PdfColumn(L("lbSubscriber"), 2.1f),
                new PdfColumn(L("lbNationalId"), 1.3f),
                new PdfColumn(L("lbMobileNumber"), 1.3f),
                new PdfColumn(L("lbEmail"), 2.1f),
                new PdfColumn(L("lbStartDate"), 1.1f),
                new PdfColumn(L("lbEndDate"), 1.1f),
                new PdfColumn(L("lbDaysLeft"), 1f)
            });

            var now = DateTime.UtcNow;
            foreach (var row in data.Subscriptions)
            {
                var daysLeft = (row.EndDate - now).Days;
                model.Rows.Add(new[]
                {
                    Value(row.SubscriberName),
                    Value(row.NationalId),
                    Value(row.MobileNumber),
                    Value(row.Email),
                    FormatDate(row.StartDate),
                    FormatDate(row.EndDate),
                    $"{daysLeft} {L("lbDays")}"
                });
            }

            return model;
        }

        private async Task<PdfReportModel> BuildRentalHistoryAsync(ReportPdfRequest request, bool isRtl)
        {
            var data = await _reports.GetRentalHistoryAsync(request.SubscriberId);
            var model = CreateModel(_localizer["lbRentalHistory"].Value, isRtl);
            AddFilter(model.Filters, L("lbSubscriber"), OptionName(data.Subscribers, request.SubscriberId));

            model.Columns.AddRange(new[]
            {
                new PdfColumn(L("lbSubscriber"), 2.2f),
                new PdfColumn(L("lbBookName"), 2.4f),
                new PdfColumn(L("lbRentalDate"), 1.1f),
                new PdfColumn(L("lbEndDate"), 1.1f),
                new PdfColumn(L("lbReturnDate"), 1.1f),
                new PdfColumn(L("lbStatus"), 1f)
            });

            var now = DateTime.UtcNow;
            foreach (var row in data.Rentals)
            {
                var status = row.ReturnDate != null
                    ? L("lbReturned")
                    : row.EndDate < now ? L("lbOverdue") : L("lbActive");

                model.Rows.Add(new[]
                {
                    Value(row.SubscriberName),
                    Value(row.BookName),
                    FormatDate(row.RentalDate),
                    FormatDate(row.EndDate),
                    FormatOptionalDate(row.ReturnDate),
                    status
                });
            }

            return model;
        }

        private async Task<PdfReportModel> BuildBooksByCategoryAsync(bool isRtl)
        {
            var rows = await _reports.GetBooksByCategoryAsync();
            var model = CreateModel(_localizer["lbBooksByCategory"].Value, isRtl);

            model.Columns.AddRange(new[]
            {
                new PdfColumn(L("lbCategory"), 3f),
                new PdfColumn(L("lbBookCount"), 1f)
            });

            foreach (var row in rows)
            {
                model.Rows.Add(new[]
                {
                    Value(row.CategoryName),
                    row.Count.ToString(CultureInfo.InvariantCulture)
                });
            }

            return model;
        }

        private async Task<PdfReportModel> BuildBooksByAuthorAsync(bool isRtl)
        {
            var rows = await _reports.GetBooksByAuthorAsync();
            var model = CreateModel(_localizer["lbBooksByAuthor"].Value, isRtl);

            model.Columns.AddRange(new[]
            {
                new PdfColumn(L("lbAuthor"), 3f),
                new PdfColumn(L("lbBookCount"), 1f)
            });

            foreach (var row in rows)
            {
                model.Rows.Add(new[]
                {
                    Value(row.AuthorName),
                    row.Count.ToString(CultureInfo.InvariantCulture)
                });
            }

            return model;
        }

        private async Task<PdfReportModel> BuildBooksAsync(ReportPdfRequest request, bool isRtl)
        {
            var data = await _reports.GetBooksAsync(new BookInventoryQuery
            {
                AuthorId = request.AuthorId,
                CategoryId = request.CategoryId,
                AvailableOnly = request.AvailableOnly
            });

            var model = CreateModel(_localizer["lbBooksReport"].Value, isRtl);
            AddFilter(model.Filters, L("lbAuthor"), OptionName(data.Filter.Authors, request.AuthorId));
            AddFilter(model.Filters, L("lbCategory"), OptionName(data.Filter.Categories, request.CategoryId));
            if (request.AvailableOnly)
            {
                AddFilter(model.Filters, L("lbAvailableForRental"), L("lbYes"));
            }

            model.Columns.AddRange(new[]
            {
                new PdfColumn(L("lbBookName"), 2.8f),
                new PdfColumn(L("lbAuthor"), 2f),
                new PdfColumn(L("lbCategory"), 1.5f),
                new PdfColumn(L("lbSubCategory"), 1.5f),
                new PdfColumn(L("lbPublisher"), 1.8f),
                new PdfColumn(L("lbHall"), 1.1f),
                new PdfColumn(L("lbBookCopies"), 0.9f),
                new PdfColumn(L("lbAvailableCopies"), 0.9f),
                new PdfColumn(L("lbRentalCount"), 0.9f),
                new PdfColumn(L("lbAvailability"), 1.2f)
            });

            foreach (var row in data.Rows)
            {
                model.Rows.Add(new[]
                {
                    Value(row.BookName),
                    Value(row.AuthorName),
                    Value(row.CategoryName),
                    Value(row.SubCategoryName),
                    Value(row.Publisher),
                    Value(row.Hall),
                    row.CopyCount.ToString(CultureInfo.InvariantCulture),
                    row.AvailableCopyCount.ToString(CultureInfo.InvariantCulture),
                    row.RentalCount.ToString(CultureInfo.InvariantCulture),
                    row.IsAvailableForRental ? L("lbAvailable") : L("lbUnavailable")
                });
            }

            return model;
        }

        private async Task<PdfReportModel> BuildFinesAsync(ReportPdfRequest request, bool isRtl)
        {
            var data = await _reports.GetFinesAsync(new FineReportFilter
            {
                DateFrom = request.DateFrom,
                DateTo = request.DateTo,
                SubscriberId = request.SubscriberId,
                PaymentStatus = request.PaymentStatus
            });

            var model = CreateModel(_localizer["lbFinesReport"].Value, isRtl);
            AddFilter(model.Filters, L("lbDateFrom"), FormatOptionalDate(request.DateFrom));
            AddFilter(model.Filters, L("lbDateTo"), FormatOptionalDate(request.DateTo));
            AddFilter(model.Filters, L("lbSubscriber"), OptionName(data.Filter.Subscribers, request.SubscriberId));
            if (request.PaymentStatus.HasValue && request.PaymentStatus != FinePaymentStatus.All)
            {
                AddFilter(
                    model.Filters,
                    L("lbPaymentStatus"),
                    request.PaymentStatus == FinePaymentStatus.Paid ? L("lbPaid") : L("lbPending"));
            }

            model.Summary.AddRange(new[]
            {
                new PdfSummaryItem(L("lbOverdueCount"), data.Summary.TotalOverdueRentals.ToString(CultureInfo.InvariantCulture)),
                new PdfSummaryItem(L("lbTotalFines"), data.Summary.TotalFines.ToString("0.00", CultureInfo.InvariantCulture)),
                new PdfSummaryItem(L("lbCollectedFines"), data.Summary.CollectedFines.ToString("0.00", CultureInfo.InvariantCulture)),
                new PdfSummaryItem(L("lbPendingFines"), data.Summary.PendingFines.ToString("0.00", CultureInfo.InvariantCulture))
            });

            model.Columns.AddRange(new[]
            {
                new PdfColumn(L("lbSubscriber"), 1.8f),
                new PdfColumn(L("lbBookName"), 1.8f),
                new PdfColumn(L("lbRentalDate"), 1f),
                new PdfColumn(L("lbEndDate"), 1f),
                new PdfColumn(L("lbReturnDate"), 1f),
                new PdfColumn(L("lbDaysOverdue"), 0.8f),
                new PdfColumn(L("lbFineAmount"), 1f),
                new PdfColumn(L("lbPenaltyPaid"), 0.9f),
                new PdfColumn(L("lbFineAppliedOn"), 1.1f),
                new PdfColumn(L("lbPenaltyPaidOn"), 1.1f)
            });

            foreach (var row in data.Rows)
            {
                model.Rows.Add(new[]
                {
                    Value(row.SubscriberName),
                    Value(row.BookName),
                    FormatDate(row.RentalDate),
                    FormatDate(row.EndDate),
                    FormatOptionalDate(row.ReturnDate),
                    row.DaysOverdue.ToString(CultureInfo.InvariantCulture),
                    row.FineAmount.ToString("0.00", CultureInfo.InvariantCulture),
                    row.PenaltyPaid ? L("lbPaid") : L("lbPending"),
                    FormatOptionalDate(row.FineAppliedOn),
                    FormatOptionalDate(row.PenaltyPaidOn)
                });
            }

            return model;
        }

        private byte[] BuildDocument(PdfReportModel model)
        {
            var isRtl = model.IsRtl;

            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(model.Columns.Count >= 6 ? PageSizes.A4.Landscape() : PageSizes.A4);
                    page.Margin(24);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(style => style
                        .FontFamily(FontFamily)
                        .FontSize(8)
                        .FontColor(Colors.Grey.Darken4));

                    if (isRtl)
                    {
                        page.ContentFromRightToLeft();
                    }

                    page.Header().Column(header =>
                    {
                        header.Item().Text(model.Title).FontSize(18).Bold().FontColor(Colors.Blue.Darken2);
                        header.Item().PaddingTop(2).Text($"{L("lbGeneratedOn")}: {DateTime.Now:yyyy-MM-dd HH:mm}")
                            .FontSize(8).FontColor(Colors.Grey.Darken1);

                        if (model.Filters.Count > 0)
                        {
                            var filterText = string.Join("   |   ", model.Filters.Select(f => $"{f.Label}: {f.Value}"));
                            header.Item().PaddingTop(2).Text(filterText).FontSize(8).FontColor(Colors.Grey.Darken2);
                        }

                        header.Item().PaddingBottom(6);
                    });

                    page.Content().Column(content =>
                    {
                        if (model.Summary.Count > 0)
                        {
                            content.Item().PaddingBottom(8).Row(row =>
                            {
                                foreach (var item in model.Summary)
                                {
                                    row.RelativeItem()
                                        .PaddingHorizontal(2)
                                        .Border(0.5f)
                                        .BorderColor(Colors.Grey.Medium)
                                        .Background(Colors.Grey.Lighten3)
                                        .Padding(6)
                                        .Column(summary =>
                                        {
                                            summary.Item().Text(item.Label).FontSize(8).FontColor(Colors.Grey.Darken2);
                                            summary.Item().Text(item.Value).FontSize(12).Bold();
                                        });
                                }
                            });
                        }

                        if (model.Rows.Count == 0)
                        {
                            content.Item().PaddingVertical(12).Text(L("lbNoData"))
                                .Italic().FontColor(Colors.Grey.Darken1);
                            return;
                        }

                        content.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                foreach (var column in model.Columns)
                                {
                                    columns.RelativeColumn(column.Weight);
                                }
                            });

                            table.Header(header =>
                            {
                                foreach (var column in model.Columns)
                                {
                                    header.Cell().Element(StyleHeaderCell).Text(column.Header).Bold();
                                }
                            });

                            foreach (var row in model.Rows)
                            {
                                for (var i = 0; i < model.Columns.Count; i++)
                                {
                                    var value = i < row.Length ? row[i] : string.Empty;
                                    table.Cell().Element(StyleBodyCell).Text(value);
                                }
                            }
                        });
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.CurrentPageNumber();
                        text.Span(" / ");
                        text.TotalPages();
                    });

                    IContainer StyleHeaderCell(IContainer container)
                    {
                        var styled = container
                            .Background(Colors.Grey.Lighten2)
                            .Border(0.5f)
                            .BorderColor(Colors.Grey.Medium)
                            .PaddingVertical(4)
                            .PaddingHorizontal(5);
                        return isRtl ? styled.AlignRight() : styled.AlignLeft();
                    }

                    IContainer StyleBodyCell(IContainer container)
                    {
                        var styled = container
                            .Border(0.5f)
                            .BorderColor(Colors.Grey.Medium)
                            .PaddingVertical(3)
                            .PaddingHorizontal(5);
                        return isRtl ? styled.AlignRight() : styled.AlignLeft();
                    }
                });
            }).GeneratePdf();
        }

        private PdfReportModel CreateModel(string title, bool isRtl) => new()
        {
            Title = title,
            IsRtl = isRtl
        };

        private string L(string key) => _localizer[key].Value;

        private static void AddFilter(List<PdfFilterItem> filters, string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                filters.Add(new PdfFilterItem(label, value));
            }
        }

        private static string Value(string? value) => string.IsNullOrWhiteSpace(value) ? "-" : value;

        private static string FormatDate(DateTime value) =>
            value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string FormatOptionalDate(DateTime? value) =>
            value.HasValue ? FormatDate(value.Value) : "-";

        private static string? OptionName(List<ReportFilterOption> options, Guid? id)
        {
            if (!id.HasValue)
            {
                return null;
            }

            return options.FirstOrDefault(option => option.Id == id.Value)?.Name
                ?? id.Value.ToString();
        }

        private sealed class PdfReportModel
        {
            public string Title { get; init; } = string.Empty;
            public bool IsRtl { get; init; }
            public List<PdfFilterItem> Filters { get; } = new();
            public List<PdfSummaryItem> Summary { get; } = new();
            public List<PdfColumn> Columns { get; } = new();
            public List<string[]> Rows { get; } = new();
        }

        private sealed record PdfColumn(string Header, float Weight);

        private sealed record PdfFilterItem(string Label, string Value);

        private sealed record PdfSummaryItem(string Label, string Value);
    }
}
