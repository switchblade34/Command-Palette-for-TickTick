// Copyright (C) 2026 Mihir Gohad
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using CommandPaletteForTickTick.Input;

namespace CommandPaletteForTickTick.Dock;

/// <summary>
/// A small window for the focus note that grows with its text. Command Palette's own pop-up has a fixed size
/// and only returns text on submit, so this one is drawn with plain Win32. It saves whenever
/// it closes: Enter, Esc or clicking elsewhere. Shift+Enter adds a line.
/// </summary>
internal static class NoteWindow
{
    private const string ClassName = "CommandPaletteForTickTickNote";
    private const string Placeholder = "What are you working on?";
    private const int MaxLength = 5000;

    // Logical (96 DPI) sizes.
    private const int Width = 340;
    private const int PadX = 14;
    private const int PadY = 14;
    private const int MaxLines = 8; // scrolls beyond this

    private const int OpenDelayMs = 150;  // let the dock finish handling the click
    private const int SettleMs = 300;     // ignore focus loss right after opening

    private const uint WmDestroy = 0x0002;
    private const uint WmActivate = 0x0006;
    private const uint WmClose = 0x0010;
    private const uint WmPaint = 0x000F;
    private const uint WmCommand = 0x0111;
    private const uint WmSetFont = 0x0030;
    private const uint WmKeyDown = 0x0100;
    private const uint WmCtlColorEdit = 0x0133;
    private const uint EmSetSel = 0x00B1;
    private const uint EmSetLimitText = 0x00C5;
    private const uint EmGetLineCount = 0x00BA;
    private const uint EmLineScroll = 0x00B6;
    private const uint EmSetMargins = 0x00D3;
    private const nint EnChange = 0x0300;
    private const int VkShift = 0x10;

    private const nint VkReturn = 0x0D;
    private const nint VkEscape = 0x1B;

    private static readonly object Gate = new();
    private static readonly WndProc Proc = WindowProc; // kept alive for native code
    private static readonly WndProc EditProc = EditWindowProc;

    private static bool _registered;
    private static bool _open;
    private static nint _window;
    private static nint _edit;
    private static nint _brush;
    private static uint _textColor;
    private static uint _backColor;
    private static long _openedAt;
    private static Action<string>? _save;
    private static nint _baseEditProc;
    private static nint _font;
    private static int _lineHeight;
    private static int _x;
    private static int _width;
    private static int _anchorY; // top edge when below the pointer, bottom edge when above
    private static bool _below;
    private static Rect _work;
    private static uint _dpi;

    private delegate nint WndProc(nint window, uint message, nint wParam, nint lParam);

