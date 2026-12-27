using HRMS.Application.Common;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;

namespace HRMS.Infrastructure.Employees;

/// <summary>Nobody decides on their own employment (docs/decisions/0002). Another HR user does it.</summary>
internal static class OwnRecordRule
{
    /// <exception cref="DomainException">The record belongs to the signed-in user.</exception>
    public static void EnsureNotOwnRecord(this ICurrentUser currentUser, Employee employee, string message)
    {
        if (employee.IdentityUserId is not null && employee.IdentityUserId == currentUser.UserId)
        {
            throw new DomainException(message);
        }
    }
}
