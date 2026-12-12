using System.Net;
using CampusEvents.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static CampusEvents.Tests.F2TestSupport;

namespace CampusEvents.Tests;

public class EventManagementHttpTests
{
    [Fact]
    public async Task CreateAndEdit_AssignAndPreserveServerManagedFields()
    {
        await using var s=await Scenario.CreateAsync();
        using var browser=await s.BrowserAsync("owner");
        var fields=s.EventForm("  F2 Created  ");
        fields["OrganizerId"]=s.Users["foreign"]; fields["Status"]="Published"; fields["CreatedAt"]="1999-01-01T00:00:00";
        using var response=await s.PostAsync(browser,"/Events/Create",fields);
        Assert.Contains("F2 Created",await FollowAsync(browser,response));
        int id;
        await using(var fresh=s.Database.CreateContext())
        {
            var item=await fresh.Events.SingleAsync(e=>e.Title=="F2 Created");
            id=item.Id; Assert.Equal(s.Users["owner"],item.OrganizerId);
            Assert.Equal(EventStatus.Draft,item.Status); Assert.Equal(s.Now,item.CreatedAt);
        }
        fields=s.EventForm("F2 Edited");
        fields["OrganizerId"]=s.Users["foreign"]; fields["Status"]="Cancelled"; fields["CreatedAt"]="1999-01-01T00:00:00";
        using var edit=await s.PostAsync(browser,$"/Events/Edit/{id}",fields);
        await FollowAsync(browser,edit);
        await using var verify=s.Database.CreateContext();
        var saved=await verify.Events.SingleAsync(e=>e.Id==id);
        Assert.Equal("F2 Edited",saved.Title); Assert.Equal(s.Users["owner"],saved.OrganizerId);
        Assert.Equal(EventStatus.Draft,saved.Status); Assert.Equal(s.Now,saved.CreatedAt);
    }

    [Theory]
    [InlineData("missing-title")]
    [InlineData("whitespace-title")]
    [InlineData("missing-description")]
    [InlineData("invalid-category")]
    [InlineData("zero-capacity")]
    [InlineData("equal-end")]
    public async Task Create_InvalidInputDoesNotInsert(string invalid)
    {
        await using var s=await Scenario.CreateAsync();
        using var browser=await s.BrowserAsync("owner");
        var values=s.EventForm();
        switch(invalid)
        {
            case "missing-title": values.Remove("Title");break;
            case "whitespace-title": values["Title"]="   ";break;
            case "missing-description": values.Remove("Description");break;
            case "invalid-category": values["CategoryId"]="2147483647";break;
            case "zero-capacity": values["Capacity"]="0";break;
            case "equal-end": values["EndDateTime"]=values["StartDateTime"];break;
        }
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(browser,"/Events/Create",values);
        Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        Assert.Contains("validation",await response.Content.ReadAsStringAsync());
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData("anonymous")]
    [InlineData("student")]
    [InlineData("admin")]
    public async Task ManagementOperations_RequireOrganizer(string actor)
    {
        await using var s=await Scenario.CreateAsync();
        await s.SetEventAsync(EventStatus.Draft);
        using var browser=await s.BrowserAsync(actor);
        var before=await s.SnapshotAsync();
        foreach(var action in new[]{"Create","Edit","Publish","Cancel","DeleteConfirmed"})
        {
            using var response=await s.PostAsync(browser,$"/Events/{action}/{s.EventId}",s.EventForm());
            await AssertDeniedAsync(browser,response,actor=="anonymous");
        }
        foreach(var action in new[]{"Create","Edit","Delete"})
        {
            using var response=await browser.GetAsync($"/Events/{action}/{s.EventId}");
            await AssertDeniedAsync(browser,response,actor=="anonymous");
        }
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData("Create")]
    [InlineData("Edit")]
    [InlineData("Publish")]
    [InlineData("Cancel")]
    [InlineData("DeleteConfirmed")]
    public async Task ManagementPosts_RequireAntiforgery(string action)
    {
        await using var s=await Scenario.CreateAsync();
        using var browser=await s.BrowserAsync("owner");
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(browser,$"/Events/{action}/{s.EventId}",s.EventForm(),token:false);
        Assert.Equal(HttpStatusCode.BadRequest,response.StatusCode);
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("dual")]
    public async Task ForeignOwnership_IsDeniedEvenWithAdministratorMembership(string actor)
    {
        await using var s=await Scenario.CreateAsync();
        await s.SetEventAsync(EventStatus.Draft);
        using var browser=await s.BrowserAsync(actor);
        var before=await s.SnapshotAsync();
        foreach(var action in new[]{"Edit","Delete"})
        {
            using var get=await browser.GetAsync($"/Events/{action}/{s.EventId}");
            Assert.Equal(HttpStatusCode.NotFound,get.StatusCode);
            Assert.DoesNotContain("F2 Main Event",await get.Content.ReadAsStringAsync());
        }
        foreach(var action in new[]{"Edit","Publish","Cancel","DeleteConfirmed"})
        {
            using var post=await s.PostAsync(browser,$"/Events/{action}/{s.EventId}",s.EventForm());
            Assert.Equal(HttpStatusCode.NotFound,post.StatusCode);
        }
        using var list=await browser.GetAsync("/Events/Manage");
        Assert.DoesNotContain("F2 Main Event",await list.Content.ReadAsStringAsync());
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Fact]
    public async Task MissingOwnedEvent_Returns404ForReadAndWrite()
    {
        await using var s=await Scenario.CreateAsync();
        using var browser=await s.BrowserAsync("owner");
        var before=await s.SnapshotAsync();
        foreach(var action in new[]{"Edit","Delete"})
        {
            using var get=await browser.GetAsync($"/Events/{action}/2147483647");
            Assert.Equal(HttpStatusCode.NotFound,get.StatusCode);
        }
        foreach(var action in new[]{"Edit","Publish","Cancel","DeleteConfirmed"})
        {
            using var post=await s.PostAsync(browser,$"/Events/{action}/2147483647",s.EventForm());
            Assert.Equal(HttpStatusCode.NotFound,post.StatusCode);
        }
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Fact]
    public async Task PublishEditAndCancel_PreserveOwnerRowsAndCapacityFloor()
    {
        await using var s=await Scenario.CreateAsync();
        await s.SetEventAsync(EventStatus.Draft);
        using var browser=await s.BrowserAsync("owner");
        using(var publish=await s.PostAsync(browser,$"/Events/Publish/{s.EventId}"))
            Assert.Contains("was published",await FollowAsync(browser,publish));
        await s.AddRegistrationAsync(); await s.AddRegistrationAsync("other");
        var before=await s.SnapshotAsync();
        using(var invalid=await s.PostAsync(browser,$"/Events/Edit/{s.EventId}",s.EventForm("Do not save",1)))
        {
            Assert.Equal(HttpStatusCode.OK,invalid.StatusCode);
            Assert.Contains("Capacity cannot be lower",await invalid.Content.ReadAsStringAsync());
        }
        Assert.Equal(before,await s.SnapshotAsync());
        var invalidTime=s.EventForm();invalidTime["EndDateTime"]=invalidTime["StartDateTime"];
        using(var invalid=await s.PostAsync(browser,$"/Events/Edit/{s.EventId}",invalidTime))
            Assert.Equal(HttpStatusCode.OK,invalid.StatusCode);
        Assert.Equal(before,await s.SnapshotAsync());
        using(var edit=await s.PostAsync(browser,$"/Events/Edit/{s.EventId}",s.EventForm("F2 Valid edit",3)))
            await FollowAsync(browser,edit);
        using(var cancel=await s.PostAsync(browser,$"/Events/Cancel/{s.EventId}"))
            Assert.Contains("was cancelled",await FollowAsync(browser,cancel));
        await using(var verify=s.Database.CreateContext())
        {
            var item=await verify.Events.SingleAsync();
            Assert.Equal(EventStatus.Cancelled,item.Status);Assert.Equal(s.Users["owner"],item.OrganizerId);
            Assert.Equal(s.Now.AddDays(-1),item.CreatedAt);Assert.Equal(3,item.Capacity);
            Assert.Equal(2,await verify.Registrations.CountAsync());
        }
        before=await s.SnapshotAsync();
        foreach(var action in new[]{"Edit","Publish","DeleteConfirmed"})
        {
            using var rejected=await s.PostAsync(browser,$"/Events/{action}/{s.EventId}",s.EventForm());
            Assert.Equal(HttpStatusCode.Redirect,rejected.StatusCode);
            Assert.Equal(before,await s.SnapshotAsync());
        }
    }

