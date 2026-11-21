
using CampusEvents.Controllers;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CampusEvents.Tests;

public class EventsControllerTests
{
    [Fact]
    public async Task Index_ReturnsViewWithExpectedEventTitle()
    {
        // Arrange: crear una base de datos temporal.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var context = new ApplicationDbContext(options);

        var category = new Category
        {
            Name = "Academic"
        };

        var organizer = new ApplicationUser
        {
            UserName = "testorganizer",
            DisplayName = "Test Organizer"
        };

        var start = TimeProvider.System.GetLocalNow()
            .DateTime.AddDays(3);

        context.Events.Add(new Event
        {
            Title = "Student Research Showcase",
            Description = "Campus research event.",
            Location = "Student Center",
            StartDateTime = start,
            EndDateTime = start.AddHours(2),
            Capacity = 50,
            Status = EventStatus.Published,
            Category = category,
            Organizer = organizer
        });

        await context.SaveChangesAsync();

        var controller = new EventsController(
            NullLogger<EventsController>.Instance,
            context,
            null!,
            TimeProvider.System
        );

        // Act: ejecutar la acción Index.
        var result = await controller.Index(null, null, null);

        // Assert: comprobar la vista y los datos.
        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<EventSearchViewModel>(view.Model);

        var eventItem = Assert.Single(model.Events);

        Assert.Equal("Student Research Showcase", eventItem.Title);
        Assert.Equal("Student Center", eventItem.Location);
        Assert.Equal(1, model.TotalCount);
    }
}