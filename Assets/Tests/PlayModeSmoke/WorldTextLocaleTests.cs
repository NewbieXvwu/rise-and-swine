using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>Checks that a language change refreshes the fallback glyphs of an existing label.</summary>
	[PrebuildSetup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	public sealed class WorldTextLocaleTests
	{
		[UnityTest]
		public IEnumerator LanguageChangeRefreshesTheFallbackGlyphOnAnExistingLabel()
		{
			Type eventType = Type.GetType("RiseAndSwine.Localization.LocalizationReloaded, Assembly-CSharp", true);
			MethodInfo send = Type.GetType("RiseAndSwine.Core.EventManager, Assembly-CSharp", true).GetMethod("Send").MakeGenericMethod(eventType);
			Type localizerType = Type.GetType("RiseAndSwine.Localization.Localizer, Assembly-CSharp", true);
			UnityEngine.Object localizer = UnityEngine.Object.FindAnyObjectByType(localizerType);
			string originalLocale = localizer ? (string)localizerType.GetProperty("CurrentLocale").GetValue(localizer) : null;
			TMP_FontAsset font = Resources.Load<TMP_FontAsset>("localization/fonts/CCBattleCryRegular SDF");
			Assert.IsNotNull(font);
			var label = new GameObject("CJK fallback label").AddComponent<TextMeshPro>();
			try
			{
				label.font = font;
				label.text = "解";
				int fallbackCount = font.fallbackFontAssetTable.Count;
				foreach (var (locale, expected) in new[] {
					("ja-JP", "mochiypoppone-regular SDF"), ("zh-TW", "lxgwmarkergothic-regular SDF"),
					("zh-CN", "zcoolkuaile-regular SDF"), ("ja-JP", "mochiypoppone-regular SDF") })
				{
					send.Invoke(null, new[] { Activator.CreateInstance(eventType, new object[] { locale }) });
					yield return null;
					Canvas.ForceUpdateCanvases();
					Assert.AreEqual(1, label.textInfo.characterCount, locale);
					Assert.AreEqual(expected, label.textInfo.characterInfo[0].fontAsset.name, locale);
					Assert.AreEqual(fallbackCount, font.fallbackFontAssetTable.Count, locale);
				}
			}
			finally
			{
				UnityEngine.Object.Destroy(label.gameObject);
				send.Invoke(null, new[] { Activator.CreateInstance(eventType, new object[] { originalLocale }) });
			}
		}
	}
}
