// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using Windows.Storage;
using CommandPaletteForTickTick.Storage;

namespace CommandPaletteForTickTick.Sync;

/// <summary>Where the extension keeps its files, and the user's token.</summary>
internal static class LocalFiles
{
    /// <summary>The package's own folder: %LOCALAPPDATA%\Packages\(package)\LocalState.</summary>
    public static string DataFolder => ApplicationData.Current.LocalFolder.Path;

    /// <summary>The token from the settings page, or null. Never log the result.</summary>
    public static string? ReadToken()
    {
        var token = AppSettings.Instance.Token;
        return token.Length == 0 ? null : token;
    }
}
