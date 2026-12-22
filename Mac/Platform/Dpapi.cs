using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Scrapbook.Core;

/// <summary>
/// The Mac's counterpart of Windows DPAPI, for keys remembered on this Mac and for the Google sign-in: AES-256-GCM with a random
/// key that lives in the user's Keychain (service "Creaps.Scrapbook"). Format: version 1 | 12-byte nonce | 16-byte tag | data.
/// If the Keychain item is gone or the user refuses access, opening fails with a CryptographicException (the app then asks for the
/// password or a new sign-in); a refused or unreadable key is never replaced.
/// </summary>
public static unsafe class Dpapi
{
    const byte Version = 1;
    const int Nonce = 12, Tag = 16, Head = 1 + Nonce + Tag;
    static readonly object lk = new();
    static byte[] key;
    static bool refused;   // the user said no in this run: don't ask again on our own

    static byte[] Aad(string purpose) => Encoding.UTF8.GetBytes(AppPaths.Id + "." + purpose);

    public static byte[] Protect(byte[] data, string purpose)
    {
        var o = new byte[Head + data.Length];
        o[0] = Version;
        RandomNumberGenerator.Fill(o.AsSpan(1, Nonce));
        using var g = new AesGcm(LocalKey(create: true), Tag);
        g.Encrypt(o.AsSpan(1, Nonce), data, o.AsSpan(Head), o.AsSpan(1 + Nonce, Tag), Aad(purpose));
        return o;
    }

    public static byte[] Unprotect(byte[] data, string purpose)
    {
        if (data == null || data.Length < Head || data[0] != Version) throw new CryptographicException("unknown protected data format");
        var plain = new byte[data.Length - Head];
        using var g = new AesGcm(LocalKey(create: false), Tag);
        g.Decrypt(data.AsSpan(1, Nonce), data.AsSpan(Head), data.AsSpan(1 + Nonce, Tag), plain, Aad(purpose));
        return plain;
    }

    static byte[] LocalKey(bool create)
    {
        lock (lk)
        {
            if (key != null) return key;
            if (refused && !create) throw new CryptographicException("Keychain access was refused");
            var k = Read();
            if (k == null)
            {
                if (!create) throw new CryptographicException("the local key is missing");
                k = RandomNumberGenerator.GetBytes(32);
                // another instance was faster: use its key
                if (!Add(k)) k = Read() ?? throw new CryptographicException("the local key could not be saved");
            }
            if (k.Length != 32) throw new CryptographicException("the local key is damaged");
            refused = false;
            return key = k;
        }
    }

    /// <summary>Tests: forgets the key in memory only (the next call reads it again).</summary>
    internal static void Forget() { lock (lk) { key = null; refused = false; } }

    /// <summary>Tests (CREAPS_DATA_DIR set): deletes the test key. Never touches the real one.</summary>
    public static void ForgetTestKey()
    {
        if (!AppPaths.IsTest) return;
        Forget();
        if (OperatingSystem.IsMacOS()) { using var pool = new ObjC.Pool(); SecItemDelete(Query()); }
        else if (File.Exists(TestFile)) File.Delete(TestFile);
    }

    static byte[] Read()
    {
        if (OperatingSystem.IsMacOS()) return ReadKeychain();
        if (!AppPaths.IsTest) throw new PlatformNotSupportedException("The local key is kept in the macOS Keychain.");
        return File.Exists(TestFile) ? File.ReadAllBytes(TestFile) : null;
    }

    static bool Add(byte[] k)
    {
        if (OperatingSystem.IsMacOS()) return AddKeychain(k);
        Directory.CreateDirectory(Path.GetDirectoryName(TestFile));
        File.WriteAllBytes(TestFile, k);
        return true;
    }

    static string TestFile => Path.Combine(AppPaths.Cache, "keys", "local.key");

    // ---------------------------------------------------------------- Keychain
    // The user's login keychain: it works without entitlements (the newer "data protection" keychain needs a paid certificate,
    // and with it the "this device only" attribute). The login keychain is not synced by iCloud.

    [DllImport(ObjC.Security)] static extern int SecItemCopyMatching(IntPtr query, IntPtr* result);
    [DllImport(ObjC.Security)] static extern int SecItemAdd(IntPtr attributes, IntPtr* result);
    [DllImport(ObjC.Security)] static extern int SecItemDelete(IntPtr query);

    const int Ok = 0, NotFound = -25300, Duplicate = -25299, Canceled = -128, AuthFailed = -25293, NoInteraction = -25308;

    static string Account => AppPaths.IsTest ? "local-key.test." + AppPaths.InstanceName[(AppPaths.Id.Length + 1)..] : "local-key";
    static IntPtr K(string name) => ObjC.Const(ObjC.Security, name);

    static IntPtr Query(params (IntPtr, IntPtr)[] more) => ObjC.Dict([
        (K("kSecClass"), K("kSecClassGenericPassword")), (K("kSecAttrService"), ObjC.Str(AppPaths.Id)), (K("kSecAttrAccount"), ObjC.Str(Account)), .. more]);

    static byte[] ReadKeychain()
    {
        using var pool = new ObjC.Pool();
        IntPtr data = IntPtr.Zero;
        int r = SecItemCopyMatching(Query((K("kSecReturnData"), ObjC.Num(true)), (K("kSecMatchLimit"), K("kSecMatchLimitOne"))), &data);
        if (r == NotFound) return null;
        if (r != Ok || data == IntPtr.Zero) { refused = r is Canceled or AuthFailed or NoInteraction; throw new CryptographicException("Keychain: error " + r); }
        try { return ObjC.Bytes(data); } finally { ObjC.CFRelease(data); }
    }

    static bool AddKeychain(byte[] k)
    {
        using var pool = new ObjC.Pool();
        int r = SecItemAdd(Query((K("kSecAttrLabel"), ObjC.Str(AppPaths.IsTest ? AppPaths.Name + " (test)" : AppPaths.Name)), (K("kSecValueData"), ObjC.Data(k))), null);
        return r == Ok || (r == Duplicate ? false : throw new CryptographicException("Keychain: error " + r));
    }
}
