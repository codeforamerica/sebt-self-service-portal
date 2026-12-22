using System.Reflection;
using SEBT.Portal.Core.Models.Household;
using SEBT.Portal.Core.Services;

namespace SEBT.Portal.Infrastructure.Services;

/// <summary>
/// Loads blocked-address entries from a CSV, either embedded as an assembly resource or read from disk.
/// Expected CSV columns (Salesforce export shape):
/// OFF_ADR_L1__c, OFF_ADR_L2__c, OFF_ADR_CTY__c, OFF_ADR_PO_BOX__c, OFF_ADR_STA__c, OFF_ADR_ZIP__c.
///
/// Rows with a Line 1 value yield an entry with that street; rows with only a PO box
/// number synthesize a "PO BOX {n}" street. ZIP+4 input is reduced to the 5-digit
/// prefix; rows with fewer than 5 digits in the ZIP column are dropped.
///
/// The parser is a pragmatic comma-split rather than a full RFC 4180 implementation:
/// the upstream Salesforce export does not quote fields or include embedded commas.
/// If that ever changes, switch to a CSV library before extending this class.
/// </summary>
public sealed class CsvBlockedAddressDataSource : IBlockedAddressDataSource
{
    private const string ResourcePrefix = "SEBT.Portal.Infrastructure.BlockedAddresses.";
    private const string ExpectedHeader =
        "OFF_ADR_L1__c,OFF_ADR_L2__c,OFF_ADR_CTY__c,OFF_ADR_PO_BOX__c,OFF_ADR_STA__c,OFF_ADR_ZIP__c";
    private static readonly Assembly ResourceAssembly = typeof(CsvBlockedAddressDataSource).Assembly;

    private readonly IReadOnlyList<BlockedAddressEntry> _entries;

    private CsvBlockedAddressDataSource(IReadOnlyList<BlockedAddressEntry> entries, int droppedRowCount)
    {
        _entries = entries;
        DroppedRowCount = droppedRowCount;
    }

    /// <summary>
    /// Rows skipped for having fewer than 6 columns, no 5-digit ZIP, or neither a street nor a PO box.
    /// Blank lines are not counted.
    /// </summary>
    public int DroppedRowCount { get; }

    /// <summary>
    /// Whether a CSV with this file name is embedded from the <c>BlockedAddresses</c> folder.
    /// </summary>
    public static bool EmbeddedFileExists(string fileName) =>
        ResourceAssembly.GetManifestResourceInfo(ResourcePrefix + fileName) is not null;

    /// <summary>
    /// Resolves a configured file path like <c>StateBackend:ConfigPath</c>: an absolute path is used as is,
    /// and a relative one starts at the content root.
    /// </summary>
    internal static string ResolvePath(string filePath, string contentRootPath) =>
        Path.GetFullPath(filePath, contentRootPath);

    /// <summary>
    /// Loads a CSV embedded from the <c>BlockedAddresses</c> folder.
    /// Throws when no such file is embedded, so a misconfigured name cannot silently disable blocking.
    /// </summary>
    public static CsvBlockedAddressDataSource FromEmbeddedFile(string fileName)
    {
        using var stream = ResourceAssembly.GetManifestResourceStream(ResourcePrefix + fileName)
            ?? throw new InvalidOperationException(
                $"Blocked-address file '{fileName}' is not embedded in {ResourceAssembly.GetName().Name}.");
        using var reader = new StreamReader(stream);
        return ParseSkippingHeader(reader);
    }

    /// <summary>
    /// Loads a CSV from disk. Throws when the file is missing or line 1 is not the expected header,
    /// so a file in another shape cannot load rows that never match.
    /// </summary>
    public static CsvBlockedAddressDataSource FromFile(string path)
    {
        using var reader = new StreamReader(path);
        if (reader.ReadLine() != ExpectedHeader)
        {
            // Never quote the line that was found: in a file with no header it is an address.
            throw new InvalidDataException(
                $"Blocked-address file '{path}' was not loaded: line 1 is not the expected header '{ExpectedHeader}'.");
        }

        return ParseRows(reader);
    }

    /// <summary>
    /// Test-friendly constructor that parses CSV content from an in-memory string
    /// rather than an assembly resource.
    /// </summary>
    public static CsvBlockedAddressDataSource FromCsv(string csvContent)
    {
        using var reader = new StringReader(csvContent);
        return ParseSkippingHeader(reader);
    }

    public IReadOnlyCollection<BlockedAddressEntry> GetEntries() => _entries;

    private static CsvBlockedAddressDataSource ParseSkippingHeader(TextReader reader)
    {
        reader.ReadLine();
        return ParseRows(reader);
    }

    private static CsvBlockedAddressDataSource ParseRows(TextReader reader)
    {
        var entries = new List<BlockedAddressEntry>();
        var droppedRowCount = 0;

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (ParseRow(line) is { } entry)
            {
                entries.Add(entry);
            }
            else
            {
                droppedRowCount++;
            }
        }

        return new CsvBlockedAddressDataSource(entries, droppedRowCount);
    }

    private static BlockedAddressEntry? ParseRow(string line)
    {
        var fields = line.Split(',');
        if (fields.Length < 6)
        {
            return null;
        }

        var l1 = fields[0].Trim();
        var poBox = fields[3].Trim();
        var zip = fields[5].Trim();

        var zip5 = ExtractZipFive(zip);
        if (zip5 is null)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(l1))
        {
            return new BlockedAddressEntry(l1, zip5);
        }

        if (!string.IsNullOrEmpty(poBox))
        {
            return new BlockedAddressEntry($"PO BOX {poBox}", zip5);
        }

        return null;
    }

    private static string? ExtractZipFive(string zip)
    {
        Span<char> digits = stackalloc char[5];
        var written = 0;
        foreach (var ch in zip)
        {
            if (!char.IsDigit(ch)) continue;
            digits[written++] = ch;
            if (written == 5) return new string(digits);
        }

        return null;
    }
}