    [Theory]
    [InlineData("Publish",EventStatus.Published,432000,false)]
    [InlineData("Cancel",EventStatus.Draft,432000,false)]
    [InlineData("Publish",EventStatus.Draft,0,false)]
    [InlineData("Publish",EventStatus.Draft,-1,false)]
    [InlineData("Cancel",EventStatus.Published,0,false)]
    [InlineData("Cancel",EventStatus.Published,-1,false)]
    [InlineData("DeleteConfirmed",EventStatus.Published,432000,false)]
    [InlineData("DeleteConfirmed",EventStatus.Draft,432000,true)]
    public async Task InvalidTransition_LeavesPersistedStateUnchanged(string action,EventStatus status,int offset,bool registered)
    {
        await using var s=await Scenario.CreateAsync();
        await s.SetEventAsync(status,offset);
        if(registered) await s.AddRegistrationAsync();
        using var browser=await s.BrowserAsync("owner");
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(browser,$"/Events/{action}/{s.EventId}");
        Assert.Equal(HttpStatusCode.Redirect,response.StatusCode);
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Fact]
    public async Task Delete_RequiresOwnedDraftWithNoRegistrations()
    {
        await using var s=await Scenario.CreateAsync();
        await s.SetEventAsync(EventStatus.Draft);
        using var browser=await s.BrowserAsync("owner");
        using(var confirmation=await browser.GetAsync($"/Events/Delete/{s.EventId}"))
        {
            Assert.Equal(HttpStatusCode.OK,confirmation.StatusCode);
            Assert.Contains("Delete",await confirmation.Content.ReadAsStringAsync());
        }
        await using(var before=s.Database.CreateContext()) Assert.Equal(1,await before.Events.CountAsync());
        using var response=await s.PostAsync(browser,$"/Events/DeleteConfirmed/{s.EventId}");
        await FollowAsync(browser,response);
        await using var verify=s.Database.CreateContext();
        Assert.Equal(0,await verify.Events.CountAsync());Assert.Equal(1,await verify.Categories.CountAsync());
    }
}
