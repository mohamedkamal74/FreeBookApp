using System;
using System.Diagnostics;
using System.Threading.Tasks;
using FreeBook.Models;
using Infrastructure.IRepository;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Controllers
{
    /// <summary>Public catalog pages that do not require authentication.</summary>
    public sealed class BooksController : Controller
    {
        private readonly IPublicHomeQueryService _publicHomeQueries;
        private readonly ILogger<BooksController> _logger;

        public BooksController(
            IPublicHomeQueryService publicHomeQueries,
            ILogger<BooksController> logger)
        {
            _publicHomeQueries = publicHomeQueries;
            _logger = logger;
        }

        public async Task<IActionResult> Details(Guid id)
        {
            var result = await _publicHomeQueries.GetBookDetailsAsync(id);
            if (!result.IsSuccess)
            {
                _logger.LogError("Error loading public book details: {Error}", result.Error?.Message);
                Response.StatusCode = 500;
                return View("Error", new ErrorViewModel
                {
                    RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
                });
            }

            if (result.Value is null)
                return NotFound();

            return View(result.Value);
        }
    }
}
