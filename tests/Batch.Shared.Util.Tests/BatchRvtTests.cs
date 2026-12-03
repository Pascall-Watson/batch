using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Batch.Shared.Util;
using Newtonsoft.Json.Linq;
using Xunit;


namespace Batch.Shared.Util.Tests
{
    public class BatchRvtTests
    {
        
        [Fact]
        public void ConstructCommandLineArguments_ShouldReturnArguments()
        {
            IEnumerable<KeyValuePair<string, string>> arguments = new List<KeyValuePair<string, string>>(){ new(
                "test1", "test2")};
            var result = BatchRvt.ConstructCommandLineArguments(arguments);
            Assert.Equal(string.Join(" ", "--" + "test1" + " " + "test2"), result);

        }

        [Theory]
        [InlineData(null)]
        public void ConstructCommandLineArguments_ShouldFail(List<KeyValuePair<string, string>> arguments)
        {
            Assert.Throws<ArgumentException>(() => BatchRvt.ConstructCommandLineArguments(arguments));
        }

        [Theory]
        [InlineData("16:30:13")]
        public void IsBatchRvtLine_ShouldReturnTrueOnCorrectLine(string line)
        {
            Assert.True(BatchRvt.IsBatchRvtLine(line));
        }
        
        [Theory]
        [InlineData("x:x:x")]
        [InlineData("")]
        
        public void IsBatchRvtLine_ShouldReturnFalseOnIncorrectLine(string line)
        {
            Assert.False(BatchRvt.IsBatchRvtLine(line));
        }
        [Theory]
        [InlineData(null)]
        public void IsBatchRvtLine_ShouldReturnExceptionOnNullArgument(string line)
        {
            Assert.Throws<ArgumentException>(() => BatchRvt.IsBatchRvtLine(line));
        }

        [Theory]
        [InlineData("2024")]
        [InlineData("2025")]
        [InlineData("2026")]
        [InlineData("2027")]
        public void IsSupportedRevitVersionNumber_ShouldReturnTrue_ForSupportedVersions(string revitVersionNumber)
        {
            Assert.True(RevitVersion.IsSupportedRevitVersionNumber(revitVersionNumber));
        }

        [Theory]
        [InlineData("2023")]
        [InlineData("2019")]
        [InlineData("2028")]
        [InlineData("foo")]
        public void IsSupportedRevitVersionNumber_ShouldReturnFalse_ForUnsupportedVersions(string revitVersionNumber)
        {
            Assert.False(RevitVersion.IsSupportedRevitVersionNumber(revitVersionNumber));
        }

        [Theory]
        [InlineData("2024", RevitVersion.SupportedRevitVersion.Revit2024)]
        [InlineData("2025", RevitVersion.SupportedRevitVersion.Revit2025)]
        [InlineData("2026", RevitVersion.SupportedRevitVersion.Revit2026)]
        [InlineData("2027", RevitVersion.SupportedRevitVersion.Revit2027)]
        public void GetSupportedRevitVersion_ShouldReturnExpectedEnum_ForSupportedVersions(
            string revitVersionNumber,
            RevitVersion.SupportedRevitVersion expectedVersion)
        {
            var actualVersion = RevitVersion.GetSupportedRevitVersion(revitVersionNumber);

            Assert.Equal(expectedVersion, actualVersion);
        }

        [Fact]
        public void SupportedRevitVersion_Enum_ShouldContainOnlyExpectedVersions()
        {
            var versionNames = Enum.GetNames(typeof(RevitVersion.SupportedRevitVersion));

            Assert.Equal(4, versionNames.Length);
            Assert.Equal(
                new[]
                {
                    nameof(RevitVersion.SupportedRevitVersion.Revit2024),
                    nameof(RevitVersion.SupportedRevitVersion.Revit2025),
                    nameof(RevitVersion.SupportedRevitVersion.Revit2026),
                    nameof(RevitVersion.SupportedRevitVersion.Revit2027)
                },
                versionNames.ToArray());
        }

        [Fact]
        public void LoadFromFile_ShouldRejectLegacyRevitVersionSetting()
        {
            var settingsFilePath = CreateTempSettingsFile(
                "{\"singleRevitTaskRevitVersion\":\"Revit2023\"}");

            try
            {
                var settings = new BatchRvtSettings();
                var loaded = settings.LoadFromFile(settingsFilePath);

                Assert.False(loaded);
                Assert.IsType<NotSupportedException>(settings.LastLoadException);
            }
            finally
            {
                File.Delete(settingsFilePath);
            }
        }

