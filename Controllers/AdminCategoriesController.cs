using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

[Authorize(Roles = RoleNames.Administrator)]
public class AdminCategoriesController : Controller
{
	private readonly ApplicationDbContext _context;

	public AdminCategoriesController(ApplicationDbContext context)
	{
		_context = context;
	}

	[HttpGet]
	public async Task<IActionResult> Index()
	{
		var categories = await _context.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
		return View(categories);
	}

	[HttpGet]
	public IActionResult Create() => View(new CategoryInputModel());

	[HttpPost]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> Create(CategoryInputModel model)
	{
		await ValidateUniqueNameAsync(model);
		if (!ModelState.IsValid) return View(model);

		var category = new Category { Name = model.Name.Trim() };
		_context.Categories.Add(category);

		try
		{
			await _context.SaveChangesAsync();
		}
		catch (DbUpdateException ex) when (IsUniqueCategoryNameViolation(ex))
		{
			_context.Entry(category).State = EntityState.Detached;
			ModelState.AddModelError(nameof(CategoryInputModel.Name), "A Category with this name already exists.");
			return View(model);
		}

		TempData["StatusMessage"] = $"{category.Name} was created.";
		return RedirectToAction(nameof(Index));
	}

	[HttpGet]
	public async Task<IActionResult> Edit(int id)
	{
		var category = await _context.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
		if (category is null) return NotFound();
		return View(new CategoryInputModel { Name = category.Name });
	}

	[HttpPost]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> Edit(int id, CategoryInputModel model)
	{
		var category = await _context.Categories.FirstOrDefaultAsync(c => c.Id == id);
		if (category is null) return NotFound();

		await ValidateUniqueNameAsync(model, id);
		if (!ModelState.IsValid) return View(model);

		category.Name = model.Name.Trim();
		try
		{
			await _context.SaveChangesAsync();
		}
		catch (DbUpdateException ex) when (IsUniqueCategoryNameViolation(ex))
		{
			_context.Entry(category).State = EntityState.Detached;
			ModelState.AddModelError(nameof(CategoryInputModel.Name), "A Category with this name already exists.");
			return View(model);
		}

		TempData["StatusMessage"] = $"{category.Name} was updated.";
		return RedirectToAction(nameof(Index));
	}

	[HttpGet]
	public async Task<IActionResult> Delete(int id)
	{
		var model = await _context.Categories.AsNoTracking()
				.Where(c => c.Id == id)
				.Select(c => new CategoryDeleteViewModel { Id = c.Id, Name = c.Name, IsInUse = c.Events.Any() })
				.SingleOrDefaultAsync();

		if (model is null) return NotFound();
		return View(model);
	}

	[HttpPost]
	[ValidateAntiForgeryToken]
	public async Task<IActionResult> DeleteConfirmed(int id)
	{
		var category = await _context.Categories.FirstOrDefaultAsync(c => c.Id == id);
		if (category is null) return NotFound();

		var isInUse = await _context.Events.AnyAsync(e => e.CategoryId == category.Id);
		if (isInUse)
		{
			TempData["ErrorMessage"] = "This Category is in use and cannot be deleted.";
			return RedirectToAction(nameof(Index));
		}

		_context.Categories.Remove(category);
		try
		{
			await _context.SaveChangesAsync();
		}
		catch (DbUpdateException ex) when (IsEventCategoryReferenceViolation(ex))
		{
			_context.Entry(category).State = EntityState.Detached;
			TempData["ErrorMessage"] = "This Category is in use and cannot be deleted.";
			return RedirectToAction(nameof(Index));
		}

		TempData["StatusMessage"] = $"{category.Name} was deleted.";
		return RedirectToAction(nameof(Index));
	}

	private async Task ValidateUniqueNameAsync(CategoryInputModel model, int? excludedId = null)
	{
		if (string.IsNullOrWhiteSpace(model.Name)) return;

		var candidate = model.Name.Trim();
		var exists = await _context.Categories.AsNoTracking()
				.AnyAsync(c => (!excludedId.HasValue || c.Id != excludedId.Value) &&
						EF.Functions.Collate(c.Name, ApplicationDbContext.CategoryNameCollation) == candidate);

		if (exists)
			ModelState.AddModelError(nameof(CategoryInputModel.Name), "A Category with this name already exists.");
	}

	private static bool IsUniqueCategoryNameViolation(DbUpdateException ex)
	{
		return ex.InnerException is SqlException err && (err.Number == 2601 || err.Number == 2627) &&
				err.Message.Contains("IX_Categories_Name", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsEventCategoryReferenceViolation(DbUpdateException ex)
	{
		return ex.InnerException is SqlException err && err.Number == 547 &&
				err.Message.Contains("FK_Events_Categories_CategoryId", StringComparison.OrdinalIgnoreCase);
	}
}