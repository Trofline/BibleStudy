using System.Security.Cryptography;
using System.Text;

namespace BibleStudy.Core.Sync;

/// <summary>
/// The recovery code: 20 random bytes, written as 32 letters and digits (in groups of four), so it is never mistaken for a pairing code (26).
/// A person writes it down. When all devices are gone, it opens the pairing code again on a new device: the relay keeps the pairing code in a slot,
/// sealed with a key made from the recovery code (AES-GCM), and the slot is named by a hash of it, so the relay learns neither code.
/// Only the devices of the group can make a new one; the old one then stops working (see <see cref="RelayCloudFolder.MakeRecoveryAsync"/>).
/// </summary>
public static class RecoveryCode
{
    public const int Bytes = 20;

    public static byte[] New() => RandomNumberGenerator.GetBytes(Bytes);

    /// <summary>"ABCD-EFGH-…" for showing and writing down.</summary>
    public static string Pretty(byte[] code) => SyncCode.Pretty(SyncCode.Encode(code));

    /// <summary>The 20 bytes of a recovery code from what a person typed (spaces, dashes and small letters do not matter), or null.</summary>
    public static byte[]? Parse(string text)
    {
        var sb = new StringBuilder();
        foreach (var ch in text.Trim().ToUpperInvariant())
        {
            if (!char.IsLetterOrDigit(ch)) continue;
            sb.Append(ch switch { '0' => 'O', '1' => 'I', '8' => 'B', _ => ch });
        }
        if (sb.Length != 32) return null;
        const string abc = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buf = 0, bits = 0;
        foreach (var ch in sb.ToString())
        {
            var v = abc.IndexOf(ch);
            if (v < 0) return null;
            buf = (buf << 5) | v; bits += 5;
            if (bits >= 8) { bytes.Add((byte)((buf >> (bits - 8)) & 255)); bits -= 8; }
            buf &= (1 << bits) - 1;
        }
        return bytes.Count == Bytes ? [.. bytes] : null;
    }

    /// <summary>The name of the slot on the relay.</summary>
    public static string Slot(byte[] code) => Convert.ToHexString(HMACSHA256.HashData(code, "biblestudy-recovery-slot"u8.ToArray())).ToLowerInvariant();

    static byte[] WrapKey(byte[] code) => HMACSHA256.HashData(code, "biblestudy-recovery-key"u8.ToArray());
    static readonly byte[] Aad = "biblestudy-recovery1"u8.ToArray();

    /// <summary>The pairing code sealed for the slot: nonce (12) + tag (16) + ciphertext.</summary>
    public static byte[] Seal(byte[] code, byte[] pairingKey)
    {
        var output = new byte[28 + pairingKey.Length];
        RandomNumberGenerator.Fill(output.AsSpan(0, 12));
        using var aes = new AesGcm(WrapKey(code), 16);
        aes.Encrypt(output.AsSpan(0, 12), pairingKey, output.AsSpan(28), output.AsSpan(12, 16), Aad);
        return output;
    }

    /// <summary>The pairing code from a slot, or null when it does not open with this recovery code.</summary>
    public static byte[]? Open(byte[] code, byte[] data)
    {
        if (data.Length < 29) return null;
        var plain = new byte[data.Length - 28];
        try
        {
            using var aes = new AesGcm(WrapKey(code), 16);
            aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain, Aad);
            return plain;
        }
        catch (CryptographicException) { return null; }
    }
}
