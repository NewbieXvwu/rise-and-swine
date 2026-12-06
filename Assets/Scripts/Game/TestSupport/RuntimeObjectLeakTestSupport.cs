#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Test-only: makes, in Play mode, every kind of object the game builds in
	/// code and keeps in a static cache or a hidden asset: a UI Toolkit document
	/// with its panel settings, TextCore font assets with their CJK fallbacks,
	/// and a TextMeshPro locale material. PlayModeObjectLeakTests checks that
	/// none of them outlives Play mode.
	/// </summary>
	public static class RuntimeObjectLeakTestSupport
	{
		private const string WorldFontPath = "localization/fonts/AngryBirds-Regular SDF";
		private const float LabelSize = 24f;

		// The objects made, without the document's host, which Play mode
		// destroys anyway.
		public static UnityEngine.Object[] MakeRuntimeObjects()
		{
			var made = new List<UnityEngine.Object>();
			var host = new GameObject("Runtime object leak probe");
			UIDocument document = RuntimeUi.CreateDocument(host, 0);
			made.Add(document.panelSettings);
			made.Add(document.panelSettings.themeStyleSheet);
			foreach (string locale in new[] { "en-EN", "zh-CN", "zh-TW", "ja-JP" })
			{
				FontDefinition definition = RuntimeUi.PlainFont(locale);
				Label label = RuntimeUi.Text("Bad Piggies 猪 豬 豚", LabelSize, Color.white);
				label.style.unityFontDefinition = definition;
				document.rootVisualElement.Add(label);
				FontAsset fontAsset = definition.fontAsset;
				if (fontAsset == null)
				{
					throw new InvalidOperationException("RuntimeUi.PlainFont(\"" + locale + "\") made no font asset.");
				}
				made.Add(fontAsset);
				made.AddRange(fontAsset.fallbackFontAssetTable);
			}
			TMP_FontAsset font = Resources.Load<TMP_FontAsset>(WorldFontPath);
			if (font == null)
			{
				throw new InvalidOperationException("No TextMeshPro font at Resources/" + WorldFontPath + ".");
			}
			made.Add(WorldText.LocaleMaterial(font, font.material));
			return made.ToArray();
		}
	}
}
#endif
