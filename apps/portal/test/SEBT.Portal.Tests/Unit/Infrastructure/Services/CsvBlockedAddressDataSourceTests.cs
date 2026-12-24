using SEBT.Portal.Core.Models.Household;
using SEBT.Portal.Infrastructure.Services;

namespace SEBT.Portal.Tests.Unit.Infrastructure.Services;

public class CsvBlockedAddressDataSourceTests : IDisposable
{
    private const string Header = "OFF_ADR_L1__c,OFF_ADR_L2__c,OFF_ADR_CTY__c,OFF_ADR_PO_BOX__c,OFF_ADR_STA__c,OFF_ADR_ZIP__c";

    private readonly string _tempDirectory =
        Directory.CreateTempSubdirectory("blocked-address-csv-tests-").FullName;

    [Fact]
    public void GetEntries_ReturnsEmpty_WhenCsvHasOnlyHeader()
    {
        var source = CsvBlockedAddressDataSource.FromCsv(Header + "\n");

        Assert.Empty(source.GetEntries());
    }

    [Fact]
    public void GetEntries_ParsesL1Row_WithFiveDigitZip()
    {
        var csv = Header + "\n1575  SHERMAN ST,,DENVER,,CO,80203\n";

        var entries = CsvBlockedAddressDataSource.FromCsv(csv).GetEntries();

        var entry = Assert.Single(entries);
        Assert.Equal("1575  SHERMAN ST", entry.Street);
        Assert.Equal("80203", entry.PostalCodeFive);
    }

    [Fact]
    public void GetEntries_StripsZipPlusFour()
    {
        var csv = Header + "\n1575  SHERMAN ST,,DENVER,,CO,80203-1702\n";

        var entries = CsvBlockedAddressDataSource.FromCsv(csv).GetEntries();

        Assert.Equal("80203", Assert.Single(entries).PostalCodeFive);
    }

    [Fact]
    public void GetEntries_PoBoxOnlyRow_SynthesizesPoBoxStreet()
    {
        var csv = Header + "\n,,FORT MORGAN,220,CO,80701-0220\n";

        var entries = CsvBlockedAddressDataSource.FromCsv(csv).GetEntries();

        var entry = Assert.Single(entries);
        Assert.Equal("PO BOX 220", entry.Street);
        Assert.Equal("80701", entry.PostalCodeFive);
    }

    [Fact]
    public void GetEntries_RowWithBothL1AndPoBox_PrefersL1()
    {
        var csv = Header + "\n100 Main St,,Anytown,42,CO,80123\n";

        var entry = Assert.Single(CsvBlockedAddressDataSource.FromCsv(csv).GetEntries());

        Assert.Equal("100 Main St", entry.Street);
    }

    [Fact]
    public void GetEntries_DropsRow_WhenBothL1AndPoBoxAreEmpty()
    {
        var csv = Header + "\n,,Anytown,,CO,80123\n";

        Assert.Empty(CsvBlockedAddressDataSource.FromCsv(csv).GetEntries());
    }

    [Fact]
    public void GetEntries_DropsRow_WhenZipHasFewerThanFiveDigits()
    {
        var csv = Header + "\n100 Main St,,Anytown,,CO,808\n";

        Assert.Empty(CsvBlockedAddressDataSource.FromCsv(csv).GetEntries());
    }

    [Fact]
    public void GetEntries_SkipsBlankLines()
    {
        var csv = Header + "\n\n100 Main St,,Anytown,,CO,80123\n\n";

        Assert.Single(CsvBlockedAddressDataSource.FromCsv(csv).GetEntries());
    }

    [Fact]
    public void GetEntries_DropsRowsWithFewerThanSixFields()
    {
        var csv = Header + "\n100 Main St,,Anytown,80123\n";

        Assert.Empty(CsvBlockedAddressDataSource.FromCsv(csv).GetEntries());
    }

    [Fact]
    public void GetEntries_ParsesMultipleRows()
    {
        var csv = Header
            + "\n1575  SHERMAN ST,,DENVER,,CO,80203-1702"
            + "\n,,FORT MORGAN,220,CO,80701-0220"
            + "\n104 W 11TH ST,,DELTA,,CO,81416-1810\n";

        var entries = CsvBlockedAddressDataSource.FromCsv(csv).GetEntries();

        Assert.Equal(3, entries.Count);
    }

    [Fact]
    public void FromCsv_SkipsLineOne_WhateverItSays()
    {
        var csv = "Street,Line 2,City,PO Box,State,Zip\n100 Main St,,Anytown,,CO,80123\n";

        Assert.Single(CsvBlockedAddressDataSource.FromCsv(csv).GetEntries());
    }

