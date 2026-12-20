// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Globalization;
using System.IO;
using Microsoft.CommandPalette.Extensions.Toolkit;
using CommandPaletteForTickTick.Sync;
using CommandPaletteForTickTick.Timer;

namespace CommandPaletteForTickTick.Storage;

/// <summary>
/// What the user can set, saved to settings.json in the data folder. The token is how a user
/// connects their TickTick account. The page that edits these is <see cref="SettingsPageWithLink"/>.
/// </summary>
internal sealed class AppSettings : JsonSettingsManager
{
    public const string DefaultList = "Inbox";

    private readonly TextSetting _token = new("commandpaletteforticktick.token", "TickTick API token", "TickTick API token", string.Empty);
    private readonly TextSetting _noteList = new("commandpaletteforticktick.notelist", "Quick note list", "Quick note list", DefaultList);

    private readonly TextSetting _brainList = new("commandpaletteforticktick.brainlist", "Brain dump list", "Brain dump list", DefaultList);

    private readonly TextSetting _pomo = Number("pomo", "Pomo duration", TimerOptions.Default.PomoMinutes);
    private readonly TextSetting _shortBreak = Number("shortbreak", "Short break duration", TimerOptions.Default.ShortBreakMinutes);
    private readonly TextSetting _longBreak = Number("longbreak", "Long break duration", TimerOptions.Default.LongBreakMinutes);
    private readonly TextSetting _perLongBreak = Number("perlongbreak", "Pomos per long break", TimerOptions.Default.PomosPerLongBreak);

    private AppSettings()
    {
        FilePath = Path.Combine(LocalFiles.DataFolder, "settings.json");
        Directory.CreateDirectory(LocalFiles.DataFolder);

        Settings.Add(_token);
        Settings.Add(_noteList);
        Settings.Add(_brainList);
        Settings.Add(_pomo);
        Settings.Add(_shortBreak);
        Settings.Add(_longBreak);
        Settings.Add(_perLongBreak);
        LoadSettings();
    }

    public static AppSettings Instance { get; } = new();

    /// <summary>Raised after the settings page is saved.</summary>
    public event Action? Saved;

    public string Token => _token.Value?.Trim() ?? string.Empty;

    /// <summary>Never empty: falls back to Inbox.</summary>
    public string NoteList
    {
        get
        {
            var value = _noteList.Value?.Trim();
            return string.IsNullOrEmpty(value) ? DefaultList : value;
        }
    }

    /// <summary>Never empty: falls back to Inbox.</summary>
    public string BrainList
    {
        get
        {
            var value = _brainList.Value?.Trim();
            return string.IsNullOrEmpty(value) ? DefaultList : value;
        }
    }

    /// <summary>Anything missing or out of range falls back to the default or the limit.</summary>
    public TimerOptions Timer => new(
        Value(_pomo.Value, TimerOptions.Default.PomoMinutes, TimerOptions.MaxPomoMinutes),
        Value(_shortBreak.Value, TimerOptions.Default.ShortBreakMinutes, TimerOptions.MaxShortBreakMinutes),
        Value(_longBreak.Value, TimerOptions.Default.LongBreakMinutes, TimerOptions.MaxLongBreakMinutes),
        Value(_perLongBreak.Value, TimerOptions.Default.PomosPerLongBreak, TimerOptions.MaxPomosPerLongBreak));

    public void SetNoteList(string name)
    {
        _noteList.Value = name;
        SaveSettings();
    }

    public void SetBrainList(string name)
    {
        _brainList.Value = name;
        SaveSettings();
    }

    public void Save(string token, string noteList, string brainList, string pomo, string shortBreak, string longBreak, string perLongBreak)
    {
        _token.Value = token.Trim();
        _noteList.Value = noteList.Trim();
        _brainList.Value = brainList.Trim();
        _pomo.Value = pomo;
        _shortBreak.Value = shortBreak;
        _longBreak.Value = longBreak;
        _perLongBreak.Value = perLongBreak;

        // Store what will actually be used, so the page shows it.
        var timer = Timer;
        _pomo.Value = Text(timer.PomoMinutes);
        _shortBreak.Value = Text(timer.ShortBreakMinutes);
        _longBreak.Value = Text(timer.LongBreakMinutes);
        _perLongBreak.Value = Text(timer.PomosPerLongBreak);
        SaveSettings();
        Saved?.Invoke();
    }

    private static TextSetting Number(string key, string label, int value) =>
        new("commandpaletteforticktick." + key, label, label, Text(value));

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static int Value(string? text, int fallback, int max) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number >= 1
            ? (int)Math.Min(Math.Round(number), max)
            : fallback;
}
