// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using CommandPaletteForTickTick.Input;
using CommandPaletteForTickTick.Storage;

namespace CommandPaletteForTickTick.Sync;

/// <summary>Reads the names of the user's TickTick lists (GET /open/v1/project).</summary>
internal static class TickTickLists
{
    private const string ProjectUrl = "https://api.ticktick.com/open/v1/project";

    /// <summary>The lists from the last successful load.</summary>
    public static IReadOnlyList<string> Known { get; private set; } = Array.Empty<string>();

    /// <summary>True when the last load failed (no token or offline).</summary>
    public static bool Failed { get; private set; }

    /// <summary>Raised after every load attempt.</summary>
    public static event Action? Changed;

    public static async Task RefreshAsync()
    {
        try
        {
            Known = await FetchAsync().ConfigureAwait(false);
            Failed = false;
        }
        catch (Exception)
        {
            Failed = true; // keep the lists already loaded
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// What to offer: Inbox first (TickTick does not return it), then A to Z ignoring emoji.
    /// The chosen list is included even if it was not loaded.
    /// </summary>
    public static string[] Choices(string chosen) => Known
        .Append(AppSettings.DefaultList)
        .Append(chosen)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(n => !n.Equals(AppSettings.DefaultList, StringComparison.OrdinalIgnoreCase))
        .ThenBy(Hotkeys.PlainName, StringComparer.CurrentCultureIgnoreCase)
        .ToArray();

    /// <summary>Open lists. Throws when there is no token or the request fails.</summary>
    private static async Task<IReadOnlyList<string>> FetchAsync()
    {
        var token = LocalFiles.ReadToken() ?? throw new InvalidOperationException(TickTickSync.NoTokenMessage);
        var reply = await TickTickSync.SendAsync(HttpMethod.Get, ProjectUrl, token, null).ConfigureAwait(false);

        using var json = JsonDocument.Parse(reply);
        if (json.RootElement.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        var names = new List<string>();
        foreach (var item in json.RootElement.EnumerateArray())
        {
            var closed = item.TryGetProperty("closed", out var c) && c.ValueKind == JsonValueKind.True;
            if (!closed && item.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } text)
            {
                names.Add(text);
            }
        }

        return names.ToArray();
    }
}
