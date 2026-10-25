using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CampusEvents.Controllers;

public class EventsController : Controller
{
	private readonly ILogger<EventsController> _logger;
	private readonly ApplicationDbContext _context;
	private readonly UserManager<ApplicationUser> _userManager;

	public EventsController(
			ILogger<EventsController> logger,
			ApplicationDbContext context,
			UserManager<ApplicationUser> userManager)
	{
		_logger = logger;
		_context = context;
		_userManager = userManager;
	}

	// --- LECCIÓN 3: Catálogo Público ---
	public async Task<IActionResult> Index(string? search, int? categoryId, int? page)
	{
		var now = DateTime.Now;
		IQueryable<Event> query = _context.Events
				.AsNoTracking()
				.Include(e => e.Category)
				.Where(e => e.Status == EventStatus.Published && e.StartDateTime > now);

		if (!string.IsNullOrWhiteSpace(search))
		{
			var term = search.Trim();
			query = query.Where(e => e.Title.Contains(term) || e.Location.Contains(term));
		}
		if (categoryId.HasValue)
		{
			query = query.Where(e => e.CategoryId == categoryId.Value);
		}

		var totalCount = await query.CountAsync();
		var totalPages = (int)Math.Ceiling(totalCount / 10.0);
		var currentPage = page.GetValueOrDefault(1);
		if (currentPage < 1) currentPage = 1;
		if (totalPages > 0 && currentPage > totalPages) currentPage = totalPages;

		var events = await query
				.OrderBy(e => e.StartDateTime).ThenBy(e => e.Id)
				.Skip((currentPage - 1) * 10).Take(10)
				.ToListAsync();

		var categories = await _context.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync();

		var viewModel = new EventSearchViewModel
		{
			Events = events,
			Categories = categories,
			Search = search,
			CategoryId = categoryId,
			CurrentPage = currentPage,
			PageSize = 10,
			TotalCount = totalCount,
			TotalPages = totalPages
		};
		return View(viewModel);
	}

	// --- LECCIÓN 2: Detalles ---
	public async Task<IActionResult> Details(int id)
	{
		var eventItem = await _context.Events
				.AsNoTracking().Include(e => e.Category).Include(e => e.Organizer)
				.SingleOrDefaultAsync(e => e.Id == id && e.Status == EventStatus.Published);

		if (eventItem is null)
		{
			Response.StatusCode = 404;
			return View("EventNotFound");
		}
		return View(eventItem);
	}

	// --- LECCIÓN 5: Panel del Organizador ---
	[HttpGet]
	[Authorize(Roles = RoleNames.Organizer)]
	public async Task<IActionResult> Manage()
	{
		var organizer = await _userManager.GetUserAsync(User);
		if (organizer is null) return Challenge();

		var events = await _context.Events
				.AsNoTracking()
				.Include(e => e.Category)
				.Where(e => e.OrganizerId == organizer.Id)
				.OrderBy(e => e.StartDateTime).ThenBy(e => e.Id)
				.ToListAsync();

		return View(events);
	}

	// --- LECCIÓN 5: Crear Evento ---
	[HttpGet]
	[Authorize(Roles = RoleNames.Organizer)]
	public async Task<IActionResult> Create()
	{
		var model = new EventInputModel();
		await PopulateCategoryOptionsAsync(model);
		return View(model);
	}

	[HttpPost]
	[Authorize(Roles = RoleNames.Organizer)]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> Create(EventInputModel model)
	{
		await ValidateCategoryAsync(model);

		if (!ModelState.IsValid)
		{
			await PopulateCategoryOptionsAsync(model);
			return View(model);
		}

		var organizer = await _userManager.GetUserAsync(User);
		if (organizer is null) return Challenge();

		var eventItem = new Event
		{
			Title = model.Title.Trim(),
			Description = model.Description.Trim(),
			CategoryId = model.CategoryId!.Value,
			Location = model.Location.Trim(),
			StartDateTime = model.StartDateTime!.Value,
			EndDateTime = model.EndDateTime!.Value,
			Capacity = model.Capacity!.Value,
			OrganizerId = organizer.Id, // Asignado por el servidor
			Status = EventStatus.Draft  // Asignado por el servidor
		};

		_context.Events.Add(eventItem);
		await _context.SaveChangesAsync();

		return RedirectToAction(nameof(Manage));
	}

	// --- LECCIÓN 5: Editar Evento (Solo Borradores propios) ---
	[HttpGet]
	[Authorize(Roles = RoleNames.Organizer)]
	public async Task<IActionResult> Edit(int id)
	{
		var organizer = await _userManager.GetUserAsync(User);
		if (organizer is null) return Challenge();

		var eventItem = await _context.Events
				.AsNoTracking()
				.FirstOrDefaultAsync(e => e.Id == id && e.OrganizerId == organizer.Id && e.Status == EventStatus.Draft);

		if (eventItem is null) return NotFound();

		var model = new EventInputModel
		{
			Title = eventItem.Title,
			Description = eventItem.Description,
			CategoryId = eventItem.CategoryId,
			Location = eventItem.Location,
			StartDateTime = eventItem.StartDateTime,
			EndDateTime = eventItem.EndDateTime,
			Capacity = eventItem.Capacity
		};

		await PopulateCategoryOptionsAsync(model);
		return View(model);
	}

	[HttpPost]
	[Authorize(Roles = RoleNames.Organizer)]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> Edit(int id, EventInputModel model)
	{
		var organizer = await _userManager.GetUserAsync(User);
		if (organizer is null) return Challenge();

		var eventItem = await _context.Events
				.FirstOrDefaultAsync(e => e.Id == id && e.OrganizerId == organizer.Id && e.Status == EventStatus.Draft);

		if (eventItem is null) return NotFound();

		await ValidateCategoryAsync(model);

		if (!ModelState.IsValid)
		{
			await PopulateCategoryOptionsAsync(model);
			return View(model);
		}

		eventItem.Title = model.Title.Trim();
		eventItem.Description = model.Description.Trim();
		eventItem.CategoryId = model.CategoryId!.Value;
		eventItem.Location = model.Location.Trim();
		eventItem.StartDateTime = model.StartDateTime!.Value;
		eventItem.EndDateTime = model.EndDateTime!.Value;
		eventItem.Capacity = model.Capacity!.Value;

		await _context.SaveChangesAsync();
		return RedirectToAction(nameof(Manage));
	}

	// --- Métodos Auxiliares ---
	private async Task PopulateCategoryOptionsAsync(EventInputModel model)
	{
		var categories = await _context.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
		model.CategoryOptions = categories.Select(c => new SelectListItem(c.Name, c.Id.ToString())).ToList();
	}

	private async Task ValidateCategoryAsync(EventInputModel model)
	{
		if (!model.CategoryId.HasValue || model.CategoryId.Value <= 0) return;

		var categoryExists = await _context.Categories.AnyAsync(c => c.Id == model.CategoryId.Value);
		if (!categoryExists)
		{
			ModelState.AddModelError(nameof(model.CategoryId), "Select an existing Category.");
		}
	}
}