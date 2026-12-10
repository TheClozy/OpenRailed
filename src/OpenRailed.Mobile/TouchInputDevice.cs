using h;
using i;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using OpenRailed.Core.Input;

namespace OpenRailed.Mobile;

internal sealed class TouchInputDevice : iZ, IDisposable
{
    private readonly MobileTouchController controls;
    private readonly Action<float, float> vibrate;
    private readonly iz state = new(iz.Button.None, 0, Vector2.Zero);
    private readonly l.lA glyphs = new();
    private iz.Button previousDirections;
    private double nextRepeat;
    private readonly Dictionary<string, ht> touchGlyphs = new(StringComparer.Ordinal);
    private readonly List<Texture2D> glyphTextures = new();
    private bool pendingBack;
    private readonly MobileOverlay? overlay;

    public void RequestBack() => pendingBack = true;

    public TouchInputDevice(MobileTouchController controls, Action<float, float> vibrate, MobileOverlay? overlay = null)
    {
        this.controls = controls;
        this.vibrate = vibrate;
        this.overlay = overlay;
        if (overlay is not null) overlay.EmoteDevice = this;
    }

    public override bool Property_A_448CF9B1 => false;
    public override bool Property_a_448CF9B1 => true;
    public override bool Property_F_448CF9B1 => false;
    public override object b() => "AndroidTouch";
    public override int C() => 9;
    public override iz D() => state;
    public override string d() => "Touch";
    public override ht A(iz.Button button)
    {
        var label = button switch
        {
            iz.Button.MainAction or iz.Button.Join => "USE",
            iz.Button.MenuAccept => "OK",
            iz.Button.SecondaryAction => "USE",
            iz.Button.MenuBack or iz.Button.TextInputBack => "BACK",
            iz.Button.Dash => "DASH",
            iz.Button.Menu => "MENU",
            iz.Button.Help => "HELP",
            iz.Button.EmojiTrigger or iz.Button.EmojiTrigger2 or iz.Button.EmojiTrigger3 => "EMOTE",
            iz.Button.EmojiModifier or iz.Button.EmojiModifier2 => "PAGE",
            iz.Button.PingStart => "PING",
            iz.Button.PingAccept => "USE",
            iz.Button.PingCancel => "DASH",
            iz.Button.PingLeft => "LEFT",
            iz.Button.PingRight => "RIGHT",
            iz.Button.PingUp => "UP",
            iz.Button.PingDown => "DOWN",
            iz.Button.PingMove => "DRAG",
            iz.Button.MenuUp or iz.Button.GameUp => "UP",
            iz.Button.MenuDown or iz.Button.GameDown => "DOWN",
            iz.Button.MenuLeft or iz.Button.GameLeft => "LEFT",
            iz.Button.MenuRight or iz.Button.GameRight => "RIGHT",
            iz.Button.Move => "DRAG",
            iz.Button.ChangeCharacter1 => "NEXT SKIN",
            iz.Button.ChangeCharacter2 => "PREV SKIN",
            _ => null
        };
        if (label is null)
        {
            var directions = iz.Button.MenuUp | iz.Button.MenuDown | iz.Button.MenuLeft | iz.Button.MenuRight
                | iz.Button.GameUp | iz.Button.GameDown | iz.Button.GameLeft | iz.Button.GameRight;
            if (button != iz.Button.None && (button & ~directions) == iz.Button.None) label = "SWIPE";
            else return glyphs.A(button);
        }
        if (!touchGlyphs.TryGetValue(label, out var glyph))
        {
            var texture = I.In.axh.A(label, true);
            glyphTextures.Add(texture);
            var image = new K.KH(texture, false);
            glyph = new ht(Math.Clamp((texture.Width + texture.Height - 1) / texture.Height, 1, 4), Enumerable.Repeat(image, 10).ToArray());
            touchGlyphs.Add(label, glyph);
        }
        return glyph;
    }

    public override List<ht> a(iz.Button button) => [A(button)];
    public override void A(iz.Button button, bool toggle, Action callback) => glyphs.A(button, toggle, callback);
    public override void A(float left, float right) => vibrate(left, right);

