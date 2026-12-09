using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input.Touch;
using OpenRailed.Mobile;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class ReplayOverlayTests
{
    private readonly ReplayOverlay replay = new();
    private readonly Viewport viewport = new(0, 0, 1280, 720);
    private void Frame(params TouchLocation[] touches) => replay.Process(new TouchCollection(touches), viewport);

    public ReplayOverlayTests() { replay.SetActive(true); Frame(); }

    [Fact]
    public void TransportTouchNeverBecomesCameraPan()
    {
        var button = replay.Buttons[ReplayAction.TogglePlayback];
        var center = new Vector2(button.Center.X, button.Center.Y);
        Frame(new TouchLocation(1, TouchLocationState.Pressed, center));
        Frame(new TouchLocation(1, TouchLocationState.Moved, center + new Vector2(120, 0)));
        Assert.True(replay.TryAction(out var action));
        Assert.Equal(ReplayAction.TogglePlayback, action);
        Assert.False(replay.TryAction(out _));
        Assert.Equal(Vector2.Zero, replay.ConsumeGesture().Pan);
    }

    [Fact]
    public void DragAndPinchHaveNoJumpsWhenFingerCountChanges()
    {
        var origin = new Vector2(500, 300);
        Frame(new TouchLocation(1, TouchLocationState.Pressed, origin));
        Frame(new TouchLocation(1, TouchLocationState.Moved, origin + new Vector2(20, 0)));
        Assert.Equal(new Vector2(20, 0), replay.ConsumeGesture().Pan);
        Frame(new TouchLocation(1, TouchLocationState.Moved, origin), new TouchLocation(2, TouchLocationState.Pressed, origin + new Vector2(100, 0)));
        Frame(new TouchLocation(1, TouchLocationState.Moved, origin), new TouchLocation(2, TouchLocationState.Moved, origin + new Vector2(200, 0)));
        Assert.Equal(0.5f, replay.ConsumeGesture().Zoom);
        Frame(new TouchLocation(1, TouchLocationState.Moved, origin));
        Assert.Equal(Vector2.Zero, replay.ConsumeGesture().Pan);
    }

    [Fact]
    public void SceneExitClearsActionsAndGestureState()
    {
        var button = replay.Buttons[ReplayAction.Restart];
        Frame(new TouchLocation(1, TouchLocationState.Pressed, new Vector2(button.Center.X, button.Center.Y)));
        replay.SetActive(false);
        Assert.False(replay.TryAction(out _));
        Assert.Equal((Vector2.Zero, 1f), replay.ConsumeGesture());
    }

    [Theory]
    [InlineData(800, 480)]
    [InlineData(2772, 1280)]
    public void TransportFitsSmallAndWideScreens(int width, int height)
    {
        replay.Process(new TouchCollection(), new Viewport(0, 0, width, height));
        foreach (var button in replay.Buttons.Values)
        {
            Assert.InRange(button.Left, 0, width);
            Assert.InRange(button.Right, 0, width);
            Assert.InRange(button.Bottom, 0, height);
        }
    }
}
