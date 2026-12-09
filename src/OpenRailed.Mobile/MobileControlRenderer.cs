using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using OpenRailed.Core.Input;

namespace OpenRailed.Mobile;

internal sealed class MobileControlRenderer : IDisposable
{
    private readonly SpriteBatch batch;
    private readonly Texture2D pixel;
    private readonly Texture2D circle;
    private static readonly Color Ink = new(39, 36, 34);
    private static readonly Color Edge = new(222, 204, 162);
    private static readonly Color Wood = new(101, 80, 57);
    private static readonly Color Accent = new(230, 164, 66);
    private static readonly Color Text = new(255, 246, 223);
    private float elementOpacity = 1;
    private bool editing;

    public MobileControlRenderer(GraphicsDevice graphics)
    {
        batch = new SpriteBatch(graphics);
        pixel = new Texture2D(graphics, 1, 1);
        pixel.SetData([Color.White]);
        circle = new Texture2D(graphics, 256, 256);
        var mask = new Color[256 * 256];
        for (var y = 0; y < 256; y++)
            for (var x = 0; x < 256; x++)
            {
                var distance = new Vector2(x - 127.5f, y - 127.5f).Length();
                mask[y * 256 + x] = Color.White * Math.Clamp(128 - distance, 0, 1);
            }
        circle.SetData(mask);
    }

    public void Draw(MobileTouchController controls, SpriteFont font, MobileOverlay? overlay = null, string fpsText = "-- FPS")
    {
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        editing = overlay?.IsEditing == true;
        elementOpacity = 1;
        if (overlay?.Replay.Active == true && !editing)
        {
            DrawReplay(overlay.Replay, font, overlay.ShowFps ? fpsText : null);
            batch.End();
            return;
        }
        if (editing || overlay?.WheelOpen == true) Fill(batch.GraphicsDevice.Viewport.Bounds, Color.Black * 0.35f);
        if (overlay?.WheelOpen == true)
        {
            Tool(overlay.EditBounds, "EDIT", font);
            DrawWheel(overlay, font);
            if (overlay.ShowFps) Button(overlay.FpsAnchor, fpsText, font, false);
            batch.End();
            return;
        }
        if (overlay?.TouchControlsEnabled != false)
        {
        Button(controls.InteractButton, controls.MenuMode ? "OK" : "USE", font, true);
        if (controls.ShowBackButton || editing) Button(controls.BackButton, "BACK", font, false);
        Button(controls.DashButton, controls.MenuMode ? "DOWN" : "DASH", font, false);
        if (controls.ShowPauseButton || editing)
        {
            var pause = controls.PauseButton;
            elementOpacity = Opacity(pause.Opacity);
            var pauseRadius = Math.Max(editing ? 18 : 0, pause.Radius);
            var bounds = Plate(pause.Center, pauseRadius * 1.55f, pauseRadius * 1.2f, pause.IsPressed, false);
            var bar = Math.Max(3, bounds.Height / 8);
            Fill(new Rectangle(bounds.Center.X - bar * 2, bounds.Y + bounds.Height / 4, bar, bounds.Height / 2), Text);
            Fill(new Rectangle(bounds.Center.X + bar, bounds.Y + bounds.Height / 4, bar, bounds.Height / 2), Text);
        }
        var stick = controls.Joystick;
        elementOpacity = Opacity(controls.JoystickOpacity);
        var center = stick.IsActive ? stick.Origin : controls.NavigationCenter;
        var radius = Math.Min(Math.Max(editing ? 20 : 0, stick.MaxRadius), Math.Max(batch.GraphicsDevice.Viewport.Width, batch.GraphicsDevice.Viewport.Height) * 4f);
        Disc(center + new Vector2(0, 4), radius, Color.Black * 0.35f);
        Disc(center, radius, Edge * 0.8f);
        Disc(center, radius * 0.95f, Wood * 0.8f);
        Disc(center, radius * 0.89f, Ink * 0.8f);
        var arrowDistance = radius * 0.63f;
        var arrowSize = Math.Max(1, (int)(radius / 28));
        Arrow(center - new Vector2(0, arrowDistance), 0, arrowSize);
        Arrow(center + new Vector2(arrowDistance, 0), 1, arrowSize);
        Arrow(center + new Vector2(0, arrowDistance), 2, arrowSize);
        Arrow(center - new Vector2(arrowDistance, 0), 3, arrowSize);
        var knob = stick.IsActive ? stick.KnobPosition : center;
        Disc(knob + new Vector2(0, 3), radius * 0.33f, Color.Black * 0.35f);
        Disc(knob, radius * 0.33f, Accent);
        Disc(knob, radius * 0.28f, stick.IsActive ? Wood : Ink);
        }
        if (overlay is not null)
        {
            if (overlay.ShowFps || editing) Button(overlay.FpsAnchor, fpsText, font, false);
            if (overlay.TouchControlsEnabled)
            {
            if (overlay.ShowSkinButtons || editing)
            {
                Button(overlay.PreviousSkinButton, "< SKIN", font, false);
                Button(overlay.NextSkinButton, "SKIN >", font, false);
            }
            if (overlay.ShowEmoteButton || controls.ShowPauseButton || editing)
            {
                Button(overlay.EmoteButton, "EMOTE", font, overlay.WheelOpen);
                Button(overlay.PingButton, "PING", font, overlay.PingButton.IsPressed);
            }
            }
            elementOpacity = 1;
            Tool(overlay.EditBounds, editing ? "SAVE" : "EDIT", font, editing);
            if (editing) DrawEditor(overlay, controls, font);
            else if (overlay.WheelOpen) DrawWheel(overlay, font);
        }
        elementOpacity = 1;
        batch.End();
    }

