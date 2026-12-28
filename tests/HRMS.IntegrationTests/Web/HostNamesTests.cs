using HRMS.Web.Security;

namespace HRMS.IntegrationTests.Web;

public class HostNamesTests
{
    [Theory]
    [InlineData("hrms.company.com")]
    [InlineData("hrms.company.com; localhost")]
    [InlineData("*.company.com")]
    public void ChosenNames_AreAccepted(string allowedHosts) => HostNames.EnsureChosen(allowedHosts);

    [Theory]
    [InlineData(null)]
    [InlineData(" ; ")]
    [InlineData("*")]
    [InlineData("hrms.company.com;*")]
    [InlineData("0.0.0.0")]
    public void EveryName_IsRefused(string? allowedHosts) =>
        Assert.Throws<InvalidOperationException>(() => HostNames.EnsureChosen(allowedHosts));
}
