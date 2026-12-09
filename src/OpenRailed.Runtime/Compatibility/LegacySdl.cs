using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SDL2;

namespace OpenRailed.Runtime.Compatibility;

public static class LegacySdl
{
    private static readonly object Gate = new();
    private static readonly List<(ModernEventFilter Filter, IntPtr Data)> Watches = new();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool ModernEventFilter(IntPtr data, IntPtr eventPointer);

    public static unsafe void SDL_AddEventWatch(SDL.SDL_EventFilter filter, IntPtr data)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ModernEventFilter bridge = (userData, eventPointer) =>
        {
            if (eventPointer == IntPtr.Zero)
            {
                return true;
            }
            var type = (uint)Marshal.ReadInt32(eventPointer);
            if (type is < 1619 or > 1621)
            {
                return true;
            }
            var translated = new SDL.SDL_Event();
            translated.type = (SDL.SDL_EventType)type;
            translated.cdevice.which = Marshal.ReadInt32(eventPointer, 16);
            try
            {
                filter(userData, (IntPtr)(&translated));
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
            }
            return true;
        };
        lock (Gate)
        {
            if (!AddEventWatch(bridge, data))
            {
                throw new InvalidOperationException(Marshal.PtrToStringUTF8(GetError()) ?? "Unable to register the SDL event watcher.");
            }
            Watches.Add((bridge, data));
        }
    }

    public static void ClearEventWatches()
    {
        lock (Gate)
        {
            foreach (var watch in Watches)
            {
                RemoveEventWatch(watch.Filter, watch.Data);
            }
            Watches.Clear();
        }
    }

    public static int SDL_SetWindowPosition(IntPtr window, int x, int y) =>
        OperatingSystem.IsAndroid() || SetWindowPosition(window, x, y) ? 0 : -1;

    public static string SDL_GetPlatform() => Marshal.PtrToStringUTF8(GetPlatform()) ?? "Unknown";

    public static SDL.SDL_Keycode SDL_GetKeyFromScancode(SDL.SDL_Scancode scancode) =>
        (SDL.SDL_Keycode)GetKeyFromScancode((int)scancode, 0, false);

    public static string SDL_JoystickNameForIndex(int index)
    {
        var devices = GetJoysticks(out var count);
        try
        {
            if (devices == IntPtr.Zero || index < 0 || index >= count)
            {
                return null;
            }
            var id = unchecked((uint)Marshal.ReadInt32(devices, index * sizeof(uint)));
            return Marshal.PtrToStringUTF8(GetJoystickNameForId(id));
        }
        finally
        {
            if (devices != IntPtr.Zero)
            {
                Free(devices);
            }
        }
    }

    public static SDL.SDL_GameControllerType SDL_GameControllerGetType(IntPtr gamepad)
    {
        if (gamepad == IntPtr.Zero)
        {
            return SDL.SDL_GameControllerType.SDL_CONTROLLER_TYPE_UNKNOWN;
        }
        return GetGamepadType(gamepad) switch
        {
            2 => (SDL.SDL_GameControllerType)1,
            3 => (SDL.SDL_GameControllerType)2,
            4 => SDL.SDL_GameControllerType.SDL_CONTROLLER_TYPE_PS3,
            5 => SDL.SDL_GameControllerType.SDL_CONTROLLER_TYPE_PS4,
            6 => SDL.SDL_GameControllerType.SDL_CONTROLLER_TYPE_PS5,
            7 => SDL.SDL_GameControllerType.SDL_CONTROLLER_TYPE_NINTENDO_SWITCH_PRO,
            _ => SDL.SDL_GameControllerType.SDL_CONTROLLER_TYPE_UNKNOWN
        };
    }

    [DllImport("SDL3", EntryPoint = "SDL_AddEventWatch", CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AddEventWatch(ModernEventFilter filter, IntPtr data);

    [DllImport("SDL3", EntryPoint = "SDL_RemoveEventWatch", CallingConvention = CallingConvention.Cdecl)]
    private static extern void RemoveEventWatch(ModernEventFilter filter, IntPtr data);

    [DllImport("SDL3", EntryPoint = "SDL_SetWindowPosition", CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetWindowPosition(IntPtr window, int x, int y);

    [DllImport("SDL3", EntryPoint = "SDL_GetPlatform", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr GetPlatform();

    [DllImport("SDL3", EntryPoint = "SDL_GetError", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr GetError();

    [DllImport("SDL3", EntryPoint = "SDL_GetKeyFromScancode", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint GetKeyFromScancode(int scancode, uint modifiers, [MarshalAs(UnmanagedType.I1)] bool keyEvent);

    [DllImport("SDL3", EntryPoint = "SDL_GetJoysticks", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr GetJoysticks(out int count);

    [DllImport("SDL3", EntryPoint = "SDL_GetJoystickNameForID", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr GetJoystickNameForId(uint id);

    [DllImport("SDL3", EntryPoint = "SDL_GetGamepadType", CallingConvention = CallingConvention.Cdecl)]
    private static extern int GetGamepadType(IntPtr gamepad);

    [DllImport("SDL3", EntryPoint = "SDL_free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Free(IntPtr memory);
}
