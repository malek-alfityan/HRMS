using HRMS.Application.Employees;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeePhotos(EmployeeAccess access, PhotoStore store) : IEmployeePhotos
{
    public async Task<PhotoFile?> OpenAsync(int employeeId, CancellationToken cancellationToken = default)
    {
        var visible = await access.VisibleEmployeesAsync(cancellationToken);
        var name = await visible.Where(e => e.Id == employeeId).Select(e => e.PhotoPath).SingleOrDefaultAsync(cancellationToken);
        return name is null ? null : store.Open(name);
    }
}
