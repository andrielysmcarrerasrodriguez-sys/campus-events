using System.Data;
using System.Data.Common;
using System.Net;
using System.Threading.Channels;
using CampusEvents.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;
using Xunit.Abstractions;
using static CampusEvents.Tests.F2TestSupport;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

public class RegistrationCoordinationTests
{
    private readonly ITestOutputHelper _output;
    public RegistrationCoordinationTests(ITestOutputHelper output) => _output=output;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompetingRegistrationRequests_PreserveFinalSeatAndUniqueness(bool sameUser)
    {
        var gate=new EventLockGate();
        await using var s=await Scenario.CreateAsync(gate);
        await s.SetEventAsync(EventStatus.Published,capacity:sameUser?2:1);
        using var first=await s.BrowserAsync();
        using var second=await s.BrowserAsync(sameUser?"student":"other");
        var token1=await TokenAsync(first,"/Participant");
        var token2=await TokenAsync(second,"/Participant");
        await using var holder=new SqlConnection(s.Database.ConnectionString);
        await holder.OpenAsync();
        await using var transaction=(SqlTransaction)await holder.BeginTransactionAsync();
        await LockAsync(holder,transaction,s.EventId);
        var a=first.PostAsync($"/Registrations/Register/{s.EventId}",Form(token1));
        var b=second.PostAsync($"/Registrations/Register/{s.EventId}",Form(token2));
        var released=false;
        try
        {
            var aSession=await gate.NextSessionAsync();
            var bSession=await gate.NextSessionAsync();
            Assert.NotEqual(aSession,bSession);
            await ObserveBlockAsync(s.Database.ConnectionString,aSession,holder.ServerProcessId);
            await ObserveBlockAsync(s.Database.ConnectionString,bSession,holder.ServerProcessId);
            await transaction.CommitAsync(); released=true;
            using var ra=await a.WaitAsync(TimeSpan.FromSeconds(20));
            using var rb=await b.WaitAsync(TimeSpan.FromSeconds(20));
            var pages=new[]{await FollowAsync(first,ra),await FollowAsync(second,rb)};
            Assert.Equal(1,pages.Count(p=>p.Contains("Registration confirmed.")));
            Assert.Equal(1,pages.Count(p=>p.Contains(sameUser?"already registered":"No places")));
            await using var verify=s.Database.CreateContext();
            var rows=await verify.Registrations.AsNoTracking().ToListAsync();
            Assert.Single(rows);
            Assert.Equal(s.EventId,rows[0].EventId);
            Assert.True(rows[0].UserId==s.Users["student"]||rows[0].UserId==s.Users["other"]);
            if(sameUser) Assert.Equal(s.Users["student"],rows[0].UserId);
        }
        finally
        {
            gate.Release();
            if(!released) await transaction.RollbackAsync();
            await Task.WhenAll(a,b).WaitAsync(TimeSpan.FromSeconds(25));
        }
    }

