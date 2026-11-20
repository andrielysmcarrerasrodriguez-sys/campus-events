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
		var currentPage = page.GetValueOrDefault(1);
		if (currentPage < 1) currentPage = 1;

		var currentPageSize = pageSize.GetValueOrDefault(DefaultPageSize);
		if (currentPageSize != 10 && currentPageSize != 25 && currentPageSize != 50)
		{
			currentPageSize = DefaultPageSize;
		}

		var query = _context.Events
				.AsNoTracking()
				.Include(e => e.Category)
				.Include(e => e.Organizer)
				.OrderBy(e => e.StartDateTime)
				.ThenBy(e => e.Id);

		var totalCount = await query.CountAsync();
		var totalPages = (int)Math.Ceiling(totalCount / (double)currentPageSize);
		if (totalPages > 0 && currentPage > totalPages) currentPage = totalPages;
		if (totalPages == 0) currentPage = 1;

		var events = await query
				.Skip((currentPage - 1) * currentPageSize)
				.Take(currentPageSize)
				.ToListAsync();

		var viewModel = new AdminEventsViewModel
		{
			Events = events,
			CurrentPage = currentPage,
			PageSize = currentPageSize,
			TotalCount = totalCount,
			TotalPages = totalPages
		};

		return View(viewModel);
	}

	[HttpPost]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> CancelEvent(int id)
	{
		var eventItem = await _context.Events.FirstOrDefaultAsync(item => item.Id == id);

		if (eventItem is null) return NotFound();

		if (eventItem.Status != EventStatus.Published)
		{
			TempData["ErrorMessage"] = "Only a Published Event can be cancelled.";
			return RedirectToAction(nameof(Events));
		}

		if (eventItem.StartDateTime <= _timeProvider.GetLocalNow().DateTime)
		{
			TempData["ErrorMessage"] = "A Published Event can be cancelled only before it starts.";
			return RedirectToAction(nameof(Events));
		}

		eventItem.Status = EventStatus.Cancelled;
		await _context.SaveChangesAsync();
		TempData["StatusMessage"] = $"{eventItem.Title} was cancelled by an Administrator.";
		return RedirectToAction(nameof(Events));
	}
}