    [Fact]
    public void FromEmbeddedFile_WithMissingFile_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => CsvBlockedAddressDataSource.FromEmbeddedFile("no-such-file.csv"));

        Assert.Contains("no-such-file.csv", ex.Message);
    }

    [Theory]
    [InlineData("co-undeliverable-addresses.csv", true)]
    [InlineData("no-such-file.csv", false)]
    public void EmbeddedFileExists_ReportsWhetherFileIsEmbedded(string fileName, bool expected)
    {
        Assert.Equal(expected, CsvBlockedAddressDataSource.EmbeddedFileExists(fileName));
    }

    [Fact]
    public void FromEmbeddedFile_WithCoCsv_LoadsKnownDenverEntry()
    {
        // The CO undeliverable-address CSV ships as an embedded resource in
        // SEBT.Portal.Infrastructure.csproj. This test pins down that the wiring
        // (file path, resource name, parser) is consistent end-to-end.
        var source = CsvBlockedAddressDataSource.FromEmbeddedFile("co-undeliverable-addresses.csv");

        var entries = source.GetEntries();
        Assert.NotEmpty(entries);
        Assert.Contains(entries, e =>
            e.PostalCodeFive == "80203" &&
            e.Street.Contains("SHERMAN", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void FromFile_LoadsEntries_WithEitherLineEnding(string newLine)
    {
        var path = WriteCsv(string.Join(newLine,
            Header,
            "1575  SHERMAN ST,,DENVER,,CO,80203-1702",
            ",,FORT MORGAN,220,CO,80701-0220",
            ""));

        var entries = CsvBlockedAddressDataSource.FromFile(path).GetEntries();

        Assert.Equal(
            [new BlockedAddressEntry("1575  SHERMAN ST", "80203"), new BlockedAddressEntry("PO BOX 220", "80701")],
            entries);
    }

    [Fact]
    public void FromFile_WithMissingFile_ThrowsWithThePath()
    {
        var path = Path.Combine(_tempDirectory, "no-such-file.csv");

        var ex = Assert.Throws<FileNotFoundException>(() => CsvBlockedAddressDataSource.FromFile(path));

        Assert.Contains(path, ex.Message);
    }

    [Theory]
    [InlineData("100 Main St,,Anytown,,CO,80123")]
    [InlineData("OFF_ADR_ZIP__c,OFF_ADR_L1__c,OFF_ADR_L2__c,OFF_ADR_CTY__c,OFF_ADR_PO_BOX__c,OFF_ADR_STA__c")]
    [InlineData("\"OFF_ADR_L1__c\",\"OFF_ADR_L2__c\",\"OFF_ADR_CTY__c\",\"OFF_ADR_PO_BOX__c\",\"OFF_ADR_STA__c\",\"OFF_ADR_ZIP__c\"")]
    public void FromFile_WithoutTheExpectedHeader_ThrowsWithThePath(string firstLine)
    {
        var path = WriteCsv(firstLine + "\n200 Main St,,Anytown,,CO,80123\n");

        var ex = Assert.Throws<InvalidDataException>(() => CsvBlockedAddressDataSource.FromFile(path));

        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void FromFile_WithEmptyFile_Throws()
    {
        var path = WriteCsv("");

        Assert.Throws<InvalidDataException>(() => CsvBlockedAddressDataSource.FromFile(path));
    }

    [Fact]
    public void FromFile_WithoutTheExpectedHeader_KeepsTheAddressOutOfTheError()
    {
        var path = WriteCsv("100 Main St,,Anytown,,CO,80123\n");

        var ex = Assert.Throws<InvalidDataException>(() => CsvBlockedAddressDataSource.FromFile(path));

        Assert.DoesNotContain("100 Main St", ex.ToString());
        Assert.DoesNotContain("80123", ex.ToString());
    }

    [Fact]
    public void FromFile_AcceptsByteOrderMarkBeforeTheHeader()
    {
        var path = WriteCsv("\uFEFF" + Header + "\n100 Main St,,Anytown,,CO,80123\n");

        Assert.Single(CsvBlockedAddressDataSource.FromFile(path).GetEntries());
    }

    [Fact]
    public void FromFile_WithOnlyTheHeader_LoadsNoEntries()
    {
        var path = WriteCsv(Header + "\n");

        Assert.Empty(CsvBlockedAddressDataSource.FromFile(path).GetEntries());
    }

    [Fact]
    public void FromFile_WithCoCsv_LoadsEveryRowTheEmbeddedFileDoes()
    {
        const string fileName = "co-undeliverable-addresses.csv";
        var path = Path.Combine(_tempDirectory, fileName);
        CopyEmbeddedFileTo(fileName, path);
        var dataRowCount = File.ReadAllLines(path).Length - 1;

        var source = CsvBlockedAddressDataSource.FromFile(path);

        Assert.Equal(dataRowCount, source.GetEntries().Count);
        Assert.Equal(0, source.DroppedRowCount);
        Assert.Equal(CsvBlockedAddressDataSource.FromEmbeddedFile(fileName).GetEntries(), source.GetEntries());
    }

    [Theory]
    [InlineData("100 Main St,,Anytown,80123")]
    [InlineData("100 Main St,,Anytown,,CO,808")]
    [InlineData(",,Anytown,,CO,80123")]
    public void DroppedRowCount_CountsEachRowThatIsNotLoaded(string droppedRow)
    {
        var csv = Header + "\n" + droppedRow + "\n200 Main St,,Anytown,,CO,80123\n" + droppedRow + "\n";

        var source = CsvBlockedAddressDataSource.FromCsv(csv);

        Assert.Equal(2, source.DroppedRowCount);
        Assert.Single(source.GetEntries());
    }

    [Fact]
    public void DroppedRowCount_IgnoresBlankLines()
    {
        var csv = Header + "\n\n200 Main St,,Anytown,,CO,80123\n   \n";

        Assert.Equal(0, CsvBlockedAddressDataSource.FromCsv(csv).DroppedRowCount);
    }

    public void Dispose()
    {
        Directory.Delete(_tempDirectory, recursive: true);
    }

    private string WriteCsv(string content)
    {
        var path = Path.Combine(_tempDirectory, "blocked-addresses.csv");
        File.WriteAllText(path, content);
        return path;
    }

    private static void CopyEmbeddedFileTo(string fileName, string path)
    {
        var assembly = typeof(CsvBlockedAddressDataSource).Assembly;
        using var embedded = assembly.GetManifestResourceStream($"SEBT.Portal.Infrastructure.BlockedAddresses.{fileName}")!;
        using var copy = File.Create(path);
        embedded.CopyTo(copy);
    }
}
