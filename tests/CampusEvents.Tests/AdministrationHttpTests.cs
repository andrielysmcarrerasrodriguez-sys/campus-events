using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static CampusEvents.Tests.F2TestSupport;

namespace CampusEvents.Tests;

public class AdministrationHttpTests
{
    [Fact]
    public async Task OrganizerGrantAndRemoval_PreserveIdentityPasswordAndEventRelationships()
    {
        await using var s=await Scenario.CreateAsync();
        using var admin=await s.BrowserAsync("admin");
        string? passwordHash;
        await using(var context=s.Database.CreateContext())
            passwordHash=(await context.Users.SingleAsync(u=>u.Id==s.Users["student"])).PasswordHash;
        var values=new Dictionary<string,string>{["id"]=s.Users["student"],["Role"]="Administrator"};
        using(var grant=await s.PostAsync(admin,"/AdminUsers/GrantOrganizer",values)) await FollowAsync(admin,grant);
        using(var scope=s.Host.Services.CreateScope())
        {
            var manager=scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user=await manager.FindByIdAsync(s.Users["student"]);
            Assert.Equal(new[]{RoleNames.Organizer},await manager.GetRolesAsync(user!));
        }
        var before=await s.SnapshotAsync();
        using(var duplicate=await s.PostAsync(admin,"/AdminUsers/GrantOrganizer",values)) await FollowAsync(admin,duplicate);
        Assert.Equal(before,await s.SnapshotAsync());
        using(var remove=await s.PostAsync(admin,"/AdminUsers/RemoveOrganizer",values)) await FollowAsync(admin,remove);
        before=await s.SnapshotAsync();
        using(var again=await s.PostAsync(admin,"/AdminUsers/RemoveOrganizer",values)) await FollowAsync(admin,again);
        Assert.Equal(before,await s.SnapshotAsync());
        using(var missing=await s.PostAsync(admin,"/AdminUsers/GrantOrganizer",new(){["id"]="missing"}))
            Assert.Equal(HttpStatusCode.NotFound,missing.StatusCode);
        using(var removeOwner=await s.PostAsync(admin,"/AdminUsers/RemoveOrganizer",new(){["id"]=s.Users["owner"]}))
            await FollowAsync(admin,removeOwner);
        // Membership changes affect fresh Identity cookies; no user IDs or Events are reassigned.
        using(var owner=await s.BrowserAsync("owner"))
        using(var manage=await owner.GetAsync("/Events/Manage"))
            await AssertDeniedAsync(owner,manage,false);
        await using var fresh=s.Database.CreateContext();
        Assert.Equal(passwordHash,(await fresh.Users.SingleAsync(u=>u.Id==s.Users["student"])).PasswordHash);
        Assert.Equal(s.Users["owner"],(await fresh.Events.SingleAsync()).OrganizerId);
        Assert.False(await fresh.UserRoles.AnyAsync(r=>r.UserId==s.Users["student"]));
    }

    [Fact]
    public async Task CategoryCrud_ValidatesUniquenessAndPreservesReferencedCategories()
    {
        await using var s=await Scenario.CreateAsync();
        using var admin=await s.BrowserAsync("admin");
        using(var create=await s.PostAsync(admin,"/AdminCategories/Create",new(){["Name"]="  Workshop  "}))
            await FollowAsync(admin,create);
        int id;
        await using(var context=s.Database.CreateContext())
            id=(await context.Categories.SingleAsync(c=>c.Name=="Workshop")).Id;
        foreach(var name in new[]{"wOrKsHoP"," Workshop ","",new string('x',101),"   "})
        {
            var before=await s.SnapshotAsync();
            using var duplicate=await s.PostAsync(admin,"/AdminCategories/Create",new(){["Name"]=name});
            Assert.Equal(HttpStatusCode.OK,duplicate.StatusCode);
            Assert.Equal(before,await s.SnapshotAsync());
        }
        using(var edit=await s.PostAsync(admin,$"/AdminCategories/Edit/{id}",new(){["Name"]="Renamed"}))
            await FollowAsync(admin,edit);
        var snapshot=await s.SnapshotAsync();
        foreach(var name in new[]{"f2 CATEGORY","",new string('z',101)})
        {
            using var duplicate=await s.PostAsync(admin,$"/AdminCategories/Edit/{id}",new(){["Name"]=name});
            Assert.Equal(HttpStatusCode.OK,duplicate.StatusCode);
            Assert.Equal(snapshot,await s.SnapshotAsync());
        }
        using(var referenced=await s.PostAsync(admin,$"/AdminCategories/DeleteConfirmed/{s.CategoryId}"))
            Assert.Contains("in use",await FollowAsync(admin,referenced));
        Assert.Equal(snapshot,await s.SnapshotAsync());
        using(var remove=await s.PostAsync(admin,$"/AdminCategories/DeleteConfirmed/{id}"))
            await FollowAsync(admin,remove);
        await using var verify=s.Database.CreateContext();
        Assert.Equal(s.CategoryId,(await verify.Categories.SingleAsync()).Id);
        Assert.Equal(1,await verify.Events.CountAsync());
        using var missing=await s.PostAsync(admin,"/AdminCategories/DeleteConfirmed/2147483647");
        Assert.Equal(HttpStatusCode.NotFound,missing.StatusCode);
    }

