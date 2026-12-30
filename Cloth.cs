using BattleheartMods;
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Finds the main colour of an armour's picture and gives it a new one the way the game's own variants are
/// made: from shadow to highlight in four shades. Skin, belts and metal trimmings keep their colours.
/// </summary>
public class Cloth
{
    private const float Grey = .28f; // less colourful than this counts as grey
    private const float Dark = .1f; // too dark to tell its colour
    private const int Yellow = 6; // where leather ends and yellow cloth begins, in steps of six degrees
    private const int Smooth = 9; // neighbours that differ by no more than this are the same piece
    private const float Clear = 30; // with this much between its strongest and weakest part, a colour is beyond doubt
    private const int Edge = 2; // how many votes a sure neighbour has

    private class Piece
    {
        public int Begin, Count, Votes, Voters, Border, Sure, Right; // "Right" of its "Sure" neighbours have the colour
        public Color32 Colour; // on average
    }

    private readonly Color32[] original;
    private readonly byte[] shades;
    private readonly Texture2D painted;

    public Cloth(Texture source)
    {
        // The game's pictures can't be read directly, so this one goes through the graphics card once.
        var buffer = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previous = RenderTexture.active;
        Graphics.Blit(source, buffer);
        RenderTexture.active = buffer;
        // Smaller copies only if the original has them. The game's pictures don't, and with them ours look blurry next to it.
        painted = new Texture2D(source.width, source.height, TextureFormat.RGBA32, ((Texture2D)source).mipmapCount > 1)
        {
            filterMode = source.filterMode, wrapMode = source.wrapMode, anisoLevel = source.anisoLevel, hideFlags = HideFlags.DontUnloadUnusedAsset
        };
        painted.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(buffer);

        original = painted.GetPixels32();
        // The brown of the Bandit Clothes has the hue of skin.
        // The smith's shirt is a warm grey and gets the colour. The apron over it is a plain one and stays as it is.
        // The two cowls have a hood and a robe of different colours. With only one of them dyed, it looks like a mistake.
        shades = Shades(original, source.width, source.name.StartsWith("casterhood"), source.name == "thief3" ? .5f : 0, source.name == "merchant" ? .12f : 0);
    }

    /// <summary>The picture in new colours, four from dark to light. Always the same texture, so changing it is quick.</summary>
    public Texture2D Paint(int[] colours)
    {
        painted.SetPixels32(Paint(original, shades, colours));
        painted.Apply(true);
        return painted;
    }

    public void Remove()
    {
        UnityEngine.Object.Destroy(painted);
    }

    public static Color32[] Paint(Color32[] pixels, byte[] shades, int[] colours)
    {
        var steps = new Color32[256];
        for (var i = 1; i < 256; i++)
        {
            var at = (i - 1) / 254f * (colours.Length - 1);
            var k = Math.Min((int)at, colours.Length - 2);
            int a = colours[k], b = colours[k + 1];
            steps[i] = new Color32(Mix(a >> 16, b >> 16, at - k), Mix(a >> 8, b >> 8, at - k), Mix(a, b, at - k), 255);
        }
        var result = new Color32[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            result[i] = shades[i] == 0 ? pixels[i] : steps[shades[i]];
            result[i].a = pixels[i].a;
        }
        return result;
    }

    private static byte Mix(int a, int b, float t)
    {
        return (byte)((a & 255) + ((b & 255) - (a & 255)) * t + .5f);
    }

