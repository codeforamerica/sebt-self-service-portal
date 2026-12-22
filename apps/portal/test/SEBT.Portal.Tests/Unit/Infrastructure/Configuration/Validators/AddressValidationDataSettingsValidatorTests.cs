using Microsoft.Extensions.Hosting;
using NSubstitute;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Infrastructure.Configuration.Validators;

namespace SEBT.Portal.Tests.Unit.Infrastructure.Configuration.Validators;

public class AddressValidationDataSettingsValidatorTests : IDisposable
{
    private readonly string _tempDirectory =
        Directory.CreateTempSubdirectory("address-validation-settings-tests-").FullName;
    private readonly string _contentRoot;
    private readonly AddressValidationDataSettingsValidator _validator;

    public AddressValidationDataSettingsValidatorTests()
    {
        _contentRoot = Path.Combine(_tempDirectory, "app");
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(_contentRoot);
        _validator = new AddressValidationDataSettingsValidator(environment);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhenBlockedAddressFileNotSet_Succeeds(string? blockedAddressFile)
    {
        var result = _validator.Validate(null, new AddressValidationDataSettings { BlockedAddressFile = blockedAddressFile });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_WhenBlockedAddressFileIsEmbedded_Succeeds()
    {
        var result = _validator.Validate(
            null, new AddressValidationDataSettings { BlockedAddressFile = "co-undeliverable-addresses.csv" });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_WhenBlockedAddressFileIsNotEmbedded_Fails()
    {
        var result = _validator.Validate(
            null, new AddressValidationDataSettings { BlockedAddressFile = "no-such-file.csv" });

        Assert.True(result.Failed);
        Assert.Contains("AddressValidationData:BlockedAddressFile", result.FailureMessage);
        Assert.Contains("no-such-file.csv", result.FailureMessage);
    }

    [Fact]
    public void Validate_WhenFilePathIsRelative_FindsTheFileUnderTheContentRoot()
    {
        CreateFile(_contentRoot, "state-assets/co/blocked-addresses.csv");

        var result = _validator.Validate(
            null, new AddressValidationDataSettings { BlockedAddressFilePath = "state-assets/co/blocked-addresses.csv" });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_WhenFilePathIsRooted_UsesItAsIs()
    {
        var path = CreateFile(_tempDirectory, "elsewhere/blocked-addresses.csv");

        var result = _validator.Validate(null, new AddressValidationDataSettings { BlockedAddressFilePath = path });

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("state-assets/co/no-such-file.csv")]
    [InlineData("state-assets/co")]
    public void Validate_WhenFilePathIsNotAFile_FailsWithTheResolvedPath(string filePath)
    {
        CreateFile(_contentRoot, "state-assets/co/blocked-addresses.csv");

        var result = _validator.Validate(null, new AddressValidationDataSettings { BlockedAddressFilePath = filePath });

        Assert.True(result.Failed);
        Assert.Contains("AddressValidationData:BlockedAddressFilePath", result.FailureMessage);
        Assert.Contains($"'{Path.GetFullPath(filePath, _contentRoot)}'", result.FailureMessage);
    }

    [Theory]
    [InlineData("co-undeliverable-addresses.csv")]
    [InlineData("no-such-file.csv")]
    public void Validate_WhenFilePathIsSet_IgnoresBlockedAddressFile(string blockedAddressFile)
    {
        var path = CreateFile(_contentRoot, "state-assets/co/blocked-addresses.csv");

        var result = _validator.Validate(null, new AddressValidationDataSettings
        {
            BlockedAddressFile = blockedAddressFile,
            BlockedAddressFilePath = path,
        });

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhenFilePathIsBlank_StillChecksBlockedAddressFile(string filePath)
    {
        var result = _validator.Validate(null, new AddressValidationDataSettings
        {
            BlockedAddressFile = "no-such-file.csv",
            BlockedAddressFilePath = filePath,
        });

        Assert.True(result.Failed);
        Assert.Contains("no-such-file.csv", result.FailureMessage);
    }

    public void Dispose()
    {
        Directory.Delete(_tempDirectory, recursive: true);
    }

    private static string CreateFile(string directory, string relativePath)
    {
        var path = Path.Combine(directory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }
}
