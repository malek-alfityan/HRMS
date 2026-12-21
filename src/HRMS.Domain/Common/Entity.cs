namespace HRMS.Domain.Common;

/// <summary>
/// Base class for every table-backed entity. The database generates the Id.
/// </summary>
public abstract class Entity
{
    public int Id { get; private set; }
}
