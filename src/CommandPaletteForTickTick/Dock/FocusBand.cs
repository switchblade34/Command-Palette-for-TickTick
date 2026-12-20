// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using CommandPaletteForTickTick.Input;
using CommandPaletteForTickTick.Storage;
using CommandPaletteForTickTick.Sync;
using CommandPaletteForTickTick.Timer;

namespace CommandPaletteForTickTick.Dock;

/// <summary>The dock band and the running session.</summary>
internal sealed partial class FocusBand : IDisposable
{
    private const string IdPrefix = "com.mihirgohad.commandpaletteforticktick.focus.";
    private const string InterruptedMark = "LAPTOP CLOSED";
    private const int MaxNoteLength = 5000;
    private const int TickMs = 125;
    private const int BlinkTicks = 48; // about 6 seconds

    // Lists are loaded once at start; after that only from "Refresh lists" or a settings change.
    private static readonly TimeSpan FirstListLoad = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan MinimumSession = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan HeartbeatEvery = TimeSpan.FromSeconds(5);

    // A gap this long between ticks means the PC was asleep.
    private static readonly TimeSpan SleepGap = TimeSpan.FromSeconds(60);

    // Give the network time to come back after a wake or restart.
    private static readonly TimeSpan LateSyncDelay = TimeSpan.FromSeconds(60);

    // The Dock cannot centre text in the fixed-width time box, so it is padded on the left.
    // Figure space = one digit wide; hair space = about a tenth of an em.
    private const string TimePad = "\u2007\u200A";                 // mm:ss in room for hh:mm:ss
    private const string IdlePad = "\u2007";                       // "Focus"
    private const string LabelPad = "\u2007\u200A\u200A\u200A";     // small "Break" / "Focus" line

    private readonly object _gate = new();
    private readonly System.Threading.Timer _ticker;
    private readonly FocusStore _store = new(LocalFiles.DataFolder);
    private readonly TickTickSync _sync;

    private readonly ListItem _playStop;
    private readonly ListItem _time;
    private readonly ListItem _stopwatch;
    private readonly ListItem _pomodoro;
    private readonly ListItem _dot;
    private readonly ListItem _quickNote;
    private readonly ListItem _brainDump;

    private readonly IconInfo _greenDot = Themed("dot_green_light", "dot_green_dark");
    private readonly IconInfo _redDot = Themed("dot_red_light", "dot_red_dark");
    private readonly IconInfo _liveDot = Themed("dot_live_light", "dot_live_dark", "gif"); // fades by itself

    private FocusMode _mode = FocusMode.Pomodoro;
    private DateTimeOffset? _startedAt;
    private DateTimeOffset _lastSeen;
    private DateTimeOffset _lastSaved;
    private Phase _phase;
    private TimerOptions _options = TimerOptions.Default; // fixed for the length of a session
    private int _blinkLeft;
    private readonly object _menuGate = new();
    private string? _noteMenuShown;
    private string? _brainMenuShown;

    public FocusBand()
    {
        _sync = new TickTickSync(_store, OnSynced);


        _playStop = new ListItem(new ActionCommand("playstop", PlayStop));
        _time = new FixedWidthItem(new ActionCommand("time", () =>
        {
            if (_startedAt is not null)
            {
                ShowNote();
            }

            return CommandResult.KeepOpen();
        }), "00:00:00");
        _dot = new ListItem(new ActionCommand("sync", ForceSync));
        _quickNote = Button("quicknote", "quick_note", () =>
        {
            _ = Hotkeys.QuickNoteAsync(AppSettings.Instance.NoteList);
            return CommandResult.KeepOpen();
        });
        _brainDump = Button("braindump", "brain_dump", () =>
        {
            _ = Hotkeys.QuickNoteAsync(AppSettings.Instance.BrainList);
            return CommandResult.KeepOpen();
        });
        _stopwatch = new ListItem(new ActionCommand("stopwatch", () => SetMode(FocusMode.Stopwatch)));
        _pomodoro = new ListItem(new ActionCommand("pomodoro", () => SetMode(FocusMode.Pomodoro)));

        Items =
        [
            Button("quickadd", "quick_add", () =>
            {
                Hotkeys.QuickAdd();
                return CommandResult.KeepOpen();
            }),
            _playStop,
            _time,
            _stopwatch,
            _pomodoro,
            _dot,
            _quickNote,
            Button("sticky", "sticky_note", () =>
            {
                Hotkeys.StickyNote();
                return CommandResult.KeepOpen();
            }),
            _brainDump,
        ];

        BuildMenus();
        TickTickLists.Changed += BuildMenus;
        AppSettings.Instance.Saved += () => _ = TickTickLists.RefreshAsync();
        _ = RefreshListsAsync(FirstListLoad);

        RecoverInterrupted();
        ShowIdle();
        if (_store.UnsyncedCount > 0)
        {
            _ = _sync.RunAsync(LateSyncDelay);
        }

        _ticker = new System.Threading.Timer(_ => Tick(), null, TickMs, TickMs);
    }

