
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
using System;
using System.Linq;
using System.Threading.Tasks;

namespace CampusEvents.Controllers;

public class EventsController : Controller
{
	private readonly ILogger<EventsController> _logger;
	private readonly ApplicationDbContext _context;
	private readonly UserManager<ApplicationUser> _userManager;
	private readonly TimeProvider _timeProvider;

	public EventsController(
			ILogger<EventsController> logger,
			ApplicationDbContext context,
			UserManager<ApplicationUser> userManager,
			TimeProvider timeProvider)
	{
		_logger = logger;
		_context = context;
		_userManager = userManager;
		_timeProvider = timeProvider;
	}

	// --- LECCIÓN 3: Catálogo Público ---

	public async Task<IActionResult> Index(
			string? search,
			int? categoryId,
			int? page,
			int? pageSize = null)
	{
		_logger.LogInformation(
				"Loading Published upcoming CEMS events with public filters and paging.");

		int[] allowedPageSizes = { 10, 25, 50 };
		const int defaultPageSize = 10;

		// Validar el tamaño de página solicitado.
		var pageSizeWasSupplied =
				pageSize.HasValue ||
				(HttpContext?.Request.Query.ContainsKey(nameof(pageSize)) == true);

		if (pageSizeWasSupplied &&
				(!pageSize.HasValue ||
				 !allowedPageSizes.Contains(pageSize.Value)))
		{
			Response.StatusCode = 400;

			return View("BadRequest", new ErrorPageViewModel
			{
				Title = "Invalid Page Size",
				Message = "Choose a page size of 10, 25, or 50.",
				ReturnUrl = Url.Action("Index", "Events"),
				ReturnLabel = "Return to Events"
			});
		}

		var currentPageSize =
				pageSize.GetValueOrDefault(defaultPageSize);

		var now = _timeProvider.GetLocalNow().DateTime;

		IQueryable<Event> query = _context.Events
				.AsNoTracking()
				.Include(e => e.Category)
				.Where(e =>
						e.Status == EventStatus.Published &&
						e.StartDateTime > now);

		// Buscar eventos por título o ubicación.
		if (!string.IsNullOrWhiteSpace(search))
		{
			var term = search.Trim();

			query = query.Where(e =>
					e.Title.Contains(term) ||
					e.Location.Contains(term));
		}

		// Filtrar eventos por categoría.
		if (categoryId.HasValue)
		{
			query = query.Where(e =>
					e.CategoryId == categoryId.Value);
		}

		// Contar los resultados que coinciden.
		var totalCount = await query.CountAsync();

		var totalPages = (int)Math.Ceiling(
				totalCount / (double)currentPageSize);

		var currentPage = page.GetValueOrDefault(1);

		// Normalizar el número de página.
		if (currentPage < 1)
		{
			currentPage = 1;
		}

		if (totalPages > 0 && currentPage > totalPages)
		{
			currentPage = totalPages;
		}

		if (totalPages == 0)
		{
			currentPage = 1;
		}

		// Calcular la posición de los resultados.
		var offset = ((long)currentPage - 1) * currentPageSize;

		if (offset > int.MaxValue)
		{
			Response.StatusCode = 400;

			return View("BadRequest", new ErrorPageViewModel
			{
				Title = "Page Range Unavailable",
				Message = "Choose an earlier page in the event catalog.",
				ReturnUrl = Url.Action("Index", "Events"),
				ReturnLabel = "Return to Events"
			});
		}

		// Obtener únicamente los eventos de la página solicitada.
		var events = await query
				.OrderBy(e => e.StartDateTime)
				.ThenBy(e => e.Id)
				.Skip((int)offset)
				.Take(currentPageSize)
				.ToListAsync();

		var categories = await _context.Categories
				.AsNoTracking()
				.OrderBy(c => c.Name)
				.ToListAsync();

		// Preparar la información para la vista.
		var viewModel = new EventSearchViewModel
		{
			Events = events,
			Categories = categories,
			Search = search,
			CategoryId = categoryId,
			CurrentPage = currentPage,
			PageSize = currentPageSize,
			PageSizeOptions = allowedPageSizes,
			TotalCount = totalCount,
			TotalPages = totalPages
		};

		return View(viewModel);
	}

	// --- LECCIÓN 2 / 7: Detalles con Disponibilidad ---

