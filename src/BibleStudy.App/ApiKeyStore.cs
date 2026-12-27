using System.Security.Cryptography;
using System.Text;

namespace BibleStudy.App;

/// <summary>
/// The user's own API keys for the AI window, kept by the operating system's key store so that no other program, backup or sync can
/// read them: the Windows data protection of the user's account, the Android Keystore, the iPhone keychain (this device only).
/// A key never goes into the settings, a backup, the sync, a log or the error report; it is sent only to its provider.
/// </summary>
public static class ApiKeyStore
{
    /// <summary>The folder for the protected keys. Backups leave it out (see CacheFolders); its files are useless on another device anyway.</summary>
    public const string Folder = "secrets";

    static string FileOf(string provider) => Path.Combine(BibleStudy.Core.AppPaths.Root, Folder, "ai-" + provider + ".key");

    public static string? Get(string provider)
    {
        try
        {
#if IOS
            return IosKeychain.Get(provider);
#elif BROWSER
            return Session.GetValueOrDefault(provider);
#else
            var file = FileOf(provider);
            if (!File.Exists(file)) return null;
            var data = File.ReadAllBytes(file);
            var plain = Unprotect(data);
            return plain is null ? null : Encoding.UTF8.GetString(plain);
#endif
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;   // a key from another device or account cannot be read here: as if there were none
        }
    }

    public static bool Has(string provider) => !string.IsNullOrEmpty(Get(provider));

    public static void Set(string provider, string key)
    {
        key = key.Trim();
#if IOS
        IosKeychain.Set(provider, key);
#elif BROWSER
        Session[provider] = key;
#else
        var file = FileOf(provider);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp = file + ".tmp";
        File.WriteAllBytes(tmp, Protect(Encoding.UTF8.GetBytes(key)));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(tmp, file, overwrite: true);
#endif
    }

    public static void Remove(string provider)
    {
#if IOS
        IosKeychain.Remove(provider);
#elif BROWSER
        Session.Remove(provider);
#else
        try { File.Delete(FileOf(provider)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); }
#endif
    }

#if BROWSER
    /// <summary>A web page has no key store: a key is known only until the page is closed and is never written down.</summary>
    static readonly Dictionary<string, string> Session = [];
#endif

#if !IOS && !BROWSER
    static byte[] Protect(byte[] plain)
    {
#if ANDROID
        return AndroidKeystore.Encrypt(plain);
#else
        // Windows: tied to the user's account on this computer. Elsewhere the file is readable by the user only (mode 600).
        return OperatingSystem.IsWindows() ? WindowsDpapi.Protect(plain) : plain;
#endif
    }

    static byte[]? Unprotect(byte[] data)
    {
#if ANDROID
        return AndroidKeystore.Decrypt(data);
#else
        return OperatingSystem.IsWindows() ? WindowsDpapi.Unprotect(data) : data;
#endif
    }
#endif

#if !MOBILE
    /// <summary>Windows data protection (DPAPI) through crypt32, for the current user only.</summary>
    static class WindowsDpapi
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Blob { public int Size; public IntPtr Data; }

        [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr mem);

        const int UiForbidden = 0x1;

        public static byte[] Protect(byte[] plain) => Run(plain, true);
        public static byte[] Unprotect(byte[] data) => Run(data, false);

