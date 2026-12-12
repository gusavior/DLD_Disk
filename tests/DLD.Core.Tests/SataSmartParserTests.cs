using System.Buffers.Binary;
using DLD.Core.Health;
using DLD.Core.Models;
using Xunit;

namespace DLD.Core.Tests;

public sealed class SataSmartParserTests
{
    private static void WriteAttribute(byte[] buffer, int slotIndex, byte id, byte current, ulong raw48)
    {
        int offset = 2 + (slotIndex * 12);
        buffer[offset] = id;
        buffer[offset + 3] = current;
        buffer[offset + 4] = current; // worst
        for (int i = 0; i < 6; i++)
        {
            buffer[offset + 5 + i] = (byte)((raw48 >> (8 * i)) & 0xFF);
        }
    }

    [Fact]
    public void Parse_SataSsdAttributes_ExtractsWearSectorsAndTemp()
    {
        var buffer = new byte[512];
        WriteAttribute(buffer, 0, 0xE7, current: 84, raw48: 16);
        WriteAttribute(buffer, 1, 0x05, current: 100, raw48: 2);
        WriteAttribute(buffer, 2, 0xC5, current: 100, raw48: 1);
        WriteAttribute(buffer, 3, 0xC6, current: 100, raw48: 0);
        WriteAttribute(buffer, 4, 0xC2, current: 61, raw48: 39);

        var smart = SataSmartParser.Parse(buffer, DiskMediaKind.Ssd);

        Assert.Equal(HealthSource.SataDirect, smart.Source);
        Assert.Equal(84, smart.SataLifeRemaining);
        Assert.Equal(2UL, smart.ReallocatedSectors);
        Assert.Equal(1UL, smart.PendingSectors);
        Assert.Equal(0UL, smart.UncorrectableSectors);
        Assert.Equal(39, smart.TemperatureC);
    }

    [Fact]
    public void Parse_HddWithoutWearAttribute_LeavesSataLifeRemainingNull()
    {
        var buffer = new byte[512];
        WriteAttribute(buffer, 0, 0x05, current: 100, raw48: 0);
        WriteAttribute(buffer, 1, 0xC2, current: 66, raw48: 34);

        var smart = SataSmartParser.Parse(buffer, DiskMediaKind.Hdd);

        Assert.Equal(HealthSource.SataDirect, smart.Source);
        Assert.Null(smart.SataLifeRemaining);
        Assert.Equal(0UL, smart.ReallocatedSectors);
        Assert.Equal(34, smart.TemperatureC);
    }
}
