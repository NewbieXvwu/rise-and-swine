using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// World text converted from TextMesh to TextMeshPro must not move, change
// colour or change what it is drawn over (docs/plans/animation-and-text.md, T1).
// The measuring code is WorldTextParity and the converter WorldTextConverter
// (Assembly-CSharp-Editor), which this assembly cannot reference, so they are
// called by name. Nothing here opens a scene; every object a test makes is
// destroyed again, and the converter test deletes the assets it makes.
public class WorldTextLayoutTests
{
	private static readonly Type Parity = Type.GetType("WorldTextParity, Assembly-CSharp-Editor", true);

	private static readonly Type Converter = Type.GetType("WorldTextConverter, Assembly-CSharp-Editor", true);

	// The runtime fallback lives in Assembly-CSharp, which this assembly cannot
	// reference either.
	private static readonly Type Fallbacks = Type.GetType("WorldTextFontFallbacks, Assembly-CSharp", true);

	private const string Localization = "Assets/Resources/localization/localization_data.bytes";

	// TextMesh draws exactly what the layout model says, pixel for pixel
	// (one level of rasterisation noise), in every locale font: anchors,
	// alignments, line spacing, kerning across spaces and lines, icons.
	[Test]
	public void TextMeshMatchesTheLayoutModel()
	{
		string report = Call<string>("ValidateLegacyModel");
		Assert.That(Field<int>("LastLargestPixelDifference"), Is.LessThanOrEqualTo(1), report);
	}

	// TextMeshPro with the world text font assets and WorldTextLayout puts
	// every character's pen and baseline where the model does, in all eight
	// locales.
	[Test]
	public void TextMeshProMatchesTheLayoutModel()
	{
		string report = Call<string>("CompareLayouts");
		Assert.That(Field<float>("LastLargestLayoutDifference"), Is.LessThan(0.01f), report);
	}

	// TextMesh only kerns pairs of the font's 'kern' table, and the font
	// assets carry exactly those, measured from TextMesh.
	[Test]
	public void KerningIsTextMeshs()
	{
		string report = Call<string>("CompareKerning");
		Assert.That(report, Does.Not.Contain("differs"), report);
	}

	// TextMesh's offsetZ moves the glyphs and the bounds along local z, at
	// any character size; WorldTextLayout's does the same.
	[Test]
	public void OffsetZIsTextMeshs()
	{
		var font = Resources.Load<Font>("Localization/Fonts/CCBattleCryRegular");
		var fontAsset = Resources.Load<TMP_FontAsset>("Localization/Fonts/CCBattleCryRegular SDF");
		var objects = new List<GameObject>();
		try
		{
			foreach (float offsetZ in new[] { 0.1f, -0.2f })
			{
				var legacyObject = new GameObject("Legacy") { hideFlags = HideFlags.HideAndDontSave };
				objects.Add(legacyObject);
				var legacy = legacyObject.AddComponent<TextMesh>();
				legacy.font = font;
				legacy.text = "Ab 12";
				legacy.characterSize = 0.5f;
				legacy.offsetZ = offsetZ;
				legacyObject.GetComponent<MeshRenderer>().sharedMaterial = font.material;

				var textObject = new GameObject("Text") { hideFlags = HideFlags.HideAndDontSave };
				objects.Add(textObject);
				var text = textObject.AddComponent<TextMeshPro>();
				text.font = fontAsset;
				text.fontSize = font.fontSize * 0.5f;
				text.textWrappingMode = TextWrappingModes.NoWrap;
				text.fontFeatures = new List<UnityEngine.TextCore.OTL_FeatureTag>();
				text.text = legacy.text;
				var layout = new SerializedObject(textObject.AddComponent(Type.GetType("WorldTextLayout, Assembly-CSharp", true)));
				layout.FindProperty("offsetZ").floatValue = offsetZ;
				layout.ApplyModifiedPropertiesWithoutUndo();
				text.ForceMeshUpdate();

				Bounds expected = legacyObject.GetComponent<MeshRenderer>().localBounds;
				Bounds actual = textObject.GetComponent<MeshRenderer>().localBounds;
				Assert.That(actual.center.z, Is.EqualTo(expected.center.z).Within(1e-6f), "bounds at offsetZ " + offsetZ);
				int visible = text.textInfo.characterInfo.Take(text.textInfo.characterCount).Count(character => character.isVisible);
				Assert.That(text.mesh.vertices.Take(visible * 4).Select(v => v.z), Is.All.EqualTo(offsetZ).Within(1e-6f), "glyphs at offsetZ " + offsetZ);
			}
		}
		finally
		{
			foreach (GameObject created in objects)
			{
				UnityEngine.Object.DestroyImmediate(created);
			}
		}
	}