        static byte[] Run(byte[] data, bool protect)
        {
            var handle = System.Runtime.InteropServices.GCHandle.Alloc(data, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                var input = new Blob { Size = data.Length, Data = handle.AddrOfPinnedObject() };
                var ok = protect ? CryptProtectData(ref input, "BibleStudy", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                                 : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
                if (!ok) throw new CryptographicException(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                try
                {
                    var result = new byte[output.Size];
                    System.Runtime.InteropServices.Marshal.Copy(output.Data, result, 0, output.Size);
                    return result;
                }
                finally { LocalFree(output.Data); }
            }
            finally { handle.Free(); }
        }
    }
#endif

#if ANDROID
    /// <summary>An AES key that never leaves the Android Keystore encrypts the API keys (AES-GCM; the file holds IV and cipher text).</summary>
    static class AndroidKeystore
    {
        const string Alias = "biblestudy-ai-keys";

        static Javax.Crypto.ISecretKey Key()
        {
            var store = Java.Security.KeyStore.GetInstance("AndroidKeyStore")!;
            store.Load(null);
            if (store.GetKey(Alias, null) is Javax.Crypto.ISecretKey existing) return existing;
            var generator = Javax.Crypto.KeyGenerator.GetInstance(Android.Security.Keystore.KeyProperties.KeyAlgorithmAes, "AndroidKeyStore")!;
            generator.Init(new Android.Security.Keystore.KeyGenParameterSpec.Builder(Alias,
                    Android.Security.Keystore.KeyStorePurpose.Encrypt | Android.Security.Keystore.KeyStorePurpose.Decrypt)
                .SetBlockModes(Android.Security.Keystore.KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(Android.Security.Keystore.KeyProperties.EncryptionPaddingNone)
                .SetKeySize(256)
                .Build());
            return generator.GenerateKey()!;
        }

        public static byte[] Encrypt(byte[] plain)
        {
            var cipher = Javax.Crypto.Cipher.GetInstance("AES/GCM/NoPadding")!;
            cipher.Init(Javax.Crypto.CipherMode.EncryptMode, Key());
            var iv = cipher.GetIV()!;
            var sealedData = cipher.DoFinal(plain)!;
            var result = new byte[1 + iv.Length + sealedData.Length];
            result[0] = (byte)iv.Length;
            iv.CopyTo(result, 1);
            sealedData.CopyTo(result, 1 + iv.Length);
            return result;
        }

        public static byte[]? Decrypt(byte[] data)
        {
            if (data.Length < 2) return null;
            int ivLength = data[0];
            if (data.Length < 1 + ivLength) return null;
            try
            {
                var cipher = Javax.Crypto.Cipher.GetInstance("AES/GCM/NoPadding")!;
                cipher.Init(Javax.Crypto.CipherMode.DecryptMode, Key(), new Javax.Crypto.Spec.GCMParameterSpec(128, data, 1, ivLength));
                return cipher.DoFinal(data, 1 + ivLength, data.Length - 1 - ivLength);
            }
            catch (Java.Lang.Exception) { return null; }   // the keystore key is gone (app data restored on another phone)
        }
    }
#endif

#if IOS
    /// <summary>The iPhone keychain, readable only by this app, only on this device and only while it is unlocked (not in iCloud or backups).</summary>
    static class IosKeychain
    {
        const string Service = "de.trofline.biblestudy.ai";

        static Security.SecRecord Query(string provider) => new(Security.SecKind.GenericPassword) { Service = Service, Account = provider };

        public static string? Get(string provider)
        {
            var record = Security.SecKeyChain.QueryAsRecord(Query(provider), out var status);
            return status == Security.SecStatusCode.Success && record?.ValueData is { } data ? Foundation.NSString.FromData(data, Foundation.NSStringEncoding.UTF8)?.ToString() : null;
        }

        public static void Set(string provider, string key)
        {
            Security.SecKeyChain.Remove(Query(provider));
            var record = Query(provider);
            record.ValueData = Foundation.NSData.FromString(key, Foundation.NSStringEncoding.UTF8);
            record.Accessible = Security.SecAccessible.WhenUnlockedThisDeviceOnly;
            var status = Security.SecKeyChain.Add(record);
            if (status != Security.SecStatusCode.Success) throw new IOException(L("Der Schlüsselbund hat den Schlüssel nicht gespeichert ({0}).", status));
        }

        public static void Remove(string provider) => Security.SecKeyChain.Remove(Query(provider));
    }
#endif
}
