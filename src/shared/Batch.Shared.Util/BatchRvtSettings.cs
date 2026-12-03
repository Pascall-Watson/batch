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
using System.Text;
using Newtonsoft.Json.Linq;

namespace Batch.Shared.Util;

public class BatchRvtSettings : IPersistent
{
    public const string SETTINGS_FILE_EXTENSION = ".json";
    public const string SETTINGS_FILE_FILTER = "BatchRvt Settings files (*.json)|*.json";
    public const string SETTINGS_SCHEMA_VERSION = PathUtil.SchemaVersion;
    private const string LEGACY_BATCHRVTGUI_SETTINGS_FILENAME = "BatchRvtGui.Settings" + SETTINGS_FILE_EXTENSION;
    public const string BATCHRVT_SETTINGS_FILENAME = "BatchRvt.Settings" + SETTINGS_FILE_EXTENSION;

    private JObject _loadedJObject;
    public readonly BooleanSetting AuditOnOpening = new("auditOnOpening");

    public readonly EnumSetting<RevitVersion.SupportedRevitVersion> BatchRevitTaskRevitVersion =
        new("batchRevitTaskRevitVersion");

    // Central File Processing settings
    public readonly EnumSetting<BatchRvt.CentralFileOpenOption> CentralFileOpenOption = new("centralFileOpenOption");

    public readonly StringSetting DataExportFolderPath = new("dataExportFolderPath");
    public readonly BooleanSetting DeleteLocalAfter = new("deleteLocalAfter");
    public readonly BooleanSetting DiscardWorksetsOnDetach = new("discardWorksetsOnDetach");

    // Data Export settings
    public readonly BooleanSetting EnableDataExport = new("enableDataExport");

    // Post-processing Script settings
    public readonly BooleanSetting ExecutePostProcessingScript = new("executePostProcessingScript");

    // Pre-processing Script settings
    public readonly BooleanSetting ExecutePreProcessingScript = new("executePreProcessingScript");

    public readonly BooleanSetting IfNotAvailableUseMinimumAvailableRevitVersion =
        new("ifNotAvailableUseMinimumAvailableRevitVersion");

    public readonly BooleanSetting OpenInUI = new("openInUI");

    public readonly PersistentSettings persistentSettings;
    public readonly StringSetting PostProcessingScriptFilePath = new("PostProcessingScriptFilePath");
    public readonly StringSetting PreProcessingScriptFilePath = new("preProcessingScriptFilePath");
    public readonly IntegerSetting ProcessingTimeOutInMinutes = new("processingTimeOutInMinutes");

    // Revit File List settings
    public readonly StringSetting RevitFileListFilePath = new("revitFileListFilePath");

    // Batch Revit File Processing settings
    public readonly EnumSetting<BatchRvt.RevitFileProcessingOption> RevitFileProcessingOption =
        new("revitFileProcessingOption");

    // Revit Processing settings
    public readonly EnumSetting<BatchRvt.RevitProcessingOption> RevitProcessingOption = new("revitProcessingOption");

    // Revit Session settings
    public readonly EnumSetting<BatchRvt.RevitSessionOption> RevitSessionOption = new("revitSessionOption");

    // UI settings
    public readonly BooleanSetting ShowAdvancedSettings = new("showAdvancedSettings");

    public Exception LastLoadException { get; private set; }

    public readonly BooleanSetting ShowMessageBoxOnTaskScriptError = new("showMessageBoxOnTaskScriptError");

    public readonly BooleanSetting ShowRevitProcessErrorMessages = new("showRevitProcessErrorMessages");

    // Single Revit Task Processing settings
    public readonly EnumSetting<RevitVersion.SupportedRevitVersion> SingleRevitTaskRevitVersion =
        new("singleRevitTaskRevitVersion");

    // General Task Script settings
    public readonly StringSetting TaskScriptFilePath = new("taskScriptFilePath");

    public readonly EnumSetting<BatchRvt.WorksetConfigurationOption> WorksetConfigurationOption =
        new("worksetConfigurationOption");

    public BatchRvtSettings()
    {
        persistentSettings = new PersistentSettings(
            new IPersistent[]
            {
                TaskScriptFilePath,
                ShowMessageBoxOnTaskScriptError,
                ProcessingTimeOutInMinutes,
                ShowRevitProcessErrorMessages,
                RevitFileListFilePath,
                EnableDataExport,
                DataExportFolderPath,
                ExecutePreProcessingScript,
                PreProcessingScriptFilePath,
                ExecutePostProcessingScript,
                PostProcessingScriptFilePath,
                CentralFileOpenOption,
                DeleteLocalAfter,
                DiscardWorksetsOnDetach,
                WorksetConfigurationOption,
                RevitSessionOption,
                RevitProcessingOption,
                SingleRevitTaskRevitVersion,
                RevitFileProcessingOption,
                IfNotAvailableUseMinimumAvailableRevitVersion,
                BatchRevitTaskRevitVersion,
                OpenInUI,
                AuditOnOpening,
                ShowAdvancedSettings
            }
        );
    }

    public void Load(JObject jobject)
    {
        _loadedJObject = jobject != null ? (JObject)jobject.DeepClone() : null;
        persistentSettings.Load(jobject);
    }

    public void Store(JObject jobject)
    {
        jobject["schemaVersion"] = SETTINGS_SCHEMA_VERSION;
        persistentSettings.Store(jobject);
    }