	// TextMesh draws nothing for C0, DEL and C1 control characters (two
	// French translations start with U+0090) and gives them no width;
	// WorldTextLayout leaves them out of TextMeshPro's layout.
	[Test]
	public void ControlCharactersAreTextMeshs()
	{
		var font = Resources.Load<Font>("Localization/Fonts/AngryBirds-Regular");
		var fontAsset = Resources.Load<TMP_FontAsset>("Localization/Fonts/AngryBirds-Regular SDF");
		var objects = new List<GameObject>();
		try
		{
			Vector3[] Glyphs(string value)
			{
				var textObject = new GameObject("Text") { hideFlags = HideFlags.HideAndDontSave };
				objects.Add(textObject);
				var text = textObject.AddComponent<TextMeshPro>();
				text.font = fontAsset;
				text.fontSize = font.fontSize;
				text.textWrappingMode = TextWrappingModes.NoWrap;
				text.fontFeatures = new List<UnityEngine.TextCore.OTL_FeatureTag>();
				text.text = value;
				textObject.AddComponent(Type.GetType("WorldTextLayout, Assembly-CSharp", true));
				text.ForceMeshUpdate();
				int visible = text.textInfo.characterInfo.Take(text.textInfo.characterCount).Count(character => character.isVisible);
				return text.mesh.vertices.Take(visible * 4).ToArray();
			}

			float Width(string value)
			{
				var legacyObject = new GameObject("Legacy") { hideFlags = HideFlags.HideAndDontSave };
				objects.Add(legacyObject);
				var legacy = legacyObject.AddComponent<TextMesh>();
				legacy.font = font;
				legacy.text = value;
				legacyObject.GetComponent<MeshRenderer>().sharedMaterial = font.material;
				return legacyObject.GetComponent<MeshRenderer>().localBounds.size.x;
			}

			Vector3[] expected = Glyphs("Etape 2");
			// (Not DEL: AngryBirds has a glyph for it, which TextMesh draws once
			// something has put it in the font's texture, and not before.)
			foreach (string value in new[] { "\u0090Etape 2", "Eta\u0001pe 2\u009f", "\rEtape 2" })
			{
				Assert.That(Width(value), Is.EqualTo(Width("Etape 2")), "TextMesh width of " + value);
				Assert.That(Glyphs(value), Is.EqualTo(expected), "TextMeshPro glyphs of " + value);
			}
		}
		finally
		{
			foreach (GameObject created in objects)
			{
				UnityEngine.Object.DestroyImmediate(created);
			}
		}
	}

	// A converted text's icon tags become sprite tags once: converting the
	// result again (a dialog reopens, the cake race leaderboard's coins label)
	// leaves it as it is, and a tag added next to a converted one converts.
	[Test]
	public void IconTagsConvertOnce()
	{
		MethodInfo replace = Type.GetType("TextMeshSpriteIcons, Assembly-CSharp", true).GetMethod("ReplaceOutsideSprites", BindingFlags.Public | BindingFlags.Static);
		string Convert(string text)
		{
			foreach (string tag in new[] { "[snout]", "[scrap]" })
			{
				text = (string)replace.Invoke(null, new object[] { text, tag, "<sprite name=\"" + tag + "\">" });
			}
			return text;
		}

		string once = Convert("[snout] 2500 [scrap]");
		Assert.That(once, Is.EqualTo("<sprite name=\"[snout]\"> 2500 <sprite name=\"[scrap]\">"));
		Assert.That(Convert(once), Is.EqualTo(once));
		Assert.That(Convert(once + " [snout]"), Is.EqualTo(once + " <sprite name=\"[snout]\">"));
	}

