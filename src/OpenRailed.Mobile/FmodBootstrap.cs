using Android.Content;
using Android.Runtime;

namespace OpenRailed.Mobile;

internal static class FmodBootstrap
{
    public static string? CheckAvailability()
    {
        try
        {
            Java.Lang.JavaSystem.LoadLibrary("fmod");
            Java.Lang.JavaSystem.LoadLibrary("fmodstudio");
            using var type = Java.Lang.Class.ForName("org.fmod.FMOD");
            return null;
        }
        catch (Exception exception) when (exception is Java.Lang.UnsatisfiedLinkError or Java.Lang.ClassNotFoundException)
        {
            return "This build is missing the FMOD Android audio runtime. Build it with the matching FMOD Android SDK.";
        }
    }

    public static void Initialize(Context context)
    {
        var error = CheckAvailability();
        if (error is not null)
        {
            throw new InvalidOperationException(error);
        }
        var type = JNIEnv.FindClass("org/fmod/FMOD");
        try
        {
            var method = JNIEnv.GetStaticMethodID(type, "init", "(Landroid/content/Context;)V");
            JNIEnv.CallStaticVoidMethod(type, method, new JValue(context));
        }
        finally
        {
            JNIEnv.DeleteGlobalRef(type);
        }
    }

    public static void Close()
    {
        var type = JNIEnv.FindClass("org/fmod/FMOD");
        try
        {
            var method = JNIEnv.GetStaticMethodID(type, "close", "()V");
            JNIEnv.CallStaticVoidMethod(type, method);
        }
        finally
        {
            JNIEnv.DeleteGlobalRef(type);
        }
    }
}
