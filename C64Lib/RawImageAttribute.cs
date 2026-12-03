using System;

namespace C64Lib
{
    // Embeds one full-colour picture (or part of one) made by
    // tools/c64img.py from an ordinary PNG: a rectangle of 8x8 cells, each
    // with its bitmap bytes and its own colours (video matrix byte + colour
    // RAM byte), compressed. Draw it with
    //
    //     C64.Screen.DrawImage(column, row, C64Address.FromLabel("img_<Label>"));
    //
    // Unlike RawBitmap (a one-colour stencil) an image brings its colours
    // with it, in multicolour (160x200, three colours per cell plus the
    // screen background) or hi-res (320x200, two colours per cell) -- the
    // screen must be in the matching ScreenMode. Cells the tool left out
    // (transparent in the PNG, or equal to its --base picture) are not
    // touched, so an image can be an overlay of any shape. An image made
    // with only some planes (--planes mc: colours without pixels) recolours
    // what is already on screen.
    //
    // Resource is an embedded binary resource (the tool's .img output);
    // Label becomes "img_<Label>" in the program. The stored size is at most
    // what the tool reports (typically a quarter to a half of the raw 10
    // bytes per cell): the compiler re-encodes a plane with ZX0 where that is
    // smaller, which only works for an image the full width of the screen
    // without transparent cells (data.asm's comment above each image shows
    // both sizes). ZX0 takes about twice as long to draw (a full-screen
    // picture: about half a second instead of a quarter): FastDecode = true
    // keeps the tool's own, faster stream, for a picture drawn often while
    // a program runs. Order is shared with the other Raw* attributes.
    //
    // UnderIoArea = true keeps the image out of program memory: it is loaded
    // in the gap below the program ($0810-$0FFF, about 2 KB for all such
    // images together) and copied at startup into the RAM under the I/O area
    // ($D000-$DFFF), after the [RawSprites] frames there. Only for programs
    // in the high graphics layout (bitmap graphics without double
    // buffering), and only for images without a colour RAM plane (hi-res, or
    // multicolour made with --planes bm), since DrawImage reads such an image
    // with the I/O area banked out.
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public class RawImageAttribute : Attribute
    {
        public RawImageAttribute()
        {
        }
        public string Resource { get; set; }
        public string Label { get; set; }
        public int Order { get; set; } = 255;
        public bool UnderIoArea { get; set; }
        public bool FastDecode { get; set; }
    }
}