    public IListItem[] Items { get; }

    public string Note { get; set; } = string.Empty;

    public void Dispose() => _ticker.Dispose();

    private ICommandResult PlayStop()
    {
        if (_startedAt is not null)
        {
            return Stop();
        }

        Start();
        ShowNote();
        return CommandResult.KeepOpen();
    }

    private void ShowNote() => NoteWindow.Show(Note, text => Note = text);

    private void Start()
    {
        lock (_gate)
        {
            if (_startedAt is not null)
            {
                return;
            }

            _startedAt = _lastSeen = DateTimeOffset.UtcNow;
            _phase = Phase.Focus;
            _options = AppSettings.Instance.Timer;
            _blinkLeft = 0;
            Note = string.Empty;
            SaveRunning();

            _playStop.Icon = new IconInfo("");
            _dot.Icon = _liveDot;
            Render();
        }
    }

    private ICommandResult Stop()
    {
        var (ran, saved) = EndSession();
        if (!ran)
        {
            return CommandResult.KeepOpen();
        }

        return Toast(saved ? "Focus saved" : "Under 5 minutes, discarded");
    }

    /// <summary>Ends the running session, logs it and starts a sync.</summary>
    private (bool Ran, bool Saved) EndSession()
    {
        // Saves whatever is in the note window. Outside the lock: it runs on another thread.
        NoteWindow.Close();

        bool saved;
        bool interrupted;
        lock (_gate)
        {
            if (_startedAt is not { } start)
            {
                return (false, false);
            }

            // If the PC slept, the session ended when it was last awake.
            var now = DateTimeOffset.UtcNow;
            interrupted = now - _lastSeen > SleepGap;
            saved = Log(_mode, start, interrupted ? _lastSeen : now, Note, interrupted);
            _startedAt = null;
            _store.SaveRunning(null);
            ShowIdle();
        }

        if (saved)
        {
            _ = _sync.RunAsync(interrupted ? LateSyncDelay : TimeSpan.Zero);
        }

        return (true, saved);
    }

    /// <summary>A session left on disk means the process died: shutdown, restart or crash.</summary>
    private void RecoverInterrupted()
    {
        if (_store.LoadRunning() is { } session)
        {
            Log(session.Mode, session.Start, session.LastSeen, session.Note, interrupted: true);
            _store.SaveRunning(null);
        }
    }

    private bool Log(FocusMode mode, DateTimeOffset start, DateTimeOffset end, string note, bool interrupted)
    {
        if (end - start < MinimumSession)
        {
            return false;
        }

        if (interrupted)
        {
            var room = MaxNoteLength - InterruptedMark.Length - 1;
            note = note.Length == 0
                ? InterruptedMark
                : $"{note[..Math.Min(note.Length, room)]} {InterruptedMark}";
        }

        _store.Add(new FocusRecord { Mode = mode, Start = start, End = end, Note = note });
        return true;
    }

    private void SaveRunning()
    {
        _lastSaved = _lastSeen;
        _store.SaveRunning(new RunningSession
        {
            Mode = _mode,
            Start = _startedAt!.Value,
            LastSeen = _lastSeen,
            Note = Note,
        });
    }

    private ICommandResult ForceSync()
    {
        if (LocalFiles.ReadToken() is null)
        {
            return Toast(TickTickSync.NoTokenMessage);
        }

        var waiting = _store.UnsyncedCount;
        if (waiting == 0)
        {
            return Toast("Nothing to sync");
        }

        _ = _sync.RunAsync();
        return Toast($"Syncing {waiting} focus session(s)");
    }

    private async Task RefreshListsAsync(TimeSpan delay)
    {
        await Task.Delay(delay).ConfigureAwait(false);
        await TickTickLists.RefreshAsync().ConfigureAwait(false);
    }

    private void BuildMenus()
    {
        var settings = AppSettings.Instance;
        BuildMenu(_quickNote, "notelist", "Quick note list", settings.NoteList, settings.SetNoteList, ref _noteMenuShown);
        BuildMenu(_brainDump, "braindump", "Brain dump list", settings.BrainList, settings.SetBrainList, ref _brainMenuShown);
    }

