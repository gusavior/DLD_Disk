using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using DLD.Core.Models;
using Microsoft.Win32.SafeHandles;

namespace DLD.Core.Native;

public static class NativeStorageInterop
{
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;

    private const uint IoctlStorageQueryProperty = 0x002D1400;
    private const uint IoctlDiskIsWritable = 0x00070024;
    private const uint SmartRcvDriveData = 0x0007C088;
    private const uint IoctlAtaPassThrough = 0x0004D02C;

    private const int ErrorAccessDenied = 5;
    private const int ErrorWriteProtect = 19;

    private const int StorageDeviceProperty = 0;
    private const int StorageDeviceProtocolSpecificProperty = 49;
    private const int PropertyStandardQuery = 0;
    private const int ProtocolTypeNvme = 3;
    private const int NvmeDataTypeLogPage = 2;
    private const uint NvmeLogPageHealthInfo = 0x02;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        byte[]? lpInBuffer,
        int nInBufferSize,
        byte[]? lpOutBuffer,
        int nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetDiskFreeSpaceExW(
        string lpDirectoryName,
        out ulong lpFreeBytesAvailableToCaller,
        out ulong lpTotalNumberOfBytes,
        out ulong lpTotalNumberOfFreeBytes);

    public sealed record StorageDeviceDescriptorInfo(
        string? Model,
        string? SerialNumber,
        DiskBusType BusType);

