// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Threading.Tasks;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using CommandPaletteForTickTick.Input;
using CommandPaletteForTickTick.Storage;
using CommandPaletteForTickTick.Timer;

namespace CommandPaletteForTickTick.Dock;

/// <summary>The same actions as the Dock buttons, for typing into Command Palette.</summary>
internal sealed partial class FocusBand
{
    // Lets Command Palette close first, so keys and focus go to the right window.
    private static readonly TimeSpan PaletteCloseDelay = TimeSpan.FromMilliseconds(300);

    public ICommandItem[] PaletteCommands() =>
    [
        Command("start", "Start pomo", "pomodoro_on", () => StartFrom(FocusMode.Pomodoro)),
        Command("startwatch", "Start stopwatch", "stopwatch_on", () => StartFrom(FocusMode.Stopwatch)),
        Command("stop", "Stop focus", "stopwatch_off", StopFrom),
        Command("quickadd", "Quick add", "btn_quick_add", () => AfterClose(Hotkeys.QuickAdd)),
        Command("quicknote", "Add note", "btn_quick_note",
            () => AfterClose(() => _ = Hotkeys.QuickNoteAsync(AppSettings.Instance.NoteList))),
        Command("sticky", "Open sticky note", "btn_sticky_note", () => AfterClose(Hotkeys.StickyNote)),
        Command("braindump", "Brain dump", "btn_brain_dump",
            () => AfterClose(() => _ = Hotkeys.QuickNoteAsync(AppSettings.Instance.BrainList))),
        Command("sync", "Sync focus sessions", "dot_green", ForceSync),
    ];

    private static CommandItem Command(string id, string title, string icon, Func<ICommandResult> run) =>
        new(new ActionCommand("palette." + id, run) { Name = title })
        {
            Title = title,
            Subtitle = "TickTick",
            Icon = Themed($"{icon}_light", $"{icon}_dark"),
        };

    private ICommandResult StartFrom(FocusMode mode)
    {
        lock (_gate)
        {
            if (_startedAt is not null)
            {
                return Toast("A session is already running");
            }

            _mode = mode;
            ShowModeButtons();
        }

        Start();
        return AfterClose(ShowNote);
    }

    private ICommandResult StopFrom() => _startedAt is null ? Toast("No session is running") : Stop();

    private static ICommandResult AfterClose(Action action)
    {
        _ = Task.Delay(PaletteCloseDelay).ContinueWith(_ => action(), TaskScheduler.Default);
        return CommandResult.Dismiss();
    }
}
