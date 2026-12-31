using OpenTK;
using osum.Graphics;
using osum.Graphics.Sprites;

namespace Osuld;

// Retain the title and animation. Stretch the gap between the two original
// inscriptions under the library controls so the second one isn't half hidden.
internal sealed class LibraryHeader() : pSprite(TextureManager.Load(OsuTexture.songselect_header), Vector2.Zero)
{
    public override bool Draw()
    {
        if (Alpha <= 0 || Bypass) return false;
        const int split = 610;
        var source = TextureRectangle;
        Texture.TextureGl.Draw(FieldPosition, OriginVector, AlphaAppliedColour, FieldScale, Rotation,
            new Box2(source.Left, source.Top, source.Left + split, source.Bottom));
        float stretch = (DrawWidth - split + 1) / 80f;
        Texture.TextureGl.Draw(FieldPosition, new Vector2(-(split-1)/stretch, 0), AlphaAppliedColour,
            new Vector2(FieldScale.X * stretch, FieldScale.Y), Rotation,
            new Box2(source.Left + split, source.Top, source.Left + split + 80, source.Bottom));
        return true;
    }
}
