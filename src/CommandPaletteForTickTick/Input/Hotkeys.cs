// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace CommandPaletteForTickTick.Input;

/// <summary>Presses TickTick's global keyboard shortcuts.</summary>
internal static class Hotkeys
{
    private const ushort VkShift = 0x10;
    private const ushort VkAlt = 0x12;
    private const ushort VkReturn = 0x0D;
    private const ushort VkA = 0x41;
    private const ushort VkS = 0x53;

    private const uint KeyUp = 0x0002;
    private const uint Unicode = 0x0004;

    private const ushort VkControl = 0x11;
    private const ushort VkV = 0x56;
    private const ushort VkUnassigned = 0xE8;

    // Time for TickTick to open its popup, show the list suggestion, and read the paste.
    private const int PopupDelayMs = 400;
    private const int SuggestDelayMs = 500;
    private const int RestoreDelayMs = 300;

    public static void QuickAdd() => Chord(VkA);

    public static void StickyNote() => Chord(VkS);

    /// <summary>A key press that does nothing, so Windows lets this process take focus.</summary>
    public static void Nudge() => Send([Key(VkUnassigned), Key(VkUnassigned, KeyUp)]);

    /// <summary>
    /// Quick add, then pick a list by pasting ^name + Enter. The clipboard text is put
    /// back afterwards. If the clipboard holds something else (image, files) it is left alone and
    /// ^name is typed instead.
    /// </summary>
    public static async Task QuickNoteAsync(string list)
    {
        var listCode = "^" + PlainName(list);
        var paste = Clipboard.IsEmptyOrText();
        var previous = paste ? Clipboard.GetText() : null;

        QuickAdd();
        await Task.Delay(PopupDelayMs).ConfigureAwait(false);

        if (paste)
        {
            Clipboard.SetText(listCode);
            Send([Key(VkControl), Key(VkV), Key(VkV, KeyUp), Key(VkControl, KeyUp)]);
        }
        else
        {
            Type(listCode);
        }

        await Task.Delay(SuggestDelayMs).ConfigureAwait(false);
        Send([Key(VkReturn), Key(VkReturn, KeyUp)]);

        if (paste)
        {
            await Task.Delay(RestoreDelayMs).ConfigureAwait(false);
            Clipboard.SetText(previous);
        }
    }

    /// <summary>A list name without its emoji, which is what TickTick's ^ search matches.</summary>
    public static string PlainName(string name)
    {
        var text = new StringBuilder(name.Length);
        foreach (var rune in name.EnumerateRunes())
        {
            var emoji = Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.OtherSymbol
                || rune.Value is 0x200D or 0x20E3 or 0xFE0F // joiner, keycap, emoji style
                || rune.Value is >= 0x1F3FB and <= 0x1F3FF; // skin tones
            if (!emoji)
            {
                text.Append(rune.ToString());
            }
        }

        var plain = text.ToString().Trim();
        return plain.Length == 0 ? name : plain;
    }

    private static void Chord(ushort key) => Send(
    [
        Key(VkShift), Key(VkAlt), Key(key),
        Key(key, KeyUp), Key(VkAlt, KeyUp), Key(VkShift, KeyUp),
    ]);

    private static void Type(string text)
    {
        var inputs = new List<Input>(text.Length * 2);
        foreach (var c in text)
        {
            inputs.Add(new Input { Type = 1, Scan = c, Flags = Unicode });
            inputs.Add(new Input { Type = 1, Scan = c, Flags = Unicode | KeyUp });
        }

        Send([.. inputs]);
    }

    private static Input Key(ushort vk, uint flags = 0) => new() { Type = 1, Vk = vk, Flags = flags };

    private static void Send(Input[] inputs) => SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    // Win32 INPUT on x64, keyboard variant.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Vk;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
    }
}