    [Theory]
    [InlineData("Register",false)]
    [InlineData("Register",true)]
    [InlineData("Publish",false)]
    [InlineData("Publish",true)]
    [InlineData("Cancel",false)]
    [InlineData("Cancel",true)]
    [InlineData("AdminCancel",false)]
    [InlineData("AdminCancel",true)]
    [InlineData("RegistrationCancel",false)]
    [InlineData("RegistrationCancel",true)]
    public async Task EventStartEditAndCancellation_UseTheSameLockInBothOrders(string action,bool applicationFirst)
    {
        var gate=new EventLockGate{PauseAfterLock=applicationFirst};
        await using var s=await Scenario.CreateAsync(gate);
        var initial=action=="Publish"?EventStatus.Draft:EventStatus.Published;
        await s.SetEventAsync(initial);
        var registration=action=="RegistrationCancel"?await s.AddRegistrationAsync():0;
        var actor=action=="AdminCancel"?"admin":(action=="RegistrationCancel"||action=="Register")?"student":"owner";
        using var browser=await s.BrowserAsync(actor);
        var token=await TokenAsync(browser,"/Participant");
        var path=action switch
        {
            "Register"=>$"/Registrations/Register/{s.EventId}",
            "AdminCancel"=>$"/Admin/CancelEvent/{s.EventId}",
            "RegistrationCancel"=>$"/Registrations/Cancel/{registration}",
            _=>$"/Events/{action}/{s.EventId}"
        };
        await using var holder=new SqlConnection(s.Database.ConnectionString);
        await holder.OpenAsync();
        await using var transaction=(SqlTransaction)await holder.BeginTransactionAsync();
        Task<HttpResponseMessage>? request=null;
        Task<int>? edit=null;
        var released=false;
        try
        {
            if(!applicationFirst) await LockAsync(holder,transaction,s.EventId);
            request=browser.PostAsync(path,Form(token));
            var applicationSession=await gate.NextSessionAsync();
            if(applicationFirst)
            {
                await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
                edit=MoveStartAsync(holder,transaction,s.EventId,s.Now);
                await ObserveBlockAsync(s.Database.ConnectionString,holder.ServerProcessId,applicationSession);
                gate.Release();
                // Admin redirects count rows only after releasing its lock. Commit the competing
                // edit before awaiting that redirect, so the test itself creates no circular wait.
                await edit.WaitAsync(TimeSpan.FromSeconds(20));
                await transaction.CommitAsync(); released=true;
            }
            else
            {
                await ObserveBlockAsync(s.Database.ConnectionString,applicationSession,holder.ServerProcessId);
                await MoveStartAsync(holder,transaction,s.EventId,s.Now);
                await transaction.CommitAsync(); released=true;
            }
            using var response=await request.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal(HttpStatusCode.Redirect,response.StatusCode);
            await using var verify=s.Database.CreateContext();
            var item=await verify.Events.SingleAsync(e=>e.Id==s.EventId);
            var expected=applicationFirst
                ? (action=="Publish"||action=="Register"||action=="RegistrationCancel")?EventStatus.Published:EventStatus.Cancelled
                : initial;
            Assert.Equal(expected,item.Status);
            Assert.Equal(s.Now,item.StartDateTime);
            Assert.Equal(s.Users["owner"],item.OrganizerId);
            Assert.Equal(((action=="RegistrationCancel"&&!applicationFirst)||(action=="Register"&&applicationFirst))?1:0,await verify.Registrations.CountAsync());
            _output.WriteLine("Observed both-writer ordering: action={0}, applicationFirst={1}, database={2}",
                action,applicationFirst,new SqlConnectionStringBuilder(s.Database.ConnectionString).InitialCatalog);
        }
        finally
        {
            gate.Release();
            if(edit is not null) await edit.WaitAsync(TimeSpan.FromSeconds(25));
            if(!released) await transaction.RollbackAsync();
            if(request is not null) await request.WaitAsync(TimeSpan.FromSeconds(25));
        }
    }

    [Fact]
    public async Task RegistrationWaitingForCancellation_RechecksPublishedStatus()
    {
        var gate=new EventLockGate();
        await using var s=await Scenario.CreateAsync(gate);
        using var browser=await s.BrowserAsync();
        var token=await TokenAsync(browser,"/Participant");
        await using var holder=new SqlConnection(s.Database.ConnectionString);
        await holder.OpenAsync();
        await using var transaction=(SqlTransaction)await holder.BeginTransactionAsync();
        await LockAsync(holder,transaction,s.EventId);
        var request=browser.PostAsync($"/Registrations/Register/{s.EventId}",Form(token));
        var released=false;
        try
        {
            await ObserveBlockAsync(s.Database.ConnectionString,await gate.NextSessionAsync(),holder.ServerProcessId);
            using var cancel=holder.CreateCommand();cancel.Transaction=transaction;
            cancel.CommandText="UPDATE [Events] SET [Status]=@status WHERE [Id]=@id";
            cancel.Parameters.AddWithValue("@status",(int)EventStatus.Cancelled);
            cancel.Parameters.AddWithValue("@id",s.EventId);
            Assert.Equal(1,await cancel.ExecuteNonQueryAsync());
            await transaction.CommitAsync();released=true;
            using var response=await request.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Contains("Registration is unavailable",await FollowAsync(browser,response));
            await using var verify=s.Database.CreateContext();
            Assert.Equal(0,await verify.Registrations.CountAsync());
            Assert.Equal(EventStatus.Cancelled,(await verify.Events.SingleAsync()).Status);
        }
        finally
        {
            gate.Release();if(!released)await transaction.RollbackAsync();
            await request.WaitAsync(TimeSpan.FromSeconds(25));
        }
    }

