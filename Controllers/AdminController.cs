using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

[Authorize(Roles = RoleNames.Administrator)]
public class AdminController : Controller
{
	private readonly ApplicationDbContext _context;
	private readonly TimeProvider _timeProvider;
	private const int DefaultPageSize = 10;
	private static readonly int[] AllowedPageSizes = { 10, 25, 50 };

	public AdminController(ApplicationDbContext context, TimeProvider timeProvider)
	{
		_context = context;
		_timeProvider = timeProvider;
	}

	[HttpGet]
	public IActionResult Index() => View();

	[HttpGet]
	public async Task<IActionResult> Events(int? page, int? pageSize)
    {
        if (IsInvalidPageSize(pageSize)) return PageSizeError();
        var size = pageSize.GetValueOrDefault(DefaultPageSize);
        var query = _context.Events.AsNoTracking()
            .Include(e => e.Category).Include(e => e.Organizer);
        var totalCount = await query.CountAsync();
        var currentPage = NormalizePage(page, totalCount, size);
        var totalPages = (int)Math.Ceiling(totalCount / (double)size);
        var offset = (int)(((long)currentPage - 1) * size);
        var events = await query.OrderBy(e => e.StartDateTime).ThenBy(e => e.Id)
            .Skip(offset).Take(size).ToListAsync();
        return View(new AdminEventsViewModel
        {
            Events = events, CurrentPage = currentPage, PageSize = size,
            PageSizeOptions = AllowedPageSizes, TotalCount = totalCount, TotalPages = totalPages
        });
    }

	[HttpPost]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> CancelEvent(int id, int? page = null, int? pageSize = null)
    {
        if (IsInvalidPageSize(pageSize)) return PageSizeError();
        var size = pageSize.GetValueOrDefault(DefaultPageSize);
        await using (var transaction = await _context.Database.BeginTransactionAsync())
        {
            var eventItem = await _context.Events.FromSqlInterpolated($@"
                SELECT * FROM [Events] WITH (UPDLOCK, HOLDLOCK)
                WHERE [Id] = {id}").SingleOrDefaultAsync();
            if (eventItem is null) return NotFound();
            if (eventItem.Status != EventStatus.Published)
                TempData["ErrorMessage"] = "Only a Published Event can be cancelled.";
            else if (eventItem.StartDateTime <= _timeProvider.GetLocalNow().DateTime)
                TempData["ErrorMessage"] = "A Published Event can be cancelled only before it starts.";
            else
            {
                eventItem.Status = EventStatus.Cancelled;
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                TempData["StatusMessage"] = $"{eventItem.Title} was cancelled by an Administrator.";
            }
        }
        // Count after releasing the Event lock; do not hold it while reading other Event rows.
        var count = await _context.Events.CountAsync();
        return RedirectToAction(nameof(Events),
            new { page = NormalizePage(page, count, size), pageSize = size });
    }

    private bool IsInvalidPageSize(int? pageSize)
    {
        var supplied = pageSize.HasValue || Request.Query.ContainsKey(nameof(pageSize)) ||
            (Request.HasFormContentType && Request.Form.ContainsKey(nameof(pageSize)));
        return supplied && (!pageSize.HasValue || !AllowedPageSizes.Contains(pageSize.Value));
    }

    private IActionResult PageSizeError()
    {
        Response.StatusCode = 400;
        return View("BadRequest", new ErrorPageViewModel
        {
            Title = "Invalid Page Size", Message = "Choose a page size of 10, 25, or 50.",
            ReturnUrl = Url.Action(nameof(Events), "Admin"),
            ReturnLabel = "Return to Administrator Events"
        });
    }

    private static int NormalizePage(int? page, int count, int size)
    {
        var last = Math.Max(1, (int)Math.Ceiling(count / (double)size));
        return Math.Clamp(page.GetValueOrDefault(1), 1, last);
    }
}