        [Fact]
        public void LoadFromFile_ShouldRejectInvalidRevitVersionSetting()
        {
            var settingsFilePath = CreateTempSettingsFile(
                "{\"singleRevitTaskRevitVersion\":\"NotARealVersion\"}");

            try
            {
                var settings = new BatchRvtSettings();
                var loaded = settings.LoadFromFile(settingsFilePath);

                Assert.False(loaded);
                Assert.IsType<FormatException>(settings.LastLoadException);
            }
            finally
            {
                File.Delete(settingsFilePath);
            }
        }

        [Fact]
        public void LoadFromFile_ShouldAcceptSupportedRevitVersionSetting()
        {
            var settingsFilePath = CreateTempSettingsFile(
                "{\"singleRevitTaskRevitVersion\":\"Revit2024\"}");

            try
            {
                var settings = new BatchRvtSettings();
                var loaded = settings.LoadFromFile(settingsFilePath);

                Assert.True(loaded);
                Assert.Null(settings.LastLoadException);
                Assert.Equal(
                    RevitVersion.SupportedRevitVersion.Revit2024,
                    settings.SingleRevitTaskRevitVersion.GetValue());
            }
            finally
            {
                File.Delete(settingsFilePath);
            }
        }

        [Fact]
        public void LoadFromFile_ShouldRejectUndefinedNumericRevitVersionSetting()
        {
            var settingsFilePath = CreateTempSettingsFile(
                "{\"singleRevitTaskRevitVersion\":\"2023\"}");

            try
            {
                var settings = new BatchRvtSettings();
                var loaded = settings.LoadFromFile(settingsFilePath);

                Assert.False(loaded);
                Assert.IsType<FormatException>(settings.LastLoadException);
            }
            finally
            {
                File.Delete(settingsFilePath);
            }
        }

        [Fact]
        public void LoadFromFile_ShouldRejectUndefinedNumericWorksetOptionSetting()
        {
            var settingsFilePath = CreateTempSettingsFile(
                "{\"worksetConfigurationOption\":\"99\"}");

            try
            {
                var settings = new BatchRvtSettings();
                var loaded = settings.LoadFromFile(settingsFilePath);

                Assert.False(loaded);
                Assert.IsType<FormatException>(settings.LastLoadException);
            }
            finally
            {
                File.Delete(settingsFilePath);
            }
        }

