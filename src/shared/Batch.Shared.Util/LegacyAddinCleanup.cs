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

namespace Batch.Shared.Util;

public sealed class LegacyAddinCleanupResult
{
    public LegacyAddinCleanupResult(
        bool isPerMachineInstall,
        IReadOnlyList<string> removedPaths,
        IReadOnlyList<string> failedPaths)
    {
        IsPerMachineInstall = isPerMachineInstall;
        RemovedPaths = removedPaths ?? Array.Empty<string>();
        FailedPaths = failedPaths ?? Array.Empty<string>();
    }

    public bool IsPerMachineInstall { get; }
    public IReadOnlyList<string> RemovedPaths { get; }
    public IReadOnlyList<string> FailedPaths { get; }
    public bool CleanedAny => RemovedPaths.Count > 0;
    public bool HasFailures => FailedPaths.Count > 0;
}

public static class LegacyAddinCleanup
{
    public static LegacyAddinCleanupResult CleanupConflictingPerUserAddins(string appBaseDirectory = null)
    {
        var resolvedBaseDir = string.IsNullOrWhiteSpace(appBaseDirectory)
            ? AppDomain.CurrentDomain.BaseDirectory
            : appBaseDirectory;

        return CleanupConflictingPerUserAddins(
            resolvedBaseDir,
            PathUtil.GetProgramFilesFolderPath(),
            PathUtil.GetCommonAppDataFolderPath(),
            PathUtil.GetRoamingAppDataFolderPath()
        );
    }

    public static LegacyAddinCleanupResult CleanupConflictingPerUserAddins(
        string appBaseDirectory,
        string programFilesRoot,
        string commonAppDataRoot,
        string roamingAppDataRoot)
    {
        if (!IsRunningFromPerMachineInstall(appBaseDirectory, programFilesRoot))
            return new LegacyAddinCleanupResult(false, Array.Empty<string>(), Array.Empty<string>());

        var removed = new List<string>();
        var failed = new List<string>();

        foreach (RevitVersion.SupportedRevitVersion version in Enum.GetValues(typeof(RevitVersion.SupportedRevitVersion)))
        {
            var year = RevitVersion.GetVersionNumber(version);
            if (string.IsNullOrWhiteSpace(year))
                continue;

            var machineBaseRoot = version >= RevitVersion.SupportedRevitVersion.Revit2027
                ? programFilesRoot
                : commonAppDataRoot;

            if (string.IsNullOrWhiteSpace(machineBaseRoot) || string.IsNullOrWhiteSpace(roamingAppDataRoot))
                continue;

            var machineManifestPath = Path.Combine(
                machineBaseRoot,
                "Autodesk",
                "Revit",
                "Addins",
                year,
                RevitVersion.GetAddinName(version)
            );

            if (!File.Exists(machineManifestPath))
                continue;

            var userAddinsDir = Path.Combine(roamingAppDataRoot, "Autodesk", "Revit", "Addins", year);
            if (!Directory.Exists(userAddinsDir))
                continue;

            RemoveMatchingUserEntries(userAddinsDir, removed, failed);
        }

        return new LegacyAddinCleanupResult(true, removed, failed);
    }

    internal static bool IsRunningFromPerMachineInstall(string appBaseDirectory, string programFilesRoot)
    {
        if (string.IsNullOrWhiteSpace(appBaseDirectory) || string.IsNullOrWhiteSpace(programFilesRoot))
            return false;

        try
        {
            var normalizedAppDir = NormalizeDirectoryPrefix(appBaseDirectory);
            var normalizedProgramFiles = NormalizeDirectoryPrefix(programFilesRoot);
            return normalizedAppDir.StartsWith(normalizedProgramFiles, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string NormalizeDirectoryPrefix(string path)
    {
        return Path.GetFullPath(path)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
    }

    private static void RemoveMatchingUserEntries(string userAddinsDir, List<string> removed, List<string> failed)
    {
        IEnumerable<string> staleFiles;
        try
        {
            staleFiles = Directory.EnumerateFiles(userAddinsDir, "BatchRvt*", SearchOption.TopDirectoryOnly).ToList();
        }
        catch (Exception)
        {
            staleFiles = Enumerable.Empty<string>();
        }

        foreach (var filePath in staleFiles)
        {
            try
            {
                File.SetAttributes(filePath, FileAttributes.Normal);
                File.Delete(filePath);
                removed.Add(filePath);
            }
            catch (Exception)
            {
                failed.Add(filePath);
            }
        }

        IEnumerable<string> staleDirs;
        try
        {
            staleDirs = Directory.EnumerateDirectories(userAddinsDir, "BatchRvt*", SearchOption.TopDirectoryOnly).ToList();
        }
        catch (Exception)
        {
            staleDirs = Enumerable.Empty<string>();
        }

        foreach (var dirPath in staleDirs)
        {
            try
            {
                ClearReadOnlyAttributes(dirPath);
                Directory.Delete(dirPath, recursive: true);
                removed.Add(dirPath);
            }
            catch (Exception)
            {
                failed.Add(dirPath);
            }
        }
    }

    private static void ClearReadOnlyAttributes(string directoryPath)
    {
        foreach (var filePath in Directory.EnumerateFiles(directoryPath, "*", SearchOption.AllDirectories))
        {
            try
            {
                File.SetAttributes(filePath, FileAttributes.Normal);
            }
            catch (Exception)
            {
                // Best-effort attribute reset before deletion.
            }
        }
    }
}
