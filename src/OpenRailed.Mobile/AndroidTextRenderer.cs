using global::Android.Graphics;
using Microsoft.Xna.Framework.Graphics;
using XnaColor = Microsoft.Xna.Framework.Color;
using Path = System.IO.Path;

namespace OpenRailed.Mobile;

internal sealed class AndroidTextRenderer : IDisposable
{
    private readonly Typeface normalFont;
    private readonly Typeface pixelFont;

    public AndroidTextRenderer(string contentDirectory)
    {
        normalFont = Typeface.CreateFromFile(Path.Combine(contentDirectory, "fonts/NotoSansCJKjp-Bold.otf"))!;
        pixelFont = Typeface.CreateFromFile(Path.Combine(contentDirectory, "fonts/m6x11ed.ttf"))!;
    }

    public Texture2D Render(string text, bool pixelated)
    {
        if (pixelated && text.Any(character => character > 255 || char.IsControl(character)))
        {
            pixelated = false;
        }
        using var paint = new Paint
        {
            AntiAlias = !pixelated,
            Color = global::Android.Graphics.Color.White,
            TextSize = 45
        };
        paint.SetTypeface(pixelated ? pixelFont : normalFont);
        using var bounds = new Rect();
        paint.GetTextBounds(text, 0, text.Length, bounds);
        var width = Math.Max(1, (int)Math.Ceiling(paint.MeasureText(text)) + 2);
        var height = Math.Max(1, bounds.Height() + 2);
        using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
        using (var canvas = new Canvas(bitmap))
        {
            canvas.DrawColor(global::Android.Graphics.Color.Transparent);
            canvas.DrawText(text, 1, 1 - bounds.Top, paint);
        }
        var pixels = new int[width * height];
        bitmap.GetPixels(pixels, 0, width, 0, 0, width, height);
        var data = new XnaColor[pixels.Length];
        for (var index = 0; index < pixels.Length; index++)
        {
            var alpha = (byte)((uint)pixels[index] >> 24);
            data[index] = new XnaColor(alpha, alpha, alpha, alpha);
        }
        var texture = new Texture2D(H.HR.Property_A_E2B82E37.Property_h_4F5CCFB1, width, height);
        texture.SetData(data);
        return texture;
    }

    public void Dispose()
    {
        normalFont.Dispose();
        pixelFont.Dispose();
    }
}
