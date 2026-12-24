namespace HRMS.Application.Employees;

public sealed record PhotoFile(Stream Content, string ContentType);

/// <summary>Reading photos. They are private files, so every request checks who is asking.</summary>
public interface IEmployeePhotos
{
    /// <returns>Null when there is no photo or the signed-in user may not see this employee.</returns>
    Task<PhotoFile?> OpenAsync(int employeeId, CancellationToken cancellationToken = default);
}
