using System.Text;

using Microsoft.CodeAnalysis.CSharp;

namespace NameCheck;

/// <summary>
/// Proves that each check fails when its data/code pairing is broken. The
/// fixture is a small copy of the real repository: all game scripts (so
/// snapshots and type lookups behave the same), one real level, and the
/// prefabs/scenes that exercise MethodCaller, PullButton and serialized fields.
/// </summary>
internal static class SelfTest
{
	public static int Run(string root)
	{
		var fixture = Path.Combine(Path.GetTempPath(), "namecheck-selftest-" + Guid.NewGuid().ToString("N"));
		try
		{
			var failures = new List<string>();
			CheckStyle(fixture, failures);
			if (failures.Count > 0)
			{
				Console.Error.WriteLine(string.Join('\n', failures));
				return 1;
			}
			BuildFixture(root, fixture);
			var baseline = Program.CheckAll(fixture);
			if (baseline.Count > 0)
			{
				Console.Error.WriteLine("namecheck self-test: the unmodified fixture already fails:");
				foreach (var problem in baseline.Take(20))
				{
					Console.Error.WriteLine("  " + problem);
				}
				return 1;
			}

			// These must leave the fixture passing.
			CheckClean(
				fixture,
				failures,
				"move UIEvent into a namespace",
				() =>
				{
					var uiEventPath = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/UIEvent.cs");
					File.WriteAllText(uiEventPath, "namespace SelfTest.Events\n{\n" + File.ReadAllText(uiEventPath) + "\n}\n");
					var senderPath = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/EventSender.cs");
					File.WriteAllText(senderPath, "using SelfTest.Events;\n" + File.ReadAllText(senderPath));
				},
				Restorer(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/UIEvent.cs"),
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/EventSender.cs")));

			var mask = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestMask.cs");
			CheckClean(
				fixture,
				failures,
				"declare a ulong enum with the high bit set",
				() => File.WriteAllText(mask, "public enum SelfTestMask : ulong\n{\n\tHighBit = 0x8000000000000000UL\n}\n", new UTF8Encoding(false)),
				() => File.Delete(mask));

			var physicsProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestPhysicsProbe.cs");
			CheckClean(
				fixture,
				failures,
				"mention Physics queries only in comments, strings and Physics2D",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\t// Physics.Raycast(origin, direction) in a comment is not code.\n\tprivate string m_text = \"Physics.OverlapSphere(position, radius)\";\n\n\tprivate bool Probe()\n\t{\n\t\treturn Physics2D.Raycast(Vector2.zero, Vector2.up) && GamePhysics.CheckSphere(Vector3.zero, 1f, -1);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe));

			var audioProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestAudioProbe.cs");
			Check(
				fixture,
				failures,
				"play an AudioSource directly in game code",
				() => File.WriteAllText(audioProbe, "using UnityEngine;\npublic class SelfTestAudioProbe : MonoBehaviour\n{\n\tprivate AudioSource m_source;\n\tprivate void Probe()\n\t{\n\t\tm_source.Play();\n\t\tGetComponent<AudioSource>().Play();\n\t\tAudioListener.pause = true;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(audioProbe),
				"AudioSource.Play bypasses AudioOutput",
				"AudioListener.pause bypasses AudioOutput");

			var legacyAnimationProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestLegacyAnimationProbe.cs");
			Check(
				fixture,
				failures,
				"declare a UnityEngine.Animation field",
				() => File.WriteAllText(legacyAnimationProbe, "using UnityEngine;\nusing UE = UnityEngine;\npublic class SelfTestLegacyAnimationProbe : MonoBehaviour\n{\n\tprivate Animation m_animation;\n\n\tprivate void Probe()\n\t{\n\t\tGetComponent<Animation>();\n\t\tGetComponent(\"Animation\");\n\t\t_ = typeof(global::UnityEngine.Animation);\n\t\t_ = typeof(UE.Animation);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(legacyAnimationProbe),
				"uses UnityEngine.Animation 5 time(s)");
			Check(
				fixture,
				failures,
				"call ParticleSystem.Play and Animation.Play",
				() => File.WriteAllText(audioProbe, "using UnityEngine;\npublic class SelfTestAudioProbe : MonoBehaviour\n{\n\tprivate ParticleSystem m_particles;\n\tprivate Animation m_animation;\n\tprivate void Probe()\n\t{\n\t\tm_particles.Play();\n\t\tm_animation.Play();\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(audioProbe),
				"uses UnityEngine.Animation");

			var audioOutput = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/Desktop/AudioOutput.cs");
			CheckClean(
				fixture,
				failures,
				"play an AudioSource inside AudioOutput",
				() =>
				{
					var text = File.ReadAllText(audioOutput);
					var at = text.LastIndexOf('}');
					File.WriteAllText(audioOutput, text.Insert(at, "\n\tprivate static void SelfTestPlay(AudioSource source)\n\t{\n\t\tsource.Play();\n\t}\n"));
				},
				Restorer(audioOutput));

			var levelManager = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/LevelManager.cs");
			Check(
				fixture,
				failures,
				"rename a field used by a level",
				() => Replace(levelManager, "m_constructionGridRows", "m_constructionGridRowsRenamed"),
				Restorer(levelManager),
				"LevelManager.m_constructionGridRows resolves to nothing in ObjectDeserializer");

			CheckClean(
				fixture,
				failures,
				"rename a field used by a level and keep its old name in [LevelDataName]",
				() =>
				{
					Replace(levelManager, "m_constructionGridRows", "ConstructionGridRows");
					Replace(
						levelManager,
						"\tpublic List<int> ConstructionGridRows",
						"\t[LevelDataName(\"m_constructionGridRows\")]\n\tpublic List<int> ConstructionGridRows");
				},
				Restorer(levelManager));

			// TimeChallenge.TargetTime is the level data's m_targetTime; the
			// unmodified fixture passing shows the attribute is read.
			var timeChallenge = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/TimeChallenge.cs");
			Check(
				fixture,
				failures,
				"drop [LevelDataName] from a renamed field a level uses",
				() => Replace(timeChallenge, "\t[LevelDataName(\"m_targetTime\")]\n", ""),
				Restorer(timeChallenge),
				"TimeChallenge.m_targetTime resolves to nothing in ObjectDeserializer");

			CheckClean(
				fixture,
				failures,
				"keep a level's scalar name on a property with a setter",
				() => Replace(timeChallenge, "\tpublic float TargetTime;\n", "\tpublic float TargetTime { get; set; }\n"),
				Restorer(timeChallenge));

			Check(
				fixture,
				failures,
				"keep a level's array name on a property, which ObjectDeserializer only reads into fields",
				() =>
				{
					Replace(levelManager, "m_constructionGridRows", "ConstructionGridRows");
					Replace(
						levelManager,
						"\tpublic List<int> ConstructionGridRows = new List<int>();",
						"\t[LevelDataName(\"m_constructionGridRows\")]\n\tpublic List<int> ConstructionGridRows { get; set; } = new List<int>();");
				},
				Restorer(levelManager),
				"LevelManager.m_constructionGridRows resolves to nothing in ObjectDeserializer (array field not found)");

			var aliasProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestAliasProbe.cs");
			void WriteAliasProbe(string body) => File.WriteAllText(
				aliasProbe,
				"using UnityEngine;\n\npublic class SelfTestAliasBase : MonoBehaviour\n{\n" + body + "}\n",
				new UTF8Encoding(false));

			CheckClean(
				fixture,
				failures,
				"alias the name of a private base class field, which GetField does not see",
				() => WriteAliasProbe("\tprivate float m_value;\n}\n\npublic class SelfTestAliasDerived : SelfTestAliasBase\n{\n\t[LevelDataName(\"m_value\")]\n\tpublic float Value;\n"),
				() => File.Delete(aliasProbe));

			Check(
				fixture,
				failures,
				"give [LevelDataName] an empty name",
				() => WriteAliasProbe("\t[LevelDataName(\"\")]\n\tpublic float Value;\n"),
				() => File.Delete(aliasProbe),
				"SelfTestAliasBase.Value has an empty [LevelDataName]");

			Check(
				fixture,
				failures,
				"give a derived and a base class member the same [LevelDataName]",
				() => WriteAliasProbe("\t[LevelDataName(\"m_old\")]\n\tpublic float Value;\n}\n\npublic class SelfTestAliasDerived : SelfTestAliasBase\n{\n\t[LevelDataName(\"m_old\")]\n\tpublic float Other;\n"),
				() => File.Delete(aliasProbe),
				"[LevelDataName(\"m_old\")] on SelfTestAliasBase.Value is also on SelfTestAliasDerived.Other; on SelfTestAliasDerived the name is ambiguous");

			Check(
				fixture,
				failures,
				"alias a name a derived class member has",
				() => WriteAliasProbe("\t[LevelDataName(\"m_value\")]\n\tpublic float Value;\n}\n\npublic class SelfTestAliasDerived : SelfTestAliasBase\n{\n\tpublic float m_value;\n"),
				() => File.Delete(aliasProbe),
				"[LevelDataName(\"m_value\")] on SelfTestAliasBase.Value is shadowed on SelfTestAliasDerived by SelfTestAliasDerived.m_value");

			Check(
				fixture,
				failures,
				"alias a property ObjectDeserializer cannot write",
				() => WriteAliasProbe("\t[LevelDataName(\"m_value\")]\n\tpublic float Value\n\t{\n\t\tget { return 0f; }\n\t}\n"),
				() => File.Delete(aliasProbe),
				"SelfTestAliasBase.Value has [LevelDataName] but no set accessor");

			Check(
				fixture,
				failures,
				"alias a static field",
				() => WriteAliasProbe("\t[LevelDataName(\"m_value\")]\n\tpublic static float Value;\n"),
				() => File.Delete(aliasProbe),
				"SelfTestAliasBase.Value has [LevelDataName] but is static");

			Check(
				fixture,
				failures,
				"write a [LevelDataName] that is not a string literal",
				() => WriteAliasProbe("\tprivate const string Old = \"m_value\";\n\n\t[LevelDataName(Old)]\n\tpublic float Value;\n"),
				() => File.Delete(aliasProbe),
				"SelfTestAliasBase.Value has a [LevelDataName] whose name is not a string literal");

			Check(
				fixture,
				failures,
				"alias a name ObjectDeserializer ignores",
				() => WriteAliasProbe("\t[LevelDataName(\"m_Name\")]\n\tpublic string Title;\n"),
				() => File.Delete(aliasProbe),
				"SelfTestAliasBase.Title has [LevelDataName(\"m_Name\")], a name ObjectDeserializer handles itself");

			Check(
				fixture,
				failures,
				"alias a level-data name the game has always dropped",
				() => Replace(
					levelManager,
					"\tpublic List<int> m_constructionGridRows",
					"\t[LevelDataName(\"m_currentContraptionIndex\")]\n\tpublic int CurrentContraption;\n\n\tpublic List<int> m_constructionGridRows"),
				Restorer(levelManager),
				"would set LevelManager.m_currentContraptionIndex, a level-data name the game has always ignored");

			// ObjectDeserializer.KnownUnresolved matches the component's short
			// name, so a namespace does not let an alias revive the value.
			Check(
				fixture,
				failures,
				"alias a dropped level-data name on a component moved into a namespace",
				() =>
				{
					Replace(
						levelManager,
						"\tpublic List<int> m_constructionGridRows",
						"\t[LevelDataName(\"m_currentContraptionIndex\")]\n\tpublic int CurrentContraption;\n\n\tpublic List<int> m_constructionGridRows");
					File.WriteAllText(levelManager, "namespace SelfTest.Levels\n{\n" + File.ReadAllText(levelManager) + "\n}\n");
				},
				Restorer(levelManager),
				"would set LevelManager.m_currentContraptionIndex, a level-data name the game has always ignored");

			// The field TargetTime as virtual property in Challenge with the
			// alias, overridden in TimeChallenge.
			var challenge = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/Challenge.cs");
			const string targetTimeField = "\t[LevelDataName(\"m_targetTime\")]\n\t[FormerlySerializedAs(\"m_targetTime\")]\n\tpublic float TargetTime;\n";
			void MoveTargetTimeToChallenge(string baseDeclaration, string overrideDeclaration)
			{
				Replace(timeChallenge, targetTimeField, overrideDeclaration);
				Replace(challenge, "public abstract class Challenge : WPFMonoBehaviour\n{\n", "public abstract class Challenge : WPFMonoBehaviour\n{\n" + baseDeclaration);
			}

			Check(
				fixture,
				failures,
				"override a property whose alias the override does not repeat",
				() => MoveTargetTimeToChallenge(
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic virtual float TargetTime { get; set; }\n\n",
					"\tpublic override float TargetTime { get; set; }\n"),
				Restorer(timeChallenge, challenge),
				"TimeChallenge.m_targetTime resolves to nothing in ObjectDeserializer",
				"[LevelDataName(\"m_targetTime\")] on Challenge.TargetTime is lost on TimeChallenge, whose TimeChallenge.TargetTime hides it");

			CheckClean(
				fixture,
				failures,
				"repeat a property's alias on its override",
				() => MoveTargetTimeToChallenge(
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic virtual float TargetTime { get; set; }\n\n",
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic override float TargetTime { get; set; }\n"),
				Restorer(timeChallenge, challenge));

			// Reflection compares the redeclared property's signature by type,
			// not by spelling: System.Single and a using alias are float.
			const string challengeTargetTime = "\t[LevelDataName(\"m_targetTime\")]\n\tpublic float TargetTime { get; set; }\n\n";
			Check(
				fixture,
				failures,
				"redeclare a property as System.Single without its alias",
				() => MoveTargetTimeToChallenge(challengeTargetTime, "\tpublic new System.Single TargetTime { get; set; }\n"),
				Restorer(timeChallenge, challenge),
				"TimeChallenge.m_targetTime resolves to nothing in ObjectDeserializer",
				"[LevelDataName(\"m_targetTime\")] on Challenge.TargetTime is lost on TimeChallenge");

			Check(
				fixture,
				failures,
				"redeclare a property through a using alias of its type without its alias",
				() =>
				{
					MoveTargetTimeToChallenge(challengeTargetTime, "\tpublic new Seconds TargetTime { get; set; }\n");
					File.WriteAllText(timeChallenge, "using Seconds = System.Single;\n" + File.ReadAllText(timeChallenge));
				},
				Restorer(timeChallenge, challenge),
				"TimeChallenge.m_targetTime resolves to nothing in ObjectDeserializer",
				"[LevelDataName(\"m_targetTime\")] on Challenge.TargetTime is lost on TimeChallenge");

			CheckClean(
				fixture,
				failures,
				"repeat a property's alias on a System.Single redeclaration",
				() => MoveTargetTimeToChallenge(challengeTargetTime, "\t[LevelDataName(\"m_targetTime\")]\n\tpublic new System.Single TargetTime { get; set; }\n"),
				Restorer(timeChallenge, challenge));

			// Unity's types do not bind here: Image may be UnityEngine.UI.Image
			// or UnityEngine.UIElements.Image, and reflection hides the base
			// property only for the same type.
			Check(
				fixture,
				failures,
				"redeclare a property with an unresolved type the checker cannot compare",
				() => MoveTargetTimeToChallenge(
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic UnityEngine.UI.Image TargetTime { get; set; }\n\n",
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic new UnityEngine.UIElements.Image TargetTime { get; set; }\n"),
				Restorer(timeChallenge, challenge),
				"cannot tell whether TimeChallenge.TargetTime hides Challenge.TargetTime");

			Check(
				fixture,
				failures,
				"redeclare a property with the same unresolved type written in another scope",
				() => MoveTargetTimeToChallenge(
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic Image TargetTime { get; set; }\n\n",
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic new Image TargetTime { get; set; }\n"),
				Restorer(timeChallenge, challenge),
				"cannot tell whether TimeChallenge.TargetTime hides Challenge.TargetTime");

			CheckClean(
				fixture,
				failures,
				"redeclare a property with the same unresolved type written from global::",
				() => MoveTargetTimeToChallenge(
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic global::UnityEngine.UI.Image TargetTime { get; set; }\n\n",
					"\t[LevelDataName(\"m_targetTime\")]\n\tpublic new global::UnityEngine.UI.Image TargetTime { get; set; }\n"),
				Restorer(timeChallenge, challenge));

			// A base class's private set accessor is not returned when the
			// property is reflected from a derived class.
			Check(
				fixture,
				failures,
				"alias a base class property whose set accessor is private",
				() => MoveTargetTimeToChallenge("\t[LevelDataName(\"m_targetTime\")]\n\tpublic float TargetTime { get; private set; }\n\n", ""),
				Restorer(timeChallenge, challenge),
				"TimeChallenge.m_targetTime resolves to nothing in ObjectDeserializer",
				"[LevelDataName] on Challenge.TargetTime cannot be set on TimeChallenge: its set accessor is private to Challenge");

			CheckClean(
				fixture,
				failures,
				"alias a base class property whose set accessor is protected",
				() => MoveTargetTimeToChallenge("\t[LevelDataName(\"m_targetTime\")]\n\tpublic float TargetTime { get; protected set; }\n\n", ""),
				Restorer(timeChallenge, challenge));

			CheckClean(
				fixture,
				failures,
				"alias a private protected base class field, which GetField returns for derived classes",
				() => MoveTargetTimeToChallenge("\t[LevelDataName(\"m_targetTime\")]\n\tprivate protected float TargetTime;\n\n", ""),
				Restorer(timeChallenge, challenge));

			Check(
				fixture,
				failures,
				"alias a private base class field, which GetField does not return for derived classes",
				() => MoveTargetTimeToChallenge("\t[LevelDataName(\"m_targetTime\")]\n\tprivate float TargetTime;\n\n", ""),
				Restorer(timeChallenge, challenge),
				"TimeChallenge.m_targetTime resolves to nothing in ObjectDeserializer");

			Check(
				fixture,
				failures,
				"name a level value after a const, which is static",
				() => Replace(timeChallenge, targetTimeField, "\tpublic const float m_targetTime = 4f;\n"),
				Restorer(timeChallenge),
				"TimeChallenge.m_targetTime resolves to nothing in ObjectDeserializer");

			CheckClean(
				fixture,
				failures,
				"write [LevelDataName] with global::",
				() => Replace(timeChallenge, "[LevelDataName(\"m_targetTime\")]", "[global::LevelDataName(\"m_targetTime\")]"),
				Restorer(timeChallenge));

			var otherAttribute = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestOtherAttribute.cs");
			var restoreTimeChallenge = Restorer(timeChallenge);
			Check(
				fixture,
				failures,
				"write an attribute of another type named LevelDataName",
				() =>
				{
					File.WriteAllText(otherAttribute, "namespace Other\n{\n\tpublic sealed class LevelDataNameAttribute : System.Attribute\n\t{\n\t\tpublic LevelDataNameAttribute(string name)\n\t\t{\n\t\t}\n\t}\n}\n", new UTF8Encoding(false));
					Replace(timeChallenge, "[LevelDataName(\"m_targetTime\")]", "[Other.LevelDataName(\"m_targetTime\")]");
				},
				() =>
				{
					File.Delete(otherAttribute);
					restoreTimeChallenge();
				},
				"TimeChallenge.m_targetTime resolves to nothing in ObjectDeserializer");

			// reflection-sites.txt, written for the fixture's own calls.
			var sitesList = Path.Combine(fixture, ReflectionSites.ListPath);
			Directory.CreateDirectory(Path.GetDirectoryName(sitesList)!);
			File.WriteAllLines(sitesList, ReflectionSites.Find(fixture).Select(site => $"{site.Member}\t{site.Call}\tself-test"));
			CheckClean(fixture, failures, "list every reflection call by a name that is not a constant", () => { }, () => { });
			var reflectionProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestReflectionProbe.cs");
			Check(
				fixture,
				failures,
				"add a reflection call by a name that is not a constant",
				() => File.WriteAllText(reflectionProbe, "public static class SelfTestReflectionProbe\n{\n"
					+ "\tpublic static object Find(System.Type type, string name) => type.GetField(name);\n}\n", new UTF8Encoding(false)),
				() => File.Delete(reflectionProbe),
				"type.GetField(name) in SelfTestReflectionProbe.Find(System.Type,string) finds or lists members by a name that is not a compile-time constant");
			CheckClean(
				fixture,
				failures,
				"add reflection calls by constant names and a delegate's Invoke",
				() => File.WriteAllText(reflectionProbe, "public static class SelfTestReflectionProbe\n{\n\tconst string Prefix = \"m_\";\n"
					+ "\tpublic static object Named(System.Type type) => type.GetField(Prefix + nameof(Named) + \"x\");\n"
					+ "\tpublic static void Call(System.Action<string> done, string text) => done?.Invoke(text);\n}\n", new UTF8Encoding(false)),
				() => File.Delete(reflectionProbe));
			Check(
				fixture,
				failures,
				"list a reflection call the code does not have",
				() => File.AppendAllText(sitesList, "Gone.Find()\ttype.GetFields()\tself-test\n"),
				Restorer(sitesList),
				"Gone.Find()\ttype.GetFields() is listed 1 time(s), but the code has 0");
			File.Delete(sitesList);

			// These run before the breakages below that are left in place.
			var partButton = Path.Combine(fixture, "Assets/Prefab/PartButton.prefab");
			Check(
				fixture,
				failures,
				"point a DraggableButton at a method that does not exist",
				() => Replace(partButton, "  targetComponent: \n  methodToInvoke: \n", "  targetComponent: Shop\n  methodToInvoke: ChangeShopPageRenamed\n"),
				Restorer(partButton),
				"DraggableButton calls Shop.ChangeShopPageRenamed, which does not exist");
			Check(
				fixture,
				failures,
				"point a DraggableButton at a method whose parameters it cannot pass",
				() => Replace(partButton, "  targetComponent: \n  methodToInvoke: \n", "  targetComponent: Shop\n  methodToInvoke: ChangeShopPage\n"),
				Restorer(partButton),
				"DraggableButton calls Shop.ChangeShopPage, which takes parameters it cannot pass");
			CheckClean(
				fixture,
				failures,
				"point a DraggableButton at a public method with one string parameter",
				() => Replace(partButton, "  messageTargetObject: {fileID: 0}\n  targetComponent: \n  methodToInvoke: \n",
					"  messageTargetObject: {fileID: 1127969213659788}\n  targetComponent: Shop\n  methodToInvoke: PurchaseItem\n"),
				Restorer(partButton));
			var genericProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestSerializerProbe.cs");
			Check(
				fixture,
				failures,
				"create an XmlSerializer for a type parameter",
				() => File.WriteAllText(genericProbe, "using System.Xml.Serialization;\npublic static class SelfTestSerializerProbe\n{\n"
					+ "\tpublic static XmlSerializer For<TModel>() => new XmlSerializer(typeof(TModel));\n}\n", new UTF8Encoding(false)),
				() => File.Delete(genericProbe),
				"XmlSerializer for the type parameter TModel");

			var contraptionFile = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/ContraptionDataset.cs");
			Check(
				fixture,
				failures,
				"add an XML attribute in a base class of a contraption type",
				() => Replace(contraptionFile, "\tpublic class ContraptionDatasetUnit\n\t{\n",
					"\tpublic class UnitBase\n\t{\n\t\t[XmlAttribute(\"kind\")]\n\t\tpublic int kind;\n\t}\n\n\tpublic class ContraptionDatasetUnit : UnitBase\n\t{\n"),
				Restorer(contraptionFile),
				"wpf-names string \"ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit@kind\" is new");

			CheckClean(
				fixture,
				failures,
				"move a contraption XML attribute into a base class",
				() => Replace(contraptionFile, "\tpublic class ContraptionDatasetUnit\n\t{\n\t\t[XmlAttribute(\"x\")]\n\t\tpublic int x;\n",
					"\tpublic class UnitBase\n\t{\n\t\t[XmlAttribute(\"x\")]\n\t\tpublic int x;\n\t}\n\n\tpublic class ContraptionDatasetUnit : UnitBase\n\t{\n"),
				Restorer(contraptionFile));

			Check(
				fixture,
				failures,
				"rename a MethodCaller method",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/Shop.cs"),
					"public void ChangeShopPage(",
					"public void ChangeShopPageRenamed("),
				null,
				"MethodCaller calls Shop.ChangeShopPage, which does not exist");

			var uiEvent = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/UIEvent.cs");
			var eventProperty = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/EventProperty.cs");
			var eventSender = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/EventSender.cs");
			var flightMenu = Path.Combine(fixture, "Assets/Prefab/InGameFlightMenu.prefab");

			Check(
				fixture,
				failures,
				"store an undefined UIEvent.Type",
				() => Replace(flightMenu, "      name: type\n      stringValue: 8\n", "      name: type\n      stringValue: 999\n"),
				Restorer(flightMenu),
				"UI event sends \"999\", which is not a UIEvent+Type value");

			Check(
				fixture,
				failures,
				"renumber an EventProperty event type",
				() => Replace(eventProperty, "UI = 1,", "UI = 3,"),
				Restorer(eventProperty),
				"event-enums string \"event UI = 3\" is new",
				"EventProperty.m_eventType 1 is not a value of EventProperty+EventType");

			Check(
				fixture,
				failures,
				"swap two UIEvent.Type values",
				() =>
				{
					Replace(uiEvent, "\t\tPlay,\n", "\t\tSWAP,\n");
					Replace(uiEvent, "\t\tPause,\n", "\t\tPlay,\n");
					Replace(uiEvent, "\t\tSWAP,\n", "\t\tPause,\n");
				},
				Restorer(uiEvent),
				"event-enums string \"ui-event Pause = 2\" is new",
				"event-enums string \"ui-event Play = 8\" is new");

			Check(
				fixture,
				failures,
				"store an event type that does not fit the enum",
				() =>
				{
					Replace(eventProperty, "public enum EventType\n", "public enum EventType : byte\n");
					Replace(eventProperty, "TimeBombExplode = 2", "TimeBombExplode = 300");
				},
				Restorer(eventProperty),
				"EventProperty+EventType.TimeBombExplode = 300 is out of range for byte");

			Check(
				fixture,
				failures,
				"use a ulong event type with the high bit set",
				() =>
				{
					Replace(eventProperty, "public enum EventType\n", "public enum EventType : ulong\n");
					Replace(eventProperty, "TimeBombExplode = 2", "TimeBombExplode = 0x8000000000000000UL");
				},
				Restorer(eventProperty),
				"event-enums string \"event TimeBombExplode = 9223372036854775808\" is new");

			Check(
				fixture,
				failures,
				"rename a serialized field without FormerlySerializedAs",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/Button.cs"),
					"private MethodCaller methodToCall;",
					"private MethodCaller methodToCallRenamed;"),
				null,
				"Button.methodToCall is not a serialized field");

			Check(
				fixture,
				failures,
				"rename a PullButton receiver",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/WorkshopMenu.cs"),
					"public void ChainPulled()",
					"public void ChainPulledRenamed()"),
				null,
				"PullButton.methodToCall \"ChainPulled\" has no receiver");

			var probe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestProbe.cs");
			Check(
				fixture,
				failures,
				"add SendMessage(\"X\")",
				() => File.WriteAllText(probe, "using UnityEngine;\npublic class SelfTestProbe : MonoBehaviour\n{\n\tprivate void Probe()\n\t{\n\t\tSendMessage(\"X\");\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(probe),
				"send-messages string \"X\" is new",
				"send-messages \"X\" has no receiver method anywhere");

			var prefsProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestPrefsProbe.cs");
			Check(
				fixture,
				failures,
				"add a PlayerPrefs key through a const",
				() => File.WriteAllText(prefsProbe, "using UnityEngine;\npublic class SelfTestPrefsProbe : MonoBehaviour\n{\n\tprivate const string Key = \"selftest_key\";\n\n\tprivate void Probe()\n\t{\n\t\tPlayerPrefs.SetString(Key, \"x\");\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(prefsProbe),
				"playerprefs string \"selftest_key\" is new");

			var saveProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestSaveProbe.cs");
			Check(
				fixture,
				failures,
				"read Application.persistentDataPath directly",
				() => File.WriteAllText(saveProbe, "using UnityEngine;\npublic class SelfTestSaveProbe : MonoBehaviour\n{\n\t// Application.persistentDataPath in a comment is not code.\n\tprivate string Probe()\n\t{\n\t\treturn UnityEngine.Application\n\t\t\t.persistentDataPath;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(saveProbe),
				"Assembly-CSharp/SelfTestSaveProbe.cs: Application.persistentDataPath is used directly; use WPFPrefs.PersistentDataPath, which keeps macOS saves in the bundle identifier folder (line 7)");

			var renderingProbe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestRenderingProbe.cs");
			Check(
				fixture,
				failures,
				"use Built-in pipeline camera hooks",
				() => File.WriteAllText(renderingProbe, "using UnityEngine;\nusing UnityEngine.Rendering;\npublic class SelfTestRenderingProbe : MonoBehaviour\n{\n\t// OnPreRender in a comment is not code.\n\tprivate string m_text = \"OnRenderImage in a string is not code either\";\n\n\tprivate void OnRenderImage(RenderTexture source, RenderTexture destination)\n\t{\n\t}\n\n\tprivate void Hook(Camera camera, CommandBuffer buffer)\n\t{\n\t\tcamera.AddCommandBuffer(\n\t\t\tCameraEvent\n\t\t\t\t.AfterEverything,\n\t\t\tbuffer);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(renderingProbe),
				"Assembly-CSharp/SelfTestRenderingProbe.cs:8: OnRenderImage is a Built-in pipeline camera callback",
				"Assembly-CSharp/SelfTestRenderingProbe.cs:14: AddCommandBuffer attaches a command buffer",
				"Assembly-CSharp/SelfTestRenderingProbe.cs:16: CameraEvent.AfterEverything is a Built-in pipeline camera event");

			Check(
				fixture,
				failures,
				"stop a HUD overlay camera from clearing depth",
				() => ReplaceAfter(
					Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity"),
					"m_CameraType: 1",
					"m_ClearDepth: 1",
					"m_ClearDepth: 0"),
				null,
				"has clear flags 3 but m_ClearDepth 0");

			Check(
				fixture,
				failures,
				"take the HUD overlay camera out of its stack",
				() => ReplaceAfter(
					Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity"),
					"m_CameraType: 0",
					"m_Cameras:\n  - {fileID:",
					"m_Cameras: []\n  m_Removed: {fileID:"),
				null,
				"is in no Base camera's stack");

			Check(
				fixture,
				failures,
				"enable UseFastMidphase on terrain MeshCollider",
				() => ReplaceAfter(
					Path.Combine(fixture, "Assets/Prefab/e2dTerrainBase.prefab"),
					"MeshCollider:",
					"  m_CookingOptions: 14",
					"  m_CookingOptions: 30"),
				null,
				"Assets/Prefab/e2dTerrainBase.prefab: MeshCollider has m_CookingOptions=30 (expected 14 without UseFastMidphase; line");

			Check(
				fixture,
				failures,
				"override m_CookingOptions to 30 on a scene PrefabInstance",
				() => File.AppendAllText(
					Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity"),
					"\n--- !u!1001 &999999999\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n    - target: {fileID: 0}\n      propertyPath: m_CookingOptions\n      value: 30\n      objectReference: {fileID: 0}\n"),
				null,
				"Assets/Scene/Scenes/UI/Workshop.unity: PrefabInstance overrides m_CookingOptions=30 (expected 14 without UseFastMidphase; line");

			Check(
				fixture,
				failures,
				"query the default physics scene directly",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/TNT.cs"),
					"GamePhysics.OverlapSphere(",
					"Physics.OverlapSphere("),
				null,
				"Assets/Scripts/Assembly-CSharp/TNT.cs:98: Physics.OverlapSphere queries the default physics scene");

			Check(
				fixture,
				failures,
				"query through using static UnityEngine.Physics",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\nusing static UnityEngine.Physics;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\tprivate bool Probe()\n\t{\n\t\treturn Raycast(Vector3.zero, Vector3.up);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe),
				"Assembly-CSharp/SelfTestPhysicsProbe.cs:2: using static UnityEngine.Physics");

			Check(
				fixture,
				failures,
				"query through an alias of UnityEngine.Physics",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\nusing P = UnityEngine.Physics;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\tprivate bool Probe()\n\t{\n\t\treturn P.Raycast(Vector3.zero, Vector3.up);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe),
				"Assembly-CSharp/SelfTestPhysicsProbe.cs:2: the alias P names UnityEngine.Physics");

			Check(
				fixture,
				failures,
				"query Physics.defaultPhysicsScene",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\tprivate bool Probe()\n\t{\n\t\treturn Physics.defaultPhysicsScene.Raycast(Vector3.zero, Vector3.up);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe),
				"Assembly-CSharp/SelfTestPhysicsProbe.cs:6: Physics.defaultPhysicsScene is the default physics scene");

			Check(
				fixture,
				failures,
				"query Physics in an Editor-only branch",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\tprivate bool Probe()\n\t{\n#if UNITY_EDITOR && !UNITY_IOS\n\t\treturn UnityEngine.Physics.CheckSphere(Vector3.zero, 1f);\n#else\n\t\treturn false;\n#endif\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe),
				"Assembly-CSharp/SelfTestPhysicsProbe.cs:7: Physics.CheckSphere queries the default physics scene");


			Check(
				fixture,
				failures,
				"rename a component class a level uses",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/TimeChallenge.cs"),
					"public class TimeChallenge :",
					"public class TimeChallengeRenamed :"),
				Restorer(Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/TimeChallenge.cs")),
				"TimeChallenge.(component) resolves to nothing in ObjectDeserializer");

			var tooltip = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/TooltipInfo.cs");
			Check(
				fixture,
				failures,
				"name a SetMethod target with a string",
				() => Replace(tooltip, "nameof(Show)", "\"Show\""),
				Restorer(tooltip),
				"SetMethod names its method with \"Show\"; use nameof(...)");

			Check(
				fixture,
				failures,
				"make a SetMethod target private",
				() => Replace(tooltip, "public void Show(", "private void Show("),
				Restorer(tooltip),
				"SetMethod calls TooltipInfo.Show, which is not a public method");

			var sandboxButton = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SandboxLevelSpecialButton.cs");
			Check(
				fixture,
				failures,
				"qualify a SetMethod nameof with the wrong class",
				() => Replace(sandboxButton, "nameof(SandboxSelector.LoadSandboxLevel)", "nameof(TooltipInfo.Show)"),
				Restorer(sandboxButton),
				"SetMethod calls Show on SandboxSelector, but nameof names TooltipInfo");

			var contraption = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/ContraptionDataset.cs");
			Check(
				fixture,
				failures,
				"rename a contraption XML attribute",
				() => Replace(contraption, "[XmlAttribute(\"partType\")]", "[XmlAttribute(\"part\")]"),
				Restorer(contraption),
				"wpf-names string \"ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit@part\" is new",
				"wpf-names.txt: \"ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit@partType\" is listed but no longer used");

			Check(
				fixture,
				failures,
				"drop [XmlAttribute] from a contraption field",
				() => Replace(contraption, "\t\t[XmlAttribute(\"partType\")]\n", ""),
				Restorer(contraption),
				"wpf-names string \"ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit/partType\" is new");

			Check(
				fixture,
				failures,
				"rename the public list XmlSerializer writes",
				() => Replace(contraption, "public List<ContraptionDatasetUnit> ContraptionDatasetList", "public List<ContraptionDatasetUnit> Parts"),
				Restorer(contraption),
				"wpf-names string \"ContraptionDataset/Parts\" is new");

			var customizePart = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/CustomizePartUI.cs");
			Check(
				fixture,
				failures,
				"pass more SetMethod parameters than the method takes",
				() => Replace(customizePart, "public void CustomButtonPressed(int partTypeIndex, int partIndex)", "public void CustomButtonPressed(int partTypeIndex)"),
				Restorer(customizePart),
				"SetMethod passes 2 parameter(s) to CustomizePartUI.CustomButtonPressed, which takes 1");

			var lootCrateSlot = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/LootCrateSlot.cs");
			Check(
				fixture,
				failures,
				"change a save key a helper method builds",
				() => Replace(lootCrateSlot, "string.Format(\"LootCrateSlot_{0}\", index)", "string.Format(\"LootCrateSlot{0}\", index)"),
				Restorer(lootCrateSlot),
				"gameprogress string \"LootCrateSlot{}\" is new",
				"gameprogress.txt: \"LootCrateSlot_{}\" is listed but no longer used");

			// RaceLevelButton builds the key from `this.m_raceLevelSelector.FindLevelFile(...)`
			// before the `this.` pass and from `m_raceLevelSelector.FindLevelFile(...)` after it.
			var raceLevelSelector = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/RaceLevelSelector.cs");
			Check(
				fixture,
				failures,
				"change a save key a helper method on a field builds",
				() => Replace(raceLevelSelector, "return \"UndefinedRaceLevelFile\";", "return \"UndefinedLevelFile\";"),
				Restorer(raceLevelSelector),
				"gameprogress string \"UndefinedLevelFile_stars\" is new",
				"gameprogress.txt: \"UndefinedRaceLevelFile_stars\" is listed but no longer used");

			var basePart = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/BasePart.cs");
			Check(
				fixture,
				failures,
				"insert a BasePart.PartType member",
				() => Replace(basePart, "\t\tBalloon,\n\t\tBalloons2,\n", "\t\tBalloon,\n\t\tInserted,\n\t\tBalloons2,\n"),
				Restorer(basePart),
				"part-types string \"Inserted = 2\" is new",
				"part-types string \"Balloons2 = 3\" is new",
				"gameprogress string \"enum BasePart.PartType: Inserted\" is new");

			var lootCrateType = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/LootCrateType.cs");
			Check(
				fixture,
				failures,
				"rename an enum member a save key family uses",
				() => Replace(lootCrateType, "\tWood,\n", "\tWooden,\n"),
				Restorer(lootCrateType),
				"gameprogress string \"enum LootCrateType: Wooden\" is new",
				"gameprogress.txt: \"enum LootCrateType: Wood\" is listed but no longer used");

			var gameProgress = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/GameProgress.cs");
			Check(
				fixture,
				failures,
				"change the prefix of a save key family",
				() => Replace(gameProgress, "\"part_unlocked_\" + part.ToString()", "\"part_unlock_\" + part.ToString()"),
				Restorer(gameProgress),
				"gameprogress string \"part_unlock_{BasePart.PartType}\" is new",
				"gameprogress.txt: \"part_unlocked_{BasePart.PartType}\" is listed but no longer used");

			var starLevelTransition = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/StarLevelTransition.cs");
			Check(
				fixture,
				failures,
				"rename an animation event receiver",
				() => Replace(starLevelTransition, "private void LoadLevel()", "private void LoadLevelRenamed()"),
				Restorer(starLevelTransition),
				"Assets/Scene/Scenes/UI/StarLevelTransition.unity: an object plays Assets/AnimationClip/StarLevelMapTransition.anim, whose event \"LoadLevel\"");

			var overlay = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/CrossPromotionOverlay.cs");
			Check(
				fixture,
				failures,
				"rename a receiver on an AnimationPlayback owner",
				() => Replace(overlay, "public void DismissDialog()", "public void DismissDialogRenamed()"),
				Restorer(overlay),
				"Assets/Prefab/CrossPromotionOverlay.prefab: an object plays Assets/AnimationClip/CrossPromotionOverlayFadeOut.anim, whose event \"DismissDialog\"");

			Check(
				fixture,
				failures,
				"add a parameter an AnimationPlayback cannot pass",
				() => Replace(overlay, "public void DismissDialog()", "public void DismissDialog(int value)"),
				Restorer(overlay),
				"no receiver with no parameter or one AnimationPlayback can pass");

			var animateColor = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/AnimateColor.cs");
			Check(
				fixture,
				failures,
				"rename a field an animation curve animates",
				() => Replace(animateColor, "public Color color = Color.white;", "public Color tint = Color.white;"),
				Restorer(animateColor),
				"Assets/AnimationClip/Sandbox_Toggle.anim: curve Episode_Icon/Episode_Icon_unactive/color.a animates AnimateColor.color, which is not a serialized field");

			var transitionScene = Path.Combine(fixture, "Assets/Scene/Scenes/UI/StarLevelTransition.unity");
			Check(
				fixture,
				failures,
				"lose the script a scene component uses",
				() => Replace(transitionScene, "guid: c408df92405d1b8f47db04aeb0ca0dc2", "guid: 0123456789abcdef0123456789abcdef"),
				Restorer(transitionScene),
				"m_Script 0123456789abcdef0123456789abcdef is no script under Assets and not a package script");

			if (failures.Count > 0)
			{
				foreach (var failure in failures)
				{
					Console.Error.WriteLine("namecheck self-test: " + failure);
				}
				return 1;
			}

			Console.WriteLine($"Namecheck self-test passed ({s_breakages} deliberate breakages detected, {s_cleanChanges} harmless changes accepted).");
			return 0;
		}
		catch (Exception e)
		{
			Console.Error.WriteLine($"namecheck self-test: {e}");
			return 1;
		}
		finally
		{
			try
			{
				if (Directory.Exists(fixture))
				{
					Directory.Delete(fixture, recursive: true);
				}
			}
			catch
			{
				// Leaving a temp directory behind is not worth failing over.
			}
		}
	}

	private static int s_breakages;

	private static int s_cleanChanges;

	private static void CheckStyle(string root, List<string> failures)
	{
		var attribute = CSharpSyntaxTree.ParseText("internal sealed class LevelDataNameAttribute : System.Attribute { public LevelDataNameAttribute(string oldName) { } }",
			path: Path.Combine(root, "FixtureAttributes.cs"));
		var bad = """
			using UnityEngine;
			using System.Linq;
			using OldName = UnityEngine.Serialization.FormerlySerializedAsAttribute;
			public class Probe : MonoBehaviour
			{
				[OldName("old"), LevelDataName("old")] public int health;
				private static readonly float maximum = 1 + 2;
				private const int HTTP = 1;
				private int hudHUD;
				private static readonly int s_input = 3;
				static Probe() { Read(in s_input); }
				private static void Read(in int value) { }
				private Vector3 Position => default;
				private Counter Current => default;
				private Shell Wrapped => default;
				private struct Shell { public Counter Field; }
				private interface ICounter { void Reset(); }
				private struct Counter : ICounter
				{
					public int Value { get; private set; }
					public void Reset() => Assign(0);
					private void Assign(int value) => Value = value;
					private Vector3 CopiedPosition => default;
					public void ResetLocalCopy() => CopiedPosition.Normalize();
				}
				private interface ITarget { }
				private class Target : MonoBehaviour, ITarget { }
				private class lowerType { }
				private int lowerProperty => 1;
				private event System.Action lowerEvent;
				private void lowerMethod() { }
				private bool InterfaceCheck(ITarget target) => target is null;
				private bool GenericInterfaceCheck<T>(T target) where T : ITarget => target is { };
				private class Generic<T> where T : struct, ICounter
				{
					private T Value => default;
					public void Reset() => Value.Reset();
				}
				private MissingLabel m_missing;
				private class BrokenBase : MissingButton { public int Value; }
				private void Sample<T>(T target) where T : UnityEngine.Object
				{
					var num = 1;
					foreach (var flag3 in new[] { true }) { }
					if ((object)num is int array2) { }
					var query = from text2 in new[] { 1 } let num2 = text2 select num2;
					_ = target?.name;
					_ = target ?? default;
					_ = target ??= default;
					_ = target is not null;
					_ = target is { };
					_ = target is not { };
					_ = target is null or Component;
					switch (target) { case null: break; }
					_ = target switch { null => 0, _ => 1 };
					Position.Normalize();
					Current.Reset();
					Current.ResetLocalCopy();
					Wrapped.Field.Reset();
					GetComponent<BoxCollider>().bounds.Encapsulate(Position);
					_ = m_missing?.ToString();
				}
			}
			""";
		var clean = """
			using UnityEngine;
			namespace Fixture
			{
				/// <summary>A component.</summary>
				public class Probe : ScriptableObject
				{
					private int m_health;
					protected int m_lives;
					private static float s_speed;
					private const float Speed = 3;
					private static readonly float s_runtimeSpeed = System.MathF.Sqrt(4);
					private static readonly int s_reset = 3;
					private static readonly int s_tuple = 3;
					private static readonly int s_reference = 3;
					[System.ThreadStatic] private static readonly int s_thread = 3;
					public static readonly int PublicLimit = 3;
					protected static readonly int ProtectedLimit = 3;
					private const int IO = 1;
					private const int Http = 2;
					static Probe()
					{
						(s_reset, s_tuple) = (4, 5);
						ref int reference = ref s_reference;
						reference = 5;
					}
					public int Health => m_health;
					private Vector3 m_position;
					private ref Vector3 Position => ref m_position;
					private Vector3 Copied => m_position;
					private Counter Current => default;
					private struct Counter
					{
						public int Value;
						public int Read() => Value;
						public override int GetHashCode() => Value;
					}
					private void Sample(object target)
					{
						var number = 1;
						var text = "num2; target?.name; [LevelDataName]";
						_ = target?.ToString();
						_ = target ?? new object();
						_ = target is not null;
						_ = this == null;
						_ = Copied.normalized;
						_ = Current.Read();
						_ = Current.GetHashCode();
						_ = Current.ToString();
						m_position.Normalize();
						Position.Normalize();
					}
				}
				/// <summary>Data passed by value.</summary>
				public struct Data { public int Health; }
				/// <summary>Data used by the serializer.</summary>
				public sealed class Transfer { public int Health; }
			}
			""";
		var relative = "Assets/Probe.cs";
		var tree = CSharpSyntaxTree.ParseText(bad, path: Path.Combine(root, relative));
		var found = StyleChecks.Scan(root, [tree, attribute], [tree.FilePath]);
		var expected = new Dictionary<string, string[]>
		{
			["field-name"] = ["Probe.health", "Probe.maximum", "Probe.HTTP", "Probe.hudHUD"],
			["decompiler-local"] = ["num", "flag3", "array2", "text2", "num2"],
			["global-type"] = ["Probe", "Probe.Shell", "Probe.ICounter", "Probe.Counter", "Probe.ITarget", "Probe.Target", "Probe.lowerType", "Probe.Generic<T>", "Probe.BrokenBase"],
			["public-unity-field"] = ["Probe.health"],
			["missing-summary"] = ["Probe"],
			["formerly-serialized-as"] = ["OldName(\"old\")"],
			["level-data-name"] = ["LevelDataName(\"old\")"],
			["type-name"] = ["Probe.lowerType"],
			["property-name"] = ["Probe.lowerProperty"],
			["event-name"] = ["Probe.lowerEvent"],
			["method-name"] = ["Probe.lowerMethod()"],
			["unity-null"] = ["target?.name", "target ?? default", "target ??= default", "target is not null",
				"target is { }", "target is { }", "target is not { }", "target is null or Component", "target is null", "case null:", "null => 0"],
			["struct-property-mutation"] = ["Position.Normalize()", "CopiedPosition.Normalize()", "Current.Reset()", "Wrapped.Field.Reset()", "Value.Reset()", "GetComponent<BoxCollider>().bounds.Encapsulate(Position)"],
			["numeric-readonly"] = ["Probe.maximum", "Probe.s_input"],
			["unresolved-unity-type"] = ["MissingLabel", "MissingButton"],
		};
		foreach (var (rule, items) in expected)
		{
			s_breakages++;
			var actual = found.Where(hit => hit.Key.Rule == rule).Select(hit => hit.Item).ToList();
			foreach (var item in items)
			{
				var match = actual.FindIndex(text => rule == "unresolved-unity-type" ? text.Contains($"'{item}'", StringComparison.Ordinal) : text == item);
				if (match < 0)
				{
					failures.Add($"style {rule}: expected {item}; got {string.Join(", ", actual)}");
				}
				else
				{
					actual.RemoveAt(match);
				}
			}
			if (actual.Count > 0)
			{
				failures.Add($"style {rule}: unexpected hits: {string.Join(", ", actual)}");
			}
		}

		var problems = new List<string>();
		var grown = found.ToLookup(hit => hit.Key);
		var initial = grown.ToDictionary(group => group.Key, group => group.Count());
		var allowed = new Dictionary<StyleChecks.Key, int> { [new(relative, "field-name")] = 1 };
		StyleChecks.Compare(grown, allowed, "fixture baseline", problems, write: false);
		if (problems.Count != found.Count || !problems.Any(problem => problem.Contains("Probe.health (4 found, 1 allowed)")))
		{
			failures.Add("style baseline: expected new categories and increased counts to fail with every item");
		}
		var good = StyleChecks.Scan(root, [CSharpSyntaxTree.ParseText(clean, path: tree.FilePath), attribute], [tree.FilePath]);
		problems.Clear();
		StyleChecks.Compare(good.ToLookup(hit => hit.Key), initial, "fixture baseline", problems, write: false);
		s_cleanChanges++;
		if (good.Count != 0 || problems.Count != initial.Count || !problems.Any(problem => problem.Contains("regenerate fixture baseline")))
		{
			failures.Add($"style baseline: expected stale rows to fail; got {string.Join(", ", good.Select(hit => hit.Item))}");
		}
		CheckStyleMove(Path.Combine(root, "style-move"), failures);
	}

	private static void CheckStyleMove(string root, List<string> failures)
	{
		var assets = Path.Combine(root, "Assets");
		Directory.CreateDirectory(Path.Combine(assets, "Vendor"));
		Directory.CreateDirectory(Path.Combine(assets, "Assembly-CSharp-firstpass"));
		Directory.CreateDirectory(Path.Combine(root, "tools/namecheck"));
		var before = Path.Combine(assets, "Before.cs");
		var after = Path.Combine(assets, "After.cs");
		var source = """
			using UnityEngine;
			internal class Before : MonoBehaviour
			{
				private int oldName;
				private bool Check(UnityEngine.Object target) => target is null;
				private int Read() => oldName;
			}
			""";
		File.WriteAllText(before, source);
		File.WriteAllText(before + ".meta", "fileFormatVersion: 2\nguid: c8401f55187c44be8a0fdba693be2b11\n");
		File.WriteAllText(Path.Combine(root, ".editorconfig"), "[Assets/Vendor/**.cs]\ngenerated_code\t= true\n");
		File.WriteAllText(Path.Combine(assets, "Vendor/Skipped.cs"), "internal class Skipped { private int skipped; }");
		File.WriteAllText(Path.Combine(assets, "Generated.cs"), "// <auto-generated/>\ninternal class Generated { private int skipped; }");
		File.WriteAllText(Path.Combine(assets, "Assembly-CSharp-firstpass/FirstPass.cs"), "internal class FirstPass { private int firstPassDebt; }");
		StyleChecks.Git(root, "init", "-q");
		StyleChecks.Git(root, "add", ".editorconfig", "Assets");
		File.WriteAllText(Path.Combine(assets, "Untracked.cs"), "internal class Untracked { private int skipped; }");
		var problems = new List<string>();
		StyleChecks.Run(root, write: true, baseRef: null, problems, []);
		var baseline = File.ReadAllText(Path.Combine(root, "tools/namecheck/known-style-debt.txt"));
		if (baseline.Contains("Skipped.cs") || baseline.Contains("Generated.cs") || baseline.Contains("Untracked.cs")
			|| !baseline.Contains("Assets/Assembly-CSharp-firstpass/FirstPass.cs|field-name|1"))
		{
			failures.Add($"style scope: expected only tracked first-party files, including firstpass; got {baseline}");
		}
		StyleChecks.Git(root, "add", "tools");
		StyleChecks.Git(root, "-c", "user.name=Namecheck", "-c", "user.email=namecheck@example.invalid",
			"-c", "commit.gpgsign=false", "commit", "-qm", "Style fixture");
		StyleChecks.Git(root, "mv", "Assets/Before.cs", "Assets/After.cs");
		StyleChecks.Git(root, "mv", "Assets/Before.cs.meta", "Assets/After.cs.meta");
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		if (problems.Count > 0)
		{
			failures.Add($"style move: a pure git mv should pass after regeneration: {string.Join(" | ", problems)}");
		}
		var renamed = "namespace Fixture\n{\n" + string.Join('\n', source.Replace("class Before", "class After")
			.Replace("bool Check(", "bool Inspect(").Split('\n').Select(line => "\t" + line)) + "\n}";
		File.WriteAllText(after, renamed);
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		if (problems.Count > 0)
		{
			failures.Add($"style move: namespace, type and member renames should preserve the site: {string.Join(" | ", problems)}");
		}
		File.WriteAllText(after, renamed.Replace("private int oldName;", "private int oldName, newDebt;"));
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("Fixture.After.newDebt (2 found, 1 allowed)", StringComparison.Ordinal)))
		{
			failures.Add($"style move: new debt should fail after git mv: {string.Join(" | ", problems)}");
		}
	}

	private static void CheckClean(
		string fixture,
		List<string> failures,
		string name,
		Action mutate,
		Action cleanup)
	{
		s_cleanChanges++;
		mutate();
		try
		{
			foreach (var problem in Program.CheckAll(fixture))
			{
				failures.Add($"{name}: unexpected problem: {problem}");
			}
		}
		finally
		{
			cleanup();
		}
	}

	/// <summary>Restores the files to their current contents.</summary>
	private static Action Restorer(params string[] paths)
	{
		var saved = paths.Select(p => (p, File.ReadAllText(p))).ToList();
		return () =>
		{
			foreach (var (path, text) in saved)
			{
				File.WriteAllText(path, text);
			}
		};
	}

	private static void Check(
		string fixture,
		List<string> failures,
		string name,
		Action mutate,
		Action? cleanup,
		params string[] expected)
	{
		s_breakages++;
		mutate();
		try
		{
			var problems = Program.CheckAll(fixture);
			foreach (var expectedText in expected)
			{
				if (!problems.Any(p => p.Contains(expectedText, StringComparison.Ordinal)))
				{
					failures.Add($"{name}: expected a problem containing \"{expectedText}\"; got: {string.Join(" | ", problems)}");
				}
			}
		}
		finally
		{
			cleanup?.Invoke();
		}
	}

	private static void Replace(string path, string oldText, string newText)
	{
		var text = File.ReadAllText(path);
		if (!text.Contains(oldText, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"{Path.GetFileName(path)} does not contain {oldText}");
		}
		File.WriteAllText(path, text.Replace(oldText, newText, StringComparison.Ordinal));
	}

	// Replaces the first oldText after the first anchor.
	private static void ReplaceAfter(string path, string anchor, string oldText, string newText)
	{
		var text = File.ReadAllText(path);
		var start = text.IndexOf(anchor, StringComparison.Ordinal);
		var at = start < 0 ? -1 : text.IndexOf(oldText, start, StringComparison.Ordinal);
		if (at < 0)
		{
			throw new InvalidOperationException($"{Path.GetFileName(path)} has no {oldText} after {anchor}");
		}
		File.WriteAllText(path, text[..at] + newText + text[(at + oldText.Length)..]);
	}

	private static void BuildFixture(string root, string fixture)
	{
		CopyDirectory(Path.Combine(root, "Assets/Scripts"), Path.Combine(fixture, "Assets/Scripts"));
		CopyFile(
			Path.Combine(root, "Assets/BundledAssets/episode_1_levels.unity3d/Level_05_data.bytes"),
			Path.Combine(fixture, "Assets/BundledAssets/episode_1_levels.unity3d/Level_05_data.bytes"));
		CopyFile(
			Path.Combine(root, "Assets/Prefab/Shop.prefab"),
			Path.Combine(fixture, "Assets/Prefab/Shop.prefab"));
		CopyFile(
			Path.Combine(root, "Assets/Prefab/InGameFlightMenu.prefab"),
			Path.Combine(fixture, "Assets/Prefab/InGameFlightMenu.prefab"));
		CopyFile(
			Path.Combine(root, "Assets/Prefab/PartButton.prefab"),
			Path.Combine(fixture, "Assets/Prefab/PartButton.prefab"));
		CopyFile(
			Path.Combine(root, "Assets/Prefab/EpisodeSandboxLevels.prefab"),
			Path.Combine(fixture, "Assets/Prefab/EpisodeSandboxLevels.prefab"));
		CopyFile(
			Path.Combine(root, "Assets/Scene/Scenes/UI/Workshop.unity"),
			Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity"));
		// Animation clips with an event (played in a scene) and a script curve
		// (played by a prefab), with the objects that play them.
		foreach (var path in new[]
				 {
					 "Assets/AnimationClip/StarLevelMapTransition.anim", "Assets/AnimationClip/StarLevelMapTransition.anim.meta",
					 "Assets/Scene/Scenes/UI/StarLevelTransition.unity",
					 "Assets/AnimationClip/Sandbox_Toggle.anim", "Assets/AnimationClip/Sandbox_Toggle.anim.meta",
					 "Assets/Prefab/SandBox_Toggle.prefab",
					 "Assets/Prefab/CrossPromotionOverlay.prefab", "Assets/Prefab/CrossPromotionOverlay.prefab.meta",
					 "Assets/AnimationClip/CrossPromotionOverlayFadeIn.anim", "Assets/AnimationClip/CrossPromotionOverlayFadeIn.anim.meta",
					 "Assets/AnimationClip/CrossPromotionOverlayFadeOut.anim", "Assets/AnimationClip/CrossPromotionOverlayFadeOut.anim.meta",
					 "Assets/Prefab/e2dTerrainBase.prefab",
				 })
		{
			CopyFile(Path.Combine(root, path), Path.Combine(fixture, path));
		}

		// Legacy-animation allowlist: copy each listed asset so its exact
		// component IDs can be checked in the fixture.
		foreach (string line in File.ReadLines(Path.Combine(root, "tools/namecheck/known-legacy-animation-assets.txt")))
		{
			string trimmed = line.Trim();
			if (trimmed.Length == 0 || trimmed.StartsWith('#'))
			{
				continue;
			}
			string path = trimmed.Split('|')[0];
			CopyFile(Path.Combine(root, path), Path.Combine(fixture, path));
			CopyFile(Path.Combine(root, path + ".meta"), Path.Combine(fixture, path + ".meta"));
		}

		foreach (var name in new[]
				 {
					 "unity-members.txt", "known-unresolved.txt", "known-methodcallers.txt", "package-scripts.txt",
					 "known-legacy-animation-code.txt", "known-legacy-animation-assets.txt",
				 })
		{
			CopyFile(
				Path.Combine(root, "tools/namecheck", name),
				Path.Combine(fixture, "tools/namecheck", name));
		}
		CopyDirectory(Path.Combine(root, "tools/namecheck/expected"), Path.Combine(fixture, "tools/namecheck/expected"));
	}

	private static void CopyDirectory(string source, string destination)
	{
		foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
		{
			var relative = Path.GetRelativePath(source, file);
			CopyFile(file, Path.Combine(destination, relative));
		}
	}

	private static void CopyFile(string source, string destination)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
		File.Copy(source, destination, overwrite: true);
	}
}
