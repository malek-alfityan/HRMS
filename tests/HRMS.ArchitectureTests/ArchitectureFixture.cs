using ArchUnitNET.Domain;
using Assembly = System.Reflection.Assembly;
using ArchUnitNET.Loader;

namespace HRMS.ArchitectureTests;

/// <summary>
/// Loads the four production assemblies once, so every rule checks the same compiled code.
/// </summary>
internal static class ArchitectureFixture
{
    public static readonly Assembly DomainAssembly = Assembly.Load("HRMS.Domain");
    public static readonly Assembly ApplicationAssembly = typeof(HRMS.Application.DependencyInjection).Assembly;
    public static readonly Assembly InfrastructureAssembly = typeof(HRMS.Infrastructure.DependencyInjection).Assembly;
    public static readonly Assembly WebAssembly = typeof(HRMS.Web.Controllers.HomeController).Assembly;

    public static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(DomainAssembly, ApplicationAssembly, InfrastructureAssembly, WebAssembly)
        .Build();

    /// <summary>The eight business modules from the requirements analysis.</summary>
    public static readonly string[] Modules =
    [
        "Identity", "Employees", "Organization", "Attendance",
        "LeaveManagement", "Reporting", "Audit", "Integration",
    ];
}