	[HttpGet]
	public async Task<IActionResult> Details(int id)
	{
		var eventItem = await _context.Events
				.AsNoTracking()
				.Include(e => e.Category)
				.Include(e => e.Organizer)
				.FirstOrDefaultAsync(e =>
						e.Id == id &&
						(e.Status == EventStatus.Published ||
						 e.Status == EventStatus.Cancelled));

		if (eventItem is null)
		{
			return EventNotFound();
		}

		var currentRegistrationCount =
				await _context.Registrations.CountAsync(
						r => r.EventId == eventItem.Id);

		var isCurrentUserRegistered = false;

		if (User.Identity?.IsAuthenticated == true)
		{
			var currentUser = await _userManager.GetUserAsync(User);

			if (currentUser is not null)
			{
				isCurrentUserRegistered =
						await _context.Registrations.AnyAsync(
								r => r.EventId == eventItem.Id &&
										 r.UserId == currentUser.Id);
			}
		}

		var model = new EventDetailsViewModel
		{
			EventItem = eventItem,
			CurrentRegistrationCount = currentRegistrationCount,
			RemainingCapacity = Math.Max(
						0,
						eventItem.Capacity - currentRegistrationCount),
			IsCurrentUserRegistered = isCurrentUserRegistered
		};

		return View(model);
	}

	// --- LECCIÓN 5: Panel del Organizador ---

	[HttpGet]
	[Authorize(Roles = RoleNames.Organizer)]
	public async Task<IActionResult> Manage()
	{
		var organizer = await _userManager.GetUserAsync(User);

		if (organizer is null)
		{
			return Challenge();
		}

		var events = await _context.Events
				.AsNoTracking()
				.Include(e => e.Category)
				.Where(e => e.OrganizerId == organizer.Id)
				.OrderBy(e => e.StartDateTime)
				.ThenBy(e => e.Id)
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

		if (organizer is null)
		{
			return Challenge();
		}

		var eventItem = new Event
		{
			Title = model.Title.Trim(),
			Description = model.Description.Trim(),
			CategoryId = model.CategoryId!.Value,
			Location = model.Location.Trim(),
			StartDateTime = model.StartDateTime!.Value,
			EndDateTime = model.EndDateTime!.Value,
			Capacity = model.Capacity!.Value,
			OrganizerId = organizer.Id,
			Status = EventStatus.Draft,
			CreatedAt = _timeProvider.GetLocalNow().DateTime
		};

		_context.Events.Add(eventItem);

		await _context.SaveChangesAsync();

		return RedirectToAction(nameof(Manage));
	}

	// --- LECCIÓN 6: Publicar Evento ---

	[HttpPost]
	[Authorize(Roles = RoleNames.Organizer)]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> Publish(int id)
	{
		var organizer = await _userManager.GetUserAsync(User);

		if (organizer is null)
		{
			return Challenge();
		}

		await using var transaction = await _context.Database.BeginTransactionAsync();

		var eventItem = await LoadOwnedEventForUpdateAsync(id, organizer.Id);

		if (eventItem is null)
		{
			return EventNotFound();
		}

		if (eventItem.Status != EventStatus.Draft)
		{
			TempData["ErrorMessage"] =
					"Only a Draft Event can be published.";

			return RedirectToAction(nameof(Manage));
		}

		var now = _timeProvider.GetLocalNow().DateTime;

		if (eventItem.StartDateTime <= now)
		{
			TempData["ErrorMessage"] =
					"A Draft Event can be published only before its start date and time.";

			return RedirectToAction(nameof(Manage));
		}

		eventItem.Status = EventStatus.Published;

		await _context.SaveChangesAsync();
		await transaction.CommitAsync();

		TempData["StatusMessage"] =
				$"{eventItem.Title} was published.";

		return RedirectToAction(nameof(Manage));
	}

	// --- LECCIÓN 6: Cancelar Evento ---

