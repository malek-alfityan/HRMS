using HRMS.Application.Identity.Contracts;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.UserAccounts;

internal sealed class UserDirectory(HrmsDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyList<string>> ListUserIdsWithAsync(string permission, CancellationToken cancellationToken = default)
    {
        var roles = Permissions.RolesWith(permission);

        return await (
            from user in db.Users
            join userRole in db.UserRoles on user.Id equals userRole.UserId
            join role in db.Roles on userRole.RoleId equals role.Id
            where roles.Contains(role.Name!)
                && (user.LockoutEnd == null || user.LockoutEnd < ApplicationUser.DisabledUntil)
            select user.Id)
            .ToListAsync(cancellationToken);
    }
}
