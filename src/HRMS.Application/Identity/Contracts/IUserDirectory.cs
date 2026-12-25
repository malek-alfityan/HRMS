namespace HRMS.Application.Identity.Contracts;

public interface IUserDirectory
{
    /// <summary>The accounts whose role has this permission (see Permissions). Disabled accounts are left out.</summary>
    Task<IReadOnlyList<string>> ListUserIdsWithAsync(string permission, CancellationToken cancellationToken = default);
}