    /// <summary>The right-click menu of a button that saves to a list: Inbox, then A to Z, then Refresh.</summary>
    private void BuildMenu(ListItem button, string id, string label, string chosen, Action<string> choose, ref string? menuShown)
    {
        lock (_menuGate)
        {
            var names = TickTickLists.Choices(chosen);

            // Only replace the menu when something changed, so an open one is left alone.
            var refresh = TickTickLists.Failed ? "Could not load lists. Retry" : "Refresh lists";
            var shown = string.Join('\n', [refresh, chosen, .. names]);
            if (shown == menuShown)
            {
                return;
            }

            menuShown = shown;
            var menu = new IContextItem[names.Length + 1];
            for (var i = 0; i < names.Length; i++)
            {
                menu[i] = PickList(names[i], chosen, id, label, choose);
            }

            var command = new ActionCommand(id + ".refresh", () =>
            {
                _ = TickTickLists.RefreshAsync();
                return Toast("Refreshing lists");
            }) { Name = refresh };
            menu[names.Length] = new CommandContextItem(command) { Title = refresh };

            button.MoreCommands = menu;
        }
    }

    private CommandContextItem PickList(string name, string chosen, string id, string label, Action<string> choose)
    {
        var title = name.Equals(chosen, StringComparison.OrdinalIgnoreCase) ? $"\u2713  {name}" : name;
        var command = new ActionCommand(id + ".pick." + name, () =>
        {
            choose(name);
            BuildMenus();
            return Toast($"{label}: {name}");
        }) { Name = title };
        return new CommandContextItem(command) { Title = title };
    }

    private void OnSynced()
    {
        lock (_gate)
        {
            if (_startedAt is null)
            {
                _dot.Icon = _store.UnsyncedCount == 0 ? _greenDot : _redDot;
            }
        }
    }

    private ICommandResult SetMode(FocusMode mode)
    {
        lock (_gate)
        {
            // Locked while a session runs.
            if (_startedAt is null)
            {
                _mode = mode;
                ShowModeButtons();
            }
        }

        return CommandResult.KeepOpen();
    }

    private void Tick()
    {
        lock (_gate)
        {
            if (_startedAt is null)
            {
                return;
            }

            var now = DateTimeOffset.UtcNow;
            if (now - _lastSeen <= SleepGap)
            {
                _lastSeen = now;
                if (now - _lastSaved >= HeartbeatEvery)
                {
                    SaveRunning();
                }

                Render();
                return;
            }
        }

        EndSession(); // the PC was asleep
    }

    private void Render()
    {
        var reading = FocusClock.Read(_mode, DateTimeOffset.UtcNow - _startedAt!.Value, _options);
        if (reading.Phase != _phase)
        {
            _phase = reading.Phase;
            _blinkLeft = BlinkTicks;
        }

        var label = reading.Phase switch
        {
            Phase.ShortBreak or Phase.LongBreak => "Break", // the countdown shows which
            _ => string.Empty,
        };

        if (_blinkLeft > 0)
        {
            // Half a second on, half off. The blank keeps the line from collapsing.
            _blinkLeft--;
            var text = label.Length == 0 ? "Focus" : label;
            label = (_blinkLeft / 4) % 2 == 1 ? text : "\u00A0";
        }

        var time = reading.Text.Length > 5 ? reading.Text : TimePad + reading.Text;
        Set(_time, time, label.Length == 0 ? label : LabelPad + label);
    }

    private void ShowIdle()
    {
        _playStop.Icon = new IconInfo("");
        _dot.Icon = _store.UnsyncedCount == 0 ? _greenDot : _redDot;
        Set(_time, IdlePad + "Focus", string.Empty);
        ShowModeButtons();
    }

    private void ShowModeButtons()
    {
        _stopwatch.Icon = ModeIcon("stopwatch", _mode == FocusMode.Stopwatch);
        _pomodoro.Icon = ModeIcon("pomodoro", _mode == FocusMode.Pomodoro);
    }

    private static IconInfo ModeIcon(string name, bool selected)
    {
        var state = selected ? "on" : "off";
        return Themed($"{name}_{state}_light", $"{name}_{state}_dark");
    }

    private static IconInfo Themed(string light, string dark, string type = "svg") =>
        IconHelpers.FromRelativePaths($"Assets\\{light}.{type}", $"Assets\\{dark}.{type}");

    private static ICommandResult Toast(string message) =>
        CommandResult.ShowToast(new ToastArgs { Message = message, Result = CommandResult.KeepOpen() });

    private static void Set(ListItem item, string title, string subtitle)
    {
        if (item.Title != title)
        {
            item.Title = title;
        }

        if (item.Subtitle != subtitle)
        {
            item.Subtitle = subtitle;
        }
    }

    private static ListItem Button(string id, string icon, Func<ICommandResult> run) =>
        new(new ActionCommand(id, run)) { Icon = Themed($"btn_{icon}_light", $"btn_{icon}_dark") };

    private sealed partial class ActionCommand : InvokableCommand
    {
        private readonly Func<ICommandResult> _run;

        public ActionCommand(string id, Func<ICommandResult> run)
        {
            _run = run;
            Id = IdPrefix + id;
            Name = string.Empty;
        }

        public override ICommandResult Invoke() => _run();
    }
}
