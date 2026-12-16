// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace CommandPaletteForTickTick.Dock;

/// <summary>
/// A dock item whose label keeps one width, so its neighbours do not shift as the text changes.
/// The keys are read by the Dock (PowerToys DockLabelWidthConstraints).
/// </summary>
internal sealed partial class FixedWidthItem : ListItem, IExtendedAttributesProvider
{
    private const string Prefix = "Microsoft.CommandPalette.Dock.";

    private readonly Dictionary<string, object> _properties;

    /// <param name="widest">The widest text to leave room for.</param>
    public FixedWidthItem(ICommand command, string widest)
        : base(command)
    {
        _properties = new Dictionary<string, object>
        {
            [Prefix + "MinLabelWidth"] = "text:" + widest,
            [Prefix + "MaxLabelWidth"] = "text:" + widest,
            [Prefix + "TabularDigits"] = true, // digits of equal width, so the time does not jitter
        };
    }

    public new IDictionary<string, object> GetProperties() => _properties;
}
