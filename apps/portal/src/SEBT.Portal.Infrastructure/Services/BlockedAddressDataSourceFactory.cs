using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Services;

namespace SEBT.Portal.Infrastructure.Services;

/// <summary>
/// Chooses the blocked-address source: the CSV at <see cref="AddressValidationDataSettings.BlockedAddressFilePath"/>,
/// then the embedded <see cref="AddressValidationDataSettings.BlockedAddressFile"/>, then none.
/// </summary>
internal sealed class BlockedAddressDataSourceFactory(
    IOptionsMonitor<AddressValidationDataSettings> options,
    IHostEnvironment environment,
    ILogger<BlockedAddressDataSourceFactory> logger)
{
    /// <summary>
    /// Creates the configured source and logs which one it is and how many addresses it holds.
    /// </summary>
    public IBlockedAddressDataSource Create()
    {
        // Read through the monitor: the first IOptions read fixes the value for every later reader, and this one
        // can happen during startup, before AppConfig has delivered every setting.
        var settings = options.CurrentValue;

        if (!string.IsNullOrWhiteSpace(settings.BlockedAddressFilePath))
        {
            WarnIfEmbeddedFileIsIgnored(settings.BlockedAddressFile);

            var path = CsvBlockedAddressDataSource.ResolvePath(settings.BlockedAddressFilePath, environment.ContentRootPath);
            var source = CsvBlockedAddressDataSource.FromFile(path);
            LogLoaded("path", path, source);
            return source;
        }

        if (!string.IsNullOrWhiteSpace(settings.BlockedAddressFile))
        {
            var source = CsvBlockedAddressDataSource.FromEmbeddedFile(settings.BlockedAddressFile);
            LogLoaded("embedded", settings.BlockedAddressFile, source);
            return source;
        }

        logger.LogInformation(
            "No blocked-address CSV is configured: source = {Source}. "
            + "Only the inline AddressValidationData:BlockedAddresses list applies.",
            "none");
        return new EmptyBlockedAddressDataSource();
    }

    private void WarnIfEmbeddedFileIsIgnored(string? blockedAddressFile)
    {
        if (string.IsNullOrWhiteSpace(blockedAddressFile))
        {
            return;
        }

        logger.LogWarning(
            "AddressValidationData:BlockedAddressFilePath is set, so AddressValidationData:BlockedAddressFile "
            + "'{BlockedAddressFile}' is ignored. An embedded CSV with that name exists: {EmbeddedFileExists}.",
            blockedAddressFile,
            CsvBlockedAddressDataSource.EmbeddedFileExists(blockedAddressFile));
    }

    private void LogLoaded(string sourceName, string file, CsvBlockedAddressDataSource source)
    {
        var entryCount = source.GetEntries().Count;
        logger.LogInformation(
            "Blocked-address CSV loaded: source = {Source}, file = {File}, entries = {EntryCount}, "
            + "rows dropped = {DroppedRowCount}.",
            sourceName,
            file,
            entryCount,
            source.DroppedRowCount);

        if (source.DroppedRowCount > 0)
        {
            logger.LogWarning(
                "Blocked-address file {File}: rows dropped = {DroppedRowCount}, so those addresses are not blocked. "
                + "A row needs at least 6 columns, a 5-digit ZIP, and a street or a PO box.",
                file,
                source.DroppedRowCount);
        }

        if (entryCount == 0)
        {
            logger.LogWarning("Blocked-address file {File} has no usable rows, so it blocks nothing.", file);
        }
    }
}
