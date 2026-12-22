using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Infrastructure.Services;

namespace SEBT.Portal.Infrastructure.Configuration.Validators;

/// <summary>
/// Fails startup when the configured blocked-address CSV does not exist, whether it is named by path or
/// as an embedded file, rather than letting blocked-address checks silently go empty.
/// </summary>
public sealed class AddressValidationDataSettingsValidator(IHostEnvironment environment)
    : IValidateOptions<AddressValidationDataSettings>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, AddressValidationDataSettings options)
    {
        if (!string.IsNullOrWhiteSpace(options.BlockedAddressFilePath))
        {
            return ValidateFilePath(options.BlockedAddressFilePath);
        }

        if (string.IsNullOrWhiteSpace(options.BlockedAddressFile)
            || CsvBlockedAddressDataSource.EmbeddedFileExists(options.BlockedAddressFile))
        {
            return ValidateOptionsResult.Success;
        }

        return ValidateOptionsResult.Fail(
            $"AddressValidationData:BlockedAddressFile '{options.BlockedAddressFile}' does not match any CSV "
            + "embedded from SEBT.Portal.Infrastructure/BlockedAddresses.");
    }

    private ValidateOptionsResult ValidateFilePath(string filePath)
    {
        var resolvedPath = CsvBlockedAddressDataSource.ResolvePath(filePath, environment.ContentRootPath);
        if (File.Exists(resolvedPath))
        {
            return ValidateOptionsResult.Success;
        }

        return ValidateOptionsResult.Fail(
            $"AddressValidationData:BlockedAddressFilePath resolves to '{resolvedPath}', and there is no file there. "
            + "Point it at a blocked-address CSV, or leave it empty to use BlockedAddressFile.");
    }
}