    /// <summary>For each pixel how light it is within the main colour, 1 to 255, or 0 if it belongs to something else.</summary>
    /// <param name="both">Whether the second largest colour is dyed too.</param>
    /// <param name="skin">How light hands and arms are at least. What is darker can be brown cloth of the same hue.</param>
    /// <param name="warm">How colourful grey cloth is at least. What has less colour keeps its own.</param>
    public static byte[] Shades(Color32[] pixels, int width, bool both = false, float skin = 0, float warm = 0)
    {
        // First pass: how much of each hue there is, in steps of six degrees, and how much grey.
        var amount = new float[60];
        var count = new int[60];
        var greys = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            float hue, saturation, value;
            if (!Look(pixels[i], skin, out hue, out saturation, out value)) continue;
            if (saturation <= Grey) { greys++; continue; }
            var bin = (int)(hue / 6) % 60;
            count[bin]++;
            amount[bin] += saturation * value;
        }
        // Red cloth and leather meet somewhere between 12 and 24 degrees: where this picture has the fewest pixels.
        // A fixed place would cut through the cloth of some armour, and only half of it would get the new colour.
        var leather = 2;
        for (var i = 3; i <= 4; i++) if (count[i - 1] + count[i] < count[leather - 1] + count[leather]) leather = i;
        // Leather is nearly always boots and belts, so it only wins if there is little else.
        for (var i = leather; i < Yellow; i++) amount[i] *= .3f;

        int coloured, none;
        var best = Largest(amount, count, leather, -1, out coloured);
        // Leather doesn't count as the second cloth.
        for (var i = leather; both && i < Yellow; i++) amount[i] = 0;
        var second = both ? Largest(amount, count, leather, best, out none) : best;
        var grey = coloured < .35f * greys;

        // Second pass: which pixels have that colour, and which ones are clear enough to be sure about it.
        var right = new bool[60];
        for (var i = 0; i < 60; i++) right[i] = !grey && (Together(best, i, leather) || Together(second, i, leather));
        var fits = new bool[pixels.Length];
        var sure = new bool[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            float hue, saturation, value;
            if (!Look(pixels[i], skin, out hue, out saturation, out value))
            {
                sure[i] = value > Dark && saturation > Grey * .8f; // skin, but not plain grey, which can be a shadow on silver
                continue;
            }
            var bin = (int)(hue / 6) % 60;
            fits[i] = grey ? saturation <= Grey && saturation >= warm : saturation > (value > .35f ? Grey * .4f : Grey) && right[bin]; // where light falls on it, cloth is paler
            // Right at the border between two hues nothing is sure either.
            sure[i] = saturation > Grey && saturation * value * 255 >= Clear && right[bin] == right[(bin + 1) % 60] && right[bin] == right[(bin + 59) % 60];
        }

        // Third pass: folds and shadows are too pale or too dark to be sure. Each such patch is dyed as a whole or not at all,
        // whatever most of it and its surroundings say. Pixel by pixel, it would look like stains.
        var ground = Ground(pixels);
        var shades = new byte[pixels.Length];
        var seen = new bool[pixels.Length];
        var order = new int[pixels.Length]; // the pixels, piece after piece
        var end = 0;
        var pieces = new List<Piece>();
        for (var start = 0; start < pixels.Length; start++)
        {
            if (seen[start]) continue;
            seen[start] = true;
            if (sure[start])
            {
                if (fits[start]) shades[start] = Light(pixels[start]);
                continue;
            }
            if (Near(pixels[start], ground, 4))
            {
                // Between the pieces. Sometimes it has the colour of the cloth, for the parts nobody drew folds on.
                if (fits[start]) shades[start] = Light(pixels[start]);
                continue;
            }
            var piece = new Piece { Begin = end };
            int red = 0, green = 0, blue = 0;
            order[end++] = start;
            for (var k = piece.Begin; k < end; k++)
            {
                var from = order[k];
                var pixel = pixels[from];
                red += pixel.r;
                green += pixel.g;
                blue += pixel.b;
                if (fits[from]) piece.Votes++;
                if (Light(pixel) > Dark * 255) piece.Voters++; // the colour of deep shadow says nothing
                for (var side = 0; side < 4; side++)
                {
                    var i = side == 0 ? from - 1 : side == 1 ? from + 1 : side == 2 ? from - width : from + width;
                    if (i < 0 || i >= pixels.Length || side < 2 && i / width != from / width) continue;
                    if (!Near(pixels[i], pixel, Smooth) || sure[i]) piece.Border++;
                    if (sure[i] && !Near(pixels[i], ground, 4))
                    {
                        piece.Sure++;
                        if (fits[i]) piece.Right++;
                    }
                    if (seen[i] || sure[i] || !Near(pixels[i], pixel, Smooth) || Near(pixels[i], ground, 4)) continue;
                    seen[i] = true;
                    order[end++] = i;
                }
            }
            piece.Count = end - piece.Begin;
            piece.Colour = new Color32((byte)(red / piece.Count), (byte)(green / piece.Count), (byte)(blue / piece.Count), 255);
            pieces.Add(piece);
        }
        // In doubt, pieces that look the same decide together, or the left half of a coat could be dyed and the right one not.
        var large = pieces.FindAll(p => p.Count > pixels.Length / 5000);
        foreach (var piece in pieces)
        {
            int votes = piece.Votes + Edge * piece.Right, voters = piece.Voters + Edge * piece.Sure;
            if (piece.Sure * 4 > piece.Border * 3)
            {
                // A light or dark spot in the middle of a piece
                votes = piece.Right;
                voters = piece.Sure;
            }
            if (piece.Count > pixels.Length / 5000 && votes * 4 > voters && votes * 4 < voters * 3)
            {
                foreach (var other in large)
                {
                    if (other == piece || !Near(other.Colour, piece.Colour, 6)) continue;
                    votes += other.Votes + Edge * other.Right;
                    voters += other.Voters + Edge * other.Sure;
                }
            }
            if (votes * 2 <= voters || piece.Count > pixels.Length / 5000 && piece.Votes * 20 < piece.Count) continue;
            for (var k = piece.Begin; k < piece.Begin + piece.Count; k++) shades[order[k]] = Light(pixels[order[k]]);
        }

