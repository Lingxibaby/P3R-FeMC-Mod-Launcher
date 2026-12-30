using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using Microsoft.Win32;

namespace Femc
{
    internal static class Runtimes
    {
        const string Vc = "Visual C++ v14 x64";
        const string Desktop = ".NET 9 桌面运行时 x64";
        const string VcUrl = "https://aka.ms/vc14/vc_redist.x64.exe";
        const string DesktopUrl = "https://aka.ms/dotnet/9.0/windowsdesktop-runtime-win-x64.exe";

        public static string[] Missing()
        {
            return Array.ConvertAll(MissingKeys(), key => I18n.T(key));
        }

        // Installer selection must use the stable key, never the translated display name.
        static string[] MissingKeys()
        {
            var result = new List<string>();
            if (!HasVc()) result.Add(Vc);
            if (!HasDesktop()) result.Add(Desktop);
            return result.ToArray();
        }

        static bool HasVc()
        {
            foreach (var dll in new [] { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll" })
                if (!File.Exists(Path.Combine(Environment.SystemDirectory, dll))) return false;
            foreach (var view in new [] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var key = hklm.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64"))
                if (key != null && object.Equals(key.GetValue("Installed"), 1)) return true;
            return false;
        }

        internal static string DotnetRoot()
        {
            string root = null;
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
            using (var key = hklm.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64"))
                if (key != null) root = key.GetValue("InstallLocation") as string;
            if (String.IsNullOrEmpty(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");
            return root;
        }
        static bool HasDesktop()
        {
            string root=DotnetRoot();
            return File.Exists(Path.Combine(root, "dotnet.exe")) &&
                HasFramework(root, "Microsoft.NETCore.App", "coreclr.dll") &&
                HasFramework(root, "Microsoft.WindowsDesktop.App", "PresentationFramework.dll");
        }

        // Both Reloaded-II 1.32.0 runtimeconfig files specify 9.0.8 with rollForward=Minor.
        static bool HasFramework(string root, string framework, string dll)
        {
            string shared = Path.Combine(root, "shared", framework);
            if (!Directory.Exists(shared)) return false;
            foreach (string dir in Directory.EnumerateDirectories(shared, "9.*"))
            {
                Version version;
                if (Version.TryParse(Path.GetFileName(dir), out version) && version.Major == 9 &&
                    version >= new Version(9, 0, 8) && File.Exists(Path.Combine(dir, dll))) return true;
            }
            return false;
        }

        public static void Ensure(string tempDir, Action<string,string> download, Action<string> status, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            foreach (string key in MissingKeys())
            {
                token.ThrowIfCancellationRequested();
                bool desktop = key == Desktop;
                string name = I18n.T(key);
                Directory.CreateDirectory(tempDir);
                string path = Path.GetFullPath(Path.Combine(tempDir, Guid.NewGuid().ToString("N") + ".exe"));
                status(I18n.F("正在下载 {0}",name));
                try
                {
                    download(desktop ? DesktopUrl : VcUrl, path);
                    token.ThrowIfCancellationRequested();
                    status(I18n.T("正在验证微软签名"));
                    // Deny changes to the installer until setup has finished.
                    using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        if (!IsMicrosoftInstaller(path, desktop))
                            throw new InvalidDataException(I18n.F("{0} 安装包未通过微软签名或版本校验，已停止安装。",name));
                        token.ThrowIfCancellationRequested();
                        status(I18n.F("正在安装 {0}，请确认 Windows 授权",name));
                        Install(path, name);
                    }
                    token.ThrowIfCancellationRequested();
                    if (!(desktop ? HasDesktop() : HasVc()))
                        throw new InvalidOperationException(I18n.F("仍未检测到 {0}，请重启电脑后重试。",name));
                }
                finally
                {
                    try { File.Delete(path); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        static void Install(string path, string name)
        {
            var info = new ProcessStartInfo(path, "/install /passive /norestart")
            {
                WorkingDirectory = Environment.SystemDirectory,
                UseShellExecute = true,
                Verb = "runas"
            };
            int code;
            try
            {
                // Do not terminate an active Windows installer when cancellation is requested.
                using (Process installer = Process.Start(info))
                {
                    if (installer == null) throw new InvalidOperationException(I18n.F("无法启动 {0} 安装程序。",name));
                    installer.WaitForExit();
                    code = installer.ExitCode;
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) throw new InvalidOperationException(I18n.F("已取消 {0} 安装。",name));
                throw;
            }
            if (code == 3010 || code == 1641)
                throw new InvalidOperationException(I18n.F("{0} 安装完成，请重启电脑后再启动游戏。",name));
            if (code != 0)
                throw new InvalidOperationException(I18n.F("{0} 安装失败，错误码 0x{1}。",name,code.ToString("X8")));
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint Size;
            public IntPtr Policy, Sip;
            public uint UI, Revocation, Choice;
            public IntPtr File;
            public uint Action;
            public IntPtr State, Context;
            public uint Flags, UIContext;
            public IntPtr Settings;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustFile
        {
            public uint Size;
            public IntPtr Path, Handle, Subject;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provider, uint index, bool counter, uint counterIndex);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint index);

        static bool IsMicrosoftInstaller(string path, bool desktop)
        {
            var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var file = new TrustFile { Size = (uint)Marshal.SizeOf(typeof(TrustFile)) };
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf(typeof(TrustData)),
                UI = 2, Choice = 1, Action = 1 // WTD_UI_NONE, WTD_CHOICE_FILE, WTD_STATEACTION_VERIFY
            };
            try
            {
                file.Path = Marshal.StringToCoTaskMemUni(path);
                data.File = Marshal.AllocCoTaskMem((int)file.Size);
                Marshal.StructureToPtr(file, data.File, false);
                if (WinVerifyTrust(new IntPtr(-1), ref action, ref data) != 0 || data.State == IntPtr.Zero)
                    return false;
                // Read the verified signer, not a separate certificate embedded in the download.
                IntPtr provider = WTHelperProvDataFromStateData(data.State);
                if (provider == IntPtr.Zero) return false;
                IntPtr signer = WTHelperGetProvSignerFromChain(provider, 0, false, 0);
                if (signer == IntPtr.Zero) return false;
                IntPtr certificate = WTHelperGetProvCertFromChain(signer, 0);
                if (certificate == IntPtr.Zero) return false;
                // CRYPT_PROVIDER_CERT begins with a DWORD followed by an aligned PCCERT_CONTEXT.
                IntPtr context = Marshal.ReadIntPtr(certificate, IntPtr.Size);
                if (context == IntPtr.Zero) return false;
                using (var cert = new X509Certificate2(context))
                {
                    string publisher = cert.GetNameInfo(X509NameType.SimpleName, false);
                    if (publisher != "Microsoft Corporation" && !(desktop && publisher == ".NET")) return false;
                    if (!cert.Subject.Contains(", O=Microsoft Corporation,") ||
                        !cert.Issuer.Contains(", O=Microsoft Corporation,")) return false;
                }
                var version = FileVersionInfo.GetVersionInfo(path);
                string original = version.OriginalFilename ?? "";
                return desktop
                    ? original.StartsWith("windowsdesktop-runtime-9.0.", StringComparison.OrdinalIgnoreCase) &&
                      original.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase) &&
                      version.FileMajorPart == 9 && version.FileBuildPart >= 8
                    : original.Equals("VC_redist.x64.exe", StringComparison.OrdinalIgnoreCase) && version.FileMajorPart == 14;
            }
            finally
            {
                if (data.State != IntPtr.Zero)
                {
                    data.Action = 2; // WTD_STATEACTION_CLOSE
                    WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                }
                Marshal.FreeCoTaskMem(data.File);
                Marshal.FreeCoTaskMem(file.Path);
            }
        }
    }
}
