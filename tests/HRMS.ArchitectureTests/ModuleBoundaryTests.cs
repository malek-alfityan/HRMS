using ArchUnitNET.Fluent.Slices;
using ArchUnitNET.xUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static HRMS.ArchitectureTests.ArchitectureFixture;

namespace HRMS.ArchitectureTests;

public class ModuleBoundaryTests
{
    // Reporting is the documented exception: it is read-only and is allowed to read from
    // every other module, so it is not checked as a source module.
    public static TheoryData<string> SourceModules() =>
        new(Modules.Where(m => m != "Reporting"));

    [Theory]
    [MemberData(nameof(SourceModules))]
    public void Module_ShouldUseOtherModulesOnlyThroughTheirContracts(string sourceModule)
    {
        foreach (var targetModule in Modules.Where(m => m != sourceModule))
        {
            var target = $"HRMS.Application.{targetModule}";

            Types().That().ResideInNamespaceOrBelow($"HRMS.Application.{sourceModule}")
                .Should().NotDependOnAny(
                    Types().That().ResideInNamespaceOrBelow(target)
                        .And().DoNotResideInNamespaceOrBelow($"{target}.Contracts"))
                .Because($"{sourceModule} may only use {targetModule} through {target}.Contracts")
                .WithoutRequiringPositiveResults() // Modules are still empty folders.
                .Check(Architecture);
        }
    }

    [Theory]
    [InlineData("HRMS.Domain")]
    [InlineData("HRMS.Application")]
    [InlineData("HRMS.Infrastructure")]
    public void Modules_ShouldNotHaveCircularDependencies(string layer)
    {
        SliceRuleDefinition.Slices().Matching($"{layer}.(*)..")
            .Should().BeFreeOfCycles()
            .Check(Architecture);
    }
}