    private void DrawReplay(ReplayOverlay replay, SpriteFont font, string? fps)
    {
        if (!replay.Visible)
        {
            Tool(replay.Toggle, "SHOW HUD", font);
            return;
        }
        Bevel(replay.Header, 4, Ink * 0.94f);
        var center = replay.Header;
        center.Inflate(-replay.Toggle.Width - 8, 0);
        Label(center, "REPLAY  |  " + replay.Time + "  |  " + replay.SpeedLabel, font, 0.55f);
        if (replay.TouchEnabled)
        {
            Tool(replay.Toggle, "HIDE HUD", font);
            Bevel(replay.Transport, 5, Ink * 0.93f);
            foreach (var pair in replay.Buttons)
            {
                var label = pair.Key switch
                {
                    ReplayAction.Slower => "SLOWER", ReplayAction.Faster => "FASTER",
                    ReplayAction.TogglePlayback => replay.Speed > 0 ? "PAUSE" : "PLAY",
                    ReplayAction.NormalSpeed => "1x", ReplayAction.Restart => "RESTART",
                    ReplayAction.Camera => "CAM: " + replay.CameraName,
                    ReplayAction.ZoomOut => "-", ReplayAction.ZoomIn => "+", _ => "MENU"
                };
                Tool(pair.Value, label, font, pair.Key == ReplayAction.TogglePlayback);
            }
        }
        var hint = replay.Error ?? (replay.TouchEnabled ? "DRAG TO PAN  |  PINCH TO ZOOM" : "REPLAY CONTROLS: GAMEPAD / KEYBOARD");
        if (fps is not null) hint += "  |  " + fps;
        var bounds = new Rectangle(replay.Header.X, replay.Header.Bottom + 6, replay.Header.Width, 24);
        Label(bounds, hint, font, 0.65f);
    }

    private void Button(TouchCircleButton button, string label, SpriteFont font, bool primary)
    {
        elementOpacity = Opacity(button.Opacity);
        var radius = Math.Max(editing ? 18 : 0, button.Radius);
        var bounds = Plate(button.Center, radius * 1.55f, radius * 1.2f, button.IsPressed, primary);
        Label(bounds, label, font);
    }