    private async Task ObserveBlockAsync(string connection,int waiting,int holder)
    {
        await using var observer=new SqlConnection(connection);
        await observer.OpenAsync();
        var deadline=DateTime.UtcNow.AddSeconds(12);
        while(DateTime.UtcNow<deadline)
        {
            // A queued lock request may wait on another waiter rather than the root holder.
            // Require an observed chain reaching the actual holder; elapsed time alone is not proof.
            var chain=new List<int>{waiting};
            var current=waiting;
            for(var depth=0;depth<8;depth++)
            {
                using var command=observer.CreateCommand();
                command.CommandTimeout=5;
                command.CommandText="SELECT [blocking_session_id] FROM sys.dm_exec_requests WHERE [session_id]=@session";
                command.Parameters.AddWithValue("@session",current);
                var actual=await command.ExecuteScalarAsync();
                if(actual is null || actual is DBNull) break;
                var blocker=Convert.ToInt32(actual);
                if(blocker<=0 || chain.Contains(blocker)) break;
                chain.Add(blocker);
                if(blocker==holder)
                {
                    _output.WriteLine("SQL blocking chain observed: {0}",string.Join(" -> ",chain));
                    return;
                }
                current=blocker;
            }
            await Task.Delay(20);
        }
        Assert.Fail($"No SQL blocking observation for {waiting} -> {holder} within the bounded interval.");
    }

    private static FormUrlEncodedContent Form(string token)=>new(new Dictionary<string,string>
        {["__RequestVerificationToken"]=token,["page"]="1",["pageSize"]="25"});

    private static async Task LockAsync(SqlConnection connection,SqlTransaction transaction,int id)
    {
        using var command=connection.CreateCommand();command.Transaction=transaction;
        command.CommandText="SELECT [Id] FROM [Events] WITH (UPDLOCK,HOLDLOCK) WHERE [Id]=@id";
        command.Parameters.AddWithValue("@id",id);
        Assert.NotNull(await command.ExecuteScalarAsync());
    }

    private static Task<int> MoveStartAsync(SqlConnection connection,SqlTransaction transaction,int id,DateTime now)
    {
        var command=connection.CreateCommand();command.Transaction=transaction;
        command.CommandText="UPDATE [Events] SET [StartDateTime]=@now,[EndDateTime]=@end WHERE [Id]=@id";
        command.Parameters.AddWithValue("@now",now);command.Parameters.AddWithValue("@end",now.AddHours(1));
        command.Parameters.AddWithValue("@id",id);
        return ExecuteAndDisposeAsync(command);
    }

    private static async Task<int> ExecuteAndDisposeAsync(SqlCommand command)
    { using(command)return await command.ExecuteNonQueryAsync(); }

    private sealed class EventLockGate:DbCommandInterceptor
    {
        private readonly Channel<int> _sessions=Channel.CreateUnbounded<int>();
        private readonly TaskCompletionSource _release=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Acquired {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool PauseAfterLock {get;init;}
        internal async Task<int> NextSessionAsync()=>await _sessions.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
        internal void Release()=>_release.TrySetResult();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData data,InterceptionResult<DbDataReader> result,CancellationToken cancellationToken=default)
        {
            if(command.CommandText.Contains("UPDLOCK",StringComparison.OrdinalIgnoreCase))
                _sessions.Writer.TryWrite(((SqlConnection)command.Connection!).ServerProcessId);
            return ValueTask.FromResult(result);
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,
            CommandExecutedEventData data,DbDataReader result,CancellationToken cancellationToken=default)
        {
            if(PauseAfterLock&&command.CommandText.Contains("UPDLOCK",StringComparison.OrdinalIgnoreCase))
            {
                Acquired.TrySetResult();
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(20),cancellationToken);
            }
            return result;
        }
    }
}