    public static void Show(string text, Action<string> save)
    {
        lock (Gate)
        {
            if (_open)
            {
                if (_window != 0)
                {
                    SetForegroundWindow(_window);
                }

                return;
            }

            _open = true;
        }

        var thread = new Thread(() => Run(text, save)) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Closes the window, saving first. Returns after the text has been saved.</summary>
    public static void Close()
    {
        var window = _window;
        if (window != 0)
        {
            SendMessageW(window, WmClose, 0, 0);
        }
    }

    private static void Run(string text, Action<string> save)
    {
        try
        {
            Thread.Sleep(OpenDelayMs);
            SetThreadDpiAwarenessContext(-4); // per-monitor v2
            Create(text, save);

            while (GetMessageW(out var message, 0, 0, 0) > 0)
            {
                var newLine = message.WParam == VkReturn && GetKeyState(VkShift) < 0;
                if (message.Id == WmKeyDown && !newLine && (message.WParam == VkReturn || message.WParam == VkEscape))
                {
                    SendMessageW(_window, WmClose, 0, 0);
                    continue;
                }

                TranslateMessage(in message);
                DispatchMessageW(in message);
            }
        }
        finally
        {
            lock (Gate)
            {
                _open = false;
                _window = 0;
            }
        }
    }

    private static void Create(string text, Action<string> save)
    {
        var instance = GetModuleHandleW(null);
        Register(instance);

        var dark = IsDarkTheme();
        _backColor = dark ? 0x002C2C2Cu : 0x00F9F9F9u; // COLORREF is 0x00BBGGRR; greys only
        _textColor = dark ? 0x00FFFFFFu : 0x001B1B1Bu;
        _brush = CreateSolidBrush(_backColor);
        _save = save;

        // Open next to the pointer: below it for a top dock, above it for a bottom dock.
        GetCursorPos(out var cursor);
        var monitor = MonitorFromPoint(cursor, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfoW(monitor, ref info);
        if (GetDpiForMonitor(monitor, 0, out var dpi, out _) != 0)
        {
            dpi = 96;
        }

        _dpi = dpi;
        _work = info.Work;
        _width = Px(Width);
        _x = Math.Clamp(cursor.X - (_width / 2), _work.Left, _work.Right - _width);
        _below = cursor.Y < (_work.Top + _work.Bottom) / 2;
        _anchorY = _below ? cursor.Y + Px(28) : cursor.Y - Px(28);

        // Popup, tool window (not in the taskbar), topmost.
        _window = CreateWindowExW(0x00000088, ClassName, "Focus note", 0x80000000, _x, _anchorY, _width, Px(48), 0, 0, instance, 0);

        var round = 2;
        DwmSetWindowAttribute(_window, 33, in round, sizeof(int));
        var immersive = dark ? 1 : 0;
        DwmSetWindowAttribute(_window, 20, in immersive, sizeof(int));

        // Child, visible, multi-line, wraps, takes Enter.
        var lines = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
        _edit = CreateWindowExW(
            0, "EDIT", lines, 0x50001044,
            Px(PadX), Px(PadY), _width - (2 * Px(PadX)), Px(20),
            _window, 0, instance, 0);

        _font = CreateFontW(-Px(14), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI Variable Text");
        SendMessageW(_edit, WmSetFont, _font, 1);
        SendMessageW(_edit, EmSetLimitText, MaxLength, 0);
        SendMessageW(_edit, EmSetMargins, 3, 0);

        var dc = GetDC(_edit);
        SelectObject(dc, _font);
        GetTextExtentPoint32W(dc, "Ag", 2, out var size);
        ReleaseDC(_edit, dc);
        _lineHeight = size.Y;

        // Multi-line boxes have no built-in placeholder, so it is painted by hand.
        _baseEditProc = SetWindowLongPtrW(_edit, -4, Marshal.GetFunctionPointerForDelegate(EditProc));
        Resize();

        _openedAt = Environment.TickCount64;
        ShowWindow(_window, 5);
        Hotkeys.Nudge(); // Windows only grants focus to the process that sent the last input
        SetForegroundWindow(_window);
        SetFocus(_edit);
        SendMessageW(_edit, EmSetSel, lines.Length, lines.Length);
    }

    private static int Px(int value) => (int)(value * _dpi / 96);

    // Fits the window to the number of lines, keeping the edge nearest the dock in place.
    private static void Resize()
    {
        var count = (int)SendMessageW(_edit, EmGetLineCount, 0, 0);
        var textHeight = Math.Clamp(count, 1, MaxLines) * _lineHeight;
        var height = textHeight + (2 * Px(PadY));
        var y = Math.Clamp(_below ? _anchorY : _anchorY - height, _work.Top, _work.Bottom - height);

        SetWindowPos(_window, 0, _x, y, _width, height, 0x0014); // keep z-order and focus
        MoveWindow(_edit, Px(PadX), Px(PadY), _width - (2 * Px(PadX)), textHeight, true);
        if (count <= MaxLines)
        {
            SendMessageW(_edit, EmLineScroll, 0, -count); // undo the scroll from before it grew
        }

        InvalidateRect(_window, 0, true);
        InvalidateRect(_edit, 0, true);
    }

    private static nint EditWindowProc(nint window, uint message, nint wParam, nint lParam)
    {
        var result = CallWindowProcW(_baseEditProc, window, message, wParam, lParam);
        if (message == WmPaint && GetWindowTextLengthW(window) == 0)
        {
            var dc = GetDC(window);
            SelectObject(dc, _font);
            SetTextColor(dc, 0x00808080);
            SetBkMode(dc, 1); // transparent
            TextOutW(dc, 2, 0, Placeholder, Placeholder.Length);
            ReleaseDC(window, dc);
        }

        return result;
    }

    private static nint WindowProc(nint window, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WmActivate when (wParam & 0xFFFF) == 0:
                if (Environment.TickCount64 - _openedAt > SettleMs)
                {
                    PostMessageW(window, WmClose, 0, 0);
                }

                return 0;

            case WmCommand when lParam == _edit && ((wParam >> 16) & 0xFFFF) == EnChange:
                Resize();
                return 0;

            case WmCtlColorEdit:
                SetTextColor(wParam, _textColor);
                SetBkColor(wParam, _backColor);
                return _brush;

            case 0x0014: // erase background
                GetClientRect(window, out var rect);
                FillRect(wParam, in rect, _brush);
                return 1;

            case WmClose:
                Save();
                DestroyWindow(window);
                return 0;

            case WmDestroy:
                _window = 0;
                DeleteObject(_brush);
                DeleteObject(_font);
                PostQuitMessage(0);
                return 0;

            default:
                return DefWindowProcW(window, message, wParam, lParam);
        }
    }

    private static void Save()
    {
        if (_save is not { } save)
        {
            return;
        }

        _save = null; // save once
        var buffer = new char[MaxLength + 1];
        var length = GetWindowTextW(_edit, buffer, buffer.Length);
        save(new string(buffer, 0, length).Replace("\r\n", "\n"));
    }

    private static bool IsDarkTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    private static void Register(nint instance)
    {
        if (_registered)
        {
            return;
        }

        var windowClass = new WindowClass
        {
            Size = Marshal.SizeOf<WindowClass>(),
            Style = 0x00020000, // drop shadow
            Proc = Marshal.GetFunctionPointerForDelegate(Proc),
            Instance = instance,
            Cursor = LoadCursorW(0, 32512),
            ClassName = Marshal.StringToHGlobalUni(ClassName),
        };
        _registered = RegisterClassExW(in windowClass) != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowClass
    {
        public int Size;
        public uint Style;
        public nint Proc;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public nint MenuName;
        public nint ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public Point Point;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? name);

    [DllImport("user32.dll")]
    private static extern ushort RegisterClassExW(in WindowClass windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(
        uint exStyle, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProcW(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern nint SetFocus(nint window);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out Message message, nint window, uint min, uint max);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(in Message message);

    [DllImport("user32.dll")]
    private static extern nint DispatchMessageW(in Message message);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(nint window, [Out] char[] text, int max);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern nint LoadCursorW(nint instance, nint name);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern int FillRect(nint dc, in Rect rect, nint brush);

    [DllImport("user32.dll")]
    private static extern nint SetThreadDpiAwarenessContext(nint context);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);

    [DllImport("gdi32.dll")]
    private static extern nint CreateSolidBrush(uint color);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextColor(nint dc, uint color);

    [DllImport("gdi32.dll")]
    private static extern uint SetBkColor(nint dc, uint color);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int key);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool MoveWindow(nint window, int x, int y, int width, int height, bool repaint);

    [DllImport("user32.dll")]
    private static extern bool InvalidateRect(nint window, nint rect, bool erase);

    [DllImport("user32.dll")]
    private static extern nint SetWindowLongPtrW(nint window, int index, nint value);

    [DllImport("user32.dll")]
    private static extern nint CallWindowProcW(nint proc, nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLengthW(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint dc, nint handle);

    [DllImport("gdi32.dll")]
    private static extern int SetBkMode(nint dc, int mode);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool TextOutW(nint dc, int x, int y, string text, int length);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetTextExtentPoint32W(nint dc, string text, int length, out Point size);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateFontW(
        int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
        uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitch, string face);
}
