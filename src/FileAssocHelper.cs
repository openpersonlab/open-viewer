using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace OpenViewer
{
    /// <summary>
    /// Windows 10/11 [기본 앱] 목록에 열린뷰어를 정식 등록·해제하고 설정 화면을 엽니다.
    /// </summary>
    public static class FileAssocHelper
    {
        private const string ProgId = "OpenViewer.Image";
        private const string FriendlyName = "열린뷰어";
        private const string AppDescription = "광고 없이 빠르게 열어 보고 정리하는 초경량 이미지 뷰어";
        private const string RegisteredAppName = "OpenViewer";
        private const string CapabilitiesRelPath = @"Software\OpenPersonLab\OpenViewer\Capabilities";

        public static readonly string[] Extensions = new string[]
        {
            ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".webp", ".heic", ".heif"
        };

        public static bool IsRegistered()
        {
            try
            {
                using (RegistryKey cmdKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ProgId + @"\shell\open\command", false))
                using (RegistryKey regKey = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", false))
                {
                    if (cmdKey == null || regKey == null) return false;
                    string cmd = cmdKey.GetValue(null) as string;
                    string cap = regKey.GetValue(RegisteredAppName) as string;
                    return !string.IsNullOrEmpty(cmd) && !string.IsNullOrEmpty(cap);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 이미 기본 뷰어로 등록된 상태에서 실행 파일 경로가 바뀌었을 때 현재 경로로 자동 갱신합니다.
        /// </summary>
        public static bool RefreshRegisteredPathIfNeeded(string exePath)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return false;
                if (!IsRegistered()) return false;

                string expectedCmd = string.Format("\"{0}\" \"%1\"", Path.GetFullPath(exePath));
                using (RegistryKey cmdKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ProgId + @"\shell\open\command", false))
                {
                    string currentCmd = (cmdKey != null) ? (cmdKey.GetValue(null) as string) : null;
                    if (string.Equals(currentCmd, expectedCmd, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                Register(exePath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void Register(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                throw new FileNotFoundException("실행 파일을 찾을 수 없습니다.", exePath);

            string fullExe = Path.GetFullPath(exePath);
            string exeName = Path.GetFileName(fullExe);
            string openCmd = string.Format("\"{0}\" \"%1\"", fullExe);

            // 1. ProgID 등록
            using (RegistryKey progKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId))
            {
                progKey.SetValue(null, "열린뷰어 이미지");
                progKey.SetValue("FriendlyTypeName", "열린뷰어 이미지");
            }
            using (RegistryKey iconKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId + @"\DefaultIcon"))
            {
                iconKey.SetValue(null, string.Format("\"{0}\",0", fullExe));
            }
            using (RegistryKey cmdKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId + @"\shell\open\command"))
            {
                cmdKey.SetValue(null, openCmd);
            }

            // 2. Applications 등록
            string appKeyPath = @"Software\Classes\Applications\" + exeName;
            using (RegistryKey appKey = Registry.CurrentUser.CreateSubKey(appKeyPath))
            {
                appKey.SetValue("FriendlyAppName", FriendlyName);
            }
            using (RegistryKey appCmd = Registry.CurrentUser.CreateSubKey(appKeyPath + @"\shell\open\command"))
            {
                appCmd.SetValue(null, openCmd);
            }
            using (RegistryKey supKey = Registry.CurrentUser.CreateSubKey(appKeyPath + @"\SupportedTypes"))
            {
                for (int i = 0; i < Extensions.Length; i++)
                {
                    supKey.SetValue(Extensions[i], string.Empty);
                }
            }

            // 3. 확장자별 OpenWithProgids 등록
            for (int i = 0; i < Extensions.Length; i++)
            {
                string extPath = @"Software\Classes\" + Extensions[i] + @"\OpenWithProgids";
                using (RegistryKey extKey = Registry.CurrentUser.CreateSubKey(extPath))
                {
                    extKey.SetValue(ProgId, new byte[0], RegistryValueKind.None);
                }
            }

            // 4. Windows 10/11 [기본 앱] 목록 정식 노출용 Capabilities + RegisteredApplications 등록
            using (RegistryKey capKey = Registry.CurrentUser.CreateSubKey(CapabilitiesRelPath))
            {
                capKey.SetValue("ApplicationName", FriendlyName);
                capKey.SetValue("ApplicationDescription", AppDescription);
            }
            using (RegistryKey faKey = Registry.CurrentUser.CreateSubKey(CapabilitiesRelPath + @"\FileAssociations"))
            {
                for (int i = 0; i < Extensions.Length; i++)
                {
                    faKey.SetValue(Extensions[i], ProgId);
                }
            }
            using (RegistryKey regApps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            {
                regApps.SetValue(RegisteredAppName, CapabilitiesRelPath);
            }

            NativeMethods.NotifyFileAssociationChanged();
        }

        public static void Unregister(string exePath)
        {
            try
            {
                using (RegistryKey regApps = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
                {
                    if (regApps != null) regApps.DeleteValue(RegisteredAppName, false);
                }
            }
            catch
            {
            }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\OpenPersonLab\OpenViewer", false);
            }
            catch
            {
            }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + ProgId, false);
            }
            catch
            {
            }

            if (!string.IsNullOrEmpty(exePath))
            {
                string exeName = Path.GetFileName(exePath);
                if (!string.IsNullOrEmpty(exeName))
                {
                    try
                    {
                        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Applications\" + exeName, false);
                    }
                    catch
                    {
                    }
                }
            }

            for (int i = 0; i < Extensions.Length; i++)
            {
                try
                {
                    using (RegistryKey extKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + Extensions[i] + @"\OpenWithProgids", true))
                    {
                        if (extKey != null)
                        {
                            extKey.DeleteValue(ProgId, false);
                        }
                    }
                }
                catch
                {
                }
            }

            NativeMethods.NotifyFileAssociationChanged();
        }

        public static bool OpenWindowsDefaultAppsSettings()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("ms-settings:defaultapps");
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