	[HttpPost]
	[Authorize(Roles = RoleNames.Organizer)]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> Cancel(int id)
	{
		var organizer = await _userManager.GetUserAsync(User);

		if (organizer is null)
		{
			return Challenge();
		}

		await using var transaction = await _context.Database.BeginTransactionAsync();

		var eventItem = await LoadOwnedEventForUpdateAsync(id, organizer.Id);

		if (eventItem is null)
		{
			return EventNotFound();
		}

		if (eventItem.Status != EventStatus.Published)
		{
			TempData["ErrorMessage"] =
					"Only a Published Event can be cancelled.";

			return RedirectToAction(nameof(Manage));
		}

		var now = _timeProvider.GetLocalNow().DateTime;

		if (eventItem.StartDateTime <= now)
		{
			TempData["ErrorMessage"] =
					"A Published Event can be cancelled only before it starts.";

			return RedirectToAction(nameof(Manage));
		}

		eventItem.Status = EventStatus.Cancelled;

		await _context.SaveChangesAsync();
		await transaction.CommitAsync();

		TempData["StatusMessage"] =
				$"{eventItem.Title} was cancelled.";

		return RedirectToAction(nameof(Manage));
	}

	// --- LECCIÓN 6: Confirmación de Eliminación ---

	[HttpGet]
	[Authorize(Roles = RoleNames.Organizer)]
	public async Task<IActionResult> Delete(int id)
	{
		var organizer = await _userManager.GetUserAsync(User);

		if (organizer is null)
		{
			return Challenge();
		}

		var eventItem = await _context.Events
				.AsNoTracking()
				.Include(item => item.Category)
				.FirstOrDefaultAsync(item =>
						item.Id == id &&
						item.OrganizerId == organizer.Id &&
						item.Status == EventStatus.Draft);

		if (eventItem is null)
		{
			return EventNotFound();
		}

		return View(eventItem);
	}

	// --- LECCIÓN 6: Eliminación Definitiva ---

	[HttpPost]
	[Authorize(Roles = RoleNames.Organizer)]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> DeleteConfirmed(int id)
	{
		var organizer = await _userManager.GetUserAsync(User);

		if (organizer is null)
		{
			return Challenge();
		}

		await using var transaction =
				await _context.Database.BeginTransactionAsync();

		var eventItem =
				await LoadOwnedEventForUpdateAsync(id, organizer.Id);

		if (eventItem is null)
		{
			await transaction.RollbackAsync();
			return EventNotFound();
		}

		if (eventItem.Status != EventStatus.Draft)
		{
			await transaction.RollbackAsync();

			TempData["ErrorMessage"] =
					"Only a Draft Event can be permanently deleted.";

			return RedirectToAction(nameof(Manage));
		}

		var hasCurrentRegistrations =
				await _context.Registrations.AnyAsync(
						r => r.EventId == eventItem.Id);

		if (hasCurrentRegistrations)
		{
			await transaction.RollbackAsync();

			TempData["ErrorMessage"] =
					"This Draft Event cannot be deleted while current Registrations exist.";

			return RedirectToAction(nameof(Manage));
		}

		_context.Events.Remove(eventItem);

		await _context.SaveChangesAsync();
		await transaction.CommitAsync();

		TempData["StatusMessage"] =
				$"{eventItem.Title} was permanently deleted.";

		return RedirectToAction(nameof(Manage));
	}

	// --- LECCIÓN 5 / 6 / 7: Editar Evento ---

