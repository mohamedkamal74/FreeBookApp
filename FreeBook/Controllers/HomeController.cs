using System.Diagnostics;
using System.Security.Claims;
using FreeBook.Extensions;
using FreeBook.Models;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly IPublicHomeQueryService _publicHomeQueries;

        public HomeController(ILogger<HomeController> logger, IPublicHomeQueryService publicHomeQueries)
        {
            _logger = logger;
            _publicHomeQueries = publicHomeQueries;
        }

        public async Task<IActionResult> Index([FromQuery] CatalogQuery? query = null)
        {
            var normalized = (query ?? new CatalogQuery()).Normalize();
            var result = await _publicHomeQueries.GetCatalogAsync(normalized);
            var catalog = result.IsSuccess && result.Value is not null
                ? result.Value
                : new CatalogPageDto { Page = normalized.Page, PageSize = normalized.PageSize };
            normalized.Page = catalog.Page;
            var model = new PublicHomeViewModel
            {
                Catalog = catalog,
                Query = normalized,
                CatalogLoadFailed = !result.IsSuccess
            };
            if (!result.IsSuccess)
                _logger.LogWarning("Public catalog load failed: {Error}", result.Error?.Message);

            if (Request.IsAjaxRequest())
            {
                var showOrderLink = User.Identity?.IsAuthenticated != true || User.IsInRole("User");
                return PartialView(
                    "_CatalogResults",
                    CatalogSectionModel.ForPublicHome(model, showOrderLink));
            }

            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin"))
                {
                    var timeline = await _publicHomeQueries.GetAdminTimelineAsync();
                    model.AdminTimeline = timeline.ValueOr(new List<AdminTimelineItemDto>());
                }
                else
                {
                    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                    if (!string.IsNullOrWhiteSpace(userId))
                    {
                        var summary = await _publicHomeQueries.GetMemberSummaryAsync(userId);
                        if (summary.IsSuccess)
                            model.MemberSummary = summary.Value;
                    }
                }
            }

            return View(model);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
