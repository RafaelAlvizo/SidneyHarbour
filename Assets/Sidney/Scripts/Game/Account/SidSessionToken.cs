using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SidneyHarbor.Game
{
    // Same Windows user and format as Monexus Launcher. Existing plain sessions
    // are accepted once and protected on the next successful save.
    internal static class SidSessionToken
    {
        const string Prefix = "dpapi:";

        internal static string Encode(string token)
        {
            if (string.IsNullOrEmpty(token)) return "";
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return token;
            return Prefix + Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(token), true));
        }

        internal static string Decode(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            if (!value.StartsWith(Prefix, StringComparison.Ordinal)) return value;
            try { return Encoding.UTF8.GetString(Transform(Convert.FromBase64String(value.Substring(Prefix.Length)), false)); }
            catch (Exception) { return null; } // moved to another Windows account or damaged
        }

        // Unity's Mono player doesn't include the desktop ProtectedData assembly.
        [StructLayout(LayoutKind.Sequential)]
        struct Blob { internal int length; internal IntPtr bytes; }

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptProtectData(ref Blob input, IntPtr description, IntPtr entropy,
            IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy,
            IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr handle);

        static byte[] Transform(byte[] bytes, bool protect)
        {
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            var output = new Blob();
            try
            {
                var input = new Blob { length = bytes.Length, bytes = pin.AddrOfPinnedObject() };
                var nil = IntPtr.Zero;
                bool ok = protect
                    ? CryptProtectData(ref input, nil, nil, nil, nil, 1, out output)
                    : CryptUnprotectData(ref input, nil, nil, nil, nil, 1, out output);
                if (!ok) throw new InvalidOperationException("Windows could not protect this session.");
                var result = new byte[output.length];
                Marshal.Copy(output.bytes, result, 0, result.Length);
                return result;
            }
            finally
            {
                pin.Free();
                if (output.bytes != IntPtr.Zero) LocalFree(output.bytes);
            }
        }
    }
}
