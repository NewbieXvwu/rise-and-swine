using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RiseAndSwine.Ui;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;

// Builds the TextMeshPro sprite assets for the inline icons of world text
// ([snout], [scrap] and the other SpriteIconData tags):
//
//   unity command script eval 'return WorldTextIconBuilder.Build();' --project-path <project>
//
// TextMeshSpriteIcons turned a tag into a TextMesh <quad> drawn with the icon's
// atlas material; for converted text it writes <sprite name="[tag]"> instead
// (TextMeshSpriteIcons.SpriteTag). One sprite asset per atlas material, which
// it draws with, so the icons look exactly as they did. The first is TMP
// Settings' default sprite asset, the others are its fallbacks, so every world
// text finds every icon by name.
//
// TextMesh drew a quad "size" pixels of the font tall, size = floor(scale x
// font size), as wide as the width/height ratio of the atlas region its tag
// wrote (three decimals), standing on the baseline and advancing by its width
// (measured, see WorldTextLayoutTests). TextMeshSpriteIcons gives the sprite
// the quad's rounded UVs.
// The sprite assets use the legacy font size as their point size, so their
// metrics are those pixels.
public static class WorldTextIconBuilder
{
	// Icons live in Unicode's private use area, and an atlas region must be
	// on whole pixels within this tolerance.
	private const int PrivateUseAreaStart = 0xE000;
	private const float PixelTolerance = 0.01f;

	public const string Folder = "Assets/TextMesh Pro/Resources/Sprite Assets";

	private const string SpriteIconDataPath = "Assets/Resources/Utility/SpriteIconData.prefab";

	// Every world-text font is imported at this size (see the font importers).
	private const int LegacyFontSize = 64;

	[MenuItem("Tools/Rise and Swine/World Text/Build Icon Sprite Assets")]
	private static void BuildFromMenu()
	{
		Debug.Log(Build());
	}

	public static string Build()
	{
		var report = new StringBuilder("World text icon sprite assets\n");
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpriteIconDataPath);
		var icons = (List<SpriteIconData.SpriteIcon>)typeof(SpriteIconData)
			.GetField("icons", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
			.GetValue(prefab.GetComponent<SpriteIconData>());
		var holder = new GameObject("sprite database") { hideFlags = HideFlags.HideAndDontSave };
		var sprites = new List<SpriteData>();
		holder.AddComponent<RuntimeSpriteDatabase>().Load(sprites);
		UnityEngine.Object.DestroyImmediate(holder);

		var assets = new List<TMP_SpriteAsset>();
		foreach (IGrouping<Material, SpriteIconData.SpriteIcon> group in icons.GroupBy(icon => icon.AtlasReference))
		{
			Material material = group.Key;
			Texture texture = material.mainTexture;
			string path = Folder + "/" + material.name + " Icons.asset";
			TMP_SpriteAsset asset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(path);
			if (asset == null)
			{
				asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
				AssetDatabase.CreateAsset(asset, path);
			}
			asset.name = material.name + " Icons";
			// The current table format; an asset without a version is taken
			// for a pre-1.1 one and "upgraded" from tables it does not have.
			var version = new SerializedObject(asset);
			version.FindProperty("m_Version").stringValue = "1.1.0";
			version.ApplyModifiedPropertiesWithoutUndo();
			asset.spriteSheet = texture;
			asset.material = material;
			asset.faceInfo = new FaceInfo { pointSize = LegacyFontSize, scale = 1f, lineHeight = LegacyFontSize, ascentLine = LegacyFontSize, descentLine = 0f, baseline = 0f };
			asset.spriteGlyphTable.Clear();
			asset.spriteCharacterTable.Clear();
			uint index = 0;
			foreach (SpriteIconData.SpriteIcon icon in group)
			{
				SpriteData sprite = sprites.FirstOrDefault(s => s.Id == icon.SpriteId);
				if (sprite == null)
				{
					throw new InvalidOperationException("The icon " + icon.Tag + " names the sprite " + icon.SpriteId + ", which the sprite database does not have");
				}
				Rect uv = sprite.UV;
				var rect = new GlyphRect(Pixel(uv.x * texture.width, icon.Tag), Pixel(uv.y * texture.height, icon.Tag), Pixel(uv.width * texture.width, icon.Tag), Pixel(uv.height * texture.height, icon.Tag));
				float height = Mathf.FloorToInt(icon.IconScale * LegacyFontSize);
				// The quad's tag carried the region with three decimals.
				Rect quad = TextMeshSpriteIcons.QuadUv(uv);
				float width = height * quad.width / quad.height;
				var glyph = new TMP_SpriteGlyph(index, new GlyphMetrics(width, height, 0f, height, width), rect, 1f, 0);
				asset.spriteGlyphTable.Add(glyph);
				asset.spriteCharacterTable.Add(new TMP_SpriteCharacter(PrivateUseAreaStart + index, asset, glyph) { name = icon.Tag });
				report.AppendLine($"  {asset.name}: {icon.Tag} {rect.width}x{rect.height} px at ({rect.x}, {rect.y}) of {texture.name}");
				index++;
			}
			asset.UpdateLookupTables();
			EditorUtility.SetDirty(asset);
			assets.Add(asset);
		}
		for (int i = 0; i < assets.Count; i++)
		{
			assets[i].fallbackSpriteAssets = i == 0 ? assets.Skip(1).ToList() : new List<TMP_SpriteAsset>();
		}
		WorldTextSettings.Apply(defaultSpriteAsset: assets[0]);
		AssetDatabase.SaveAssets();
		return report.ToString();
	}

	// The icon atlases are laid out on whole pixels; a region that is not
	// would be sampled differently by the sprite than by the quad.
	private static int Pixel(float value, string tag)
	{
		int pixel = Mathf.RoundToInt(value);
		if (Mathf.Abs(value - pixel) > PixelTolerance)
		{
			throw new InvalidOperationException("The atlas region of " + tag + " is not on whole pixels (" + value + ")");
		}
		return pixel;
	}
}
