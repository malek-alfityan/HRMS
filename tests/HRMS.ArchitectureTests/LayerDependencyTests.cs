using ArchUnitNET.xUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static HRMS.ArchitectureTests.ArchitectureFixture;

namespace HRMS.ArchitectureTests;

public class LayerDependencyTests
{
    [Fact]
    public void Domain_ShouldNotDependOnAnyOtherHrmsProject()
    {
        Types().That().ResideInAssembly(DomainAssembly)
            .Should().NotDependOnAny(
                Types().That().ResideInAssembly(ApplicationAssembly)
                    .Or().ResideInAssembly(InfrastructureAssembly)
                    .Or().ResideInAssembly(WebAssembly))
            .WithoutRequiringPositiveResults() // Domain has no types yet; the rule still guards the future.
            .Check(Architecture);
    }

    [Fact]
    public void Domain_ShouldNotDependOnEntityFrameworkCore()
    {
        Types().That().ResideInAssembly(DomainAssembly)
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceOrBelow("Microsoft.EntityFrameworkCore"))
            .Because("EF Core details stay outside the Domain (architecture rule 4)")
            .Check(Architecture);
    }

    [Fact]
    public void Application_ShouldNotDependOnInfrastructureOrWeb()
    {
        Types().That().ResideInAssembly(ApplicationAssembly)
            .Should().NotDependOnAny(
                Types().That().ResideInAssembly(InfrastructureAssembly)
                    .Or().ResideInAssembly(WebAssembly))
            .Check(Architecture);
    }

    [Fact]
    public void Controllers_ShouldNotDependOnEntityFrameworkCore()
    {
        Classes().That().ResideInAssembly(WebAssembly).And().HaveNameEndingWith("Controller")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceOrBelow("Microsoft.EntityFrameworkCore"))
            .Check(Architecture);
    }
}
