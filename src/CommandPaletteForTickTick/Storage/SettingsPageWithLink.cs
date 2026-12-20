// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using CommandPaletteForTickTick.Sync;
using CommandPaletteForTickTick.Timer;

namespace CommandPaletteForTickTick.Storage;

/// <summary>
/// The settings page. The toolkit's built-in form cannot put a button beside a field, so the form
/// is drawn here: the API token with a button that opens TickTick, the quick note list with a refresh button, the timer options, and Save.
/// </summary>
internal sealed partial class SettingsPageWithLink : ContentPage, ICommandSettings
{
    public SettingsPageWithLink()
    {
        Id = "com.mihirgohad.commandpaletteforticktick.focus.settings";
        Name = "Settings";
        Title = "Command Palette for TickTick";
        TickTickLists.Changed += () => RaiseItemsChanged(); // redraw with the new lists
    }

    public IContentPage SettingsPage => this;

    // A new form each time, so the lists and a choice made from the dock are picked up.
    public override IContent[] GetContent()
    {
        try
        {
            var form = new SettingsForm();
            form.Load();
            return [form];
        }
        catch (Exception ex)
        {
            // Show the reason instead of an empty page.
            return [new MarkdownContent($"Settings could not load: {ex.GetType().Name}: {ex.Message}")];
        }
    }

    private sealed partial class SettingsForm : FormContent
    {
        private const string TokenPage = "https://ticktick.com/webapp/#focus?modalType=settings";

        public void Load()
        {
            var settings = AppSettings.Instance;
            var tokenRow = Row(
                Input("token", settings.Token, "Paste your token"),
                new JsonObject { ["type"] = "Action.OpenUrl", ["title"] = "Get token", ["url"] = TokenPage });

            var listRow = ListRow("notelist", settings.NoteList);
            var brainRow = ListRow("brainlist", settings.BrainList);

            var timer = settings.Timer;

            TemplateJson = new JsonObject
            {
                ["type"] = "AdaptiveCard",
                ["version"] = "1.5",
                ["body"] = new JsonArray(
                    Header("TickTick API token"),
                    Text("In TickTick (web): Settings > Account > API Token. It is only sent to api.ticktick.com."),
                    tokenRow,
                    Header("Quick note list"),
                    Text("The list the quick note button saves to. You can also right-click the button to pick one."),
                    listRow,
                    Header("Brain dump list"),
                    Text("The list the brain dump button saves to. You can also right-click the button to pick one."),
                    brainRow,
                    Header("Pomodoro Options"),
                    NumberRow("pomo", "Pomo duration", timer.PomoMinutes, TimerOptions.MaxPomoMinutes, "mins"),
                    NumberRow("shortbreak", "Short break duration", timer.ShortBreakMinutes, TimerOptions.MaxShortBreakMinutes, "mins"),
                    NumberRow("longbreak", "Long break duration", timer.LongBreakMinutes, TimerOptions.MaxLongBreakMinutes, "mins"),
                    NumberRow("perlongbreak", "Pomos per long break", timer.PomosPerLongBreak, TimerOptions.MaxPomosPerLongBreak, "pomos")),
                ["actions"] = new JsonArray(new JsonObject { ["type"] = "Action.Submit", ["title"] = "Save" }),
            }.ToJsonString();
        }

        public override ICommandResult SubmitForm(string inputs, string data)
        {
            using var json = JsonDocument.Parse(inputs);
            AppSettings.Instance.Save(
                Read(json, "token"), Read(json, "notelist"), Read(json, "brainlist"),
                Read(json, "pomo"), Read(json, "shortbreak"), Read(json, "longbreak"), Read(json, "perlongbreak"));
            Load(); // show the values as saved
            // Saving also reloads the lists, so "Refresh lists" only needs a different message.
            var message = data.Contains("refresh", StringComparison.Ordinal) ? "Refreshing lists" : "Saved";
            return CommandResult.ShowToast(new ToastArgs { Message = message, Result = CommandResult.KeepOpen() });
        }

        // A drop-down of the lists with a refresh button at the end of the line.
        private static JsonObject ListRow(string id, string chosen)
        {
            var choices = new JsonArray();
            foreach (var name in TickTickLists.Choices(chosen))
            {
                choices.Add((JsonNode)new JsonObject { ["title"] = name, ["value"] = name });
            }

            return Row(
                new JsonObject
                {
                    ["type"] = "Input.ChoiceSet",
                    ["id"] = id,
                    ["style"] = "compact",
                    ["value"] = chosen,
                    ["choices"] = choices,
                },
                new JsonObject
                {
                    ["type"] = "Action.Submit",
                    ["title"] = "Refresh lists",
                    ["data"] = new JsonObject { ["action"] = "refresh" },
                });
        }

        private static string Read(JsonDocument json, string name) =>
            json.RootElement.TryGetProperty(name, out var value) ? value.ToString() : string.Empty;

        private static JsonObject Header(string text) =>
            new() { ["type"] = "TextBlock", ["text"] = text, ["weight"] = "Bolder", ["spacing"] = "Medium" };

        private static JsonObject Text(string text) =>
            new() { ["type"] = "TextBlock", ["text"] = text, ["wrap"] = true, ["isSubtle"] = true };

        private static JsonObject Input(string id, string value, string placeholder) =>
            new() { ["type"] = "Input.Text", ["id"] = id, ["value"] = value, ["placeholder"] = placeholder };

        // Label on the left, a small number box, then the unit.
        private static JsonObject NumberRow(string id, string label, int value, int max, string unit) => new()
        {
            ["type"] = "ColumnSet",
            ["columns"] = new JsonArray(
                Column("stretch", new JsonObject { ["type"] = "TextBlock", ["text"] = label, ["wrap"] = true }),
                Column("90px", new JsonObject
                {
                    ["type"] = "Input.Number",
                    ["id"] = id,
                    ["value"] = value,
                    ["min"] = 1,
                    ["max"] = max,
                }),
                Column("60px", new JsonObject { ["type"] = "TextBlock", ["text"] = unit, ["isSubtle"] = true })),
        };

        // A field that stretches, with its button at the end of the same line.
        private static JsonObject Row(JsonObject field, JsonObject button) => new()
        {
            ["type"] = "ColumnSet",
            ["columns"] = new JsonArray(
                Column("stretch", field),
                Column("auto", new JsonObject { ["type"] = "ActionSet", ["actions"] = new JsonArray((JsonNode)button) })),
        };

        private static JsonObject Column(string width, JsonObject item) => new()
        {
            ["type"] = "Column",
            ["width"] = width,
            ["verticalContentAlignment"] = "Center",
            ["items"] = new JsonArray((JsonNode)item),
        };
    }
}