    public static SafeFileHandle OpenPhysicalDrive(int physicalIndex, bool readWrite, out int lastError)
    {
        string path = $@"\\.\PhysicalDrive{physicalIndex}";
        uint access = readWrite ? (GenericRead | GenericWrite) : GenericRead;
        var handle = CreateFileW(path, access, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        lastError = handle.IsInvalid ? Marshal.GetLastWin32Error() : 0;
        return handle;
    }

    public static bool IsAccessDenied(int win32Error) => win32Error == ErrorAccessDenied;

    public static bool TryGetFreeSpace(string rootPath, out ulong totalBytes, out ulong freeBytes)
    {
        if (GetDiskFreeSpaceExW(rootPath, out _, out totalBytes, out freeBytes))
        {
            return true;
        }

        totalBytes = 0;
        freeBytes = 0;
        return false;
    }

    public static bool CheckIsWindowsReadOnly(SafeFileHandle handle)
    {
        bool ok = DeviceIoControl(handle, IoctlDiskIsWritable, null, 0, null, 0, out _, IntPtr.Zero);
        if (ok)
        {
            return false;
        }

        return Marshal.GetLastWin32Error() == ErrorWriteProtect;
    }

    public static StorageDeviceDescriptorInfo? QueryDeviceDescriptor(SafeFileHandle handle)
    {
        var query = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(query.AsSpan(0, 4), StorageDeviceProperty);
        BinaryPrimitives.WriteInt32LittleEndian(query.AsSpan(4, 4), PropertyStandardQuery);

        var output = new byte[1024];
        if (!DeviceIoControl(handle, IoctlStorageQueryProperty, query, query.Length, output, output.Length, out uint bytesReturned, IntPtr.Zero)
            || bytesReturned < 36)
        {
            return null;
        }

        uint productOffset = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(16, 4));
        uint serialOffset = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(24, 4));
        uint rawBusType = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(28, 4));

        string? model = ReadNullTerminatedAscii(output, (int)productOffset, (int)bytesReturned);
        string? serial = ReadNullTerminatedAscii(output, (int)serialOffset, (int)bytesReturned);

        DiskBusType bus = rawBusType switch
        {
            17 => DiskBusType.Nvme,
            3 or 11 => DiskBusType.Sata, // BusTypeAta (3) or BusTypeSata (11)
            7 => DiskBusType.Usb,
            1 or 10 => DiskBusType.Scsi,
            _ => DiskBusType.Unknown
        };

        return new StorageDeviceDescriptorInfo(model, serial, bus);
    }

    public static byte[]? TryReadNvmeHealthLogPage(SafeFileHandle handle)
    {
        const int protocolDataSize = 40;
        const int logSize = 512;
        const int totalSize = 8 + protocolDataSize + logSize;

        var buffer = new byte[totalSize];
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(0, 4), StorageDeviceProtocolSpecificProperty);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4, 4), PropertyStandardQuery);

        // STORAGE_PROTOCOL_SPECIFIC_DATA starts at offset 8
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(8, 4), ProtocolTypeNvme);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(12, 4), NvmeDataTypeLogPage);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(16, 4), NvmeLogPageHealthInfo);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(20, 4), 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(24, 4), protocolDataSize);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(28, 4), logSize);

        if (!DeviceIoControl(handle, IoctlStorageQueryProperty, buffer, buffer.Length, buffer, buffer.Length, out uint bytesReturned, IntPtr.Zero))
        {
            return null;
        }

        return ExtractNvmeLogPagePayload(buffer, bytesReturned);
    }

    public static byte[]? ExtractNvmeLogPagePayload(byte[] buffer, uint bytesReturned)
    {
        const int minHeaderSize = 48;
        const int logSize = 512;

        if (buffer.Length < minHeaderSize || bytesReturned < minHeaderSize)
        {
            return null;
        }

        uint returnedOffset = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(24, 4));
        uint returnedLength = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(28, 4));
        if (returnedLength < logSize)
        {
            return null;
        }

        ulong dataStartLong = 8UL + returnedOffset;
        ulong dataEndLong = dataStartLong + logSize;
        ulong effectiveLimit = Math.Min((ulong)buffer.Length, bytesReturned);

        if (dataStartLong < minHeaderSize || dataEndLong > effectiveLimit || dataStartLong > int.MaxValue)
        {
            return null;
        }

        var log = new byte[logSize];
        Buffer.BlockCopy(buffer, (int)dataStartLong, log, 0, logSize);
        return log;
    }

    public static byte[]? TryReadSataSmartData(SafeFileHandle handle, int physicalIndex)
    {
        byte[]? viaSmart = TryReadSataViaSmartRcv(handle, physicalIndex);
        if (viaSmart is not null)
        {
            return viaSmart;
        }

        return TryReadSataViaAtaPassThrough(handle);
    }

    private static byte[]? TryReadSataViaSmartRcv(SafeFileHandle handle, int physicalIndex)
    {
        // SENDCMDINPARAMS (packed = 1, 33 bytes)
        var inBuf = new byte[33];
        BinaryPrimitives.WriteUInt32LittleEndian(inBuf.AsSpan(0, 4), 512u);
        inBuf[4] = 0xD0; // READ_ATTRIBUTES
        inBuf[5] = 0x01; // sector count
        inBuf[6] = 0x01; // sector number
        inBuf[7] = 0x4F; // SMART_CYL_LOW
        inBuf[8] = 0xC2; // SMART_CYL_HI
        inBuf[9] = 0xA0; // drive/head
        inBuf[10] = 0xB0; // SMART_CMD
        inBuf[12] = (byte)(physicalIndex & 0xFF);

        // SENDCMDOUTPARAMS (16-byte header + 512-byte buffer)
        var outBuf = new byte[16 + 512];
        if (!DeviceIoControl(handle, SmartRcvDriveData, inBuf, inBuf.Length, outBuf, outBuf.Length, out uint bytesReturned, IntPtr.Zero)
            || bytesReturned < 16 + 512)
        {
            return null;
        }

        byte driverError = outBuf[4];
        if (driverError != 0)
        {
            return null;
        }

        var smart = new byte[512];
        Buffer.BlockCopy(outBuf, 16, smart, 0, 512);
        return smart;
    }

    public static byte[] BuildAtaPassThroughSmartBuffer()
    {
        // Windows x64 _ATA_PASS_THROUGH_EX (ntddscsi.h):
        //   0: Length (2), 2: AtaFlags (2), 4..7: Path/Target/Lun/ReservedAsUchar (4),
        //   8: DataTransferLength (4), 12: TimeOutValue (4), 16: ReservedAsUlong (4),
        //   20: x64 padding (4), 24: DataBufferOffset (8), 32: PreviousTaskFile (8), 40: CurrentTaskFile (8) => 48 bytes
        const int headerSize = 48;
        const int dataSize = 512;
        var buf = new byte[headerSize + dataSize];

        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0, 2), headerSize); // Length
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(2, 2), 0x02);       // ATA_FLAGS_DATA_IN
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(8, 4), dataSize);   // DataTransferLength
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(12, 4), 10u);       // TimeOutValue (sec)
        BinaryPrimitives.WriteUInt64LittleEndian(buf.AsSpan(24, 8), headerSize);// DataBufferOffset (offset 24 on x64)

        // CurrentTaskFile starts at offset 40 on x64 (8 bytes)
        buf[40] = 0xD0; // Features: READ_ATTRIBUTES
        buf[41] = 0x01; // SectorCount
        buf[42] = 0x01; // SectorNumber
        buf[43] = 0x4F; // CylLow
        buf[44] = 0xC2; // CylHigh
        buf[45] = 0xA0; // DeviceHead
        buf[46] = 0xB0; // Command: SMART_CMD
        return buf;
    }

    private static byte[]? TryReadSataViaAtaPassThrough(SafeFileHandle handle)
    {
        const int headerSize = 48;
        const int dataSize = 512;
        var buf = BuildAtaPassThroughSmartBuffer();

        if (!DeviceIoControl(handle, IoctlAtaPassThrough, buf, buf.Length, buf, buf.Length, out uint bytesReturned, IntPtr.Zero)
            || bytesReturned < headerSize + dataSize)
        {
            return null;
        }

        var smart = new byte[dataSize];
        Buffer.BlockCopy(buf, headerSize, smart, 0, dataSize);
        return smart;
    }

    private static string? ReadNullTerminatedAscii(byte[] buffer, int offset, int maxLength)
    {
        if (offset <= 0 || offset >= maxLength || offset >= buffer.Length)
        {
            return null;
        }

        int end = offset;
        int limit = Math.Min(maxLength, buffer.Length);
        while (end < limit && buffer[end] != 0)
        {
            end++;
        }

        if (end <= offset)
        {
            return null;
        }

        string text = Encoding.ASCII.GetString(buffer, offset, end - offset).Trim();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
