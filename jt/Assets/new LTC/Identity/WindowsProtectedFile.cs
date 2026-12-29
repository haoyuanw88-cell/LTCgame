using System;
using System.IO;
using System.Text;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System.ComponentModel;
using System.Runtime.InteropServices;
#endif

namespace LTC.Identity
{
    internal static class WindowsProtectedFile
    {
        const string Prefix = "LTC-DPAPI-1:";
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        public static bool IsSupported => true;
#else
        public static bool IsSupported => false;
#endif

        public static string ReadText(string path, bool allowLegacyPlaintext)
        {
            string contents = File.ReadAllText(path, Encoding.UTF8);
            if (contents.StartsWith(Prefix, StringComparison.Ordinal))
                return Encoding.UTF8.GetString(Transform(Convert.FromBase64String(contents.Substring(Prefix.Length)), false));
            if (IsSupported && contents.StartsWith("dpapi-v1:", StringComparison.Ordinal))
                return PlayerCredentialStorage.Read(path);
            if (!allowLegacyPlaintext) throw new InvalidDataException("此檔案缺少本機使用者保護。");
            if (IsSupported) WriteText(path, contents);
            return contents;
        }

        public static void WriteText(string path, string contents)
        {
            if (IsSupported)
                contents = Prefix + Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(contents), true));

            string temporaryPath = path + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, contents, Encoding.UTF8);
                if (File.Exists(path)) File.Replace(temporaryPath, path, null);
                else File.Move(temporaryPath, path);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        static byte[] Transform(byte[] value, bool protect)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            var input = new DataBlob { Count = value.Length, Data = Marshal.AllocHGlobal(value.Length) };
            DataBlob output = default;
            try
            {
                Marshal.Copy(value, 0, input.Data, input.Count);
                const uint noUi = 1;
                bool success = protect
                    ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noUi, out output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noUi, out output);
                if (!success) throw new Win32Exception(Marshal.GetLastWin32Error());
                var result = new byte[output.Count];
                Marshal.Copy(output.Data, result, 0, result.Length);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(input.Data);
                if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            }
#else
            throw new PlatformNotSupportedException();
#endif
        }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [StructLayout(LayoutKind.Sequential)]
        struct DataBlob
        {
            public int Count;
            public IntPtr Data;
        }

        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern bool CryptProtectData(ref DataBlob input, string description, IntPtr entropy,
            IntPtr reserved, IntPtr prompt, uint flags, out DataBlob output);

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, IntPtr entropy,
            IntPtr reserved, IntPtr prompt, uint flags, out DataBlob output);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr memory);
#endif
    }
}
