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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Batch.Shared.Util;

public class LogFile
{
    public const string DefaultLogNamePrefix = "BatchRvt";
    public const int DefaultRetentionMaxAgeDays = 30;
    public const int DefaultRetentionMaxFileCount = 100;

    private const string DateFormat = "dd/MM/yyyy";
    private const string TimeFormat = "HH:mm:ss";
    private static readonly string SessionId = Guid.NewGuid().ToString();
    private readonly string logFileName_;
    private readonly string logFilePath_;

    private readonly string logFolderPath_;
    private readonly string logName_;

    private StreamWriter appendTextStreamWriter_;

    public LogFile(string logName, string logFolderPath = null, bool includeUsernamePrefix = true)
    {
        logFolderPath_ = string.IsNullOrWhiteSpace(logFolderPath)
            ? GetDefaultLogFolderPath()
            : logFolderPath;
        logName_ = logName;

        var logFilenamePrefix = includeUsernamePrefix ? Environment.UserName : string.Empty;
        var separator = logFilenamePrefix != string.Empty ? "_" : string.Empty;

        logFileName_ = logFilenamePrefix + separator + logName + ".log";

        logFilePath_ = Path.Combine(
            logFolderPath_,
            logFileName_
        );

        PruneOldLogs(logFolderPath_, excludeFilePath: logFilePath_);
    }

    public static string GetDefaultLogFolderPath()
    {
        return PathUtil.GetBatchLogsFolderPath();
    }

    public static int PruneOldLogs(
        string logFolderPath = null,
        int maxAgeDays = DefaultRetentionMaxAgeDays,
        int maxFileCount = DefaultRetentionMaxFileCount,
        DateTime? utcNow = null,
        string excludeFilePath = null)
    {
        var resolvedFolderPath = string.IsNullOrWhiteSpace(logFolderPath)
            ? GetDefaultLogFolderPath()
            : logFolderPath;

        if (string.IsNullOrWhiteSpace(resolvedFolderPath) || !Directory.Exists(resolvedFolderPath))
            return 0;

        var cutoffUtc = (utcNow ?? DateTime.UtcNow).AddDays(-Math.Max(0, maxAgeDays));
        var normalizedExcludePath = string.IsNullOrWhiteSpace(excludeFilePath)
            ? null
            : Path.GetFullPath(excludeFilePath);

        var deletedCount = 0;

        foreach (var pattern in new[] { DefaultLogNamePrefix + "_*.log", DefaultLogNamePrefix + "_*.txt" })
        {
            List<FileInfo> files;
            try
            {
                files = new DirectoryInfo(resolvedFolderPath)
                    .EnumerateFiles(pattern, SearchOption.TopDirectoryOnly)
                    .Where(file =>
                        normalizedExcludePath == null ||
                        !string.Equals(file.FullName, normalizedExcludePath, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ThenByDescending(file => file.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception)
            {
                continue;
            }

            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                var exceedsCount = maxFileCount >= 0 && index >= maxFileCount;
                var exceedsAge = file.LastWriteTimeUtc < cutoffUtc;

                if (!exceedsCount && !exceedsAge)
                    continue;

                try
                {
                    file.Delete();
                    deletedCount++;
                }
                catch (Exception)
                {
                    // Never fail startup/logging if a log file is locked or inaccessible.
                }
            }
        }

        return deletedCount;
    }

    private void Open()
    {
        Close();

        try
        {
            if (!string.IsNullOrWhiteSpace(logFolderPath_))
                Directory.CreateDirectory(logFolderPath_);

            appendTextStreamWriter_ = new FileInfo(logFilePath_).AppendText();
        }
        catch (Exception)
        {
            appendTextStreamWriter_ = null;
        }
    }

    private static string GetSerializedLogEntry(DateTime dateTime, string sessionId, object message)
    {
        return SerializeAsJson(
            GetLogObject(dateTime, sessionId, message)
        );
    }

    public string GetLogFilePath()
    {
        return logFilePath_;
    }

    private static object GetLogObject(DateTime dateTime, string sessionId, object message)
    {
        var utcDateTime = dateTime.ToUniversalTime();

        var logEntry = new
        {
            date = new
            {
                local = dateTime.ToString(DateFormat),
                utc = utcDateTime.ToString(DateFormat)
            },
            time = new
            {
                local = dateTime.ToString(TimeFormat),
                utc = utcDateTime.ToString(TimeFormat)
            },
            sessionId,
            message
        };

        return logEntry;
    }

    private static string SerializeAsJson(object logObject)
    {
        return JObject.FromObject(logObject).ToString(Formatting.None);
    }

    private bool WriteMessage(string sessionId, object message)
    {
        var success = false;

        var useExistingOpenStream = appendTextStreamWriter_ != null;

        try
        {
            var dateTimeNow = DateTime.Now;

            string logEntry = null;

            try
            {
                logEntry = GetSerializedLogEntry(dateTimeNow, sessionId, message);
            }
            catch (Exception e)
            {
                var errorMessage = new
                {
                    error = "FAILED TO PARSE LOG MESSAGE OBJECT",
                    exceptionType = e.GetType(),
                    exceptionMessage = e.Message
                };

                logEntry = GetSerializedLogEntry(dateTimeNow, sessionId, errorMessage);
            }

            if (!useExistingOpenStream) Open();

            if (appendTextStreamWriter_ != null)
            {
                appendTextStreamWriter_.WriteLine(logEntry);
                appendTextStreamWriter_.Flush();
            }

            success = true;
        }
        catch (Exception)
        {
            success = false;
        }

        if (!useExistingOpenStream) Close();

        return success;
    }

    public bool WriteMessage(object message)
    {
        return WriteMessage(GetSessionId(), message);
    }

    private void Close()
    {
        if (appendTextStreamWriter_ == null) return;
        try
        {
            appendTextStreamWriter_.Close();
        }
        catch (Exception)
        {
            // ignored
        }

        appendTextStreamWriter_ = null;
    }

    private static string GetSessionId()
    {
        return SessionId;
    }

    private static string ReadLineAsPlainText(string logLine, bool useUniversalTime)
    {
        var plainTextLine = logLine;

        var jobject = JsonUtil.DeserializeFromJson(logLine);

        if (jobject == null) return plainTextLine;
        var dateString = jobject["date"][useUniversalTime ? "utc" : "local"];
        var timeString = jobject["time"][useUniversalTime ? "utc" : "local"];
        var message = jobject["message"]["message"];

        plainTextLine = dateString + " " + timeString + " : " + message;

        return plainTextLine;
    }

    public static IEnumerable<string> ReadLinesAsPlainText(string logFilePath, bool useUniversalTime = false)
    {
        try
        {
            return File.ReadAllLines(logFilePath)
                .Select(line => ReadLineAsPlainText(line, useUniversalTime))
                .ToList();
        }
        catch (Exception)
        {
            return null;
        }


    }
}