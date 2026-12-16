// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using CommandPaletteForTickTick.Storage;
using CommandPaletteForTickTick.Timer;

namespace CommandPaletteForTickTick.Sync;

/// <summary>Uploads finished sessions with TickTick's Open API (POST /open/v1/focus).</summary>
internal sealed class TickTickSync
{
    private const string FocusUrl = "https://api.ticktick.com/open/v1/focus";

    public const string NoTokenMessage = "No TickTick API token. Add it in the extension's settings in Command Palette";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly FocusStore _store;
    private readonly Action _changed;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public TickTickSync(FocusStore store, Action changed)
    {
        _store = store;
        _changed = changed;
    }

    public async Task RunAsync(TimeSpan delay = default)
    {
        await Task.Delay(delay).ConfigureAwait(false);
        if (!await _oneAtATime.WaitAsync(0).ConfigureAwait(false))
        {
            return; // the pass in progress picks up new records too
        }

        try
        {
            var tried = new HashSet<string>();
            while (_store.NextUnsynced(tried) is { } record)
            {
                tried.Add(record.Id);
                try
                {
                    await UploadAsync(record).ConfigureAwait(false);
                    _store.Mark(record, SyncState.Synced);
                }
                catch (Exception ex)
                {
                    // Any failure (offline, bad token, API error) stays in the log for a retry.
                    _store.Mark(record, SyncState.Failed, ex.Message);
                }
            }
        }
        finally
        {
            _oneAtATime.Release();
            _changed();
        }
    }

    private static async Task UploadAsync(FocusRecord record)
    {
        var token = LocalFiles.ReadToken()
            ?? throw new InvalidOperationException(NoTokenMessage);
        var type = record.Mode == FocusMode.Pomodoro ? 0 : 1;

        // An earlier attempt may have reached TickTick without us hearing back.
        if (await ExistsAsync(record, type, token).ConfigureAwait(false))
        {
            return;
        }

        var body = new JsonObject
        {
            ["type"] = type,
            ["startTime"] = Format(record.Start),
            ["endTime"] = Format(record.End),
            ["pauseDuration"] = 0,
            ["note"] = record.Note,
        };

        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        await SendAsync(HttpMethod.Post, FocusUrl, token, content).ConfigureAwait(false);
    }

    private static async Task<bool> ExistsAsync(FocusRecord record, int type, string token)
    {
        var url = string.Create(
            CultureInfo.InvariantCulture,
            $"{FocusUrl}?from={Escape(record.Start.AddMinutes(-1))}&to={Escape(record.End.AddMinutes(1))}&type={type}");
        var reply = await SendAsync(HttpMethod.Get, url, token, null).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(reply))
        {
            return false;
        }

        using var json = JsonDocument.Parse(reply);
        if (json.RootElement.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var item in json.RootElement.EnumerateArray())
        {
            if (item.TryGetProperty("startTime", out var value)
                && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var start)
                && (start - record.Start).Duration() < TimeSpan.FromSeconds(2))
            {
                return true;
            }
        }

        return false;
    }

    internal static async Task<string> SendAsync(HttpMethod method, string url, string token, HttpContent? content)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await Http.SendAsync(request).ConfigureAwait(false);
        var reply = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"{method} failed: {(int)response.StatusCode} {reply[..Math.Min(reply.Length, 300)]}");
        }

        return reply;
    }

    private static string Format(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'+0000'", CultureInfo.InvariantCulture);

    private static string Escape(DateTimeOffset time) => Uri.EscapeDataString(Format(time));
}
