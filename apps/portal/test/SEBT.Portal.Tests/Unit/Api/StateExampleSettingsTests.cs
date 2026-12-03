using Microsoft.Extensions.Configuration;

namespace SEBT.Portal.Tests.Unit.Api;

/// <summary>
/// Base appsettings.json holds DC production's values, because DC's API reads it with no state overlay.
/// Every other state's example overlay must set the values it would otherwise inherit from DC.
/// </summary>
public class StateExampleSettingsTests
{
    // Overlays that are not another state's: DC's values are the base file's, and these two are not states.
    private static readonly HashSet<string> NotOtherStateOverlays = ["dc", "Development", "keycloak"];

    public static TheoryData<string> OtherStateExampleFiles()
    {
        var files = new TheoryData<string>();
        foreach (var path in Directory.GetFiles(AppContext.BaseDirectory, "appsettings.*.example.json"))
        {
            var fileName = Path.GetFileName(path);
            if (!NotOtherStateOverlays.Contains(fileName.Split('.')[1]))
            {
                files.Add(fileName);
            }
        }
        return files;
    }

    [Theory]
    [MemberData(nameof(OtherStateExampleFiles))]
    public void ExampleOverlay_SetsTheValuesBaseAppSettingsHoldsForDc(string fileName)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, fileName))
            .Build();

        Assert.NotEmpty(configuration.GetSection("StateHouseholdId:PreferredHouseholdIdTypes").GetChildren());
        Assert.False(string.IsNullOrWhiteSpace(configuration["EmailOtpSenderServiceSettings:SenderEmail"]));
    }
}
