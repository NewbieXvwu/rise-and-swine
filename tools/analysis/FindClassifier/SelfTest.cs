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
	private const string RoamerGuid = "a000000000000000000000000000000a";
	private const string TaggedGuid = "a000000000000000000000000000000b";
	private const string NamedGuid = "a000000000000000000000000000000c";
	private const string GrabberGuid = "a000000000000000000000000000000d";
	private const string TogglerGuid = "a000000000000000000000000000000e";
	private const string QuietGuid = "a000000000000000000000000000000f";
	private const string SweptGuid = "a0000000000000000000000000000010";
	private const string SweeperGuid = "a0000000000000000000000000000011";
	private const string DroppedGuid = "a0000000000000000000000000000012";
	private const string LevelOnlyGuid = "a0000000000000000000000000000013";
	private const string WildGuid = "a0000000000000000000000000000014";
	private const string ClearerGuid = "a0000000000000000000000000000015";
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
						transform.Find("Roamer"); // expect: another type can change the target
						transform.Find("TagNode"); // expect: another type can change the target
						transform.Find("NamedNode"); // expect: another type can change the target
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
						Mesh mesh = new Mesh { name = "Generated" };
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
						GameObject.Find("Toggled"); // expect: another type can change the target
					}

					private static void Lookup()
					{
						GameObject.Find("UniqueThing"); // expect: static context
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
		// Re-parents its own object: only lookups through an object with a Roamer change.
		["Ui/Roamer.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Roamer : MonoBehaviour
				{
					private void Start()
					{
						transform.parent = null;
					}
				}
			}
			""",
		["Ui/Tagged.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Tagged : MonoBehaviour
				{
				}
			}
			""",
		["Ui/Named.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Named : MonoBehaviour
				{
				}
			}
			""",
		// Changes objects found anywhere, but typed: only objects with Tagged or
		// Named. Renaming to a constant is a change too (the old name is gone).
		["Ui/Grabber.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Grabber : MonoBehaviour
				{
					private void Start()
					{
						Destroy(FindAnyObjectByType<Tagged>().gameObject);
						FindAnyObjectByType<Named>().name = "Fixed";
					}
				}
			}
			""",
		["Ui/Toggler.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Toggler : MonoBehaviour
				{
					private void Start()
					{
						gameObject.SetActive(false);
					}
				}
			}
			""",
		["Ui/Quiet.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Quiet : MonoBehaviour
				{
					private void Start()
					{
						transform.Find("Body"); // expect: Auto
					}
				}
			}
			""",
		["Ui/Swept.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Swept : MonoBehaviour
				{
					private void Start()
					{
						transform.Find("Body"); // expect: another type can change the target
					}
				}
			}
			""",
		// Destroys an untyped object, but one its serialized field names: only
		// in the prefabs that have a Sweeper (Swept, not Quiet).
		["Ui/Sweeper.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Sweeper : MonoBehaviour
				{
					[SerializeField] private GameObject m_victim;

					private void Start()
					{
						Destroy(m_victim);
					}
				}
			}
			""",
		// On PanelA's root; the baked level's instance removes it, and removes Gone.
		["Ui/Dropped.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Dropped : MonoBehaviour
				{
					private void Start()
					{
						transform.Find("Gone"); // expect: Auto
					}
				}
			}
			""",
		// Only the baked level's instance has it (an added component), and the
		// instance adds Body/Added.
		["Ui/LevelOnly.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class LevelOnly : MonoBehaviour
				{
					private void Start()
					{
						transform.Find("Body/Added"); // expect: Auto
						transform.Find("Gone"); // expect: target missing in every user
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

	// One change nothing bounds (a Unity message's parameter): it reaches
	// every site, so it has a fixture of its own.
	private static readonly Dictionary<string, string> UnboundedScripts = new()
	{
		["Ui/Wild.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Wild : MonoBehaviour
				{
					private void Start()
					{
						transform.Find("Body"); // expect: an object of any type is changed at run time
					}
				}
			}
			""",
		["Ui/Clearer.cs"] = """
			using UnityEngine;

			namespace Fixture.Ui
			{
				public class Clearer : MonoBehaviour
				{
					private void OnTriggerEnter(Collider other)
					{
						other.transform.parent = null;
					}
				}
			}
			""",
	};

	public static int Run()
	{
		var failures = RunFixture(Scripts, WriteMainAssets, report =>
		{
			var problems = new List<string>();
			if (!report.Contains("| **All** |", StringComparison.Ordinal))
				problems.Add("the report has no totals");
			if (!report.Contains("chained Find, replaces `Ui/Panel.cs:16:", StringComparison.Ordinal) || !report.Contains(", inner link of `Ui/Panel.cs:16:", StringComparison.Ordinal))
				problems.Add("the report does not tie the links of a chained Find together");
			return problems;
		});
		failures.AddRange(RunFixture(UnboundedScripts, WriteUnboundedAssets, report =>
			report.Contains("| `Ui/Clearer.cs:", StringComparison.Ordinal) ? new List<string>() : new List<string> { "the report does not list the unbounded change" }));
		failures.AddRange(RewriteTest());
		foreach (var failure in failures)
			Console.Error.WriteLine($"self-test: {failure}");
		Console.WriteLine(failures.Count == 0 ? "FindClassifier self-test passed." : $"FindClassifier self-test failed ({failures.Count}).");
		return failures.Count == 0 ? 0 : 1;
	}

	private static List<string> RunFixture(Dictionary<string, string> scripts, Action<string> writeAssets, Func<string, List<string>> checkReport)
	{
		var root = Path.Combine(Path.GetTempPath(), "rs-findclassifier-selftest-" + Guid.NewGuid().ToString("N"));
		try
		{
			WriteScripts(root, scripts);
			writeAssets(root);
			var (results, code, assets) = Program.Run(root);
			var failures = Check(root, scripts, results);
			failures.AddRange(assets.Problems.Select(p => $"unexpected asset problem: {p}"));
			failures.AddRange(checkReport(Classifier.Report(results, code, assets, "self-test")));
			return failures;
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
	private const string GoChainGuid = "c0000000000000000000000000000004";
	private const string CardPrefabGuid = "d0000000000000000000000000000001";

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

	// The inner Find's result reaches the outer one through
	// `.gameObject.transform`: its own use is a GameObject, but it is the
	// receiver of a Find all the same.
	private const string GoChainSource = """
		using UnityEngine;

		namespace Fixture.Ui
		{
			public class GoChain : MonoBehaviour
			{
				private void Awake()
				{
					transform.Find("Body").gameObject.transform.Find("Label");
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
				["GoChain/GoChain.cs"] = (GoChainSource, GoChainGuid),
				["Staged/Staged.cs"] = (StagedSource, StagedGuid),
			};
			foreach (var (file, (text, guid)) in files)
			{
				var path = Path.Combine(root, Code.GameFolder + file);
				Directory.CreateDirectory(Path.GetDirectoryName(path)!);
				File.WriteAllText(path, text + "\n");
				File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n");
			}
			Write(root, "Assets/Prefabs/Card.prefab", CardPrefabGuid, Yaml(new Go("Card", new[] { CardGuid, ChainGuid, GoChainGuid },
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
			var inner = results.Single(r => r.Site.File.EndsWith("GoChain.cs", StringComparison.Ordinal) && r.Site.Inner == null);
			if (!inner.Auto || inner.Site.Use != "GameObject")
				failures.Add("rewrite fixture: GoChain's inner Find should be Auto and used as a GameObject");
			var innerSite = $"GoChain/GoChain.cs:{inner.Site.Line}:{inner.Site.Column}";
			if (!Refusals(innerSite).Any(e => e.Contains("receiver of another Find", StringComparison.Ordinal)))
				failures.Add($"rewrite {innerSite}: a Find whose result another Find searches through `.gameObject.transform` was not refused");

			// The rewrite itself: the files, and the manifest it adds the fields to.
			var manifest = Path.Combine(root, Migrations.ManifestPath);
			Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);
			File.WriteAllText(manifest, "# The fixture's list.\n");
			var output = Console.Out;
			Console.SetOut(TextWriter.Null);
			int status;
			try
			{
				status = Rewrite.Run(root, new[] { "Ui/" }, dryRun: false);
			}
			finally
			{
				Console.SetOut(output);
			}
			if (status != 0)
				failures.Add($"rewrite Ui/: exited {status}");
			if (File.ReadAllText(Path.Combine(root, card)) != CardExpected + "\n")
				failures.Add("rewrite Ui/: the written Card.cs is not as expected");
			const string ManifestExpected = "# The fixture's list.\nFixture.Ui.Card\tm_bodyLabel\tBody/Label\nFixture.Ui.Card\tm_iconTransform\tIcon\nFixture.Ui.Card\tm_title\tTitle\n";
			if (File.ReadAllText(manifest) != ManifestExpected)
				failures.Add($"rewrite Ui/: the manifest is not as expected:\n{File.ReadAllText(manifest)}");
			failures.AddRange(MigrationCheckTest(root, card, manifest));
		}
		finally
		{
			if (Directory.Exists(root))
				Directory.Delete(root, recursive: true);
		}
		return failures;
	}

	// `check-migrations` on the rewritten fixture: clean as written, then one
	// problem per broken scene, list or field.
	private static List<string> MigrationCheckTest(string root, string card, string manifest)
	{
		var failures = new List<string>();
		failures.AddRange(Migrations.Check(root).Select(p => $"check-migrations: unexpected problem after the rewrite: {p}"));

		// Card.prefab: Card 100 (Transform 101, the Card component 102), Title 200, Body 300, Label 400, Icon 500.
		string Source(long id) => $"{{fileID: {id}, guid: {CardPrefabGuid}, type: 3}}";
		string Modification(long target, string property, string value) =>
			$"    - target: {Source(target)}\n      propertyPath: {property}\n      value: {value}\n      objectReference: {{fileID: 0}}\n";
		string Instance(string modifications = "", string extra = "") =>
			"--- !u!1001 &9000\nPrefabInstance:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Modification:\n    serializedVersion: 3\n" +
			"    m_TransformParent: {fileID: 0}\n" + (modifications.Length == 0 ? "    m_Modifications: []\n" : "    m_Modifications:\n" + modifications) + extra +
			$"  m_SourcePrefab: {{fileID: 100100000, guid: {CardPrefabGuid}, type: 3}}\n";
		// An object named Label added under the instance's Body.
		var addedLabel =
			$"--- !u!4 &9003 stripped\nTransform:\n  m_CorrespondingSourceObject: {Source(301)}\n  m_PrefabInstance: {{fileID: 9000}}\n  m_PrefabAsset: {{fileID: 0}}\n" +
			"--- !u!1 &9100\nGameObject:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n" +
			"  serializedVersion: 6\n  m_Component:\n  - component: {fileID: 9101}\n  m_Layer: 0\n  m_Name: Label\n  m_TagString: Untagged\n  m_IsActive: 1\n" +
			"--- !u!4 &9101\nTransform:\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_GameObject: {fileID: 9100}\n  m_Children: []\n  m_Father: {fileID: 9003}\n";
		var scenes = new (string Name, string Text, string? Expected)[]
		{
			("Clean", Instance(Modification(100, "m_Name", "CardInScene")), null),
			("Override", Instance(Modification(102, "m_bodyLabel", "")), "overrides the field"),
			("Renamed", Instance(Modification(400, "m_Name", "Caption")), "no child \"Label\""),
			("Removed", Instance(extra: $"    m_RemovedGameObjects:\n    - {Source(300)}\n"), "no child \"Body\""),
			("Shadowed", Instance() + addedLabel, "2 children named \"Label\""),
			("Swapped", Instance(Modification(400, "m_Name", "Caption")) + addedLabel, "Find returns Card/Body/Label here, but the field inherits"),
			("Own", Yaml(new Go("Host", new[] { CardGuid }, new Go("Title"), new Go("Body", null, new Go("Label")), new Go("Icon"))), "a scene object has the script"),
		};
		for (var i = 0; i < scenes.Length; i++)
			Write(root, $"Assets/Scenes/{scenes[i].Name}.unity", $"e{i + 1:D31}", scenes[i].Text);
		var problems = Migrations.Check(root);
		foreach (var (name, _, expected) in scenes)
		{
			var found = problems.Where(p => p.StartsWith($"Assets/Scenes/{name}.unity:", StringComparison.Ordinal)).ToList();
			if (expected == null)
				failures.AddRange(found.Select(p => $"check-migrations: unexpected problem: {p}"));
			else if (found.Count == 0 || !found.All(p => p.Contains(expected, StringComparison.Ordinal)))
				failures.Add($"check-migrations: {name}.unity: expected only \"{expected}\", got [{string.Join(" | ", found)}]");
		}
		failures.AddRange(problems.Where(p => !p.StartsWith("Assets/Scenes/", StringComparison.Ordinal)).Select(p => $"check-migrations: unexpected problem: {p}"));
		foreach (var (name, _, _) in scenes)
			File.Delete(Path.Combine(root, $"Assets/Scenes/{name}.unity"));

		// The list and the code must agree, and the fields keep their contract.
		var listed = File.ReadAllText(manifest);
		List<string> With(string path, Func<string, string> edit)
		{
			var full = Path.Combine(root, path);
			var before = File.ReadAllText(full);
			File.WriteAllText(full, edit(before));
			try
			{
				return Migrations.Check(root);
			}
			finally
			{
				File.WriteAllText(full, before);
			}
		}
		void Expect(string what, List<string> got, string expected)
		{
			if (got.Count == 0 || !got.All(p => p.Contains(expected, StringComparison.Ordinal)))
				failures.Add($"check-migrations: {what}: expected only \"{expected}\", got [{string.Join(" | ", got)}]");
		}
		Expect("an unlisted field", With(Migrations.ManifestPath, text => text.Replace("Fixture.Ui.Card\tm_title\tTitle\n", "", StringComparison.Ordinal)), "does not list");
		Expect("a listed field that does not exist", With(Migrations.ManifestPath, text => text + "Fixture.Ui.Card\tm_gone\tGone\n"), "no field of that type and name");
		Expect("a public field", With(card, text => text.Replace("private Transform m_bodyLabel", "public Transform m_bodyLabel", StringComparison.Ordinal)), "[SerializeField] private");
		Expect("a Renderer field", With(card, text => text.Replace("private Transform m_bodyLabel", "private Renderer m_bodyLabel", StringComparison.Ordinal)), "holds a Transform or a GameObject");
		File.Delete(manifest);
		if (!Migrations.Check(root).Any(p => p.StartsWith($"{Migrations.ManifestPath}: missing", StringComparison.Ordinal)))
			failures.Add("check-migrations: a missing list was not reported");
		File.WriteAllText(manifest, listed);
		return failures;
	}

	private static List<string> Check(string root, Dictionary<string, string> scripts, List<Result> results)
	{
		var failures = new List<string>();
		var expected = new Dictionary<(string File, int Line), List<string>>();
		foreach (var (file, _) in scripts)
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

	private static readonly Dictionary<string, string> ScriptGuids = new()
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
		["Ui/Roamer.cs"] = RoamerGuid,
		["Ui/Tagged.cs"] = TaggedGuid,
		["Ui/Named.cs"] = NamedGuid,
		["Ui/Grabber.cs"] = GrabberGuid,
		["Ui/Toggler.cs"] = TogglerGuid,
		["Ui/Quiet.cs"] = QuietGuid,
		["Ui/Swept.cs"] = SweptGuid,
		["Ui/Sweeper.cs"] = SweeperGuid,
		["Ui/Dropped.cs"] = DroppedGuid,
		["Ui/LevelOnly.cs"] = LevelOnlyGuid,
		["Ui/Wild.cs"] = WildGuid,
		["Ui/Clearer.cs"] = ClearerGuid,
	};

	private static void WriteScripts(string root, Dictionary<string, string> scripts)
	{
		foreach (var (file, text) in scripts)
		{
			var path = Path.Combine(root, Code.GameFolder + file);
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, text.Replace("\n", Environment.NewLine));
			File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {ScriptGuids[file]}\n");
		}
	}

	private static void WriteMainAssets(string root)
	{
		// PanelA: a Panel with every child the cases look for, Dup twice.
		var panelA = new Go("PanelA", new[] { PanelGuid, FreshGuid, SpawnedGuid, ProbeGuid, DroppedGuid },
			new Go("Body", null, new Go("Label")),
			new Go("Dup"), new Go("Dup"),
			new Go("OnlyA"), new Go("Extra"),
			new Go("'Quoted Name'"), new Go("\"K\\xE4rry\""),
			new Go("Made"), new Go("Slot3"),
			new Go("Roamer", new[] { RoamerGuid }), new Go("TagNode", new[] { TaggedGuid }), new Go("NamedNode", new[] { NamedGuid }),
			new Go("Gone"));
		// PanelB: a SubPanel without OnlyA, so that case is missing in one user of two.
		var panelB = new Go("PanelB", new[] { SubPanelGuid },
			new Go("Body", null, new Go("Label")),
			new Go("Dup"), new Go("Dup"), new Go("Extra"),
			new Go("'Quoted Name'"), new Go("\"K\\xE4rry\""),
			new Go("Made"), new Go("Slot3"), new Go("Body2"),
			new Go("Roamer"), new Go("TagNode", new[] { TaggedGuid }), new Go("NamedNode"));
		Write(root, "Assets/Prefabs/PanelA.prefab", PanelPrefabGuid, Yaml(panelA));
		Write(root, "Assets/Prefabs/PanelB.prefab", "b0000000000000000000000000000003", Yaml(panelB));
		Write(root, "Assets/Prefabs/Moved.prefab", "b0000000000000000000000000000006", Yaml(new Go("Moved", new[] { MoverGuid }, new Go("Body"))));
		Write(root, "Assets/Prefabs/Quiet.prefab", "b0000000000000000000000000000007", Yaml(new Go("Quiet", new[] { QuietGuid }, new Go("Body"))));
		Write(root, "Assets/Prefabs/Swept.prefab", "b0000000000000000000000000000008", Yaml(new Go("Swept", new[] { SweptGuid, SweeperGuid }, new Go("Body"))));
		// A baked level that nests PanelA: it renames Extra (missing in that
		// user), removes Gone and the Dropped component, adds Body/Added and
		// a LevelOnly component on the instance's root.
		var level = Yaml(new Go("Level")).Replace("  m_Children: []\n", "  m_Children:\n  - {fileID: 9001}\n");
		Write(root, "Assets/LevelBaked/level.prefab", NestedPrefabGuid, level + Nested(panelA));
		// The scene: Scener, a unique active UniqueThing, an inactive Sleeper,
		// a Dup that clashes with the prefabs', a Toggled that turns itself
		// off, and the Grabber.
		var scene = Yaml(new Go("Scener", new[] { ScenerGuid }), new Go("UniqueThing"), new Go("Off", null, new Go("Sleeper")) { Active = false }, new Go("Dup"),
			new Go("Toggled", new[] { TogglerGuid }), new Go("Grabbing", new[] { GrabberGuid }));
		Write(root, "Assets/Scenes/Main.unity", "b0000000000000000000000000000004", scene);
		Write(root, "Assets/Scenes/Other.unity", "b0000000000000000000000000000005", Yaml(new Go("Elsewhere")));
	}

	private static void WriteUnboundedAssets(string root)
	{
		Write(root, "Assets/Prefabs/Wild.prefab", "b0000000000000000000000000000009", Yaml(new Go("Wild", new[] { WildGuid }, new Go("Body"))));
		Write(root, "Assets/Prefabs/Clearer.prefab", "b000000000000000000000000000000a", Yaml(new Go("Clearer", new[] { ClearerGuid })));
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

	// A PrefabInstance of PanelA under the level's root (Transform 101) with
	// Extra renamed, Gone and the Dropped component removed, Added under Body
	// and a LevelOnly component on the root; the stripped objects the level
	// refers to; and the added object and component.
	private static string Nested(Go panelA)
	{
		var extra = panelA.Children.Single(c => c.Name == "Extra");
		var gone = panelA.Children.Single(c => c.Name == "Gone");
		var body = panelA.Children.Single(c => c.Name == "Body");
		var dropped = panelA.Id + 2 + Array.IndexOf(panelA.ScriptGuids, DroppedGuid);
		string Source(long id) => $"{{fileID: {id}, guid: {PanelPrefabGuid}, type: 3}}";
		var text = new StringBuilder();
		text.Append("--- !u!1001 &9000\nPrefabInstance:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Modification:\n    serializedVersion: 3\n");
		text.Append("    m_TransformParent: {fileID: 101}\n    m_Modifications:\n");
		text.Append($"    - target: {Source(panelA.Id)}\n      propertyPath: m_Name\n      value: PanelInLevel\n      objectReference: {{fileID: 0}}\n");
		text.Append($"    - target: {Source(extra.Id)}\n      propertyPath: m_Name\n      value: 'Extra (renamed)'\n      objectReference: {{fileID: 0}}\n");
		text.Append($"    m_RemovedComponents:\n    - {Source(dropped)}\n");
		text.Append($"    m_RemovedGameObjects:\n    - {Source(gone.Id)}\n");
		text.Append($"    m_AddedGameObjects:\n    - targetCorrespondingSourceObject: {Source(body.Id + 1)}\n      insertIndex: -1\n      addedObject: {{fileID: 9101}}\n");
		text.Append($"    m_AddedComponents:\n    - targetCorrespondingSourceObject: {Source(panelA.Id)}\n      insertIndex: -1\n      addedObject: {{fileID: 9200}}\n");
		text.Append($"  m_SourcePrefab: {{fileID: 100100000, guid: {PanelPrefabGuid}, type: 3}}\n");
		text.Append($"--- !u!4 &9001 stripped\nTransform:\n  m_CorrespondingSourceObject: {Source(panelA.Id + 1)}\n  m_PrefabInstance: {{fileID: 9000}}\n  m_PrefabAsset: {{fileID: 0}}\n");
		text.Append($"--- !u!1 &9002 stripped\nGameObject:\n  m_CorrespondingSourceObject: {Source(panelA.Id)}\n  m_PrefabInstance: {{fileID: 9000}}\n  m_PrefabAsset: {{fileID: 0}}\n");
		text.Append($"--- !u!4 &9003 stripped\nTransform:\n  m_CorrespondingSourceObject: {Source(body.Id + 1)}\n  m_PrefabInstance: {{fileID: 9000}}\n  m_PrefabAsset: {{fileID: 0}}\n");
		text.Append("--- !u!1 &9100\nGameObject:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n");
		text.Append("  serializedVersion: 6\n  m_Component:\n  - component: {fileID: 9101}\n  m_Layer: 0\n  m_Name: Added\n  m_TagString: Untagged\n  m_IsActive: 1\n");
		text.Append("--- !u!4 &9101\nTransform:\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_GameObject: {fileID: 9100}\n  m_Children: []\n  m_Father: {fileID: 9003}\n");
		text.Append("--- !u!114 &9200\nMonoBehaviour:\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n");
		text.Append($"  m_GameObject: {{fileID: 9002}}\n  m_Enabled: 1\n  m_Script: {{fileID: 11500000, guid: {LevelOnlyGuid}, type: 3}}\n  m_Name: \n");
		return text.ToString();
	}

}