    protected override void A(GameTime time, hB keyboard)
    {
        var direction = controls.Joystick.Direction;
        var movement = new Vector2(direction.X, -direction.Y);
        var buttons = iz.Button.None;
        if (controls.IsInteractHeld) buttons |= iz.Button.MainAction | iz.Button.MenuAccept | iz.Button.Join | iz.Button.PingAccept;
        if (controls.ShowBackButton && controls.BackButton.IsPressed) buttons |= iz.Button.MenuBack | iz.Button.TextInputBack;
        if (controls.DashButton.IsPressed) buttons |= controls.MenuMode ? iz.Button.GameDown | iz.Button.MenuDown : iz.Button.Dash | iz.Button.PingCancel;
        if (controls.ShowPauseButton && controls.PauseButton.IsPressed) buttons |= iz.Button.Menu;
        if (pendingBack)
        {
            buttons |= controls.ShowPauseButton ? iz.Button.Menu : iz.Button.MenuBack | iz.Button.TextInputBack;
            pendingBack = false;
        }
        if (movement.X < -0.08f) buttons |= iz.Button.GameLeft | iz.Button.MenuLeft | iz.Button.PingLeft;
        if (movement.X > 0.08f) buttons |= iz.Button.GameRight | iz.Button.MenuRight | iz.Button.PingRight;
        if (movement.Y < -0.08f) buttons |= iz.Button.GameDown | iz.Button.MenuDown | iz.Button.PingDown;
        if (movement.Y > 0.08f) buttons |= iz.Button.GameUp | iz.Button.MenuUp | iz.Button.PingUp;
        var swipe = controls.SwipeNavigation;
        var swipeButtons = iz.Button.None;
        if (swipe.X < 0) swipeButtons |= iz.Button.MenuLeft | iz.Button.GameLeft;
        if (swipe.X > 0) swipeButtons |= iz.Button.MenuRight | iz.Button.GameRight;
        if (swipe.Y < 0) swipeButtons |= iz.Button.MenuUp | iz.Button.GameUp;
        if (swipe.Y > 0) swipeButtons |= iz.Button.MenuDown | iz.Button.GameDown;
        buttons |= swipeButtons;
        if (overlay is not null)
        {
            if (overlay.PingButton.IsPressed) buttons |= iz.Button.PingStart;
            var skin = overlay.ConsumeSkinChange();
            if (skin != 0) buttons |= skin > 0 ? iz.Button.ChangeCharacter1 : iz.Button.ChangeCharacter2;
            if (overlay.WheelOpen)
            {
                movement = Vector2.Zero;
                buttons = iz.Button.EmojiTrigger;
                if (overlay.WheelPage == 1) buttons |= iz.Button.EmojiModifier;
                if (overlay.WheelPage == 2) buttons |= iz.Button.EmojiModifier2;
            }
            var choice = overlay.ConsumeChoice();
            if (choice.Index >= 0)
            {
                buttons = iz.Button.EmojiTrigger | MobileEmoteBindings.Buttons(choice.Index, choice.Page);
                movement = Vector2.Zero;
            }
        }
        if (!Property_f_448CF9B1 && (buttons != iz.Button.None || movement != Vector2.Zero))
        {
            Property_A_26DD2B39 = true;
            H.HR.Property_A_E2B82E37.Property_ak_C41551E4.LastOrDefault()?.c<N.Nj>()?.a(null);
        }
        state.A(buttons, 0, movement, movement, time, false);
        var directions = buttons & (iz.Button.MenuLeft | iz.Button.MenuRight | iz.Button.MenuUp | iz.Button.MenuDown
            | iz.Button.GameLeft | iz.Button.GameRight | iz.Button.GameUp | iz.Button.GameDown);
        var now = time.TotalGameTime.TotalSeconds;
        if (directions != previousDirections)
        {
            nextRepeat = now + 0.3;
            previousDirections = directions;
        }
        else if (directions != iz.Button.None && now >= nextRepeat)
        {
            state.Property_a_E26A4CDC = state.Property_B_07403E5C | directions;
            nextRepeat = now + 0.1;
        }
        if (swipeButtons != iz.Button.None) state.Property_a_E26A4CDC = state.Property_B_07403E5C | swipeButtons;
    }

    protected override void c() => e();

    public override void e()
    {
        controls.Reset();
        previousDirections = iz.Button.None;
        nextRepeat = 0;
        pendingBack = false;
        state.A(iz.Button.None, 0, Vector2.Zero, Vector2.Zero, new GameTime(), false);
        glyphs.e();
    }

    protected override void A(out iZ first, out iZ second) => throw new NotSupportedException("A touchscreen is a single input device.");

    public void Dispose()
    {
        e();
        foreach (var texture in glyphTextures) texture.Dispose();
        glyphTextures.Clear();
        touchGlyphs.Clear();
    }
}
