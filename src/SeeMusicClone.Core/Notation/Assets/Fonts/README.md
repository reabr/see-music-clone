# Bundled music font

`Bravura.otf` here is copied next to the app as `Fonts\Bravura.otf` and used for the notation
glyphs of the sheet-music panel (live view and exported video overlay): clefs, key-signature
sharps and flats, accidentals and the tempo mark's quarter note. It is a SMuFL font
(https://w3c.github.io/smufl/latest/): 1 em = 4 staff spaces, the baseline sits on the staff
line or space the glyph belongs to, and the leftmost ink point is at x = 0.

Source: Bravura (https://github.com/steinbergmedia/bravura, tag `bravura-1.482`, commit
`37b19437`), Copyright © 2015 Steinberg Media Technologies GmbH, released under the SIL Open
Font License 1.1. See `LICENSE.txt` (the font's OFL text, with the Reserved Font Name
"Bravura"; keep the name and licence if the file is replaced).

`SheetMusicFont` in `src/SeeMusicClone.Core/Notation/SheetMusicFont.cs` finds the file and lists
the SMuFL code points. When the file is missing the sheet views fall back to Segoe UI Symbol.
