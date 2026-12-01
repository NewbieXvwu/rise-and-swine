using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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

	// GUI/Text Shader draws over nearer geometry in URP and the Z test text
	// shader does not; the presets the converter makes do the same.
	[Test]
	public void DepthTestIsTextMeshs()
	{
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

	// The pilot texts are TextMeshPro, with their layout, and keep the
	// renderer, the scripts and their order. (The main menu's are checked by
	// WorldTextConverter.Verify; tests do not open scenes.)
	[Test]
	public void PilotPrefabsAreConverted()
	{
		var problems = new List<string>();
		foreach (var (asset, paths) in (IEnumerable<(string, string[])>)Converter.GetField("PilotTexts").GetValue(null))
		{
			if (!asset.EndsWith(".prefab", StringComparison.Ordinal))
			{
				continue;
			}
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
			foreach (string path in paths)
			{
				Transform owner = path.IndexOf('/') < 0 ? prefab.transform : prefab.transform.Find(path.Substring(path.IndexOf('/') + 1));
				if (owner == null)
				{
					problems.Add(asset + ": no " + path);
					continue;
				}
				Component[] components = owner.GetComponents<Component>();
				int text = Array.FindIndex(components, c => c is TextMeshPro);
				if (owner.GetComponent<TextMesh>() != null || text < 0 || text + 1 >= components.Length || components[text + 1] == null || components[text + 1].GetType().Name != "WorldTextLayout" || owner.GetComponent<MeshRenderer>() == null)
				{
					problems.Add(asset + ": " + path + " is not TextMeshPro + WorldTextLayout on its MeshRenderer");
				}
			}
		}
		Assert.IsEmpty(problems, string.Join("\n", problems));
	}

	// A holder with two same-named instances of a converted prefab keeps
	// pointing at the second instance's text, not at the prefab's own text
	// that every instance shares; Verify sees a reference moved to the first
	// instance. Converts a throwaway prefab in a temporary folder, which it
	// deletes again.
	[Test]
	public void ConverterKeepsPrefabInstanceReferences()
	{
		const string folder = "Assets/WorldTextConverterTest";
		const string counterPath = folder + "/Counter.prefab";
		const string holderPath = folder + "/Holder.prefab";
		const string capturePath = "Temp/WorldTextConverterTest/references.json";
		var texts = new[] { (counterPath, new[] { "Counter/Label" }) };
		AssetDatabase.CreateFolder("Assets", "WorldTextConverterTest");
		try
		{
			var font = Resources.Load<Font>("Localization/Fonts/CCBattleCryRegular");
			var counter = new GameObject("Counter");
			var label = new GameObject("Label");
			label.transform.SetParent(counter.transform, false);
			var textMesh = label.AddComponent<TextMesh>();
			textMesh.font = font;
			textMesh.text = "12";
			label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
			PrefabUtility.SaveAsPrefabAsset(counter, counterPath);
			UnityEngine.Object.DestroyImmediate(counter);

			var holder = new GameObject("Holder");
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(counterPath);
			PrefabUtility.InstantiatePrefab(prefab, holder.transform);
			var second = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder.transform);
			var references = holder.AddComponent<WorldTextConverterTestHolder>();
			references.text = second.transform.Find("Label").GetComponent<TextMesh>();
			references.label = second.transform.Find("Label");
			PrefabUtility.SaveAsPrefabAsset(holder, holderPath);
			UnityEngine.Object.DestroyImmediate(holder);

			Converter.GetMethod("CaptureReferences", new[] { texts.GetType(), typeof(string) }).Invoke(null, new object[] { texts, capturePath });
			string report = (string)Converter.GetMethod("Convert", new[] { texts.GetType(), typeof(string), typeof(string) }).Invoke(null, new object[] { texts, capturePath, folder });
			StringAssert.Contains("Verified", report);

			var saved = AssetDatabase.LoadAssetAtPath<GameObject>(holderPath).GetComponent<WorldTextConverterTestHolder>();
			Transform secondLabel = saved.transform.GetChild(1).Find("Label");
			Assert.That(saved.text, Is.InstanceOf<TextMeshPro>());
			Assert.That(saved.text, Is.SameAs(secondLabel.GetComponent<TextMeshPro>()));
			Assert.That(saved.label, Is.SameAs(secondLabel));

			GameObject contents = PrefabUtility.LoadPrefabContents(holderPath);
			try
			{
				contents.GetComponent<WorldTextConverterTestHolder>().text = contents.transform.GetChild(0).Find("Label").GetComponent<TextMeshPro>();
				PrefabUtility.SaveAsPrefabAsset(contents, holderPath);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(contents);
			}
			StringAssert.Contains("not at the instance's text", (string)Converter.GetMethod("Verify", new[] { texts.GetType(), typeof(string) }).Invoke(null, new object[] { texts, capturePath }));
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
