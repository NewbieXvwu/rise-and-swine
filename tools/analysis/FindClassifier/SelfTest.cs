using System.Text;

namespace FindClassifier;

/// <summary>
/// `FindClassifier self-test`: classifies a small fixture repository and
/// compares every site with the `// expect:` comment on its line, which
/// lists the class or first Manual reason of each Find call on the line, in
/// column order. Every Find call must be on such a line, and every listed
/// one must be found.
/// </summary>
internal static class SelfTest
{
	private const string PanelGuid = "a0000000000000000000000000000001";
	private const string SubPanelGuid = "a0000000000000000000000000000002";
	private const string MoverGuid = "a0000000000000000000000000000003";
	private const string FreshGuid = "a0000000000000000000000000000004";
	private const string SpawnedGuid = "a0000000000000000000000000000005";
	private const string UnusedGuid = "a0000000000000000000000000000006";
	private const string ScenerGuid = "a0000000000000000000000000000007";
	private const string HelperGuid = "a0000000000000000000000000000008";
	// Probe has a user, so its only reason is that it is test support.
	private const string ProbeGuid = "a0000000000000000000000000000009";
	private const string PanelPrefabGuid = "b0000000000000000000000000000001";
	private const string NestedPrefabGuid = "b0000000000000000000000000000002";

	private static readonly Dictionary<string, string> Scripts = new()
	{
		["Ui/Panel.cs"] = """
			using System.Collections.Generic;
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Panel : MonoBehaviour
				{
					private const string BodyName = "Body";
					[SerializeField] private Transform m_other;

					private void Awake()
					{
						transform.Find("Body"); // expect: Auto
						base.transform.Find("Body/Label"); // expect: Auto
						gameObject.transform.Find(BodyName); // expect: Auto
						transform.Find("Body").Find("Label"); // expect: Auto, Auto
						transform.Find("Dup"); // expect: ambiguous: duplicate sibling names
						transform.Find("OnlyA"); // expect: target missing in some users
						transform.Find("Extra"); // expect: target missing in some users
						transform.Find("Nowhere"); // expect: target missing in every user
						transform.Find("Quoted Name"); // expect: Auto
						transform.Find("Kärry"); // expect: Auto
						transform.Find("Body//Label"); // expect: unusual path
						transform.Find("Made"); // expect: name given at run time
						transform.Find("Slot3"); // expect: name given at run time
						m_other.Find("Body"); // expect: receiver is not the script's own transform
						new List<int>().Find(x => x > 0);
						GameObject.Find("UniqueThing"); // expect: script on a prefab: the searched scene is not known
					}

					private void Lookup(string name, GameObject other)
					{
						transform.Find(name); // expect: non-literal path
						transform.Find(name).Find("Label"); // expect: non-literal path, non-literal path
						GameObject gameObject = other;
						gameObject.transform.Find("Body"); // expect: receiver is not the script's own transform
						GameObject.Find("UniqueThing").transform.Find("Body"); // expect: script on a prefab: the searched scene is not known, lookup under a GameObject.Find result
			#if UNITY_EDITOR
						transform.Find("Body"); // expect: Editor-only code
			#endif
					}
				}
			}
			""",
		["Ui/SubPanel.cs"] = """
			namespace Fixture.Ui
			{
				public class SubPanel : Panel
				{
				}
			}
			""",
		["Ui/Mover.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Mover : MonoBehaviour
				{
					[SerializeField] private Transform m_target;

					private void Start()
					{
						transform.Find("Body"); // expect: type changes the hierarchy at run time
						m_target.parent = null;
					}
				}
			}
			""",
		["Ui/Fresh.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Fresh : MonoBehaviour
				{
					[SerializeField] private GameObject m_prefab;
					[SerializeField] private HingeJoint m_joint;

					private void Start()
					{
						transform.Find("Body"); // expect: Auto
						GameObject gameObject = Instantiate<GameObject>(m_prefab);
						gameObject.transform.parent = transform;
						gameObject.name = m_prefab.name;
						Transform made = new GameObject("Twin").transform;
						made.SetParent(transform);
						Destroy(m_joint);
						Destroy(gameObject);
						transform.parent = null;
					}
				}
			}
			""",
		["Ui/Spawned.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Spawned : MonoBehaviour
				{
					private void Start()
					{
						transform.Find("Body"); // expect: script added at run time
					}
				}
			}
			""",
		["Ui/Unused.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Unused : MonoBehaviour
				{
					private void Start()
					{
						transform.Find("Body"); // expect: no prefab or scene uses the script
					}
				}
			}
			""",
		["Ui/Scener.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Scener : MonoBehaviour
				{
					private void Start()
					{
						GameObject.Find("UniqueThing"); // expect: Auto
						GameObject.Find("Dup"); // expect: name not unique across scenes and prefabs
						GameObject.Find("Sleeper"); // expect: target or an ancestor is inactive
						GameObject.Find("UniqueThing/Child"); // expect: GameObject.Find with a path
						GameObject.Find("Nowhere"); // expect: no object of that name in any scene or prefab
						GameObject.Find("Elsewhere"); // expect: target not in the script's scene
					}
				}
			}
			""",
		["Ui/Helper.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public static class Helper
				{
					public static void Make(GameObject host, Transform root, int i)
					{
						root.Find("Body"); // expect: not in a component
						host.AddComponent<Spawned>();
						new GameObject("Made");
						host.name = "Slot" + i;
					}
				}
			}
			""",
		["TestSupport/Probe.cs"] = """
			using UnityEngine;

			namespace Fixture.TestSupport
			{
				public class Probe : MonoBehaviour
				{
					private void Start()
					{
						transform.Find("Body"); // expect: test support code
					}
				}
			}
			""",
	};

