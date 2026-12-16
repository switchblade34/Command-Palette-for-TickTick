// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Globalization;

namespace CommandPaletteForTickTick.Timer;

internal enum FocusMode
{
    Stopwatch,
    Pomodoro,
}

internal enum Phase
{
    Focus,
    ShortBreak,
    LongBreak,
}

/// <summary>The Pomodoro lengths, in minutes, and how many pomodoros earn a long break.</summary>
internal readonly record struct TimerOptions(int PomoMinutes, int ShortBreakMinutes, int LongBreakMinutes, int PomosPerLongBreak)
{
    public static readonly TimerOptions Default = new(25, 5, 15, 4);

    public const int MaxPomoMinutes = 180;
    public const int MaxShortBreakMinutes = 60;
    public const int MaxLongBreakMinutes = 120;
    public const int MaxPomosPerLongBreak = 12;
}

/// <summary>What the dock should show for a given elapsed time.</summary>
internal readonly record struct Reading(Phase Phase, string Text);

/// <summary>
/// Pure time math. There is no pause and breaks auto-start, so everything follows from
/// the time elapsed since Play.
/// </summary>
internal static class FocusClock
{
    public static Reading Read(FocusMode mode, TimeSpan elapsed, TimerOptions options)
    {
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        if (mode == FocusMode.Stopwatch)
        {
            return new Reading(Phase.Focus, FormatUp(elapsed));
        }

        var pomo = TimeSpan.FromMinutes(options.PomoMinutes);
        var shortBreak = TimeSpan.FromMinutes(options.ShortBreakMinutes);
        var longBreak = TimeSpan.FromMinutes(options.LongBreakMinutes);
        var count = options.PomosPerLongBreak;
        var cycle = (pomo * count) + (shortBreak * (count - 1)) + longBreak;

        var left = TimeSpan.FromTicks(elapsed.Ticks % cycle.Ticks);
        for (var i = 1; ; i++)
        {
            if (left < pomo)
            {
                return new Reading(Phase.Focus, FormatDown(pomo - left));
            }

            left -= pomo;
            var isLong = i == count;
            var rest = isLong ? longBreak : shortBreak;
            if (left < rest)
            {
                return new Reading(isLong ? Phase.LongBreak : Phase.ShortBreak, FormatDown(rest - left));
            }

            left -= rest;
        }
    }

    // mm:ss under an hour, then hh:mm:ss.
    private static string FormatUp(TimeSpan t) => t.ToString(
        t.TotalHours >= 1 ? @"hh\:mm\:ss" : @"mm\:ss",
        CultureInfo.InvariantCulture);

    // Countdown rounds up, so a fresh pomo reads 25:00 and never shows 00:00.
    private static string FormatDown(TimeSpan t) => FormatUp(TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds)));
}