	// A dialog wraps its text after its icon tags became TextMeshPro sprite
	// tags. "<sprite name="[scrap]">" has a space inside it, which the legacy
	// word wrap broke the line at, and TextMeshPro then drew the tag itself
	// instead of the icon. The <quad> an icon used to be is one word of one
	// character, so wrapping the converted text must be wrapping that quad
	// text with the tags put back.
	[Test]
	public void SpriteTagsWrapLikeQuads()
	{
		const string quad = "<quad material=0 size=40 x=0.100 y=0.100 width=0.200 height=0.200 />";
		const string scrap = "<sprite name=\"[scrap]\">";
		MethodInfo wrap = Type.GetType("TextMeshHelper, Assembly-CSharp", true)
			.GetMethod("WrapLatin", BindingFlags.NonPublic | BindingFlags.Static);
		string[] sentences =
		{
			// The English "you need scrap" dialog, and icons on the line limit,
			// one alone and two next to each other.
			"You need 120 # to make a # # part. Buy the remaining # with snout coins?",
			"aaaa bbbb cccc dddd eeee ffff gggg # xxxx",
			"aaaa bbbb cccc dddd eeee ffff gggg # # xxxx",
			"aaaa bbbb cccc dddd eeee ffff gggg # # xxxx yyyy zzzz # wwww",
		};
		foreach (string sentence in sentences)
		{
			string wrappedQuad = (string)wrap.Invoke(null, new object[] { sentence.Replace("#", quad), 30, false });
			string wrappedTags = (string)wrap.Invoke(null, new object[] { sentence.Replace("#", scrap), 30, false });
			Assert.That(wrappedTags, Is.EqualTo(wrappedQuad.Replace(quad, scrap)), sentence);
		}
	}

	// GUI/Text Shader draws over nearer geometry in URP and the Z test text
	// shader does not; the presets the converter makes do the same.
	[Test]
	public void DepthTestIsTextMeshs()
	{
		// Renders through a camera, which an Editor started with -nographics
		// (the Linux CI runner) cannot do.
		if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
			Assert.Ignore("Needs a graphics device; the local Unity check runs it.");
		string report = Call<string>("CompareDepth");
		Assert.That(report, Does.Not.Contain("differs"), report);
	}

	// Every character of every translation is in the locale's font asset or
	// its fallback: shipped text never reaches a missing glyph.
	[Test]
	public void FontAssetsCoverEveryTranslation()
	{
		XDocument localization = XDocument.Load(Localization);
		var problems = new List<string>();
		foreach (XElement language in localization.Root.Element("languages").Elements())
		{
			string locale = language.Name.LocalName;
			string fontName = language.Element("font").Value;
			var fontAsset = Resources.Load<TMP_FontAsset>("Localization/Fonts/" + fontName + " SDF");
			if (fontAsset == null)
			{
				problems.Add(locale + ": no font asset Resources/Localization/Fonts/" + fontName + " SDF (Localizer.GetTextFont)");
				continue;
			}
			var missing = new SortedSet<string>();
			foreach (XElement text in localization.Root.Elements("text"))
			{
				string value = (text.Element(locale) ?? text.Element("en-EN"))?.Value;
				if (string.IsNullOrEmpty(value))
				{
					value = text.Element("text_id").Value;
				}
				foreach (char c in value)
				{
					// Control characters (two French strings start with U+0090)
					// draw nothing in either.
					if (c >= 0x20 && !char.IsControl(c) && !char.IsWhiteSpace(c) && !char.IsSurrogate(c) && !HasCharacter(fontAsset, c))
					{
						missing.Add("U+" + ((int)c).ToString("X4"));
					}
				}
			}
			if (missing.Count > 0)
			{
				problems.Add(locale + ": " + string.Join(" ", missing));
			}
		}
		Assert.IsEmpty(problems, string.Join("\n", problems));
	}

