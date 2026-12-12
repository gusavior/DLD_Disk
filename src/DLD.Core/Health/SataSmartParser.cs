using DLD.Core.Models;

namespace DLD.Core.Health;

public static class SataSmartParser
{
    public const int SmartDataSizeBytes = 512;
    private const int AttributesOffset = 2;
    private const int AttributeEntrySize = 12;
    private const int MaxAttributes = 30;

    private static readonly byte[] SsdWearPriorityOrder = [0xE7, 0xCA, 0xAD, 0xE9, 0xB1];

    public static SmartHealthData Parse(ReadOnlySpan<byte> smartData512, DiskMediaKind mediaKind)
    {
        if (smartData512.Length < SmartDataSizeBytes)
        {
            throw new ArgumentException($"O buffer SATA SMART deve ter pelo menos {SmartDataSizeBytes} bytes.", nameof(smartData512));
        }

        ulong? reallocated = null;
        ulong? pending = null;
        ulong? uncorrectable = null;
        int? tempC = null;
        ulong? powerOnHours = null;
        var wearCandidates = new Dictionary<byte, int>();

        for (int i = 0; i < MaxAttributes; i++)
        {
            int offset = AttributesOffset + (i * AttributeEntrySize);
            if (offset + AttributeEntrySize > smartData512.Length)
            {
                break;
            }

            byte id = smartData512[offset];
            if (id == 0x00)
            {
                continue;
            }

            byte current = smartData512[offset + 3];
            ulong raw48 = ReadRaw48(smartData512.Slice(offset + 5, 6));

            switch (id)
            {
                case 0x05:
                    reallocated = raw48 & 0xFFFFFFFFUL;
                    break;
                case 0xC5:
                    pending = raw48 & 0xFFFFFFFFUL;
                    break;
                case 0xC6:
                    uncorrectable = raw48 & 0xFFFFFFFFUL;
                    break;
                case 0x09:
                    powerOnHours = raw48 & 0xFFFFFFFFUL;
                    break;
                case 0xC2:
                case 0xBE:
                    int candidateTemp = (int)(raw48 & 0xFF);
                    if (candidateTemp is >= 1 and <= 120 && (id == 0xC2 || tempC is null))
                    {
                        tempC = candidateTemp;
                    }
                    break;
                case 0xE7:
                case 0xCA:
                case 0xAD:
                case 0xE9:
                case 0xB1:
                    if (current <= 100)
                    {
                        wearCandidates[id] = current;
                    }
                    break;
            }
        }

        int? sataLifeRemaining = null;
        if (mediaKind == DiskMediaKind.Ssd)
        {
            foreach (byte id in SsdWearPriorityOrder)
            {
                if (wearCandidates.TryGetValue(id, out int value))
                {
                    sataLifeRemaining = value;
                    break;
                }
            }
        }

        return new SmartHealthData
        {
            Source = HealthSource.SataDirect,
            ReallocatedSectors = reallocated,
            PendingSectors = pending,
            UncorrectableSectors = uncorrectable,
            TemperatureC = tempC,
            PowerOnHours = powerOnHours,
            SataLifeRemaining = sataLifeRemaining
        };
    }

    private static ulong ReadRaw48(ReadOnlySpan<byte> raw6)
    {
        ulong value = 0;
        for (int i = 0; i < 6; i++)
        {
            value |= (ulong)raw6[i] << (8 * i);
        }
        return value;
    }
}
