using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BattleheartMods;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

/// <summary>Two arrows beside the hero in the inventory change the colour of whatever armour is worn, and a button brings its own colour back.</summary>
[BepInPlugin(Guid, "BHL Armor Colors", "1.1.0")]
[BepInDependency(Library.Guid, "0.2.1")]
public class ColorPlugin : BaseUnityPlugin
{
    private const string Guid = "de.mrkoby07.bhl.armorcolors";

    private class Shade
    {
        public string Name;
        public int[] Colours; // shadow to highlight, as 0xRRGGBB
    }

    // The names are part of the saves.
    private static readonly Shade[] All =
    {
        new Shade { Name = "Original" },
        new Shade { Name = "Own color" },
        new Shade { Name = "Red", Colours = new[] { 0x3C0D12, 0x6E1A1C, 0xB03028, 0xE8604A } },
        new Shade { Name = "Orange", Colours = new[] { 0x3C1A08, 0x7A3A0C, 0xC86A14, 0xF6A83C } },
        new Shade { Name = "Yellow", Colours = new[] { 0x40300A, 0x806010, 0xC89C20, 0xF6DC60 } },
        new Shade { Name = "Green", Colours = new[] { 0x12260E, 0x26501C, 0x44882E, 0x8CCB58 } },
        new Shade { Name = "Teal", Colours = new[] { 0x0A2628, 0x145054, 0x249090, 0x68D0C4 } },
        new Shade { Name = "Blue", Colours = new[] { 0x101C3E, 0x1F3C78, 0x3468B8, 0x74AEEA } },
        new Shade { Name = "Purple", Colours = new[] { 0x1E1036, 0x40246C, 0x6E44A8, 0xAC82DC } },
        new Shade { Name = "Pink", Colours = new[] { 0x3C1026, 0x80264C, 0xCC4C80, 0xF49CBC } },
        new Shade { Name = "White", Colours = new[] { 0x3A4248, 0x7A888E, 0xB9C7CE, 0xF2FAFC } },
        new Shade { Name = "Black", Colours = new[] { 0x0C0C10, 0x1C1D24, 0x34363F, 0x666A78 } },
        new Shade { Name = "Brown", Colours = new[] { 0x26160C, 0x4A2C16, 0x7C5028, 0xB48450 } }
    };

    private static int chosen;
    private static ConfigEntry<bool> arrows;
    private static ConfigEntry<string> own;

    // The pictures of the armour that is worn now, and which of ours belongs to which of the game's.
    private static readonly Dictionary<Texture, Cloth> Cloths = new Dictionary<Texture, Cloth>();
    private static readonly Dictionary<Texture, Texture> Original = new Dictionary<Texture, Texture>();

    // From a click on an arrow until the next click elsewhere. That long, the parchment shows the name of the colour.
    private static bool picking;
    private UnityEngine.Object menu;
    private float nextLook;

    private static ManualLogSource log;
    private void Awake()
    {
        log = Logger;
        arrows = Config.Bind("Armor", "Arrows in the inventory", true, "Shows the two arrows beside your character. Without them your colors stay as they are.");
        own = Config.Bind("Armor", "Own color", "#7FBF3F", "One more color to choose from, as on websites: # and six digits.");
        own.SettingChanged += (sender, e) => Repaint();

        Library.AddSave(Guid, "color", () => chosen == 0 ? null : All[chosen].Name, name => chosen = Math.Max(0, Array.FindIndex(All, a => a.Name == name)));

        var harmony = new Harmony(Info.Metadata.GUID);
        harmony.Patch(AccessTools.Method("MotherBrain_Ground:loadEquipment"), postfix: Hook(nameof(Repaint)));
        harmony.Patch(AccessTools.Method("MotherBrain_Map:loadPlayerModel"), postfix: Hook(nameof(Repaint)));
        harmony.Patch(AccessTools.Method("MotherBrain_Map:equipInput"), prefix: Hook(nameof(BeforeInput)));
    }

    private static HarmonyMethod Hook(string name)
    {
        return new HarmonyMethod(typeof(ColorPlugin), name);
    }

    /// <summary>Colours every copy of the hero there is, such as the one in the inventory and the one in the level.</summary>
    public static void Repaint()
    {
        var database = FindObjectOfType(AccessTools.TypeByName("Database"));
        if (!database) return;

        var worn = Pictures(Traverse.Create(database));
        foreach (var old in Cloths.Keys.Where(t => !worn.Contains(t)).ToArray())
        {
            Cloths[old].Remove();
            Cloths.Remove(old);
        }
        foreach (var ours in Original.Keys.Where(t => !t).ToArray()) Original.Remove(ours);

        var colours = chosen == 1 ? Own() : All[chosen].Colours;
        var pictures = new Dictionary<Texture, Texture>();
        foreach (var picture in worn)
        {
            if (colours == null) pictures[picture] = picture;
            else
            {
                if (!Cloths.ContainsKey(picture)) Cloths[picture] = new Cloth(picture);
                Original[pictures[picture] = Cloths[picture].Paint(colours)] = picture;
            }
        }

        foreach (var part in Hero().SelectMany(root => root.GetComponentsInChildren<Renderer>(true)))
        {
            var shown = part.sharedMaterial && part.sharedMaterial.HasProperty("_MainTex") ? part.sharedMaterial.mainTexture : null;
            Texture game, wanted;
            if (!shown) continue;
            if (!Original.TryGetValue(shown, out game)) game = shown;
            // "material" makes this part's own copy. The shared one also belongs to townspeople in the same clothes.
            if (pictures.TryGetValue(game, out wanted) && wanted != shown) part.material.mainTexture = wanted;
        }
    }

