using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Services;
using SEBT.Portal.Infrastructure.Services;

namespace SEBT.Portal.Tests.Unit.Infrastructure.Services;

public class BlockedAddressDataSourceFactoryTests : IDisposable
{
    private const string Header = "OFF_ADR_L1__c,OFF_ADR_L2__c,OFF_ADR_CTY__c,OFF_ADR_PO_BOX__c,OFF_ADR_STA__c,OFF_ADR_ZIP__c";
    private const string EmbeddedFile = "co-undeliverable-addresses.csv";
    private const string FilePath = "state-assets/co/blocked-addresses.csv";

    private readonly string _contentRoot =
        Directory.CreateTempSubdirectory("blocked-address-factory-tests-").FullName;
    private readonly CapturingLogger<BlockedAddressDataSourceFactory> _logger = new();

    [Fact]
    public void Create_WhenFilePathIsSet_LoadsTheFileUnderTheContentRoot()
    {
        var path = WriteCsv(Header + "\n100 Main St,,Anytown,,CO,80123\n200 Main St,,Anytown,,CO,80123\n");

        var source = Create(blockedAddressFilePath: FilePath);

        Assert.Equal(["100 Main St", "200 Main St"], source.GetEntries().Select(e => e.Street));
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("path", entry.Properties["Source"]);
        Assert.Equal(path, entry.Properties["File"]);
        Assert.Equal(2, entry.Properties["EntryCount"]);
        Assert.Equal(0, entry.Properties["DroppedRowCount"]);
    }

    [Theory]
    [InlineData(EmbeddedFile, true)]
    [InlineData("no-such-file.csv", false)]
    public void Create_WhenBothAreSet_LoadsTheFilePathAndWarns(string blockedAddressFile, bool embeddedFileExists)
    {
        WriteCsv(Header + "\n100 Main St,,Anytown,,CO,80123\n");

        var source = Create(blockedAddressFile, FilePath);

        Assert.Equal("100 Main St", Assert.Single(source.GetEntries()).Street);
        var warning = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("AddressValidationData:BlockedAddressFilePath", warning.Message);
        Assert.Contains($"AddressValidationData:BlockedAddressFile '{blockedAddressFile}'", warning.Message);
        Assert.Equal(embeddedFileExists, warning.Properties["EmbeddedFileExists"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WhenFilePathIsBlank_LoadsTheEmbeddedFile(string? blockedAddressFilePath)
    {
        var expected = CsvBlockedAddressDataSource.FromEmbeddedFile(EmbeddedFile).GetEntries();

        var source = Create(EmbeddedFile, blockedAddressFilePath);

        Assert.Equal(expected, source.GetEntries());
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("embedded", entry.Properties["Source"]);
        Assert.Equal(EmbeddedFile, entry.Properties["File"]);
        Assert.Equal(expected.Count, entry.Properties["EntryCount"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WhenNeitherIsSet_UsesTheEmptySource(string? blank)
    {
        var source = Create(blank, blank);

        Assert.IsType<EmptyBlockedAddressDataSource>(source);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("none", entry.Properties["Source"]);
    }

    [Fact]
    public void Create_WhenRowsAreDropped_WarnsWithTheCount()
    {
        WriteCsv(Header + "\n100 Main St,,Anytown,,CO,80123\n200 Main St,,Anytown,,CO,801\n300 Main St\n");

        Create(blockedAddressFilePath: FilePath);

        var warning = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Equal(2, warning.Properties["DroppedRowCount"]);
    }

    [Fact]
    public void Create_WhenFileHasOnlyTheHeader_WarnsThatItBlocksNothing()
    {
        var path = WriteCsv(Header + "\n");

        var source = Create(blockedAddressFilePath: FilePath);

        Assert.Empty(source.GetEntries());
        var warning = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("blocks nothing", warning.Message);
        Assert.Equal(path, warning.Properties["File"]);
    }

    [Fact]
    public void Create_WhenFileHasTheWrongHeader_ThrowsInsteadOfFallingBack()
    {
        WriteCsv("Street,City,Zip\n100 Main St,Anytown,80123\n");

        Assert.Throws<InvalidDataException>(() => Create(EmbeddedFile, FilePath));
    }

    [Theory]
    [InlineData("100 Main St,,Anytown,,CO,80123\n,,Anytown,987654,CO,801\n")]
    [InlineData("100 Main St,,Anytown,987654,CO,80123,extra\n100 Main St,,Anytown\n")]
    [InlineData(",,Anytown,,CO,80123\n")]
    public void Create_NeverLogsAnAddress(string rows)
    {
        WriteCsv(Header + "\n" + rows);

        Create(EmbeddedFile, FilePath);

        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Information);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning);
        foreach (var addressPart in new[] { "Main St", "Anytown", "987654", "80123" })
        {
            Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains(addressPart));
        }
    }

    public void Dispose()
    {
        Directory.Delete(_contentRoot, recursive: true);
    }

    private IBlockedAddressDataSource Create(string? blockedAddressFile = null, string? blockedAddressFilePath = null)
    {
        var options = Substitute.For<IOptionsMonitor<AddressValidationDataSettings>>();
        options.CurrentValue.Returns(new AddressValidationDataSettings
        {
            BlockedAddressFile = blockedAddressFile,
            BlockedAddressFilePath = blockedAddressFilePath,
        });
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(_contentRoot);

        return new BlockedAddressDataSourceFactory(options, environment, _logger).Create();
    }

    private string WriteCsv(string content)
    {
        var path = Path.GetFullPath(FilePath, _contentRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }
}
