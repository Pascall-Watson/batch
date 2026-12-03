//
// Revit Batch Processor
//
// Copyright (c) 2020  Daniel Rumery, BVN
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
//

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Batch.Shared.ScriptHost;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using ScriptingHosting = Microsoft.Scripting.Hosting;
using IronPythonHosting = IronPython.Hosting;

namespace Batch.Shared.Util;

public static class PathUtil
{
    public const string VendorFolderName = "Pascall-Watson";
    public const string ToolFolderName = "Batch";
    public const string SchemaVersion = "1.0";

    public const string EnvBatchHome = "PW_BATCH_HOME";
    public const string EnvBatchConfig = "PW_BATCH_CONFIG";
    public const string EnvBatchLogDir = "PW_BATCH_LOG_DIR";

    private const string MachineRegistryKeyPath = @"SOFTWARE\Pascall-Watson\Batch";
    private const string MachineConfigFileName = "config.json";
    private const string RoamingSettingsFileName = "settings.json";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static ScriptingHosting.ScriptEngine _engine;
    private static ScriptingHosting.ScriptScope _pathUtilModuleScope;
    private static ScriptingHosting.ScriptScope _revitFileListModuleScope;
    private static ScriptingHosting.ScriptScope _revitFileVersionModuleScope;
    private static dynamic _pythonFunctionExpandedFullNetworkPath;
    private static dynamic _pythonFunctionRevitFileInfo;
    private static dynamic _pythonFunctionGetRevitVersionNumberTextFromRevitVersionText;

    public static bool FileExists(string filePath)
    {
        return File.Exists(filePath);
    }

    public static bool DirectoryExists(string folderPath)
    {
        return Directory.Exists(folderPath);
    }

    public static string GetFullPath(string path)
    {
        return Path.GetFullPath(path);
    }

