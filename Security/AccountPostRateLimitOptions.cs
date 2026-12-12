namespace CampusEvents.Security;

public sealed class AccountPostRateLimitOptions
{
    public const string PolicyName = "account-post";
    public int PermitLimit { get; set; } = 5;
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);
}