	[HttpGet]
	[Authorize(Roles = RoleNames.Organizer)]
	public async Task<IActionResult> Edit(int id)
	{
		var organizer = await _userManager.GetUserAsync(User);

		if (organizer is null)
		{
			return Challenge();
		}

		var eventItem = await _context.Events
				.AsNoTracking()
				.FirstOrDefaultAsync(item =>
						item.Id == id &&
						item.OrganizerId == organizer.Id);

		if (eventItem is null)
		{
			return EventNotFound();
		}

		if (eventItem.Status == EventStatus.Cancelled)
		{
			TempData["ErrorMessage"] =
					"A Cancelled Event can no longer be edited.";

			return RedirectToAction(nameof(Manage));
		}

		if (eventItem.Status != EventStatus.Draft &&
				eventItem.Status != EventStatus.Published)
		{
			return EventNotFound();
		}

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
	public async Task<IActionResult> Edit(
			int id,
			EventInputModel model)
	{
		var organizer = await _userManager.GetUserAsync(User);

		if (organizer is null)
		{
			return Challenge();
		}

		await using var transaction =
				await _context.Database.BeginTransactionAsync();

		var eventItem =
				await LoadOwnedEventForUpdateAsync(id, organizer.Id);

		if (eventItem is null)
		{
			await transaction.RollbackAsync();
			return EventNotFound();
		}

		if (eventItem.Status == EventStatus.Cancelled)
		{
			await transaction.RollbackAsync();

			TempData["ErrorMessage"] =
					"A Cancelled Event can no longer be edited.";

			return RedirectToAction(nameof(Manage));
		}

		await ValidateCategoryAsync(model);

		if (eventItem.Status == EventStatus.Published &&
				model.Capacity is int proposedCapacity)
		{
			var currentRegistrationCount =
					await _context.Registrations.CountAsync(
							r => r.EventId == eventItem.Id);

			if (proposedCapacity < currentRegistrationCount)
			{
				ModelState.AddModelError(
						nameof(EventInputModel.Capacity),
						$"Capacity cannot be lower than the current registration count ({currentRegistrationCount}).");
			}
		}

		if (!ModelState.IsValid)
		{
			await transaction.RollbackAsync();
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
		await transaction.CommitAsync();

		TempData["StatusMessage"] =
				$"{eventItem.Title} was updated.";

		return RedirectToAction(nameof(Manage));
	}

	// --- LECCIÓN 8: Ver Registros de un Evento ---

	[HttpGet]
	[Authorize(Roles = RoleNames.Organizer)]
	public async Task<IActionResult> Registrations(int id)
	{
		var organizer = await _userManager.GetUserAsync(User);

		if (organizer is null)
		{
			return Challenge();
		}

		var hasAdministratorAccess =
				User.IsInRole(RoleNames.Administrator);

		var eventInfo = await _context.Events
				.AsNoTracking()
				.Where(eventItem =>
						eventItem.Id == id &&
						(eventItem.OrganizerId == organizer.Id ||
						 hasAdministratorAccess))
				.Select(eventItem => new
				{
					eventItem.Id,
					eventItem.Title,
					eventItem.Capacity
				})
				.SingleOrDefaultAsync();

		if (eventInfo is null)
		{
			return EventNotFound();
		}

		var participants = await _context.Registrations
				.AsNoTracking()
				.Where(registration =>
						registration.EventId == eventInfo.Id)
				.OrderBy(registration => registration.CreatedAt)
				.ThenBy(registration => registration.Id)
				.Select(registration =>
						new OrganizerRegistrationParticipantViewModel
						{
							DisplayName = registration.User.DisplayName,
							Email = registration.User.Email ?? string.Empty,
							RegisteredAt = registration.CreatedAt
						})
				.ToListAsync();

		var count = participants.Count;

		return View(new OrganizerRegistrationViewModel
		{
			EventId = eventInfo.Id,
			EventTitle = eventInfo.Title,
			Capacity = eventInfo.Capacity,
			CurrentRegistrationCount = count,
			RemainingCapacity = Math.Max(
						0,
						eventInfo.Capacity - count),
			Participants = participants
		});
	}

	// --- Métodos Auxiliares ---

	private Task<Event?> LoadOwnedEventForUpdateAsync(
			int id,
			string organizerId)
	{
		return _context.Events
				.FromSqlInterpolated($@"
                SELECT *
                FROM [Events] WITH (UPDLOCK, HOLDLOCK)
                WHERE [Id] = {id}
                  AND [OrganizerId] = {organizerId}")
				.SingleOrDefaultAsync();
	}

	private async Task PopulateCategoryOptionsAsync(
			EventInputModel model)
	{
		var categories = await _context.Categories
				.AsNoTracking()
				.OrderBy(c => c.Name)
				.ToListAsync();

		model.CategoryOptions = categories
				.Select(c =>
						new SelectListItem(
								c.Name,
								c.Id.ToString()))
				.ToList();
	}

	private async Task ValidateCategoryAsync(
			EventInputModel model)
	{
		if (!model.CategoryId.HasValue ||
				model.CategoryId.Value <= 0)
		{
			return;
		}

		var categoryExists =
				await _context.Categories.AnyAsync(
						c => c.Id == model.CategoryId.Value);

		if (!categoryExists)
		{
			ModelState.AddModelError(
					nameof(model.CategoryId),
					"Select an existing Category.");
		}
	}

	private IActionResult EventNotFound()
	{
		Response.StatusCode = 404;
		return View("EventNotFound");
	}
}