    public static string GetLocalAppDataFolderPath()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    }

    public static string GetRoamingAppDataFolderPath()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    }

    public static string GetCommonAppDataFolderPath()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    }

    public static string GetProgramFilesFolderPath()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    }

    public static string GetBatchInstallFolderPath()
    {
        var envHome = GetNonEmptyEnvVar(EnvBatchHome);
        if (!string.IsNullOrWhiteSpace(envHome))
            return envHome;

        var registryInstallPath = TryReadMachineRegistryString("InstallPath");
        if (!string.IsNullOrWhiteSpace(registryInstallPath))
            return registryInstallPath;

        return Path.Combine(GetProgramFilesFolderPath(), VendorFolderName, ToolFolderName);
    }

    public static string GetBatchProgramDataFolderPath()
    {
        return Path.Combine(GetCommonAppDataFolderPath(), VendorFolderName, ToolFolderName);
    }

    public static string GetMachineConfigFilePath()
    {
        var envConfig = GetNonEmptyEnvVar(EnvBatchConfig);
        if (!string.IsNullOrWhiteSpace(envConfig))
            return envConfig;

        return Path.Combine(GetBatchProgramDataFolderPath(), MachineConfigFileName);
    }

    public static string GetBatchRoamingFolderPath()
    {
        return Path.Combine(GetRoamingAppDataFolderPath(), VendorFolderName, ToolFolderName);
    }

    public static string GetBatchSettingsFilePath()
    {
        return Path.Combine(GetBatchRoamingFolderPath(), RoamingSettingsFileName);
    }

    public static string GetBatchLocalFolderPath()
    {
        return Path.Combine(GetLocalAppDataFolderPath(), VendorFolderName, ToolFolderName);
    }

    public static string GetBatchLogsFolderPath()
    {
        var envLogDir = GetNonEmptyEnvVar(EnvBatchLogDir);
        if (!string.IsNullOrWhiteSpace(envLogDir))
            return envLogDir;

        var configuredLogDir = GetMachineConfigString("logDir") ?? GetMachineConfigString("logsFolderPath");
        if (!string.IsNullOrWhiteSpace(configuredLogDir))
            return configuredLogDir;

        return Path.Combine(GetBatchLocalFolderPath(), "Logs");
    }

    public static string GetBatchCacheFolderPath()
    {
        return Path.Combine(GetBatchLocalFolderPath(), "Cache");
    }

    public static string GetBatchIpcFolderPath()
    {
        return Path.Combine(GetBatchLocalFolderPath(), "IPC");
    }

    public static string GetBatchModelsRootFolderPath()
    {
        var configuredRoot = GetMachineConfigString("localModelsRoot");
        if (!string.IsNullOrWhiteSpace(configuredRoot))
            return configuredRoot;

        return Path.Combine(GetBatchLocalFolderPath(), "Models");
    }

    public static string GetBatchTempFolderPath()
    {
        return Path.Combine(Path.GetTempPath(), VendorFolderName, ToolFolderName);
    }

    public static string GetTemporaryProjectFilePath(string revitVersionNumber)
    {
        return Path.Combine(
            GetBatchCacheFolderPath(),
            "TemporaryProject." + revitVersionNumber + ".rvt"
        );
    }

    public static JObject TryReadMachineConfig()
    {
        return TryReadJsonObjectFile(GetMachineConfigFilePath());
    }

    public static string GetMachineConfigString(string propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
            return null;

        var config = TryReadMachineConfig();
        if (config == null)
            return null;

        var token = config[propertyName]
                    ?? config.Properties()
                        .FirstOrDefault(p => string.Equals(p.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                        ?.Value;

        var rawValue = token?.Type == JTokenType.String ? token.Value<string>() : null;
        if (string.IsNullOrWhiteSpace(rawValue))
            return null;

        return Environment.ExpandEnvironmentVariables(rawValue.Trim());
    }

    internal static JObject TryReadJsonObjectFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        try
        {
            var text = File.ReadAllText(filePath, Encoding.UTF8);
            return JsonUtil.DeserializeFromJson(text);
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static void WriteAllTextAtomicUtf8NoBom(string filePath, string content)
    {
        var fullPath = Path.GetFullPath(filePath);
        var directoryPath = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directoryPath))
            Directory.CreateDirectory(directoryPath);

        var tempFilePath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tempFilePath, content, Utf8NoBom);
            if (File.Exists(fullPath))
                File.Replace(tempFilePath, fullPath, destinationBackupFileName: null);
            else
                File.Move(tempFilePath, fullPath);
        }
        catch
        {
            try
            {
                if (File.Exists(tempFilePath))
                    File.Delete(tempFilePath);
            }
            catch
            {
                // Best-effort cleanup of temp file.
            }

            throw;
        }
    }

    internal static string GetNonEmptyEnvVar(string variableName)
    {
        var value = Environment.GetEnvironmentVariable(variableName);
        return string.IsNullOrWhiteSpace(value)
            ? null
            : Environment.ExpandEnvironmentVariables(value.Trim());
    }

    internal static string TryReadMachineRegistryString(string valueName)
    {
#if NET5_0_OR_GREATER
        if (!OperatingSystem.IsWindows())
            return null;
#endif
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(MachineRegistryKeyPath);
            var value = key?.GetValue(valueName) as string;
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static string GetExistingFileDirectoryPath(string existingFilePath)
    {
        return File.Exists(existingFilePath) ? Path.GetDirectoryName(existingFilePath) : null;
    }

    public static bool HasExtension(string filePath, string extension)
    {
        return string.Equals(Path.GetExtension(filePath), extension, StringComparison.CurrentCultureIgnoreCase);
    }

    private static T IgnoringPathExceptions<T>(Func<T> func)
    {
        var result = default(T);

        try
        {
            result = func();
        }
        catch (UnauthorizedAccessException)
        {
            // Do nothing.
        }
        catch (PathTooLongException)
        {
            // Do nothing.
        }
        catch (IOException)
        {
            // Do nothing.
        }

        return result;
    }

    public static IEnumerable<string> SafeEnumerateFiles(string root, string pattern, SearchOption searchOption)
    {
        // NOTE: DirectoryInfo can throw path-related exceptions, hence the use of IgnoringPathExceptions here.
        return IgnoringPathExceptions(
            () => SafeEnumerateFiles(new DirectoryInfo(root), pattern, searchOption)) ?? Enumerable.Empty<string>();
    }

    // See https://stackoverflow.com/questions/13130052/directoryinfo-enumeratefiles-causes-unauthorizedaccessexception-and-other
    private static IEnumerable<string> SafeEnumerateFiles(DirectoryInfo root, string pattern,
        SearchOption searchOption)
    {
        if (root is not { Exists: true }) yield break;
        var topLevelFilePaths = IgnoringPathExceptions(
            () =>
            {
                return root
                    .EnumerateFiles(pattern, SearchOption.TopDirectoryOnly)
                    .Select(fileInfo => fileInfo.FullName)
                    .ToList(); // Ensures these are fully enumerate here so any exceptions are caught.
            }
        );

        foreach (var filePath in topLevelFilePaths ?? Enumerable.Empty<string>()) yield return filePath;

        if (searchOption != SearchOption.AllDirectories) yield break;
        {
            var subFolderFilePaths = IgnoringPathExceptions(
                () =>
                {
                    var topLevelFolderPaths = root
                        .EnumerateDirectories("*", SearchOption.TopDirectoryOnly)
                        .ToList(); // Ensures these are fully enumerate here so any exceptions are caught.

                    return topLevelFolderPaths.SelectMany(dir =>
                        SafeEnumerateFiles(dir, pattern, searchOption));
                }
            );

            foreach (var filePath in subFolderFilePaths ?? Enumerable.Empty<string>()) yield return filePath;
        }
    }

    public static IEnumerable<string> SafeEnumerateFolders(string root, string pattern, SearchOption searchOption)
    {
        // NOTE: DirectoryInfo can throw path-related exceptions, hence the use of IgnoringPathExceptions here.
        return IgnoringPathExceptions(
            () => SafeEnumerateFolders(new DirectoryInfo(root), pattern, searchOption)) ?? Enumerable.Empty<string>();
    }

    // See https://stackoverflow.com/questions/13130052/directoryinfo-enumeratefiles-causes-unauthorizedaccessexception-and-other
    private static IEnumerable<string> SafeEnumerateFolders(DirectoryInfo root, string pattern,
        SearchOption searchOption)
    {
        if (root is not { Exists: true }) yield break;
        var topLevelFolderPaths = IgnoringPathExceptions(
            () =>
            {
                return root
                    .EnumerateDirectories(pattern, SearchOption.TopDirectoryOnly)
                    .Select(folderInfo => folderInfo.FullName)
                    .ToList(); // Ensures these are fully enumerate here so any exceptions are caught.
            }
        );

        foreach (var folderPath in topLevelFolderPaths ?? Enumerable.Empty<string>()) yield return folderPath;

        if (searchOption != SearchOption.AllDirectories) yield break;
        {
            var subFolderFolderPaths = IgnoringPathExceptions(
                () =>
                {
                    var subFolderPaths = root
                        .EnumerateDirectories("*", SearchOption.TopDirectoryOnly)
                        .ToList(); // Ensures these are fully enumerate here so any exceptions are caught.

                    return subFolderPaths.SelectMany(dir => SafeEnumerateFolders(dir, pattern, searchOption));
                }
            );

            foreach (var folderPath in subFolderFolderPaths ?? Enumerable.Empty<string>())
                yield return folderPath;
        }
    }

    private static void InitPythonFunctions()
    {
        var needToAddSearchPath = _engine == null;

        _engine = _engine ?? ScriptUtil.CreatePythonEngine();

        if (needToAddSearchPath)
        {
            var scriptsFolderPath = BatchRvt.GetBatchRvtScriptsFolderPath();

            ScriptUtil.AddSearchPaths(_engine, new[] { scriptsFolderPath });
        }

        _pathUtilModuleScope = _pathUtilModuleScope ?? IronPythonHosting.Python.ImportModule(_engine, "path_util");
        _pythonFunctionExpandedFullNetworkPath = _pythonFunctionExpandedFullNetworkPath ??
                                                  _pathUtilModuleScope.GetVariable("ExpandedFullNetworkPath");

        _revitFileListModuleScope = _revitFileListModuleScope ??
                                   IronPythonHosting.Python.ImportModule(_engine, "revit_file_list");
        _pythonFunctionRevitFileInfo =
            _pythonFunctionRevitFileInfo ?? _revitFileListModuleScope.GetVariable("RevitFileInfo");

        _revitFileVersionModuleScope = _revitFileVersionModuleScope ??
                                      IronPythonHosting.Python.ImportModule(_engine, "revit_file_version");
        _pythonFunctionGetRevitVersionNumberTextFromRevitVersionText =
            _pythonFunctionGetRevitVersionNumberTextFromRevitVersionText ??
            _revitFileVersionModuleScope.GetVariable("GetRevitVersionNumberTextFromRevitVersionText");
    }

    private static string ExpandedFullNetworkPath(string fullPath)
    {
        return _pythonFunctionExpandedFullNetworkPath(fullPath) as string ?? string.Empty;
    }

    public static IEnumerable<string> EnumerateExpandedFullNetworkPaths(IEnumerable<string> fullPaths)
    {
        InitPythonFunctions();

        return fullPaths.Select(ExpandedFullNetworkPath);
    }

    private static string[] GetRevitVersionTexts(string fullPath)
    {
        var revitVersionText = _pythonFunctionRevitFileInfo(fullPath).TryGetRevitVersionText() as string ??
                               string.Empty;
        var revitVersionNumberText =
            _pythonFunctionGetRevitVersionNumberTextFromRevitVersionText(revitVersionText) as string ??
            string.Empty;

        return new[] { revitVersionNumberText, revitVersionText };
    }

    public static IEnumerable<string[]> EnumerateRevitVersionTexts(IEnumerable<string> fullPaths)
    {
        InitPythonFunctions();

        return fullPaths.Select(GetRevitVersionTexts);
    }
}