    public bool LoadFromFile(string filePath = null)
    {
        LastLoadException = null;

        if (string.IsNullOrWhiteSpace(filePath))
        {
            filePath = GetDefaultSettingsFilePath();
            EnsureDefaultSettingsMigrated();
        }

        if (!File.Exists(filePath)) return false;
        try
        {
            var text = File.ReadAllText(filePath, Encoding.UTF8);
            var jobject = JsonUtil.DeserializeFromJson(text);
            if (jobject == null) return false;
            Load(jobject);
            return true;
        }
        catch (Exception ex)
        {
            LastLoadException = ex;
            return false;
        }

    }

    public bool SaveToFile(string filePath = null)
    {
        var success = false;

        filePath = string.IsNullOrWhiteSpace(filePath) ? GetDefaultSettingsFilePath() : filePath;

        try
        {
            var jobject = PathUtil.TryReadJsonObjectFile(filePath) ?? new JObject();
            if (_loadedJObject != null)
            {
                foreach (var property in _loadedJObject.Properties())
                    jobject[property.Name] = property.Value.DeepClone();
            }

            Store(jobject);
            var settingsText = JsonUtil.SerializeToJson(jobject, true);
            PathUtil.WriteAllTextAtomicUtf8NoBom(filePath, settingsText);
            _loadedJObject = (JObject)jobject.DeepClone();

            success = true;
        }
        catch (Exception)
        {
            success = false;
        }

        return success;
    }


    public static BatchRvtSettings Create(
        string taskScriptFilePath,
        string revitFileListFilePath,
        BatchRvt.RevitProcessingOption revitProcessingOption,
        BatchRvt.CentralFileOpenOption centralFileOpenOption,
        bool deleteLocalAfter,
        bool discardWorksetsOnDetach,
        BatchRvt.RevitSessionOption revitSessionOption,
        BatchRvt.RevitFileProcessingOption revitFileVersionOption,
        RevitVersion.SupportedRevitVersion taskRevitVersion,
        int fileProcessingTimeOutInMinutes,
        bool fallbackToMinimumAvailableRevitVersion
    )
    {
        var batchRvtSettings = new BatchRvtSettings();

        // General Task Script settings
        batchRvtSettings.TaskScriptFilePath.SetValue(taskScriptFilePath);
        batchRvtSettings.ProcessingTimeOutInMinutes.SetValue(fileProcessingTimeOutInMinutes);

        // Revit Processing settings
        batchRvtSettings.RevitProcessingOption.SetValue(revitProcessingOption);

        // Revit File List settings
        batchRvtSettings.RevitFileListFilePath.SetValue(revitFileListFilePath);

        // Central File Processing settings
        batchRvtSettings.CentralFileOpenOption.SetValue(centralFileOpenOption);
        batchRvtSettings.DeleteLocalAfter.SetValue(deleteLocalAfter);
        batchRvtSettings.DiscardWorksetsOnDetach.SetValue(discardWorksetsOnDetach);

        // Revit Session settings
        batchRvtSettings.RevitSessionOption.SetValue(revitSessionOption);

        // Single Revit Task Processing settings
        batchRvtSettings.SingleRevitTaskRevitVersion.SetValue(taskRevitVersion);

        // Batch Revit File Processing settings
        batchRvtSettings.RevitFileProcessingOption.SetValue(revitFileVersionOption);
        batchRvtSettings.IfNotAvailableUseMinimumAvailableRevitVersion.SetValue(
            fallbackToMinimumAvailableRevitVersion);
        batchRvtSettings.BatchRevitTaskRevitVersion.SetValue(taskRevitVersion);
        batchRvtSettings.AuditOnOpening.SetValue(false); // TODO: implement this option for this function?

        return batchRvtSettings;
    }

    public static string GetDefaultSettingsFilePath()
    {
        return PathUtil.GetBatchSettingsFilePath();
    }

    public static bool EnsureDefaultSettingsMigrated()
    {
        var targetSettingsPath = GetDefaultSettingsFilePath();
        var legacyCandidates = new[]
        {
            Path.Combine(PathUtil.GetRoamingAppDataFolderPath(), "BatchRvt", LEGACY_BATCHRVTGUI_SETTINGS_FILENAME),
            Path.Combine(PathUtil.GetLocalAppDataFolderPath(), "BatchRvt", LEGACY_BATCHRVTGUI_SETTINGS_FILENAME)
        };

        return MigrateLegacySettingsIfNeeded(targetSettingsPath, legacyCandidates);
    }

    public static bool MigrateLegacySettingsIfNeeded(
        string targetSettingsFilePath,
        IEnumerable<string> legacyCandidatePaths)
    {
        if (string.IsNullOrWhiteSpace(targetSettingsFilePath) || File.Exists(targetSettingsFilePath))
            return false;

        if (legacyCandidatePaths == null)
            return false;

        foreach (var candidatePath in legacyCandidatePaths)
        {
            if (string.IsNullOrWhiteSpace(candidatePath) || !File.Exists(candidatePath))
                continue;

            var legacyObject = PathUtil.TryReadJsonObjectFile(candidatePath);
            if (legacyObject == null)
                continue;

            var migrated = new JObject { ["schemaVersion"] = SETTINGS_SCHEMA_VERSION };
            foreach (var property in legacyObject.Properties())
            {
                if (string.Equals(property.Name, "schemaVersion", StringComparison.OrdinalIgnoreCase))
                    continue;

                migrated[property.Name] = property.Value.DeepClone();
            }

            try
            {
                var serialized = JsonUtil.SerializeToJson(migrated, true);
                PathUtil.WriteAllTextAtomicUtf8NoBom(targetSettingsFilePath, serialized);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        return false;
    }
}