        Specks(pixels, width, ground, shades);

        var values = new int[256];
        var chosen = 0;
        foreach (var shade in shades)
        {
            if (shade == 0) continue;
            values[shade]++;
            chosen++;
        }
        if (chosen == 0) return shades;
        // Some pictures are filled with one plain colour around the cloth. If all of that counted, light and shadow would
        // sit right beside it, and the folds would turn into hard spots.
        var limit = Math.Max(1, chosen / 25);
        chosen = 0;
        for (var i = 0; i < 256; i++) chosen += values[i] = Math.Min(values[i], limit);

        // Where the four shades sit: near the darkest, a third, two thirds, near the lightest.
        var stops = new[] { At(values, chosen * .04f), At(values, chosen * .35f), At(values, chosen * .7f), At(values, chosen * .97f) };
        for (var i = 1; i < 4; i++) stops[i] = Math.Max(stops[i], stops[i - 1] + 1);
        var place = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            var k = i < stops[1] ? 0 : i < stops[2] ? 1 : 2;
            var at = (k + Math.Max(0, Math.Min(1, (i - stops[k]) / (float)(stops[k + 1] - stops[k])))) / 3;
            place[i] = (byte)(1 + at * 254);
        }
        for (var i = 0; i < shades.Length; i++) if (shades[i] != 0) shades[i] = place[shades[i]];
        return shades;
    }

    // Where the hue of a fold crosses the border between two families, thin lines of the old colour stay behind.
    // A few pixels that run into the dyed cloth around them without an edge belong to it. A stud or a seam has an edge.
    private static void Specks(Color32[] pixels, int width, Color32 ground, byte[] shades)
    {
        var seen = new bool[pixels.Length];
        var speck = new List<int>();
        for (var start = 0; start < pixels.Length; start++)
        {
            if (seen[start] || shades[start] != 0 || Near(pixels[start], ground, 4)) continue;
            seen[start] = true;
            speck.Clear();
            speck.Add(start);
            int border = 0, dyed = 0;
            for (var k = 0; k < speck.Count; k++)
            {
                var from = speck[k];
                for (var side = 0; side < 4; side++)
                {
                    var i = side == 0 ? from - 1 : side == 1 ? from + 1 : side == 2 ? from - width : from + width;
                    if (i < 0 || i >= pixels.Length || side < 2 && i / width != from / width || Near(pixels[i], ground, 4)) continue;
                    if (shades[i] != 0)
                    {
                        border++;
                        if (Near(pixels[i], pixels[from], Smooth)) dyed++;
                    }
                    else if (!seen[i] && Near(pixels[i], pixels[from], Smooth))
                    {
                        seen[i] = true;
                        speck.Add(i);
                    }
                }
            }
            if (speck.Count > pixels.Length / 20000 || dyed * 4 <= border * 3) continue;
            foreach (var i in speck) shades[i] = Light(pixels[i]);
        }
    }

    // Red cloth (0), leather (1) and yellow cloth (2) are close in hue, but never the same piece of clothing.
    private static int Family(int bin, int leather)
    {
        return bin >= leather && bin < Yellow ? 1 : bin >= Yellow && bin < 10 ? 2 : 0;
    }

    private static bool Together(int a, int b, int leather)
    {
        var apart = Math.Abs(a - b);
        return Family(a, leather) == Family(b, leather) && Math.Min(apart, 60 - apart) <= 4;
    }

    // The hue with the most cloth around it. "not" is one that is taken already, or -1.
    private static int Largest(float[] amount, int[] count, int leather, int not, out int pixels)
    {
        var best = 0;
        float most = -1;
        pixels = 0;
        for (var i = 0; i < 60; i++)
        {
            if (not >= 0 && Together(i, not, leather)) continue;
            float sum = 0;
            var near = 0;
            for (var j = 0; j < 60; j++)
            {
                if (!Together(i, j, leather) || not >= 0 && Together(j, not, leather)) continue;
                sum += amount[j];
                near += count[j];
            }
            if (sum <= most) continue;
            most = sum;
            best = i;
            pixels = near;
        }
        return best;
    }

    private static bool Near(Color32 a, Color32 b, int most)
    {
        return Math.Abs(a.r - b.r) <= most && Math.Abs(a.g - b.g) <= most && Math.Abs(a.b - b.b) <= most;
    }

    private static byte Light(Color32 p)
    {
        return Math.Max((byte)1, Math.Max(p.r, Math.Max(p.g, p.b)));
    }

    // The plain colour between the pieces of a picture, which is the most common one.
    private static Color32 Ground(Color32[] pixels)
    {
        var count = new Dictionary<int, int>();
        int most = 0, best = 0;
        for (var i = 0; i < pixels.Length; i += 7)
        {
            var key = pixels[i].r << 16 | pixels[i].g << 8 | pixels[i].b;
            int seen;
            count.TryGetValue(key, out seen);
            count[key] = ++seen;
            if (seen <= most) continue;
            most = seen;
            best = key;
        }
        return new Color32((byte)(best >> 16), (byte)(best >> 8), (byte)best, 255);
    }

    private static int At(int[] values, float wanted)
    {
        var i = 0;
        for (var seen = values[0]; seen < wanted && i < 255;) seen += values[++i];
        return i;
    }

    // False for what never changes colour: black lines, skin and the flat grey between the parts of a picture.
    private static bool Look(Color32 p, float skin, out float hue, out float saturation, out float value)
    {
        float max = Math.Max(p.r, Math.Max(p.g, p.b)), range = max - Math.Min(p.r, Math.Min(p.g, p.b));
        value = max / 255;
        saturation = max > 0 ? range / max : 0;
        hue = range <= 0 ? 0 : max == p.r ? 60 * (p.g - p.b) / range : max == p.g ? 120 + 60 * (p.b - p.r) / range : 240 + 60 * (p.r - p.g) / range;
        if (hue < 0) hue += 360;
        if (value <= Dark || range <= 3 && Math.Abs(max - 128) <= 4) return false;
        if (hue > 31 && hue < 36 && saturation > .6f && saturation < .82f && value >= skin) return false; // hands and arms, in light and shadow
        return !(hue > 12 && hue < 36 && value > .7f && saturation > .25f && saturation < .62f);
    }
}
