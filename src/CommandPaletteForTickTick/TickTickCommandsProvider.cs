// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using CommandPaletteForTickTick.Dock;
using CommandPaletteForTickTick.Storage;

namespace CommandPaletteForTickTick;

public partial class TickTickCommandsProvider : CommandProvider
{
    private const string Name = "Command Palette for TickTick";

    private readonly FocusBand _band = new();
    private readonly ICommandItem[] _dockBands;
    private readonly ICommandItem[] _commands;

    public TickTickCommandsProvider()
    {
        Id = "com.mihirgohad.commandpaletteforticktick.focus";
        DisplayName = Name;
        Icon = IconHelpers.FromRelativePath("Assets\\app_logo.png");
        Settings = new SettingsPageWithLink();

        _commands = _band.PaletteCommands();

        _dockBands =
        [
            new WrappedDockItem(_band.Items, "com.mihirgohad.commandpaletteforticktick.focus.band", "Focus Bar for TickTick")
            {
                Icon = Icon,
            },
        ];
    }

    public override ICommandItem[] TopLevelCommands() => _commands;

    public override ICommandItem[]? GetDockBands() => _dockBands;
}