    private static IEnumerable<Transform> Hero()
    {
        foreach (var place in new[] { "MotherBrain_Ground:playerTransform", "MotherBrain_Ground:cloneTransform", "MotherBrain_Map:playerModel" })
            foreach (var brain in FindObjectsOfType(AccessTools.TypeByName(place.Split(':')[0])))
            {
                var root = Traverse.Create(brain).Field(place.Split(':')[1]).GetValue<Transform>();
                if (root) yield return root;
            }
    }

    // Body and helmet of the armour that is worn.
    private static List<Texture> Pictures(Traverse database)
    {
        var armor = database.Field("playerArmor").GetValue<int>();
        var item = Traverse.Create(((Array)database.Field("items").GetValue()).GetValue(armor < 0 ? 10 : armor)); // 10 is what the game shows without armour
        var path = item.Field("inGameModel").GetValue<string>();
        if (string.IsNullOrEmpty(path)) return new List<Texture>();
        var models = new[] { path + (database.Field("male").GetValue<bool>() ? "" : "_female"), path + "_helm" };
        return models.Select(p => Resources.Load(p) as GameObject).Where(m => m)
            .SelectMany(m => m.GetComponentsInChildren<Renderer>(true))
            .Select(r => r.sharedMaterial && r.sharedMaterial.HasProperty("_MainTex") ? r.sharedMaterial.mainTexture : null)
            .Where(t => t).Distinct().ToList();
    }

    // One colour becomes four shades. Something unreadable in the settings counts as grey.
    private static int[] Own()
    {
        int c;
        if (!int.TryParse(own.Value.Trim().TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out c)) c = 0x808080;
        Func<float, float, int> mix = (light, white) =>
            new[] { 16, 8, 0 }.Sum(part => (int)(Mathf.Min(255, (c >> part & 255) * light) * (1 - white) + 255 * white) << part);
        return new[] { mix(.25f, 0), mix(.55f, 0), mix(1, 0), mix(1, .4f) };
    }

    /// <summary>A press on an arrow is not for the game, which would start to turn the hero.</summary>
    public static bool BeforeInput(object __instance, ref IEnumerator __result)
    {
        var brain = Traverse.Create(__instance);
        if (!Input.GetMouseButtonDown(0) || !Shown(brain)) return true;
        var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        var places = Places(brain);
        var step = places[0].Contains(mouse) ? All.Length - 1 : places[1].Contains(mouse) ? 1
            : Dyed && places[2].Contains(mouse) ? All.Length - chosen : 0;
        picking = step != 0;
        if (!picking) return true;

        chosen = (chosen + step) % All.Length;
        Repaint();
        log.LogInfo("Armor color: " + All[chosen].Name);
        brain.Method("PlaySound", brain.Field("menuSound").GetValue<AudioClip>(), 1f, 1f).GetValue();
        brain.Method("printText", "Armor color: " + All[chosen].Name).GetValue();
        __result = new object[0].GetEnumerator();
        return false;
    }

    private static bool Dyed { get { return picking && chosen != 0; } }

    private static bool Shown(Traverse brain)
    {
        var camera = brain.Field("equipMenuCamera").GetValue<Camera>();
        return arrows.Value && camera && camera.enabled && brain.Field("currentPage").GetValue<int>() == 0
            && brain.Field("activeMerchant").GetValue<int>() == -1 && brain.Field("controlMode").GetValue().ToString() == "Equip";
    }

    // Left and right of the hero's legs, and the button on the parchment. In pixels from the top left.
    private static Rect[] Places(Traverse brain)
    {
        var box = GameObject.Find("PlayerPreviewHitbox").GetComponent<Collider>().bounds;
        var camera = brain.Field("equipMenuCamera").GetValue<Camera>();
        Vector3 from = camera.WorldToScreenPoint(box.min), to = camera.WorldToScreenPoint(box.max);
        float size = Screen.height * .062f, middle = (from.x + to.x) / 2, y = Screen.height * .455f;
        return new[] { new Rect(middle - Screen.height * .222f, y, size, size), new Rect(middle + Screen.height * .222f - size, y, size, size), new Rect(middle + Screen.height * .41f, Screen.height * .85f, Screen.height * .3f, Screen.height * .083f) };
    }

    private void OnGUI()
    {
        if (!arrows.Value || Event.current.type != EventType.Repaint) return;
        if (!menu)
        {
            // Looking through the whole level is slow, so not every frame.
            if (Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + .5f;
            menu = FindObjectOfType(AccessTools.TypeByName("MotherBrain_Map"));
            if (!menu) return;
        }
        var brain = Traverse.Create(menu);
        if (!Shown(brain))
        {
            picking = false;
            return;
        }
        var places = Places(brain);
        GUI.color = Panel.Light(menu);
        Arrow.Draw(places[0], "<");
        Arrow.Draw(places[1], ">");
        if (Dyed) Arrow.Draw(places[2], "Original color", .42f);
        GUI.color = Color.white;
    }

    /// <summary>Borrows the drawing of the windows.</summary>
    private abstract class Arrow : Panel
    {
        public static void Draw(Rect place, string text, float size = .75f)
        {
            Prepare();
            Slot(place, null);
            Write(place, text, place.height * size, Color.white, TextAnchor.MiddleCenter);
        }
    }
}
