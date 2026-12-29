using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using GBX.NET;

namespace TM_Item_Studio.Models;

/// <summary>Content identity for internal comparisons, never an export format.</summary>
internal static class GbxContentSnapshot
{
    public static byte[] ForComparison(byte[] file)
    {
        if (file.Length < 3 || file[0] != 'G' || file[1] != 'B' || file[2] != 'X') return file;
        if (file.Length < 8) throw new InvalidDataException("Truncated GBX header.");
        using var input = new MemoryStream(file, writable: false);
        var validation = Gbx.ValidateSignature(input);
        if (validation.Status is not (GbxSignatureStatus.Valid or GbxSignatureStatus.Missing))
            throw new InvalidDataException($"Invalid GBX checksum metadata: {validation.Status}");
        input.Position = 0;
        byte[] bytes;
        if (file[7] == (byte)'U') bytes = file;
        else
        {
            using var output = new MemoryStream();
            Gbx.Decompress(input, output);
            bytes = output.ToArray();
        }
        if (!validation.IsValid) return bytes;

        // The verified, trailing signature contains build metadata and a save
        // timestamp. Compare every header and node byte, excluding only that
        // metadata frame. Exported files retain the original valid signature.
        var signature = validation.Signature;
        var payloadLength = 1 + 4 + Encoding.UTF8.GetByteCount(signature.CommitHash)
            + 4 + Encoding.UTF8.GetByteCount(signature.Tag) + 8 + 8 + 32;
        var start = bytes.Length - payloadLength - 16;
        if (start < 0 || BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(start)) != 0xBB111200
            || BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(start + 4)) != 0x534B4950
            || BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(start + 8)) != payloadLength)
            throw new InvalidDataException("Validated signature frame could not be located.");
        // The signature replaces the main-node end marker and carries it at
        // its end; retain that marker in the comparison-only snapshot.
        return [.. bytes.AsSpan(0, start), .. bytes.AsSpan(bytes.Length - 4)];
    }

    public static string Hash(byte[] file) => Convert.ToHexString(SHA256.HashData(ForComparison(file)));
}