    [Fact]
    public async Task DatabaseConstraints_RejectCaseDuplicateAndReferencedCategoryDeletion()
    {
        await using var s=await Scenario.CreateAsync();
        var before=await s.SnapshotAsync();
        await using(var duplicate=s.Database.CreateContext())
        {
            duplicate.Categories.Add(new Category{Name="f2 category"});
            await Assert.ThrowsAsync<DbUpdateException>(()=>duplicate.SaveChangesAsync());
        }
        await using(var remove=s.Database.CreateContext())
        {
            remove.Categories.Remove(await remove.Categories.SingleAsync());
            await Assert.ThrowsAsync<DbUpdateException>(()=>remove.SaveChangesAsync());
        }
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData("anonymous")]
    [InlineData("student")]
    [InlineData("owner")]
    public async Task AdministrativeBoundaries_DenyUnprivilegedUsersWithoutMutation(string actor)
    {
        await using var s=await Scenario.CreateAsync();
        using var browser=await s.BrowserAsync(actor);
        var before=await s.SnapshotAsync();
        foreach(var path in new[]{"/Admin/Events","/AdminUsers","/AdminCategories"})
        {
            using var get=await browser.GetAsync(path);
            await AssertDeniedAsync(browser,get,actor=="anonymous");
        }
        foreach(var path in MutationPaths(s))
        {
            using var post=await s.PostAsync(browser,path,new(){["id"]=s.Users["student"],["Name"]="No change"});
            await AssertDeniedAsync(browser,post,actor=="anonymous");
        }
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task AdministrativePosts_RequireAntiforgery(int index)
    {
        await using var s=await Scenario.CreateAsync();
        using var admin=await s.BrowserAsync("admin");
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(admin,MutationPaths(s)[index],
            new(){["id"]=s.Users["student"],["Name"]="No change"},token:false);
        Assert.Equal(HttpStatusCode.BadRequest,response.StatusCode);
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData(null,1,10)]
    [InlineData(10,2,10)]
    [InlineData(25,2,25)]
    [InlineData(50,2,50)]
    public async Task EventPages_AreBoundedInSqlAndIncludeAllOwnersAndStates(int? requestedSize,int page,int size)
    {
        var capture=new SqlCapture();
        await using var s=await Scenario.CreateAsync(capture);
        await s.SeedEventCountAsync(53);
        using var admin=await s.BrowserAsync("admin");
        var path=$"/Admin/Events?page={page}"+(requestedSize.HasValue?$"&pageSize={requestedSize}":"");
        using var response=await admin.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        var html=await response.Content.ReadAsStringAsync();
        await using var context=s.Database.CreateContext();
        var expected=await context.Events.OrderBy(e=>e.StartDateTime).ThenBy(e=>e.Id)
            .Skip((page-1)*size).Take(size).Select(e=>e.Title).ToListAsync();
        var shown=Regex.Matches(html,@"<h2>([^<]+)</h2>").Cast<Match>().Select(m=>m.Groups[1].Value).ToList();
        Assert.Equal(expected,shown);
        Assert.Matches($@"Showing\s+{(page-1)*size+1}–{Math.Min(page*size,53)}\s+of\s+53",html);
        Assert.Contains("Events per page",html);
        Assert.Matches($@"<option[^>]*value=""{size}""[^>]*selected|<option[^>]*selected[^>]*value=""{size}""",html);
        foreach(var status in new[]{"Draft","Published","Cancelled"}) Assert.Contains(status,html);
        Assert.Contains(capture.Commands,sql=>Regex.IsMatch(sql,@"ORDER BY[\s\S]*StartDateTime[\s\S]*Id[\s\S]*OFFSET")&&sql.Contains("FETCH NEXT"));
        foreach(Match link in Regex.Matches(html,@"href=""([^""]*/Admin/Events\?[^""]+)"""))
            Assert.Contains("pageSize="+size,WebUtility.HtmlDecode(link.Groups[1].Value));
        Assert.Matches($@"name=""pageSize""[^>]*value=""{size}""",html);
        Assert.Equal(53,await context.Events.CountAsync());
        Assert.Equal(2,await context.Events.Select(e=>e.OrganizerId).Distinct().CountAsync());
    }

    [Theory]
    [InlineData("abc",1)]
    [InlineData("-1",1)]
    [InlineData("0",1)]
    [InlineData("999",6)]
    [InlineData("2147483647",6)]
    public async Task EventPageNumbers_AreNormalized(string page,int expected)
    {
        await using var s=await Scenario.CreateAsync();
        await s.SeedEventCountAsync(53);
        using var admin=await s.BrowserAsync("admin");
        using var response=await admin.GetAsync($"/Admin/Events?page={page}&pageSize=10");
        Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        Assert.Contains($"Page {expected} of 6",await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("11")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("99999999999999999")]
    [InlineData("1.5")]
    public async Task ExplicitInvalidPageSize_Returns400(string size)
    {
        await using var s=await Scenario.CreateAsync();
        using var admin=await s.BrowserAsync("admin");
        var before=await s.SnapshotAsync();
        using var response=await admin.GetAsync("/Admin/Events?pageSize="+size);
        Assert.Equal(HttpStatusCode.BadRequest,response.StatusCode);
        Assert.Contains("Invalid Page Size",await response.Content.ReadAsStringAsync());
        Assert.Equal(before,await s.SnapshotAsync());
    }

    [Fact]
    public async Task EmptyList_HasUsableSelectorAndNoInvalidPageIndicator()
    {
        await using var s=await Scenario.CreateAsync();
        await s.SeedEventCountAsync(0);
        using var admin=await s.BrowserAsync("admin");
        using var response=await admin.GetAsync("/Admin/Events?page=999&pageSize=25");
        Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        var html=await response.Content.ReadAsStringAsync();
        Assert.Contains("No Events have been created.",html);
        Assert.Contains("adminPageSize",html);Assert.DoesNotContain("Page 0",html);
    }

    [Theory]
    [InlineData(EventStatus.Published,432000,false)]
    [InlineData(EventStatus.Draft,432000,false)]
    [InlineData(EventStatus.Cancelled,432000,false)]
    [InlineData(EventStatus.Published,0,false)]
    [InlineData(EventStatus.Published,-1,false)]
    [InlineData(EventStatus.Published,432000,true)]
    public async Task AdministrativeCancellation_RetainsPageOwnerAndRegistrations(EventStatus status,int offset,bool missing)
    {
        await using var s=await Scenario.CreateAsync();
        await s.SeedEventCountAsync(53);
        await s.SetEventAsync(status,offset);
        await s.AddRegistrationAsync();
        using var admin=await s.BrowserAsync("admin");
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(admin,$"/Admin/CancelEvent/{(missing?int.MaxValue:s.EventId)}",
            new(){["page"]="2",["pageSize"]="25"});
        if(missing)
        {
            Assert.Equal(HttpStatusCode.NotFound,response.StatusCode);
            Assert.Equal(before,await s.SnapshotAsync());return;
        }
        var target=CampusEvents.Tests.L04TestSupport.Redirect(response);
        var query=QueryHelpers.ParseQuery(target.Query);
        Assert.Equal("2",query["page"].ToString());Assert.Equal("25",query["pageSize"].ToString());
        if(status==EventStatus.Published&&offset>0)
        {
            await using var verify=s.Database.CreateContext();
            var item=await verify.Events.SingleAsync(e=>e.Id==s.EventId);
            Assert.Equal(EventStatus.Cancelled,item.Status);Assert.Equal(s.Users["owner"],item.OrganizerId);
            Assert.Equal(1,await verify.Registrations.CountAsync());Assert.Equal(53,await verify.Events.CountAsync());
        }
        else Assert.Equal(before,await s.SnapshotAsync());
    }

    [Theory]
    [InlineData("abc","25",1)]
    [InlineData("999","25",3)]
    [InlineData("2","abc",0)]
    public async Task CancellationPageState_IsValidatedAndNormalized(string page,string size,int expected)
    {
        await using var s=await Scenario.CreateAsync();
        await s.SeedEventCountAsync(53);
        using var admin=await s.BrowserAsync("admin");
        var before=await s.SnapshotAsync();
        using var response=await s.PostAsync(admin,$"/Admin/CancelEvent/{s.EventId}",new(){["page"]=page,["pageSize"]=size});
        if(expected==0)
        {
            Assert.Equal(HttpStatusCode.BadRequest,response.StatusCode);
            Assert.Equal(before,await s.SnapshotAsync());
        }
        else
        {
            var query=QueryHelpers.ParseQuery(CampusEvents.Tests.L04TestSupport.Redirect(response).Query);
            Assert.Equal(expected.ToString(),query["page"].ToString());Assert.Equal("25",query["pageSize"].ToString());
        }
    }

    private static string[] MutationPaths(Scenario s)=>new[]{
        "/AdminUsers/GrantOrganizer","/AdminUsers/RemoveOrganizer","/AdminCategories/Create",
        $"/AdminCategories/Edit/{s.CategoryId}",$"/AdminCategories/DeleteConfirmed/{s.CategoryId}",
        $"/Admin/CancelEvent/{s.EventId}"};

    private sealed class SqlCapture:DbCommandInterceptor
    {
        internal ConcurrentQueue<string> Commands {get;}=new();
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData data,InterceptionResult<DbDataReader> result,CancellationToken cancellationToken=default)
        { Commands.Enqueue(command.CommandText);return ValueTask.FromResult(result); }
    }
}
