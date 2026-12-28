namespace HRMS.Web.Security;

/// <summary>
/// The setting AllowedHosts: the names that the site answers to. A request with another name is refused by ASP.NET Core,
/// so nobody can make the site write links to an address of theirs.
/// </summary>
public static class HostNames
{
    // ASP.NET Core reads each of these as "every name".
    private static readonly string[] _everyName = ["*", "[::]", "0.0.0.0"];

    /// <exception cref="InvalidOperationException">The setting is empty or accepts every name.</exception>
    public static void EnsureChosen(string? allowedHosts)
    {
        var names = (allowedHosts ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (names.Length == 0 || names.Any(_everyName.Contains))
        {
            throw new InvalidOperationException(
                "Set 'AllowedHosts' to the name of the site, for example hrms.company.com. In Production it cannot be empty or '*'.");
        }
    }
}