    private void Label(Rectangle bounds, string label, SpriteFont font, float height = 0.44f)
    {
        var measured = font.MeasureString(label);
        var scale = Math.Min(bounds.Width * 0.90f / Math.Max(1, measured.X), bounds.Height * height / Math.Max(1, measured.Y));
        var position = new Vector2(bounds.Center.X, bounds.Center.Y) - measured * scale * 0.5f;
        position = new Vector2(MathF.Round(position.X), MathF.Round(position.Y));
        batch.DrawString(font, label, position + Vector2.One * 2, Ink * elementOpacity, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        batch.DrawString(font, label, position, Text * elementOpacity, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    private void Tool(Rectangle bounds, string label, SpriteFont font, bool primary = false)
    {
        Plate(new Vector2(bounds.Center.X, bounds.Center.Y), bounds.Width, bounds.Height, false, primary);
        Label(bounds, label, font, 0.55f);
    }

    private void DrawEditor(MobileOverlay overlay, MobileTouchController controls, SpriteFont font)
    {
        Tool(overlay.CancelBounds, "CANCEL", font);
        Tool(overlay.ResetBounds, "RESET", font);
        Tool(overlay.NextBounds, "NEXT", font);
        var radius = Math.Min(Math.Max(20, overlay.Radius(overlay.Selected, controls) * 1.15f), Math.Max(batch.GraphicsDevice.Viewport.Width, batch.GraphicsDevice.Viewport.Height) * 4f);
        var center = overlay.Center(overlay.Selected, controls);
        var selection = new Rectangle((int)(center.X - radius), (int)(center.Y - radius), (int)(radius * 2), (int)(radius * 2));
        Fill(new Rectangle(selection.X, selection.Y, selection.Width, 2), Accent);
        Fill(new Rectangle(selection.X, selection.Bottom - 2, selection.Width, 2), Accent);
        Fill(new Rectangle(selection.X, selection.Y, 2, selection.Height), Accent);
        Fill(new Rectangle(selection.Right - 2, selection.Y, 2, selection.Height), Accent);
        var panel = overlay.EditorPanel;
        Bevel(panel, 6, Ink * 0.97f);
        Label(new Rectangle(panel.X + 8, panel.Y + 4, panel.Width - 16, 24), $"{overlay.Selected} - DRAG TO MOVE", font, 0.72f);
        Tool(overlay.SizeDecrease, "SIZE -", font);
        Tool(overlay.SizeIncrease, "SIZE +", font);
        Tool(overlay.OpacityDecrease, "OPACITY -", font);
        Tool(overlay.OpacityIncrease, "OPACITY +", font);
        if (overlay.SaveError is not null) Label(new Rectangle(panel.X, panel.Y - 28, panel.Width, 24), overlay.SaveError, font);
    }

    private float Opacity(float value) => editing ? Math.Max(0.4f, value) : value;

    private void Disc(Vector2 center, float radius, Color color)
    {
        batch.Draw(circle, center, null, color * elementOpacity, 0, new Vector2(128), radius / 128, SpriteEffects.None, 0);
    }

    private void DrawWheel(MobileOverlay overlay, SpriteFont font)
    {
        var size = overlay.WheelRadius * 0.49f;
        for (var index = 0; index < 8; index++)
        {
            var center = overlay.WheelItemCenter(index);
            Plate(center, size, size, index == overlay.WheelSelection, index == overlay.WheelSelection);
            var image = H.HR.Property_A_E2B82E37.Property_F_09BE72A5.B("Emoji/" + MobileEmoteBindings.Name(overlay.EmoteDevice, overlay.BotCommands, index, overlay.WheelPage));
            var texture = image.Property_A_FFED9669;
            var uv = image.Property_D_CE4D479B;
            var extent = image.Property_d_CE4D479B;
            var source = new Rectangle((int)MathF.Round(uv.X * texture.Width), (int)MathF.Round(uv.Y * texture.Height),
                (int)MathF.Round(extent.X * texture.Width), (int)MathF.Round(extent.Y * texture.Height));
            var iconSize = size * 0.77f;
            var factor = Math.Min(iconSize / Math.Max(1, source.Width), iconSize / Math.Max(1, source.Height));
            var destination = new Rectangle((int)(center.X - source.Width * factor / 2), (int)(center.Y - source.Height * factor / 2),
                (int)(source.Width * factor), (int)(source.Height * factor));
            batch.Draw(texture, destination, source, Color.White);
        }
        var page = overlay.WheelPage switch { 1 => "FACES", 2 => "SIGNS", _ => overlay.BotCommands ? "COMMANDS" : "ITEMS" };
        var bounds = Plate(overlay.WheelCenter, overlay.WheelRadius * 0.78f, overlay.WheelRadius * 0.5f, false, true);
        Label(bounds, page, font);
        Label(new Rectangle((int)(overlay.WheelCenter.X - overlay.WheelRadius), (int)(overlay.WheelCenter.Y + overlay.WheelRadius * 1.35f), (int)(overlay.WheelRadius * 2), 24), "TAP CENTER: PAGE", font, 0.7f);
    }

    private Rectangle Plate(Vector2 center, float width, float height, bool pressed, bool primary, float opacity = 0.94f)
    {
        var maximum = Math.Max(batch.GraphicsDevice.Viewport.Width, batch.GraphicsDevice.Viewport.Height) * 4f;
        width = Math.Clamp(width, 1, maximum);
        height = Math.Clamp(height, 1, maximum);
        var border = Math.Max(2, (int)(height / 20));
        var bounds = new Rectangle((int)(center.X - width / 2), (int)(center.Y - height / 2) + (pressed ? border : 0), (int)width, (int)height);
        var shadow = bounds;
        shadow.Offset(0, border * 2);
        Bevel(shadow, border * 2, Color.Black * 0.4f);
        Bevel(bounds, border * 2, Ink * opacity);
        var rim = bounds;
        rim.Inflate(-border, -border);
        Bevel(rim, border, (primary ? Accent : Edge) * opacity);
        var face = rim;
        face.Inflate(-border, -border);
        Bevel(face, border, (pressed ? Wood : Ink) * opacity);
        Fill(new Rectangle(face.X + border, face.Y, Math.Max(1, face.Width - border * 2), border), (pressed ? Accent : Wood) * opacity);
        return bounds;
    }

    private void Arrow(Vector2 center, int direction, int unit)
    {
        for (var row = 0; row < 5; row++)
        {
            var across = (row * 2 + 1) * unit;
            var offset = (row - 2) * unit;
            var rectangle = direction switch
            {
                0 => new Rectangle((int)center.X - row * unit, (int)center.Y + offset, across, unit),
                1 => new Rectangle((int)center.X - offset, (int)center.Y - row * unit, unit, across),
                2 => new Rectangle((int)center.X - row * unit, (int)center.Y - offset, across, unit),
                _ => new Rectangle((int)center.X + offset, (int)center.Y - row * unit, unit, across)
            };
            Fill(rectangle, Edge * 0.8f);
        }
    }

    private void Bevel(Rectangle bounds, int cut, Color color)
    {
        Fill(new Rectangle(bounds.X + cut, bounds.Y, bounds.Width - cut * 2, bounds.Height), color);
        Fill(new Rectangle(bounds.X, bounds.Y + cut, bounds.Width, bounds.Height - cut * 2), color);
    }

    private void Fill(Rectangle bounds, Color color)
    {
        if (bounds.Width > 0 && bounds.Height > 0) batch.Draw(pixel, bounds, color * elementOpacity);
    }

    public void Dispose()
    {
        batch.Dispose();
        pixel.Dispose();
        circle.Dispose();
    }
}
