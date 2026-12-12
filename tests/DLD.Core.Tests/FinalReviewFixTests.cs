using System.Buffers.Binary;
using System.Text.RegularExpressions;
using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Helper;
using Xunit;

namespace DLD.Core.Tests;

public sealed class FinalReviewFixTests
{
    [Fact]
    public void AtaPassThroughEx_X64Layout_Uses48ByteHeaderAndCorrectOffsets()
    {
        // C1: Windows x64 ATA_PASS_THROUGH_EX is 48 bytes (DataBufferOffset at 24, CurrentTaskFile at 40)
        byte[] buf = NativeStorageInterop.BuildAtaPassThroughSmartBuffer();

        Assert.Equal(48 + 512, buf.Length);
        Assert.Equal((ushort)48, BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(0, 2)));
        Assert.Equal(48UL, BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(24, 8)));
        Assert.Equal((byte)0xD0, buf[40]); // Features: READ_ATTRIBUTES
        Assert.Equal((byte)0x4F, buf[43]); // CylLow
        Assert.Equal((byte)0xC2, buf[44]); // CylHigh
        Assert.Equal((byte)0xB0, buf[46]); // Command: SMART_CMD
    }

    [Fact]
    public void NvmeLogPagePayload_RejectsOutOfBoundsOrOverflowOffsets()
    {
        // I7: Guard against returnedOffset overflow or payload exceeding bytesReturned
        var buf = new byte[560];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(24, 4), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(28, 4), 512u);

        Assert.Null(NativeStorageInterop.ExtractNvmeLogPagePayload(buf, bytesReturned: 560));

        // Valid offset 40 -> dataStart 48, but bytesReturned truncated to 200
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(24, 4), 40u);
        Assert.Null(NativeStorageInterop.ExtractNvmeLogPagePayload(buf, bytesReturned: 200));

        // Valid offset 40 and bytesReturned 560 -> succeeds
        byte[]? ok = NativeStorageInterop.ExtractNvmeLogPagePayload(buf, bytesReturned: 560);
        Assert.NotNull(ok);
        Assert.Equal(512, ok!.Length);
    }

    [Fact]
    public void RuntimeEnvironmentInfo_MsixBuild_PrefersAppExecutionAliasOverLocalHelper()
    {
        // C2: When running inside MSIX, must launch via AppExecutionAlias to preserve package identity
        string resolved = RuntimeEnvironmentInfo.ResolveHelperExecutablePath(
            isPackagedMsix: true,
            baseDir: @"C:\Program Files\WindowsApps\gusavior.DLDDisk_1.0.0.0_x64__abc",
            aliasPath: @"C:\Users\Test\AppData\Local\Microsoft\WindowsApps\dld-disk-helper.exe",
            fileExists: _ => true);

        Assert.Equal(@"C:\Users\Test\AppData\Local\Microsoft\WindowsApps\dld-disk-helper.exe", resolved);

        string unpackaged = RuntimeEnvironmentInfo.ResolveHelperExecutablePath(
            isPackagedMsix: false,
            baseDir: @"C:\Apps\DLD_Disk",
            aliasPath: @"C:\Users\Test\AppData\Local\Microsoft\WindowsApps\dld-disk-helper.exe",
            fileExists: _ => true);

        Assert.Equal(@"C:\Apps\DLD_Disk\DLD.Helper.exe", unpackaged);
    }

    [Fact]
    public void PhysicalDiskScanner_DeduplicatesIdenticalSerialNumbers()
    {
        // I1: Duplicate placeholder serials must never collide
        var id1 = PhysicalDiskScanner.BuildStableDiskId("0000_0000_0000_0000", "Generic SSD", 0);
        var id2 = PhysicalDiskScanner.BuildStableDiskId("0000_0000_0000_0000", "Generic SSD", 1);
        var unique = PhysicalDiskScanner.DeduplicateDiskIds([(id1, 0), (id2, 1)]);

        Assert.Equal(2, unique.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void TaskSchedulerXml_HasSingleHourlyRepetitionOnly()
    {
        // I2: Only TimeTrigger should repeat hourly; LogonTrigger fires once at logon
        string xml = TaskSchedulerManager.BuildTaskXml("S-1-5-21-1000", @"C:\Apps\DLD.Helper.exe");
        int repetitionMatches = Regex.Matches(xml, "<Repetition>").Count;

        Assert.Equal(1, repetitionMatches);
    }

    [Fact]
    public void RatedTbwParser_RejectsInfinityNaNAndNonPositiveValues()
    {
        // I5: Prevent JsonSerializer ArgumentException on Infinity / NaN
        Assert.False(DLD.Core.Health.HistoryAnalyzer.TryParseValidRatedTbw("Infinity", out _));
        Assert.False(DLD.Core.Health.HistoryAnalyzer.TryParseValidRatedTbw("NaN", out _));
        Assert.False(DLD.Core.Health.HistoryAnalyzer.TryParseValidRatedTbw("-10", out _));
        Assert.False(DLD.Core.Health.HistoryAnalyzer.TryParseValidRatedTbw("0", out _));
        Assert.True(DLD.Core.Health.HistoryAnalyzer.TryParseValidRatedTbw("300,5", out double parsed));
        Assert.Equal(300.5, parsed, precision: 2);
    }
}