	public static int Run()
	{
		var root = Path.Combine(Path.GetTempPath(), "rs-findclassifier-selftest-" + Guid.NewGuid().ToString("N"));
		try
		{
			WriteFixture(root);
			var (results, assets) = Program.Run(root);
			var failures = Check(root, results);
			failures.AddRange(assets.Problems.Select(p => $"unexpected asset problem: {p}"));
			var report = Classifier.Report(results, assets, "self-test");
			if (!report.Contains("| **All** |", StringComparison.Ordinal))
				failures.Add("the report has no totals");
			failures.AddRange(RewriteTest());
			foreach (var failure in failures)
				Console.Error.WriteLine($"self-test: {failure}");
			Console.WriteLine(failures.Count == 0
				? $"FindClassifier self-test passed ({results.Count} sites)."
				: $"FindClassifier self-test failed ({failures.Count}).");
			return failures.Count == 0 ? 0 : 1;
		}
		finally
		{
			if (Directory.Exists(root))
				Directory.Delete(root, recursive: true);
		}
	}

	private const string CardGuid = "c0000000000000000000000000000001";
	private const string ChainGuid = "c0000000000000000000000000000002";
	private const string StagedGuid = "c0000000000000000000000000000003";

	private const string AttributeSource = """
		using System;

		namespace RiseAndSwine.Core
		{
			public sealed class FormerFindPathAttribute : Attribute
			{
				public FormerFindPathAttribute(string path) { }
			}
		}
		""";

	// Title is only used as a GameObject; Body/Label as a Transform, and
	// m_label is taken; Icon both ways, and a local takes m_icon. Missing
	// is Manual, so a folder selection skips it and naming it is refused.
	private const string CardSource = """
		using UnityEngine;

		namespace Fixture.Ui
		{
			public class Card : MonoBehaviour
			{
				private void Awake()
				{
					Transform m_icon = null;
					transform.Find("Title").gameObject.SetActive(false);
					Transform label = transform.Find("Body/Label");
					transform.Find("Title").gameObject.SetActive(true);
					(transform.Find("Icon")).gameObject.SetActive(true);
					transform.Find("Icon").localScale = label.localScale;
					m_label = base.transform.Find("Body/Label").GetComponent<Renderer>();
					transform.Find("Missing");
				}

				private Renderer m_label;
			}
		}
		""";

	private const string CardExpected = """
		using RiseAndSwine.Core;
		using UnityEngine;

		namespace Fixture.Ui
		{
			public class Card : MonoBehaviour
			{
				private void Awake()
				{
					Transform m_icon = null;
					m_title.SetActive(false);
					Transform label = m_bodyLabel;
					m_title.SetActive(true);
					(m_iconTransform).gameObject.SetActive(true);
					m_iconTransform.localScale = label.localScale;
					m_label = m_bodyLabel.GetComponent<Renderer>();
					transform.Find("Missing");
				}

				private Renderer m_label;

				[FormerFindPath("Title")]
				[SerializeField]
				private GameObject m_title;

				[FormerFindPath("Body/Label")]
				[SerializeField]
				private Transform m_bodyLabel;

				[FormerFindPath("Icon")]
				[SerializeField]
				private Transform m_iconTransform;
			}
		}
		""";

