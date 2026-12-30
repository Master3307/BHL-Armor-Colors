using BattleheartMods;
using System;
using UnityEngine;

/// <summary>
/// Finds the main colour of an armour's picture and gives it a new one the way the game's own variants are
/// made: from shadow to highlight in four shades. Skin, belts and metal trimmings keep their colours.
/// </summary>
public class Cloth
{
    private const float Grey = .28f; // less colourful than this counts as grey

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
        painted = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true)
        {
            filterMode = source.filterMode, wrapMode = source.wrapMode, anisoLevel = source.anisoLevel, hideFlags = HideFlags.DontUnloadUnusedAsset
        };
        painted.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(buffer);

        original = painted.GetPixels32();
        shades = Shades(original);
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
    public static byte[] Shades(Color32[] pixels)
    {
        // First pass: how much of each hue there is, in steps of six degrees, and how much grey.
        var amount = new float[60];
        var count = new int[60];
        var greys = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            float hue, saturation, value;
            if (!Look(pixels[i], out hue, out saturation, out value)) continue;
            if (saturation <= Grey) { greys++; continue; }
            var bin = (int)(hue / 6) % 60;
            count[bin]++;
            // Leather is nearly always boots and belts, so it only wins if there is little else.
            amount[bin] += saturation * value * (Family(bin) == 1 ? .3f : 1);
        }

        int best = 0, coloured = 0;
        float most = -1;
        for (var i = 0; i < 60; i++)
        {
            float sum = 0;
            var near = 0;
            for (var j = 0; j < 60; j++)
            {
                if (!Together(i, j)) continue;
                sum += amount[j];
                near += count[j];
            }
            if (sum <= most) continue;
            most = sum;
            best = i;
            coloured = near;
        }
        var grey = coloured < .35f * greys;

        // Second pass: pick those pixels and spread them from the darkest to the lightest.
        var shades = new byte[pixels.Length];
        var values = new int[256];
        var chosen = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            float hue, saturation, value;
            if (!Look(pixels[i], out hue, out saturation, out value)) continue;
if (grey ? saturation > Grey : saturation <= Grey || !Together(best, (int)(hue / 6) % 60)) continue;
            shades[i] = (byte)(value * 255);
            values[shades[i]]++;
            chosen++;
        }
        if (chosen == 0) return shades;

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

    // Leather (1) and yellow cloth (2) are close in hue, but never the same piece of clothing.
    private static int Family(int bin)
    {
        return bin >= 2 && bin < 6 ? 1 : bin >= 6 && bin < 10 ? 2 : 0;
    }

    private static bool Together(int a, int b)
    {
        var apart = Math.Abs(a - b);
        return Family(a) == Family(b) && Math.Min(apart, 60 - apart) <= 4;
    }

    private static int At(int[] values, float wanted)
    {
        var i = 0;
        for (var seen = values[0]; seen < wanted && i < 255;) seen += values[++i];
        return i;
    }

    // False for what never changes colour: black lines, skin and the flat grey between the parts of a picture.
    private static bool Look(Color32 p, out float hue, out float saturation, out float value)
    {
        float max = Math.Max(p.r, Math.Max(p.g, p.b)), range = max - Math.Min(p.r, Math.Min(p.g, p.b));
        value = max / 255;
        saturation = max > 0 ? range / max : 0;
        hue = range <= 0 ? 0 : max == p.r ? 60 * (p.g - p.b) / range : max == p.g ? 120 + 60 * (p.b - p.r) / range : 240 + 60 * (p.r - p.g) / range;
        if (hue < 0) hue += 360;
        if (value <= .1f || range <= 3 && Math.Abs(max - 128) <= 4) return false;
        if (hue > 31 && hue < 36 && saturation > .6f && saturation < .74f) return false; // hands and arms, in light and shadow
        return !(hue > 12 && hue < 36 && value > .7f && saturation > .25f && saturation < .62f);
    }
}
