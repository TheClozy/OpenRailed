using System;
using System.Runtime.InteropServices;

namespace OpenRailed.Runtime.Compatibility;

public static class GameLifecycle
{
    private static readonly object gate = new object();
    private static bool enabled;
    private static bool foreground;
    private static IntPtr audio;
    private static bool suspended;
    private static IntPtr group;
    private static Action<Action> dispatch = action => action();

    public static void Enable(Action<Action> audioDispatcher = null)
    {
        lock (gate)
        {
            enabled = true;
            foreground = false;
            dispatch = audioDispatcher ?? (action => action());
        }
    }

    public static void SetForeground(bool value)
    {
        lock (gate)
        {
            foreground = value;
            if (!enabled || audio == IntPtr.Zero || suspended == !value) return;
            dispatch(() =>
            {
                if (value)
                {
                    Check(Resume(audio));
                    Check(SetPaused(group, 0));
                }
                else
                {
                    Check(SetPaused(group, 1));
                    Check(Suspend(audio));
                }
            });
            suspended = !value;
        }
    }

    public static bool RunFrame(Action update)
    {
        lock (gate)
        {
            if (enabled && !foreground) return false;
            update();
            return true;
        }
    }

    public static void AttachAudio(IntPtr studio)
    {
        lock (gate)
        {
            if (!enabled || audio != IntPtr.Zero) return;
            dispatch(() =>
            {
                Check(GetCoreSystem(studio, out audio));
                Check(GetMasterGroup(audio, out group));
            });
            suspended = false;
            if (!foreground)
            {
                dispatch(() =>
                {
                    Check(SetPaused(group, 1));
                    Check(Suspend(audio));
                });
                suspended = true;
            }
        }
    }

    public static void DetachAudio()
    {
        lock (gate)
        {
            if (audio != IntPtr.Zero)
            {
                dispatch(() =>
                {
                    if (suspended) Check(Resume(audio));
                    Check(SetPaused(group, 1));
                });
            }
            audio = IntPtr.Zero;
            group = IntPtr.Zero;
            suspended = false;
            foreground = false;
        }
    }

    private static void Check(int result)
    {
        if (result != 0) throw new InvalidOperationException($"Audio lifecycle operation failed: {result}.");
    }

    [DllImport("libfmodstudio", EntryPoint = "FMOD_Studio_System_GetCoreSystem")]
    private static extern int GetCoreSystem(IntPtr studio, out IntPtr core);

    [DllImport("libfmod", EntryPoint = "FMOD5_System_MixerSuspend")]
    private static extern int Suspend(IntPtr core);

    [DllImport("libfmod", EntryPoint = "FMOD5_System_MixerResume")]
    private static extern int Resume(IntPtr core);

    [DllImport("libfmod", EntryPoint = "FMOD5_System_GetMasterChannelGroup")]
    private static extern int GetMasterGroup(IntPtr core, out IntPtr group);

    [DllImport("libfmod", EntryPoint = "FMOD5_ChannelGroup_SetPaused")]
    private static extern int SetPaused(IntPtr group, int paused);
}
