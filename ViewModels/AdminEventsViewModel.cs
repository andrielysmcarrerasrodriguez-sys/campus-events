using CampusEvents.Models;

namespace CampusEvents.ViewModels;

public class AdminEventsViewModel
{
	public IReadOnlyList<Event> Events { get; set; } = Array.Empty<Event>();
	public int CurrentPage { get; set; } = 1;
	public int PageSize { get; set; } = 10;
	public int TotalCount { get; set; }
	public int TotalPages { get; set; }
}