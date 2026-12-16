// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommandPaletteForTickTick.Timer;

namespace CommandPaletteForTickTick.Storage;

internal enum SyncState
{
    Pending,
    Synced,
    Failed,
}

internal sealed class FocusRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public FocusMode Mode { get; set; }

    public DateTimeOffset Start { get; set; }

    public DateTimeOffset End { get; set; }

    public string Note { get; set; } = string.Empty;

    public SyncState State { get; set; }

    public string? Error { get; set; }
}

/// <summary>The session in progress, kept on disk in case the process dies.</summary>
internal sealed class RunningSession
{
    public FocusMode Mode { get; set; }

    public DateTimeOffset Start { get; set; }

    public DateTimeOffset LastSeen { get; set; }

    public string Note { get; set; } = string.Empty;
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(List<FocusRecord>))]
[JsonSerializable(typeof(RunningSession))]
internal sealed partial class StoreJson : JsonSerializerContext
{
}

/// <summary>
/// The permanent log of every focus session (focus_log.json) and the running one (running.json).
/// Records are only ever added or marked, never removed.
/// </summary>
internal sealed class FocusStore
{
    private readonly object _gate = new();
    private readonly string _logPath;
    private readonly string _runningPath;
    private readonly List<FocusRecord> _records;

    public FocusStore(string folder)
    {
        Directory.CreateDirectory(folder);
        _logPath = Path.Combine(folder, "focus_log.json");
        _runningPath = Path.Combine(folder, "running.json");
        _records = Load(_logPath, StoreJson.Default.ListFocusRecord) ?? [];
    }

    public int UnsyncedCount
    {
        get
        {
            lock (_gate)
            {
                return _records.Count(r => r.State != SyncState.Synced);
            }
        }
    }

    public void Add(FocusRecord record)
    {
        lock (_gate)
        {
            _records.Add(record);
            SaveLog();
        }
    }

    /// <summary>The oldest unsynced record not tried yet in this pass.</summary>
    public FocusRecord? NextUnsynced(HashSet<string> tried)
    {
        lock (_gate)
        {
            return _records.FirstOrDefault(r => r.State != SyncState.Synced && !tried.Contains(r.Id));
        }
    }

    public void Mark(FocusRecord record, SyncState state, string? error = null)
    {
        lock (_gate)
        {
            record.State = state;
            record.Error = error;
            SaveLog();
        }
    }

    public RunningSession? LoadRunning() => Load(_runningPath, StoreJson.Default.RunningSession);

    /// <summary>Null means nothing is running.</summary>
    public void SaveRunning(RunningSession? session) => Save(
        _runningPath,
        session is null ? "null" : JsonSerializer.Serialize(session, StoreJson.Default.RunningSession));

    private void SaveLog() => Save(_logPath, JsonSerializer.Serialize(_records, StoreJson.Default.ListFocusRecord));

    // Write beside, then swap in, so a power cut cannot leave half a file.
    private static void Save(string path, string json)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    private static T? Load<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
        where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), type);
        }
        catch (JsonException)
        {
            // Keep the unreadable file for the user instead of writing over it.
            File.Move(path, $"{path}.bad-{DateTime.Now:yyyyMMdd-HHmmss}");
            return null;
        }
    }
}
