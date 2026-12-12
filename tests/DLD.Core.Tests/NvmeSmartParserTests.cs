using System.Buffers.Binary;
using DLD.Core.Health;
using DLD.Core.Models;
using Xunit;

namespace DLD.Core.Tests;

public sealed class NvmeSmartParserTests
{
    [Fact]
    public void Parse_ValidNvmeLogPage_ExtractsAllFields()
    {
        var buffer = new byte[512];
        buffer[0] = 0x09; // CriticalWarning: bit 0 (spare) + bit 3 (read-only)
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(1, 2), 318); // 45°C
        buffer[3] = 10; // AvailableSpare
        buffer[4] = 10; // AvailableSpareThreshold
        buffer[5] = 18; // PercentageUsed
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(48, 8), 2000UL); // DataUnitsWritten
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(128, 8), 1234UL); // PowerOnHours
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(160, 8), 3UL); // MediaErrors

        var smart = NvmeSmartParser.Parse(buffer);

        Assert.Equal(HealthSource.NvmeDirect, smart.Source);
        Assert.Equal((byte)0x09, smart.CriticalWarning);
        Assert.Equal(45, smart.TemperatureC);
        Assert.Equal(10, smart.AvailableSpare);
        Assert.Equal(10, smart.AvailableSpareThreshold);
        Assert.Equal(18, smart.PercentageUsed);
        Assert.Equal(2000UL * 512_000UL, smart.DataUnitsWrittenBytes);
        Assert.Equal(1234UL, smart.PowerOnHours);
        Assert.Equal(3UL, smart.MediaErrors);
    }

    [Fact]
    public void Parse_BufferShorterThan512_ThrowsArgumentException()
    {
        var shortBuffer = new byte[256];
        Assert.Throws<ArgumentException>(() => NvmeSmartParser.Parse(shortBuffer));
    }
}