	private const string ChainSource = """
		using UnityEngine;

		namespace Fixture.Ui
		{
			public class Chain : MonoBehaviour
			{
				private void Awake()
				{
					transform.Find("Body").Find("Label");
				}
			}
		}
		""";

	private const string StagedSource = """
		using UnityEngine;

		namespace Fixture.Ui
		{
			public class Staged : MonoBehaviour
			{
				private void Awake()
				{
					transform.Find("Body");
				}
			}
		}
		""";

	// `rewrite` on a fixture: the exact text of a rewritten file, a folder
	// selection that takes only Auto sites, and the refusals.
	private static List<string> RewriteTest()
	{
		var failures = new List<string>();
		var root = Path.Combine(Path.GetTempPath(), "rs-findclassifier-rewrite-" + Guid.NewGuid().ToString("N"));
		try
		{
			var files = new Dictionary<string, (string Text, string Guid)>
			{
				["Core/FormerFindPathAttribute.cs"] = (AttributeSource, "c0000000000000000000000000000009"),
				["Ui/Card.cs"] = (CardSource, CardGuid),
				["Chain/Chain.cs"] = (ChainSource, ChainGuid),
				["Staged/Staged.cs"] = (StagedSource, StagedGuid),
			};
			foreach (var (file, (text, guid)) in files)
			{
				var path = Path.Combine(root, Code.GameFolder + file);
				Directory.CreateDirectory(Path.GetDirectoryName(path)!);
				File.WriteAllText(path, text + "\n");
				File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n");
			}
			Write(root, "Assets/Prefabs/Card.prefab", "d0000000000000000000000000000001", Yaml(new Go("Card", new[] { CardGuid, ChainGuid },
				new Go("Title"), new Go("Body", null, new Go("Label")), new Go("Icon"))));
			Write(root, "Assets/Scenes/Stage.unity", "d0000000000000000000000000000002", Yaml(new Go("Stage", new[] { StagedGuid }, new Go("Body"))));

			var code = Code.Load(root);
			var results = Classifier.Classify(code, Assets.Load(root));
			List<string> Refusals(params string[] selectors) => Rewrite.Plan(code, results, selectors).Errors;

			var (edits, migrated, errors) = Rewrite.Plan(code, results, new[] { "Ui/" });
			failures.AddRange(errors.Select(e => $"rewrite Ui/: unexpected refusal: {e}"));
			var card = Code.GameFolder + "Ui/Card.cs";
			if (errors.Count == 0)
			{
				if (migrated.Count != 6)
					failures.Add($"rewrite Ui/: expected 6 sites, got {migrated.Count}");
				if (!edits.TryGetValue(card, out var rewritten) || rewritten != CardExpected + "\n")
					failures.Add($"rewrite Ui/: Card.cs is not as expected:\n{rewritten}");
			}
			var missing = results.Single(r => r.Site.Argument == "Missing");
			if (missing.Auto)
				failures.Add("rewrite fixture: Missing should be Manual");
			var site = $"Ui/Card.cs:{missing.Site.Line}:{missing.Site.Column}";
			if (!Refusals(site).Any(e => e.Contains("Manual", StringComparison.Ordinal)))
				failures.Add($"rewrite {site}: a Manual site was not refused");
			if (!Refusals("Chain/").Any(e => e.Contains("chain", StringComparison.Ordinal)))
				failures.Add("rewrite Chain/: a chained Find was not refused");
			if (!results.Single(r => r.Site.File.EndsWith("Staged.cs", StringComparison.Ordinal)).Auto)
				failures.Add("rewrite fixture: Staged should be Auto");
			if (!Refusals("Staged/").Any(e => e.Contains("scene", StringComparison.Ordinal)))
				failures.Add("rewrite Staged/: a script a scene uses was not refused");
			if (!Refusals("Nowhere/").Any())
				failures.Add("rewrite Nowhere/: an empty selection was not refused");
		}
		finally
		{
			if (Directory.Exists(root))
				Directory.Delete(root, recursive: true);
		}
		return failures;
	}

