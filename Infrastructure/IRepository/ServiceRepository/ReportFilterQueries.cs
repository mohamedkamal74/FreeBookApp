using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Shared filter-option queries used by both dashboards and reports.
    /// Eliminates duplication between <see cref="DashboardReportQueries"/> and <see cref="ReportQueries"/>.
    /// </summary>
    internal static class ReportFilterQueries
    {
        internal static IQueryable<ReportFilterOption> AuthorOptions(FreeBookDbContext context) =>
            context.Authors.AsNoTracking()
                .Where(a => !a.IsDeleted)
                .OrderBy(a => a.Name)
                .Select(a => new ReportFilterOption { Id = a.Id, Name = a.Name });

        internal static IQueryable<ReportFilterOption> CategoryOptions(FreeBookDbContext context) =>
            context.categories.AsNoTracking()
                .Where(c => c.Currentstste > 0)
                .OrderBy(c => c.Name)
                .Select(c => new ReportFilterOption { Id = c.Id, Name = c.Name });

        internal static IQueryable<ReportFilterOption> GovernorateOptions(FreeBookDbContext context) =>
            context.Governorates.AsNoTracking()
                .OrderBy(g => g.Name)
                .Select(g => new ReportFilterOption { Id = g.Id, Name = g.Name });

        internal static IQueryable<ReportFilterOption> SubscriberOptions(FreeBookDbContext context) =>
            context.Subscribers.AsNoTracking()
                .OrderBy(s => s.FirstName)
                .ThenBy(s => s.LastName)
                .Select(s => new ReportFilterOption { Id = s.Id, Name = s.FirstName + " " + s.LastName });
    }
}
