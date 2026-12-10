using System;
using System.Collections.Concurrent;
using I;
using P;
using Microsoft.Xna.Framework.Input;

namespace OpenRailed.Runtime.Compatibility;

public static class NativeSeedInput
{
    private static readonly ConcurrentQueue<char> characters = new();
    private static p.pa? active;
    private static bool keyboardSeen;

    public static void Begin(p.pa field, PK player, bool activeEditing)
    {
        if (!activeEditing || player?.Property_BG_A04EB255?.b() is not string id || id != "AndroidTouch") return;
        if (ReferenceEquals(active, field)) return;
        if (active is not null) Stop(active);
        active = field;
        keyboardSeen = false;
        TextInputEXT.TextInput += OnCharacter;
        TextInputEXT.StartTextInput();
    }

    private static void OnCharacter(char character) => characters.Enqueue(character);

    public static void Update(p.pa field, bool activeEditing, Action<string> append, Action backspace, Action<bool> finish)
    {
        if (!ReferenceEquals(active, field)) return;
        if (!activeEditing)
        {
            Stop(field);
            return;
        }
        while (characters.TryDequeue(out var character))
        {
            if (!ReferenceEquals(active, field)) break;
            if (character is '\r' or '\n')
            {
                finish(false);
                Stop(field);
                return;
            }
            if (character == '\b') backspace();
            else if ((char.IsLetterOrDigit(character) && character < '\u0080') || character is '+' or '-') append(character.ToString());
        }
        var shown = TextInputEXT.IsScreenKeyboardShown();
        if (shown) keyboardSeen = true;
        else if (keyboardSeen)
        {
            finish(false);
            Stop(field);
        }
    }

    public static void Sync(p.pa field, bool activeEditing)
    {
        if (ReferenceEquals(active, field) && !activeEditing) Stop(field);
    }

    public static void Stop(p.pa? field)
    {
        if (field is null || !ReferenceEquals(active, field)) return;
        active = null;
        keyboardSeen = false;
        TextInputEXT.TextInput -= OnCharacter;
        TextInputEXT.StopTextInput();
        while (characters.TryDequeue(out _)) { }
    }
}
