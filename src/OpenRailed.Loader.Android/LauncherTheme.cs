using global::Android.Graphics;
using global::Android.Graphics.Drawables;

namespace OpenRailed.Mobile;

internal static class LauncherTheme
{
    public static GradientDrawable RoundedBox(Color fill, Color? border, int cornerRadius, int borderWidth)
    {
        var drawable = new GradientDrawable();
        drawable.SetColor(fill);
        drawable.SetCornerRadius(cornerRadius);
        if (border.HasValue && borderWidth > 0) drawable.SetStroke(borderWidth, border.Value);
        return drawable;
    }

    public static Drawable ActiveTabDrawable(Color fill, Color accentBar, int cornerRadius, int barWidth)
    {
        var baseLayer = RoundedBox(fill, null, cornerRadius, 0);
        var indicator = new GradientDrawable();
        indicator.SetColor(accentBar);
        indicator.SetCornerRadius(barWidth);
        var layers = new LayerDrawable([baseLayer, indicator]);
        layers.SetLayerWidth(1, barWidth);
        layers.SetLayerInset(1, barWidth, cornerRadius / 2, 0, cornerRadius / 2);
        return layers;
    }
}
