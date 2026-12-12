using System.Buffers.Binary;
using System.Numerics;
using DLD.Core.Models;

namespace DLD.Core.Health;

public static class NvmeSmartParser
{
    public const int LogPageSizeBytes = 512;

    public static SmartHealthData Parse(ReadOnlySpan<byte> logPage512)
    {
        if (logPage512.Length < LogPageSizeBytes)
        {
            throw new ArgumentException($"O buffer NVMe SMART/Health Log deve ter pelo menos {LogPageSizeBytes} bytes.", nameof(logPage512));
        }

        byte criticalWarning = logPage512[0];
        ushort tempKelvin = BinaryPrimitives.ReadUInt16LittleEndian(logPage512.Slice(1, 2));
        int? tempC = tempKelvin is >= 200 and <= 500 ? tempKelvin - 273 : null;
        int availableSpare = logPage512[3];
        int availableSpareThreshold = logPage512[4];
        int percentageUsed = logPage512[5];

        ulong dataUnitsWritten = ReadLittleEndian128ClampedToUInt64(logPage512.Slice(48, 16));
        ulong? dataUnitsWrittenBytes = SafeMultiplyBytes(dataUnitsWritten, 512_000UL);
        ulong powerOnHours = ReadLittleEndian128ClampedToUInt64(logPage512.Slice(128, 16));
        ulong mediaErrors = ReadLittleEndian128ClampedToUInt64(logPage512.Slice(160, 16));

        return new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            CriticalWarning = criticalWarning,
            TemperatureC = tempC,
            AvailableSpare = availableSpare,
            AvailableSpareThreshold = availableSpareThreshold,
            PercentageUsed = percentageUsed,
            DataUnitsWrittenBytes = dataUnitsWrittenBytes,
            PowerOnHours = powerOnHours,
            MediaErrors = mediaErrors
        };
    }

    private static ulong ReadLittleEndian128ClampedToUInt64(ReadOnlySpan<byte> bytes16)
    {
        ulong low = BinaryPrimitives.ReadUInt64LittleEndian(bytes16.Slice(0, 8));
        ulong high = BinaryPrimitives.ReadUInt64LittleEndian(bytes16.Slice(8, 8));
        return high > 0 ? ulong.MaxValue : low;
    }

    private static ulong? SafeMultiplyBytes(ulong units, ulong bytesPerUnit)
    {
        BigInteger product = (BigInteger)units * bytesPerUnit;
        return product > ulong.MaxValue ? ulong.MaxValue : (ulong)product;
    }
}
