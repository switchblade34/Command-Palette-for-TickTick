// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Runtime.InteropServices;

namespace CommandPaletteForTickTick.Input;

/// <summary>Plain-text clipboard access from a background process.</summary>
internal static class Clipboard
{
    private const uint UnicodeText = 13;
    private const uint Moveable = 0x0002;

    public static bool IsEmptyOrText() => CountClipboardFormats() == 0 || IsClipboardFormatAvailable(UnicodeText);

    public static string? GetText()
    {
        string? text = null;
        WithClipboard(() =>
        {
            var handle = GetClipboardData(UnicodeText);
            if (handle == 0)
            {
                return;
            }

            var pointer = GlobalLock(handle);
            if (pointer != 0)
            {
                text = Marshal.PtrToStringUni(pointer);
                GlobalUnlock(handle);
            }
        });
        return text;
    }

    /// <summary>Replaces the clipboard with the text, or empties it when null.</summary>
    public static void SetText(string? text) => WithClipboard(() =>
    {
        EmptyClipboard();
        if (text is null)
        {
            return;
        }

        Put(UnicodeText, (text + '\0').ToCharArray());

        // Keeps these temporary writes out of clipboard history.
        Put(RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing"), ['\0']);
    });

    private static void Put(uint format, char[] data)
    {
        var handle = GlobalAlloc(Moveable, (nuint)(data.Length * sizeof(char)));
        var pointer = GlobalLock(handle);
        if (pointer == 0)
        {
            return;
        }

        Marshal.Copy(data, 0, pointer, data.Length);
        GlobalUnlock(handle);
        SetClipboardData(format, handle); // the system owns the memory now
    }

    private static void WithClipboard(Action action)
    {
        // Writing needs an owner window; a hidden message-only one is enough.
        var owner = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, -3, 0, 0, 0);
        try
        {
            if (OpenClipboard(owner))
            {
                try
                {
                    action();
                }
                finally
                {
                    CloseClipboard();
                }
            }
        }
        finally
        {
            DestroyWindow(owner);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(
        uint exStyle, string className, string? title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    private static extern int CountClipboardFormats();

    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("user32.dll")]
    private static extern nint GetClipboardData(uint format);

    [DllImport("user32.dll")]
    private static extern nint SetClipboardData(uint format, nint handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string name);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalAlloc(uint flags, nuint bytes);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint handle);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(nint handle);
}