	private static List<string> Check(string root, List<Result> results)
	{
		var failures = new List<string>();
		var expected = new Dictionary<(string File, int Line), List<string>>();
		foreach (var (file, _) in Scripts)
		{
			var path = Code.GameFolder + file;
			var lines = File.ReadAllLines(Path.Combine(root, path));
			for (var i = 0; i < lines.Length; i++)
			{
				var marker = lines[i].IndexOf("// expect: ", StringComparison.Ordinal);
				if (marker >= 0)
					expected[(path, i + 1)] = lines[i][(marker + "// expect: ".Length)..].Split(", ").Select(s => s.Trim()).ToList();
			}
		}
		foreach (var group in results.GroupBy(r => (r.Site.File, r.Site.Line)))
		{
			var actual = group.OrderBy(r => r.Site.Column).Select(r => r.Auto ? "Auto" : r.Reasons[0].Key).ToList();
			if (!expected.Remove(group.Key, out var wanted))
			{
				failures.Add($"{group.Key.File}:{group.Key.Line}: unexpected site(s): {string.Join(", ", actual)}");
				continue;
			}
			if (!actual.SequenceEqual(wanted))
			{
				var all = string.Join(" / ", group.OrderBy(r => r.Site.Column).Select(r => string.Join("; ", r.Reasons.Select(x => $"{x.Key} ({x.Detail})"))));
				failures.Add($"{group.Key.File}:{group.Key.Line}: expected {string.Join(", ", wanted)}, got {string.Join(", ", actual)} [{all}]");
			}
		}
		foreach (var ((file, line), wanted) in expected)
			failures.Add($"{file}:{line}: expected {string.Join(", ", wanted)}, found no site");
		return failures;
	}

