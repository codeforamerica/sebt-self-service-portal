using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Models.Household;
using SEBT.Portal.Core.Services;
using SEBT.Portal.Infrastructure.Configuration;
using SEBT.Portal.Infrastructure.Services;

namespace SEBT.Portal.Tests.Unit.Infrastructure.Services;

/// <summary>
/// Starts the registered hosted services as the API does, then checks addresses against the result.
/// </summary>
public class BlockedAddressFileStartupLoaderTests : IDisposable
{
    private const string Header = "OFF_ADR_L1__c,OFF_ADR_L2__c,OFF_ADR_CTY__c,OFF_ADR_PO_BOX__c,OFF_ADR_STA__c,OFF_ADR_ZIP__c";
    private const string EmbeddedFile = "co-undeliverable-addresses.csv";

    private readonly string _tempDirectory =
        Directory.CreateTempSubdirectory("blocked-address-startup-tests-").FullName;
    private readonly CapturingLogger<BlockedAddressDataSourceFactory> _logger = new();

    [Fact]
    public async Task StartAsync_WhenFilePathIsSet_LoadsTheFileOnceBeforeAnyAddressCheck()
    {
        var path = WriteCsv(Header + "\n100 Main St,,Anytown,,CO,80123\n");
        await using var provider = BuildProvider(("BlockedAddressFilePath", path));

        await StartHostedServicesAsync(provider);
        WriteCsv(Header + "\n200 Main St,,Anytown,,CO,80123\n");

        Assert.True(await IsBlockedAsync(provider, "100 Main St", "80123"));
        Assert.False(await IsBlockedAsync(provider, "200 Main St", "80123"));
        Assert.Single(_logger.Entries);
    }

    [Fact]
    public async Task StartAsync_WhenFilePathIsSet_StillUsesInlineAddressesThatArriveLater()
    {
        var path = WriteCsv(Header + "\n100 Main St,,Anytown,,CO,80123\n");
        await using var provider = BuildProvider(("BlockedAddressFilePath", path));

        await StartHostedServicesAsync(provider);
        ChangeSettings(provider, ("BlockedAddresses:0", "500 Oak Ave"));

        Assert.True(await IsBlockedAsync(provider, "100 Main St", "80123"));
        Assert.True(await IsBlockedAsync(provider, "500 Oak Ave", "80456"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task StartAsync_WhenFilePathIsBlank_LeavesTheOtherSourcesToTheFirstAddressCheck(string? filePath)
    {
        var embeddedEntry = CsvBlockedAddressDataSource.FromEmbeddedFile(EmbeddedFile).GetEntries().First();
        await using var provider = BuildProvider(("BlockedAddressFilePath", filePath));

        await StartHostedServicesAsync(provider);
        Assert.Empty(_logger.Entries);
        ChangeSettings(provider, ("BlockedAddressFile", EmbeddedFile), ("BlockedAddresses:0", "500 Oak Ave"));

        Assert.True(await IsBlockedAsync(provider, embeddedEntry.Street, embeddedEntry.PostalCodeFive));
        Assert.True(await IsBlockedAsync(provider, "500 Oak Ave", "80456"));
    }

    [Fact]
    public async Task StartAsync_WhenTheFileCannotBeLoaded_Throws()
    {
        var path = WriteCsv("Street,City,Zip\n100 Main St,Anytown,80123\n");
        await using var provider = BuildProvider(("BlockedAddressFilePath", path));

        await Assert.ThrowsAsync<InvalidDataException>(() => StartHostedServicesAsync(provider));
    }

    public void Dispose()
    {
        Directory.Delete(_tempDirectory, recursive: true);
    }

    private ServiceProvider BuildProvider(params (string Key, string? Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => SettingKey(s.Key), s => s.Value))
            .Build();
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(_tempDirectory);

        var services = new ServiceCollection();
        services.AddSingleton(environment);
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<ILogger<BlockedAddressDataSourceFactory>>(_logger);
        services.AddLogging();
        services.AddAppSettings(configuration);
        services.AddServices(configuration);

        return services.BuildServiceProvider();
    }

    private static async Task StartHostedServicesAsync(IServiceProvider provider)
    {
        foreach (var hostedService in provider.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(CancellationToken.None);
        }
    }

    private static void ChangeSettings(IServiceProvider provider, params (string Key, string Value)[] settings)
    {
        var configuration = (IConfigurationRoot)provider.GetRequiredService<IConfiguration>();
        foreach (var (key, value) in settings)
        {
            configuration[SettingKey(key)] = value;
        }

        configuration.Reload();
    }

    private static string SettingKey(string key) => $"{AddressValidationDataSettings.SectionName}:{key}";

    private static async Task<bool> IsBlockedAsync(IServiceProvider provider, string street, string postalCode)
    {
        var result = await provider.GetRequiredService<IAddressValidationService>()
            .ValidateAsync(new Address { StreetAddress1 = street, PostalCode = postalCode });

        return result.Reason == "blocked";
    }

    private string WriteCsv(string content)
    {
        var path = Path.Combine(_tempDirectory, "blocked-addresses.csv");
        File.WriteAllText(path, content);
        return path;
    }
}
