using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace OpenRailed.Mobile;

internal sealed class MobileBranding : IDisposable
{
    private readonly Texture2D image;
    private readonly SpriteBatch batch;

    public MobileBranding(GraphicsDevice graphics, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        image = Texture2D.FromStream(graphics, stream);
        batch = new SpriteBatch(graphics);
    }

    public bool Prepare()
    {
        var visible = false;
        foreach (var world in H.HR.Property_A_E2B82E37.Property_ak_C41551E4)
            foreach (var menu in world.D<O.Op>())
            {
                if (!menu.Property_Bl_448CF9B1) continue;
                visible = true;
                foreach (var letter in menu.w<O.Or>()) letter.Method_0600441F(false);
            }
        return visible;
    }

    public void Draw(SpriteFont font)
    {
        var viewport = batch.GraphicsDevice.Viewport;
        var size = (int)(viewport.Height * 0.38f);
        var bounds = new Rectangle((viewport.Width - size) / 2, (int)(viewport.Height * 0.15f), size, size);
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(image, bounds, Color.White);
        var text = "OPENRAILED";
        var measured = font.MeasureString(text);
        var scale = size * 0.95f / Math.Max(1, measured.X);
        batch.DrawString(font, text, new Vector2(viewport.Width / 2f - measured.X * scale / 2, bounds.Bottom + 8), Color.White, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        batch.End();
    }

    public void Dispose()
    {
        batch.Dispose();
        image.Dispose();
    }
}