	// Every inline icon tag has a sprite of the same name that a world text
	// finds (TMP Settings' default sprite asset or its fallbacks).
	[Test]
	public void EveryIconTagHasASprite()
	{
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Utility/SpriteIconData.prefab");
		var serialized = new SerializedObject(prefab.GetComponent("SpriteIconData"));
		SerializedProperty icons = serialized.FindProperty("icons");
		TMP_SpriteAsset sprites = TMP_Settings.defaultSpriteAsset;
		Assert.IsNotNull(sprites, "TMP Settings has no default sprite asset");
		var problems = new List<string>();
		for (int i = 0; i < icons.arraySize; i++)
		{
			string tag = icons.GetArrayElementAtIndex(i).FindPropertyRelative("tag").stringValue;
			if (TMP_SpriteAsset.SearchForSpriteByHashCode(sprites, TMP_TextUtilities.GetHashCode(tag), true, out int _) == null)
			{
				problems.Add(tag);
			}
		}
		Assert.IsEmpty(problems, "No sprite for " + string.Join(", ", problems));
	}

	// Player names need a dynamic fallback (a character outside the static
	// atlas), but it must not be an on-disk asset: TextMeshPro bakes every
	// glyph it draws into a dynamic asset, which left the working tree dirty
	// after play mode and the checks. WorldTextFontFallbacks builds the twin in
	// memory at startup, and this checks it can find each asset's source font.
	[Test]
	public void FontAssetsHaveARuntimeDynamicPlayerNameFallback()
	{
		var problems = new List<string>();
		int checkedAssets = 0;
		foreach (string path in Directory.GetFiles("Assets/Resources/localization/fonts", "*.asset", SearchOption.TopDirectoryOnly))
		{
			string assetPath = path.Replace('\\', '/');
			if (assetPath.EndsWith(" Names SDF.asset", StringComparison.Ordinal))
			{
				problems.Add(assetPath + ": a dynamic fallback must not be a committed asset");
				continue;
			}
			if (!assetPath.EndsWith(" SDF.asset", StringComparison.Ordinal))
			{
				continue;
			}
			TMP_FontAsset asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
			if (asset == null || asset.atlasPopulationMode != AtlasPopulationMode.Static)
			{
				continue;
			}
			checkedAssets++;
			TMP_FontAsset twin = (TMP_FontAsset)Fallbacks.GetMethod("CreateFallback", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { asset });
			if (twin == null)
			{
				problems.Add(asset.name + ": no runtime dynamic fallback (is its source font in Resources?)");
				continue;
			}
			string suffix = (string)Fallbacks.GetField("PlayerNameSuffix", BindingFlags.Public | BindingFlags.Static).GetValue(null);
			if (!twin.name.EndsWith(suffix, StringComparison.Ordinal))
			{
				problems.Add(twin.name + ": is not named as a player-name fallback");
			}
			if (twin.atlasPopulationMode != AtlasPopulationMode.Dynamic)
			{
				problems.Add(twin.name + ": is not a dynamic asset");
			}
			// The static assets keep no source font reference (their atlas is
			// static); the twin needs one to rasterize a new glyph.
			if (twin.sourceFontFile == null || !string.Equals(twin.sourceFontFile.name, asset.name.Substring(0, asset.name.Length - " SDF".Length), StringComparison.OrdinalIgnoreCase))
			{
				problems.Add(twin.name + ": is not built from the same source font as " + asset.name);
			}
			var chain = (List<TMP_FontAsset>)Fallbacks.GetMethod("WithFallbacks", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { asset, new Dictionary<TMP_FontAsset, TMP_FontAsset> { { asset, twin } } });
			if (chain.Count == 0 || chain[0] != twin)
			{
				problems.Add(asset.name + ": its runtime chain does not start with the dynamic fallback");
			}
			foreach (TMP_FontAsset fallback in asset.fallbackFontAssetTable)
			{
				// A deleted asset's reference reads as a destroyed object; the
				// committed table has none, and the runtime chain only carries
				// live assets.
				if (fallback == null)
				{
					continue;
				}
				if (!chain.Contains(fallback))
				{
					problems.Add(asset.name + ": the runtime chain lost the static fallback " + fallback.name);
				}
			}
			if (twin.material != null)
			{
				UnityEngine.Object.DestroyImmediate(twin.material);
			}
			if (twin.atlasTextures != null && twin.atlasTextures.Length > 0 && twin.atlasTextures[0] != null)
			{
				UnityEngine.Object.DestroyImmediate(twin.atlasTextures[0]);
			}
			UnityEngine.Object.DestroyImmediate(twin);
		}
		Assert.That(checkedAssets, Is.GreaterThan(0), "no static world text font asset found");
		Assert.IsEmpty(problems, string.Join("\n", problems));
	}

