using System.Collections.Concurrent;
using I;
using P;
using Microsoft.Xna.Framework.Input;

namespace OpenRailed.Runtime.Compatibility;

public sealed class NativeSessionField : p.pC
{
    private readonly ConcurrentQueue<char> characters = new();
    private bool editing;
    private bool keyboardSeen;

    public NativeSessionField(string initial) : base(initial) { }

    protected override void a(Io context, PK player)
    {
        base.a(context, player);
        if (editing || player.Property_BG_A04EB255?.b() is not string id || id != "AndroidTouch") return;
        editing = true;
        keyboardSeen = false;
        TextInputEXT.TextInput += OnCharacter;
        TextInputEXT.StartTextInput();
    }

    private void OnCharacter(char character) => characters.Enqueue(character);

    public override void A(Io context)
    {
        if (editing)
        {
            while (characters.TryDequeue(out var character))
            {
                if (!editing) break;
                if (character is '\r' or '\n') a(context, false);
                else if (character == '\b') base.G(context);
                else if (character is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F' or 'x' or 'X') base.A(context, char.ToLowerInvariant(character).ToString());
            }
            var shown = TextInputEXT.IsScreenKeyboardShown();
            if (shown) keyboardSeen = true;
            else if (keyboardSeen) a(context, false);
        }
        base.A(context);
        if (editing && !Property_aV_448CF9B1) StopInput();
    }

    protected override void A(Io context, string value) { if (!editing) base.A(context, value); }
    protected override void G(Io context) { if (!editing) base.G(context); }

    protected override void a(Io context, bool cancel = false)
    {
        if (!cancel && SessionCodeInput.TryNormalize(ckR, out var room)) ckR = room + "x";
        StopInput();
        base.a(context, cancel);
    }

    private void StopInput()
    {
        if (!editing) return;
        editing = false;
        TextInputEXT.TextInput -= OnCharacter;
        TextInputEXT.StopTextInput();
        while (characters.TryDequeue(out _)) { }
    }

    public override void m() { StopInput(); base.m(); }
}