	private static void WriteFixture(string root)
	{
		var guids = new Dictionary<string, string>
		{
			["Ui/Panel.cs"] = PanelGuid,
			["Ui/SubPanel.cs"] = SubPanelGuid,
			["Ui/Mover.cs"] = MoverGuid,
			["Ui/Fresh.cs"] = FreshGuid,
			["Ui/Spawned.cs"] = SpawnedGuid,
			["Ui/Unused.cs"] = UnusedGuid,
			["Ui/Scener.cs"] = ScenerGuid,
			["Ui/Helper.cs"] = HelperGuid,
			["TestSupport/Probe.cs"] = ProbeGuid,
		};
		foreach (var (file, text) in Scripts)
		{
			var path = Path.Combine(root, Code.GameFolder + file);
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, text.Replace("\n", Environment.NewLine));
			File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guids[file]}\n");
		}

		// PanelA: a Panel with every child the cases look for, Dup twice.
		var panelA = new Go("PanelA", new[] { PanelGuid, MoverGuid, FreshGuid, SpawnedGuid, ProbeGuid },
			new Go("Body", null, new Go("Label")),
			new Go("Dup"), new Go("Dup"),
			new Go("OnlyA"), new Go("Extra"),
			new Go("'Quoted Name'"), new Go("\"K\\xE4rry\""),
			new Go("Made"), new Go("Slot3"));
		// PanelB: a SubPanel without OnlyA, so that case is missing in one user of two.
		var panelB = new Go("PanelB", new[] { SubPanelGuid },
			new Go("Body", null, new Go("Label")),
			new Go("Dup"), new Go("Dup"), new Go("Extra"),
			new Go("'Quoted Name'"), new Go("\"K\\xE4rry\""),
			new Go("Made"), new Go("Slot3"), new Go("Body2"));
		Write(root, "Assets/Prefabs/PanelA.prefab", PanelPrefabGuid, Yaml(panelA));
		Write(root, "Assets/Prefabs/PanelB.prefab", "b0000000000000000000000000000003", Yaml(panelB));
		// A baked level that nests PanelA and renames its Extra child: Extra
		// is missing in that user, and OnlyA is present (a third user).
		var level = Yaml(new Go("Level")).Replace("  m_Children: []\n", "  m_Children:\n  - {fileID: 9001}\n");
		Write(root, "Assets/LevelBaked/level.prefab", NestedPrefabGuid, level + Nested(panelA));
		// The scene: Scener, a unique active UniqueThing, an inactive Sleeper,
		// a Dup that clashes with the prefabs'.
		var scene = Yaml(new Go("Scener", new[] { ScenerGuid }), new Go("UniqueThing"), new Go("Off", null, new Go("Sleeper")) { Active = false }, new Go("Dup"));
		Write(root, "Assets/Scenes/Main.unity", "b0000000000000000000000000000004", scene);
		Write(root, "Assets/Scenes/Other.unity", "b0000000000000000000000000000005", Yaml(new Go("Elsewhere")));
	}

	private static void Write(string root, string path, string guid, string text)
	{
		var full = Path.Combine(root, path);
		Directory.CreateDirectory(Path.GetDirectoryName(full)!);
		File.WriteAllText(full, "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n" + text);
		File.WriteAllText(full + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n");
	}

	private sealed class Go
	{
		public Go(string name, string[]? scripts = null, params Go[] children)
		{
			Name = name;
			ScriptGuids = scripts ?? Array.Empty<string>();
			Children = children;
		}

		public string Name { get; }
		public string[] ScriptGuids { get; }
		public Go[] Children { get; }
		public bool Active { get; init; } = true;
		public long Id { get; set; }
	}

	// GameObject IDs are 100, 200, ...; the Transform is ID + 1, scripts ID + 2 onwards.
	private static string Yaml(params Go[] roots)
	{
		var text = new StringBuilder();
		var next = 100L;
		void Assign(Go go)
		{
			go.Id = next;
			next += 100;
			foreach (var child in go.Children)
				Assign(child);
		}
		void Emit(Go go, Go? parent)
		{
			text.Append($"--- !u!1 &{go.Id}\nGameObject:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n");
			text.Append($"  serializedVersion: 6\n  m_Component:\n  - component: {{fileID: {go.Id + 1}}}\n  m_Layer: 0\n  m_Name: {go.Name}\n  m_TagString: Untagged\n  m_IsActive: {(go.Active ? 1 : 0)}\n");
			text.Append($"--- !u!4 &{go.Id + 1}\nTransform:\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_GameObject: {{fileID: {go.Id}}}\n");
			text.Append(go.Children.Length == 0 ? "  m_Children: []\n" : "  m_Children:\n" + string.Concat(go.Children.Select(c => $"  - {{fileID: {c.Id + 1}}}\n")));
			text.Append($"  m_Father: {{fileID: {(parent == null ? 0 : parent.Id + 1)}}}\n");
			for (var i = 0; i < go.ScriptGuids.Length; i++)
			{
				text.Append($"--- !u!114 &{go.Id + 2 + i}\nMonoBehaviour:\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n");
				text.Append($"  m_GameObject: {{fileID: {go.Id}}}\n  m_Enabled: 1\n  m_Script: {{fileID: 11500000, guid: {go.ScriptGuids[i]}, type: 3}}\n  m_Name: \n");
			}
			foreach (var child in go.Children)
				Emit(child, go);
		}
		foreach (var root in roots)
			Assign(root);
		foreach (var root in roots)
			Emit(root, null);
		return text.ToString();
	}

	// A PrefabInstance of PanelA under the level's root (Transform 101), with
	// Extra renamed, and the stripped root Transform the level lists as its child.
	private static string Nested(Go panelA)
	{
		var extra = panelA.Children.Single(c => c.Name == "Extra");
		var text = new StringBuilder();
		text.Append("--- !u!1001 &9000\nPrefabInstance:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Modification:\n    serializedVersion: 3\n");
		text.Append("    m_TransformParent: {fileID: 101}\n    m_Modifications:\n");
		text.Append($"    - target: {{fileID: {panelA.Id}, guid: {PanelPrefabGuid}, type: 3}}\n      propertyPath: m_Name\n      value: PanelInLevel\n      objectReference: {{fileID: 0}}\n");
		text.Append($"    - target: {{fileID: {extra.Id}, guid: {PanelPrefabGuid}, type: 3}}\n      propertyPath: m_Name\n      value: 'Extra (renamed)'\n      objectReference: {{fileID: 0}}\n");
		text.Append("    m_RemovedComponents: []\n    m_RemovedGameObjects: []\n    m_AddedGameObjects: []\n    m_AddedComponents: []\n");
		text.Append($"  m_SourcePrefab: {{fileID: 100100000, guid: {PanelPrefabGuid}, type: 3}}\n");
		text.Append($"--- !u!4 &9001 stripped\nTransform:\n  m_CorrespondingSourceObject: {{fileID: {panelA.Id + 1}, guid: {PanelPrefabGuid}, type: 3}}\n  m_PrefabInstance: {{fileID: 9000}}\n  m_PrefabAsset: {{fileID: 0}}\n");
		return text.ToString();
	}
}
