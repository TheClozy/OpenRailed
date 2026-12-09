using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace OpenRailed.Mobile;

internal sealed class MobileReplayBridge
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo CameraMode = typeof(L.LV).GetField("BzJ", Private)!;
    private static readonly FieldInfo CameraPosition = typeof(L.LV).GetField("Bzj", Private)!;
    private static readonly FieldInfo CameraZoom = typeof(L.LV).GetField("BzK", Private)!;
    private static readonly FieldInfo TrainIndex = typeof(L.LV).GetField("Bzi", Private)!;
    private static readonly FieldInfo PlayerIndex = typeof(L.LV).GetField("BzI", Private)!;
    private static readonly FieldInfo Parent = typeof(L.LV).GetField("BzG", Private)!;
    private static readonly FieldInfo NativeHints = typeof(L.LV).GetField("Bzc", Private)!;
    private static readonly double[] Speeds = [0.25, 0.5, 0.75, 1, 1.5, 2, 3, 4, 8];
    private static readonly FieldInfo NativeFade = typeof(L.LV).GetField("BzC", Private)!;
    private bool? savedFade;
    private bool savedHints;
    private L.LV? replay;
    private double resumeSpeed = 1;
    private double? replayOrigin;

    public void Bind(I.Ii? scene, ReplayOverlay overlay)
    {
        if (scene is L.LV current && !ReferenceEquals(replay, current)) { replay = current; resumeSpeed = 1; replayOrigin = null; }
        else if (scene is not L.LV and not L.LK) replay = null;
        overlay.SetActive(scene is L.LV);
        if (!overlay.Active || replay is null) return;
        overlay.Speed = replay.Property_b_F5B48BE5.Property_b_334CEFFC;
        if (overlay.Speed > 0) resumeSpeed = overlay.Speed;
        var clock = replay.Property_b_F5B48BE5.Property_B_63C54C3C?.TotalGameTime.TotalSeconds;
        if (clock is { } now)
        {
            if (replayOrigin is null || now < replayOrigin) replayOrigin = now;
            overlay.Seconds = Math.Max(0, now - replayOrigin.Value);
        }
        else overlay.Seconds = 0;
        var mode = (L.LV.Type_02000767)CameraMode.GetValue(replay)!;
        overlay.CameraName = mode switch
        {
            L.LV.Type_02000767.CnE => "FREE",
            L.LV.Type_02000767.Cne => "TRAIN " + ((int)TrainIndex.GetValue(replay)! + 1),
            L.LV.Type_02000767.CnF => "PLAYER " + ((int)PlayerIndex.GetValue(replay)! + 1),
            _ => "AUTO"
        };
    }

    public void Apply(ReplayOverlay overlay, Viewport viewport)
    {
        if (!overlay.Active || replay is null) return;
        while (overlay.TryAction(out var action))
        {
            var engine = replay.Property_b_F5B48BE5;
            var speed = engine.Property_b_334CEFFC;
            switch (action)
            {
                case ReplayAction.TogglePlayback: engine.Property_A_BAD9C7A7 = speed > 0 ? 0 : resumeSpeed; break;
                case ReplayAction.NormalSpeed: engine.Property_A_BAD9C7A7 = 1; break;
                case ReplayAction.Slower: engine.Property_A_BAD9C7A7 = Speeds.LastOrDefault(value => value < speed - 0.001, Speeds[0]); break;
                case ReplayAction.Faster: engine.Property_A_BAD9C7A7 = Speeds.FirstOrDefault(value => value > speed + 0.001, Math.Max(speed, Speeds[^1])); break;
                case ReplayAction.Restart: replayOrigin = null; replay.G(); replay.Property_b_F5B48BE5.Property_A_BAD9C7A7 = speed; break;
                case ReplayAction.Camera: CycleCamera(); break;
                case ReplayAction.ZoomIn: Zoom(0.85f); break;
                case ReplayAction.ZoomOut: Zoom(1 / 0.85f); break;
                case ReplayAction.Menu:
                    OpenMenu(replay);
                    overlay.ResetGesture();
                    return;
            }
        }
        var gesture = overlay.ConsumeGesture();
        if (Math.Abs(gesture.Zoom - 1) > 0.001f) Zoom(gesture.Zoom);
        if (gesture.Pan.LengthSquared() > 0.01f)
        {
            FreeCamera();
            var graphics = H.HR.Property_A_E2B82E37.Property_G_4844127B;
            var screen = graphics.Property_b_DF2C75F9;
            var origin = screen.a(Vector3.Zero);
            var x = screen.a(Vector3.UnitX) - origin;
            var y = screen.a(Vector3.UnitY) - origin;
            var determinant = x.X * y.Y - x.Y * y.X;
            if (Math.Abs(determinant) > 0.0001f)
            {
                var delta = gesture.Pan * new Vector2((float)graphics.Property_A_FFFB14E7 / viewport.Width, (float)graphics.Property_a_FFFB14E7 / viewport.Height);
                var world = new Vector3((delta.X * y.Y - delta.Y * y.X) / determinant, (delta.Y * x.X - delta.X * x.Y) / determinant, 0);
                CameraPosition.SetValue(replay, (Vector3)CameraPosition.GetValue(replay)! - world);
            }
        }
    }

    private void FreeCamera()
    {
        if ((L.LV.Type_02000767)CameraMode.GetValue(replay)! == L.LV.Type_02000767.CnE) return;
        CameraPosition.SetValue(replay, H.HR.Property_A_E2B82E37.Property_G_4844127B.Property_I_31103E28.Property_P_15B97E09);
        CameraMode.SetValue(replay, L.LV.Type_02000767.CnE);
    }

    private void Zoom(float multiplier)
    {
        FreeCamera();
        CameraZoom.SetValue(replay, Math.Clamp((float)CameraZoom.GetValue(replay)! * multiplier, 0.1f, 2));
    }

    private void CycleCamera()
    {
        var world = replay!.Property_H_F0E791FD.c<N.NV>();
        var trainCount = world?.CPA.Count ?? 0;
        var playerCount = world?.Property_aG_0D37B1DD.Count ?? 0;
        var mode = (L.LV.Type_02000767)CameraMode.GetValue(replay)!;
        var index = mode switch
        {
            L.LV.Type_02000767.CnE => 1,
            L.LV.Type_02000767.Cne => 2 + (int)TrainIndex.GetValue(replay)!,
            L.LV.Type_02000767.CnF => 2 + trainCount + (int)PlayerIndex.GetValue(replay)!,
            _ => 0
        };
        index = (index + 1) % (2 + trainCount + playerCount);
        if (index == 0) CameraMode.SetValue(replay, L.LV.Type_02000767.Cnd);
        else if (index == 1) FreeCamera();
        else if (index < 2 + trainCount) { CameraMode.SetValue(replay, L.LV.Type_02000767.Cne); TrainIndex.SetValue(replay, index - 2); }
        else { CameraMode.SetValue(replay, L.LV.Type_02000767.CnF); PlayerIndex.SetValue(replay, index - 2 - trainCount); }
    }

    public static void OpenMenu(L.LV current)
    {
        if (Parent.GetValue(current) is I.Ii parent) H.HR.Property_A_E2B82E37.Property_e_C9CF5C3F.A(parent);
        else I.IF.A(current, null!, current.Property_E_448CF9B1, true);
    }

    public void HideNativeHints(ReplayOverlay overlay)
    {
        if (!overlay.Active || !overlay.TouchEnabled || replay is null) return;
        savedFade = (bool)NativeFade.GetValue(replay)!;
        savedHints = (bool)NativeHints.GetValue(replay)!;
        NativeFade.SetValue(replay, false);
        NativeHints.SetValue(replay, true);
    }

    public void RestoreNativeHints()
    {
        if (savedFade is not { } fade || replay is null) return;
        NativeFade.SetValue(replay, fade);
        NativeHints.SetValue(replay, savedHints);
        savedFade = null;
    }
}
