#if UNITY_EDITOR
using System;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>The build configuration tests' entry points into the game code.</summary>
	// The EditMode test assembly cannot reference Assembly-CSharp, so it compares
	// the readers through this editor-only helper. The old-reader helpers were
	// removed with JsonFx; the remaining helpers supply the captured expected values
	// and the case-sensitivity cases.
	public static class BuildConfigurationTestSupport
	{
		public static string[] ShippedNew()
		{
			return Snapshot(BuildConfigurationReader.Read(ShippedJson()));
		}

		public static string[] ParseNew(string json)
		{
			return Snapshot(BuildConfigurationReader.Read(json));
		}

		private static string ShippedJson()
		{
			TextAsset asset = Resources.Load<TextAsset>("gameConfig");
			if (asset == null)
			{
				throw new InvalidOperationException("Resources/gameConfig.bytes is missing.");
			}
			return asset.text;
		}

		private static string[] Snapshot(BuildConfiguration configuration)
		{
			return new[]
			{
				"EnableRovioNews=" + configuration.EnableRovioNews,
				"EnableCheats=" + configuration.EnableCheats,
				"LessCheats=" + configuration.LessCheats,
				"EnableTrialModeSimulation=" + configuration.EnableTrialModeSimulation,
				"SvnRevision=" + configuration.SvnRevision,
				"ApplicationVersion=" + configuration.ApplicationVersion,
				"BuildTypeChina=" + configuration.BuildTypeChina,
				"BuildTypeAppUp=" + configuration.BuildTypeAppUp,
				"BuildTypeHD=" + configuration.BuildTypeHD,
				"BuildTypeContentLimited=" + configuration.BuildTypeContentLimited,
				"DevelopmentBuild=" + configuration.DevelopmentBuild,
				"ScriptDebugging=" + configuration.ScriptDebugging
			};
		}
	}
}
#endif
