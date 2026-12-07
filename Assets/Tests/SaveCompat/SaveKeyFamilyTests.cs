using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace RiseAndSwine.SaveCompatTests
{
	/// <summary>
	/// Each key family of the save key catalogues (RiseAndSwine.Saves) gives the
	/// text its call sites built before the family existed. The expected side of
	/// every case is the call site's expression, copied verbatim with its
	/// arguments renamed to the family's parameters. The tests cannot reference
	/// Assembly-CSharp, so the families are called by reflection, and a family
	/// without a test here fails EveryKeyFamilyIsCompared.
	/// </summary>
	public sealed class SaveKeyFamilyTests
	{
		private static readonly string[] s_catalogues = { "ProgressKeys", "SettingsKeys", "PrefsKeys", "ProgressTimerIds" };

		// Scene, level, button, sandbox and dessert names as the game has them,
		// plus the empty string and null, which concatenate as empty.
		private static readonly string[] s_names = { "Level_01", "S-F", "R-1", "RaceLevelButton_R-1", "Episode2LevelSelection", "StarBox0", "Cupcake", "daily_challenge_timer", "LootCrateSlot_2", "a b,c", string.Empty, null };

		private static readonly int[] s_numbers = { 0, 1, 2, 3, 7, 15, 123456, -4, int.MaxValue, int.MinValue };

		private static readonly HashSet<string> s_compared = new HashSet<string>();

		private static Type CatalogueType(string catalogue) =>
			Type.GetType("RiseAndSwine.Saves." + catalogue + ", Assembly-CSharp", throwOnError: true);

		private static string Family(string catalogue, string method, params object[] arguments)
		{
			s_compared.Add(catalogue + "." + method);
			MethodInfo family = CatalogueType(catalogue).GetMethod(method, BindingFlags.Public | BindingFlags.Static);
			Assert.That(family, Is.Not.Null, catalogue + "." + method + " is missing");
			return (string)family.Invoke(null, arguments);
		}

		private static void CompareNames(string catalogue, string method, Func<string, string> original)
		{
			foreach (string name in s_names)
			{
				Assert.That(Family(catalogue, method, name), Is.EqualTo(original(name)), catalogue + "." + method + "(\"" + name + "\")");
			}
		}

		private static void CompareNumbers(string catalogue, string method, Func<int, string> original)
		{
			foreach (int number in s_numbers)
			{
				Assert.That(Family(catalogue, method, number), Is.EqualTo(original(number)), catalogue + "." + method + "(" + number + ")");
			}
		}

		[Test]
		public void SingleNameFamiliesMatchTheirCallSites()
		{
			CompareNames("ProgressKeys", "LevelCompleted", levelName => levelName + "_completed");
			CompareNames("ProgressKeys", "LevelStars", levelName => levelName + "_stars");
			CompareNames("ProgressKeys", "BestTime", levelName => levelName + "_time");
			CompareNames("ProgressKeys", "EpisodeThreeStarred", episode => episode + "_3starred");
			CompareNames("ProgressKeys", "SandboxUnlocked", sandboxIdentifier => "sandbox_unlocked_" + sandboxIdentifier);
			CompareNames("ProgressKeys", "RaceLevelUnlocked", levelIdentifier => "race_level_unlocked_" + levelIdentifier);
			CompareNames("ProgressKeys", "ButtonUnlockState", buttonId => "button_unlock_" + buttonId);
			CompareNames("ProgressKeys", "PartBoxesCollected", levelName => levelName + "_parts");
			CompareNames("ProgressKeys", "Dessert", dessertName => dessertName);
			// TimeManager passed "date" as GameProgress's timerValue.
			CompareNames("ProgressKeys", "TimerDate", timerId => string.Format("{0}_{1}", timerId, "date"));
			CompareNames("SettingsKeys", "ActivePage", sceneName => sceneName + "_active_page");
		}

		[Test]
		public void NumberedFamiliesMatchTheirCallSites()
		{
			CompareNumbers("ProgressKeys", "MinimumLockedLevel", episode => "MinimumLockedLevel" + episode);
			// The data format 1 upgrade passes the sandbox number as i.ToString().
			foreach (int i in s_numbers)
			{
				Assert.That(Family("ProgressKeys", "SandboxUnlocked", i.ToString()), Is.EqualTo("sandbox_unlocked_" + i.ToString()));
				Assert.That(Family("ProgressKeys", "NumberedSandboxUnlocked", i.ToString()), Is.EqualTo("sandbox_unlocked_S-" + i.ToString()));
				Assert.That(Family("ProgressKeys", "LegacySandboxButtonUnlockState", i.ToString()), Is.EqualTo("button_unlock_SandboxLevelButton_" + i.ToString()));
			}
		}

		[Test]
		public void TwoPartFamiliesMatchTheirCallSites()
		{
			foreach (string levelName in s_names)
			{
				foreach (string second in s_names)
				{
					Assert.That(Family("ProgressKeys", "SandboxStar", levelName, second), Is.EqualTo(levelName + "_star_" + second));
					Assert.That(Family("ProgressKeys", "PartBoxCollected", levelName, second), Is.EqualTo(levelName + "_part_" + second));
				}
				foreach (int challengeNumber in s_numbers)
				{
					Assert.That(Family("ProgressKeys", "Challenge", levelName, challengeNumber), Is.EqualTo(levelName + "_challenge_" + challengeNumber));
				}
				// The data format 4 upgrade wrote the challenge numbers as constants.
				Assert.That(Family("ProgressKeys", "Challenge", levelName, 1), Is.EqualTo(levelName + "_challenge_" + 1));
				Assert.That(Family("ProgressKeys", "Challenge", levelName, 2), Is.EqualTo(levelName + "_challenge_" + 2));
			}
			foreach (int episodeIndex in s_numbers)
			{
				foreach (int row in s_numbers)
				{
					Assert.That(Family("ProgressKeys", "RowUnlockStarEffect", episodeIndex, row), Is.EqualTo(string.Concat(new object[]
					{
						"star_effect_ep_",
						episodeIndex,
						"_row_",
						row
					})));
				}
			}
		}

		[Test]
		public void EveryKeyFamilyIsCompared()
		{
			SingleNameFamiliesMatchTheirCallSites();
			NumberedFamiliesMatchTheirCallSites();
			TwoPartFamiliesMatchTheirCallSites();
			List<string> families = s_catalogues
				.SelectMany(catalogue => CatalogueType(catalogue).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
					.Select(method => catalogue + "." + method.Name))
				.ToList();
			Assert.That(families.Where(family => !s_compared.Contains(family)), Is.Empty, "a key family without a comparison");
		}
	}
}
