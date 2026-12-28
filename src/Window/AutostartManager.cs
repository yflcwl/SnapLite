using System;
using System.IO;
using Microsoft.Win32;

namespace SnapLite
{
    internal sealed class AutostartManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SnapLite";
        private readonly string _executablePath;

        public AutostartManager(string executablePath)
        {
            _executablePath = executablePath;
        }

        public bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    string value = key.GetValue(ValueName) as string;
                    return IsSameExecutable(value);
                }
            }
            catch
            {
                return false;
            }
        }

        public bool SetEnabled(bool enabled, out string error)
        {
            error = null;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null)
                    {
                        error = "无法打开开机启动项注册表";
                        return false;
                    }
                    if (enabled)
                    {
                        key.SetValue(ValueName, "\"" + _executablePath + "\"", RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        private bool IsSameExecutable(string registryValue)
        {
            if (string.IsNullOrEmpty(registryValue))
            {
                return false;
            }
            string value = registryValue.Trim();
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
            {
                value = value.Substring(1, value.Length - 2);
            }
            try
            {
                return string.Equals(Path.GetFullPath(value), Path.GetFullPath(_executablePath), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(value, _executablePath, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
