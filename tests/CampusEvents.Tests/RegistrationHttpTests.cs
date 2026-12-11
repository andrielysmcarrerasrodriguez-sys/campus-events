using System.Net;
using CampusEvents.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static CampusEvents.Tests.F2TestSupport;

namespace CampusEvents.Tests;

public class RegistrationHttpTests
{
    [Fact]
    public async Task SuccessThenDuplicate_PersistsExactlyOneAndUpdatesAvailability()
    {
        await using var s = await Scenario.CreateAsync();
        using var browser = await s.BrowserAsync();
        using var success = await s.PostAsync(browser,$"/Registrations/Register/{s.EventId}");
        var html = await FollowAsync(browser,success);
        Assert.Contains("Registration confirmed.",html);
        Assert.Matches(@"<dt>Remaining capacity</dt>\s*<dd>1</dd>",html);
        using var duplicate = await s.PostAsync(browser,$"/Registrations/Register/{s.EventId}");
        Assert.Contains("already registered",await FollowAsync(browser,duplicate));
        await using var verify = s.Database.CreateContext();
        var row = Assert.Single(await verify.Registrations.AsNoTracking().ToListAsync());
        Assert.Equal(s.Users["student"],row.UserId); Assert.Equal(s.EventId,row.EventId);
        Assert.Equal(s.Now,row.CreatedAt);
        // The database constraint is independent from the application duplicate check.
        await using var direct = s.Database.CreateContext();
        direct.Registrations.Add(new Registration{UserId=row.UserId,EventId=row.EventId,CreatedAt=s.Now});
        await Assert.ThrowsAsync<DbUpdateException>(()=>direct.SaveChangesAsync());
        await using var fresh = s.Database.CreateContext();
        Assert.Equal(1,await fresh.Registrations.CountAsync());
    }

    [Fact]
    public async Task FullEvent_RejectsAnotherParticipantWithoutMutation()
    {
        await using var s=await Scenario.CreateAsync();
        await s.SetEventAsync(EventStatus.Published,capacity:1);
        await s.AddRegistrationAsync();
        using var browser=await s.BrowserAsync("other");
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(browser,$"/Registrations/Register/{s.EventId}");
        Assert.Contains("No places",await FollowAsync(browser,response));
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData(EventStatus.Draft,432000)]
    [InlineData(EventStatus.Cancelled,432000)]
    [InlineData(EventStatus.Published,0)]
    [InlineData(EventStatus.Published,-1)]
    public async Task IneligibleStatusOrTime_IsRejected(EventStatus status,int offset)
    {
        await using var s=await Scenario.CreateAsync();
        await s.SetEventAsync(status,offset);
        using var browser=await s.BrowserAsync();
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(browser,$"/Registrations/Register/{s.EventId}");
        Assert.Contains("Registration is unavailable",await FollowAsync(browser,response));
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Fact]
    public async Task MissingEvent_Returns404AndCreatesNoRows()
    {
        await using var s=await Scenario.CreateAsync();
        using var browser=await s.BrowserAsync();
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(browser,"/Registrations/Register/2147483647");
        Assert.Equal(HttpStatusCode.NotFound,response.StatusCode);
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData("Register",true)]
    [InlineData("Register",false)]
    [InlineData("Cancel",true)]
    [InlineData("Cancel",false)]
    public async Task Posts_RequireAuthenticationAndAntiforgery(string action,bool anonymous)
    {
        await using var s=await Scenario.CreateAsync();
        var registration=await s.AddRegistrationAsync();
        using var browser=await s.BrowserAsync(anonymous?"anonymous":"student");
        var before=await s.SnapshotAsync();
        var id=action=="Register"?s.EventId:registration;
        using var response=await s.PostAsync(browser,$"/Registrations/{action}/{id}",token:false);
        if(anonymous) await AssertDeniedAsync(browser,response,true);
        else Assert.Equal(HttpStatusCode.BadRequest,response.StatusCode);
        Assert.Equal(before,await s.SnapshotAsync());
        using var get=await browser.GetAsync($"/Registrations/{action}/{id}");
        if(!anonymous) Assert.Equal(HttpStatusCode.MethodNotAllowed,get.StatusCode);
    }

    [Fact]
    public async Task Mine_ContainsOnlyTheCurrentParticipantsRegistrations()
    {
        await using var s=await Scenario.CreateAsync();
        await s.SeedEventCountAsync(2);
        await s.AddRegistrationAsync();
        int otherEvent;
        await using(var context=s.Database.CreateContext()) otherEvent=await context.Events.Where(e=>e.Id!=s.EventId).Select(e=>e.Id).SingleAsync();
        await s.AddRegistrationAsync("other",otherEvent);
        using var browser=await s.BrowserAsync();
        using var page=await browser.GetAsync("/Registrations/Mine");
        Assert.Equal(HttpStatusCode.OK,page.StatusCode);
        var html=await page.Content.ReadAsStringAsync();
        Assert.Contains("F2 Main Event",html); Assert.DoesNotContain("F2 Event 001",html);
    }

    [Fact]
    public async Task CancelOwnRegistration_ReleasesAndReusesThePlace()
    {
        await using var s=await Scenario.CreateAsync();
        await s.SetEventAsync(EventStatus.Published,capacity:1);
        var id=await s.AddRegistrationAsync();
        using var browser=await s.BrowserAsync();
        using var cancel=await s.PostAsync(browser,$"/Registrations/Cancel/{id}");
        Assert.Contains("place is available",await FollowAsync(browser,cancel));
        await using(var fresh=s.Database.CreateContext()) Assert.Equal(0,await fresh.Registrations.CountAsync());
        using var next=await s.BrowserAsync("other");
        using var register=await s.PostAsync(next,$"/Registrations/Register/{s.EventId}");
        Assert.Contains("Registration confirmed.",await FollowAsync(next,register));
        await using var verify=s.Database.CreateContext();
        Assert.Equal(s.Users["other"],(await verify.Registrations.SingleAsync()).UserId);
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("missing")]
    [InlineData("exact-start")]
    [InlineData("past")]
    public async Task InvalidCancellation_PreservesRows(string scenario)
    {
        await using var s=await Scenario.CreateAsync();
        var id=await s.AddRegistrationAsync(scenario=="foreign"?"other":"student");
        if(scenario=="missing") id=int.MaxValue;
        if(scenario=="exact-start"||scenario=="past")
            await s.SetEventAsync(EventStatus.Published,scenario=="past"?-1:0);
        using var browser=await s.BrowserAsync();
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(browser,$"/Registrations/Cancel/{id}");
        if(scenario=="foreign"||scenario=="missing") Assert.Equal(HttpStatusCode.NotFound,response.StatusCode);
        else Assert.Contains("only before",await FollowAsync(browser,response));
        Assert.Equal(before,await s.SnapshotAsync());
    }
}