	// Every TextMesh in the project belongs to exactly one world text area, so
	// the areas partition the inventory (975 components in 37 assets on the
	// 2026-12-01 snapshot) and no asset is converted by two of them. Reads the
	// YAML class-102 headers instead of opening the assets: opening a scene in
	// a test leaves its edit-mode scripts' state behind.
	[Test]
	public void EveryTextMeshHasOneArea()
	{
		var problems = new List<string>();
		var areas = ((IEnumerable<(string Name, string[] Assets, bool Converted)>)Converter.GetField("Areas").GetValue(null)).ToList();
		var listed = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var area in areas)
		{
			foreach (string asset in area.Assets)
			{
				if (!File.Exists(asset))
				{
					problems.Add(area.Name + ": " + asset + " does not exist");
				}
				else if (listed.TryGetValue(asset, out string other))
				{
					problems.Add(asset + " is in " + other + " and " + area.Name);
				}
				else
				{
					listed[asset] = area.Name;
				}
			}
		}
		foreach (string path in Directory.GetFiles("Assets", "*.prefab", SearchOption.AllDirectories).Concat(Directory.GetFiles("Assets", "*.unity", SearchOption.AllDirectories)))
		{
			string asset = path.Replace('\\', '/');
			if (asset.Contains("/WorldTextConverterTest/", StringComparison.Ordinal) || !File.ReadAllText(asset).Contains("\n--- !u!102 &", StringComparison.Ordinal))
			{
				continue;
			}
			if (!listed.ContainsKey(asset))
			{
				problems.Add(asset + " has TextMesh components but is in no area");
			}
		}
		Assert.IsEmpty(problems, string.Join("\n", problems));
	}

	// The converted areas' prefabs have no TextMesh left, and every text is
	// TextMeshPro followed by its layout on its MeshRenderer, so it keeps the
	// renderer, the scripts and their order. (Scenes are checked by
	// WorldTextConverter.Verify; tests do not open scenes.)
	[Test]
	public void ConvertedPrefabsHaveNoTextMesh()
	{
		var problems = new List<string>();
		foreach (var (area, assets, converted) in (IEnumerable<(string, string[], bool)>)Converter.GetField("Areas").GetValue(null))
		{
			if (!converted)
			{
				continue;
			}
			foreach (string asset in assets.Where(asset => asset.EndsWith(".prefab", StringComparison.Ordinal)))
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
				foreach (TextMesh legacy in prefab.GetComponentsInChildren<TextMesh>(true))
				{
					problems.Add(area + ": " + asset + ": " + legacy.name + " is a TextMesh");
				}
				foreach (TextMeshPro text in prefab.GetComponentsInChildren<TextMeshPro>(true))
				{
					Component[] components = text.GetComponents<Component>();
					int index = Array.IndexOf(components, text);
					if (index + 1 >= components.Length || components[index + 1] == null || components[index + 1].GetType().Name != "WorldTextLayout" || text.GetComponent<MeshRenderer>() == null)
					{
						problems.Add(area + ": " + asset + ": " + text.name + " is not TextMeshPro + WorldTextLayout on its MeshRenderer");
					}
				}
			}
		}
		Assert.IsEmpty(problems, string.Join("\n", problems));
	}

	// Converted world text is TextMeshPro; code that still looks it up with a
	// TextMesh-only GetComponent finds nothing. The loot crate reward labels
	// kept their prefab placeholder "160" and the King's Favourite dialog kept
	// its literal "{0}" after the shop conversion for exactly this reason.
	// This is the static half of the sweep: a file may only use such a lookup
	// if it also has the TextMeshPro lookup (a dual path), or if it belongs to
	// one of the areas not converted yet. That list shrinks as the areas
	// convert; a file here that no longer has a lookup fails so it cannot rot.
	[Test]
	public void NoTextMeshOnlyLookupsOutsideTheUnconvertedAreas()
	{
		var unconverted = new HashSet<string>(StringComparer.Ordinal)
		{
			// cakerace (CakeRaceMenu, its results, the leaderboard and the
			// season end dialog).
			"Assets/Scripts/Assembly-CSharp/CakeRaceMenu.cs",
			"Assets/Scripts/Assembly-CSharp/CakeRaceReplayEntry.cs",
			"Assets/Scripts/Assembly-CSharp/LeaderboardDialog.cs",
			"Assets/Scripts/Assembly-CSharp/LeaderboardEntry.cs",
			"Assets/Scripts/Assembly-CSharp/LeaderboardPlayerInfo.cs",
			"Assets/Scripts/Assembly-CSharp/LeaderboardSeasonEndDialog.cs",
			"Assets/Scripts/Assembly-CSharp/OnlineNotice.cs",
			"Assets/Scripts/Assembly-CSharp/TextMeshLocaleShader.cs",
			// credits.
			"Assets/Scripts/Assembly-CSharp/CreditsCluster.cs",
			"Assets/Scripts/Assembly-CSharp/CreditsScroller.cs",
			// Legacy-only helpers.
			"Assets/Scripts/Assembly-CSharp/TextMeshLocale.cs",
			"Assets/Scripts/Assembly-CSharp/Desktop/ScreenshotCapture.cs",
		};
		// A TextMesh lookup is fine when the same script also has the
		// TextMeshPro lookup for the same call, which is what a dual path
		// looks like; only the TextMesh half is a bug.
		var lookups = new (string Legacy, string Converted)[]
		{
			("GetComponent<TextMesh>", "GetComponent<TMP_Text>"),
			("GetComponentInChildren<TextMesh>", "GetComponentInChildren<TMP_Text>"),
			("GetComponentsInChildren<TextMesh>", "GetComponentsInChildren<TMP_Text>"),
			("GetComponents<TextMesh>", "GetComponents<TMP_Text>"),
		};
		var problems = new List<string>();
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (string path in Directory.GetFiles("Assets/Scripts/Assembly-CSharp", "*.cs", SearchOption.AllDirectories))
		{
			string script = path.Replace('\\', '/');
			string source = StripCommentsAndStrings(File.ReadAllText(script));
			foreach (var (legacy, convertedLookup) in lookups)
			{
				if (!source.Contains(legacy) || source.Contains(convertedLookup))
				{
					continue;
				}
				seen.Add(script);
				if (!unconverted.Contains(script))
				{
					problems.Add(script + ": " + legacy + " only");
				}
			}
		}
		foreach (string stillListed in unconverted.Where(script => !seen.Contains(script)))
		{
			problems.Add(stillListed + " is in the unconverted list but has no TextMesh-only lookup any more");
		}
		Assert.IsEmpty(problems, string.Join("\n", problems));
	}

	// Removes comments and string/char literals so a lookup name in a comment
	// or a message cannot trip the check above.
	private static string StripCommentsAndStrings(string source)
	{
		var text = new StringBuilder(source.Length);
		for (int i = 0; i < source.Length; i++)
		{
			char c = source[i];
			if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
			{
				while (i < source.Length && source[i] != '\n')
				{
					i++;
				}
				text.Append('\n');
			}
			else if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
			{
				i += 2;
				while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/'))
				{
					i++;
				}
				i++;
			}
			else if (c == '"' || c == '\'')
			{
				char quote = c;
				i++;
				while (i < source.Length)
				{
					if (source[i] == '\\')
					{
						i += 2;
						continue;
					}
					if (source[i] == quote)
					{
						break;
					}
					i++;
				}
			}
			else
			{
				text.Append(c);
			}
		}
		return text.ToString();
	}

	// A holder with two same-named instances of a converted prefab keeps
	// pointing at the second instance's text, not at the prefab's own text
	// that every instance shares, and a prefab with two same-named texts at
	// the second; Verify sees a reference moved to the first instance. Converts a throwaway prefab in a temporary folder, which it
	// deletes again.
	[Test]
	public void ConverterKeepsPrefabInstanceReferences()
	{
		const string folder = "Assets/WorldTextConverterTest";
		const string counterPath = folder + "/Counter.prefab";
		const string holderPath = folder + "/Holder.prefab";
		const string capturePath = "Temp/WorldTextConverterTest/references.json";
		var assets = new[] { counterPath };
		AssetDatabase.CreateFolder("Assets", "WorldTextConverterTest");
		try
		{
			var font = Resources.Load<Font>("Localization/Fonts/CCBattleCryRegular");
			// Two texts with the same name; the prefab points at the second.
			var counter = new GameObject("Counter");
			foreach (string text in new[] { "12", "34" })
			{
				var label = new GameObject("Label");
				label.transform.SetParent(counter.transform, false);
				var textMesh = label.AddComponent<TextMesh>();
				textMesh.font = font;
				textMesh.text = text;
				label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
			}
			var own = counter.AddComponent<WorldTextConverterTestHolder>();
			own.text = counter.transform.GetChild(1).GetComponent<TextMesh>();
			own.label = counter.transform.GetChild(1);
			PrefabUtility.SaveAsPrefabAsset(counter, counterPath);
			UnityEngine.Object.DestroyImmediate(counter);

			var holder = new GameObject("Holder");
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(counterPath);
			PrefabUtility.InstantiatePrefab(prefab, holder.transform);
			var second = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder.transform);
			var references = holder.AddComponent<WorldTextConverterTestHolder>();
			references.text = second.transform.GetChild(1).GetComponent<TextMesh>();
			references.label = second.transform.GetChild(1);
			PrefabUtility.SaveAsPrefabAsset(holder, holderPath);
			UnityEngine.Object.DestroyImmediate(holder);

			Converter.GetMethod("CaptureReferences", new[] { typeof(string[]), typeof(string) }).Invoke(null, new object[] { assets, capturePath });
			string report = (string)Converter.GetMethod("Convert", new[] { typeof(string[]), typeof(string), typeof(string) }).Invoke(null, new object[] { assets, capturePath, folder });
			StringAssert.Contains("Verified", report);

			var savedCounter = AssetDatabase.LoadAssetAtPath<GameObject>(counterPath).GetComponent<WorldTextConverterTestHolder>();
			Assert.That(savedCounter.text, Is.SameAs(savedCounter.transform.GetChild(1).GetComponent<TextMeshPro>()));
			Assert.That(savedCounter.label, Is.SameAs(savedCounter.transform.GetChild(1)));
			Assert.That(savedCounter.transform.GetChild(1).GetComponent<TextMeshPro>().text, Is.EqualTo("34"));

			var saved = AssetDatabase.LoadAssetAtPath<GameObject>(holderPath).GetComponent<WorldTextConverterTestHolder>();
			Transform secondLabel = saved.transform.GetChild(1).GetChild(1);
			Assert.That(saved.text, Is.InstanceOf<TextMeshPro>());
			Assert.That(saved.text, Is.SameAs(secondLabel.GetComponent<TextMeshPro>()));
			Assert.That(saved.label, Is.SameAs(secondLabel));

			GameObject contents = PrefabUtility.LoadPrefabContents(holderPath);
			try
			{
				contents.GetComponent<WorldTextConverterTestHolder>().text = contents.transform.GetChild(0).GetChild(1).GetComponent<TextMeshPro>();
				PrefabUtility.SaveAsPrefabAsset(contents, holderPath);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(contents);
			}
			StringAssert.Contains("not at the instance's text", (string)Converter.GetMethod("Verify", new[] { typeof(string[]), typeof(string) }).Invoke(null, new object[] { assets, capturePath }));
		}
		finally
		{
			AssetDatabase.DeleteAsset(folder);
			if (System.IO.Directory.Exists("Temp/WorldTextConverterTest"))
			{
				System.IO.Directory.Delete("Temp/WorldTextConverterTest", true);
			}
		}
	}

	private static bool HasCharacter(TMP_FontAsset fontAsset, char c)
	{
		if (fontAsset.characterLookupTable.ContainsKey(c))
		{
			return true;
		}
		return fontAsset.fallbackFontAssetTable != null && fontAsset.fallbackFontAssetTable.Any(fallback => fallback != null && fallback.characterLookupTable.ContainsKey(c));
	}

	private static T Call<T>(string name)
	{
		return (T)Parity.GetMethod(name, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
	}

	private static T Field<T>(string name)
	{
		return (T)Parity.GetField(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);
	}
}