        [Fact]
        public void ResolveBatchRvtExecutableFilePath_ShouldPreferCliExecutableName()
        {
            var tempDirectoryPath = CreateTempDirectory();

            try
            {
                var legacyExecutablePath = Path.Combine(tempDirectoryPath, "BatchRvt.exe");
                var cliExecutablePath = Path.Combine(tempDirectoryPath, "Batch.App.Cli.exe");

                File.WriteAllText(legacyExecutablePath, string.Empty);
                File.WriteAllText(cliExecutablePath, string.Empty);

                var executablePath = ResolveBatchRvtExecutableFilePathForTest(tempDirectoryPath);

                Assert.Equal(cliExecutablePath, executablePath);
            }
            finally
            {
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void ResolveBatchRvtExecutableFilePath_ShouldFallbackToLegacyExecutableName()
        {
            var tempDirectoryPath = CreateTempDirectory();

            try
            {
                var legacyExecutablePath = Path.Combine(tempDirectoryPath, "BatchRvt.exe");

                File.WriteAllText(legacyExecutablePath, string.Empty);

                var executablePath = ResolveBatchRvtExecutableFilePathForTest(tempDirectoryPath);

                Assert.Equal(legacyExecutablePath, executablePath);
            }
            finally
            {
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void ResolveBatchRvtExecutableFilePath_ShouldThrowWhenNoExecutableExists()
        {
            var tempDirectoryPath = CreateTempDirectory();

            try
            {
                var exception = Assert.Throws<FileNotFoundException>(() =>
                    ResolveBatchRvtExecutableFilePathForTest(tempDirectoryPath));

                Assert.Contains("BatchRvt.exe", exception.Message);
                Assert.Contains("Batch.App.Cli.exe", exception.Message);
            }
            finally
            {
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void GetDataFolderPath_ShouldPointToLocalAppDataIpcFolder()
        {
            var expected = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Pascall-Watson",
                "Batch",
                "IPC");

            Assert.Equal(expected, BatchRvt.GetDataFolderPath());
        }

        [Fact]
        public void GetDefaultSettingsFilePath_ShouldPointToRoamingSettingsJson()
        {
            var expected = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Pascall-Watson",
                "Batch",
                "settings.json");

            Assert.Equal(expected, BatchRvtSettings.GetDefaultSettingsFilePath());
        }

        [Fact]
        public void GetTemporaryProjectFilePath_ShouldPointToLocalAppDataCache()
        {
            var expected = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Pascall-Watson",
                "Batch",
                "Cache",
                "TemporaryProject.2027.rvt");

            Assert.Equal(expected, PathUtil.GetTemporaryProjectFilePath("2027"));
        }

        [Fact]
        public void GetBatchRvtFolderPath_ShouldHonourPwBatchHomeOverride()
        {
            var tempDirectoryPath = CreateTempDirectory();
            var previousHome = Environment.GetEnvironmentVariable(PathUtil.EnvBatchHome);

            try
            {
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchHome, tempDirectoryPath);
                Assert.Equal(tempDirectoryPath, BatchRvt.GetBatchRvtFolderPath());
            }
            finally
            {
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchHome, previousHome);
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Theory]
        [InlineData(RevitVersion.SupportedRevitVersion.Revit2024, "Revit2024")]
        [InlineData(RevitVersion.SupportedRevitVersion.Revit2025, "Revit2025")]
        [InlineData(RevitVersion.SupportedRevitVersion.Revit2026, "Revit2026")]
        [InlineData(RevitVersion.SupportedRevitVersion.Revit2027, "Revit2027")]
        public void GetRevitLocalFolderPath_ShouldDefaultToLocalAppDataModelsFolder(
            RevitVersion.SupportedRevitVersion version,
            string expectedSubfolder)
        {
            var tempDirectoryPath = CreateTempDirectory();
            var missingConfigPath = Path.Combine(tempDirectoryPath, "missing-config.json");
            var previousConfig = Environment.GetEnvironmentVariable(PathUtil.EnvBatchConfig);

            try
            {
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchConfig, missingConfigPath);

                var expected = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Pascall-Watson",
                    "Batch",
                    "Models",
                    expectedSubfolder);

                Assert.Equal(expected, RevitVersion.GetRevitLocalFolderPath(version));
            }
            finally
            {
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchConfig, previousConfig);
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void GetRevitLocalFolderPath_ShouldHonourConfigJsonLocalModelsRoot()
        {
            var tempDirectoryPath = CreateTempDirectory();
            var configPath = Path.Combine(tempDirectoryPath, "config.json");
            var customModelsRoot = Path.Combine(tempDirectoryPath, "CustomModels");
            var previousConfig = Environment.GetEnvironmentVariable(PathUtil.EnvBatchConfig);

            try
            {
                var configJson = new JObject
                {
                    ["schemaVersion"] = "1.0",
                    ["localModelsRoot"] = customModelsRoot
                };
                File.WriteAllText(configPath, configJson.ToString());
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchConfig, configPath);

                Assert.Equal(
                    Path.Combine(customModelsRoot, "Revit2026"),
                    RevitVersion.GetRevitLocalFolderPath(RevitVersion.SupportedRevitVersion.Revit2026));
            }
            finally
            {
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchConfig, previousConfig);
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void LogFile_ShouldHonourPwBatchLogDirAndConfigOverrides()
        {
            var tempDirectoryPath = CreateTempDirectory();
            var configPath = Path.Combine(tempDirectoryPath, "config.json");
            var configLogDir = Path.Combine(tempDirectoryPath, "ConfigLogs");
            var envLogDir = Path.Combine(tempDirectoryPath, "EnvLogs");
            var previousConfig = Environment.GetEnvironmentVariable(PathUtil.EnvBatchConfig);
            var previousLogDir = Environment.GetEnvironmentVariable(PathUtil.EnvBatchLogDir);

            try
            {
                File.WriteAllText(
                    configPath,
                    new JObject
                    {
                        ["schemaVersion"] = "1.0",
                        ["logDir"] = configLogDir
                    }.ToString());

                Environment.SetEnvironmentVariable(PathUtil.EnvBatchConfig, configPath);
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchLogDir, null);
                Assert.Equal(configLogDir, LogFile.GetDefaultLogFolderPath());

                Environment.SetEnvironmentVariable(PathUtil.EnvBatchLogDir, envLogDir);
                Assert.Equal(envLogDir, LogFile.GetDefaultLogFolderPath());

                var logFile = new LogFile("BatchRvt_20261203_120000", null, includeUsernamePrefix: false);
                Assert.Equal(Path.Combine(envLogDir, "BatchRvt_20261203_120000.log"), logFile.GetLogFilePath());
            }
            finally
            {
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchConfig, previousConfig);
                Environment.SetEnvironmentVariable(PathUtil.EnvBatchLogDir, previousLogDir);
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void PruneOldLogs_ShouldEnforceAgeAndFileCountLimitsAndSkipLockedFiles()
        {
            var tempDirectoryPath = CreateTempDirectory();
            var nowUtc = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

            try
            {
                var oldLog = Path.Combine(tempDirectoryPath, "BatchRvt_old.log");
                File.WriteAllText(oldLog, "old");
                File.SetLastWriteTimeUtc(oldLog, nowUtc.AddDays(-31));

                var unrelatedFile = Path.Combine(tempDirectoryPath, "keep_me.log");
                File.WriteAllText(unrelatedFile, "keep");
                File.SetLastWriteTimeUtc(unrelatedFile, nowUtc.AddDays(-90));

                for (var i = 0; i < 105; i++)
                {
                    var recentLog = Path.Combine(tempDirectoryPath, $"BatchRvt_recent_{i:D3}.log");
                    File.WriteAllText(recentLog, "recent");
                    File.SetLastWriteTimeUtc(recentLog, nowUtc.AddMinutes(-i));
                }

                var lockedOldLog = Path.Combine(tempDirectoryPath, "BatchRvt_locked_old.log");
                File.WriteAllText(lockedOldLog, "locked");
                File.SetLastWriteTimeUtc(lockedOldLog, nowUtc.AddDays(-45));

                using (new FileStream(lockedOldLog, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var pruned = LogFile.PruneOldLogs(
                        tempDirectoryPath,
                        maxAgeDays: 30,
                        maxFileCount: 100,
                        utcNow: nowUtc);

                    Assert.Equal(6, pruned);
                }

                Assert.False(File.Exists(oldLog));
                Assert.True(File.Exists(unrelatedFile));
                Assert.True(File.Exists(lockedOldLog));
                Assert.Equal(101, Directory.GetFiles(tempDirectoryPath, "BatchRvt_*.log").Length);
            }
            finally
            {
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void BatchRvtSettings_MigrationShouldCopyOnceStampSchemaVersionAndPreserveLegacyFile()
        {
            var tempDirectoryPath = CreateTempDirectory();

            try
            {
                var legacyPath = Path.Combine(tempDirectoryPath, "Legacy", "BatchRvtGui.Settings.json");
                var targetPath = Path.Combine(tempDirectoryPath, "New", "settings.json");
                Directory.CreateDirectory(Path.GetDirectoryName(legacyPath));

                var legacyJson = new JObject
                {
                    ["singleRevitTaskRevitVersion"] = "Revit2026",
                    ["customFutureSetting"] = "keep-me"
                };
                File.WriteAllText(legacyPath, legacyJson.ToString());

                Assert.True(BatchRvtSettings.MigrateLegacySettingsIfNeeded(targetPath, new[] { legacyPath }));
                Assert.True(File.Exists(legacyPath));
                Assert.True(File.Exists(targetPath));

                var bytes = File.ReadAllBytes(targetPath);
                Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);

                var migratedObj = JObject.Parse(File.ReadAllText(targetPath, Encoding.UTF8));
                Assert.Equal("1.0", migratedObj["schemaVersion"]?.Value<string>());
                Assert.Equal("Revit2026", migratedObj["singleRevitTaskRevitVersion"]?.Value<string>());
                Assert.Equal("keep-me", migratedObj["customFutureSetting"]?.Value<string>());

                // Idempotent: second run must not overwrite target.
                File.WriteAllText(legacyPath, new JObject { ["singleRevitTaskRevitVersion"] = "Revit2024" }.ToString());
                Assert.False(BatchRvtSettings.MigrateLegacySettingsIfNeeded(targetPath, new[] { legacyPath }));
                var afterSecondRun = JObject.Parse(File.ReadAllText(targetPath, Encoding.UTF8));
                Assert.Equal("Revit2026", afterSecondRun["singleRevitTaskRevitVersion"]?.Value<string>());
            }
            finally
            {
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void BatchRvtSettings_SaveToFileShouldStampSchemaVersionAndPreserveUnknownKeys()
        {
            var tempDirectoryPath = CreateTempDirectory();

            try
            {
                var settingsPath = Path.Combine(tempDirectoryPath, "settings.json");
                File.WriteAllText(
                    settingsPath,
                    new JObject
                    {
                        ["singleRevitTaskRevitVersion"] = "Revit2025",
                        ["unrecognisedKey"] = "preserve-this"
                    }.ToString());

                var settings = new BatchRvtSettings();
                Assert.True(settings.LoadFromFile(settingsPath));
                settings.SingleRevitTaskRevitVersion.SetValue(RevitVersion.SupportedRevitVersion.Revit2027);
                Assert.True(settings.SaveToFile(settingsPath));

                var savedBytes = File.ReadAllBytes(settingsPath);
                Assert.False(savedBytes.Length >= 3 && savedBytes[0] == 0xEF && savedBytes[1] == 0xBB && savedBytes[2] == 0xBF);

                var saved = JObject.Parse(File.ReadAllText(settingsPath, Encoding.UTF8));
                Assert.Equal("1.0", saved["schemaVersion"]?.Value<string>());
                Assert.Equal("Revit2027", saved["singleRevitTaskRevitVersion"]?.Value<string>());
                Assert.Equal("preserve-this", saved["unrecognisedKey"]?.Value<string>());
            }
            finally
            {
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void BatchRvtSettings_SaveToDifferentExistingFileShouldPreserveImportedAndDestinationUnknownKeys()
        {
            var tempDirectoryPath = CreateTempDirectory();

            try
            {
                var importedPath = Path.Combine(tempDirectoryPath, "imported.json");
                var destinationPath = Path.Combine(tempDirectoryPath, "settings.json");

                File.WriteAllText(
                    importedPath,
                    new JObject
                    {
                        ["singleRevitTaskRevitVersion"] = "Revit2026",
                        ["importedUnknownKey"] = "from-import"
                    }.ToString());

                File.WriteAllText(
                    destinationPath,
                    new JObject
                    {
                        ["singleRevitTaskRevitVersion"] = "Revit2024",
                        ["destinationUnknownKey"] = "from-destination"
                    }.ToString());

                var settings = new BatchRvtSettings();
                Assert.True(settings.LoadFromFile(importedPath));
                settings.SingleRevitTaskRevitVersion.SetValue(RevitVersion.SupportedRevitVersion.Revit2027);
                Assert.True(settings.SaveToFile(destinationPath));

                var saved = JObject.Parse(File.ReadAllText(destinationPath, Encoding.UTF8));
                Assert.Equal("1.0", saved["schemaVersion"]?.Value<string>());
                Assert.Equal("Revit2027", saved["singleRevitTaskRevitVersion"]?.Value<string>());
                Assert.Equal("from-import", saved["importedUnknownKey"]?.Value<string>());
                Assert.Equal("from-destination", saved["destinationUnknownKey"]?.Value<string>());
            }
            finally
            {
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        [Fact]
        public void LegacyAddinCleanup_ShouldRemoveConflictingPerUserAddinsOnlyForPerMachineInstalls()
        {
            var tempDirectoryPath = CreateTempDirectory();

            try
            {
                var programFilesRoot = Path.Combine(tempDirectoryPath, "ProgramFiles");
                var commonAppDataRoot = Path.Combine(tempDirectoryPath, "ProgramData");
                var roamingAppDataRoot = Path.Combine(tempDirectoryPath, "AppDataRoaming");
                var perMachineAppDir = Path.Combine(programFilesRoot, "Pascall-Watson", "Batch");
                var devAppDir = Path.Combine(tempDirectoryPath, "DevCheckout", "bin");

                Directory.CreateDirectory(perMachineAppDir);
                Directory.CreateDirectory(devAppDir);

                // Machine-wide add-ins for 2024 (ProgramData) and 2027 (ProgramFiles); intentionally omit 2025.
                var machine2024Manifest = Path.Combine(commonAppDataRoot, "Autodesk", "Revit", "Addins", "2024", "BatchRvtAddin2024.addin");
                var machine2027Manifest = Path.Combine(programFilesRoot, "Autodesk", "Revit", "Addins", "2027", "BatchRvtAddin2027.addin");
                Directory.CreateDirectory(Path.GetDirectoryName(machine2024Manifest));
                Directory.CreateDirectory(Path.GetDirectoryName(machine2027Manifest));
                File.WriteAllText(machine2024Manifest, "<RevitAddIns/>");
                File.WriteAllText(machine2027Manifest, "<RevitAddIns/>");

                // Stale per-user add-ins in 2024, 2025, 2027 + unrelated add-in in 2024.
                var user2024Dir = Path.Combine(roamingAppDataRoot, "Autodesk", "Revit", "Addins", "2024");
                var user2025Dir = Path.Combine(roamingAppDataRoot, "Autodesk", "Revit", "Addins", "2025");
                var user2027Dir = Path.Combine(roamingAppDataRoot, "Autodesk", "Revit", "Addins", "2027");
                Directory.CreateDirectory(Path.Combine(user2024Dir, "BatchRvt"));
                Directory.CreateDirectory(Path.Combine(user2025Dir, "BatchRvt"));
                Directory.CreateDirectory(Path.Combine(user2027Dir, "BatchRvt"));
                File.WriteAllText(Path.Combine(user2024Dir, "BatchRvtAddin2024.addin"), "<RevitAddIns/>");
                File.WriteAllText(Path.Combine(user2024Dir, "OtherAddin.addin"), "<RevitAddIns/>");
                File.WriteAllText(Path.Combine(user2025Dir, "BatchRvtAddin2025.addin"), "<RevitAddIns/>");
                File.WriteAllText(Path.Combine(user2027Dir, "BatchRvtAddin2027.addin"), "<RevitAddIns/>");

                // Dev checkout must not touch per-user add-ins.
                var devResult = LegacyAddinCleanup.CleanupConflictingPerUserAddins(
                    devAppDir, programFilesRoot, commonAppDataRoot, roamingAppDataRoot);
                Assert.False(devResult.IsPerMachineInstall);
                Assert.False(devResult.CleanedAny);
                Assert.True(File.Exists(Path.Combine(user2024Dir, "BatchRvtAddin2024.addin")));

                // Per-machine install removes 2024 & 2027 stale per-user add-ins, preserves 2025 and unrelated add-ins.
                var machineResult = LegacyAddinCleanup.CleanupConflictingPerUserAddins(
                    perMachineAppDir, programFilesRoot, commonAppDataRoot, roamingAppDataRoot);
                Assert.True(machineResult.IsPerMachineInstall);
                Assert.True(machineResult.CleanedAny);
                Assert.False(machineResult.HasFailures);

                Assert.False(File.Exists(Path.Combine(user2024Dir, "BatchRvtAddin2024.addin")));
                Assert.False(Directory.Exists(Path.Combine(user2024Dir, "BatchRvt")));
                Assert.True(File.Exists(Path.Combine(user2024Dir, "OtherAddin.addin")));

                Assert.True(File.Exists(Path.Combine(user2025Dir, "BatchRvtAddin2025.addin")));
                Assert.True(Directory.Exists(Path.Combine(user2025Dir, "BatchRvt")));

                Assert.False(File.Exists(Path.Combine(user2027Dir, "BatchRvtAddin2027.addin")));
                Assert.False(Directory.Exists(Path.Combine(user2027Dir, "BatchRvt")));
            }
            finally
            {
                Directory.Delete(tempDirectoryPath, true);
            }
        }

        private static string CreateTempSettingsFile(string json)
        {
            var filePath = Path.GetTempFileName();
            File.WriteAllText(filePath, json);
            return filePath;
        }

        private static string CreateTempDirectory()
        {
            var directoryPath = Path.Combine(Path.GetTempPath(), "BatchRvtTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directoryPath);
            return directoryPath;
        }

        private static string ResolveBatchRvtExecutableFilePathForTest(string baseDirectory)
        {
            var method = typeof(BatchRvt).GetMethod(
                "ResolveBatchRvtExecutableFilePath",
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static
            );

            Assert.NotNull(method);

            try
            {
                return (string)method.Invoke(null, new object[] { baseDirectory });
            }
catch (TargetInvocationException ex) when (ex.InnerException != null)
{
    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
    throw;
}
        }
    }
}