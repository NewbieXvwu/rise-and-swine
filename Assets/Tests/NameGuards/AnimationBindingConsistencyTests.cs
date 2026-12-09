#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>Checks that animation components and their clips agree.</summary>
	// A legacy Animation must never point at a nonlegacy clip (Unity refuses the
	// pair at runtime), and a converted playback must keep its default clip in
	// m_Clips with the state name the code still uses. Scenes are read as YAML;
	// opening them would run Edit-mode scripts.
	public sealed class AnimationBindingConsistencyTests : NameGuardTest
	{
		private static readonly Regex BlockPattern = new Regex(@"^--- !u!(\d+) &(\d+).*?$(.*?)(?=^--- !u!|\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled);
		private static readonly Regex ClipReference = new Regex(@"\{fileID: 7400000, guid: ([0-9a-f]+)", RegexOptions.Compiled);

		[Test]
		public void LegacyAnimationsOnlyUseLegacyClipsAndPlaybacksKeepTheirStateNames()
		{
			var failures = new List<string>();
			foreach (string path in NameGuardAssets.Paths(".prefab").Concat(NameGuardAssets.Paths(".unity")))
			{
				string text = File.ReadAllText(path);
				foreach (Match block in BlockPattern.Matches(text))
				{
					string body = block.Groups[3].Value;
					string classId = block.Groups[1].Value;
					if (classId == "111")
					{
						foreach (Match reference in ClipReference.Matches(body))
						{
							AnimationClip clip = LoadClip(reference.Groups[1].Value);
							if (!clip)
							{
								failures.Add(path + " Animation references a missing clip " + reference.Groups[1].Value);
							}
							else if (!clip.legacy)
							{
								failures.Add(path + " legacy Animation references nonlegacy clip " + clip.name);
							}
						}
					}
					else if (classId == "114" && body.Contains("m_ClipNames:"))
					{
						CheckPlayback(path, body, failures);
					}
				}
			}
			Assert.IsEmpty(failures, string.Join("\n", failures));
		}

		private static void CheckPlayback(string path, string body, List<string> failures)
		{
			Match defaultMatch = Regex.Match(body, @"^  m_Clip: \{fileID: 7400000, guid: ([0-9a-f]+)", RegexOptions.Multiline);
			bool hasDefault = defaultMatch.Success;
			List<AnimationClip> clips = ClipReferenceLine(body, "m_Clips").Select(LoadClip).ToList();
			List<string> names = ListLines(body, "m_ClipNames");
			if (clips.Count == 0)
			{
				failures.Add(path + " playback has no m_Clips");
				return;
			}
			if (clips.Count != names.Count)
			{
				failures.Add(path + " playback has " + clips.Count + " clips but " + names.Count + " names");
				return;
			}
			if (hasDefault)
			{
				AnimationClip defaultClip = LoadClip(defaultMatch.Groups[1].Value);
				if (!defaultClip || !clips.Contains(defaultClip))
				{
					failures.Add(path + " default clip is not in m_Clips");
				}
			}
			for (int i = 0; i < clips.Count; i++)
			{
				if (!clips[i])
				{
					failures.Add(path + " playback clip " + i + " is missing");
					continue;
				}
				string expected = clips[i].name.EndsWith("_Playback", StringComparison.Ordinal)
					? clips[i].name.Substring(0, clips[i].name.Length - "_Playback".Length)
					: clips[i].name;
				if (names[i] != clips[i].name && names[i] != expected && names[i] != clips[i].name + "_Playback")
				{
					failures.Add(path + " " + clips[i].name + " has state name '" + names[i] + "', expected '" + expected + "' or the asset name");
				}
			}
		}

		private static IEnumerable<string> ClipReferenceLine(string body, string field)
		{
			Match section = Regex.Match(body, @"(?m)^  " + field + @":\n((?:  - \{fileID: 7400000, guid: [0-9a-f]+, type: 2\}\n)+)");
			return section.Success ? ClipReference.Matches(section.Groups[1].Value).Cast<Match>().Select(match => match.Groups[1].Value) : Enumerable.Empty<string>();
		}

		private static List<string> ListLines(string body, string field)
		{
			Match section = Regex.Match(body, @"(?m)^  " + field + @":\n((?:  - .*\n)+)");
			if (!section.Success)
			{
				return new List<string>();
			}
			return section.Groups[1].Value.Split('\n')
				.Where(line => line.StartsWith("  - ", StringComparison.Ordinal))
				.Select(line => line.Substring(4).TrimEnd('\r'))
				.ToList();
		}

		private static AnimationClip LoadClip(string guid)
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
		}
	}
}
#endif
