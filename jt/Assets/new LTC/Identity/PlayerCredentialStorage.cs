using System;
using System.IO;
using System.Text;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System.ComponentModel;
using System.Runtime.InteropServices;
#endif

namespace LTC.Identity
{
    // Windows 使用目前作業系統使用者的 DPAPI 保存登入及安裝憑證。
    internal static class PlayerCredentialStorage
    {
        const string WindowsPrefix = "dpapi-v1:";

        internal static void ClearLegacyBackup(string path)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            File.Delete(path + ".previous");
            File.Delete(path + ".tmp");
#endif
        }

        internal static string Read(string path)
        {
            string value = File.ReadAllText(path, Encoding.UTF8);
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (value.StartsWith(WindowsPrefix, StringComparison.Ordinal))
            {
                byte[] protectedBytes = Convert.FromBase64String(value.Substring(WindowsPrefix.Length));
                return Encoding.UTF8.GetString(TransformWindows(protectedBytes, false));
            }

            // 舊版憑證仍可讀取一次，原子寫入成功後即替換明文內容。
            Write(path, value);
#endif
            return value;
        }

        internal static void Write(string path, string value)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            byte[] protectedBytes = TransformWindows(Encoding.UTF8.GetBytes(value), true);
            value = WindowsPrefix + Convert.ToBase64String(protectedBytes);
#endif
            string temporaryPath = path + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, value, Encoding.UTF8);
                if (File.Exists(path)) File.Replace(temporaryPath, path, null);
                else File.Move(temporaryPath, path);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        // 使用 Windows 內建 DPAPI，避免 Unity 的 .NET Standard 設定需要額外組件。
        static byte[] TransformWindows(byte[] bytes, bool protect)
        {
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            DataBlob output = default;
            try
            {
                var input = new DataBlob { Size = bytes.Length, Data = pinned.AddrOfPinnedObject() };
                const int forbidPrompt = 1;
                bool success = protect
                    ? CryptProtectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, forbidPrompt, out output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, forbidPrompt, out output);
                if (!success) throw new Win32Exception(Marshal.GetLastWin32Error());
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, result.Length);
                return result;
            }
            finally
            {
                if (output.Data != IntPtr.Zero) LocalFree(output.Data);
                pinned.Free();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DataBlob
        {
            public int Size;
            public IntPtr Data;
        }

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptProtectData(ref DataBlob input, IntPtr description, IntPtr entropy,
            IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, IntPtr entropy,
            IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr memory);
#endif
    }
}
