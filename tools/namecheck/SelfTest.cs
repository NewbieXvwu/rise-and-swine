using System.Text;

using Microsoft.CodeAnalysis.CSharp;

namespace NameCheck;

/// <summary>
/// Proves that each check fails when its data/code pairing is broken. The
/// fixture is a small copy of the real repository: all game scripts (so
/// snapshots and type lookups behave the same), one real level, and the
/// prefabs/scenes that exercise press actions and serialized fields.
/// </summary>
internal static class SelfTest
{
	/// <summary>
	/// Runs the self-test. Without a shard, checks the parity and style cases
	/// here and runs the fixture cases in worker processes (SelfTestShards);
	/// with one, runs that worker's share of the fixture cases.
	/// </summary>
	/// <param name="part">
	/// Runs part Index of Count of the self-test, for CI jobs that run the
	/// parts side by side (SelfTestShards.RunPart): its share of the
	/// workers, and in part 0 the cases this process runs itself. The part
	/// writes its workers' reports to reportPath, and SelfTestShards.Combine
	/// checks the reports of all the parts as Run checks its workers.
	/// </param>
	public static int Run(string root, int? workers = null, (int Index, int Count)? shard = null, TimeSpan? workerTimeout = null,
		(int Index, int Count)? part = null, string? reportPath = null)
	{
		var fixture = SelfTestShards.WorkerFixture ?? Path.Combine(Path.GetTempPath(), "namecheck-selftest-" + Guid.NewGuid().ToString("N"));
		try
		{
			var failures = new List<string>();
			if (shard == null)
			{
				// The cases this process runs itself belong to part 0.
				if (part is not { Index: > 0 })
				{
					failures = GameCodeParity(root);
					failures.AddRange(FormerNameCases());
					failures.AddRange(PartFieldCases());
					failures.AddRange(EventTopologyCases());
					failures.AddRange(GameStateTableCases());
					failures.AddRange(AssemblyNameStringCases());
					var parityFailures = failures.Count;
					CheckStyle(fixture, failures);
					CheckPartReports(fixture + "-parts", failures);
					if (failures.Count > parityFailures)
					{
						Console.Error.WriteLine(string.Join('\n', failures));
						return 1;
					}
				}
				var count = workers ?? SelfTestShards.DefaultWorkers;
				if (part != null)
				{
					return SelfTestShards.RunPart(root, part.Value, count, workerTimeout ?? SelfTestShards.DefaultTimeout, failures,
						s_breakages, s_cleanChanges, reportPath!);
				}
				if (count > 1)
				{
					return SelfTestShards.Run(root, count, workerTimeout ?? SelfTestShards.DefaultTimeout, failures, s_breakages, s_cleanChanges);
				}
			}
			else
			{
				s_shard = shard.Value;
			}
			BuildFixture(root, fixture);
			// The initializer reads depend on every level and loader prefab,
			// which the fixture does not copy, so it keeps a snapshot of its
			// own, written from its code; the real one is checked against the
			// whole repository.
			var baseline = Program.CheckAll(fixture, regenerateLevelInitReads: true);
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
					var uiEventPath = Script(fixture, "UIEvent.cs");
					var current = NamespacePrefix(uiEventPath).TrimEnd('.');
					if (current.Length == 0)
					{
						File.WriteAllText(uiEventPath, "namespace SelfTest.Events\n{\n" + File.ReadAllText(uiEventPath) + "\n}\n");
					}
					else
					{
						// Already in a namespace: move it to another one.
						Replace(uiEventPath, "namespace " + current, "namespace SelfTest.Events");
					}
					var senderPath = Script(fixture, "EventSender.cs");
					File.WriteAllText(senderPath, "using SelfTest.Events;\n" + File.ReadAllText(senderPath));
				},
				Restorer(
					Script(fixture, "UIEvent.cs"),
					Script(fixture, "EventSender.cs")));

			// A component split into partial files (H3g P slices) is one type:
			// WorkshopMenuAction's target is WorkshopMenu, and the part that
			// sorts first has no base type.
			var workshop = Script(fixture, "WorkshopMenu.cs");
			var workshopPart = Path.Combine(Path.GetDirectoryName(workshop)!, "WorkshopMenu.Extra.cs");
			var restoreWorkshop = Restorer(workshop);
			CheckClean(
				fixture,
				failures,
				"split a press action's target component into partial files",
				() =>
				{
					Replace(workshop, "public class WorkshopMenu : MonoBehaviour", "public partial class WorkshopMenu : MonoBehaviour");
					File.WriteAllText(workshopPart, "namespace " + NamespacePrefix(workshop).TrimEnd('.') + "\n{\n\tpublic partial class WorkshopMenu\n\t{\n\t\tprivate void SelfTestPart() { }\n\t}\n}\n", new UTF8Encoding(false));
				},
				() =>
				{
					restoreWorkshop();
					File.Delete(workshopPart);
				});

			// Only declarations of the same type merge: a generic type of the
			// same name, or a part in another assembly, is another type, so the
			// public GoBack only it has does not make the action's call public.
			var workshopNamespace = NamespacePrefix(workshop).TrimEnd('.');
			// The generic type's file sorts after WorkshopMenu.cs, so a lookup by
			// the simple name still finds the component first; the part in
			// another assembly goes to RiseAndSwine.Messages.
			foreach (var (what, file, declaration) in new[]
			{
				("a generic type of the same name", Path.Combine(fixture, ProbeFolder, "SelfTestGenericWorkshopMenu.cs"), "public partial class WorkshopMenu<T>"),
				("a part in another assembly", Path.Combine(fixture, "Assets/Scripts/Messages/WorkshopMenu.Other.cs"), "public partial class WorkshopMenu"),
			})
			{
				Check(
					fixture,
					failures,
					$"call a method only {what} declares public",
					() =>
					{
						Replace(workshop, "public class WorkshopMenu : MonoBehaviour", "public partial class WorkshopMenu : MonoBehaviour");
						Replace(workshop, "public void GoBack()", "private void GoBack()");
						File.WriteAllText(file, "namespace " + workshopNamespace + "\n{\n\t" + declaration + "\n\t{\n\t\tpublic void GoBack() { }\n\t}\n}\n", new UTF8Encoding(false));
					},
					() =>
					{
						restoreWorkshop();
						File.Delete(file);
					},
					"WorkshopMenuAction.Invoke calls WorkshopMenu.GoBack, which is not a public or internal method");
			}

			var mask = Path.Combine(fixture, ProbeFolder, "SelfTestMask.cs");
			CheckPartialSaveKey(fixture, failures);
			CheckClean(
				fixture,
				failures,
				"declare a ulong enum with the high bit set",
				() => File.WriteAllText(mask, "public enum SelfTestMask : ulong\n{\n\tHighBit = 0x8000000000000000UL\n}\n", new UTF8Encoding(false)),
				() => File.Delete(mask));

			var physicsProbe = Path.Combine(fixture, ProbeFolder, "SelfTestPhysicsProbe.cs");
			CheckClean(
				fixture,
				failures,
				"mention Physics queries only in comments, strings and Physics2D",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\t// Physics.Raycast(origin, direction) in a comment is not code.\n\tprivate string m_text = \"Physics.OverlapSphere(position, radius)\";\n\n\tprivate bool Probe()\n\t{\n\t\treturn Physics2D.Raycast(Vector2.zero, Vector2.up) && GamePhysics.CheckSphere(Vector3.zero, 1f, -1);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe));

			CheckStaticState(fixture, failures);

			var mathProbe = Path.Combine(fixture, ProbeFolder, "SelfTestMathProbe.cs");
			CheckClean(
				fixture,
				failures,
				"use the exact Mathf functions, System.Math, FloatMath and nameof, and mention Mathf.Sin only in comments and strings",
				() => File.WriteAllText(mathProbe, "using UnityEngine;\nusing RiseAndSwine.Core;\nusing static RiseAndSwine.Core.FloatMath;\npublic class SelfTestMathProbe\n{\n\t// Mathf.Sin(angle) in a comment is not code.\n\tprivate string m_text = \"Mathf.Pow(x, 2f)\";\n\tprivate string m_name = nameof(Mathf.Sin) + nameof(System.MathF.Exp);\n\n\tprivate float Probe(float x)\n\t{\n\t\tconst float exponent = 1.5f;\n\t\treturn Mathf.Sqrt(x) + Mathf.Abs(x) + (float)System.Math.Sin(x) + FloatMath.Pow(x, exponent) + FloatMath.Pow(x, 3f) + Pow(x, 0.75f) + FloatMath.Pow(0.5f, x) + Mathf.Log(x, 2f);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(mathProbe));
			Check(
				fixture,
				failures,
				"call Mathf and MathF math functions directly, as a method group and through using static",
				() => File.WriteAllText(mathProbe, "using UnityEngine;\nusing static System.MathF;\npublic class SelfTestMathProbe\n{\n\tprivate float Probe(float x)\n\t{\n\t\tfloat a = Mathf.Sin(x) + UnityEngine.Mathf.Pow(x, 3f);\n\t\tfloat b = System.MathF.Exp(x);\n\t\tSystem.Func<float, float> c = Mathf.Atan;\n\t\treturn a + b + c(x) + Cos(x);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(mathProbe),
				"NameCheckProbes/SelfTestMathProbe.cs:2: using static MathF makes its math functions callable by name",
				"NameCheckProbes/SelfTestMathProbe.cs:7: Mathf.Sin rounds differently",
				"NameCheckProbes/SelfTestMathProbe.cs:7: Mathf.Pow rounds differently",
				"NameCheckProbes/SelfTestMathProbe.cs:8: MathF.Exp rounds differently",
				"NameCheckProbes/SelfTestMathProbe.cs:9: Mathf.Atan rounds differently",
				"NameCheckProbes/SelfTestMathProbe.cs:10: MathF.Cos rounds differently");
			Check(
				fixture,
				failures,
				"call Mathf and MathF math functions through namespace and type aliases",
				() => File.WriteAllText(mathProbe, "using UE = UnityEngine;\nusing Sys = System;\nusing M = UnityEngine.Mathf;\nnamespace SelfTest.Aliases\n{\n\tusing static UE.Mathf;\n\n\tpublic class SelfTestMathProbe\n\t{\n\t\tprivate float Probe(float x)\n\t\t{\n\t\t\treturn UE.Mathf.Sin(x) + Sys.MathF.Tan(x) + Exp(x) + M.Acos(x) + global::UnityEngine.Mathf.Log10(x);\n\t\t}\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(mathProbe),
				"NameCheckProbes/SelfTestMathProbe.cs:3: the alias M names Mathf",
				"NameCheckProbes/SelfTestMathProbe.cs:6: using static Mathf makes its math functions callable by name",
				"NameCheckProbes/SelfTestMathProbe.cs:12: Mathf.Sin rounds differently",
				"NameCheckProbes/SelfTestMathProbe.cs:12: MathF.Tan rounds differently",
				"NameCheckProbes/SelfTestMathProbe.cs:12: Mathf.Exp rounds differently",
				"NameCheckProbes/SelfTestMathProbe.cs:12: Mathf.Acos rounds differently",
				"NameCheckProbes/SelfTestMathProbe.cs:12: Mathf.Log10 rounds differently");
			// The lines report each exponent once, so the per-line sets cover
			// const locals and fields, constant expressions, unary plus, a cast,
			// a qualified constant, named arguments and FloatMath aliases.
			Check(
				fixture,
				failures,
				"call FloatMath.Pow with exponents IL2CPP simplified, however they are written",
				() => File.WriteAllText(mathProbe, "using RiseAndSwine.Core;\nusing FM = RiseAndSwine.Core.FloatMath;\nusing static RiseAndSwine.Core.FloatMath;\npublic static class SelfTestHalf\n{\n\tpublic const float Half = 0.5f;\n}\npublic class SelfTestMathProbe\n{\n\tprivate const float Square = 2f;\n\n\tprivate float Probe(float x)\n\t{\n\t\tconst float half = 1f / 2f;\n\t\tfloat a = FloatMath.Pow(x, 0.5f) + FloatMath.Pow(x, half) + FloatMath.Pow(x, Square);\n\t\tfloat b = FM.Pow(x, 2f) + Pow(x, +1f) + FloatMath.Pow(p: 2f, f: x);\n\t\tfloat c = FloatMath.Pow(x, 1f / 2f) + FloatMath.Pow(x, SelfTestHalf.Half) + FloatMath.Pow(x, (int)2.5f);\n\t\treturn a + b + c;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(mathProbe),
				"NameCheckProbes/SelfTestMathProbe.cs:15: FloatMath.Pow with the constant exponent 0.5",
				"NameCheckProbes/SelfTestMathProbe.cs:15: FloatMath.Pow with the constant exponent 2",
				"NameCheckProbes/SelfTestMathProbe.cs:16: FloatMath.Pow with the constant exponent 2",
				"NameCheckProbes/SelfTestMathProbe.cs:16: FloatMath.Pow with the constant exponent 1",
				"NameCheckProbes/SelfTestMathProbe.cs:17: FloatMath.Pow with the constant exponent 0.5",
				"NameCheckProbes/SelfTestMathProbe.cs:17: FloatMath.Pow with the constant exponent 2");
			var floatMath = Script(fixture, "FloatMath.cs");
			Check(
				fixture,
				failures,
				"call Mathf.Sin from a second type in FloatMath.cs",
				() => File.AppendAllText(floatMath, "\npublic class SelfTestSecondMath\n{\n\tprivate float Probe(float x) => UnityEngine.Mathf.Sin(x);\n}\n"),
				Restorer(floatMath),
				"FloatMath.cs:", "Mathf.Sin rounds differently");

			var audioProbe = Path.Combine(fixture, ProbeFolder, "SelfTestAudioProbe.cs");
			Check(
				fixture,
				failures,
				"play an AudioSource directly in game code",
				() => File.WriteAllText(audioProbe, "using UnityEngine;\npublic class SelfTestAudioProbe : MonoBehaviour\n{\n\tprivate AudioSource m_source;\n\tprivate void Probe()\n\t{\n\t\tm_source.Play();\n\t\tGetComponent<AudioSource>().Play();\n\t\tAudioListener.pause = true;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(audioProbe),
				"AudioSource.Play bypasses AudioOutput",
				"AudioListener.pause bypasses AudioOutput");

			// An exemption covers code inside the real class only: not a second
			// type in its file, not a class of its name in a branch of another
			// file, and the check reads every #if branch.
			var gamePhysics = Script(fixture, "GamePhysics.cs");
			Check(
				fixture,
				failures,
				"query Physics from a second type in GamePhysics.cs",
				() => File.AppendAllText(gamePhysics, "\npublic class SelfTestSecondType\n{\n\tprivate bool Probe()\n\t{\n\t\treturn UnityEngine.Physics.CheckSphere(UnityEngine.Vector3.zero, 1f);\n\t}\n}\n"),
				Restorer(gamePhysics),
				"GamePhysics.cs:", "Physics.CheckSphere queries the default physics scene");
			var fakeProbe = Path.Combine(fixture, ProbeFolder, "SelfTestFakeExemption.cs");
			var physicsNamespace = NamespacePrefix(gamePhysics).TrimEnd('.');
			Check(
				fixture,
				failures,
				"declare a GamePhysics class in an #if branch next to a query in the other branch",
				() => File.WriteAllText(fakeProbe, InNamespace(physicsNamespace, "#if SELFTEST_FAKE\npublic partial class GamePhysics\n{\n}\n#else\npublic class SelfTestFakeExemption\n{\n\tprivate bool Probe()\n\t{\n\t\treturn UnityEngine.Physics.CheckSphere(UnityEngine.Vector3.zero, 1f);\n\t}\n}\n#endif\n"), new UTF8Encoding(false)),
				() => File.Delete(fakeProbe),
				"NameCheckProbes/SelfTestFakeExemption.cs:", "Physics.CheckSphere queries the default physics scene");
			Check(
				fixture,
				failures,
				"declare a GamePhysics class in another namespace",
				() => File.WriteAllText(fakeProbe, "namespace SelfTest.Fake\n{\n\tpublic class GamePhysics\n\t{\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(fakeProbe),
				"the physics query check exempts the class GamePhysics, which 2 namespaces declare",
				// so no GamePhysics is exempt
				"GamePhysics.cs:");
			Check(
				fixture,
				failures,
				"play an AudioSource in an Editor-only branch",
				() => File.WriteAllText(audioProbe, "using UnityEngine;\npublic class SelfTestAudioProbe : MonoBehaviour\n{\n\tprivate AudioSource m_source;\n#if UNITY_EDITOR\n\tprivate void Probe()\n\t{\n\t\tm_source.Play();\n\t}\n#endif\n}\n", new UTF8Encoding(false)),
				() => File.Delete(audioProbe),
				"NameCheckProbes/SelfTestAudioProbe.cs:8: AudioSource.Play bypasses AudioOutput");
			var audioOutputFile = Script(fixture, "AudioOutput.cs");
			Check(
				fixture,
				failures,
				"play an AudioSource from a second type in AudioOutput.cs",
				() => File.AppendAllText(audioOutputFile, "\npublic class SelfTestSecondAudio : UnityEngine.MonoBehaviour\n{\n\tprivate UnityEngine.AudioSource m_source;\n\tprivate void Probe()\n\t{\n\t\tm_source.Play();\n\t}\n}\n"),
				Restorer(audioOutputFile),
				"AudioOutput.cs:", "AudioSource.Play bypasses AudioOutput");

			// A test profile ends with TestProfile.Leave, which stops autosave;
			// restoring only the path left the running game saving (GoalAreaTestSupport).
			var profileProbe = Path.Combine(fixture, ProbeFolder, "SelfTestProfileProbe.cs");
			var profileProbeEnd = Path.Combine(fixture, ProbeFolder, "SelfTestProfileProbeEnd.cs");
			Check(
				fixture,
				failures,
				"bind a test profile and put only its path back",
				() => File.WriteAllText(profileProbe, "public class SelfTestProfileProbe\n{\n\tprivate string m_previous;\n\n\tpublic void Begin(string directory)\n\t{\n\t\tm_previous = WPFPrefs.TestProfilePath;\n\t\tTestProfile.Use(directory);\n\t}\n\n\tpublic void End()\n\t{\n\t\tWPFPrefs.TestProfilePath = m_previous;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(profileProbe),
				"NameCheckProbes/SelfTestProfileProbe.cs:8: SelfTestProfileProbe binds a test profile with TestProfile.Use but never calls TestProfile.Leave",
				"NameCheckProbes/SelfTestProfileProbe.cs:13: SelfTestProfileProbe calls TestProfile.Use and assigns TestProfilePath itself");
			Check(
				fixture,
				failures,
				"bind a test profile by its qualified name and assign its path in a nested type next to TestProfile.Leave",
				() => File.WriteAllText(profileProbe, "public class SelfTestProfileProbe\n{\n\tprivate string m_previous;\n\n\tpublic void Begin(string directory)\n\t{\n\t\tm_previous = WPFPrefs.TestProfilePath;\n\t\tglobal::RiseAndSwine.TestSupport.TestProfile.Use(directory);\n\t}\n\n\tpublic void End()\n\t{\n\t\tTestProfile.Leave(m_previous);\n\t}\n\n\tprivate sealed class Runner\n\t{\n\t\tprivate void Restore(string previous)\n\t\t{\n\t\t\tWPFPrefs.TestProfilePath = previous;\n\t\t}\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(profileProbe),
				"NameCheckProbes/SelfTestProfileProbe.cs:20: SelfTestProfileProbe calls TestProfile.Use and assigns TestProfilePath itself");
			// Saves stay with the game: BuildUiSampleTestSupport
			// saved back the Settings.xml it found, the everyday one when the game
			// had booted without a test profile.
			Check(
				fixture,
				failures,
				"bind a test profile and save a settings object itself",
				() => File.WriteAllText(profileProbe, "public class SelfTestProfileProbe\n{\n\tprivate SettingsData m_settings;\n\n\tpublic void Begin(string directory)\n\t{\n\t\tTestProfile.Use(directory);\n\t\tGameProgress.Save();\n\t}\n\n\tpublic void End(string previous)\n\t{\n\t\tm_settings?.Save();\n\t\tTestProfile.Leave(previous);\n\t\tm_settings.Save();\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(profileProbe),
				"NameCheckProbes/SelfTestProfileProbe.cs:13: SelfTestProfileProbe calls TestProfile.Use and saves a save object itself",
				"NameCheckProbes/SelfTestProfileProbe.cs:15: SelfTestProfileProbe calls TestProfile.Use and saves a save object itself");
			CheckClean(
				fixture,
				failures,
				"bind a test profile in an #if branch of one part of a partial class and save progress and leave it in another file",
				() =>
				{
					File.WriteAllText(profileProbe, "public partial class SelfTestProfileProbe\n{\n\tprivate string m_previous;\n\n#if UNITY_EDITOR\n\tpublic void Begin(string directory)\n\t{\n\t\tm_previous = WPFPrefs.TestProfilePath;\n\t\tTestProfile.Use(directory);\n\t}\n#endif\n}\n", new UTF8Encoding(false));
					File.WriteAllText(profileProbeEnd, "public partial class SelfTestProfileProbe\n{\n\tpublic void End()\n\t{\n\t\tGameProgress.Save();\n\t\tTestProfile.Leave(m_previous);\n\t}\n}\n", new UTF8Encoding(false));
				},
				() =>
				{
					File.Delete(profileProbe);
					File.Delete(profileProbeEnd);
				});

			// Test code reads no wall clock across a wait: every clock API the
			// check knows, each spelled out here (not taken from the check's own
			// tables), by type, alias use, using static and full name, under
			// Assets/Tests and in a TestSupport folder, in every #if branch.
			var clockProbe = Path.Combine(fixture, "Assets/Tests/NameCheckProbes/SelfTestClockProbe.cs");
			Check(
				fixture,
				failures,
				"read the wall clock in a test",
				() =>
				{
					Directory.CreateDirectory(Path.GetDirectoryName(clockProbe)!);
					File.WriteAllText(clockProbe, """
						using System;
						using System.Collections;
						using System.Diagnostics;
						using System.Threading;
						using System.Threading.Tasks;
						using UnityEditor;
						using UnityEngine;
						using Sw = System.Diagnostics.Stopwatch;
						using static System.Threading.Thread;

						public class SelfTestClockProbe
						{
							private IEnumerator Probe()
							{
								Thread.Sleep(10);
								float a = Time.realtimeSinceStartup;
								double b = UnityEngine.Time.realtimeSinceStartupAsDouble + Time.unscaledDeltaTime;
								var watch = new Stopwatch();
								DateTime now = DateTime.UtcNow;
								yield return new WaitForSecondsRealtime(1f);
								double c = EditorApplication.timeSinceStartup;
								Sleep(1);
								Task.Delay(1).Wait();
								var aliased = Sw.StartNew();
								double d = Time.unscaledTime + Time.unscaledTimeAsDouble + Time.fixedUnscaledTime + Time.fixedUnscaledTimeAsDouble + Time.fixedUnscaledDeltaTime;
								DateTime e = DateTime.Now.Add(DateTime.Today.TimeOfDay);
								DateTimeOffset f = DateTimeOffset.Now > DateTimeOffset.UtcNow ? DateTimeOffset.Now : default;
								long g = Environment.TickCount + Environment.TickCount64;
							}
						}

						""".Replace("\r\n", "\n"), new UTF8Encoding(false));
				},
				() => Directory.Delete(Path.GetDirectoryName(clockProbe)!, recursive: true),
				"NameCheckProbes/SelfTestClockProbe.cs:15: Thread.Sleep reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:16: Time.realtimeSinceStartup reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:17: Time.realtimeSinceStartupAsDouble reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:17: Time.unscaledDeltaTime reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:18: Stopwatch reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:19: DateTime.UtcNow reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:20: WaitForSecondsRealtime reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:21: EditorApplication.timeSinceStartup reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:22: Thread.Sleep reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:23: Task.Delay reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:24: Stopwatch reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:25: Time.unscaledTime reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:25: Time.unscaledTimeAsDouble reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:25: Time.fixedUnscaledTime reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:25: Time.fixedUnscaledTimeAsDouble reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:25: Time.fixedUnscaledDeltaTime reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:26: DateTime.Now reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:26: DateTime.Today reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:27: DateTimeOffset.Now reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:27: DateTimeOffset.UtcNow reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:28: Environment.TickCount reads the wall clock in test code",
				"NameCheckProbes/SelfTestClockProbe.cs:28: Environment.TickCount64 reads the wall clock in test code");
			CheckClean(
				fixture,
				failures,
				"mention clocks in a test only in comments, strings, nameof, typeof and using directives, use game time and own types called Stopwatch and Sleep, and read the wall clock in game code",
				() =>
				{
					Directory.CreateDirectory(Path.GetDirectoryName(clockProbe)!);
					File.WriteAllText(clockProbe, """
						using System;
						using UnityEngine;
						using Unused = System.Diagnostics.Stopwatch;
						namespace SelfTest.Clock
						{
							public class Stopwatch
							{
								public static Stopwatch StartNew() => new Stopwatch();
							}

							public class SelfTestClockProbe
							{
								// Thread.Sleep(10) and Time.realtimeSinceStartup in a comment are not code.
								private string m_text = "DateTime.UtcNow";
								private string m_name = nameof(System.Diagnostics.Stopwatch) + nameof(Time.realtimeSinceStartup);
								private Type m_type = typeof(System.Diagnostics.Stopwatch);

								private void Sleep(int milliseconds)
								{
								}

								private float Probe()
								{
									Sleep(10);
									var watch = Stopwatch.StartNew();
									DateTime parsed = DateTime.Parse("2026-12-08");
									return Time.deltaTime + Time.time + parsed.Second;
								}
							}
						}

						""".Replace("\r\n", "\n"), new UTF8Encoding(false));
					File.WriteAllText(audioProbe, "using UnityEngine;\npublic class SelfTestAudioProbe\n{\n\tprivate float Probe()\n\t{\n\t\treturn Time.realtimeSinceStartup;\n\t}\n}\n", new UTF8Encoding(false));
				},
				() =>
				{
					Directory.Delete(Path.GetDirectoryName(clockProbe)!, recursive: true);
					File.Delete(audioProbe);
				});
			var supportProbe = Path.Combine(fixture, ProbeFolder, "TestSupport", "SelfTestSupportProbe.cs");
			Check(
				fixture,
				failures,
				"read the wall clock in an Editor-only branch of a TestSupport file",
				() =>
				{
					Directory.CreateDirectory(Path.GetDirectoryName(supportProbe)!);
					File.WriteAllText(supportProbe, "#if UNITY_EDITOR\nusing UnityEngine;\npublic class SelfTestSupportProbe\n{\n\tprivate double Probe()\n\t{\n\t\treturn Time.realtimeSinceStartupAsDouble;\n\t}\n}\n#endif\n", new UTF8Encoding(false));
				},
				() => Directory.Delete(Path.GetDirectoryName(supportProbe)!, recursive: true),
				"NameCheckProbes/TestSupport/SelfTestSupportProbe.cs:7: Time.realtimeSinceStartupAsDouble reads the wall clock in test code");
			// TestTimeout is game code now and has no exemption: a class of
			// that name in a TestSupport file is test code like any other.
			Check(
				fixture,
				failures,
				"declare a RiseAndSwine.TestSupport.TestTimeout in a TestSupport file and read the wall clock in it",
				() =>
				{
					Directory.CreateDirectory(Path.GetDirectoryName(supportProbe)!);
					File.WriteAllText(supportProbe, "using UnityEngine;\nnamespace RiseAndSwine.TestSupport\n{\n\tpublic static partial class TestTimeout\n\t{\n\t\tpublic static double Now() => Time.realtimeSinceStartupAsDouble;\n\t}\n}\n", new UTF8Encoding(false));
				},
				() => Directory.Delete(Path.GetDirectoryName(supportProbe)!, recursive: true),
				"NameCheckProbes/TestSupport/SelfTestSupportProbe.cs:6: Time.realtimeSinceStartupAsDouble reads the wall clock in test code");
			// An allowed method is allowed its counted reads of its one API: two
			// more reads on one line count as two, another clock is not allowed,
			// and an entry that matches nothing is stale.
			var cutover = Script(fixture, "CutoverScreenSmokeTestSupport.cs");
			Check(
				fixture,
				failures,
				"read the allowed clock twice more on one line of a method the wall clock check allows",
				() => Replace(cutover, "private static void SeedNetworkOffline()\n\t\t{\n", "private static void SeedNetworkOffline()\n\t\t{\n\t\t\t_ = Time.realtimeSinceStartupAsDouble + Time.realtimeSinceStartupAsDouble;\n"),
				Restorer(cutover),
				"CutoverScreenSmokeTestSupport.SeedNetworkOffline may read it 1 time(s)",
				"and reads it 3 time(s)");
			var replayTests = Path.Combine(fixture, "Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs");
			Check(
				fixture,
				failures,
				"swap the clock a method the wall clock check allows reads for Thread.Sleep",
				() => Replace(replayTests, "double wall = Time.realtimeSinceStartupAsDouble;", "System.Threading.Thread.Sleep(1);\n\t\tdouble wall = 0d;"),
				Restorer(replayTests),
				"PhysicsReplayTests.cs:", "Thread.Sleep reads the wall clock in test code, which runs on",
				"the wall clock check allows PhysicsReplayTests.ReplayHooksAreInert 1 read(s) of Time.realtimeSinceStartupAsDouble, and it has none");

			// Vendored code (the .editorconfig's generated_code sections) is out
			// of the audio check but inside the physics check, as before. The
			// probe is a new file of a third-party assembly, so the third-party
			// file list names it too.
			const string vendorProbeFile = "Assets/Scripts/Assembly-CSharp/MentalTools/SelfTestVendorProbe.cs";
			var vendorProbe = Path.Combine(fixture, vendorProbeFile);
			var thirdPartyList = Path.Combine(fixture, ThirdPartyAssemblies.ListPath);
			var restoreThirdPartyList = Restorer(thirdPartyList);
			void ListVendorProbe() => File.AppendAllText(thirdPartyList, "RiseAndSwine.ThirdParty.MentalTools|" + vendorProbeFile + "\n");
			CheckClean(
				fixture,
				failures,
				"play an AudioSource in vendored code",
				() =>
				{
					File.WriteAllText(vendorProbe, "namespace MentalTools\n{\n\tpublic class SelfTestVendorProbe : UnityEngine.MonoBehaviour\n\t{\n\t\tprivate UnityEngine.AudioSource m_source;\n\t\tprivate void Probe()\n\t\t{\n\t\t\tm_source.Play();\n\t\t}\n\t}\n}\n", new UTF8Encoding(false));
					ListVendorProbe();
				},
				() =>
				{
					File.Delete(vendorProbe);
					restoreThirdPartyList();
				});
			Check(
				fixture,
				failures,
				"query Physics in vendored code",
				() =>
				{
					File.WriteAllText(vendorProbe, "namespace MentalTools\n{\n\tpublic class SelfTestVendorProbe\n\t{\n\t\tprivate bool Probe()\n\t\t{\n\t\t\treturn UnityEngine.Physics.CheckSphere(UnityEngine.Vector3.zero, 1f);\n\t\t}\n\t}\n}\n", new UTF8Encoding(false));
					ListVendorProbe();
				},
				() =>
				{
					File.Delete(vendorProbe);
					restoreThirdPartyList();
				},
				"MentalTools/SelfTestVendorProbe.cs:7: Physics.CheckSphere queries the default physics scene");
			// An Editor folder inside a third-party assembly is still that
			// assembly, built into players, so it stays in the physics check.
			const string vendorEditorFile = "Assets/Scripts/Assembly-CSharp/MentalTools/Editor/SelfTestVendorProbe.cs";
			var vendorEditor = Path.Combine(fixture, vendorEditorFile);
			Check(
				fixture,
				failures,
				"query Physics in a listed vendored file in an Editor folder",
				() =>
				{
					Directory.CreateDirectory(Path.GetDirectoryName(vendorEditor)!);
					File.WriteAllText(vendorEditor, "namespace MentalTools\n{\n\tpublic class SelfTestVendorProbe\n\t{\n\t\tprivate bool Probe()\n\t\t{\n\t\t\treturn UnityEngine.Physics.CheckSphere(UnityEngine.Vector3.zero, 1f);\n\t\t}\n\t}\n}\n", new UTF8Encoding(false));
					File.AppendAllText(thirdPartyList, "RiseAndSwine.ThirdParty.MentalTools|" + vendorEditorFile + "\n");
				},
				() =>
				{
					Directory.Delete(Path.GetDirectoryName(vendorEditor)!, recursive: true);
					restoreThirdPartyList();
				},
				"MentalTools/Editor/SelfTestVendorProbe.cs:7: Physics.CheckSphere queries the default physics scene");

			// The third-party assemblies compile exactly the listed files, by
			// whatever name or folder, and depend on no first-party assembly.
			var e2dFolder = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp");
			foreach (var (where, file) in new[]
					 {
						 ("a game file", "SelfTestGameInVendor.cs"),
						 ("a game file named like the terrain", "e2dSelfTestGame.cs"),
						 ("a game file in a MentalTools subfolder", "MentalTools/Game/SelfTestGame.cs"),
						 ("an Editor folder", "Editor/e2dSelfTestTool.cs"),
					 })
			{
				var path = Path.Combine(e2dFolder, file);
				var assembly = file.StartsWith("MentalTools/", StringComparison.Ordinal) ? "RiseAndSwine.ThirdParty.MentalTools" : "RiseAndSwine.ThirdParty.E2d";
				Check(
					fixture,
					failures,
					$"put {where} in a third-party assembly",
					() =>
					{
						Directory.CreateDirectory(Path.GetDirectoryName(path)!);
						File.WriteAllText(path, "public class SelfTestGameInVendor\n{\n}\n", new UTF8Encoding(false));
					},
					() =>
					{
						File.Delete(path);
						if (file.Contains("/Game/", StringComparison.Ordinal) || file.StartsWith("Editor/", StringComparison.Ordinal))
						{
							Directory.Delete(Path.GetDirectoryName(path)!);
						}
					},
					$"Assets/Scripts/Assembly-CSharp/{file}: {assembly} compiles it, but {ThirdPartyAssemblies.ListPath} does not list it");
			}
			var mentalDefinition = Path.Combine(e2dFolder, "MentalTools/RiseAndSwine.ThirdParty.MentalTools.asmdef");
			var messagesGuid = File.ReadLines(Path.Combine(fixture, "Assets/Scripts/Messages/RiseAndSwine.Messages.asmdef.meta"))
				.First(line => line.StartsWith("guid: ", StringComparison.Ordinal))[6..].Trim();
			foreach (var reference in new[] { "RiseAndSwine.Messages", "GUID:" + messagesGuid })
			{
				Check(
					fixture,
					failures,
					$"make MentalTools reference {reference}",
					() => Replace(mentalDefinition, "\"references\": []", $"\"references\": [\"{reference}\"]"),
					Restorer(mentalDefinition),
					"RiseAndSwine.ThirdParty.MentalTools.asmdef: references RiseAndSwine.Messages; third-party code must not depend on first-party code");
			}
			// A package's assembly, by name or by a GUID of no .asmdef under Assets.
			CheckClean(
				fixture,
				failures,
				"make MentalTools reference package assemblies",
				() => Replace(mentalDefinition, "\"references\": []", "\"references\": [\"Unity.TextMeshPro\", \"GUID:6055be8ebefd69e48b49212b09b47b2f\"]"),
				Restorer(mentalDefinition));
			foreach (var (where, folder) in new[] { ("a game folder", ProbeFolder + "/IntoVendor"), ("a MentalTools subfolder", "Assets/Scripts/Assembly-CSharp/MentalTools/Game") })
			{
				var referenceFolder = Path.Combine(fixture, folder);
				Check(
					fixture,
					failures,
					$"compile game code in {where} into MentalTools with an assembly reference",
					() =>
					{
						Directory.CreateDirectory(referenceFolder);
						File.WriteAllText(Path.Combine(referenceFolder, "Into.asmref"), "{\n    \"reference\": \"RiseAndSwine.ThirdParty.MentalTools\"\n}\n", new UTF8Encoding(false));
						File.WriteAllText(Path.Combine(referenceFolder, "SelfTestInto.cs"), "public class SelfTestInto\n{\n}\n", new UTF8Encoding(false));
					},
					() => Directory.Delete(referenceFolder, recursive: true),
					$"{folder}/SelfTestInto.cs: RiseAndSwine.ThirdParty.MentalTools compiles it, but {ThirdPartyAssemblies.ListPath} does not list it");
			}
			var e2dDefinition = Path.Combine(e2dFolder, "RiseAndSwine.ThirdParty.E2d.asmdef");
			var e2dText = File.ReadAllText(e2dDefinition);
			Check(
				fixture,
				failures,
				"remove the e2d terrain's assembly definition",
				() => File.Delete(e2dDefinition),
				() => File.WriteAllText(e2dDefinition, e2dText, new UTF8Encoding(false)),
				"0 assembly definitions are named RiseAndSwine.ThirdParty.E2d",
				"for RiseAndSwine.ThirdParty.E2d, which does not compile it");

			// The game code follows the game's assemblies across the H4d split:
			// the game's folders compiled into RiseAndSwine.Game and
			// RiseAndSwine.Desktop are the same files, and compiled into an
			// assembly of another name they are a problem, not an empty scope.
			var gameDefinition = Path.Combine(fixture, "Assets/Scripts/Game/RiseAndSwine.Game.asmdef");
			var desktopDefinition = Path.Combine(fixture, "Assets/Scripts/Desktop/RiseAndSwine.Desktop.asmdef");
			void WriteDefinition(string path, string name, string guid)
			{
				File.WriteAllText(path, $"{{\n    \"name\": \"{name}\"\n}}\n", new UTF8Encoding(false));
				File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guid}\nAssemblyDefinitionImporter:\n  externalObjects: {{}}\n", new UTF8Encoding(false));
			}
			void DeleteDefinitions()
			{
				foreach (var path in new[] { gameDefinition, desktopDefinition })
				{
					File.Delete(path);
					File.Delete(path + ".meta");
				}
			}
			// The split also rewrites the strings that name Assembly-CSharp
			// and deletes their list (AssemblyNameStrings, 32), here by text:
			// the fixture's sites are whole literals.
			var assemblyNameList = Path.Combine(fixture, AssemblyNameStrings.ListPath);
			var assemblyNameFiles = File.Exists(assemblyNameList)
				? File.ReadAllLines(assemblyNameList).Where(line => !line.StartsWith('#') && line.Contains('|'))
					.Select(line => Path.Combine(fixture, line[..line.LastIndexOf('|')])).Append(assemblyNameList).ToArray()
				: Array.Empty<string>();
			var restoreAssemblyNames = Restorer(assemblyNameFiles);
			CheckClean(
				fixture,
				failures,
				"compile the game's folders into RiseAndSwine.Game and RiseAndSwine.Desktop",
				() =>
				{
					var before = GameCode.Files(fixture, new List<string>());
					WriteDefinition(gameDefinition, "RiseAndSwine.Game", "5e1f7e57c0de4e5a9d0e0000000000a1");
					WriteDefinition(desktopDefinition, "RiseAndSwine.Desktop", "5e1f7e57c0de4e5a9d0e0000000000a2");
					var after = GameCode.Files(fixture, new List<string>());
					if (before.Count == 0 || !after.SequenceEqual(before))
					{
						failures.Add($"GameCode across the split: {before.Count} file(s) before, {after.Count} after, {after.Except(before).Concat(before.Except(after)).Count()} different");
					}
					foreach (var path in assemblyNameFiles.Where(path => path != assemblyNameList))
					{
						File.WriteAllText(path, File.ReadAllText(path).Replace("Assembly-CSharp\"", "RiseAndSwine.Game\"", StringComparison.Ordinal));
					}
					File.Delete(assemblyNameList);
				},
				() =>
				{
					DeleteDefinitions();
					restoreAssemblyNames();
				});
			Check(
				fixture,
				failures,
				"compile the game's folder into an assembly GameCode does not count",
				() => WriteDefinition(gameDefinition, "RiseAndSwine.SelfTestOther", "5e1f7e57c0de4e5a9d0e0000000000a3"),
				DeleteDefinitions,
				$"the game code (GameCode) is", $"without {GameCode.AnchorFile}", "RiseAndSwine.SelfTestOther compiles it",
				// The checks with exemptions miss their classes too; only the
				// scope check says why.
				"which the game code does not declare");
			// Any of the game's folders: the desktop one, or one folder of the
			// game's, which leaves BasePart.cs in place.
			foreach (var (folder, assembly) in new[] { ("Assets/Scripts/Desktop", "RiseAndSwine.SelfTestDesk"), ("Assets/Scripts/Game/Ui", "RiseAndSwine.SelfTestUi") })
			{
				var definition = Path.Combine(fixture, folder, assembly + ".asmdef");
				Check(
					fixture,
					failures,
					$"compile {folder} into an assembly GameCode does not count",
					() => WriteDefinition(definition, assembly, "5e1f7e57c0de4e5a9d0e0000000000a4"),
					() =>
					{
						File.Delete(definition);
						File.Delete(definition + ".meta");
					},
					// ScreenshotCapture's PlayerPrefs exemption goes missing with Desktop.
					folder.EndsWith("Desktop", StringComparison.Ordinal)
						? new[] { $"{assembly} compiles it", "exempts the class ScreenshotCapture" }
						: new[] { $"{assembly} compiles it" });
			}

			var legacyAnimationProbe = Path.Combine(fixture, ProbeFolder, "SelfTestLegacyAnimationProbe.cs");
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

			// While no declaration outside a body refers to the type, only the
			// files that spell Animation are bound (LegacyAnimationChecks.
			// FilesToBind): a use in a body is still found, and a field or a
			// global alias of the type makes every file bound again, so a file
			// that reaches the type only through them is found too.
			var legacyAnimationUser = Path.Combine(fixture, ProbeFolder, "SelfTestLegacyAnimationUser.cs");
			Check(
				fixture,
				failures,
				"use UnityEngine.Animation only in a method body",
				() => File.WriteAllText(legacyAnimationProbe, "using UnityEngine;\npublic class SelfTestLegacyAnimationProbe : MonoBehaviour\n{\n\tprivate void Probe()\n\t{\n\t\tAnimation animation = null;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(legacyAnimationProbe),
				"NameCheckProbes/SelfTestLegacyAnimationProbe.cs:6: uses UnityEngine.Animation 1 time(s)");
			Check(
				fixture,
				failures,
				"reach a UnityEngine.Animation field from a file that does not spell Animation",
				() =>
				{
					File.WriteAllText(legacyAnimationProbe, "public class SelfTestLegacyAnimationProbe\n{\n\tpublic static UnityEngine.Animation Shared => null;\n}\n", new UTF8Encoding(false));
					File.WriteAllText(legacyAnimationUser, "public class SelfTestLegacyAnimationUser\n{\n\tprivate void Probe()\n\t{\n\t\tvar shared = SelfTestLegacyAnimationProbe.Shared;\n\t}\n}\n", new UTF8Encoding(false));
				},
				() =>
				{
					File.Delete(legacyAnimationProbe);
					File.Delete(legacyAnimationUser);
				},
				"NameCheckProbes/SelfTestLegacyAnimationProbe.cs:3: uses UnityEngine.Animation 1 time(s)",
				// `var` and Shared
				"NameCheckProbes/SelfTestLegacyAnimationUser.cs:5: uses UnityEngine.Animation 2 time(s)");
			Check(
				fixture,
				failures,
				"name UnityEngine.Animation through a global alias declared in another file",
				() =>
				{
					File.WriteAllText(legacyAnimationProbe, "global using SelfTestAnimationAlias = UnityEngine.Animation;\n", new UTF8Encoding(false));
					File.WriteAllText(legacyAnimationUser, "public class SelfTestLegacyAnimationUser\n{\n\tprivate SelfTestAnimationAlias m_animation;\n}\n", new UTF8Encoding(false));
				},
				() =>
				{
					File.Delete(legacyAnimationProbe);
					File.Delete(legacyAnimationUser);
				},
				// the alias's target
				"NameCheckProbes/SelfTestLegacyAnimationProbe.cs:1: uses UnityEngine.Animation 1 time(s)",
				"NameCheckProbes/SelfTestLegacyAnimationUser.cs:3: uses UnityEngine.Animation 1 time(s)");
			// A name spelled with an escape is still the name: neither file's
			// text (names included) contains "Animation" or "\u".
			var legacyClipProbe = Path.Combine(fixture, ProbeFolder, "SelfTestLegacyClipProbe.cs");
			var legacyClipUser = Path.Combine(fixture, ProbeFolder, "SelfTestLegacyClipUser.cs");
			Check(
				fixture,
				failures,
				"name UnityEngine.Animation through a global alias spelled with a \\U escape in another file",
				() =>
				{
					File.WriteAllText(legacyClipProbe, "global using SelfTestLegacyClip = UnityEngine.\\U00000041nimation;\n", new UTF8Encoding(false));
					File.WriteAllText(legacyClipUser, "public class SelfTestLegacyClipUser\n{\n\tprivate SelfTestLegacyClip m_clip;\n}\n", new UTF8Encoding(false));
				},
				() =>
				{
					File.Delete(legacyClipProbe);
					File.Delete(legacyClipUser);
				},
				// the alias's target
				"NameCheckProbes/SelfTestLegacyClipProbe.cs:1: uses UnityEngine.Animation 1 time(s)",
				"NameCheckProbes/SelfTestLegacyClipUser.cs:3: uses UnityEngine.Animation 1 time(s)");
			Check(
				fixture,
				failures,
				"name UnityEngine.Animation through a file's own alias spelled with a \\U escape",
				() => File.WriteAllText(legacyClipProbe, "using SelfTestLegacyClip = UnityEngine.\\U00000041nimation;\npublic class SelfTestLegacyClipProbe\n{\n\tprivate SelfTestLegacyClip m_clip;\n}\n", new UTF8Encoding(false)),
				() => File.Delete(legacyClipProbe),
				// the alias's target and the field
				"NameCheckProbes/SelfTestLegacyClipProbe.cs:4: uses UnityEngine.Animation 2 time(s)");

			var legacyTextProbe = Path.Combine(fixture, ProbeFolder, "SelfTestLegacyTextProbe.cs");
			Check(
				fixture,
				failures,
				"declare a UnityEngine.TextMesh field",
				() => File.WriteAllText(legacyTextProbe, "public class SelfTestLegacyTextProbe\n{\n\tprivate UnityEngine.TextMesh m_text;\n}\n", new UTF8Encoding(false)),
				() => File.Delete(legacyTextProbe),
				"NameCheckProbes/SelfTestLegacyTextProbe.cs:",
				"use TextMeshPro instead of UnityEngine.TextMesh");
			Check(
				fixture,
				failures,
				"get a component by the name TextMesh",
				() => File.WriteAllText(legacyTextProbe, "using UnityEngine;\npublic class SelfTestLegacyTextProbe : MonoBehaviour\n{\n\tprivate void Probe()\n\t{\n\t\tGetComponent(\"TextMesh\");\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(legacyTextProbe),
				"NameCheckProbes/SelfTestLegacyTextProbe.cs:",
				"use TextMeshPro instead of UnityEngine.TextMesh");
			CheckClean(
				fixture,
				failures,
				"mention UnityEngine.TextMesh only in a comment and a string",
				() => File.WriteAllText(legacyTextProbe, "public class SelfTestLegacyTextProbe\n{\n\t// UnityEngine.TextMesh is retired.\n\tprivate string m_text = \"UnityEngine.TextMesh\";\n}\n", new UTF8Encoding(false)),
				() => File.Delete(legacyTextProbe));

			// HiddenMessages (25): a Unity message method that hides a base
			// class's method of its name, which Unity then never calls.
			var hiddenProbe = Path.Combine(fixture, ProbeFolder, "SelfTestHiddenProbe.cs");
			var hiddenModdingProbe = Path.Combine(fixture, "Assets/Scripts/Modding/SelfTestHiddenModdingProbe.cs");
			var hiddenKnown = Path.Combine(fixture, HiddenMessages.KnownPath);
			var scrapButton = Script(fixture, "ScrapButton.cs");
			var restoreScrapButton = Restorer(scrapButton);
			Check(
				fixture,
				failures,
				"hide base message methods: private, virtual, through a plain base, on a ScriptableObject, in an Editor branch, through stubbed Unity bases, "
					+ "with a base call only in an Editor branch, in a namespace, in the modding API, on an unknown base, and ScrapButton's again",
				() =>
				{
					File.WriteAllText(hiddenProbe, "using UnityEngine;\n"
						+ "public class SelfTestHiddenBase : MonoBehaviour\n{\n\tprivate void OnDestroy() { }\n\tprotected virtual void Update() { }\n\tprivate void OnValidate() { }\n}\n"
						+ "public class SelfTestHiddenMiddle : SelfTestHiddenBase\n{\n}\n"
						+ "public class SelfTestHiddenLeaf : SelfTestHiddenMiddle\n{\n\tprivate void OnDestroy() { }\n\tprotected new void Update() { }\n"
						+ "#if UNITY_EDITOR\n\tprivate void OnValidate() { }\n#endif\n}\n"
						+ "public class SelfTestHiddenAsset : ScriptableObject\n{\n\tpublic void OnEnable() { }\n}\n"
						+ "public class SelfTestHiddenAssetLeaf : SelfTestHiddenAsset\n{\n\tprivate void OnEnable() { }\n}\n"
						// Lines 27-41: through Selectable and UIBehaviour, a message
						// the list once missed, and a base call the player does not see.
						+ "public class SelfTestHiddenButton : UnityEngine.UI.Selectable\n{\n\tprotected void OnCanvasHierarchyChanged() { }\n\tprotected void OnDisable() { }\n}\n"
						+ "public class SelfTestHiddenButtonLeaf : SelfTestHiddenButton\n{\n\tprivate void OnCanvasHierarchyChanged() { }\n\tprivate void OnDisable()\n\t{\n"
						+ "#if UNITY_EDITOR\n\t\tbase.OnDisable();\n#endif\n\t}\n}\n"
						// Lines 42-57: through ScriptableRendererFeature, and on a base
						// that neither the scripts nor the stubs declare.
						+ "public class SelfTestHiddenFeature : UnityEngine.Rendering.Universal.ScriptableRendererFeature\n{\n\tpublic void OnValidate() { }\n}\n"
						+ "public class SelfTestHiddenFeatureLeaf : SelfTestHiddenFeature\n{\n\tpublic new void OnValidate() { }\n}\n"
						+ "public class SelfTestHiddenUnknown : SelfTestNoSuchUnityType\n{\n\tpublic void Awake() { }\n}\n"
						+ "public class SelfTestHiddenUnknownLeaf : SelfTestHiddenUnknown\n{\n\tprivate void Awake() { }\n}\n"
						// Lines 58-64: in a namespace.
						+ "namespace SelfTestHiddenSpace\n{\n\tpublic class SelfTestHiddenSpaced : SelfTestHiddenBase\n\t{\n\t\tprivate void OnDestroy() { }\n\t}\n}\n",
						new UTF8Encoding(false));
					File.WriteAllText(hiddenModdingProbe, "namespace RiseAndSwine.Modding\n{\n"
						+ "\tinternal class SelfTestHiddenModdingBase : UnityEngine.ScriptableObject\n\t{\n\t\tprivate void OnEnable() { }\n\t}\n"
						+ "\tinternal class SelfTestHiddenModdingLeaf : SelfTestHiddenModdingBase\n\t{\n\t\tprivate void OnEnable() { }\n\t}\n}\n",
						new UTF8Encoding(false));
					Replace(scrapButton, "protected override void OnDestroy()", "private void OnDestroy()");
					Replace(scrapButton, "base.OnDestroy();", "");
				},
				() =>
				{
					File.Delete(hiddenProbe);
					File.Delete(hiddenModdingProbe);
					restoreScrapButton();
				},
				"NameCheckProbes/SelfTestHiddenProbe.cs:13: SelfTestHiddenLeaf.OnDestroy hides SelfTestHiddenBase.OnDestroy",
				"NameCheckProbes/SelfTestHiddenProbe.cs:14: SelfTestHiddenLeaf.Update hides SelfTestHiddenBase.Update",
				"NameCheckProbes/SelfTestHiddenProbe.cs:16: SelfTestHiddenLeaf.OnValidate hides SelfTestHiddenBase.OnValidate",
				"NameCheckProbes/SelfTestHiddenProbe.cs:25: SelfTestHiddenAssetLeaf.OnEnable hides SelfTestHiddenAsset.OnEnable",
				"NameCheckProbes/SelfTestHiddenProbe.cs:34: SelfTestHiddenButtonLeaf.OnCanvasHierarchyChanged hides SelfTestHiddenButton.OnCanvasHierarchyChanged",
				"NameCheckProbes/SelfTestHiddenProbe.cs:35: SelfTestHiddenButtonLeaf.OnDisable hides SelfTestHiddenButton.OnDisable",
				"NameCheckProbes/SelfTestHiddenProbe.cs:48: SelfTestHiddenFeatureLeaf.OnValidate hides SelfTestHiddenFeature.OnValidate",
				"NameCheckProbes/SelfTestHiddenProbe.cs:56: SelfTestHiddenUnknownLeaf.Awake hides SelfTestHiddenUnknown.Awake, but whether Unity sends it messages is "
					+ "unknown: its base SelfTestNoSuchUnityType",
				"NameCheckProbes/SelfTestHiddenProbe.cs:62: SelfTestHiddenSpace.SelfTestHiddenSpaced.OnDestroy hides SelfTestHiddenBase.OnDestroy",
				"Modding/SelfTestHiddenModdingProbe.cs:9: RiseAndSwine.Modding.SelfTestHiddenModdingLeaf.OnEnable hides RiseAndSwine.Modding.SelfTestHiddenModdingBase.OnEnable",
				"RiseAndSwine.Store.ScrapButton.OnDestroy hides RiseAndSwine.Store.SoftCurrencyButton.OnDestroy");
			CheckClean(
				fixture,
				failures,
				"override message methods, hide one that calls its base, and use message names that Unity does not send to the class or that only Unity's base declares",
				() => File.WriteAllText(hiddenProbe, "using UnityEngine;\n"
					+ "public class SelfTestHiddenBase : MonoBehaviour\n{\n\tprotected virtual void OnDestroy() { }\n\tprotected virtual void Update() { }\n\tprotected void LateUpdate() { }\n\tpublic static void Start() { }\n}\n"
					+ "public class SelfTestHiddenLeaf : SelfTestHiddenBase\n{\n\tprotected override void OnDestroy() { base.OnDestroy(); }\n\tprotected override void Update() { }\n"
					+ "\tprotected new void LateUpdate() { base.LateUpdate(); }\n\tprivate void Start() { }\n\tprivate void Awake() { }\n}\n"
					+ "public class SelfTestHiddenPlain\n{\n\tpublic void OnDestroy() { }\n}\n"
					+ "public class SelfTestHiddenPlainLeaf : SelfTestHiddenPlain\n{\n\tpublic new void OnDestroy() { }\n}\n"
					+ "public class SelfTestHiddenGraphic : UnityEngine.UI.Graphic\n{\n\tprivate void OnEnable() { }\n}\n",
					new UTF8Encoding(false)),
				() => File.Delete(hiddenProbe));
			var restoreHiddenKnown = Restorer(hiddenKnown);
			Check(
				fixture,
				failures,
				"keep a hidden message method in the list after it is gone",
				() => File.AppendAllText(hiddenKnown, "SelfTestGone.Awake\tno longer exists\n"),
				restoreHiddenKnown,
				$"{HiddenMessages.KnownPath}: SelfTestGone.Awake no longer hides a base class's message method");
			Check(
				fixture,
				failures,
				"list a hidden message method by its type without the namespace",
				() =>
				{
					File.WriteAllText(hiddenProbe, "using UnityEngine;\n"
						+ "public class SelfTestHiddenBase : MonoBehaviour\n{\n\tprivate void OnDestroy() { }\n}\n"
						+ "namespace SelfTestHiddenSpace\n{\n\tpublic class SelfTestHiddenSpaced : SelfTestHiddenBase\n\t{\n\t\tprivate void OnDestroy() { }\n\t}\n}\n",
						new UTF8Encoding(false));
					File.AppendAllText(hiddenKnown, "SelfTestHiddenSpaced.OnDestroy\tkept, but listed without the namespace\n");
				},
				() =>
				{
					File.Delete(hiddenProbe);
					restoreHiddenKnown();
				},
				"NameCheckProbes/SelfTestHiddenProbe.cs:10: SelfTestHiddenSpace.SelfTestHiddenSpaced.OnDestroy hides SelfTestHiddenBase.OnDestroy",
				$"{HiddenMessages.KnownPath}: SelfTestHiddenSpaced.OnDestroy no longer hides a base class's message method");
			{
				var listed = File.ReadLines(hiddenKnown).ToList();
				var first = listed.First(line => line.Length > 0 && !line.StartsWith('#'));
				var next = listed.Count + 1;
				string Bad(int offset) => $"{HiddenMessages.KnownPath}:{next + offset}: expected `Namespace.Type.Method<TAB>reason`";
				Check(
					fixture,
					failures,
					"list hidden message methods without a tab, without a reason, with two tabs, by a name Unity does not send or without a type, and twice",
					() => File.AppendAllText(hiddenKnown, "SelfTestHidden.Awake kept\nSelfTestHidden.Start\t\nSelfTestHidden.Update\t  \n"
						+ "SelfTestHidden.OnDestroy\tkept\tagain\nSelfTestHidden.Helper\tkept\nAwake\tkept\n" + first + "\n"),
					restoreHiddenKnown,
					Bad(0), Bad(1), Bad(2), Bad(3), Bad(4), Bad(5),
					$"{HiddenMessages.KnownPath}:{next + 6}: {first.Split('\t')[0]} is listed twice");
			}

			// TestSessions (29): a Play Mode test that starts the game outside
			// the smoke test assembly, whose tests share a running game.
			var sessionTests = Path.Combine(fixture, "Assets/Tests/SelfTestSessions");
			var smokeTests = Path.Combine(sessionTests, "Smoke");
			var cleanTests = Path.Combine(sessionTests, "Clean");
			var editTests = Path.Combine(sessionTests, "Edit");
			const string playModeAsmdef = "{{\n\t\"name\": \"{0}\",\n\t\"optionalUnityReferences\": [\"TestAssemblies\"]\n}}\n";
			const string editModeAsmdef = "{{\n\t\"name\": \"{0}\",\n\t\"includePlatforms\": [\"Editor\"],\n\t\"precompiledReferences\": [\"nunit.framework.dll\"]\n}}\n";
			// The assembly suffix would be an AssemblyNameStrings site of its
			// own (check 32); TestSessions strips it either way.
			const string goalSupport = "\"RiseAndSwine.TestSupport.GoalAreaTestSupport+Runner\"";
			void WriteSessionTests(string smokeName, string smokeBody, string cleanBody, string editBody)
			{
				Directory.CreateDirectory(smokeTests);
				Directory.CreateDirectory(cleanTests);
				Directory.CreateDirectory(editTests);
				File.WriteAllText(Path.Combine(smokeTests, smokeName + ".asmdef"), string.Format(playModeAsmdef, smokeName), new UTF8Encoding(false));
				File.WriteAllText(Path.Combine(smokeTests, "SelfTestSmokeTests.cs"), smokeBody, new UTF8Encoding(false));
				File.WriteAllText(Path.Combine(cleanTests, "SelfTest.CleanTests.asmdef"), string.Format(playModeAsmdef, "SelfTest.CleanTests"), new UTF8Encoding(false));
				File.WriteAllText(Path.Combine(cleanTests, "SelfTestCleanTests.cs"), cleanBody, new UTF8Encoding(false));
				File.WriteAllText(Path.Combine(editTests, "SelfTest.EditTests.asmdef"), string.Format(editModeAsmdef, "SelfTest.EditTests"), new UTF8Encoding(false));
				File.WriteAllText(Path.Combine(editTests, "SelfTestEditTests.cs"), editBody, new UTF8Encoding(false));
			}
			// As in the project, the namespace has a class of the same name.
			var smokeStarts = "using System;\nusing NUnit.Framework;\nnamespace RiseAndSwine.PlayModeSmokeTests\n{\n\tpublic sealed class PlayModeSmokeTests\n\t{\n"
				+ "\t\t[UnityEngine.TestTools.UnityTest]\n\t\tpublic System.Collections.IEnumerator Boots()\n\t\t{\n"
				+ "\t\t\tType.GetType(" + goalSupport + ", true);\n\t\t\tyield return null;\n\t\t}\n\t}\n"
				+ "\tpublic sealed class PlayModeSmokeAutomationSetup\n\t{\n\t}\n}\n";
			var editLoads = "using NUnit.Framework;\npublic sealed class SelfTestEditTests\n{\n\t[Test]\n\tpublic void Loads()\n\t{\n"
				+ "\t\tUnityEngine.SceneManagement.SceneManager.LoadScene(\"SplashScreen\");\n\t}\n}\n";
			Check(
				fixture,
				failures,
				"start the game in a Play Mode test assembly other than the smoke one: through a TestSupport type's name, a scene load, and a helper that keeps an object",
				() => WriteSessionTests(TestSessions.SessionAssembly, smokeStarts,
					"using System;\nusing NUnit.Framework;\nusing UnityEngine;\nnamespace SelfTest\n{\n"
					+ "\tpublic sealed class SelfTestGoalTests\n\t{\n\t\tprivate const string Support = " + goalSupport + ";\n"
					+ "\t\t[Test]\n\t\tpublic void Goal()\n\t\t{\n\t\t\tType.GetType(Support, true);\n\t\t}\n\t}\n"
					+ "\tpublic sealed class SelfTestLoadTests\n\t{\n\t\t[TestCase(1)]\n\t\tpublic void Load(int level)\n\t\t{\n"
					+ "\t\t\tUnityEngine.SceneManagement.SceneManager.LoadSceneAsync(level);\n\t\t}\n\t}\n"
					+ "\tpublic sealed class SelfTestKeeper : MonoBehaviour\n\t{\n\t\tprivate void Awake()\n\t\t{\n\t\t\tDontDestroyOnLoad(gameObject);\n\t\t}\n\t}\n"
					+ "\tpublic sealed class SelfTestKeeperTests\n\t{\n\t\t[NUnit.Framework.TestAttribute]\n\t\tpublic void Keep()\n\t\t{\n"
					+ "\t\t\tnew GameObject().AddComponent<SelfTestKeeper>();\n\t\t}\n\t}\n}\n",
					editLoads),
				() => Directory.Delete(sessionTests, true),
				"Assets/Tests/SelfTestSessions/Clean/SelfTestCleanTests.cs:6: SelfTestGoalTests starts the game (through GoalAreaTestSupport: ",
				"Assets/Tests/SelfTestSessions/Clean/SelfTestCleanTests.cs:15: SelfTestLoadTests starts the game (SceneManager.LoadSceneAsync at Assets/Tests/SelfTestSessions/Clean/SelfTestCleanTests.cs:20) in the Play Mode test assembly SelfTest.CleanTests",
				"Assets/Tests/SelfTestSessions/Clean/SelfTestCleanTests.cs:23: SelfTestKeeper starts the game (DontDestroyOnLoad at ",
				"Assets/Tests/SelfTestSessions/Clean/SelfTestCleanTests.cs:30: SelfTestKeeperTests starts the game (through SelfTestKeeper: DontDestroyOnLoad at ");
			CheckClean(
				fixture,
				failures,
				"start the game only in the smoke assembly and in Edit Mode, and name the smoke namespace and a TestSupport type's simple name elsewhere",
				() => WriteSessionTests(TestSessions.SessionAssembly, smokeStarts,
					"using NUnit.Framework;\nnamespace SelfTest\n{\n\tpublic sealed class SelfTestCleanTests\n\t{\n"
					+ "\t\t[Test]\n\t\tpublic void Clean()\n\t\t{\n\t\t\tstring GoalAreaTestSupport = typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup).Name;\n"
					+ "\t\t\tAssert.IsNotNull(GoalAreaTestSupport);\n\t\t\tAssert.IsNotNull(\"GoalAreaTestSupport\");\n\t\t}\n\t}\n}\n",
					editLoads),
				() => Directory.Delete(sessionTests, true));
			Check(
				fixture,
				failures,
				"rename the smoke test assembly",
				() => WriteSessionTests("RiseAndSwine.SmokeTests", smokeStarts, "public sealed class SelfTestCleanTests\n{\n}\n", editLoads),
				() => Directory.Delete(sessionTests, true),
				$"Assets/Tests/: no Play Mode test assembly is named {TestSessions.SessionAssembly}",
				"Assets/Tests/SelfTestSessions/Smoke/SelfTestSmokeTests.cs:5: PlayModeSmokeTests starts the game (through GoalAreaTestSupport: ");
			Check(
				fixture,
				failures,
				"start the game in no smoke test",
				() => WriteSessionTests(TestSessions.SessionAssembly,
					"using NUnit.Framework;\nnamespace RiseAndSwine.PlayModeSmokeTests\n{\n\tpublic sealed class SelfTestSmokeTests\n\t{\n\t\t[Test]\n\t\tpublic void Quiet()\n\t\t{\n\t\t}\n\t}\n}\n",
					"public sealed class SelfTestCleanTests\n{\n}\n", editLoads),
				() => Directory.Delete(sessionTests, true),
				$"Assets/Tests/: no test in {TestSessions.SessionAssembly} starts the game");

			// AssemblyNameStrings (32): a string that names Assembly-CSharp, which
			// the list does not allow (AssemblyNameStringCases has the rest).
			var assemblyNameProbe = Path.Combine(fixture, ProbeFolder, "SelfTestAssemblyNameProbe.cs");
			Check(
				fixture,
				failures,
				"load Assembly-CSharp by a name the list does not allow",
				() => File.WriteAllText(assemblyNameProbe, "public static class SelfTestAssemblyNameProbe\n{\n"
					+ "\tpublic static System.Reflection.Assembly Load() => System.Reflection.Assembly.Load(\"Assembly-CSharp\");\n}\n", new UTF8Encoding(false)),
				() => File.Delete(assemblyNameProbe),
				"NameCheckProbes/SelfTestAssemblyNameProbe.cs:3: \"Assembly-CSharp\" names Assembly-CSharp as an assembly (1 in the file, 0 allowed");

			// SerializedPropertyPaths (23): the paths given to FindProperty and
			// FindPropertyRelative, and compared with propertyPath.
			var propertyProbe = Path.Combine(fixture, ProbeFolder, "SelfTestPropertyProbe.cs");
			var knownPaths = Path.Combine(fixture, SerializedPropertyPaths.KnownPath);
			var unityFields = Path.Combine(fixture, SerializedPropertyPaths.UnityFieldsPath);
			void WritePropertyProbe(string body, string members = "", string editorBody = "") =>
				File.WriteAllText(propertyProbe, PropertyProbe(body, members, editorBody), new UTF8Encoding(false));
			// An object of the first-party RcasRendererFeature, whose asset shows
			// the m_Active its URP base class serializes (the real one is in
			// Assets/Settings/Rendering/UniversalRenderer.asset).
			var rcasAsset = Path.Combine(fixture, ProbeFolder, "SelfTestRcas.asset");
			void WriteRcasAsset() => File.WriteAllText(rcasAsset, "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!114 &11400000\nMonoBehaviour:\n"
				+ "  m_ObjectHideFlags: 0\n  m_Script: {fileID: 11500000, guid: e3cda8c9b71343cd9d4116dcf7065b9f, type: 3}\n  m_Name: RCAS\n"
				+ "  m_Active: 1\n", new UTF8Encoding(false));
			void DeletePropertyProbe()
			{
				File.Delete(rcasAsset);
				File.Delete(propertyProbe);
				File.Delete(knownPaths);
				File.Delete(unityFields);
			}
			CheckClean(
				fixture,
				failures,
				"look up serialized paths that exist, typed and untyped",
				() => WritePropertyProbe(
					"var serialized = new SerializedObject(probe);\n"
					+ "SerializedProperty icons = serialized.FindProperty(\"m_icons\");\n"
					+ "icons.GetArrayElementAtIndex(0).FindPropertyRelative(\"tag\");\n"
					+ "SerializedProperty first = icons.GetArrayElementAtIndex(1).Copy();\n"
					+ "first.FindPropertyRelative(\"m_size\");\n"
					+ "serialized.FindProperty(\"m_icons.Array.data[0].m_size\");\n"
					+ "serialized.FindProperty(\"m_list.Array.size\");\n"
					+ "serialized.FindProperty(\"m_list.Array.data[2].tag\");\n"
					+ "serialized.FindProperty(nameof(SelfTestPropertyProbe.offsetZ));\n"
					+ "serialized.FindProperty(\"<Count>k__BackingField\");\n"
					+ "serialized.FindProperty(\"m_Script\");\n"
					+ "new SerializedObject(owner.GetComponent<SelfTestPropertyProbe>()).FindProperty(\"offsetZ\");\n"
					+ "new SerializedObject(owner.GetComponent(\"SelfTestPropertyProbe\")).FindProperty(\"m_childOnly\");\n"
					+ "new SerializedObject(owner.GetComponent(typeof(SelfTestPropertyProbe))).FindProperty(\"m_icons\");\n"
					+ "new SerializedObject(transform).FindProperty(\"m_LocalPosition.x\");\n"
					+ "Untyped(serialized, icons);\n"
					+ "string name = \"anything\";\n"
					+ "serialized.FindProperty(name);\n"
					+ "if (icons.propertyPath == \"m_icons\") { }\n",
					"private static void Untyped(SerializedObject other, SerializedProperty icons)\n{\n"
					+ "\tother.FindProperty(\"m_icons\");\n"
					+ "\ticons.GetArrayElementAtIndex(0).FindPropertyRelative(\"tag\");\n}\n"
					+ "public static void Elsewhere(SerializedObject any)\n{\n\tany.FindProperty(\"m_LocalRotation\");\n}\n"),
				DeletePropertyProbe);
			const string referenceTypes = "\npublic interface ISelfTestPayload\n{\n}\n\n"
				+ "[Serializable]\npublic class SelfTestPayload : ISelfTestPayload\n{\n\tpublic string m_payloadField;\n}\n\n"
				+ "[Serializable]\npublic class SelfTestBasePayload\n{\n\t[SerializeField] private int m_baseSecret;\n}\n\n"
				+ "[Serializable]\npublic class SelfTestDerivedPayload : SelfTestBasePayload\n{\n\tpublic int m_derivedOnly;\n}\n\n"
				+ "public class SelfTestReferenceHolder : MonoBehaviour\n{\n"
				+ "\t[SerializeReference] public ISelfTestPayload m_interface;\n\t[SerializeReference] public object m_object;\n"
				+ "\t[SerializeReference] public SelfTestBasePayload[] m_payloads;\n\t[SerializeField] private SelfTestDerivedPayload m_inline;\n"
				+ "\t[SerializeField] private SelfTestBasePayload m_inlineBase;\n\t[SerializeReference] private SelfTestBasePayload m_privateReference;\n"
				+ "\t[field: SerializeReference] public ISelfTestPayload Managed { get; set; }\n}\n";
			void WriteReferenceProbe(string body)
			{
				WriteRcasAsset();
				WriteReferenceProbeSource(body);
			}
			void WriteReferenceProbeSource(string body) => File.WriteAllText(propertyProbe,
				PropertyProbe("var holder = new SerializedObject(owner.GetComponent<SelfTestReferenceHolder>());\n"
					+ "SerializedProperty it = holder.GetIterator();\n" + body) + referenceTypes, new UTF8Encoding(false));
			CheckClean(
				fixture,
				failures,
				"follow [SerializeReference] values, a base class's private field and propertyPath switches",
				() => WriteReferenceProbe(
					"holder.FindProperty(\"m_interface.m_payloadField\");\n"
					+ "holder.FindProperty(\"m_object.m_payloadField\");\n"
					+ "holder.FindProperty(\"m_payloads.Array.data[0].m_derivedOnly\");\n"
					+ "holder.FindProperty(\"m_inline.m_baseSecret\");\n"
					+ "if (it.propertyPath == \"m_payloads\") { }\n"
					+ "switch (owner.name, it.propertyPath)\n{\n\tcase (\"a\", \"m_interface\"):\n\t\tbreak;\n"
					+ "\tcase (\"b\", \"m_object\" or \"m_inline\"):\n\t\tbreak;\n}\n"
					// Unity serializes a private [SerializeReference] and a
					// [field: SerializeReference] auto-property's backing field.
					+ "holder.FindProperty(\"m_privateReference\");\n"
					+ "holder.FindProperty(\"m_privateReference.m_baseSecret\");\n"
					+ "holder.FindProperty(\"<Managed>k__BackingField.m_payloadField\");\n"
					+ "_ = (owner.name, it.propertyPath) switch\n{\n\t(_, \"m_interface\") or (_, \"m_object\") => 1,\n\t_ => 0,\n};\n"
					// A field of the URP base class, which RCAS's asset shows.
					+ "new SerializedObject((RiseAndSwine.Presentation.RcasRendererFeature)null).FindProperty(\"m_Active\");\n"),
				DeletePropertyProbe);
			Check(
				fixture,
				failures,
				"look up a private [SerializeReference], a derived field inline, bad propertyPath cases and Array on a value",
				() => WriteReferenceProbe(
					"holder.FindProperty(\"m_inlineBase.m_derivedOnly\");\n"
					+ "if (it.propertyPath == \"m_nothere\") { }\n"
					+ "switch (owner.name, it.propertyPath)\n{\n\tcase (\"c\", \"m_interfaceX\"):\n\t\tbreak;\n}\n"
					+ "new SerializedObject(probe).FindProperty(\"offsetZ.Array.size\");\n"
					+ "_ = (owner.name, it.propertyPath) switch\n{\n\t(_, \"m_interface\") or (_, \"m_orTupleMissing\") => 1,\n\t_ => 0,\n};\n"
					+ "new SerializedObject((RiseAndSwine.Presentation.RcasRendererFeature)null).FindProperty(\"m_Active.Array.size\");\n"
					+ "new SerializedObject((RiseAndSwine.Presentation.RcasRendererFeature)null).FindProperty(\"m_NotInTheAsset\");\n"),
				DeletePropertyProbe,
				"names \"m_orTupleMissing\"",
				"FindProperty(\"m_Active.Array.size\") steps into \"Array\" of Unity's ScriptableRendererFeature.m_Active, which is not an array",
				"FindProperty(\"m_NotInTheAsset\") names \"m_NotInTheAsset\", which RcasRendererFeature does not declare and its base class ScriptableRendererFeature does not serialize",
				"holder.FindProperty(\"m_inlineBase.m_derivedOnly\") names \"m_derivedOnly\", which is no serialized field of SelfTestBasePayload (in",
				"it.propertyPath == \"m_nothere\" names \"m_nothere\", which is no serialized field of SelfTestReferenceHolder or of a class derived from it",
				"switch (owner.name, it.propertyPath) case (\"c\", \"m_interfaceX\"): names \"m_interfaceX\"",
				"FindProperty(\"offsetZ.Array.size\") steps into \"Array\" of a float, which is not an array");
			// 12-09: #420 renamed a sprite icon's `tag`, and an EditMode
			// test's FindPropertyRelative("tag") found nothing from then on.
			Check(
				fixture,
				failures,
				"rename a field an array element's FindPropertyRelative names",
				() => File.WriteAllText(propertyProbe, PropertyProbe(
					"var serialized = new SerializedObject(probe);\nSerializedProperty icons = serialized.FindProperty(\"m_icons\");\n"
					+ "string text = icons.GetArrayElementAtIndex(0).FindPropertyRelative(\"tag\").stringValue;\n").Replace("public string tag;", "public string m_tag;"),
					new UTF8Encoding(false)),
				DeletePropertyProbe,
				"NameCheckProbes/SelfTestPropertyProbe.cs:",
				"icons.GetArrayElementAtIndex(0).FindPropertyRelative(\"tag\") names \"tag\", which is no serialized field of SelfTestPropertyProbe.Icon");
			Check(
				fixture,
				failures,
				"look up fields Unity does not serialize, and a property",
				() => WritePropertyProbe(
					"var serialized = new SerializedObject(probe);\n"
					+ "serialized.FindProperty(\"m_hidden\");\nserialized.FindProperty(\"skipped\");\nserialized.FindProperty(\"s_shared\");\n"
					+ "serialized.FindProperty(\"Count\");\n"),
				DeletePropertyProbe,
				"names SelfTestPropertyProbe.m_hidden, which Unity does not serialize (not public and without [SerializeField] or [SerializeReference])",
				"names SelfTestPropertyProbe.skipped, which Unity does not serialize ([NonSerialized])",
				"names SelfTestPropertyProbe.s_shared, which Unity does not serialize (static)",
				"names the property SelfTestPropertyProbe.Count; Unity serializes fields");
			Check(
				fixture,
				failures,
				"look up a missing field through a custom editor, GetComponent by name and an array",
				() => WritePropertyProbe(
					"new SerializedObject(owner.GetComponent(\"SelfTestPropertyProbe\")).FindProperty(\"m_iconz\");\n"
					+ "new SerializedObject(probe).FindProperty(\"m_icons.tag\");\n"
					+ "new SerializedObject(probe).FindProperty(\"m_icons.Array.data[0].m_sizes\");\n",
					"",
					"serializedObject.FindProperty(\"m_missing\");\n"),
				DeletePropertyProbe,
				"FindProperty(\"m_iconz\") names \"m_iconz\", which is no serialized field of SelfTestPropertyProbe or of a class derived from it",
				"FindProperty(\"m_icons.tag\") names \"tag\" in SelfTestPropertyProbe.Icon[], an array or list",
				"names \"m_sizes\", which is no serialized field of SelfTestPropertyProbe.Icon (in \"m_icons.Array.data[0].m_sizes\")",
				"serializedObject.FindProperty(\"m_missing\") names \"m_missing\", which is no serialized field of SelfTestPropertyProbe or of a class derived from it");
			Check(
				fixture,
				failures,
				"look up a key Unity's Transform does not write, and a name nothing has",
				() => WritePropertyProbe(
					"new SerializedObject(transform).FindProperty(\"m_LocalPositions\");\n",
					"public static void Elsewhere(SerializedObject any, SerializedProperty property)\n{\n\tany.FindProperty(\"m_noSuchFieldAnywhere\");\n"
					+ "\tif (property.propertyPath != \"m_noSuchPathAnywhere\") { }\n}\n"),
				DeletePropertyProbe,
				"names \"m_LocalPositions\", which Unity's Transform does not serialize in any of the project's assets",
				"any.FindProperty(\"m_noSuchFieldAnywhere\") names \"m_noSuchFieldAnywhere\", which is no serialized field of any first-party type",
				"property.propertyPath != \"m_noSuchPathAnywhere\" names \"m_noSuchPathAnywhere\"");
			CheckClean(
				fixture,
				failures,
				"list a path the check cannot resolve, with a reason",
				() =>
				{
					WritePropertyProbe("", "public static void Elsewhere(SerializedObject any)\n{\n\tany.FindProperty(\"m_noSuchFieldAnywhere\");\n}\n");
					File.WriteAllText(knownPaths, "SelfTestPropertyProbeUse.Elsewhere(SerializedObject)\tany.FindProperty(\"m_noSuchFieldAnywhere\")\tself-test\n");
					File.WriteAllText(unityFields, "# A Unity class no asset of the fixture has.\nSelfTestUnityClass\tm_Field\n");
				},
				DeletePropertyProbe);
			Check(
				fixture,
				failures,
				"keep a listed path that resolves, and list a Unity field the assets show",
				() =>
				{
					WritePropertyProbe("", "public static void Elsewhere(SerializedObject any)\n{\n\tany.FindProperty(\"m_LocalRotation\");\n}\n");
					File.WriteAllText(knownPaths, "SelfTestPropertyProbeUse.Elsewhere(SerializedObject)\tany.FindProperty(\"m_LocalRotation\")\tself-test\n");
					File.WriteAllText(unityFields, "Transform\tm_LocalPosition\n");
				},
				DeletePropertyProbe,
				"any.FindProperty(\"m_LocalRotation\") is listed 1 time(s), but 0 such call(s) fail to resolve; remove the stale line",
				"the project's assets already show Transform.m_LocalPosition; remove the line");

			var audioOutput = Script(fixture, "AudioOutput.cs");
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

			var levelManager = Script(fixture, "LevelManager.cs");
			Check(
				fixture,
				failures,
				"read a field the level data sets in Awake",
				() => Replace(levelManager, "\tprivate void Awake()\n\t{\n", "\tprivate void Awake()\n\t{\n\t\t_ = m_constructionGridRows;\n"),
				Restorer(levelManager),
				"level-init-reads: \"read LevelManager.Awake: LevelManager.m_constructionGridRows (own) in LevelManager.Awake\" is new");

			Check(
				fixture,
				failures,
				"read a field the level data sets in a lambda in Awake",
				() => Replace(levelManager, "\tprivate void Awake()\n\t{\n", "\tprivate void Awake()\n\t{\n\t\tSystem.Action read = () => { _ = m_constructionGridRows; };\n"),
				Restorer(levelManager),
				"level-init-reads: \"read LevelManager.Awake: LevelManager.m_constructionGridRows (own) in LevelManager.Awake\" is new");

			Check(
				fixture,
				failures,
				"read a field the level data sets in OnDisable",
				() => Replace(levelManager, "\tprivate void OnDisable()\n\t{\n", "\tprivate void OnDisable()\n\t{\n\t\t_ = m_constructionGridRows;\n"),
				Restorer(levelManager),
				"level-init-reads: \"read LevelManager.OnDisable: LevelManager.m_constructionGridRows (own) in LevelManager.OnDisable\" is new");

			var wpfBehaviour = Script(fixture, "WPFMonoBehaviour.cs");
			Check(
				fixture,
				failures,
				"read a field the level data sets in a base class method called through base.X()",
				() =>
				{
					Replace(wpfBehaviour, "public class WPFMonoBehaviour : MonoBehaviour\n{\n", "public class WPFMonoBehaviour : MonoBehaviour\n{\n\tprotected virtual void ProbeBase()\n\t{\n\t\t_ = UnityEngine.Object.FindAnyObjectByType<RiseAndSwine.Levels.LevelManager>().GetComponent<TimeChallenge>().TargetTime;\n\t}\n\n");
					Replace(levelManager, "\tprivate void Awake()\n\t{\n", "\tprotected override void ProbeBase()\n\t{\n\t\tbase.ProbeBase();\n\t}\n\n\tprivate void Awake()\n\t{\n\t\tProbeBase();\n");
				},
				Restorer(wpfBehaviour, levelManager),
				"level-init-reads: \"read LevelManager.Awake: TimeChallenge.TargetTime (other) in WPFMonoBehaviour.ProbeBase\" is new");

			var basePartSource = Script(fixture, "BasePart.cs");
			var fanPropeller = Script(fixture, "FanPropeller.cs");
			Check(
				fixture,
				failures,
				"read a field the level data sets in an override a virtual call on another object can run",
				() =>
				{
					Replace(basePartSource, "\tpublic virtual void Awake()\n", "\tpublic virtual void ProbeRead()\n\t{\n\t}\n\n\tpublic virtual void Awake()\n");
					Replace(fanPropeller, "\tpublic override void Awake()\n", "\tpublic override void ProbeRead()\n\t{\n\t\t_ = UnityEngine.Object.FindAnyObjectByType<RiseAndSwine.Levels.LevelManager>().GetComponent<TimeChallenge>().TargetTime;\n\t}\n\n\tpublic override void Awake()\n");
					Replace(levelManager, "\tprivate void Awake()\n\t{\n", "\tprivate void Awake()\n\t{\n\t\tGetComponent<BasePart>().ProbeRead();\n");
				},
				Restorer(basePartSource, fanPropeller, levelManager),
				"level-init-reads: \"read LevelManager.Awake: TimeChallenge.TargetTime (other) in FanPropeller.ProbeRead\" is new");

			// The snapshot names types without their namespace, and the callers
			// that do not import it yet still bind: moving LevelManager into a
			// namespace changes no line but the new read.
			Check(
				fixture,
				failures,
				"read a field the level data sets in Awake of a component moved into a namespace",
				() =>
				{
					Replace(levelManager, "\tprivate void Awake()\n\t{\n", "\tprivate void Awake()\n\t{\n\t\t_ = m_constructionGridRows;\n");
					if (NamespacePrefix(levelManager).Length == 0)
					{
						File.WriteAllText(levelManager, "namespace SelfTest.Levels\n{\n" + File.ReadAllText(levelManager) + "\n}\n");
					}
				},
				Restorer(levelManager),
				"level-init-reads: \"read LevelManager.Awake: LevelManager.m_constructionGridRows (own) in LevelManager.Awake\" is new");

			// The fixture has no baked levels; these add one with one template.
			Check(
				fixture,
				failures,
				"put a package script the checker cannot follow, and that is not exempt, on a level template",
				// TextMeshPro: a real package script (package-scripts.txt), so
				// only this check objects to it.
				() => WriteLevel(fixture, "9541d86e2fd84c1d9990edf0852d74ab"),
				() => RemoveLevel(fixture),
				"level-init-reads: a component of this level template has a script (9541d86e2fd84c1d9990edf0852d74ab)");

			CheckClean(
				fixture,
				failures,
				"put URP's camera data, an exempt package script, on a level template",
				() => WriteLevel(fixture, "a79441f348de89743a2939f4d699eac1"),
				() => RemoveLevel(fixture));

			Check(
				fixture,
				failures,
				"name a template that is no prefab under Assets in a baked level",
				() =>
				{
					WriteLevel(fixture, "a79441f348de89743a2939f4d699eac1");
					File.Delete(Path.Combine(fixture, "Assets/Prefab/SelfTestTemplate.prefab.meta"));
				},
				() => RemoveLevel(fixture),
				$"level-init-reads: template {SelfTestTemplateGuid} is no prefab under Assets");

			var unseenBase = Path.Combine(fixture, ProbeFolder, "SelfTestUnseenBase.cs");
			Check(
				fixture,
				failures,
				"put a component whose base class the checker cannot see on a level template",
				() =>
				{
					File.WriteAllText(unseenBase, "public class SelfTestUnseenBase : UnityEngine.EventSystems.UIBehaviour\n{\n}\n", new UTF8Encoding(false));
					File.WriteAllText(unseenBase + ".meta", "fileFormatVersion: 2\nguid: 5e1f7e57c0de4e5a9d0e000000000002\n");
					WriteLevel(fixture, "5e1f7e57c0de4e5a9d0e000000000002");
				},
				() =>
				{
					File.Delete(unseenBase);
					File.Delete(unseenBase + ".meta");
					RemoveLevel(fixture);
				},
				"level-init-reads: SelfTestUnseenBase derives from UIBehaviour, which the checker cannot see");

			// A baked level's overrides must reach a serialized field
			// (BakedLevelOverrides): a probe on the level's one template, and an
			// override of it in the baked level.
			var overrideProbe = Path.Combine(fixture, ProbeFolder, "SelfTestOverrideProbe.cs");
			void WriteOverride(string fields, string propertyPath)
			{
				File.WriteAllText(overrideProbe, "using UnityEngine;\nusing UnityEngine.Serialization;\n\npublic class SelfTestOverrideProbe : MonoBehaviour\n{\n"
					+ fields + "}\n", new UTF8Encoding(false));
				File.WriteAllText(overrideProbe + ".meta", "fileFormatVersion: 2\nguid: 5e1f7e57c0de4e5a9d0e000000000003\n");
				WriteLevel(fixture, "5e1f7e57c0de4e5a9d0e000000000003");
				File.AppendAllText(Path.Combine(fixture, "Assets/LevelBaked/selftest/selftest.prefab"),
					"--- !u!1001 &200\nPrefabInstance:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Modification:\n    serializedVersion: 3\n"
					+ "    m_TransformParent: {fileID: 400}\n    m_Modifications:\n"
					+ $"    - target: {{fileID: 11400, guid: {SelfTestTemplateGuid}, type: 3}}\n      propertyPath: {propertyPath}\n      value: 2\n      objectReference: {{fileID: 0}}\n"
					+ $"    m_RemovedComponents: []\n  m_SourcePrefab: {{fileID: 100100000, guid: {SelfTestTemplateGuid}, type: 3}}\n");
			}
			void RemoveOverride()
			{
				File.Delete(overrideProbe);
				File.Delete(overrideProbe + ".meta");
				RemoveLevel(fixture);
			}

			CheckClean(
				fixture,
				failures,
				"override a serialized field of a template in a baked level",
				() => WriteOverride("\t[SerializeField]\n\tprivate int m_value;\n", "m_value"),
				RemoveOverride);

			Check(
				fixture,
				failures,
				"rename a field a baked level overrides without its old name",
				() => WriteOverride("\t[SerializeField]\n\tprivate int m_renamed;\n", "m_value"),
				RemoveOverride,
				"m_value: SelfTestOverrideProbe has no serialized field m_value: a baked level's override that reaches no serialized field");

			CheckClean(
				fixture,
				failures,
				"rename a field a baked level overrides and keep its old name with [FormerlySerializedAs]",
				() => WriteOverride("\t[FormerlySerializedAs(\"m_value\")]\n\t[SerializeField]\n\tprivate int m_renamed;\n", "m_value"),
				RemoveOverride);

			// An array's or List<T>'s path is "Array.size" or "Array.data[i]"
			// and then the element's fields; any other step cannot resolve.
			const string listFields = "\t[SerializeField]\n\tprivate System.Collections.Generic.List<SelfTestOverrideElement> m_items;\n"
				+ "\t[System.Serializable]\n\tprivate sealed class SelfTestOverrideElement\n\t{\n\t\t[SerializeField]\n\t\tprivate int m_count;\n\t}\n";

			CheckClean(
				fixture,
				failures,
				"override a field of a list element in a baked level",
				() => WriteOverride(listFields, "m_items.Array.data[0].m_count"),
				RemoveOverride);

			Check(
				fixture,
				failures,
				"override a list element with a non-numeric index in a baked level",
				() => WriteOverride(listFields, "m_items.Array.data[x]"),
				RemoveOverride,
				"m_items.Array.data[x]: data[x] after Array is no size or data[i] with a non-negative index");

			Check(
				fixture,
				failures,
				"override a list element with a negative index in a baked level",
				() => WriteOverride(listFields, "m_items.Array.data[-1]"),
				RemoveOverride,
				"m_items.Array.data[-1]: data[-1] after Array is no size or data[i] with a non-negative index");

			Check(
				fixture,
				failures,
				"override a list's step other than size and data in a baked level",
				() => WriteOverride(listFields, "m_items.Array.foo"),
				RemoveOverride,
				"m_items.Array.foo: foo after Array is no size or data[i] with a non-negative index");

			Check(
				fixture,
				failures,
				"override a field a list element does not have in a baked level",
				() => WriteOverride(listFields, "m_items.Array.data[0].m_missing"),
				RemoveOverride,
				"m_items.Array.data[0].m_missing: SelfTestOverrideProbe+SelfTestOverrideElement has no serialized field m_missing");

			// level-set-members.txt freezes what Rovio's binary level data set,
			// so a rename or move of a member or type it lists changes it too.
			Check(
				fixture,
				failures,
				"rename a field the level data set",
				() => Replace(levelManager, "m_constructionGridRows", "m_constructionGridRowsRenamed"),
				Restorer(levelManager),
				"level-set-members.txt: LevelManager declares no field m_constructionGridRows; rename it here with the field");

			CheckClean(
				fixture,
				failures,
				"rename a field the level data set, and its line in level-set-members.txt",
				() =>
				{
					Replace(levelManager, "m_constructionGridRows", "m_gridRows");
					Replace(Path.Combine(fixture, LevelSetMembers.ListPath), "\tm_constructionGridRows\t", "\tm_gridRows\t");
				},
				Restorer(levelManager, Path.Combine(fixture, LevelSetMembers.ListPath)));

			Check(
				fixture,
				failures,
				"list a component type the code does not have in level-set-members.txt",
				() => File.AppendAllText(Path.Combine(fixture, LevelSetMembers.ListPath), "component\tSelfTestNoSuchComponent\n"),
				Restorer(Path.Combine(fixture, LevelSetMembers.ListPath)),
				"level-set-members.txt: no type SelfTestNoSuchComponent in the code");

			Check(
				fixture,
				failures,
				"empty level-set-members.txt",
				() => File.WriteAllText(Path.Combine(fixture, LevelSetMembers.ListPath), "# nothing\n"),
				Restorer(Path.Combine(fixture, LevelSetMembers.ListPath)),
				"level-set-members.txt: lists no member or no component, so the initializer reads check would find nothing");

			// reflection-sites.txt, written for the fixture's own calls.
			var sitesList = Path.Combine(fixture, ReflectionSites.ListPath);
			Directory.CreateDirectory(Path.GetDirectoryName(sitesList)!);
			File.WriteAllLines(sitesList, ReflectionSites.Find(fixture).Select(site => $"{site.Member}\t{site.Call}\tself-test"));
			CheckClean(fixture, failures, "list every reflection call by a name that is not a constant", () => { }, () => { });
			var reflectionProbe = Path.Combine(fixture, ProbeFolder, "SelfTestReflectionProbe.cs");
			Check(
				fixture,
				failures,
				"add a reflection call by a name that is not a constant",
				() => File.WriteAllText(reflectionProbe, "public static class SelfTestReflectionProbe\n{\n"
					+ "\tpublic static object Find(System.Type type, string name) => type.GetField(name);\n}\n", new UTF8Encoding(false)),
				() => File.Delete(reflectionProbe),
				"type.GetField(name) in SelfTestReflectionProbe.Find(System.Type,string) finds or lists members by a name that is not a compile-time constant");
			// TypeInfo's DeclaredFields lists members as GetFields() does.
			Check(
				fixture,
				failures,
				"list members through TypeInfo.DeclaredFields",
				() => File.WriteAllText(reflectionProbe, "using System.Reflection;\npublic static class SelfTestReflectionProbe\n{\n"
					+ "\tpublic static object List(System.Type type) => type.GetTypeInfo().DeclaredFields;\n}\n", new UTF8Encoding(false)),
				() => File.Delete(reflectionProbe),
				"type.GetTypeInfo().DeclaredFields in SelfTestReflectionProbe.List(System.Type) finds or lists members");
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
			// DraggableButton's message strings went with the typed method
			// calls; their keys may stay in assets only while empty.
			Check(
				fixture,
				failures,
				"set a DraggableButton's removed method name",
				() => Replace(partButton, "  targetComponent: \n  methodToInvoke: \n", "  targetComponent: Shop\n  methodToInvoke: ChangeShopPage\n"),
				Restorer(partButton),
				"targetComponent was removed with the typed method calls, but this asset still sets it",
				"methodToInvoke was removed with the typed method calls, but this asset still sets it");
			var genericProbe = Path.Combine(fixture, ProbeFolder, "SelfTestSerializerProbe.cs");
			Check(
				fixture,
				failures,
				"create an XmlSerializer for a type parameter",
				() => File.WriteAllText(genericProbe, "using System.Xml.Serialization;\npublic static class SelfTestSerializerProbe\n{\n"
					+ "\tpublic static XmlSerializer For<TModel>() => new XmlSerializer(typeof(TModel));\n}\n", new UTF8Encoding(false)),
				() => File.Delete(genericProbe),
				"XmlSerializer for the type parameter TModel");

			var contraptionFile = Script(fixture, "ContraptionDataset.cs");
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
				"set a removed MethodCaller",
				// MethodCaller is gone; its empty key may stay until the
				// assets are reserialized, but not a call.
				() => Replace(
					Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab"),
					"    m_targetObject: {fileID: 0}\n    m_targetComponent: \n    m_methodToInvoke: \n",
					"    m_targetObject: {fileID: 1967091340660273}\n    m_targetComponent: Button\n    m_methodToInvoke: Activate\n"),
				Restorer(Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab")),
				"Assets/Prefab/GenericButton.prefab: Button.methodToCall was removed with the typed method calls, but this asset still sets it");
			Check(
				fixture,
				failures,
				"set a Button's removed message string",
				// Button's message strings were never read; an emptied key may
				// stay until the assets are reserialized, a name may not.
				() => Replace(
					Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab"),
					"  eventToSend:\n",
					"  targetComponent: \n  methodToInvoke: OpenSandboxIAP\n  eventToSend:\n"),
				Restorer(Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab")),
				"Assets/Prefab/GenericButton.prefab: Button.methodToInvoke was removed with the typed method calls, but this asset still sets it");
			Check(
				fixture,
				failures,
				"set a removed message string on a Button subclass",
				// The removed-field rule walks the base chain: a subclass
				// component is held to Button's removed message strings too.
				() =>
				{
					var kingPigFeedButton = Script(fixture, "KingPigFeedButton.cs");
					var guid = File.ReadLines(kingPigFeedButton + ".meta")
						.First(line => line.StartsWith("guid: ", StringComparison.Ordinal))["guid: ".Length..].Trim();
					File.AppendAllText(
						Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab"),
						"--- !u!114 &500\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_GameObject: {fileID: 1967091340660273}\n"
						+ $"  m_Enabled: 1\n  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}\n  methodToInvoke: Activate\n",
						new UTF8Encoding(false));
				},
				Restorer(Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab")),
				"Assets/Prefab/GenericButton.prefab: KingPigFeedButton.methodToInvoke was removed with the typed method calls, but this asset still sets it");

			var uiEvent = Script(fixture, "UIEvent.cs");
			var eventProperty = Script(fixture, "EventProperty.cs");
			var eventSender = Script(fixture, "EventSender.cs");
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
				"EventProperty.m_eventType 1 is not a value of EventProperty+EventType",
				"\"event UI = 1\" is listed but no longer used");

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
				"event-enums string \"ui-event Play = 8\" is new",
				"\"ui-event Pause = 8\" is listed but no longer used",
				"\"ui-event Play = 2\" is listed but no longer used");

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
				"EventProperty+EventType.TimeBombExplode = 300 is out of range for byte",
				// the event enums cannot be read, so every snapshot line goes stale
				"tools/namecheck/expected/event-enums.txt: ");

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
				"event-enums string \"event TimeBombExplode = 9223372036854775808\" is new",
				"\"event TimeBombExplode = 2\" is listed but no longer used",
				"EventProperty.m_eventType 2 is not a value of EventProperty+EventType");

			Check(
				fixture,
				failures,
				"rename a serialized field without FormerlySerializedAs",
				() => Replace(
					Script(fixture, "Button.cs"),
					"private float mouseOverScale = MouseOverScale;",
					"private float mouseOverScaleRenamed = MouseOverScale;"),
				Restorer(Script(fixture, "Button.cs")),
				"Button.mouseOverScale is not a serialized field");

			// The workshop's pull chains call press actions; their old
			// callObject and methodToCall keys may only stay empty.
			var workshopScene = Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity");
			Check(
				fixture,
				failures,
				"set a PullButton's removed method name",
				() => Replace(workshopScene, "  callObject: {fileID: 0}\n  methodToCall: \n  m_action: {fileID: 360}\n", "  callObject: {fileID: 77}\n  methodToCall: ChainPulled\n  m_action: {fileID: 360}\n"),
				Restorer(workshopScene),
				"Assets/Scene/Scenes/UI/Workshop.unity: PullButton.callObject was removed with the typed method calls, but this asset still sets it",
				"Assets/Scene/Scenes/UI/Workshop.unity: PullButton.methodToCall was removed with the typed method calls, but this asset still sets it");

			CheckPressActions(fixture, failures);
			CheckRemovedCallOverrides(fixture, failures);
			CheckKeySiteListing(fixture, failures);

			var probe = Path.Combine(fixture, ProbeFolder, "SelfTestProbe.cs");
			Check(
				fixture,
				failures,
				"add SendMessage(\"X\")",
				() => File.WriteAllText(probe, "using UnityEngine;\npublic class SelfTestProbe : MonoBehaviour\n{\n\tprivate void Probe()\n\t{\n\t\tSendMessage(\"X\");\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(probe),
				"send-messages string \"X\" is new",
				"send-messages \"X\" has no receiver method anywhere");

			var prefsProbe = Path.Combine(fixture, ProbeFolder, "SelfTestPrefsProbe.cs");
			Check(
				fixture,
				failures,
				"add a PlayerPrefs key through a const",
				() => File.WriteAllText(prefsProbe, "using UnityEngine;\npublic class SelfTestPrefsProbe : MonoBehaviour\n{\n\tprivate const string Key = \"selftest_key\";\n\n\tprivate void Probe()\n\t{\n\t\tPlayerPrefs.SetString(Key, \"x\");\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(prefsProbe),
				"NameCheckProbes/SelfTestPrefsProbe.cs:8: PlayerPrefs is used directly; use InstallId or guard CheatsUtility behind InstallId.CanClearPlayerPrefs",
				"playerprefs string \"selftest_key\" is new");

			var saveProbe = Path.Combine(fixture, ProbeFolder, "SelfTestSaveProbe.cs");
			Check(
				fixture,
				failures,
				"read Application.persistentDataPath directly",
				() => File.WriteAllText(saveProbe, "using UnityEngine;\npublic class SelfTestSaveProbe : MonoBehaviour\n{\n\t// Application.persistentDataPath in a comment is not code.\n\tprivate string Probe()\n\t{\n\t\treturn UnityEngine.Application\n\t\t\t.persistentDataPath;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(saveProbe),
				"NameCheckProbes/SelfTestSaveProbe.cs: Application.persistentDataPath is used directly; use WPFPrefs.PersistentDataPath, which keeps macOS saves in the bundle identifier folder (line 8)");

			Check(
				fixture,
				failures,
				"read Application.persistentDataPath inside an #if branch",
				() => File.WriteAllText(saveProbe, "using UnityEngine;\npublic class SelfTestSaveProbe : MonoBehaviour\n{\n\tprivate string Probe()\n\t{\n#if SELFTEST_STANDALONE\n\t\treturn Application.persistentDataPath;\n#else\n\t\treturn string.Empty;\n#endif\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(saveProbe),
				"NameCheckProbes/SelfTestSaveProbe.cs: Application.persistentDataPath is used directly; use WPFPrefs.PersistentDataPath, which keeps macOS saves in the bundle identifier folder (line 7)");

			Check(
				fixture,
				failures,
				"spoof WPFPrefs in another namespace to bypass persistentDataPath check",
				() => File.WriteAllText(saveProbe, "namespace Fake.Saves { public class WPFPrefs { private string Probe() => UnityEngine.Application.persistentDataPath; } }\n", new UTF8Encoding(false)),
				() => File.Delete(saveProbe),
				"exempts the class WPFPrefs, which 2 namespaces declare",
				// so no WPFPrefs is exempt
				"WPFPrefs.cs: Application.persistentDataPath is used directly",
				"NameCheckProbes/SelfTestSaveProbe.cs: Application.persistentDataPath is used directly");

			var wpfPrefsFile = Script(fixture, "WPFPrefs.cs");
			Check(
				fixture,
				failures,
				"reject Application.persistentDataPath outside SaveRoot inside WPFPrefs",
				() => Replace(wpfPrefsFile, "return SaveRoot;", "return Application.persistentDataPath;"),
				Restorer(wpfPrefsFile),
				"WPFPrefs.cs: Application.persistentDataPath is used directly in WPFPrefs outside SaveRoot; use WPFPrefs.SaveRoot or WPFPrefs.PersistentDataPath");

			Check(
				fixture,
				failures,
				"read WPFPrefs.SaveRoot directly outside WPFPrefs/ModLoaderBootstrap",
				() => File.WriteAllText(saveProbe, "using RiseAndSwine.Saves;\nusing W = RiseAndSwine.Saves.WPFPrefs;\npublic class SelfTestSaveProbe\n{\n\tprivate string Probe()\n\t{\n\t\treturn WPFPrefs.SaveRoot + W.SaveRoot;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(saveProbe),
				"NameCheckProbes/SelfTestSaveProbe.cs: WPFPrefs.SaveRoot is used directly; use WPFPrefs.PersistentDataPath instead (line 7)");

			Check(
				fixture,
				failures,
				"bring WPFPrefs.SaveRoot into scope with using static",
				() => File.WriteAllText(saveProbe, "using static RiseAndSwine.Saves.WPFPrefs;\npublic class SelfTestSaveProbe\n{\n\tprivate string Probe() => SaveRoot;\n}\n", new UTF8Encoding(false)),
				() => File.Delete(saveProbe),
				"NameCheckProbes/SelfTestSaveProbe.cs: using static RiseAndSwine.Saves.WPFPrefs brings SaveRoot into scope; use WPFPrefs.PersistentDataPath instead (line 1)",
				"NameCheckProbes/SelfTestSaveProbe.cs: WPFPrefs.SaveRoot is used directly; use WPFPrefs.PersistentDataPath instead (line 4)");

			Check(
				fixture,
				failures,
				"call UnityEngine.PlayerPrefs through an alias inside an #if branch",
				() => File.WriteAllText(prefsProbe, "using P = UnityEngine.PlayerPrefs;\npublic class SelfTestPrefsProbe\n{\n\tprivate void Probe()\n\t{\n#if SELFTEST_PLAYERPREFS\n\t\tP.DeleteAll();\n#endif\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(prefsProbe),
				"NameCheckProbes/SelfTestPrefsProbe.cs:7: PlayerPrefs is used directly; use InstallId or guard CheatsUtility behind InstallId.CanClearPlayerPrefs");

			var cheatsFile = Script(fixture, "CheatsUtility.cs");
			Check(
				fixture,
				failures,
				"remove InstallId.CanClearPlayerPrefs guard in CheatsUtility",
				() => Replace(cheatsFile, "if (!InstallId.CanClearPlayerPrefs)", "if (false)"),
				Restorer(cheatsFile),
				"PlayerPrefs in CheatsUtility must be guarded by InstallId.CanClearPlayerPrefs");

			var testAutomationProbe = Path.Combine(fixture, "Assets/Tests/SelfTestAutomationKeyProbe.cs");
			Check(
				fixture,
				failures,
				"duplicate ModLoader SessionState key literal inside test #if branch",
				() =>
				{
					Directory.CreateDirectory(Path.GetDirectoryName(testAutomationProbe)!);
					File.WriteAllText(testAutomationProbe, "#if UNITY_EDITOR\npublic static class SelfTestAutomationKeyProbe\n{\n\tprivate const string Key = \"RiseAndSwine.ModLoader.\\u0041utomation\";\n}\n#endif\n", new UTF8Encoding(false));
				},
				() => File.Delete(testAutomationProbe),
				"Assets/Tests/SelfTestAutomationKeyProbe.cs: SessionState key literal \"RiseAndSwine.ModLoader.Automation\" is duplicated; use ModEditorAutomationSession constants/helpers instead (line 4)");

			// Player build defines: every #if branch is read, comments are not
			// code, and defines the snapshot cannot hold are problems.
			var buildProbe = Path.Combine(fixture, "Assets/Editor/SelfTestBuildProbe.cs");
			Check(
				fixture,
				failures,
				"add player builds with defines",
				() => File.WriteAllText(buildProbe, "using UnityEditor;\npublic static class SelfTestBuildProbe\n{\n\t// new BuildPlayerOptions { extraScriptingDefines = new[] { \"IN_A_COMMENT\" } } is not code.\n\tpublic static void Build(string[] defines)\n\t{\n#if SELFTEST_BRANCH\n\t\tBuildPipeline.BuildPlayer(new BuildPlayerOptions\n\t\t{\n\t\t\textraScriptingDefines = new[] { \"SELFTEST_B\", \"SELFTEST_A\" },\n\t\t\toptions = BuildOptions.Development | BuildOptions.StrictMode,\n\t\t});\n#endif\n\t\tBuildPipeline.BuildPlayer(new UnityEditor.BuildPlayerOptions { extraScriptingDefines = defines });\n\t\tvar options = new BuildPlayerOptions { options = BuildOptions.StrictMode };\n\t\toptions.extraScriptingDefines = new[] { \"SELFTEST_C\" };\n\t\tPlayerSettings.SetScriptingDefineSymbols(default, \"SELFTEST_D\");\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(buildProbe),
				"Assets/Editor/SelfTestBuildProbe.cs: the player build \"SelfTestBuildProbe DEVELOPMENT_BUILD SELFTEST_A SELFTEST_B\" is new",
				"Assets/Editor/SelfTestBuildProbe.cs: the player build \"SelfTestBuildProbe\" is new",
				"Assets/Editor/SelfTestBuildProbe.cs:14: extraScriptingDefines is not an array of string literals",
				"Assets/Editor/SelfTestBuildProbe.cs:16: extraScriptingDefines is set outside a new BuildPlayerOptions { ... } initializer",
				"Assets/Editor/SelfTestBuildProbe.cs:17: SetScriptingDefineSymbols changes the scripting defines outside a BuildPlayerOptions");
			var replayBuild = Path.Combine(fixture, "Assets/Editor/MacReplayBuild.cs");
			Check(
				fixture,
				failures,
				"change the replay player's define",
				() => Replace(replayBuild, "\"RS_PLAYER_REPLAY\"", "\"RS_SELFTEST_REPLAY\""),
				Restorer(replayBuild),
				"the player build \"MacReplayBuild RS_SELFTEST_REPLAY\" is new",
				"player-defines.txt: the player build \"MacReplayBuild RS_PLAYER_REPLAY\" is listed but no build script has it");

			var renderingProbe = Path.Combine(fixture, ProbeFolder, "SelfTestRenderingProbe.cs");
			Check(
				fixture,
				failures,
				"use Built-in pipeline camera hooks",
				() => File.WriteAllText(renderingProbe, "using UnityEngine;\nusing UnityEngine.Rendering;\npublic class SelfTestRenderingProbe : MonoBehaviour\n{\n\t// OnPreRender in a comment is not code.\n\tprivate string m_text = \"OnRenderImage in a string is not code either\";\n\n\tprivate void OnRenderImage(RenderTexture source, RenderTexture destination)\n\t{\n\t}\n\n\tprivate void Hook(Camera camera, CommandBuffer buffer)\n\t{\n\t\tcamera.AddCommandBuffer(\n\t\t\tCameraEvent\n\t\t\t\t.AfterEverything,\n\t\t\tbuffer);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(renderingProbe),
				"NameCheckProbes/SelfTestRenderingProbe.cs:8: OnRenderImage is a Built-in pipeline camera callback",
				"NameCheckProbes/SelfTestRenderingProbe.cs:14: AddCommandBuffer attaches a command buffer",
				"NameCheckProbes/SelfTestRenderingProbe.cs:16: CameraEvent.AfterEverything is a Built-in pipeline camera event");

			Check(
				fixture,
				failures,
				"stop a HUD overlay camera from clearing depth",
				() => ReplaceAfter(
					Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity"),
					"m_CameraType: 1",
					"m_ClearDepth: 1",
					"m_ClearDepth: 0"),
				Restorer(Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity")),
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
				Restorer(Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity")),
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
				Restorer(Path.Combine(fixture, "Assets/Prefab/e2dTerrainBase.prefab")),
				"Assets/Prefab/e2dTerrainBase.prefab: MeshCollider has m_CookingOptions=30 (expected 14 without UseFastMidphase; line");

			Check(
				fixture,
				failures,
				"override m_CookingOptions to 30 on a scene PrefabInstance",
				() => File.AppendAllText(
					Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity"),
					"\n--- !u!1001 &999999999\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n    - target: {fileID: 0}\n      propertyPath: m_CookingOptions\n      value: 30\n      objectReference: {fileID: 0}\n"),
				Restorer(Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity")),
				"Assets/Scene/Scenes/UI/Workshop.unity: PrefabInstance overrides m_CookingOptions=30 (expected 14 without UseFastMidphase; line");

			Check(
				fixture,
				failures,
				"query the default physics scene directly",
				() => Replace(
					Script(fixture, "TNT.cs"),
					"GamePhysics.OverlapSphere(",
					"Physics.OverlapSphere("),
				Restorer(Script(fixture, "TNT.cs")),
				$"TNT.cs:{LineOf(Script(fixture, "TNT.cs"), "GamePhysics.OverlapSphere(")}: Physics.OverlapSphere queries the default physics scene");

			Check(
				fixture,
				failures,
				"query through using static UnityEngine.Physics",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\nusing static UnityEngine.Physics;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\tprivate bool Probe()\n\t{\n\t\treturn Raycast(Vector3.zero, Vector3.up);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe),
				"NameCheckProbes/SelfTestPhysicsProbe.cs:2: using static UnityEngine.Physics");

			Check(
				fixture,
				failures,
				"query through an alias of UnityEngine.Physics",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\nusing P = UnityEngine.Physics;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\tprivate bool Probe()\n\t{\n\t\treturn P.Raycast(Vector3.zero, Vector3.up);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe),
				"NameCheckProbes/SelfTestPhysicsProbe.cs:2: the alias P names UnityEngine.Physics");

			Check(
				fixture,
				failures,
				"query Physics.defaultPhysicsScene",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\tprivate bool Probe()\n\t{\n\t\treturn Physics.defaultPhysicsScene.Raycast(Vector3.zero, Vector3.up);\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe),
				"NameCheckProbes/SelfTestPhysicsProbe.cs:6: Physics.defaultPhysicsScene is the default physics scene");

			Check(
				fixture,
				failures,
				"query Physics in an Editor-only branch",
				() => File.WriteAllText(physicsProbe, "using UnityEngine;\npublic class SelfTestPhysicsProbe : MonoBehaviour\n{\n\tprivate bool Probe()\n\t{\n#if UNITY_EDITOR && !UNITY_IOS\n\t\treturn UnityEngine.Physics.CheckSphere(Vector3.zero, 1f);\n#else\n\t\treturn false;\n#endif\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(physicsProbe),
				"NameCheckProbes/SelfTestPhysicsProbe.cs:7: Physics.CheckSphere queries the default physics scene");


			Check(
				fixture,
				failures,
				"rename a component class the level data named",
				() => Replace(
					Script(fixture, "TimeChallenge.cs"),
					"public class TimeChallenge :",
					"public class TimeChallengeRenamed :"),
				Restorer(Script(fixture, "TimeChallenge.cs")),
				"level-set-members.txt: no type TimeChallenge in the code");

			var tooltip = Script(fixture, "TooltipInfo.cs");
			Check(
				fixture,
				failures,
				"make a press action's target method private",
				() => Replace(tooltip, "public void Show(", "private void Show("),
				Restorer(tooltip),
				"TooltipInfoAction.Invoke calls TooltipInfo.Show, which is not a public or internal method");

			var contraption = Script(fixture, "ContraptionDataset.cs");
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
				"wpf-names string \"ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit/partType\" is new",
				"\"ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit@partType\" is listed but no longer used",
				"the XML name \"partType\" comes from a C# name; give it explicitly with [XmlElement(\"partType\")]");

			Check(
				fixture,
				failures,
				"change the XML name of the contraption part list",
				() => Replace(contraption, "[XmlArray(\"ContraptionDatasetList\")]", "[XmlArray(\"Parts\")]"),
				Restorer(contraption),
				"wpf-names string \"ContraptionDataset/Parts\" is new",
				// every element under the list moves with it
				"wpf-names string \"ContraptionDataset/Parts/",
				"\"ContraptionDataset/ContraptionDatasetList");

			// The list's XML name is explicit, so the C# property can be renamed.
			CheckClean(
				fixture,
				failures,
				"rename the public list property XmlSerializer writes",
				() => Replace(contraption, "public List<ContraptionDatasetUnit> ContraptionDatasetList", "public List<ContraptionDatasetUnit> Parts"),
				Restorer(contraption));

			Check(
				fixture,
				failures,
				"drop the XML name of the contraption part list",
				() => Replace(contraption, "[XmlArray(\"ContraptionDatasetList\")]", "[XmlArray]"),
				Restorer(contraption),
				"the XML name \"ContraptionDatasetList\" comes from a C# name; give it explicitly with [XmlArray(\"ContraptionDatasetList\")]");

			// The item name equals the class name, so dropping it changes no path;
			// only the explicit-name rule sees it.
			Check(
				fixture,
				failures,
				"drop the [XmlArrayItem] name of the contraption parts",
				() => Replace(contraption, "\t\t[XmlArrayItem(\"ContraptionDatasetUnit\")]\n", ""),
				Restorer(contraption),
				"the XML name \"ContraptionDatasetUnit\" comes from a C# name; give it explicitly with [XmlArrayItem(\"ContraptionDatasetUnit\")]");

			Check(
				fixture,
				failures,
				"put an XML name on a field XmlSerializer skips",
				() => Replace(contraption, "\t\tprotected List<ContraptionDatasetUnit> m_contraptionDataSet", "\t\t[XmlArray(\"Parts\")]\n\t\tprotected List<ContraptionDatasetUnit> m_contraptionDataSet"),
				Restorer(contraption),
				"XmlSerializer ignores [XmlArray] on a member that is not a public instance member");

			Check(
				fixture,
				failures,
				"drop the XML root name of the contraption",
				() => Replace(contraption, "[XmlRoot(\"ContraptionDataset\")]", "[XmlRoot]"),
				Restorer(contraption),
				"the XML name \"ContraptionDataset\" comes from a C# name; give it explicitly with [XmlRoot(\"ContraptionDataset\")]");

			var lootCrateSlot = Script(fixture, "LootCrateSlot.cs");
			var slotKeys = Script(fixture, "ProgressKeys.cs");
			Check(
				fixture,
				failures,
				"change a save key a helper method builds from a key family",
				() => Replace(slotKeys, "string.Format(\"LootCrateSlot_{0}\", index)", "string.Format(\"LootCrateSlot{0}\", index)"),
				Restorer(slotKeys),
				"gameprogress string \"LootCrateSlot{}\" is new",
				"gameprogress.txt: \"LootCrateSlot_{}\" is listed but no longer used",
				// the slot's value and timer id are under the same key
				"gameprogress string \"LootCrateSlot{} = ",
				"gameprogress.txt: \"LootCrateSlot_{} = ",
				"gameprogress string \"LootCrateSlot{} split ','\" is new",
				"gameprogress.txt: \"LootCrateSlot_{} split ','\" is listed but no longer used",
				"gameprogress string \"timer LootCrateSlot{}\" is new",
				"gameprogress.txt: \"timer LootCrateSlot_{}\" is listed but no longer used");

			// RaceLevelButton builds the key from `this.m_raceLevelSelector.FindLevelFile(...)`
			// before the `this.` pass and from `m_raceLevelSelector.FindLevelFile(...)` after it.
			var raceLevelSelector = Script(fixture, "RaceLevelSelector.cs");
			Check(
				fixture,
				failures,
				"change a save key a helper method on a field builds",
				() => Replace(raceLevelSelector, "return \"UndefinedRaceLevelFile\";", "return \"UndefinedLevelFile\";"),
				Restorer(raceLevelSelector),
				"gameprogress string \"UndefinedLevelFile_stars\" is new",
				"gameprogress.txt: \"UndefinedRaceLevelFile_stars\" is listed but no longer used");

			var basePart = Script(fixture, "BasePart.cs");
			Check(
				fixture,
				failures,
				"insert a LegacyPartType member",
				() => Replace(basePart, "\t\tBalloon = 1,\n", "\t\tBalloon = 1,\n\t\tInserted = 50,\n"),
				Restorer(basePart),
				"part-types string \"Inserted = 50\" is new",
				"gameprogress string \"enum LegacyPartType: Inserted\" is new",
				// a new part integer needs a row in the frozen table
				"LegacyPartType.Inserted has no row in LegacyPartIds");
			Check(
				fixture,
				failures,
				"renumber a LegacyPartType member",
				() => Replace(basePart, "\t\tBalloons2 = 2,\n", "\t\tBalloons2 = 50,\n"),
				Restorer(basePart),
				"part-types string \"Balloons2 = 50\" is new",
				"part-types.txt: \"Balloons2 = 2\" is listed but no longer used",
				"LegacyPartIds row 2 Balloons2: LegacyPartType.Balloons2 is 50");

			var legacyPartIds = Script(fixture, "LegacyPartIds.cs");
			Check(
				fixture,
				failures,
				"change the ID of a LegacyPartIds row",
				() => Replace(legacyPartIds, "\"rs:balloons_2\"", "\"rs:balloons_two\""),
				Restorer(legacyPartIds),
				"LegacyPartIds row \"2 Balloons2 rs:balloons_two\" is not in tools/namecheck/expected/legacy-part-ids.txt",
				"legacy-part-ids.txt: \"2 Balloons2 rs:balloons_2\" is not a row of LegacyPartIds");
			Check(
				fixture,
				failures,
				"give two LegacyPartIds rows the same ID",
				() => Replace(legacyPartIds, "\"rs:balloons_2\"", "\"rs:balloon\""),
				Restorer(legacyPartIds),
				"LegacyPartIds has 2 rows with the ID rs:balloon",
				"LegacyPartIds row \"2 Balloons2 rs:balloon\" is not in",
				"legacy-part-ids.txt: \"2 Balloons2 rs:balloons_2\" is not a row of LegacyPartIds");
			Check(
				fixture,
				failures,
				"delete a LegacyPartIds row",
				() => Replace(legacyPartIds, "new Row(2, \"Balloons2\", \"rs:balloons_2\"),\n", ""),
				Restorer(legacyPartIds),
				"LegacyPartType.Balloons2 has no row in LegacyPartIds",
				"legacy-part-ids.txt: \"2 Balloons2 rs:balloons_2\" is not a row of LegacyPartIds");
			Check(
				fixture,
				failures,
				"write a LegacyPartIds ID that is not a resource ID",
				() => Replace(legacyPartIds, "\"rs:fan\"", "\"rs:Fan\""),
				Restorer(legacyPartIds),
				"LegacyPartIds row 4 Fan: \"rs:Fan\" is not a valid ID",
				"LegacyPartIds row \"4 Fan rs:Fan\" is not in",
				"legacy-part-ids.txt: \"4 Fan rs:fan\" is not a row of LegacyPartIds");
			Check(
				fixture,
				failures,
				"give LegacyPartType.MAX a LegacyPartIds row",
				() => Replace(legacyPartIds, "new Row(48, \"TimeBomb\", \"rs:time_bomb\"),\n", "new Row(48, \"TimeBomb\", \"rs:time_bomb\"),\nnew Row(49, \"MAX\", \"rs:max\"),\n"),
				Restorer(legacyPartIds),
				"LegacyPartType.MAX is not a part and has no row",
				"LegacyPartIds row \"49 MAX rs:max\" is not in");
			Check(
				fixture,
				failures,
				"compute a LegacyPartIds row",
				() => Replace(legacyPartIds, "new Row(4, \"Fan\", \"rs:fan\")", "new Row(4, nameof(LegacyPartType.Fan), \"rs:fan\")"),
				Restorer(legacyPartIds),
				"a LegacyPartIds row must be written as literals");
			Check(
				fixture,
				failures,
				"write the LegacyPartIds table outside its initializer",
				() => Replace(legacyPartIds, "\t\tstatic LegacyPartIds()\n\t\t{\n", "\t\tstatic LegacyPartIds()\n\t\t{\n\t\t\ts_rows[0] = default;\n"),
				Restorer(legacyPartIds),
				"LegacyPartIds.s_rows is written here");
			CheckLegacyPartIdsAgainstBase(fixture, failures, basePart, legacyPartIds);

			// The frozen level and episode tables (the level and episode
			// definitions note, I3 D1).
			var legacyLevelIds = Script(fixture, "LegacyLevelIds.cs");
			var legacyEpisodeIds = Script(fixture, "LegacyEpisodeIds.cs");
			Check(
				fixture,
				failures,
				"change the ID of a LegacyLevelIds row",
				() => Replace(legacyLevelIds, "\"rs:episode_1/level_05\"", "\"rs:episode_1/level_five\""),
				Restorer(legacyLevelIds),
				"LegacyLevelIds row \"rs:episode_1/level_five\tLevel_05\t\t1\" is not in tools/namecheck/expected/legacy-level-ids.txt",
				"legacy-level-ids.txt: \"rs:episode_1/level_05\tLevel_05\t\t1\" is not a row of LegacyLevelIds");
			Check(
				fixture,
				failures,
				"put a LegacyLevelIds level under no episode",
				() => Replace(legacyLevelIds, "\"rs:episode_1/level_05\"", "\"rs:episode_9/level_05\""),
				Restorer(legacyLevelIds),
				"the level ID is not under an episode ID of LegacyEpisodeIds",
				"LegacyLevelIds row \"rs:episode_9/level_05\tLevel_05\t\t1\" is not in",
				"legacy-level-ids.txt: \"rs:episode_1/level_05\tLevel_05\t\t1\" is not a row of LegacyLevelIds");
			Check(
				fixture,
				failures,
				"give two LegacyEpisodeIds rows the same index",
				() => Replace(legacyEpisodeIds, "new Row(\"rs:episode_3\", \"Episode3LevelSelection\", 1),", "new Row(\"rs:episode_3\", \"Episode3LevelSelection\", 0),"),
				Restorer(legacyEpisodeIds),
				"LegacyEpisodeIds has 2 rows with the index 0",
				"LegacyEpisodeIds row \"rs:episode_3\tEpisode3LevelSelection\t0\" is not in",
				"legacy-episode-ids.txt: \"rs:episode_3\tEpisode3LevelSelection\t1\" is not a row of LegacyEpisodeIds");
			Check(
				fixture,
				failures,
				"compute a LegacyLevelIds row",
				() => Replace(legacyLevelIds, "new Row(\"rs:episode_1/level_05\", \"Level_05\", \"\", 1)", "new Row(\"rs:episode_1/level_05\", \"Level_05\", string.Empty, 1)"),
				Restorer(legacyLevelIds),
				"a LegacyLevelIds row must be written as 4 literals");
			var gameManager = Script(fixture, "GameManager.cs");
			// LoadLevel moved to the split file with the H3g partial split, so
			// its call of the index's writer is there now.
			var gameManagerLevelFlow = Script(fixture, "GameManager.LevelFlow.cs");
			Check(
				fixture,
				failures,
				"write GameManager's current level outside its writers",
				() => Replace(gameManagerLevelFlow, "\t\t\tSetCurrentLevelIndex(index);\n", "\t\t\tm_currentLevel = index;\n"),
				Restorer(gameManagerLevelFlow),
				"GameManager.m_currentLevel is written here; only GameManager.SetCurrentLevelIndex writes it",
				// The entry point no longer calls the index's writer.
				"current-level-writers.txt: GameManager.LoadLevel(int)\tSetCurrentLevelName is not listed",
				"\"LoadLevel(int)\tSetCurrentLevelIndex, SetCurrentLevelName\" is listed but GameManager no longer calls those writers so");
			Check(
				fixture,
				failures,
				"make a sandbox entry point write the current level's index",
				() => Replace(gameManager, "\t\t\tSetCurrentSandboxIdentifier(sandboxIdentifier);\n", "\t\t\tSetCurrentSandboxIdentifier(sandboxIdentifier);\n\t\t\tSetCurrentLevelIndex(0);\n"),
				Restorer(gameManager),
				"current-level-writers.txt: GameManager.LoadSandboxLevel(string, int)",
				"is listed but GameManager no longer calls those writers so");
			var starLevel = Path.Combine(fixture, LevelDefinitionData.Folder, "episode_1/level_33.asset");
			Check(
				fixture,
				failures,
				"change the stars a star level needs in its definition asset",
				() => Replace(starLevel, "m_starsToUnlock: 12", "m_starsToUnlock: 11"),
				Restorer(starLevel),
				"level-definitions.txt: \"level rs:episode_1/level_33\tcontent=Assets/Resources/levels/episode_1_cave/level_33_loader.prefab\tbundle=\tstarsToUnlock=11",
				"is listed but no definition asset says so");
			// A save key built from a field that a private setter writes takes
			// the setter's arguments (SaveKeys.SetterArguments).
			var sandboxSelector = Script(fixture, "SandboxSelector.cs");
			Check(
				fixture,
				failures,
				"change a save key a field gets through a private setter",
				() => Replace(sandboxSelector, "UndefinedLevelFile = \"UndefinedSandboxFile\";", "UndefinedLevelFile = \"UndefinedSandboxLevelFile\";"),
				Restorer(sandboxSelector),
				"UndefinedSandboxLevelFile_stars\" is new",
				"\"UndefinedSandboxFile_completed\" is listed but no longer used",
				"UndefinedSandboxLevelFile",
				"UndefinedSandboxFile");
			Check(
				fixture,
				failures,
				"make a LegacyPartIds row outside the table",
				() => Replace(legacyPartIds, "\t\tstatic LegacyPartIds()\n\t\t{\n", "\t\tstatic LegacyPartIds()\n\t\t{\n\t\t\ts_byInteger.Add(49, new Row(49, \"MAX\", \"rs:max\"));\n"),
				Restorer(legacyPartIds),
				"LegacyPartIds.cs:", "a LegacyPartIds.Row is made outside LegacyPartIds.s_rows");
			var partIds = Script(fixture, "PartIds.cs");
			Check(
				fixture,
				failures,
				"make a LegacyPartIds row in another file",
				() => Replace(partIds, "public static class PartIds\n{\n", "public static class PartIds\n{\n\tpublic static readonly LegacyPartIds.Row Extra = new LegacyPartIds.Row(49, \"MAX\", \"rs:max\");\n"),
				Restorer(partIds),
				"PartIds.cs:", "a LegacyPartIds.Row is made outside LegacyPartIds.s_rows");

			// The boundary files of known-part-type-uses.txt are pinned by path
			// and by their one top-level type.
			var partIdsNamespace = NamespacePrefix(partIds).TrimEnd('.');
			var boundaryProbe = Path.Combine(fixture, ProbeFolder, "SelfTestBoundaryProbe.cs");
			Check(
				fixture,
				failures,
				"declare a PartIds class in another namespace and file",
				() => File.WriteAllText(boundaryProbe, (partIdsNamespace.Length == 0 ? "" : $"using {partIdsNamespace};\n") +
					"namespace Elsewhere\n{\n\tinternal static class PartIds\n\t{\n\t}\n\tinternal static class Laundered\n\t{\n\t\tprivate static bool IsBalloon(LegacyPartType type) => type == LegacyPartType.Balloon;\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(boundaryProbe),
				"SelfTestBoundaryProbe.cs:", "references LegacyPartType outside its boundary (2 in the file)");
			Check(
				fixture,
				failures,
				"add a second top-level type to a boundary file",
				() => File.AppendAllText(partIds, InNamespace(partIdsNamespace,
					"internal static class Laundered\n{\n\tprivate static bool IsBalloon(LegacyPartType type) => type == LegacyPartType.Balloon;\n}\n")),
				Restorer(partIds),
				"a LegacyPartType boundary file must declare " + (partIdsNamespace.Length == 0 ? "" : partIdsNamespace + ".") + "PartIds and no other top-level type",
				"/PartIds.cs:");
			if (partIdsNamespace.Length > 0)
			{
				Check(
					fixture,
					failures,
					"move a boundary type to another namespace",
					() => Replace(partIds, "namespace " + partIdsNamespace + "\n", "namespace SelfTest.Elsewhere\n"),
					Restorer(partIds),
					"a LegacyPartType boundary file must declare " + partIdsNamespace + ".PartIds and no other top-level type, but declares SelfTest.Elsewhere.PartIds",
					"/PartIds.cs:");
			}
			CheckClean(
				fixture,
				failures,
				"nest a type that names LegacyPartType in a boundary type",
				() => Replace(partIds, "public static class PartIds\n{\n", "public static class PartIds\n{\n\tprivate static class Nested\n\t{\n\t\tprivate static readonly LegacyPartType s_type;\n\t}\n"),
				Restorer(partIds));

			var lootCrateType = Script(fixture, "LootCrateType.cs");
			var crateNames = Script(fixture, "LootCrateSaveNames.cs");
			Check(
				fixture,
				failures,
				"rename an enum member a save name table maps: the save does not change",
				() =>
				{
					Replace(lootCrateType, "\tWood,\n", "\tWooden,\n");
					Replace(crateNames, "LootCrateType.Wood =>", "LootCrateType.Wooden =>");
				},
				Restorer(lootCrateType, crateNames),
				// only its numbers, frozen by name for the app config
				"frozen-enums string \"loot-crate-type Wooden = 0\" is new",
				"frozen-enums.txt: \"loot-crate-type Wood = 0\" is listed but no longer used");
			Check(
				fixture,
				failures,
				"rename an enum member without its save name table arm",
				() => Replace(lootCrateType, "\tWood,\n", "\tWooden,\n"),
				Restorer(lootCrateType),
				"LootCrateSaveNames.Of: `LootCrateType.Wood` must be one member of LootCrateType",
				"LootCrateSaveNames.Of has no arm for LootCrateType.Wooden",
				"save-enum-names.txt: \"LootCrateSaveNames 0 = Wood\" is listed but no longer used",
				"frozen-enums string \"loot-crate-type Wooden = 0\" is new",
				"frozen-enums.txt: \"loot-crate-type Wood = 0\" is listed but no longer used");
			Check(
				fixture,
				failures,
				"change a save name table's text",
				() => Replace(crateNames, "LootCrateType.Wood => \"Wood\"", "LootCrateType.Wood => \"Wooden\""),
				Restorer(crateNames),
				"save-enum-names string \"LootCrateSaveNames 0 = Wooden\" is new",
				"save-enum-names.txt: \"LootCrateSaveNames 0 = Wood\" is listed but no longer used");
			Check(
				fixture,
				failures,
				"give two members of a save name table the same text",
				() => Replace(crateNames, "LootCrateType.Metal => \"Metal\"", "LootCrateType.Metal => \"wood\""),
				Restorer(crateNames),
				"LootCrateSaveNames.Of: \"wood\" for Metal is also the text of Wood, ignoring case",
				"save-enum-names string \"LootCrateSaveNames 1 = wood\" is new",
				"save-enum-names.txt: \"LootCrateSaveNames 1 = Metal\" is listed but no longer used");
			Check(
				fixture,
				failures,
				"make a SaveName outside a name table's Of",
				() => Replace(crateNames, "SaveName.Parse<LootCrateType>(text, Of)", "SaveName.Parse<LootCrateType>(text, value => new SaveName(value.ToString()))"),
				Restorer(crateNames),
				"`new SaveName(value.ToString())` makes a SaveName outside a name table's Of");
			// LegacyPartIds.SaveName may make a part's SaveName (I2-5d), and
			// nothing else in the table may.
			Check(
				fixture,
				failures,
				"make a SaveName in LegacyPartIds outside its SaveName methods",
				() => Replace(legacyPartIds, "\t\tpublic static SaveName SaveName(LegacyPartType type)\n",
					"\t\tprivate static SaveName Laundered() => new SaveName(\"part\");\n\n\t\tpublic static SaveName SaveName(LegacyPartType type)\n"),
				Restorer(legacyPartIds),
				"`new SaveName(\"part\")` makes a SaveName outside a name table's Of or LegacyPartIds.SaveName");
			// Another overload of the same name is not a part's save name: it
			// may not make a SaveName, and its calls are not {LegacyPartType}.
			Check(
				fixture,
				failures,
				"add a LegacyPartIds.SaveName overload that takes text",
				() => Replace(legacyPartIds, "\t\tpublic static SaveName SaveName(LegacyPartType type)\n",
					"\t\tinternal static SaveName SaveName(string text) => new SaveName(text);\n\n\t\tpublic static SaveName SaveName(LegacyPartType type)\n"),
				Restorer(legacyPartIds),
				"`new SaveName(text)` makes a SaveName outside a name table's Of or LegacyPartIds.SaveName");
			// A part key's call sites pass LegacyPartIds.SaveName, which the
			// snapshot follows as {LegacyPartType}: changing a part family's
			// text changes the family's own pattern and every call site's.
			var partKeyFamilies = Script(fixture, "ProgressKeys.cs");
			Check(
				fixture,
				failures,
				"change the text of a part key family",
				() => Replace(partKeyFamilies, "=> \"part_\" + part;", "=> \"parts_\" + part;"),
				Restorer(partKeyFamilies),
				"gameprogress string \"parts_{SaveName}\" is new",
				"gameprogress string \"parts_{LegacyPartType}\" is new",
				"gameprogress.txt: \"part_{SaveName}\" is listed but no longer used",
				"gameprogress.txt: \"part_{LegacyPartType}\" is listed but no longer used");
			var stateNamesTable = Script(fixture, "LootCrateSlotStateSaveNames.cs");
			Check(
				fixture,
				failures,
				"make an empty SaveName with default",
				() => Replace(stateNamesTable, "savedState == Of(state).ToString()", "savedState == default(SaveName).ToString() || savedState == ((SaveName)default).ToString()"),
				Restorer(stateNamesTable),
				"`default(SaveName)` makes a SaveName outside a name table's Of",
				"`default` makes a SaveName outside a name table's Of");
			Check(
				fixture,
				failures,
				"give a save name table's enum another underlying type",
				() => Replace(basePart, "public enum PartTier\n", "public enum PartTier : byte\n"),
				Restorer(basePart),
				"PartTierSaveNames.Of must be `public static SaveName Of(<int enum> value)`",
				"save-enum-names.txt: \"PartTierSaveNames ");
			var tierNames = Script(fixture, "PartTierSaveNames.cs");
			Check(
				fixture,
				failures,
				"leave a member out of a save name table",
				() => Replace(tierNames, "\t\t\tBasePart.PartTier.Epic => \"Epic\",\n", ""),
				Restorer(tierNames),
				"PartTierSaveNames.Of has no arm for PartTier.Epic",
				"save-enum-names.txt: \"PartTierSaveNames 3 = Epic\" is listed but no longer used");
			Check(
				fixture,
				failures,
				"name an undefined value in a save name table",
				() => Replace(tierNames, "_ => ((int)tier).ToString(),", "_ => tier.ToString(),"),
				Restorer(tierNames),
				"PartTierSaveNames.Of: the last arm must be `_ => ((int)tier).ToString()`");

			var gameProgress = Script(fixture, "GameProgress.cs");
			Check(
				fixture,
				failures,
				"build a part key outside its family",
				() => Replace(gameProgress, "ProgressKeys.SandboxPartsUnlocked(LegacyPartIds.SaveName(part))", "\"part_unlock_\" + LegacyPartIds.SaveName(part)"),
				Restorer(gameProgress),
				"gameprogress string \"part_unlock_{LegacyPartType}\" is new",
				"gameprogress.txt: \"part_unlocked_{LegacyPartType}\" is listed but no longer used");

			// PartBox builds its tutorial key in a property getter.
			var partBox = Script(fixture, "PartBox.cs");
			Check(
				fixture,
				failures,
				"change the prefix of a save key a property getter builds",
				() => Replace(partBox, "ProgressKeys.PartTutorialShown(LegacyPartIds.SaveName(partType))", "\"IsPartTutorialSeen_\" + LegacyPartIds.SaveName(partType)"),
				Restorer(partBox),
				"gameprogress string \"IsPartTutorialSeen_{LegacyPartType}\" is new",
				"gameprogress.txt: \"IsPartTutorialShown_{LegacyPartType}\" is listed but no longer used");

			Check(
				fixture,
				failures,
				"renumber a BasePart.PartTier member",
				() => Replace(basePart, "\t\t\tEpic,\n\t\t\tLegendary\n", "\t\t\tEpic,\n\t\t\tLegendary = 7\n"),
				Restorer(basePart),
				"frozen-enums string \"part-tier Legendary = 7\" is new",
				"frozen-enums.txt: \"part-tier Legendary = 4\" is listed but no longer used",
				// the save writes the table's text, keyed by number
				"save-enum-names string \"PartTierSaveNames 7 = Legendary\" is new",
				"save-enum-names.txt: \"PartTierSaveNames 4 = Legendary\" is listed but no longer used");

			var blueprint = Path.Combine(fixture, FixtureBlueprint);
			Check(
				fixture,
				failures,
				"store 49 (LegacyPartType.MAX) as a blueprint part",
				() => Replace(blueprint, "partType=\"16\"", "partType=\"49\""),
				Restorer(blueprint),
				"c1.bytes:4: ", "partType=\"49\" is not a part");
			Check(
				fixture,
				failures,
				"drop a blueprint part's partType",
				() => Replace(blueprint, " partType=\"16\"", ""),
				Restorer(blueprint),
				"c1.bytes:4: ", "a ContraptionDatasetUnit has no partType");

			Check(
				fixture,
				failures,
				"ship no contraption blueprint",
				() => File.Delete(blueprint),
				Restorer(blueprint),
				"Assets: no contraption blueprint");

			var partTypeProbe = Path.Combine(fixture, ProbeFolder, "SelfTestPartTypeProbe.cs");
			Check(
				fixture,
				failures,
				"name LegacyPartType in a new file, also through an alias",
				() => File.WriteAllText(partTypeProbe, InNamespace(NamespacePrefix(basePart).TrimEnd('.'),
					"using Kind = LegacyPartType;\npublic class SelfTestPartTypeProbe\n{\n\tprivate LegacyPartType m_type;\n\tprivate bool IsPig() => m_type == Kind.Pig;\n}\n"), new UTF8Encoding(false)),
				() => File.Delete(partTypeProbe),
				"SelfTestPartTypeProbe.cs:", "references LegacyPartType outside its boundary (3 in the file); only the files tools/namecheck/known-part-type-uses.txt lists may");
			Check(
				fixture,
				failures,
				"name LegacyPartType only in Editor code and in nameof",
				() => File.WriteAllText(partTypeProbe, InNamespace(NamespacePrefix(basePart).TrimEnd('.'),
					"public class SelfTestPartTypeProbe\n{\n#if UNITY_EDITOR\n\tprivate LegacyPartType m_type;\n#endif\n\tprivate string m_name = nameof(LegacyPartType);\n}\n"), new UTF8Encoding(false)),
				() => File.Delete(partTypeProbe),
				"SelfTestPartTypeProbe.cs:", "references LegacyPartType outside its boundary (2 in the file)");
			// Neither file spells the name, so the quick test for it in the
			// file's text must not skip them.
			Check(
				fixture,
				failures,
				"name LegacyPartType through Unicode escapes and a character reference",
				() => File.WriteAllText(partTypeProbe, InNamespace(NamespacePrefix(basePart).TrimEnd('.'),
					"/// <summary>Takes a <see cref=\"Legacy&#80;artType\"/>.</summary>\npublic class SelfTestPartTypeProbe\n{\n\tprivate Legacy\\u0050artType m_type;\n\tprivate Legacy\\U00000050artType m_other;\n}\n"), new UTF8Encoding(false)),
				() => File.Delete(partTypeProbe),
				"SelfTestPartTypeProbe.cs:", "references LegacyPartType outside its boundary (3 in the file)");
			Check(
				fixture,
				failures,
				"name LegacyPartType in documentation crefs",
				() => File.WriteAllText(partTypeProbe, InNamespace(NamespacePrefix(basePart).TrimEnd('.'),
					"/// <summary>Takes a <see cref=\"LegacyPartType\"/> and a <see cref=\"LegacyPartType.Pig\"/>.</summary>\npublic class SelfTestPartTypeProbe\n{\n}\n"), new UTF8Encoding(false)),
				() => File.Delete(partTypeProbe),
				"SelfTestPartTypeProbe.cs:", "references LegacyPartType outside its boundary (2 in the file)");
			CheckClean(
				fixture,
				failures,
				"name other types PartType and LegacyPartType",
				() => File.WriteAllText(partTypeProbe, "public class SelfTestPartTypeProbe\n{\n\tpublic enum PartType { Pig }\n\tpublic enum LegacyPartType { Pig }\n"
					+ "\tprivate PartType m_type = PartType.Pig;\n\tprivate LegacyPartType m_other = LegacyPartType.Pig;\n}\n", new UTF8Encoding(false)),
				() => File.Delete(partTypeProbe));
			int gameProgressUses = ListedPartTypeUses(fixture, gameProgress);
			Check(
				fixture,
				failures,
				"remove a use of LegacyPartType without shrinking the list",
				() => Replace(gameProgress, "public static int GetSandboxPartCount(LegacyPartType part)", "public static int GetSandboxPartCount(int part)"),
				Restorer(gameProgress),
				"known-part-type-uses.txt: Assets/Scripts/", $"GameProgress.cs {gameProgressUses} → {gameProgressUses - 1}; update the list");
			CheckPartTypeUsesAgainstBase(fixture, failures, partTypeProbe, NamespacePrefix(basePart).TrimEnd('.'));
			CheckModdingApi(fixture, failures);
			CheckThirdPartyFilesAgainstBase(fixture, failures);

			var progressKeys = Script(fixture, "ProgressKeys.cs");
			Check(
				fixture,
				failures,
				"change a save key string.Concat builds",
				() => Replace(progressKeys, "\"star_effect_ep_\",", "\"star_effect_episode_\","),
				Restorer(progressKeys),
				"gameprogress string \"star_effect_episode_{}_row_{}\" is new",
				"gameprogress.txt: \"star_effect_ep_{}_row_{}\" is listed but no longer used");

			var compactEpisodeSelector = Script(fixture, "CompactEpisodeSelector.cs");
			var settingsKeys = Script(fixture, "SettingsKeys.cs");
			Check(
				fixture,
				failures,
				"change a save key another class reads from a catalogue",
				() => Replace(settingsKeys, "CurrentEpisode = \"CurrentEpisode\"", "CurrentEpisode = \"CurrentEpisodeName\""),
				Restorer(settingsKeys),
				"usersettings string \"CurrentEpisodeName\" is new",
				"usersettings.txt: \"CurrentEpisode\" is listed but no longer used");

			var graphicsOptions = Script(fixture, "GraphicsOptions.cs");
			Check(
				fixture,
				failures,
				"change a save key passed to a constructor",
				() => Replace(graphicsOptions, "new Option<int>(SettingsKeys.GfxMsaa", "new Option<int>(\"rs_msaa\""),
				Restorer(graphicsOptions),
				"usersettings string \"rs_msaa\" is new");

			Check(
				fixture,
				failures,
				"change the text of a catalogue's key",
				() => Replace(settingsKeys, "GfxMsaa = \"rs_gfx_msaa\"", "GfxMsaa = \"rs_msaa\""),
				Restorer(settingsKeys),
				"usersettings string \"rs_msaa\" is new",
				"usersettings.txt: \"rs_gfx_msaa\" is listed but no longer used");

			var stateNames = Script(fixture, "LootCrateSlotStateSaveNames.cs");
			CheckClean(
				fixture,
				failures,
				"rename an enum member a saved value stores, with its save name table arm",
				() =>
				{
					Replace(lootCrateSlot, "\t\tLocked,\n", "\t\tClosed,\n");
					Replace(lootCrateSlot, "State.Locked", "State.Closed");
					Replace(Script(fixture, "LootCrateSlots.cs"), "LootCrateSlot.State.Locked", "LootCrateSlot.State.Closed");
					Replace(stateNames, "LootCrateSlot.State.Locked =>", "LootCrateSlot.State.Closed =>");
				},
				Restorer(lootCrateSlot, Script(fixture, "LootCrateSlots.cs"), stateNames));

			var slotValues = Script(fixture, "LootCrateSlotValues.cs");
			Check(
				fixture,
				failures,
				"change the shape of a saved value",
				() => Replace(slotValues, "string.Format(\"{0},{1},{2}\"", "string.Format(\"{0};{1};{2}\""),
				Restorer(slotValues),
				"gameprogress string \"LootCrateSlot_{} = {LootCrateSlotStateSaveNames};{LootCrateSaveNames};new\" is new",
				"gameprogress.txt: \"LootCrateSlot_{} = {LootCrateSlotStateSaveNames},{LootCrateSaveNames},new\" is listed but no longer used",
				"gameprogress string \"slot value {SaveName};{SaveName};new\" is new",
				"gameprogress.txt: \"slot value {SaveName},{SaveName},new\" is listed but no longer used");
			Check(
				fixture,
				failures,
				"change a constant of the slot value catalogue",
				() => Replace(slotValues, "NewMarker = \"new\"", "NewMarker = \"fresh\""),
				Restorer(slotValues),
				"gameprogress string \"slot value fresh\" is new",
				"gameprogress.txt: \"slot value new\" is listed but no longer used",
				"gameprogress string \"slot value {SaveName},{SaveName},fresh\" is new",
				"gameprogress.txt: \"slot value {SaveName},{SaveName},new\" is listed but no longer used",
				"gameprogress string \"LootCrateSlot_{} = {LootCrateSlotStateSaveNames},{LootCrateSaveNames},fresh\" is new",
				"gameprogress.txt: \"LootCrateSlot_{} = {LootCrateSlotStateSaveNames},{LootCrateSaveNames},new\" is listed but no longer used");

			var timerIds = Script(fixture, "ProgressTimerIds.cs");
			Check(
				fixture,
				failures,
				"change a timer id TimeManager saves",
				() => Replace(timerIds, "\"daily_challenge_timer\"", "\"daily_timer\""),
				Restorer(timerIds),
				"gameprogress string \"timer daily_timer\" is new",
				"gameprogress.txt: \"timer daily_challenge_timer\" is listed but no longer used");

			Check(
				fixture,
				failures,
				"change the read side of a saved value",
				() => Replace(lootCrateSlot, "\t\t\t','\n", "\t\t\t';'\n"),
				Restorer(lootCrateSlot),
				"gameprogress string \"LootCrateSlot_{} split ';'\" is new");

			Check(
				fixture,
				failures,
				"change the part a key family adds to a timer's key",
				() => Replace(progressKeys, "timerId, \"date\")", "timerId, \"expiry\")"),
				Restorer(progressKeys),
				"gameprogress string \"{}_expiry\" is new",
				"gameprogress.txt: \"{}_date\" is listed but no longer used");

			Check(
				fixture,
				failures,
				"assign a static key field from a fully qualified helper",
				() =>
				{
					Replace(compactEpisodeSelector, "\tprivate bool m_focusIsReset;\n",
						"\tprivate bool m_focusIsReset;\n\n" +
						"\tpublic static string SandboxEpisodeKey = SettingsKeys.CurrentSandboxEpisodeIndex;\n\n" +
						"\tstatic CompactEpisodeSelector()\n\t{\n\t\tSandboxEpisodeKey = global::" + NamespacePrefix(compactEpisodeSelector) +
						"CompactEpisodeSelector.GetSandboxEpisodeKey();\n\t}\n\n" +
						"\tprivate static string GetSandboxEpisodeKey()\n\t{\n\t\treturn \"CurrentSandboxSelection\";\n\t}\n");
					Replace(Script(fixture, "CompactEpisodeTarget.cs"), "SettingsKeys.CurrentSandboxEpisodeIndex", "CompactEpisodeSelector.SandboxEpisodeKey");
				},
				Restorer(compactEpisodeSelector, Script(fixture, "CompactEpisodeTarget.cs")),
				"usersettings string \"CurrentSandboxSelection\" is new",
				// a mutable static with no reset, and a static constructor in a type
				// whose statics are reset (StaticStateChecks)
				"CompactEpisodeSelector.SandboxEpisodeKey is mutable static state",
				"CompactEpisodeSelector has a reset");

			Check(
				fixture,
				failures,
				// `: this(...)` and a derived class's `: base(...)` bind the same
				// way; a new type here would also trip the global-type ratchet.
				"pass a save key to another constructor",
				() => Replace(graphicsOptions, "\t\tpublic Option([SaveKey] string key, T defaultValue)\n",
					"\t\tpublic Option(T defaultValue) : this(\"rs_review_base_msaa\", defaultValue)\n\t\t{\n\t\t}\n\n\t\tpublic Option([SaveKey] string key, T defaultValue)\n"),
				Restorer(graphicsOptions),
				"usersettings string \"rs_review_base_msaa\" is new");

			Check(
				fixture,
				failures,
				"format the numbers of a save key",
				() => Replace(progressKeys, "string.Concat(new object[] { \"star_effect_ep_\", episodeIndex, \"_row_\", row })",
					"$\"star_effect_ep_{episodeIndex:D4}_row_{row:D4}\""),
				Restorer(progressKeys),
				"gameprogress string \"star_effect_ep_{:D4}_row_{:D4}\" is new",
				"gameprogress.txt: \"star_effect_ep_{}_row_{}\" is listed but no longer used");

			var settingsData = Script(fixture, "SettingsData.cs");
			Check(
				fixture,
				failures,
				"change an element tag SettingsData reads",
				() => Replace(settingsData, "Name == \"Single\"", "Name == \"Float\""),
				Restorer(settingsData),
				"xml-names string \"Float\" is new",
				"SettingsData writes the element tag \"Single\", which LoadXml does not read",
				"LoadXml reads the element tag \"Float\", which SettingsData.Save never writes");

			Check(
				fixture,
				failures,
				"change the element tag SettingsData writes",
				() => Replace(settingsData, "int => \"Int32\"", "int => \"Int\""),
				Restorer(settingsData),
				"xml-names string \"Int\" is new",
				"SettingsData writes the element tag \"Int\", which LoadXml does not read",
				"LoadXml reads the element tag \"Int32\", which SettingsData.Save never writes");

			Check(
				fixture,
				failures,
				"write a value's CLR type name as a SettingsData tag",
				() => Replace(settingsData, "int => \"Int32\"", "int => value.GetType().Name"),
				Restorer(settingsData),
				"SettingsData writes an element tag that is not a string literal (\"value.GetType().Name\")",
				"LoadXml reads the element tag \"Int32\", which SettingsData.Save never writes");

			Check(
				fixture,
				failures,
				"write the SettingsData tag from the value's type directly",
				() => Replace(settingsData, "WriteStartElement(ElementTag(keyValuePair.Value))", "WriteStartElement(keyValuePair.Value.GetType().Name)"),
				Restorer(settingsData),
				"SettingsData writes an element tag that is not spelled out (\"keyValuePair.Value.GetType().Name\")");

			Check(
				fixture,
				failures,
				"change the separator a stored local is split on",
				() => Replace(gameProgress, "\t\t\t','\n", "\t\t\t';'\n"),
				Restorer(gameProgress),
				"gameprogress string \"TimerIds split ';'\" is new",
				"gameprogress.txt: \"TimerIds split ','\" is listed but no longer used");

			Check(
				fixture,
				failures,
				"change the XML name of the contraption parts",
				() => Replace(contraption, "[XmlArrayItem(\"ContraptionDatasetUnit\")]", "[XmlArrayItem(\"PartUnit\")]"),
				Restorer(contraption),
				"wpf-names string \"ContraptionDataset/ContraptionDatasetList/PartUnit\" is new",
				// every attribute under the element moves with it
				"wpf-names string \"ContraptionDataset/ContraptionDatasetList/PartUnit@",
				"\"ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit");

			// The item name is explicit, so the C# class can be renamed.
			CheckClean(
				fixture,
				failures,
				"rename the contraption part class",
				() =>
				{
					Replace(contraption, "ContraptionDatasetUnit", "PartUnit");
					Replace(contraption, "[XmlArrayItem(\"PartUnit\")]", "[XmlArrayItem(\"ContraptionDatasetUnit\")]");
				},
				Restorer(contraption));

			var starLevelTransition = Script(fixture, "StarLevelTransition.cs");
			Check(
				fixture,
				failures,
				"rename an animation event receiver",
				() => Replace(starLevelTransition, "private void LoadLevel()", "private void LoadLevelRenamed()"),
				Restorer(starLevelTransition),
				"Assets/Scene/Scenes/UI/StarLevelTransition.unity: an object plays Assets/AnimationClip/StarLevelMapTransition.anim, whose event \"LoadLevel\"");

			var overlay = Script(fixture, "CrossPromotionOverlay.cs");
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

			var animateColor = Script(fixture, "AnimateColor.cs");
			Check(
				fixture,
				failures,
				"rename a field an animation curve animates",
				() => Replace(animateColor, "public Color color = Color.white;", "public Color tint = Color.white;"),
				Restorer(animateColor),
				"Assets/AnimationClip/Sandbox_Toggle.anim: curve Episode_Icon/Episode_Icon_unactive/color.a animates AnimateColor.color, which is not a serialized field",
				// the clip's other curve on the field, and the prefab that stores it
				"animates AnimateColor.color, which is not a serialized field",
				"AnimateColor.color is not a serialized field");

			var transitionScene = Path.Combine(fixture, "Assets/Scene/Scenes/UI/StarLevelTransition.unity");
			Check(
				fixture,
				failures,
				"lose the script a scene component uses",
				() => Replace(transitionScene, "guid: c408df92405d1b8f47db04aeb0ca0dc2", "guid: 0123456789abcdef0123456789abcdef"),
				Restorer(transitionScene),
				"m_Script 0123456789abcdef0123456789abcdef is no script under Assets and not a package script",
				// the clip's event loses the receiver that script had
				"whose event \"LoadLevel\" (line 523) has no receiver method");

			if (failures.Count > 0)
			{
				foreach (var failure in failures)
				{
					Console.Error.WriteLine("namecheck self-test: " + failure);
				}
				return 1;
			}

			if (shard != null)
			{
				SelfTestShards.Report(s_cases, s_casesRun, s_breakages, s_cleanChanges, s_groupsRun);
				return 0;
			}
			if (FirstWorkerGroups.Except(s_groupsRun).ToList() is { Count: > 0 } missed)
			{
				Console.Error.WriteLine($"namecheck self-test: did not run {string.Join(", ", missed)}");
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

	// Every worker runs the setup between the fixture cases, and the cases
	// numbered (in the order they come) Index, Index + Count, ... themselves.
	private static (int Index, int Count) s_shard = (0, 1);

	private static int s_cases;

	private static int s_casesRun;

	// The groups of cases a single worker runs together, in order (the ones
	// against a Git base), are not numbered. Each reports that it ran to the
	// end, and the self-test fails unless every group on this list did.
	private const string PartTypeGroup = "part type uses against a Git base";

	private const string ModdingApiGroup = "modding API versions against a Git base";

	private const string ThirdPartyGroup = "third-party files against a Git base";

	internal static readonly string[] FirstWorkerGroups = { PartTypeGroup, ModdingApiGroup, ThirdPartyGroup };

	private static readonly List<string> s_groupsRun = new();

	/// <summary>True in the worker that runs the group.</summary>
	private static bool FirstWorker(string group)
	{
		if (s_shard.Index != 0)
		{
			return false;
		}
		SelfTestShards.Started(group);
		return true;
	}

	/// <summary>Numbers the next fixture case; true when this worker runs it.</summary>
	private static bool Mine(string name)
	{
		if (s_cases++ % s_shard.Count != s_shard.Index)
		{
			return false;
		}
		s_casesRun++;
		SelfTestShards.Started(name);
		return true;
	}

	// SelfTestShards.Combine accepts the reports of a complete set of parts
	// and rejects every way a set can fall short: a part missing or twice,
	// parts of different splits, a worker missing, a case not run, a group
	// not run or run twice.
	private static void CheckPartReports(string folder, List<string> failures)
	{
		Directory.CreateDirectory(folder);
		var groups = FirstWorkerGroups.Select(group => "group " + group).ToArray();
		string[][] complete =
		[
			["part 0 2 4", "in-process 3 1", "worker 0 10 3 5 1", "worker 2 10 2 4 1", .. groups],
			["part 1 2 4", "in-process 0 0", "worker 1 10 3 6 0", "worker 3 10 2 2 1"],
		];
		int Combine(string name, params string[][] parts)
		{
			var paths = parts.Select((lines, index) => Path.Combine(folder, $"{name}-{index}.txt")).ToList();
			for (var i = 0; i < parts.Length; i++)
			{
				File.WriteAllLines(paths[i], parts[i]);
			}
			var output = Console.Out;
			var error = Console.Error;
			var captured = new StringWriter();
			Console.SetOut(captured);
			Console.SetError(captured);
			try
			{
				var code = SelfTestShards.Combine(paths);
				if (code == 0 && !captured.ToString().Contains("(20 deliberate breakages detected, 4 harmless changes accepted)", StringComparison.Ordinal))
				{
					failures.Add($"part reports {name}: wrong totals: {captured.ToString().Trim()}");
				}
				return code;
			}
			finally
			{
				Console.SetOut(output);
				Console.SetError(error);
			}
		}
		try
		{
			if (Combine("complete", complete) != 0)
			{
				failures.Add("part reports: a complete set was rejected");
			}
			var broken = new (string Name, string[][] Parts)[]
			{
				("a part missing", [complete[0]]),
				("a part twice", [complete[0], complete[0]]),
				("another split", [complete[0], ["part 1 3 4", .. complete[1][1..]]]),
				("another worker count", [complete[0], ["part 1 2 6", .. complete[1][1..]]]),
				("a worker missing", [complete[0], complete[1][..3]]),
				("a worker twice", [complete[0], [.. complete[1], "worker 1 10 3 6 0"]]),
				("a case not run", [complete[0], ["part 1 2 4", "in-process 0 0", "worker 1 10 2 6 0", "worker 3 10 2 2 1"]]),
				("cases counted differently", [complete[0], ["part 1 2 4", "in-process 0 0", "worker 1 11 3 6 0", "worker 3 10 2 2 1"]]),
				("a group not run", [complete[0][..^1], complete[1]]),
				("a group twice", [complete[0], [.. complete[1], groups[0]]]),
				("an unknown line", [complete[0], [.. complete[1], "workers 5 10 0 0 0"]]),
				("not a report", [complete[0], ["in-process 0 0", "part 1 2 4"]]),
			};
			foreach (var (name, parts) in broken)
			{
				if (Combine(name.Replace(' ', '-'), parts) == 0)
				{
					failures.Add($"part reports: accepted {name}");
				}
				else
				{
					s_breakages++;
				}
			}
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	private static void CheckStyle(string root, List<string> failures)
	{
		var bad = """
			using UnityEngine;
			using System.Linq;
			using OldName = UnityEngine.Serialization.FormerlySerializedAsAttribute;
			public class Probe : MonoBehaviour
			{
				[OldName("old")] public int health;
				private static readonly float maximum = 1 + 2;
				private const int HTTP = 1;
				[Range(3, 5)] private float m_rated;
				private enum Mode : byte { Low = 4, High = 8 }
				private const int RetryCount = 7;
				private static readonly int s_limit = 6;
				private static readonly int[] s_table = { 8, 9, 10 };
				private static readonly System.Func<int> s_factory = () => 40;
				private float Scaled(float value) => value * 3f + -4.5f + 100f;
				private int[] BuildTable(float value)
				{
					const int local = 41;
					var table = new[] { 8, 9, 10 };
					var grid = new[] { new[] { 4, 5 }, new[] { 6, 7 } };
					var list = new System.Collections.Generic.List<int> { 51, 52 };
					var casts = new[] { (int)61, (62) };
					var partly = new[] { 11, (int)value };
					return table;
				}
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
				private int BlockGetter { get { return 1; } }
				private int this[int index] { get { return index; } set { } }
				private int TwoStatements { get { var copy = lowerProperty; return copy; } }
				private System.Action Anonymous() => delegate { };
				private System.Func<int, int> Typed() => delegate (int value) { return value; };
				private string Formatted(int value) => string.Format("{0} of {1}", value, "x") + System.String.Format(@"{0}", value);
				private string Kept(string format, int value) => string.Format(format, value)
					+ string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}", value) + string.Format("{0}", new object[] { value });
				private event System.Action lowerEvent;
				private void lowerMethod() { }
				private bool InterfaceCheck(ITarget target) => target is null;
				private bool GenericInterfaceCheck<T>(T target) where T : ITarget => target is { };
				private class Generic<T> where T : struct, ICounter
				{
					private T Value => default;
					public void Reset() => Value.Reset();
				}
				private class Enumerating<T> where T : struct, System.Collections.Generic.IEnumerator<int>
				{
					private T Value => default;
					public void Advance() => Value.MoveNext();
				}
				private void OnGUI() { }
				private class Plain { private void OnGUI() { } }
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
						(s_reset, s_tuple) = (0, 1);
						ref int reference = ref s_reference;
						reference = 2;
					}
					public int Health => m_health;
					private int Getter { get => m_health; set => m_health = value; }
					private System.Action Lambda() => () => { };
					private string Interpolated(int value) => $"{value} of {m_health}";
					private Vector3 m_position;
					private ref Vector3 Position => ref m_position;
					private Vector3 Copied => m_position;
					private Counter Current => default;
					private struct Counter
					{
						public int Value;
						public readonly int Read() => Value;
						public override readonly int GetHashCode() => Value;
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
		var found = StyleChecks.Scan(root, [tree], [tree.FilePath]);
		var expected = new Dictionary<string, string[]>
		{
			["field-name"] = ["Probe.health", "Probe.maximum", "Probe.HTTP", "Probe.hudHUD"],
			["decompiler-local"] = ["num", "flag3", "array2", "text2", "num2"],
			["global-type"] = ["Probe", "Probe.Shell", "Probe.ICounter", "Probe.Counter", "Probe.ITarget", "Probe.Target", "Probe.lowerType", "Probe.Mode", "Probe.Generic<T>", "Probe.Enumerating<T>", "Probe.Plain", "Probe.BrokenBase"],
			["public-unity-field"] = ["Probe.health"],
			["missing-summary"] = ["Probe"],
			["formerly-serialized-as"] = ["OldName(\"old\")"],
			["type-name"] = ["Probe.lowerType"],
			["property-name"] = ["Probe.lowerProperty"],
			["event-name"] = ["Probe.lowerEvent"],
			["method-name"] = ["Probe.lowerMethod()", "Probe.Plain.OnGUI()"],
			["unity-null"] = ["target?.name", "target ?? default", "target ??= default", "target is not null",
				"target is { }", "target is { }", "target is not { }", "target is null or Component", "target is null", "case null:", "null => 0"],
			["struct-property-mutation"] = ["Position.Normalize()", "CopiedPosition.Normalize()", "Current.Reset()", "Current.ResetLocalCopy()", "Wrapped.Field.Reset()", "Value.Reset()", "Value.MoveNext()", "GetComponent<BoxCollider>().bounds.Encapsulate(Position)"],
			["numeric-readonly"] = ["Probe.maximum", "Probe.s_input", "Probe.s_limit"],
			["magic-number"] = ["3f", "-4.5f", "100f", "11", "40"],
			["unresolved-unity-type"] = ["MissingLabel", "MissingButton"],
			["block-getter"] = ["Probe.BlockGetter", "Probe.this[int]"],
			["anonymous-delegate"] = ["delegate in Probe.Anonymous()", "delegate(int value) in Probe.Typed()"],
			["string-format"] = ["\"{0} of {1}\"", "@\"{0}\""],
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
		var good = StyleChecks.Scan(root, [CSharpSyntaxTree.ParseText(clean, path: tree.FilePath)], [tree.FilePath]);
		problems.Clear();
		StyleChecks.Compare(good.ToLookup(hit => hit.Key), initial, "fixture baseline", problems, write: false);
		s_cleanChanges++;
		if (good.Count != 0 || problems.Count != initial.Count || !problems.Any(problem => problem.Contains("regenerate fixture baseline")))
		{
			failures.Add($"style baseline: expected stale rows to fail; got {string.Join(", ", good.Select(hit => hit.Item))}");
		}
		CheckStyleMove(Path.Combine(root, "style-move"), failures);
		CheckStyleUntracked(Path.Combine(root, "style-untracked"), failures);
		CheckStyleLayout(Path.Combine(root, "style-layout"), failures);
		CheckStyleLegacyBase(Path.Combine(root, "style-legacy"), failures);
		CheckStylePartialSplit(Path.Combine(root, "style-partial"), failures);
		CheckStyleSyntaxLedger(Path.Combine(root, "style-syntax"), failures);
		CheckKnownSerializedPathsBase(Path.Combine(root, "serialized-paths-base"), failures);
		CheckSaveKeySources(root, failures);
		CheckSilentLookups(root, failures);
		CheckEventOwners(root, failures);
		CheckSingletonSpelling(Path.Combine(root, "singleton-spelling"), failures);
	}

	private static void CheckSingletonSpelling(string root, List<string> failures)
	{
		var scripts = Path.Combine(root, "Assets/Scripts");
		Directory.CreateDirectory(Path.Combine(scripts, "Vendor"));
		File.WriteAllText(Path.Combine(root, ".editorconfig"), "[Assets/Scripts/Vendor/**.cs]\ngenerated_code\t= true\n");
		File.WriteAllText(Path.Combine(scripts, "Singleton.cs"), """
			using UnityEngine;
			namespace Core
			{
				public class Singleton<T> : MonoBehaviour where T : MonoBehaviour
				{
					public static T Instance => instance;
					public static bool IsInstantiated() => instance != null;
					protected static T instance;
				}
				public class GameManager : Singleton<GameManager>
				{
					public int Level;
					private void Awake() { Singleton<GameManager>.instance = this; }
				}
				public class Runner : Singleton<Runner> { public new static Runner Instance => null; }
			}
			""");
		var probe = Path.Combine(scripts, "Probe.cs");
		File.WriteAllText(probe, """
			using Core;
			using UnityEngine;
			public class Probe : MonoBehaviour
			{
				// Singleton<GameManager>.Instance in a comment is not code.
				private string m_text = "Singleton<GameManager>.Instance";
				private int Short() => GameManager.Instance.Level + (GameManager.IsInstantiated() ? 1 : 0);
				private Runner Hidden() => Singleton<Runner>.Instance;
				private T Generic<T>() where T : MonoBehaviour => Singleton<T>.Instance;
				private string Name() => nameof(Singleton<GameManager>.Instance);
				private int Long() => Singleton<GameManager>.Instance.Level;
			#if UNITY_IOS
				private bool Ios() => Core.Singleton<GameManager>.IsInstantiated();
			#endif
			}
			""");
		File.WriteAllText(Path.Combine(scripts, "Vendor/Vendored.cs"), "public class Vendored { private object M() => Core.Singleton<Core.GameManager>.Instance; }");
		StyleChecks.Git(root, "init", "-q");
		Commit(root, "Probe");

		var problems = new List<string>();
		SingletonSpellingChecks.Run(root, problems, enforced: true);
		s_breakages++;
		var expected = new[]
		{
			"Assets/Scripts/Probe.cs:11: write Singleton<GameManager>.Instance as GameManager.Instance",
			"Assets/Scripts/Probe.cs:13: write Core.Singleton<GameManager>.IsInstantiated as GameManager.IsInstantiated",
		};
		if (problems.Count != expected.Length || !expected.All(needle => problems.Any(problem => problem.StartsWith(needle, StringComparison.Ordinal))))
		{
			failures.Add($"singleton spelling: expected exactly the long spellings on lines 11 and 13 (#if UNITY_IOS); got {string.Join(" | ", problems)}");
		}

		// Explicitly off, so the pass's PR only flips Enforced.
		var off = new List<string>();
		SingletonSpellingChecks.Run(root, off, enforced: false);
		s_cleanChanges++;
		if (off.Count != 0)
		{
			failures.Add($"singleton spelling: with the rule off nothing is an error; got {string.Join(" | ", off)}");
		}

		File.WriteAllText(probe, File.ReadAllText(probe).Replace("Singleton<GameManager>.Instance.Level", "GameManager.Instance.Level")
			.Replace("Core.Singleton<GameManager>.IsInstantiated()", "GameManager.IsInstantiated()"));
		var clean = new List<string>();
		SingletonSpellingChecks.Run(root, clean, enforced: true);
		s_cleanChanges++;
		if (clean.Count != 0)
		{
			failures.Add($"singleton spelling: the short spellings and the sites the pass keeps must pass; got {string.Join(" | ", clean)}");
		}
	}

	// Silent lookups (SilentLookups): each lookup whose miss runs no log, no
	// throw and no comment is one finding; a cache that fills its miss, a
	// duplicate check, a lookup used without a test and code outside the
	// game's scripts are not.
	private static void CheckSilentLookups(string root, List<string> failures)
	{
		var source = """
			using System.Collections.Generic;
			using UnityEngine;
			public class LookupProbe : MonoBehaviour
			{
				private Dictionary<string, int> m_map = new Dictionary<string, int>();
				private Dictionary<string, int> m_cache = new Dictionary<string, int>();
				private int Probe(string k, Texture2D fallback, RectTransform panel)
				{
					Transform label = panel.Find("Label");
					if (label != null)
					{
						label.name = "found";
					}
					GameObject go = GameObject.Find("A");
					if (go != null)
					{
						go.name = "found";
					}
					Transform t = transform.Find("B");
					if (t == null)
					{
						return 0;
					}
					string loaded = Resources.Load<Texture2D>("C")?.name;
					Texture2D texture = Resources.Load<Texture2D>("D") ?? fallback;
					if (!m_map.TryGetValue(k, out int v))
					{
						return 1;
					}
					m_map.TryGetValue(k, out int w);
					Transform logged = transform.Find("E");
					if (logged == null)
					{
						Debug.LogError("no E");
						return 2;
					}
					Texture2D thrown = Resources.Load<Texture2D>("F") ?? throw new System.InvalidOperationException("no F");
					GameObject optional = GameObject.Find("G");
					// Only some scenes have G.
					if (optional != null)
					{
						optional.name = "G";
					}
					Transform child = transform.Find("H");
					if (child == null)
					{
						// H is optional.
						return 3;
					}
					if (!m_cache.TryGetValue(k, out int cached))
					{
						cached = k.Length;
						m_cache[k] = cached;
					}
					if (m_map.TryGetValue(k + "d", out int duplicate))
					{
						Debug.LogError("duplicate");
					}
					GameObject.Find("I").name = "used";
					if (m_map.TryGetValue(k + "x", out int x))
					{
						return x;
					}
					return m_map.TryGetValue(k + "y", out int y) ? y : -1;
				}
				// Try-pattern methods hand a miss to the caller by returning false.
				public bool TryFind(string k, out int value)
				{
					if (m_map.TryGetValue(k + "t", out int t))
					{
						value = t;
						return true;
					}
					value = 0;
					return false;
				}
				public bool TryMiss(string k, out int value)
				{
					if (!m_map.TryGetValue(k + "m", out value))
					{
						return false;
					}
					return true;
				}
				// Not the pattern: true on a miss, or not named Try.
				public bool TryQuiet(string k)
				{
					if (m_map.TryGetValue(k + "q", out int q))
					{
						return true;
					}
					return true;
				}
				public bool Has(string k)
				{
					if (m_map.TryGetValue(k + "h", out int h))
					{
						return true;
					}
					return false;
				}
			}
			""";
		var game = CSharpSyntaxTree.ParseText(source, path: Path.Combine(root, "Assets/Scripts/LookupProbe.cs"));
		var editor = CSharpSyntaxTree.ParseText(source, path: Path.Combine(root, "Assets/Editor/LookupProbe.cs"));
		var found = StyleChecks.Scan(root, [game, editor], [game.FilePath, editor.FilePath])
			.Where(hit => hit.Key.Rule == SilentLookups.Rule).ToList();
		var expected = new[]
		{
			"GameObject.Find, no else for a miss: GameObject.Find(\"A\")",
			"Transform.Find, no else for a miss: panel.Find(\"Label\")",
			"Transform.Find, silent miss branch: transform.Find(\"B\")",
			"Resources.Load, used through ?.: Resources.Load<Texture2D>(\"C\")",
			"Resources.Load, ?? default: Resources.Load<Texture2D>(\"D\")",
			"TryGetValue, silent miss branch: m_map.TryGetValue(k, out int v)",
			"TryGetValue, result dropped: m_map.TryGetValue(k, out int w)",
			"TryGetValue, silent after the if: m_map.TryGetValue(k + \"x\", out int x)",
			"TryGetValue, silent miss branch: m_map.TryGetValue(k + \"y\", out int y)",
			"TryGetValue, silent after the if: m_map.TryGetValue(k + \"q\", out int q)",
			"TryGetValue, silent after the if: m_map.TryGetValue(k + \"h\", out int h)",
		};
		s_breakages++;
		var actual = found.Select(hit => hit.Item).OrderBy(item => item, StringComparer.Ordinal).ToList();
		if (!actual.SequenceEqual(expected.OrderBy(item => item, StringComparer.Ordinal))
			|| found.Any(hit => hit.Key.File != "Assets/Scripts/LookupProbe.cs"))
		{
			failures.Add($"style {SilentLookups.Rule}: expected {string.Join(" | ", expected)}; got {string.Join(" | ", found.Select(hit => $"{hit.Key.File}: {hit.Item}"))}");
		}
	}

	// Owned event subscriptions (EventOwners): a plain Connect in a Unity
	// object's code is debt, wherever in the type the call sits; one in a
	// plain or static type is not; a constant null owner is an error.
	private static void CheckEventOwners(string root, List<string> failures)
	{
		var source = """
			using UnityEngine;
			using RiseAndSwine.Core;
			namespace RiseAndSwine.Core
			{
				public static class EventManager
				{
					public static void Connect<T>(OnEvent<T> handler) where T : Event { }
					public static void Connect<T>(UnityEngine.Object owner, OnEvent<T> handler) where T : Event { }
					public static void Disconnect<T>(OnEvent<T> handler) where T : Event { }
					public delegate void OnEvent<T>(T data) where T : Event;
					public interface Event { }
				}
			}
			namespace Fixture
			{
				public struct Ping : EventManager.Event { }
				public static class Other { public static void Connect<T>(EventManager.OnEvent<T> handler) where T : EventManager.Event { } }
				public class Behaviour : MonoBehaviour
				{
					private static readonly System.Action s_field = () => EventManager.Connect<Ping>(Field);
					private void Awake()
					{
						EventManager.Connect(new EventManager.OnEvent<Ping>(Created));
						EventManager.Connect<Ping>(Grouped);
						System.Action later = () => EventManager.Connect<Ping>(Lambda);
						void Local() => EventManager.Connect<Ping>(LocalFunction);
						EventManager.Connect<Ping>(this, Owned);
						EventManager.Connect<Ping>(gameObject, Owned);
						EventManager.Connect<Ping>(null, NullOwner);
						EventManager.Connect<Ping>(default, DefaultOwner);
						EventManager.Connect<Ping>((Object)null, CastOwner);
						EventManager.Connect<Ping>(handler: Named, owner: null);
						EventManager.Connect<Ping>(Missing);
						EventManager.Disconnect<Ping>(Grouped);
						Other.Connect<Ping>(Grouped);
					}
					private static void Field(Ping data) { }
					private void Created(Ping data) { }
					private void Grouped(Ping data) { }
					private void Lambda(Ping data) { }
					private void LocalFunction(Ping data) { }
					private void Owned(Ping data) { }
					private void NullOwner(Ping data) { }
					private void DefaultOwner(Ping data) { }
					private void CastOwner(Ping data) { }
					private void Named(Ping data) { }
					private class Nested { private Nested() => EventManager.Connect<Ping>(Inner); private static void Inner(Ping data) { } }
				}
				public class Derived : Behaviour { private void Start() => EventManager.Connect<Ping>(Inherited); private void Inherited(Ping data) { } }
				public class Asset : ScriptableObject { private void OnEnable() => EventManager.Connect<Ping>(Loaded); private void Loaded(Ping data) { } }
				public class Plain { public Plain() { EventManager.Connect<Ping>(Constructed); } private void Constructed(Ping data) { } }
				public static class Static { public static void Hook() => EventManager.Connect<Ping>(Hooked); private static void Hooked(Ping data) { } }
			}
			""";
		var tree = CSharpSyntaxTree.ParseText(source, path: Path.Combine(root, "Assets/EventOwnerProbe.cs"));
		var found = StyleChecks.Scan(root, [tree], [tree.FilePath]);
		s_breakages++;
		var expected = new Dictionary<string, string[]>
		{
			[EventOwners.Rule] =
			[
				"EventManager.Connect<Ping>(Field)", "EventManager.Connect(new EventManager.OnEvent<Ping>(Created))",
				"EventManager.Connect<Ping>(Grouped)", "EventManager.Connect<Ping>(Lambda)", "EventManager.Connect<Ping>(LocalFunction)",
				"EventManager.Connect<Ping>(Missing)", "EventManager.Connect<Ping>(Inherited)", "EventManager.Connect<Ping>(Loaded)",
			],
			[EventOwners.NullRule] =
			[
				"EventManager.Connect<Ping>(null, NullOwner)", "EventManager.Connect<Ping>(default, DefaultOwner)",
				"EventManager.Connect<Ping>((Object)null, CastOwner)", "EventManager.Connect<Ping>(handler: Named, owner: null)",
			],
		};
		foreach (var (rule, items) in expected)
		{
			var actual = found.Where(hit => hit.Key.Rule == rule).Select(hit => hit.Item).Order(StringComparer.Ordinal).ToArray();
			if (!actual.SequenceEqual(items.Order(StringComparer.Ordinal)))
			{
				failures.Add($"style {rule}: expected {string.Join(", ", items)}; got {string.Join(", ", actual)}");
			}
		}
		if (StyleChecks.Bucket(EventOwners.Rule) != "debt" || StyleChecks.Bucket(EventOwners.NullRule) != "error")
		{
			failures.Add($"style {EventOwners.Rule}: unowned calls must be baseline debt and a null owner an error");
		}
	}

	// Save keys (SaveKeySources): each untrusted key and key family argument
	// is one finding, each malformed catalogue member an error, and the
	// forwarding a real timer store does (restore, create, write back) and
	// a constructor parameter kept in a field are accepted.
	private static void CheckSaveKeySources(string root, List<string> failures)
	{
		var source = """
			using System.Linq;
			using UnityEngine;
			using Prefs = UnityEngine.PlayerPrefs;
			namespace RiseAndSwine.Saves
			{
				[System.AttributeUsage(System.AttributeTargets.Parameter)] public sealed class SaveKeyAttribute : System.Attribute { }
				[System.AttributeUsage(System.AttributeTargets.Method)] public sealed class SaveKeySourceAttribute : System.Attribute { }
				public static class ProgressKeys
				{
					public const string Scrap = "Scrap";
					public const string Joined = "Scr" + "ap";
					public static string Level(string levelName) => levelName + "_completed";
					public static string Row(int episode, int row) => string.Concat(new object[] { "star_ep_", episode, "_row_", row });
					public static string Timer(string timerId) => string.Format("{0}_{1}", timerId, "date");
					public static string Named(string levelName) => levelName + nameof(Level);
					public static string Typed(System.DayOfWeek day) => "day_" + day;
					public static string Block(string levelName) { return levelName; }
					public static string Defaulted(string levelName = "Level_01") => levelName;
				}
				public static class SettingsKeys { public static string Page(string scene) => scene + "_active_page"; }
				public static class PrefsKeys { }
				public static class ProgressTimerIds { public const string Daily = "daily_challenge_timer"; }
				public static class LootCrateSlotValues
				{
					public const string NewMarker = "new";
					public static string Restored(string state, string crateType) => string.Format("{0},{1}", state, crateType);
					public static string Marked(string state) => state + NewMarker;
					public static string Foreign(string state) => state + ProgressKeys.Scrap;
					public static string Pair(string state, string crateType) => state + crateType;
					public static string Pair(string state, int crateType) => state + crateType;
				}
				public static class Store
				{
					public static int GetInt([SaveKey] string key, int fallback = 0) => fallback;
					public static void SetInt([SaveKey] string key, int value) { }
					public static void Put([SaveKey] string key, int value) { }
					public static void Put([SaveKey] string key, float value) { }
					[SaveKeySource] public static string[] GetIds() => new string[0];
					public static void SetIds([SaveKey] string[] ids) { }
				}
				public enum Crate { Wood, Gold }
				public sealed class Timers
				{
					private System.Collections.Generic.Dictionary<string, int> m_timers = new System.Collections.Generic.Dictionary<string, int>();
					public void Create([SaveKey] string id) { m_timers.Add(id, 1); Save(); }
					public void Restore()
					{
						string[] ids = Store.GetIds();
						for (int i = 0; i < ids.Length; i++)
						{
							m_timers.Add(ids[i], Store.GetInt(ProgressKeys.Timer(ids[i])));
						}
					}
					private void Save()
					{
						var list = new System.Collections.Generic.List<string>();
						foreach (string id in m_timers.Keys)
						{
							list.Add(id);
						}
						Store.SetIds(list.ToArray());
						for (int j = 0; j < list.Count; j++)
						{
							Store.SetInt(list[j], 0);
						}
					}
				}
				public sealed class Option
				{
					public Option([SaveKey] string key) { m_key = key; }
					private readonly string m_key;
					public int Load() => Store.GetInt(m_key);
				}
				public sealed class Callers
				{
					private static readonly string s_level = "Level_01";
					private string m_episode = "Episode_01";
					private string m_unassigned;
					[SerializeField] private string m_serialized = ProgressKeys.Scrap;
					private System.Collections.Generic.Dictionary<string, string> m_names = new System.Collections.Generic.Dictionary<string, string>();
					private string LevelName => "Level_01";
					private string LevelText() => "Level_01";
					private string Episode => m_episode;
					private string InitLevel { get; } = "Level_01";
					private static string StaticLevel { get; } = "Level_01";
					public static string PublicLevel { get; set; }
					private string MutableLevel { get; set; } = "Level_01";
					private static readonly string[] s_levels = { "Level_01" };
					private static string Same(string text) => text;
					private static bool TryLevel(string scene, out string level)
					{
						level = scene;
						return true;
					}
					private static bool TryText(out string level)
					{
						level = "Level_01";
						return true;
					}
					private static bool TryKey([SaveKey] string scene, out string level)
					{
						level = scene;
						return true;
					}
					private static bool TryCatalogue(out string key)
					{
						key = ProgressKeys.Scrap;
						return true;
					}
					private string InitOnly { get; init; } = "Level_01";
					private string PrivateSet { get; private set; } = "Level_01";
					// A getter or method whose every return is a key gives a key;
					// one whose body the check cannot read in full does not.
					private static bool s_cakeRace;
					public static string SlotKey
					{
						get
						{
							if (s_cakeRace)
							{
								return ProgressKeys.Scrap;
							}
							return ProgressKeys.Row(1, 2);
						}
					}
					private static string KeyOf(string key) => key;
					private static string SlotOf(int slot) => ProgressKeys.Row(slot, 2);
					// Only returns that are keys themselves: a wrapper's text
					// parameter, a rewritten parameter, `params`, a default, a
					// recursive cycle or an iterator does not make a key.
					private static string Wrap(string name) => ProgressKeys.Level(name);
					private static string WrapAlias(string name)
					{
						var alias = name;
						return ProgressKeys.Level(alias);
					}
					private string m_wrapped;
					private string WrapField(string name) => (m_wrapped = name) != null ? ProgressKeys.Level(m_wrapped) : ProgressKeys.Scrap;
					private static string Rewrite(string key)
					{
						key = "Wrong";
						return key;
					}
					private static string First(params string[] keys) => keys[0];
					private static string Fallback(string key = null) => key;
					private static string Cycle(bool flag) => flag ? Cycled() : "Wrong";
					private static string Cycled() => Cycle(false);
					private static System.Collections.Generic.IEnumerable<string> Yielded()
					{
						yield return "Wrong";
					}
					public static string LiteralKey => "Scrap";
					public static string AutoKey { get; } = ProgressKeys.Scrap;
					// HOPS
					public void Clean(string sceneName, int index)
					{
						Store.GetInt(ProgressKeys.Scrap);
						Store.GetInt(key: ProgressKeys.Level(sceneName));
						Store.GetInt(ProgressKeys.Row(index, index));
						new Option(ProgressKeys.Scrap);
						new Timers().Create(ProgressTimerIds.Daily);
						string key = ProgressKeys.Scrap;
						if (index > 0)
						{
							key = ProgressKeys.Level(sceneName);
						}
						Store.SetInt(key, 1);
						Store.SetInt(ProgressKeys.Level(index.ToString()), 1);
						Store.SetInt(SettingsKeys.Page(index > 1 ? sceneName : ProgressKeys.Scrap), 1);
						Store.GetInt(ProgressKeys.Level(m_episode));
						Store.GetInt(ProgressKeys.Level(Episode));
						Store.GetInt(ProgressKeys.Level(Missing.Name(sceneName)));
						Prefs.GetString(ProgressKeys.Scrap);
						Store.GetInt(ProgressKeys.Level(sceneName ?? m_episode));
						Store.GetInt(ProgressKeys.Level(Same(sceneName)));
						Store.GetInt(ProgressKeys.Level(MutableLevel));
						Store.GetInt(ProgressKeys.Level(sceneName.Trim()));
						if (TryLevel(sceneName, out var level))
						{
							Store.GetInt(ProgressKeys.Level(level));
						}
						var names = new System.Collections.Generic.List<string>();
						names.Add(sceneName);
						Store.GetInt(ProgressKeys.Level(names[0]));
						if (TryKey(ProgressKeys.Scrap, out var keyed))
						{
							Store.GetInt(keyed);
						}
						TryCatalogue(out var catalogued);
						Store.GetInt(catalogued);
						string[] braced = { sceneName };
						Store.GetInt(ProgressKeys.Level(braced[0]));
						var sceneList = new System.Collections.Generic.List<string> { sceneName };
						Store.GetInt(ProgressKeys.Level(sceneList[0]));
						string[] keyArray = { ProgressKeys.Scrap };
						Store.GetInt(keyArray[0]);
						var keyList = new System.Collections.Generic.List<string> { ProgressKeys.Scrap };
						Store.GetInt(keyList[0]);
						var keyCounts = new System.Collections.Generic.Dictionary<string, int> { { ProgressKeys.Scrap, 1 } };
						foreach (string counted in keyCounts.Keys)
						{
							Store.GetInt(counted);
						}
						Store.GetInt(ProgressKeys.Level(Hop0(sceneName)));
						Store.GetInt(SlotKey);
						Store.GetInt(SlotOf(index));
						ProgressKeys.Scrap.SaveEntry();
						string slot = LootCrateSlotValues.Restored(sceneName, m_episode);
					}
					public void Dirty(string sceneName, Crate crate, int index)
					{
						Store.GetInt("Scrap");
						Store.SetInt(value: 1, key: "Scrap");
						Store.GetInt(LiteralKey);
						Store.GetInt(AutoKey);
						Store.GetInt(new Keyed().VirtualKey);
						Store.GetInt(KeyOf("Scrap"));
						Store.GetInt(KeyOf(SlotKey));
						Store.GetInt(Wrap("Wrong"));
						Store.GetInt(Wrap(crate.ToString()));
						Store.GetInt(WrapAlias(crate.ToString()));
						Store.GetInt(WrapField("Wrong"));
						Store.GetInt("Wrong".WrapExt());
						"Wrong".SaveEntry();
						Store.GetInt(Rewrite(ProgressKeys.Scrap));
						Store.GetInt(First("Wrong", ProgressKeys.Scrap));
						Store.GetInt(Fallback());
						Store.GetInt(Cycle(true));
						Store.GetInt(Cycled());
						Store.SetIds(Yielded().ToArray());
						new Option("rs_gfx_msaa");
						new Timers().Create("daily_challenge_timer");
						Store.GetInt(ProgressKeys.Timer("daily_challenge_timer"));
						Store.GetInt(ProgressKeys.Level(crate.ToString()));
						Store.GetInt(ProgressKeys.Level(nameof(Dirty)));
						Store.GetInt(SettingsKeys.Page(sceneName + "_1"));
						string name = sceneName;
						if (sceneName == null)
						{
							name = crate.ToString();
						}
						Store.GetInt(ProgressKeys.Level(name));
						string key = ProgressKeys.Scrap;
						key = sceneName;
						Store.GetInt(key);
						Store.GetInt(sceneName);
						Store.Put(ProgressKeys.Scrap, Missing.Value);
						PlayerPrefs.SetString("hatch_install_id", "");
						UnityEngine.PlayerPrefs.GetString(PrefsKeys.Missing);
						Prefs.SetString(value: "", key: "rs_prefs_named");
						Store.GetInt(m_unassigned);
						Store.GetInt(m_serialized);
						if (crate is object boxed && boxed is string pattern)
						{
							Store.GetInt(pattern);
						}
						var (first, second) = (ProgressKeys.Scrap, sceneName);
						Store.GetInt(first);
						m_names.Add(ProgressKeys.Scrap, sceneName);
						Store.GetInt(m_names[ProgressKeys.Scrap]);
						Store.GetInt(ProgressKeys.Level(string.Empty));
						Store.GetInt(ProgressKeys.Level(s_level));
						Store.GetInt(ProgressKeys.Level(LevelName));
						Store.GetInt(ProgressKeys.Level(LevelText()));
						Store.GetInt(ProgressKeys.Level(second switch { null => sceneName, _ => second }));
						Store.GetInt(ProgressKeys.Level(sceneName?.Trim()));
						Store.GetInt(ProgressKeys.Level(Missing.Name("Level_01")));
						Store.GetInt(ProgressKeys.Level(InitLevel));
						Store.GetInt(ProgressKeys.Level(StaticLevel));
						Store.GetInt(ProgressKeys.Level(PublicLevel));
						Store.GetInt(ProgressKeys.Level("Level_01".ToString()));
						Store.GetInt(ProgressKeys.Level(InitLevel.ToString()));
						Store.GetInt(ProgressKeys.Level(index.ToString("D4")));
						Store.GetInt(ProgressKeys.Level("Level_01".Trim()));
						Store.GetInt(ProgressKeys.Level(string.Intern("Level_01")));
						Store.GetInt(ProgressKeys.Level((new[] { "Level_01" })[0]));
						Store.GetInt(ProgressKeys.Level(s_levels[0]));
						string[] levels = { "Level_01" };
						Store.GetInt(ProgressKeys.Level(levels[0]));
						var levelList = new System.Collections.Generic.List<string>();
						levelList.Add("Level_01");
						Store.GetInt(ProgressKeys.Level(levelList[0]));
						Store.GetInt(ProgressKeys.Level(m_names[sceneName]));
						Store.GetInt(ProgressKeys.Level(Same("Level_01")));
						Store.GetInt(ProgressKeys.Level(sceneName ?? "Level_01"));
						if (TryText(out var text))
						{
							Store.GetInt(ProgressKeys.Level(text));
						}
						string tupled = ProgressKeys.Scrap;
						string other = sceneName;
						(tupled, other) = ("Scrap", sceneName);
						Store.GetInt(tupled);
						var byName = new System.Collections.Generic.Dictionary<string, int>();
						byName.Add(value: 1, key: "Scrap");
						foreach (string stored in byName.Keys)
						{
							Store.GetInt(stored);
						}
						var inserted = new System.Collections.Generic.List<string>();
						inserted.Insert(item: "Scrap", index: 0);
						Store.GetInt(inserted[0]);
						var grown = new System.Collections.Generic.List<string>();
						grown.Add(ProgressKeys.Scrap);
						grown[0] += "_1";
						Store.GetInt(grown[0]);
						string[] sized = new string[1];
						Store.GetInt(sized[0]);
						if (TryText(out var textKey))
						{
							Store.GetInt(textKey);
						}
						Store.GetInt(ProgressKeys.Level(Same(Same("Level_01"))));
						string[] bracedText = { "Level_01" };
						Store.GetInt(ProgressKeys.Level(bracedText[0]));
						var textList = new System.Collections.Generic.List<string> { "Level_01" };
						Store.GetInt(ProgressKeys.Level(textList[0]));
						var keyText = new System.Collections.Generic.List<string> { "Scrap" };
						Store.GetInt(keyText[0]);
						Store.GetInt(ProgressKeys.Level(InitOnly));
						Store.GetInt(ProgressKeys.Level(PrivateSet));
						string nestedKey = ProgressKeys.Scrap;
						string inner = sceneName;
						((nestedKey, inner), other) = (("Scrap", sceneName), sceneName);
						Store.GetInt(nestedKey);
						Store.GetInt(ProgressKeys.Level(Hop0("Level_01")));
						Store.GetInt(LootCrateSlotValues.Restored(sceneName, sceneName));
						string slot = LootCrateSlotValues.Restored("Inactive", sceneName);
						string pair = LootCrateSlotValues.Pair(sceneName, Missing.Value);
						new SettingsData().SetInt(RiseAndSwine.TestSupport.SaveFixtureKeys.Volume, 1);
						RiseAndSwine.TestSupport.FixtureProbe.Out(out string leaked);
						new SettingsData().SetInt(leaked, 2);
					}
				}
				public static class KeyExtensions
				{
					public static string WrapExt(this string name) => ProgressKeys.Level(name);
					public static void SaveEntry([SaveKey] this string key) { }
				}
				public class Keyed
				{
					public virtual string VirtualKey => ProgressKeys.Scrap;
				}
				public sealed class SettingsData
				{
					public void SetInt([SaveKey] string key, int value) { }
					public void LoadXml(string key) { SetInt(key, 1); }
				}
				public static partial class FixtureHalves
				{
					public static void Use() => new SettingsData().SetInt(s_fixture, 1);
				}
			}
			""";
		// A diamond of game methods, each calling the next twice: followed
		// once per method and argument result, not once per path (2^20).
		const int Hops = 20;
		var hops = new StringBuilder();
		for (var hop = 0; hop < Hops; hop++)
		{
			hops.Append($"\t\tprivate static string Hop{hop}(string s) => s.Length > 0 ? Hop{hop + 1}(s) : Hop{hop + 1}(s);\n");
		}
		hops.Append($"\t\tprivate static string Hop{Hops}(string s) => s;\n");
		if (!source.Contains("\t\t// HOPS\n", StringComparison.Ordinal))
		{
			failures.Add("style save-key-source: the probe lost its // HOPS marker, so the call diamond is not tested");
		}
		source = source.Replace("\t\t// HOPS\n", hops.ToString(), StringComparison.Ordinal);
		// The save tests' fixture catalogue: trusted in TestSupport only, and
		// held to the constant rules with no game key's text.
		const string fixtures = """
			#if UNITY_EDITOR
			namespace RiseAndSwine.TestSupport
			{
				public static class SaveFixtureKeys
				{
					public const string Volume = "volume";
					public const string Copied = "Scrap";
					public const string Joined = "vol" + "ume";
					public static string Family(string name) => name;
				}
				public static class FixtureProbe
				{
					public static void Seed(RiseAndSwine.Saves.SettingsData data)
					{
						data.SetInt(SaveFixtureKeys.Volume, 1);
						string local = SaveFixtureKeys.Volume;
						data.SetInt(local, 2);
					}
					// Written here, but used as a key outside TestSupport.
					public static void Out(out string key)
					{
						key = SaveFixtureKeys.Volume;
					}
				}
			}
			namespace RiseAndSwine.Saves
			{
				public static partial class FixtureHalves
				{
					private static readonly string s_fixture = RiseAndSwine.TestSupport.SaveFixtureKeys.Volume;
				}
			}
			#endif
			""";
		// TestSupport code can ship in a player, so the fixture catalogue is
		// parsed as the Editor sees it, inside `#if UNITY_EDITOR`.
		var editor = CSharpParseOptions.Default.WithPreprocessorSymbols("UNITY_EDITOR");
		var tree = CSharpSyntaxTree.ParseText(source, path: Path.Combine(root, "Assets/SaveKeyProbe.cs"));
		var fixtureTree = CSharpSyntaxTree.ParseText(fixtures, editor, Path.Combine(root, "Assets/Scripts/Game/TestSupport/FixtureProbe.cs"));
		var timer = System.Diagnostics.Stopwatch.StartNew();
		var found = StyleChecks.Scan(root, [tree, fixtureTree], [tree.FilePath, fixtureTree.FilePath]);
		s_breakages++;
		if (timer.Elapsed > TimeSpan.FromSeconds(10))
		{
			failures.Add($"style save-key-source: the probe took {timer.Elapsed.TotalSeconds:0.0} s; a diamond of calls is followed once per path");
		}
		var expected = new Dictionary<string, string[]>
		{
			[SaveKeySources.SourceRule] =
			[
				"save key `\"Scrap\"`", "save key `\"Scrap\"`", "save key `\"rs_gfx_msaa\"`", "save key `\"daily_challenge_timer\"`",
				"key family argument `\"daily_challenge_timer\"` of ProgressKeys.Timer", "key family argument `crate.ToString()` of ProgressKeys.Level",
				"key family argument `nameof(Dirty)` of ProgressKeys.Level", "key family argument `sceneName + \"_1\"` of SettingsKeys.Page",
				"key family argument `name` of ProgressKeys.Level", "save key `key`", "save key `sceneName`",
				"save key `\"hatch_install_id\"`", "save key `PrefsKeys.Missing`",
				"save key `\"rs_prefs_named\"`", "save key `m_unassigned`", "save key `m_serialized`", "save key `pattern`", "save key `first`",
				"save key `m_names[ProgressKeys.Scrap]`", "key family argument `string.Empty` of ProgressKeys.Level",
				"key family argument `s_level` of ProgressKeys.Level", "key family argument `LevelName` of ProgressKeys.Level",
				"key family argument `LevelText()` of ProgressKeys.Level",
				"key family argument `second switch {",
				"key family argument `sceneName?.Trim()` of ProgressKeys.Level", "key family argument `Missing.Name(\"Level_01\")` of ProgressKeys.Level",
				"key family argument `InitLevel` of", "key family argument `StaticLevel` of", "key family argument `PublicLevel` of",
				"key family argument `\"Level_01\".ToString()` of", "key family argument `InitLevel.ToString()` of",
				"key family argument `index.ToString(\"D4\")` of", "key family argument `\"Level_01\".Trim()` of",
				"key family argument `string.Intern(\"Level_01\")` of", "key family argument `(new[] { \"Level_01\" })[0]` of",
				"key family argument `s_levels[0]` of", "key family argument `levels[0]` of", "key family argument `levelList[0]` of",
				"key family argument `m_names[sceneName]` of", "key family argument `Same(\"Level_01\")` of",
				"key family argument `sceneName ?? \"Level_01\"` of", "key family argument `text` of",
				"save key `tupled`", "save key `stored`", "save key `inserted[0]`", "save key `grown[0]`", "save key `sized[0]`",
				"save key `textKey`", "key family argument `Same(Same(\"Level_01\"))` of", "key family argument `bracedText[0]` of",
				"key family argument `textList[0]` of", "save key `keyText[0]`", "key family argument `InitOnly` of",
				"key family argument `PrivateSet` of", "save key `nestedKey`", "key family argument `Hop0(\"Level_01\")` of",
				"save key `LiteralKey`", "save key `AutoKey`", "save key `new Keyed().VirtualKey`", "save key `KeyOf(\"Scrap\")`",
				"save key `KeyOf(SlotKey)`", "save key `Wrap(\"Wrong\")`", "save key `Wrap(crate.ToString())`", "save key `Rewrite(ProgressKeys.Scrap)`",
				"save key `First(\"Wrong\", ProgressKeys.Scrap)`", "save key `Fallback()`", "save key `Cycle(true)`", "save key `Cycled()`",
				"save key `Yielded().ToArray()`",
				"save key `WrapAlias(crate.ToString())`", "save key `WrapField(\"Wrong\")`", "save key `\"Wrong\".WrapExt()`", "save key `\"Wrong\"`",
				// A value of the value catalogue is not a key, and its arguments
				// are checked like a key family's.
				"save key `LootCrateSlotValues.Restored(sceneName, sceneName)`", "key family argument `\"Inactive\"` of LootCrateSlotValues.Restored",
				"save fixture key `RiseAndSwine.TestSupport.SaveFixtureKeys.Volume` outside a TestSupport folder",
				// A fixture key set in TestSupport and used as a key elsewhere.
				"save key `leaked`", "save key `s_fixture`",
			],
			[SaveKeySources.CatalogueRule] =
			[
				"ProgressKeys.Joined must be a public const string set to one string literal",
				"ProgressKeys.Named: `nameof(Level)` is not a literal, a parameter, `+`, string.Format or string.Concat",
				"ProgressKeys.Typed: parameter day must be a string, int, object or SaveName",
				"ProgressKeys.Block must be a public static string method with an expression body",
				"ProgressKeys.Defaulted: parameter levelName must not have a default value",
				// A family may use its own catalogue's constants only.
				"LootCrateSlotValues.Foreign: `ProgressKeys.Scrap` is not a literal, a parameter, `+`, string.Format or string.Concat",
				"SaveFixtureKeys.Copied is the game key ProgressKeys.Scrap; use it instead",
				"SaveFixtureKeys.Joined must be a public const string set to one string literal",
				"SaveFixtureKeys may only hold key constants",
				// The probe outside TestSupport is a player's view.
				"`RiseAndSwine.TestSupport.SaveFixtureKeys.Volume` names SaveFixtureKeys outside `#if UNITY_EDITOR`",
			],
			[SaveKeySources.BindingRule] = ["cannot bind `Store.Put(ProgressKeys.Scrap, Missing.Value)`", "cannot bind `LootCrateSlotValues.Pair(sceneName, Missing.Value)`"],
		};
		foreach (var (rule, items) in expected)
		{
			s_breakages++;
			var actual = found.Where(hit => hit.Key.Rule == rule).Select(hit => hit.Item).ToList();
			foreach (var item in items)
			{
				var match = actual.FindIndex(text => text.StartsWith(item, StringComparison.Ordinal));
				if (match < 0)
				{
					failures.Add($"style {rule}: expected {item}; got {string.Join(" | ", actual)}");
				}
				else
				{
					actual.RemoveAt(match);
				}
			}
			if (actual.Count > 0)
			{
				failures.Add($"style {rule}: unexpected hits: {string.Join(" | ", actual)}");
			}
		}
		// The fixture catalogue outside a TestSupport folder.
		s_breakages++;
		var misplaced = CSharpSyntaxTree.ParseText(fixtures, editor, Path.Combine(root, "Assets/FixtureProbe.cs"));
		if (!StyleChecks.Scan(root, [tree, misplaced], [misplaced.FilePath]).Any(hit => hit.Key.Rule == SaveKeySources.CatalogueRule &&
				hit.Item.StartsWith("SaveFixtureKeys must be in a TestSupport folder", StringComparison.Ordinal)))
		{
			failures.Add("style save-key-catalogue: a fixture catalogue outside TestSupport should be reported");
		}
		// The fixture catalogue and its uses outside `#if UNITY_EDITOR`, and
		// the same in an Editor folder, which players leave out.
		s_breakages++;
		var unguardedText = fixtures.Replace("#if UNITY_EDITOR\n", "", StringComparison.Ordinal).Replace("#endif\n", "", StringComparison.Ordinal);
		var unguarded = CSharpSyntaxTree.ParseText(unguardedText, editor, fixtureTree.FilePath);
		var unguardedHits = StyleChecks.Scan(root, [tree, unguarded], [unguarded.FilePath])
			.Where(hit => hit.Key.Rule == SaveKeySources.CatalogueRule).Select(hit => hit.Item).ToList();
		if (unguardedText == fixtures ||
			!unguardedHits.Any(item => item.StartsWith("SaveFixtureKeys must be inside `#if UNITY_EDITOR`", StringComparison.Ordinal)) ||
			!unguardedHits.Any(item => item.StartsWith("`SaveFixtureKeys.Volume` names SaveFixtureKeys outside `#if UNITY_EDITOR`", StringComparison.Ordinal)))
		{
			failures.Add($"style save-key-catalogue: a fixture catalogue and its uses outside #if UNITY_EDITOR should be reported; got {string.Join(" | ", unguardedHits)}");
		}
		s_cleanChanges++;
		var editorFolder = CSharpSyntaxTree.ParseText(unguardedText, editor, Path.Combine(root, "Assets/Scripts/Game/TestSupport/Editor/FixtureProbe.cs"));
		if (StyleChecks.Scan(root, [tree, editorFolder], [editorFolder.FilePath]).Any(hit => hit.Key.Rule == SaveKeySources.CatalogueRule &&
				hit.Item.Contains("UNITY_EDITOR", StringComparison.Ordinal)))
		{
			failures.Add("style save-key-catalogue: a fixture catalogue in an Editor folder is Editor-only");
		}
		// Without one of the catalogues the rule cannot tell a key from text.
		s_breakages++;
		var renamed = CSharpSyntaxTree.ParseText(source.Replace("class PrefsKeys", "class PreferenceKeys", StringComparison.Ordinal), path: tree.FilePath);
		if (!StyleChecks.Scan(root, [renamed], [renamed.FilePath]).Any(hit => hit.Key.Rule == SaveKeySources.CatalogueRule &&
				hit.Item.StartsWith("key catalogue RiseAndSwine.Saves.PrefsKeys not found", StringComparison.Ordinal)))
		{
			failures.Add("style save-key-catalogue: a renamed catalogue should be reported");
		}
	}

	private static void Commit(string root, string message)
	{
		StyleChecks.Git(root, "add", "-A");
		StyleChecks.Git(root, "-c", "user.name=Namecheck", "-c", "user.email=namecheck@example.invalid",
			"-c", "commit.gpgsign=false", "commit", "-qm", message);
	}

	// A base from before the per-file layout keeps the ratchet through the
	// old single file; a base with no baseline at all is an error, not a
	// reason to skip the comparison.
	private static void CheckStyleLegacyBase(string root, List<string> failures)
	{
		Directory.CreateDirectory(Path.Combine(root, "Assets"));
		File.WriteAllText(Path.Combine(root, ".editorconfig"), "[Assets/Vendor/**.cs]\ngenerated_code\t= true\n");
		File.WriteAllText(Path.Combine(root, "Assets/A.cs"), "internal class A { private int bad; }");
		StyleChecks.Git(root, "init", "-q");
		Commit(root, "No baseline");
		// The working tree has a baseline, so only the base is missing one.
		Directory.CreateDirectory(Path.Combine(root, StyleChecks.BaselineDirectory));
		File.WriteAllText(Path.Combine(root, StyleChecks.CategoriesFile), "");
		foreach (var write in new[] { false, true })
		{
			var problems = new List<string>();
			StyleChecks.Run(root, write, baseRef: "HEAD", problems, []);
			s_breakages++;
			if (!problems.Any(problem => problem.Contains("HEAD: has no style baseline", StringComparison.Ordinal))
				|| File.Exists(Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/A.cs.txt")))
			{
				failures.Add($"style legacy: a base without a baseline should fail (write: {write}); got {string.Join(" | ", problems)}");
			}
		}
		File.Delete(Path.Combine(root, StyleChecks.CategoriesFile));
		File.WriteAllText(Path.Combine(root, "tools/namecheck/known-style-debt.txt"),
			"# path|category|count\n# categories: field-name global-type unity-null\nAssets/A.cs|field-name|1\nAssets/A.cs|global-type|1\n");
		Commit(root, "Legacy baseline");
		File.Delete(Path.Combine(root, "tools/namecheck/known-style-debt.txt"));
		var written = new List<string>();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", written, []);
		StyleChecks.Run(root, write: false, baseRef: "HEAD", written, []);
		s_cleanChanges++;
		var file = Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/A.cs.txt");
		if (written.Count > 0 || !File.Exists(file) || File.ReadAllText(file) != "field-name|1\nglobal-type|1\n")
		{
			failures.Add($"style legacy: the writer should split a legacy base: {string.Join(" | ", written)}");
		}
		File.WriteAllText(Path.Combine(root, "Assets/A.cs"), "internal class A { private int bad, worse; }");
		File.WriteAllText(file, "field-name|2\nglobal-type|1\n");
		var grown = new List<string>();
		StyleChecks.Run(root, write: false, baseRef: "HEAD", grown, []);
		s_breakages++;
		if (!grown.Any(problem => problem.Contains("baseline grew for Assets/A.cs|field-name (1 → 2)", StringComparison.Ordinal)))
		{
			failures.Add($"style legacy: growth over a legacy base should fail; got {string.Join(" | ", grown)}");
		}
	}

	// The syntax forms have their own directory: a base from before it seeds
	// them, after that they may only shrink, the debt files never hold them,
	// and the writer writes both directories or neither.
	private static void CheckStyleSyntaxLedger(string root, List<string> failures)
	{
		Directory.CreateDirectory(Path.Combine(root, "Assets"));
		File.WriteAllText(Path.Combine(root, ".editorconfig"), "[Assets/Vendor/**.cs]\ngenerated_code\t= true\n");
		const string source = "namespace Fixture { internal class A { private int B { get { return 1; } } private System.Action C() => delegate { }; } }";
		var code = Path.Combine(root, "Assets/A.cs");
		File.WriteAllText(code, source);
		StyleChecks.Git(root, "init", "-q");
		Directory.CreateDirectory(Path.Combine(root, StyleChecks.BaselineDirectory));
		File.WriteAllText(Path.Combine(root, StyleChecks.CategoriesFile), "");
		Commit(root, "Debt baseline only");
		var problems = new List<string>();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		var syntax = Path.Combine(root, StyleChecks.Syntax.DebtFile("Assets/A.cs"));
		var debt = Path.Combine(root, StyleChecks.Debt.DebtFile("Assets/A.cs"));
		if (problems.Count > 0 || !File.Exists(syntax) || File.ReadAllText(syntax) != "anonymous-delegate|1\nblock-getter|1\n"
			|| File.Exists(debt))
		{
			failures.Add($"style syntax: a base without the syntax directory should seed it, apart from the debt files: {string.Join(" | ", problems)}");
		}
		Commit(root, "Syntax baseline");

		File.WriteAllText(code, source.Replace("private int B {", "private int D { get { return 2; } } private int B {"));
		File.WriteAllText(syntax, "anonymous-delegate|1\nblock-getter|2\n");
		problems.Clear();
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("style-syntax/Assets/A.cs.txt: baseline grew for Assets/A.cs|block-getter (1 → 2)", StringComparison.Ordinal)))
		{
			failures.Add($"style syntax: growth over the base should fail; got {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "reset", "-q", "--hard");

		// A cleaned getter the writer would remove stays while the debt
		// directory fails.
		File.WriteAllText(code, source.Replace("private int B { get { return 1; } }", "private int bad;"));
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("Assets/A.cs:1: field-name: Fixture.A.bad (1 found, 0 allowed)", StringComparison.Ordinal))
			|| File.ReadAllText(syntax) != "anonymous-delegate|1\nblock-getter|1\n" || File.Exists(debt))
		{
			failures.Add($"style syntax: a failing debt directory should stop the writer for both; got {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "reset", "-q", "--hard");
		StyleChecks.Git(root, "clean", "-qfd");

		File.Delete(Path.Combine(root, StyleChecks.Syntax.CategoriesFile));
		problems.Clear();
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("style-syntax/categories.txt: missing baseline", StringComparison.Ordinal)))
		{
			failures.Add($"style syntax: a missing syntax categories file should fail; got {string.Join(" | ", problems)}");
		}
	}

	// The baseline's rows as "path|category|count" lines, for assertions.
	private static string StyleRows(string root)
	{
		var folder = Path.Combine(root, StyleChecks.BaselineDirectory);
		return string.Concat(Directory.EnumerateFiles(Path.Combine(folder, "Assets"), "*.txt", SearchOption.AllDirectories)
			.Order(StringComparer.Ordinal)
			.SelectMany(file => File.ReadAllLines(file).Select(line =>
				$"{Path.GetRelativePath(folder, file).Replace('\\', '/')[..^".txt".Length]}|{line}\n")));
	}

	// The per-file layout: one baseline file per source, each exactly as the
	// writer writes it, so a stale, empty, misplaced or hand-edited file fails.
	private static void CheckStyleLayout(string root, List<string> failures)
	{
		Directory.CreateDirectory(Path.Combine(root, "Assets/Deep/Folder"));
		File.WriteAllText(Path.Combine(root, ".editorconfig"), "[Assets/Vendor/**.cs]\ngenerated_code\t= true\n");
		File.WriteAllText(Path.Combine(root, "Assets/Deep/Folder/Debt.cs"),
			"internal class Debt { private int bad; private int Value() => 31; }");
		File.WriteAllText(Path.Combine(root, "Assets/Clean.cs"), "namespace Fixture { internal class Clean { } }");
		File.WriteAllText(Path.Combine(root, "Assets/Other.cs"), "namespace Fixture { internal class Other { private int bad; } }");
		StyleChecks.Git(root, "init", "-q");
		var problems = new List<string>();
		StyleChecks.Run(root, write: true, baseRef: null, problems, []);
		var debt = Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/Deep/Folder/Debt.cs.txt");
		var other = Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/Other.cs.txt");
		if (problems.Count > 0 || !File.Exists(debt) || File.ReadAllText(debt) != "field-name|1\nglobal-type|1\nmagic-number|1\n"
			|| File.Exists(Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/Clean.cs.txt"))
			|| File.ReadAllText(other) != "field-name|1\n"
			|| !File.ReadAllText(Path.Combine(root, StyleChecks.CategoriesFile)).Contains("\nmagic-number\n", StringComparison.Ordinal))
		{
			failures.Add($"style layout: expected one sorted file per source with debt and the categories file: {string.Join(" | ", problems)}");
		}
		Commit(root, "Style layout fixture");
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		if (problems.Count > 0)
		{
			failures.Add($"style layout: the generated baseline should pass against itself: {string.Join(" | ", problems)}");
		}

		void Expect(string name, string needle, Action change)
		{
			change();
			var found = new List<string>();
			StyleChecks.Run(root, write: false, baseRef: "HEAD", found, []);
			s_breakages++;
			if (!found.Any(problem => problem.Contains(needle, StringComparison.Ordinal)))
			{
				failures.Add($"style layout: {name} should report `{needle}`; got {string.Join(" | ", found)}");
			}
			StyleChecks.Git(root, "reset", "-q", "--hard");
			StyleChecks.Git(root, "clean", "-qfd");
		}
		var categories = Path.Combine(root, StyleChecks.CategoriesFile);
		Expect("a lower count", "Debt.bad (1 found, 0 allowed)",
			() => File.WriteAllText(debt, "global-type|1\nmagic-number|1\n"));
		Expect("a higher count", "Assets/Deep/Folder/Debt.cs|magic-number: 2 → 1; regenerate",
			() => File.WriteAllText(debt, "field-name|1\nglobal-type|1\nmagic-number|2\n"));
		Expect("growth over the base", "baseline grew for Assets/Other.cs|field-name (1 → 2)", () =>
		{
			File.WriteAllText(Path.Combine(root, "Assets/Other.cs"), "namespace Fixture { internal class Other { private int bad, worse; } }");
			File.WriteAllText(other, "field-name|2\n");
		});
		Expect("a deleted source's file", "Assets/Other.cs|field-name: 1 → 0; regenerate",
			() => File.Delete(Path.Combine(root, "Assets/Other.cs")));
		// The base's allowance follows the move, so the file left at the old
		// path is more than the old path may keep.
		Expect("a moved source's file", "baseline grew for Assets/Other.cs|field-name (0 → 1)",
			() => StyleChecks.Git(root, "mv", "Assets/Other.cs", "Assets/Deep/Other.cs"));
		Expect("unsorted rows", "Debt.cs.txt: not in the writer's form",
			() => File.WriteAllText(debt, "magic-number|1\nglobal-type|1\nfield-name|1\n"));
		Expect("a comment", "Debt.cs.txt: invalid or duplicate baseline entry: # note",
			() => File.WriteAllText(debt, "# note\nfield-name|1\nglobal-type|1\nmagic-number|1\n"));
		Expect("a duplicate row", "Debt.cs.txt: invalid or duplicate baseline entry: field-name|1",
			() => File.AppendAllText(debt, "field-name|1\n"));
		Expect("an old three-column row", "invalid or duplicate baseline entry: Assets/Deep/Folder/Debt.cs|field-name|1",
			() => File.WriteAllText(debt, "Assets/Deep/Folder/Debt.cs|field-name|1\n"));
		Expect("an empty file", "Clean.cs.txt: empty baseline file",
			() => File.WriteAllText(Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/Clean.cs.txt"), ""));
		Expect("a blank file", "Clean.cs.txt: empty baseline file",
			() => File.WriteAllText(Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/Clean.cs.txt"), "\n\n"));
		Expect("a byte order mark", "Debt.cs.txt: starts with a UTF-8 byte order mark",
			() => File.WriteAllText(debt, "field-name|1\nglobal-type|1\nmagic-number|1\n", new UTF8Encoding(true)));
		// unity-null has no row, but the categories file keeps it sealed.
		const string unityNull = "namespace Fixture { internal class Clean { private bool Check(UnityEngine.Object target) => target is null; } }";
		Expect("a sealed category coming back", "baseline grew for Assets/Clean.cs|unity-null (0 → 1)", () =>
		{
			File.WriteAllText(Path.Combine(root, "Assets/Clean.cs"), unityNull);
			File.WriteAllText(Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/Clean.cs.txt"), "unity-null|1\n");
		});
		// Nor can the writer seed it again.
		File.WriteAllText(Path.Combine(root, "Assets/Clean.cs"), unityNull);
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("Assets/Clean.cs:1: unity-null:", StringComparison.Ordinal)
				&& problem.EndsWith("(1 found, 0 allowed)", StringComparison.Ordinal))
			|| File.Exists(Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/Clean.cs.txt")))
		{
			failures.Add($"style layout: the writer should refuse a sealed category; got {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "reset", "-q", "--hard");
		Expect("a case-only rename before regeneration", "baseline grew for Assets/Other.cs|field-name (0 → 1)",
			() => StyleChecks.Git(root, "mv", "Assets/Other.cs", "Assets/other.cs"));

		// The writer fixes a case-only rename in Git too: on a
		// case-insensitive file system rewriting the file would not.
		StyleChecks.Git(root, "mv", "Assets/Other.cs", "Assets/other.cs");
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		var recorded = StyleChecks.Git(root, "ls-files", "--", StyleChecks.BaselineDirectory + "/Assets");
		if (problems.Count > 0 || !recorded.Contains("Assets/other.cs.txt", StringComparison.Ordinal)
			|| recorded.Contains("Assets/Other.cs.txt", StringComparison.Ordinal))
		{
			failures.Add($"style layout: a case-only rename should be recorded in Git and pass: {recorded} {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "reset", "-q", "--hard");
		StyleChecks.Git(root, "clean", "-qfd");

		// A byte order mark in the base is not part of a category name, so
		// it cannot make the same rows look like growth.
		File.WriteAllText(debt, "field-name|1\nglobal-type|1\nmagic-number|1\n", new UTF8Encoding(true));
		Commit(root, "Byte order mark");
		File.WriteAllText(debt, "field-name|1\nglobal-type|1\nmagic-number|1\n");
		problems.Clear();
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		if (problems.Count > 0)
		{
			failures.Add($"style layout: a byte order mark in the base should not count as growth: {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "reset", "-q", "--hard", "HEAD~1");
		Expect("a file outside Assets", "style-debt/Notes.txt: not a baseline file",
			() => File.WriteAllText(Path.Combine(root, StyleChecks.BaselineDirectory, "Notes.txt"), "field-name|1\n"));
		Expect("a file without the suffix", "Assets/Deep/Folder/Debt.cs: not a baseline file",
			() => File.Copy(debt, debt[..^".txt".Length]));
		Expect("a dropped category", "categories.txt: not in the writer's form",
			() => File.WriteAllText(categories, File.ReadAllText(categories).Replace("unity-null\n", "")));
		Expect("no categories file", "categories.txt: missing baseline", () => File.Delete(categories));

		// Cleaning a file up removes its baseline file and the folders left empty.
		File.WriteAllText(Path.Combine(root, "Assets/Deep/Folder/Debt.cs"), "namespace Fixture { internal class Debt { } }");
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		if (problems.Count > 0 || File.Exists(debt) || Directory.Exists(Path.Combine(root, StyleChecks.BaselineDirectory, "Assets/Deep"))
			|| !File.Exists(other))
		{
			failures.Add($"style layout: the writer should delete a cleaned file's baseline and its empty folders: {string.Join(" | ", problems)}");
		}
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		if (problems.Count > 0)
		{
			failures.Add($"style layout: a cleaned file should pass after regeneration: {string.Join(" | ", problems)}");
		}
	}

	// A class split into partial files (H3g) takes its debt along: the files
	// of one partial type share their allowance as long as their total does
	// not grow, for the writer and for the check against the base; a file
	// outside the group cannot take it.
	private static void CheckStylePartialSplit(string root, List<string> failures)
	{
		Directory.CreateDirectory(Path.Combine(root, "Assets"));
		File.WriteAllText(Path.Combine(root, ".editorconfig"), "[Assets/Vendor/**.cs]\ngenerated_code\t= true\n");
		var widget = Path.Combine(root, "Assets/Widget.cs");
		var part = Path.Combine(root, "Assets/Widget.Values.cs");
		var other = Path.Combine(root, "Assets/Other.cs");
		File.WriteAllText(widget, "namespace Fixture { internal class Widget { private int bad; private int Value() => 31; private int Next() => 32; } }");
		File.WriteAllText(other, "namespace Fixture { internal class Other { } }");
		StyleChecks.Git(root, "init", "-q");
		var problems = new List<string>();
		StyleChecks.Run(root, write: true, baseRef: null, problems, []);
		Commit(root, "Before the split");

		File.WriteAllText(widget, "namespace Fixture { internal partial class Widget { private int bad; private int Next() => 32; } }");
		File.WriteAllText(part, "namespace Fixture { internal partial class Widget { private int Value() => 31; } }");
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		var rows = StyleRows(root);
		if (problems.Count > 0 || !rows.Contains("Assets/Widget.Values.cs|magic-number|1\n", StringComparison.Ordinal)
			|| !rows.Contains("Assets/Widget.cs|magic-number|1\n", StringComparison.Ordinal))
		{
			failures.Add($"style partial split: the writer should move the debt to the part file and the check accept it: {rows} {string.Join(" | ", problems)}");
		}
		Commit(root, "The split");
		StyleChecks.Git(root, "reset", "-q", "--hard", "HEAD~1");

		void Expect(string name, string needle, bool write, Action change)
		{
			change();
			var found = new List<string>();
			StyleChecks.Run(root, write, baseRef: "HEAD", found, []);
			s_breakages++;
			if (!found.Any(problem => problem.Contains(needle, StringComparison.Ordinal)))
			{
				failures.Add($"style partial split: {name} should report `{needle}`; got {string.Join(" | ", found)}");
			}
			StyleChecks.Git(root, "reset", "-q", "--hard");
			StyleChecks.Git(root, "clean", "-qfd");
		}
		var baseline = Path.Combine(root, StyleChecks.BaselineDirectory, "Assets");
		Expect("growth within the partial type", "together grew 2 → 3", write: false, () =>
		{
			File.WriteAllText(widget, "namespace Fixture { internal partial class Widget { private int bad; private int Next() => 32; } }");
			File.WriteAllText(part, "namespace Fixture { internal partial class Widget { private int Value() => 31; private int More() => 33; } }");
			File.WriteAllText(Path.Combine(baseline, "Widget.Values.cs.txt"), "magic-number|2\n");
			File.WriteAllText(Path.Combine(baseline, "Widget.cs.txt"), "field-name|1\nmagic-number|1\n");
		});
		Expect("the writer with growth within the partial type", "(2 found, 0 allowed)", write: true, () =>
		{
			File.WriteAllText(widget, "namespace Fixture { internal partial class Widget { private int bad; private int Next() => 32; } }");
			File.WriteAllText(part, "namespace Fixture { internal partial class Widget { private int Value() => 31; private int More() => 33; } }");
		});
		Expect("debt moved to a file of another type", "baseline grew for Assets/Other.cs|magic-number (0 → 1)", write: false, () =>
		{
			File.WriteAllText(widget, "namespace Fixture { internal class Widget { private int bad; private int Next() => 32; } }");
			File.WriteAllText(other, "namespace Fixture { internal class Other { private int Value() => 31; } }");
			File.WriteAllText(Path.Combine(baseline, "Widget.cs.txt"), "field-name|1\nmagic-number|1\n");
			File.WriteAllText(Path.Combine(baseline, "Other.cs.txt"), "magic-number|1\n");
		});
		var plan = Path.Combine(root, MovePlans.Folder, "fixture.json");
		Expect("a move plan whose helper file is missing", "the helper file Assets/Missing.cs does not exist", write: false, () =>
		{
			Directory.CreateDirectory(Path.GetDirectoryName(plan)!);
			File.WriteAllText(plan, "{ \"owner\": \"Fixture.Widget\", \"helpers\": [ { \"file\": \"Assets/Missing.cs\", \"type\": \"Fixture.Missing\" } ] }");
		});
		Expect("a move plan whose helper has no type", "the helper Assets/Other.cs has no \"type\"", write: false, () =>
		{
			Directory.CreateDirectory(Path.GetDirectoryName(plan)!);
			File.WriteAllText(plan, "{ \"owner\": \"Fixture.Widget\", \"helpers\": [ { \"file\": \"Assets/Other.cs\" } ] }");
		});
		Expect("a move plan whose helper file does not declare its type", "Assets/Other.cs does not declare the helper type Fixture.Missing", write: false, () =>
		{
			Directory.CreateDirectory(Path.GetDirectoryName(plan)!);
			File.WriteAllText(plan, "{ \"owner\": \"Fixture.Widget\", \"helpers\": [ { \"file\": \"Assets/Other.cs\", \"type\": \"Fixture.Missing\" } ] }");
		});
		Expect("a move plan whose owner type no file declares", "no checked file declares the plan's owner type Fixture.Missing", write: false, () =>
		{
			Directory.CreateDirectory(Path.GetDirectoryName(plan)!);
			File.WriteAllText(plan, "{ \"owner\": \"Fixture.Missing\", \"helpers\": [ { \"file\": \"Assets/Other.cs\", \"type\": \"Fixture.Other\" } ] }");
		});

		// The move folder is shared: MoveStatics keeps its own plans there
		// (main's h3g-2-scene-objects.json has comments and another schema),
		// and a file that names neither an owner nor helpers is not ours.
		Directory.CreateDirectory(Path.GetDirectoryName(plan)!);
		File.WriteAllText(plan, "{ // another tool's plan\n  \"newTypes\": [],\n  \"moves\": []\n}\n");
		problems.Clear();
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		if (problems.Count > 0)
		{
			failures.Add($"style member move: another tool's plan in the move folder should be left alone; got {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "reset", "-q", "--hard");
		StyleChecks.Git(root, "clean", "-qfd");

		// Members moved into a helper object (H5 3c): the plan joins Other's
		// file, which declares Fixture.Other, to Widget's file, so one
		// magic-number finding moves from the owner's baseline to the helper's.
		// Without the plan the same state is the `debt moved to a file of
		// another type` case above, which must fail.
		File.WriteAllText(widget, "namespace Fixture { internal class Widget { private int bad; private int Next() => 32; } }");
		File.WriteAllText(other, "namespace Fixture { internal class Other { private int Value() => 31; } }");
		Directory.CreateDirectory(Path.GetDirectoryName(plan)!);
		File.WriteAllText(plan, "{ \"owner\": \"Fixture.Widget\", \"helpers\": [ { \"file\": \"Assets/Other.cs\", \"type\": \"Fixture.Other\" } ] }");
		File.WriteAllText(Path.Combine(baseline, "Widget.cs.txt"), "field-name|1\nmagic-number|1\n");
		File.WriteAllText(Path.Combine(baseline, "Other.cs.txt"), "magic-number|1\n");
		problems.Clear();
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		rows = StyleRows(root);
		if (problems.Count > 0 || !rows.Contains("Assets/Widget.cs|magic-number|1\n", StringComparison.Ordinal)
			|| !rows.Contains("Assets/Other.cs|magic-number|1\n", StringComparison.Ordinal)
			|| rows.Contains("Assets/Widget.cs|magic-number|2\n", StringComparison.Ordinal))
		{
			failures.Add($"style member move: the plan should move one finding to the helper's file and the check accept it: {rows} {string.Join(" | ", problems)}");
		}
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		rows = StyleRows(root);
		if (problems.Count > 0 || !rows.Contains("Assets/Widget.cs|magic-number|1\n", StringComparison.Ordinal)
			|| !rows.Contains("Assets/Other.cs|magic-number|1\n", StringComparison.Ordinal)
			|| rows.Contains("Assets/Widget.cs|magic-number|2\n", StringComparison.Ordinal))
		{
			failures.Add($"style member move: the writer should write the moved baseline: {rows} {string.Join(" | ", problems)}");
		}

		// One more finding in the helper's file makes the group's total larger
		// than the base's: the plan moves an allowance, it does not add one.
		File.WriteAllText(other, "namespace Fixture { internal class Other { private int Value() => 31; private int More() => 33; } }");
		File.WriteAllText(Path.Combine(baseline, "Other.cs.txt"), "magic-number|2\n");
		problems.Clear();
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("together grew 2 → 3", StringComparison.Ordinal)))
		{
			failures.Add($"style member move: a group total that grows should fail; got {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "reset", "-q", "--hard");
		StyleChecks.Git(root, "clean", "-qfd");
	}

	// known-serialized-paths.txt may only shrink against the merge base: a new
	// unresolved call with a new line fails, the same line the base had passes.
	private static void CheckKnownSerializedPathsBase(string root, List<string> failures)
	{
		Directory.CreateDirectory(Path.Combine(root, "Assets/Scripts"));
		Directory.CreateDirectory(Path.Combine(root, "tools/namecheck"));
		File.WriteAllText(Path.Combine(root, ".editorconfig"), "[Assets/Vendor/**.cs]\ngenerated_code\t= true\n");
		var list = Path.Combine(root, SerializedPropertyPaths.KnownPath);
		File.WriteAllText(list, "# empty\n");
		File.WriteAllText(Path.Combine(root, "Assets/Scripts/Probe.cs"),
			"public static class Probe\n{\n\tpublic static void Find(UnityEditor.SerializedObject any)\n\t{\n\t\tany.FindProperty(\"m_noSuchFieldAnywhere\");\n\t}\n}\n");
		StyleChecks.Git(root, "init", "-q");
		StyleChecks.Git(root, "add", "-A");
		StyleChecks.Git(root, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "base");
		var line = "Probe.Find(UnityEditor.SerializedObject)\tany.FindProperty(\"m_noSuchFieldAnywhere\")\tself-test\n";
		File.WriteAllText(list, line);
		var problems = new List<string>();
		SerializedPropertyPaths.Run(root, "HEAD", problems);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("the list grew for Probe.Find(UnityEditor.SerializedObject)\tany.FindProperty(\"m_noSuchFieldAnywhere\") (0 → 1)", StringComparison.Ordinal))
			|| problems.Count != 1)
		{
			failures.Add($"serialized paths base: a line added to {SerializedPropertyPaths.KnownPath} must fail against the base; got {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "add", "-A");
		StyleChecks.Git(root, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "listed");
		problems.Clear();
		SerializedPropertyPaths.Run(root, "HEAD", problems);
		s_cleanChanges++;
		if (problems.Count != 0)
		{
			failures.Add($"serialized paths base: a line the base had must pass; got {string.Join(" | ", problems)}");
		}
		// A base without the list (before the check came in) allowed nothing.
		StyleChecks.Git(root, "rm", "-q", "--cached", SerializedPropertyPaths.KnownPath);
		StyleChecks.Git(root, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "no list");
		problems.Clear();
		SerializedPropertyPaths.Run(root, "HEAD", problems);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("the list grew for Probe.Find(UnityEditor.SerializedObject)\tany.FindProperty(\"m_noSuchFieldAnywhere\") (0 → 1)", StringComparison.Ordinal)))
		{
			failures.Add($"serialized paths base: a line must fail against a base without the list; got {string.Join(" | ", problems)}");
		}
	}

	private static void CheckStyleUntracked(string root, List<string> failures)
	{
		Directory.CreateDirectory(Path.Combine(root, "Assets"));
		Directory.CreateDirectory(Path.Combine(root, "tools/namecheck"));
		File.WriteAllText(Path.Combine(root, ".editorconfig"), "[Assets/Vendor/**.cs]\ngenerated_code\t= true\n");
		Directory.CreateDirectory(Path.Combine(root, StyleChecks.BaselineDirectory));
		File.WriteAllText(Path.Combine(root, StyleChecks.CategoriesFile), "");
		StyleChecks.Git(root, "init", "-q");
		// Not added to the index: the check must see it anyway.
		File.WriteAllText(Path.Combine(root, "Assets/UntrackedDebt.cs"), "internal class UntrackedDebt { private int skipped; }\n");
		var problems = new List<string>();
		StyleChecks.Run(root, write: false, baseRef: null, problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("Assets/UntrackedDebt.cs:1: field-name: UntrackedDebt.skipped", StringComparison.Ordinal)))
		{
			failures.Add($"style untracked: an untracked violating file must be reported; got {string.Join(" | ", problems)}");
		}
	}

	private static void CheckStyleMove(string root, List<string> failures)
	{
		var assets = Path.Combine(root, "Assets");
		Directory.CreateDirectory(Path.Combine(assets, "Vendor"));
		Directory.CreateDirectory(Path.Combine(assets, "Assembly-CSharp-firstpass"));
		Directory.CreateDirectory(Path.Combine(assets, "Editor"));
		Directory.CreateDirectory(Path.Combine(assets, "Tests"));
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
		File.WriteAllText(Path.Combine(root, ".gitignore"), "Assets/Ignored.cs\n");
		File.WriteAllText(Path.Combine(assets, "Vendor/Skipped.cs"), "internal class Skipped { private int skipped = 33; }");
		File.WriteAllText(Path.Combine(assets, "Generated.cs"), "// <auto-generated/>\ninternal class Generated { private int skipped = 34; }");
		File.WriteAllText(Path.Combine(assets, "Assembly-CSharp-firstpass/FirstPass.cs"), "internal class FirstPass { private int firstPassDebt = 35; }");
		// Editor and test code are in the style check's scope, so magic
		// numbers there count too; only vendored and generated code is out.
		File.WriteAllText(Path.Combine(assets, "Editor/MagicEditor.cs"), "internal class MagicEditor { private int Value() => 31; }");
		File.WriteAllText(Path.Combine(assets, "Tests/MagicTests.cs"), "internal class MagicTests { private int Value() => 32; }");
		File.WriteAllText(Path.Combine(assets, "Deleted.cs"), "internal class Deleted { private int gone; }");
		StyleChecks.Git(root, "init", "-q");
		StyleChecks.Git(root, "add", ".editorconfig", ".gitignore", "Assets");
		// A tracked file deleted from the working tree has nothing left to check.
		File.Delete(Path.Combine(assets, "Deleted.cs"));
		// The check runs before `git add`, so a new file must be reported now.
		File.WriteAllText(Path.Combine(assets, "Untracked.cs"), "internal class Untracked { private int skipped; }");
		// An ignored file is not part of the commit this check stands in for.
		File.WriteAllText(Path.Combine(assets, "Ignored.cs"), "internal class Ignored { private int ignored; }");
		var problems = new List<string>();
		StyleChecks.Run(root, write: true, baseRef: null, problems, []);
		var baseline = StyleRows(root);
		if (baseline.Contains("Skipped.cs") || baseline.Contains("Generated.cs") || baseline.Contains("Ignored.cs")
			|| baseline.Contains("Deleted.cs")
			|| !baseline.Contains("Assets/Untracked.cs|field-name|1")
			|| !baseline.Contains("Assets/Assembly-CSharp-firstpass/FirstPass.cs|field-name|1")
			|| !baseline.Contains("Assets/Assembly-CSharp-firstpass/FirstPass.cs|magic-number|1")
			|| !baseline.Contains("Assets/Editor/MagicEditor.cs|magic-number|1")
			|| !baseline.Contains("Assets/Tests/MagicTests.cs|magic-number|1"))
		{
			failures.Add($"style scope: expected tracked and untracked first-party files, but not ignored or deleted ones; got {baseline}");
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
		// Reindented, the source no longer looks renamed to Git; only the
		// unchanged .meta carries its allowance to the new path.
		var moves = StyleChecks.Git(root, "diff", "-M", "--name-status", "HEAD", "--", "Assets/");
		if (moves.Split('\n').Any(line => line.StartsWith('R') && line.EndsWith("\tAssets/After.cs", StringComparison.Ordinal)))
		{
			failures.Add($"style move: the fixture should hide the source rename from Git, so the .meta fallback is exercised: {moves}");
		}
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_cleanChanges++;
		if (problems.Count > 0)
		{
			failures.Add($"style move: a namespace, type and member rename should keep the file's allowance: {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "mv", "Assets/After.cs.meta", "Assets/Before.cs.meta");
		problems.Clear();
		StyleChecks.Run(root, write: false, baseRef: "HEAD", problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("baseline grew for Assets/After.cs|", StringComparison.Ordinal)))
		{
			failures.Add($"style move: without the .meta move a reindented file's debt should be growth: {string.Join(" | ", problems)}");
		}
		StyleChecks.Git(root, "mv", "Assets/Before.cs.meta", "Assets/After.cs.meta");
		File.WriteAllText(after, renamed.Replace("private int oldName;", "private int oldName, newDebt;"));
		problems.Clear();
		StyleChecks.Run(root, write: true, baseRef: "HEAD", problems, []);
		s_breakages++;
		if (!problems.Any(problem => problem.Contains("Fixture.After.newDebt (2 found, 1 allowed)", StringComparison.Ordinal)))
		{
			failures.Add($"style move: new debt should fail after git mv: {string.Join(" | ", problems)}");
		}
	}

	// A prefab with a ConfirmationPopup and an OK button whose
	// ConfirmationPopupAction calls ExitGame, with the emptied MethodCaller key
	// the migration left on its buttons.
	private static string PressActionPrefab(string fixture)
	{
		string Guid(string script) => File.ReadLines(Script(fixture, script) + ".meta")
			.First(line => line.StartsWith("guid: ", StringComparison.Ordinal))["guid: ".Length..].Trim();
		static string GameObject(long id, string name, long transform, params long[] components) =>
			$"--- !u!1 &{id}\nGameObject:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  serializedVersion: 6\n  m_Component:\n"
			+ string.Concat(components.Prepend(transform).Select(c => $"  - component: {{fileID: {c}}}\n"))
			+ $"  m_Layer: 0\n  m_Name: {name}\n  m_TagString: Untagged\n  m_Icon: {{fileID: 0}}\n  m_NavMeshLayer: 0\n  m_StaticEditorFlags: 0\n  m_IsActive: 1\n";
		static string Transform(long id, long gameObject, long parent, params long[] children) =>
			$"--- !u!4 &{id}\nTransform:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  m_GameObject: {{fileID: {gameObject}}}\n  serializedVersion: 2\n"
			+ "  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}\n  m_LocalPosition: {x: 0, y: 0, z: 0}\n  m_LocalScale: {x: 1, y: 1, z: 1}\n  m_ConstrainProportionsScale: 0\n"
			+ (children.Length == 0 ? "  m_Children: []\n" : "  m_Children:\n" + string.Concat(children.Select(c => $"  - {{fileID: {c}}}\n")))
			+ $"  m_Father: {{fileID: {parent}}}\n  m_LocalEulerAnglesHint: {{x: 0, y: 0, z: 0}}\n";
		static string Behaviour(long id, long gameObject, string guid, string fields) =>
			$"--- !u!114 &{id}\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  m_GameObject: {{fileID: {gameObject}}}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n"
			+ $"  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}\n  m_Name:\n  m_EditorClassIdentifier:\n" + fields;
		return "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n"
			+ GameObject(100, "SelfTestPopup", 101, 102)
			+ Transform(101, 100, 0, 201)
			+ Behaviour(102, 100, Guid("ConfirmationPopup.cs"), "")
			+ GameObject(200, "OkButton", 201, 202, 203)
			+ Transform(201, 200, 101)
			+ Behaviour(202, 200, Guid("Button.cs"),
				"  methodToCall:\n    m_targetObject: {fileID: 0}\n    m_targetComponent:\n    m_methodToInvoke:\n    m_parameters: []\n  m_action: {fileID: 203}\n")
			+ Behaviour(203, 200, Guid("ConfirmationPopupAction.cs"), "  m_target: {fileID: 102}\n  m_kind: 2\n");
	}

	// A prefab instance of GenericButton.prefab overriding a field of its
	// Button (fileID 114743877778466776) with OVERRIDE.
	private static string OverridePrefab(string fixture, string modification)
	{
		var guid = File.ReadLines(Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab.meta"))
			.First(line => line.StartsWith("guid: ", StringComparison.Ordinal))["guid: ".Length..].Trim();
		return "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1001 &900\nPrefabInstance:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n"
			+ "  m_Modification:\n    serializedVersion: 3\n    m_TransformParent: {fileID: 0}\n    m_Modifications:\n"
			+ modification.Replace("GUID", guid)
			+ "    m_RemovedComponents: []\n    m_RemovedGameObjects: []\n    m_AddedGameObjects: []\n    m_AddedComponents: []\n"
			+ $"  m_SourcePrefab: {{fileID: 100100000, guid: {guid}, type: 3}}\n";
	}

	private static void CheckRemovedCallOverrides(string fixture, List<string> failures)
	{
		var prefab = Path.Combine(fixture, "Assets/Prefab/SelfTestOverride.prefab");
		static string Override(string target, string path, string value, string reference = "{fileID: 0}") =>
			$"    - target: {target}\n      propertyPath: {path}\n      value: {value}\n      objectReference: {reference}\n";
		const string Button = "{fileID: 114743877778466776, guid: GUID, type: 3}";
		// A ButtonPulse added to the source prefab: its class has no removed
		// call field, so a field of it with a removed name may be overridden.
		const string Pulse = "{fileID: 500, guid: GUID, type: 3}";
		var source = Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab");
		var pulseGuid = File.ReadLines(Script(fixture, "ButtonPulse.cs") + ".meta")
			.First(line => line.StartsWith("guid: ", StringComparison.Ordinal))["guid: ".Length..].Trim();
		var restoreSource = Restorer(source);
		try
		{
			CheckClean(
				fixture,
				failures,
				"override a GenericButton's emptied removed fields and a field with a removed name of another class",
				() =>
				{
					File.AppendAllText(source, "--- !u!114 &500\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_GameObject: {fileID: 1967091340660273}\n"
						+ $"  m_Enabled: 1\n  m_Script: {{fileID: 11500000, guid: {pulseGuid}, type: 3}}\n", new UTF8Encoding(false));
					File.WriteAllText(prefab, OverridePrefab(fixture,
						Override(Button, "methodToCall.m_methodToInvoke", "") + Override(Button, "targetComponent", "")
						+ Override(Pulse, "targetComponent", "Shop")), new UTF8Encoding(false));
				},
				() =>
				{
					File.Delete(prefab);
					restoreSource();
				});
			Check(
				fixture,
				failures,
				"override a Button's removed message string in a prefab instance",
				() => File.WriteAllText(prefab, OverridePrefab(fixture, Override(Button, "methodToInvoke", "OpenSandboxIAP")), new UTF8Encoding(false)),
				() => File.Delete(prefab),
				"Assets/Prefab/SelfTestOverride.prefab: a prefab instance overrides Button.methodToInvoke, which was removed with the typed method calls");
			Check(
				fixture,
				failures,
				"override a removed MethodCaller method in a prefab instance",
				() => File.WriteAllText(prefab, OverridePrefab(fixture, Override(Button, "methodToCall.m_methodToInvoke", "Activate")), new UTF8Encoding(false)),
				() => File.Delete(prefab),
				"Assets/Prefab/SelfTestOverride.prefab: a prefab instance overrides Button.methodToCall.m_methodToInvoke, which was removed with the typed method calls");
			Check(
				fixture,
				failures,
				"override a removed callObject of an object the checker cannot resolve",
				() => File.WriteAllText(prefab, OverridePrefab(fixture,
					Override("{fileID: 1234, guid: 00000000000000000000000000000000, type: 3}", "callObject", "", "{fileID: 900}")), new UTF8Encoding(false)),
				() => File.Delete(prefab),
				"Assets/Prefab/SelfTestOverride.prefab: a prefab instance overrides callObject, which was removed with the typed method calls");
		}
		finally
		{
			File.Delete(prefab);
			restoreSource();
		}
	}

	private static void CheckPressActions(string fixture, List<string> failures)
	{
		var prefab = Path.Combine(fixture, "Assets/Prefab/SelfTestPressAction.prefab");
		File.WriteAllText(prefab, PressActionPrefab(fixture), new UTF8Encoding(false));
		try
		{
			var action = Script(fixture, "ConfirmationPopupAction.cs");
			var popup = Script(fixture, "ConfirmationPopup.cs");
			var restorePrefab = Restorer(prefab);
			CheckClean(fixture, failures, "add a prefab with a ConfirmationPopupAction", () => { }, () => { });
			Check(
				fixture,
				failures,
				"store the press action kind None",
				() => Replace(prefab, "  m_kind: 2\n", "  m_kind: 0\n"),
				restorePrefab,
				"ConfirmationPopupAction.m_kind 0 is None or not a value of ConfirmationPopupAction.Kind");
			Check(
				fixture,
				failures,
				"store an undefined press action kind",
				() => Replace(prefab, "  m_kind: 2\n", "  m_kind: 7\n"),
				restorePrefab,
				"ConfirmationPopupAction.m_kind 7 is None or not a value of ConfirmationPopupAction.Kind");
			Check(
				fixture,
				failures,
				"point a press action at the wrong component",
				() => Replace(prefab, "  m_target: {fileID: 102}\n", "  m_target: {fileID: 202}\n"),
				restorePrefab,
				"ConfirmationPopupAction.m_target references a Button, which is not a ConfirmationPopup");
			Check(
				fixture,
				failures,
				"leave a press action without a button",
				() => Replace(prefab, "  m_action: {fileID: 203}\n", "  m_action: {fileID: 0}\n"),
				restorePrefab,
				"ConfirmationPopupAction 203 is used by 0 buttons");
			Check(
				fixture,
				failures,
				"put a press action on another GameObject than its button",
				() => Replace(prefab, "  m_GameObject: {fileID: 200}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n  m_Script: {fileID: 11500000, guid: " + File.ReadLines(action + ".meta").First(l => l.StartsWith("guid: ", StringComparison.Ordinal))["guid: ".Length..].Trim(),
					"  m_GameObject: {fileID: 100}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n  m_Script: {fileID: 11500000, guid: " + File.ReadLines(action + ".meta").First(l => l.StartsWith("guid: ", StringComparison.Ordinal))["guid: ".Length..].Trim()),
				restorePrefab,
				"Button.m_action references an action on another GameObject");
			Check(
				fixture,
				failures,
				"set the removed MethodCaller of a button with an action",
				() => Replace(prefab, "    m_methodToInvoke:\n", "    m_methodToInvoke: ExitGame\n"),
				restorePrefab,
				"Assets/Prefab/SelfTestPressAction.prefab: Button.methodToCall was removed with the typed method calls, but this asset still sets it");
			Check(
				fixture,
				failures,
				"rename a method a press action calls",
				() => Replace(popup, "public void ExitGame()", "public void QuitGame()"),
				Restorer(popup),
				"ConfirmationPopupAction.Invoke calls ConfirmationPopup.ExitGame, which is not a public or internal method");
			Check(
				fixture,
				failures,
				"call another method than the kind names",
				() => Replace(action, "case Kind.ExitGame:\n\t\t\t\t\tm_target.ExitGame();", "case Kind.ExitGame:\n\t\t\t\t\tm_target.DismissDialog();"),
				Restorer(action),
				"case Kind.ExitGame calls DismissDialog; a kind is named after the method it calls");
			Check(
				fixture,
				failures,
				"add a press action kind without a case",
				() => Replace(action, "\t\t\tExitGame = 2,\n", "\t\t\tExitGame = 2,\n\t\t\tRestart = 3,\n"),
				Restorer(action),
				"ConfirmationPopupAction.Invoke has 0 case(s) for Kind.Restart",
				"press-actions string \"ConfirmationPopupAction.Kind Restart = 3\" is new");
			Check(
				fixture,
				failures,
				"renumber a press action kind",
				() =>
				{
					Replace(action, "\t\t\tDismissDialog = 1,\n", "\t\t\tDismissDialog = 2,\n");
					Replace(action, "\t\t\tExitGame = 2,\n", "\t\t\tExitGame = 1,\n");
				},
				Restorer(action),
				"press-actions string \"ConfirmationPopupAction.Kind DismissDialog = 2\" is new",
				"press-actions string \"ConfirmationPopupAction.Kind ExitGame = 1\" is new",
				"\"ConfirmationPopupAction.Kind DismissDialog = 1\" is listed but no longer used",
				"\"ConfirmationPopupAction.Kind ExitGame = 2\" is listed but no longer used");
			Check(
				fixture,
				failures,
				"call a press action target by name",
				() => Replace(action, "\t\t\t\t\tm_target.ExitGame();\n", "\t\t\t\t\tm_target.ExitGame();\n\t\t\t\t\tm_target.SendMessage(\"ExitGame\");\n"),
				Restorer(action),
				"ConfirmationPopupAction calls SendMessage by name",
				"case Kind.ExitGame must be one call of a method of m_target and break",
				"send-messages string \"ExitGame\" is new");
			Check(
				fixture,
				failures,
				"let a press action default log nothing",
				() => Replace(action, "\t\t\t\t\tDebug.LogError(nameof(ConfirmationPopupAction) + \" on \" + name + \" has no kind\", this);\n", ""),
				Restorer(action),
				"ConfirmationPopupAction.Invoke: default must log the unknown kind with Debug.LogError and break");
			Check(
				fixture,
				failures,
				"dispatch an invalid press action kind through default",
				() => Replace(action, "\t\t\t\t\tDebug.LogError(nameof(ConfirmationPopupAction) + \" on \" + name + \" has no kind\", this);\n", "\t\t\t\t\tgoto case Kind.ExitGame;\n"),
				Restorer(action),
				"ConfirmationPopupAction.Invoke: default must log the unknown kind with Debug.LogError and break");
			Check(
				fixture,
				failures,
				"read a press action field in its default",
				() => Replace(action, "\t\t\t\t\tDebug.LogError(nameof(ConfirmationPopupAction) + \" on \" + name + \" has no kind\", this);\n", "\t\t\t\t\tDebug.LogError(\"no kind \" + m_kind, this);\n"),
				Restorer(action),
				"ConfirmationPopupAction.Invoke: default must not use the action's field m_kind");
			Check(
				fixture,
				failures,
				"call a method in a press action default argument",
				() => Replace(action, "\t\t\t\t\tDebug.LogError(nameof(ConfirmationPopupAction) + \" on \" + name + \" has no kind\", this);\n", "\t\t\t\t\tDebug.LogError(name.ToUpper(), this);\n"),
				Restorer(action),
				"ConfirmationPopupAction.Invoke: default may not call anything in its LogError arguments except nameof");
		}
		finally
		{
			File.Delete(prefab);
		}
	}

	// known-part-type-uses.txt against a Git base: raising a count over the
	// base's fails even when the code has the uses it lists; the boundary is
	// fixed, so --update-snapshots neither adds a file nor raises a count, and
	// every entry needs its reason; a moved file keeps its allowance; a
	// deleted file's row is stale.
	private static void CheckPartTypeUsesAgainstBase(string fixture, List<string> failures, string partTypeProbe, string partTypeNamespace)
	{
		if (!FirstWorker(PartTypeGroup))
		{
			return;
		}
		var list = Path.Combine(fixture, PartTypeUses.ListPath);
		var gameProgress = Path.GetRelativePath(fixture, Script(fixture, "GameProgress.cs")).Replace('\\', '/');
		const string moved = "Assets/Scripts/NameCheckMoved/GameProgress.cs";
		var restoreList = Restorer(list);
		RunGit(fixture, "add", PartTypeUses.ListPath, gameProgress, gameProgress + ".meta");
		RunGit(fixture, "-c", "user.name=Namecheck", "-c", "user.email=namecheck@example.invalid",
			"-c", "commit.gpgsign=false", "commit", "-qm", "Part type uses");
		List<string> Run(bool update = false)
		{
			var problems = new List<string>();
			PartTypeUses.Run(fixture, CodeModel.Load(fixture, problems), "HEAD", update, problems);
			return problems;
		}
		void Expect(string name, List<string> problems, params string[] expected)
		{
			s_breakages++;
			if (problems.Count != expected.Length || expected.Any(e => !problems.Any(p => p.Contains(e, StringComparison.Ordinal))))
			{
				failures.Add($"part type uses: {name}: expected only {string.Join(" | ", expected)}; got: {string.Join(" | ", problems)}");
			}
		}
		try
		{
			File.WriteAllText(partTypeProbe, InNamespace(partTypeNamespace, "public class SelfTestPartTypeProbe\n{\n\tprivate LegacyPartType m_type;\n}\n"), new UTF8Encoding(false));
			File.AppendAllText(list, ProbeFolder + "/SelfTestPartTypeProbe.cs|1|a probe\n");
			Expect("raise the list over the base's", Run(),
				$"{PartTypeUses.ListPath}: the list grew for {ProbeFolder}/SelfTestPartTypeProbe.cs (0 → 1); the boundary does not grow");
			File.Delete(partTypeProbe);
			restoreList();

			var listed = File.ReadAllText(list);
			File.WriteAllText(partTypeProbe, InNamespace(partTypeNamespace, "public class SelfTestPartTypeProbe\n{\n\tprivate LegacyPartType m_type;\n}\n"), new UTF8Encoding(false));
			Expect("update the list with a use outside the boundary", Run(update: true),
				$"SelfTestPartTypeProbe.cs:{(partTypeNamespace.Length == 0 ? 3 : 5)}: references LegacyPartType outside its boundary (1 in the file)");
			if (File.ReadAllText(list) != listed)
			{
				failures.Add("part type uses: --update-snapshots added a file outside the boundary to the list");
			}
			File.Delete(partTypeProbe);

			var gameProgressUses = ListedPartTypeUses(fixture, gameProgress);
			Replace(Path.Combine(fixture, gameProgress), "public static int GetSandboxPartCount(LegacyPartType part)", "public static int GetSandboxPartCount(LegacyPartType part, LegacyPartType extra = LegacyPartType.Pig)");
			var raised = Run(update: true);
			s_breakages++;
			if (raised.Count == 0 || raised.Any(p => !p.Contains($"references LegacyPartType ({gameProgressUses + 2} in the file, {gameProgressUses} allowed by", StringComparison.Ordinal))
				|| File.ReadAllText(list) != listed)
			{
				failures.Add($"part type uses: --update-snapshots with more uses in a listed file must keep its count and report them; got: {string.Join(" | ", raised)}");
			}
			RunGit(fixture, "checkout", "-q", "--", gameProgress);

			File.AppendAllText(list, "Assets/Scripts/SelfTestNoReason.cs|1\n");
			Expect("list a file without a reason", Run(),
				$"{PartTypeUses.ListPath}: invalid or duplicate entry (path|count|reason): Assets/Scripts/SelfTestNoReason.cs|1");
			restoreList();

			File.Delete(Path.Combine(fixture, gameProgress));
			Expect("delete a file the list names", Run(), $"{PartTypeUses.ListPath}: {gameProgress} {ListedPartTypeUses(fixture, gameProgress)} → 0; update the list");
			RunGit(fixture, "checkout", "-q", "--", gameProgress);

			Directory.CreateDirectory(Path.Combine(fixture, Path.GetDirectoryName(moved)!));
			RunGit(fixture, "mv", gameProgress, moved);
			RunGit(fixture, "mv", gameProgress + ".meta", moved + ".meta");
			Run(update: true);
			s_cleanChanges++;
			if (Run() is { Count: > 0 } afterMove)
			{
				failures.Add($"part type uses: a moved file should keep its allowance: {string.Join(" | ", afterMove)}");
			}
		}
		finally
		{
			File.Delete(partTypeProbe);
			// Back to the commit: GameProgress.cs at its path, the list as it was.
			RunGit(fixture, "reset", "-q", "--hard");
			var movedFolder = Path.Combine(fixture, Path.GetDirectoryName(moved)!);
			if (Directory.Exists(movedFolder))
			{
				Directory.Delete(movedFolder, recursive: true);
			}
			restoreList();
		}

		// A class split into partial files (H3g) takes its uses along: the
		// files of one partial type share their allowance while their total
		// does not grow.
		var split = Path.Combine(fixture, ProbeFolder, "SelfTestSplitProbe.cs");
		var splitPart = Path.Combine(fixture, ProbeFolder, "SelfTestSplitProbe.Part.cs");
		string Probe(string modifier, string prefix, int uses) => InNamespace(partTypeNamespace,
			$"public {modifier}class SelfTestSplitProbe\n{{\n"
			+ string.Concat(Enumerable.Range(0, uses).Select(i => $"\tprivate LegacyPartType m_{prefix}{i};\n")) + "}\n");
		// The boundary is fixed: --update-snapshots never adds a file, so the
		// split's own entries are written by hand, as a reviewer adds them to
		// the baseline commit.
		void SetSplitList(int splitCount, int partCount)
		{
			var lines = File.ReadAllLines(list)
				.Where(line => !line.StartsWith(ProbeFolder + "/SelfTestSplitProbe", StringComparison.Ordinal))
				.ToList();
			lines.Add($"{ProbeFolder}/SelfTestSplitProbe.cs|{splitCount}|a partial split probe");
			if (partCount > 0)
			{
				lines.Add($"{ProbeFolder}/SelfTestSplitProbe.Part.cs|{partCount}|a partial split probe");
			}
			File.WriteAllLines(list, lines, new UTF8Encoding(false));
		}
		try
		{
			File.WriteAllText(split, Probe("", "a", 2), new UTF8Encoding(false));
			SetSplitList(2, 0);
			RunGit(fixture, "add", PartTypeUses.ListPath, Path.GetRelativePath(fixture, split));
			RunGit(fixture, "-c", "user.name=Namecheck", "-c", "user.email=namecheck@example.invalid",
				"-c", "commit.gpgsign=false", "commit", "-qm", "Split probe");
			File.WriteAllText(split, Probe("partial ", "a", 1), new UTF8Encoding(false));
			File.WriteAllText(splitPart, Probe("partial ", "b", 1), new UTF8Encoding(false));
			Run(update: true);
			SetSplitList(1, 1);
			s_cleanChanges++;
			if (Run() is { Count: > 0 } afterSplit)
			{
				failures.Add($"part type uses: a partial split should move its allowance to the part: {string.Join(" | ", afterSplit)}");
			}
			File.WriteAllText(splitPart, Probe("partial ", "b", 2), new UTF8Encoding(false));
			SetSplitList(1, 2);
			Expect("grow the files of a partial type together", Run(),
				$"{PartTypeUses.ListPath}: the list grew for {ProbeFolder}/SelfTestSplitProbe.Part.cs (0 → 2); the boundary does not grow (the files of its partial type");
			File.WriteAllText(split, Probe("", "a", 1), new UTF8Encoding(false));
			File.WriteAllText(splitPart, InNamespace(partTypeNamespace, "public class SelfTestOtherProbe\n{\n\tprivate LegacyPartType m_b0;\n}\n"),
				new UTF8Encoding(false));
			SetSplitList(1, 1);
			Expect("move a use to a file of another type", Run(),
				$"{PartTypeUses.ListPath}: the list grew for {ProbeFolder}/SelfTestSplitProbe.Part.cs (0 → 1); the boundary does not grow");
		}
		finally
		{
			File.Delete(split);
			File.Delete(splitPart);
			RunGit(fixture, "reset", "-q", "--hard", "HEAD~1");
			restoreList();
		}
		s_groupsRun.Add(PartTypeGroup);
	}

	// third-party-files.txt against a Git base: a line the base does not have
	// fails even when the assembly compiles the file; a moved file keeps its
	// line under the new path.
	private static void CheckThirdPartyFilesAgainstBase(string fixture, List<string> failures)
	{
		if (!FirstWorker(ThirdPartyGroup))
		{
			return;
		}
		var list = Path.Combine(fixture, ThirdPartyAssemblies.ListPath);
		const string utils = "Assets/Scripts/Assembly-CSharp/e2dUtils.cs";
		const string moved = "Assets/Scripts/Assembly-CSharp/SelfTestMoved/e2dUtils.cs";
		const string probe = "Assets/Scripts/Assembly-CSharp/MentalTools/SelfTestListed.cs";
		var restoreList = Restorer(list);
		RunGit(fixture, "add", ThirdPartyAssemblies.ListPath, utils, utils + ".meta");
		RunGit(fixture, "-c", "user.name=Namecheck", "-c", "user.email=namecheck@example.invalid",
			"-c", "commit.gpgsign=false", "commit", "-qm", "Third-party files");
		List<string> Run(bool update = false)
		{
			var problems = new List<string>();
			ThirdPartyAssemblies.Run(fixture, "HEAD", update, problems);
			return problems;
		}
		void Expect(string name, List<string> problems, params string[] expected)
		{
			s_breakages++;
			if (problems.Count != expected.Length || expected.Any(e => !problems.Any(p => p.Contains(e, StringComparison.Ordinal))))
			{
				failures.Add($"third-party files: {name}: expected only {string.Join(" | ", expected)}; got: {string.Join(" | ", problems)}");
			}
		}
		try
		{
			File.WriteAllText(Path.Combine(fixture, probe), "namespace MentalTools\n{\n\tpublic class SelfTestListed\n\t{\n\t}\n}\n", new UTF8Encoding(false));
			Run(update: true);
			Expect("list a new file of a third-party assembly", Run(),
				$"{ThirdPartyAssemblies.ListPath}: RiseAndSwine.ThirdParty.MentalTools|{probe} is not in HEAD's list; it may only shrink");
			File.Delete(Path.Combine(fixture, probe));
			restoreList();

			Directory.CreateDirectory(Path.Combine(fixture, Path.GetDirectoryName(moved)!));
			RunGit(fixture, "mv", utils, moved);
			RunGit(fixture, "mv", utils + ".meta", moved + ".meta");
			Run(update: true);
			s_cleanChanges++;
			if (Run() is { Count: > 0 } afterMove)
			{
				failures.Add($"third-party files: a moved file should keep its line: {string.Join(" | ", afterMove)}");
			}
		}
		finally
		{
			File.Delete(Path.Combine(fixture, probe));
			RunGit(fixture, "reset", "-q", "--hard");
			var movedFolder = Path.Combine(fixture, Path.GetDirectoryName(moved)!);
			if (Directory.Exists(movedFolder))
			{
				Directory.Delete(movedFolder, recursive: true);
			}
			restoreList();
		}
		s_groupsRun.Add(ThirdPartyGroup);
	}

	// legacy-part-ids.txt against a Git base: a row of the base that is
	// changed or deleted fails even when the table and the snapshot agree; a
	// new row for a new part integer is accepted.
	private static void CheckLegacyPartIdsAgainstBase(string fixture, List<string> failures, string basePart, string legacyPartIds)
	{
		var snapshot = Path.Combine(fixture, LegacyPartIdTable.SnapshotPath);
		var restore = Restorer(snapshot, basePart, legacyPartIds);
		RunGit(fixture, "add", LegacyPartIdTable.SnapshotPath);
		RunGit(fixture, "-c", "user.name=Namecheck", "-c", "user.email=namecheck@example.invalid",
			"-c", "commit.gpgsign=false", "commit", "-qm", "Legacy part IDs");
		List<string> Run(bool update = false)
		{
			var problems = new List<string>();
			LegacyPartIdTable.Run(fixture, CodeModel.Load(fixture, problems), "HEAD", update, problems);
			return problems;
		}
		void Expect(string name, List<string> problems, params string[] expected)
		{
			s_breakages++;
			if (problems.Count != expected.Length || expected.Any(e => !problems.Any(p => p.Contains(e, StringComparison.Ordinal))))
			{
				failures.Add($"legacy part IDs: {name}: expected only {string.Join(" | ", expected)}; got: {string.Join(" | ", problems)}");
			}
		}
		try
		{
			Replace(legacyPartIds, "\"rs:balloons_2\"", "\"rs:balloons_two\"");
			Run(update: true);
			Expect("change a row's ID in the table and the snapshot", Run(),
				$"{LegacyPartIdTable.SnapshotPath}: the row \"2 Balloons2 rs:balloons_2\" of HEAD was removed or changed");
			restore();

			Replace(basePart, "\t\tSandbag = 9,\n", "\t\tSandbag = 9,\n\t\tExtra = 50,\n");
			Replace(legacyPartIds, "new Row(8, \"Basket\", \"rs:basket\"),\n", "");
			Replace(legacyPartIds, "new Row(48, \"TimeBomb\", \"rs:time_bomb\"),\n", "new Row(48, \"TimeBomb\", \"rs:time_bomb\"),\nnew Row(50, \"Extra\", \"rs:extra\"),\n");
			Run(update: true);
			Expect("delete a row from the table and the snapshot", Run(),
				"LegacyPartType.Basket has no row in LegacyPartIds",
				$"{LegacyPartIdTable.SnapshotPath}: the row \"8 Basket rs:basket\" of HEAD was removed or changed");
			restore();

			Replace(basePart, "\t\tSandbag = 9,\n", "\t\tSandbag = 9,\n\t\tExtra = 50,\n");
			Replace(legacyPartIds, "new Row(48, \"TimeBomb\", \"rs:time_bomb\"),\n", "new Row(48, \"TimeBomb\", \"rs:time_bomb\"),\nnew Row(50, \"Extra\", \"rs:extra\"),\n");
			Run(update: true);
			s_cleanChanges++;
			if (Run() is { Count: > 0 } afterAdd)
			{
				failures.Add($"legacy part IDs: a row for a new part integer should be accepted: {string.Join(" | ", afterAdd)}");
			}
		}
		finally
		{
			// The commit stays: it holds the snapshot as the fixture has it.
			restore();
		}
	}

	// Static state must be reset when Play mode starts, or listed with a
	// reason (StaticStateChecks); a reset must put back exactly what the type
	// initializer set, and must not run any other initializer early.
	private static void CheckStaticState(string fixture, List<string> failures)
	{
		var probe = Path.Combine(fixture, ProbeFolder, "SelfTestStaticProbe.cs");
		var list = Path.Combine(fixture, StaticStateChecks.ListPath);
		var restoreList = Restorer(list);
		void Write(string code) => File.WriteAllText(probe, "using UnityEngine;\n" + code, new UTF8Encoding(false));
		const string Reset = "\t[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]\n\tprivate static void ResetStatics()\n\t{\n";

		Check(
			fixture,
			failures,
			"declare mutable static state without a reset",
			() => Write("public class SelfTestStaticProbe\n{\n\tprivate static int s_count;\n\tpublic static event System.Action Changed;\n\tpublic static bool Ready { get; set; }\n}\n"),
			() => File.Delete(probe),
			"SelfTestStaticProbe.s_count is mutable static state that survives Play mode",
			"SelfTestStaticProbe.Changed is mutable static state that survives Play mode",
			"SelfTestStaticProbe.Ready is mutable static state that survives Play mode");
		CheckClean(
			fixture,
			failures,
			"reset static state to what the type initializer set",
			() => Write("public class SelfTestStaticProbe\n{\n" + Reset
				+ "\t\tSelfTestStaticProbe.s_count = 3;\n\t\ts_name = null;\n\t\ts_items.Clear();\n\t\ts_offset = default;\n\t\tChanged = null;\n\t\tReady = false;\n"
				+ "\t\tUnityEngine.Application.quitting -= OnQuit;\n\t\tUnityEngine.Application.quitting += OnQuit;\n\t}\n\n"
				+ "\tprivate static void OnQuit()\n\t{\n\t}\n\n"
				+ "\tprivate static int s_count = 3;\n\tprivate static string s_name;\n\tprivate static Vector3 s_offset;\n"
				+ "\tprivate static readonly System.Collections.Generic.List<int> s_items = new System.Collections.Generic.List<int>();\n"
				+ "\tprivate static readonly System.Func<int> s_factory = () => 4;\n"
				+ "\tprivate static readonly Color s_color = new Color(1f, 0f, 0f, 1f);\n"
				+ "\tpublic static event System.Action Changed;\n\tpublic static bool Ready { get; set; }\n}\n\n"
				+ "public class SelfTestStaticGeneric<T>\n{\n\tstatic SelfTestStaticGeneric()\n\t{\n"
				+ "\t\tRiseAndSwine.Core.StaticState.ResetOnPlay(() => SelfTestStaticGeneric<T>.s_value = default);\n\t}\n\n\tprivate static T s_value;\n}\n"),
			() => File.Delete(probe));
		Check(
			fixture,
			failures,
			"reset static state to something the type initializer did not set",
			() => Write("public class SelfTestStaticProbe\n{\n" + Reset + "\t\ts_count = 4;\n\t\ts_name = \"\";\n\t\ts_items.Clear();\n\t}\n\n"
				+ "\tprivate static int s_count = 3;\n\tprivate static string s_name;\n"
				+ "\tprivate static readonly System.Collections.Generic.List<int> s_items = new System.Collections.Generic.List<int> { 1 };\n}\n\n"
				+ "public class SelfTestStaticGeneric<T>\n{\n\tstatic SelfTestStaticGeneric()\n\t{\n"
				+ "\t\tRiseAndSwine.Core.StaticState.ResetOnPlay(() => { s_flag = true; });\n\t}\n\n\tprivate static bool s_flag;\n}\n"),
			() => File.Delete(probe),
			"the reset of SelfTestStaticProbe.s_count assigns 4, but the initializer is 3",
			"the reset of SelfTestStaticProbe.s_name assigns \"\", but the member has no initializer",
			"the reset of SelfTestStaticProbe.s_items Clear() restores only a base class library collection the initializer creates empty",
			"the reset of SelfTestStaticGeneric<T>.s_flag assigns true, but the member has no initializer");
		Check(
			fixture,
			failures,
			"clear a pre-filled collection and run startup code in a reset",
			() => Write("public class SelfTestStaticProbe\n{\n" + Reset + "\t\ts_items.Clear();\n\t\tSystem.Console.WriteLine(\"started\");\n"
				+ "\t\tif (s_count > 0)\n\t\t{\n\t\t\ts_count = 0;\n\t\t}\n\t\ts_count = 0;\n\t}\n\n"
				+ "\tprivate static int s_count;\n"
				+ "\tprivate static readonly System.Collections.Generic.List<int> s_items = new System.Collections.Generic.List<int>(new[] { 1 });\n}\n\n"
				+ "public class SelfTestStaticGeneric<T>\n{\n\tstatic SelfTestStaticGeneric()\n\t{\n"
				+ "\t\tRiseAndSwine.Core.StaticState.ResetOnPlay(() => s_value = default);\n\t\tSystem.Console.WriteLine(\"initialized\");\n\t}\n\n\tprivate static T s_value;\n}\n"),
			() => File.Delete(probe),
			"the reset of SelfTestStaticProbe.s_items Clear() restores only a base class library collection the initializer creates empty",
			"ResetStatics resets static state, so it may only put members back",
			"System.Console.WriteLine(\"started\"); would change a startup",
			"if (s_count > 0)",
			// the write inside the condition is not a reset either
			"the subsystem registration method ResetStatics writes SelfTestStaticProbe.s_count",
			"the static constructor of SelfTestStaticGeneric resets static state, so it may only register resets with StaticState.ResetOnPlay(() => ...)");
		Check(
			fixture,
			failures,
			"subscribe and register through factory calls in a reset",
			() => Write("public class SelfTestStaticProbe\n{\n" + Reset + "\t\ts_count = 0;\n"
				+ "\t\tApplication.quitting -= CreateHandler();\n\t\tApplication.quitting += CreateHandler();\n\t}\n\n"
				+ "\tpublic static System.Action CreateHandler()\n\t{\n\t\treturn () => { };\n\t}\n\n\tpublic static int s_count;\n}\n\n"
				+ "public class SelfTestStaticGeneric<T>\n{\n\tstatic SelfTestStaticGeneric()\n\t{\n"
				+ "\t\tRiseAndSwine.Core.StaticState.ResetOnPlay(() => s_value = default);\n"
				+ "\t\tRiseAndSwine.Core.StaticState.ResetOnPlay(SelfTestStaticProbe.CreateHandler());\n\t}\n\n\tprivate static T s_value;\n}\n"),
			() => File.Delete(probe),
			"ResetStatics resets static state, so it may only put members back",
			"Application.quitting -= CreateHandler(); would change a startup",
			"Application.quitting += CreateHandler(); would change a startup",
			"ResetStatics subscribes CreateHandler(), which is not a method, to Application.quitting",
			"the static constructor of SelfTestStaticGeneric resets static state, so it may only register resets with StaticState.ResetOnPlay(() => ...)");
		Check(
			fixture,
			failures,
			"reset a type whose static initializer calls code",
			() => Write("public class SelfTestStaticProbe\n{\n" + Reset + "\t\ts_count = 0;\n\t}\n\n\tprivate static int s_count;\n"
				+ "\tprivate static readonly string s_path = System.IO.Path.GetTempPath();\n}\n\n"
				+ "public class SelfTestStaticOuter\n{\n\tpublic class Inner\n\t{\n\t\tstatic Inner()\n\t\t{\n\t\t}\n\n\t\tpublic static int Count;\n\t}\n\n"
				+ Reset + "\t\tInner.Count = 0;\n\t}\n}\n"),
			() => File.Delete(probe),
			"SelfTestStaticProbe has a reset",
			"does more than build a value",
			"SelfTestStaticOuter+Inner has SelfTestStaticOuter+Inner.Count reset",
			"but it has a static constructor");
		Check(
			fixture,
			failures,
			"subscribe to an engine event on every Play mode entry",
			() => Write("public class SelfTestStaticProbe\n{\n\t[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]\n\tprivate static void Hook()\n\t{\n"
				+ "\t\tApplication.quitting += () => { };\n\t\tApplication.quitting += OnQuit;\n\t\tApplication.quitting -= OnQuit;\n\t}\n\n"
				+ "\tprivate static void OnQuit()\n\t{\n\t}\n}\n"),
			() => File.Delete(probe),
			"Hook subscribes a lambda to Application.quitting",
			"Hook adds OnQuit to Application.quitting on every Play mode entry; remove it first");
		Check(
			fixture,
			failures,
			"write a reset member before the resets run",
			() => Write("public class SelfTestStaticProbe\n{\n" + Reset + "\t\ts_count = 0;\n\t}\n\n"
				+ "\t[UnityEditor.InitializeOnLoadMethod]\n\tprivate static void Load()\n\t{\n\t\ts_count = 2;\n\t}\n\n\tprivate static int s_count;\n}\n"),
			() => File.Delete(probe),
			"the Editor load hook Load writes SelfTestStaticProbe.s_count, which is reset when Play mode starts");
		Check(
			fixture,
			failures,
			"write a member the static state list calls const, and list a member that does not exist",
			() =>
			{
				Write("public class SelfTestStaticProbe\n{\n\tpublic static void Set()\n\t{\n\t\ts_table = null;\n\t}\n\n\tprivate static int[] s_table = { 1 };\n}\n");
				File.AppendAllText(list, "\n[" + ProbeFolder + "/SelfTestStaticProbe.cs]\nSelfTestStaticProbe.s_table\tconst\tA table.\nSelfTestStaticProbe.s_gone\tcache\tGone.\n");
			},
			() =>
			{
				File.Delete(probe);
				restoreList();
			},
			"writes SelfTestStaticProbe.s_table, which " + StaticStateChecks.ListPath,
			"declares no mutable static member SelfTestStaticProbe.s_gone");
	}

	private static string InNamespace(string ns, string code) => ns.Length == 0 ? code : $"namespace {ns}\n{{\n{code}}}\n";

	// A save key built from a constant and a field declared in one part of a
	// partial type and used in another is reported as it is when they are in
	// one file: a pure partial split (H3g P slices) must not loosen a snapshot.
	private static void CheckPartialSaveKey(string fixture, List<string> failures)
	{
		const string name = "build a save key from a partial type's constant and field";
		if (!Mine(name))
		{
			return;
		}
		s_cleanChanges++;
		var single = Path.Combine(fixture, ProbeFolder, "SelfTestPartialKey.cs");
		var part = Path.Combine(fixture, ProbeFolder, "SelfTestPartialKey.More.cs");
		try
		{
			File.WriteAllText(single,
				"using RiseAndSwine.Saves;\n\npublic class SelfTestPartialKey\n{\n"
				+ "\tprivate const string Prefix = \"self_test_\";\n"
				+ "\tprivate string m_suffix = \"key\";\n\n"
				+ "\tpublic string Key()\n\t{\n\t\treturn GameProgress.GetString(Prefix + m_suffix);\n\t}\n}\n",
				new UTF8Encoding(false));
			var oneFile = PartialSaveKeyPatterns(fixture);
			// The same members in two parts: the constant and the field stay in
			// the first, the key call moves to the second.
			File.WriteAllText(single,
				"public partial class SelfTestPartialKey\n{\n"
				+ "\tprivate const string Prefix = \"self_test_\";\n"
				+ "\tprivate string m_suffix = \"key\";\n}\n",
				new UTF8Encoding(false));
			File.WriteAllText(part,
				"public partial class SelfTestPartialKey\n{\n"
				+ "\tpublic string Key()\n\t{\n\t\treturn GameProgress.GetString(Prefix + m_suffix);\n\t}\n}\n",
				new UTF8Encoding(false));
			var split = PartialSaveKeyPatterns(fixture);
			if (!oneFile.SequenceEqual(split, StringComparer.Ordinal) || oneFile.Count != 1 || oneFile[0] != "self_test_key")
			{
				failures.Add($"{name}: expected one file and a partial split to report self_test_key; got "
					+ $"{string.Join(" | ", oneFile)} and {string.Join(" | ", split)}");
			}
		}
		finally
		{
			File.Delete(single);
			if (File.Exists(part))
			{
				File.Delete(part);
			}
		}
	}

	// The save key pattern of SelfTestPartialKey.Key, from the site listing.
	private static List<string> PartialSaveKeyPatterns(string fixture)
	{
		if (!Program.SaveKeySites(fixture, out var lines))
		{
			return lines;
		}
		return lines
			.Where(line => line.Contains("|SelfTestPartialKey.Key#0|GetString|", StringComparison.Ordinal))
			.Select(line => line[(line.LastIndexOf('|') + 1)..])
			.ToList();
	}

	private static void CheckClean(
		string fixture,
		List<string> failures,
		string name,
		Action mutate,
		Action cleanup)
	{
		if (!Mine(name))
		{
			return;
		}
		s_cleanChanges++;
		// The reviewed initializer reads name the members they read, so a
		// change that renames one is checked against the snapshot regenerated
		// from the changed code, as its author would regenerate it.
		var initReads = Path.Combine(fixture, "tools/namecheck/expected/level-init-reads.txt");
		var restoreInitReads = Restorer(initReads);
		mutate();
		try
		{
			foreach (var problem in Program.CheckAll(fixture, regenerateLevelInitReads: true))
			{
				failures.Add($"{name}: unexpected problem: {problem}");
			}
		}
		finally
		{
			cleanup();
			restoreInitReads();
		}
	}

	/// <summary>
	/// Restores the files to their current bytes, byte order mark included, so
	/// each case starts from the same fixture whichever cases ran before it.
	/// </summary>
	private static Action Restorer(params string[] paths)
	{
		var saved = paths.Select(p => (p, File.ReadAllBytes(p))).ToList();
		return () =>
		{
			foreach (var (path, bytes) in saved)
			{
				File.WriteAllBytes(path, bytes);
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
		if (!Mine(name))
		{
			return;
		}
		s_breakages++;
		// A breakage aimed at another check can also change which members
		// level initializers read (a renamed field); its author would
		// regenerate that snapshot, as CheckClean does. A case about the
		// initializer reads themselves keeps the committed snapshot.
		var initReads = Path.Combine(fixture, "tools/namecheck/expected/level-init-reads.txt");
		var restoreInitReads = Restorer(initReads);
		bool aboutInitReads = expected.Any(e => e.Contains(LevelInitReads.Category + ":", StringComparison.Ordinal));
		mutate();
		try
		{
			var problems = Program.CheckAll(fixture, regenerateLevelInitReads: !aboutInitReads);
			foreach (var expectedText in expected)
			{
				if (!problems.Any(p => p.Contains(expectedText, StringComparison.Ordinal)))
				{
					failures.Add($"{name}: expected a problem containing \"{expectedText}\"; got: {string.Join(" | ", problems)}");
				}
			}
			// The fixture passes before each breakage, so every problem must be
			// one the case expects: a breakage that also trips something else is
			// not the breakage it claims to be.
			foreach (var problem in problems.Where(p => !expected.Any(e => p.Contains(e, StringComparison.Ordinal))))
			{
				failures.Add($"{name}: unexpected extra problem: {problem}");
			}
		}
		finally
		{
			cleanup?.Invoke();
			restoreInitReads();
		}
	}

	// The edits below are written for the indentation of a file without a
	// namespace; a file inside one has every line indented once more, so each
	// edit is tried as written and then one indentation level deeper
	// (indent each line after the first, and the first too when the edit
	// starts a line).
	private static readonly (string Extra, bool First)[] ExtraIndents = { ("", false), ("\t", true), ("\t", false) };

	private static string Indent(string text, (string Extra, bool First) how) =>
		how.Extra.Length == 0 ? text
			: (how.First ? how.Extra : "") + System.Text.RegularExpressions.Regex.Replace(text, "\n(?=[^\n])", "\n" + how.Extra);

	private static void Replace(string path, string oldText, string newText)
	{
		var text = File.ReadAllText(path);
		foreach (var how in ExtraIndents)
		{
			var indented = Indent(oldText, how);
			if (text.Contains(indented, StringComparison.Ordinal))
			{
				File.WriteAllText(path, text.Replace(indented, Indent(newText, how), StringComparison.Ordinal));
				return;
			}
		}
		throw new InvalidOperationException($"{Path.GetFileName(path)} does not contain {oldText}");
	}

	// Replaces the first oldText after the first anchor.
	private static void ReplaceAfter(string path, string anchor, string oldText, string newText)
	{
		var text = File.ReadAllText(path);
		foreach (var how in ExtraIndents)
		{
			var start = text.IndexOf(Indent(anchor, how), StringComparison.Ordinal);
			var indented = Indent(oldText, how);
			var at = start < 0 ? -1 : text.IndexOf(indented, start, StringComparison.Ordinal);
			if (at >= 0)
			{
				File.WriteAllText(path, text[..at] + Indent(newText, how) + text[(at + indented.Length)..]);
				return;
			}
		}
		throw new InvalidOperationException($"{Path.GetFileName(path)} has no {oldText} after {anchor}");
	}

	// The H3c verifier (FormerNames) on a small project: old keys in a
	// component, in a nested serializable class and in a list of them, in a
	// file with a byte order mark and in a test fixture; in prefab
	// modifications of an object of the source prefab (a quoted path too), of
	// a stripped object and of an object in a prefab nested in the source;
	// attributes written through an alias, with a constant, and in another
	// partial part. Current names, another type's field of the same name,
	// another namespace's attribute of the same name, engine components, test
	// scripts and package scripts are not hits. A missing target is
	// unresolved; a missing script and a serialized asset that is not YAML are
	// problems, except a missing script in a test fixture.
	private static List<string> FormerNameCases()
	{
		var failures = new List<string>();
		var root = Path.Combine(Path.GetTempPath(), "namecheck-former-names-" + Guid.NewGuid().ToString("N"));
		try
		{
			const string thingGuid = "5e1f7e57c0de4e5a9d0e0000000000b1", otherGuid = "5e1f7e57c0de4e5a9d0e0000000000b2";
			const string sourceGuid = "5e1f7e57c0de4e5a9d0e0000000000b3", outerGuid = "5e1f7e57c0de4e5a9d0e0000000000b4";
			const string partialGuid = "5e1f7e57c0de4e5a9d0e0000000000b6", probeGuid = "5e1f7e57c0de4e5a9d0e0000000000b7";
			const string packageGuid = "5e1f7e57c0de4e5a9d0e0000000000b8", missingGuid = "5e1f7e57c0de4e5a9d0e0000000000b9";
			void Write(string relative, string text, string? guid = null, bool bom = false)
			{
				var path = Path.Combine(root, relative);
				Directory.CreateDirectory(Path.GetDirectoryName(path)!);
				File.WriteAllText(path, text, new UTF8Encoding(bom));
				if (guid != null)
				{
					File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n");
				}
			}
			Write("tools/namecheck/package-scripts.txt", $"# Format: <guid><TAB><package path>\n{packageGuid}\tPackages/com.example/Runtime/Thing.cs\n");
			Write("tools/namecheck/known-unresolved.txt", "# Format: <type><TAB><member><TAB><reason>\n");
			Write("Assets/Scripts/Thing.cs", """
				using System;
				using System.Collections.Generic;
				using UnityEngine;
				using UnityEngine.Serialization;
				using FSA = UnityEngine.Serialization.FormerlySerializedAsAttribute;
				namespace Other { public sealed class FormerlySerializedAsAttribute : System.Attribute { public FormerlySerializedAsAttribute(string o) { } } }
				public class Thing : MonoBehaviour
				{
					private const string OldConstant = "oldConstant";
					[Serializable]
					public class Inner
					{
						[FormerlySerializedAs("x")]
						public int X;
					}
					[FormerlySerializedAs("oldName")]
					public int NewName;
					public Inner Nested;
					public List<Inner> Items;
					[FSA("oldAlias")]
					public int AliasField;
					[FormerlySerializedAs(OldConstant)]
					public int ConstantField;
					[Other.FormerlySerializedAs("otherNamespace")]
					public int OtherField;
				}
				""", thingGuid);
			Write("Assets/Scripts/Other.cs", "using UnityEngine;\npublic class Other : MonoBehaviour\n{\n\tpublic int oldName;\n}\n", otherGuid);
			Write("Assets/Scripts/PartialThing.cs", "using UnityEngine;\npublic partial class PartialThing : MonoBehaviour\n{\n}\n", partialGuid);
			Write("Assets/Scripts/PartialThing.More.cs",
				"using UnityEngine.Serialization;\npublic partial class PartialThing\n{\n\t[FormerlySerializedAs(\"oldPartial\")]\n\tpublic int PartialField;\n}\n", "5e1f7e57c0de4e5a9d0e0000000000ba");
			Write("Assets/Tests/Probe.cs", "using UnityEngine;\npublic class Probe : MonoBehaviour\n{\n\tpublic int oldName;\n}\n", probeGuid);
			// A partial base class whose field is in another part, sorted
			// before the part that names the base; a field whose type is a
			// using alias; a nested field formerly called like a Unity key; a
			// [SerializeReference] value; an Editor object holding a game type.
			Write("Assets/Scripts/A.BaseFields.cs", "using UnityEngine.Serialization;\npublic partial class Base\n{\n\t[FormerlySerializedAs(\"oldBase\")]\n\tpublic int BaseField;\n}\n");
			Write("Assets/Scripts/Base.cs", "using UnityEngine;\npublic partial class Base : MonoBehaviour\n{\n}\n");
			Write("Assets/Scripts/Host.cs", "public class Host : Base\n{\n}\n", "5e1f7e57c0de4e5a9d0e0000000000c1");
			Write("Assets/Scripts/Data.cs", """
				using System;
				using UnityEngine;
				using UnityEngine.Serialization;
				namespace Data
				{
					[Serializable]
					public class Record
					{
						[FormerlySerializedAs("old")]
						public int Current;
					}
					[Serializable]
					public class Item
					{
						[FormerlySerializedAs("m_Name")]
						public string Label;
					}
					[Serializable]
					public class Entry
					{
						[FormerlySerializedAs("oldEntry")]
						public int Value;
					}
					[Serializable]
					public class Wrapper<T>
					{
						[FormerlySerializedAs("oldValue")]
						public T Value;
					}
					[Serializable]
					public class Box<T, U>
					{
						public T Value;
						public U Other;
					}
					public class Base2 : MonoBehaviour
					{
						[FormerlySerializedAs("oldBase2")]
						public int B2;
					}
					[Serializable]
					public class Step
					{
						[FormerlySerializedAs("oldStep")]
						public int S;
					}
					[Serializable]
					public class Phase
					{
						public System.Collections.Generic.List<Step> Steps;
						public int After;
					}
					[Serializable]
					public class Slot
					{
						public Record First;
						public int old;
					}
				}
				""");
			Write("Assets/Scripts/Holder.cs", """
				using System.Collections.Generic;
				using UnityEngine;
				using ValueType = Data.Record;
				public class Holder : ScriptableObject
				{
					public ValueType Value;
					public List<Data.Item> Items;
					[SerializeReference]
					public object Reference;
					public Data.Wrapper<Data.Record> W;
					public Data.Box<Data.Record, int> B;
					[SerializeReference, UnityEngine.Serialization.FormerlySerializedAs("oldRef")]
					private Data.Entry m_ref;
					[field: SerializeField, UnityEngine.Serialization.FormerlySerializedAs("oldProp")]
					public int Prop { get; set; }
					[UnityEngine.Serialization.FormerlySerializedAs("oldPair")]
					public int PairA, PairB;
					public List<Data.Phase> Phases;
					public List<Data.Slot> Slots;
				}
				""", "5e1f7e57c0de4e5a9d0e0000000000c2");
			// A base class through a using alias, in an enclosing namespace
			// beside a decoy of the same name, and a generic base.
			Write("Assets/Scripts/Host2.cs", "using BaseAlias = Data.Base2;\npublic class Host2 : BaseAlias\n{\n}\n", "5e1f7e57c0de4e5a9d0e0000000000c4");
			Write("Assets/Scripts/Base3.cs", "using UnityEngine.Serialization;\nnamespace RiseAndSwine\n{\n\tpublic class Base3 : UnityEngine.MonoBehaviour\n\t{\n\t\t[FormerlySerializedAs(\"oldBase3\")]\n\t\tpublic int B3;\n\t}\n}\n");
			Write("Assets/Scripts/Host3.cs", "namespace RiseAndSwine.Desktop\n{\n\tpublic class Host3 : Base3\n\t{\n\t}\n}\n", "5e1f7e57c0de4e5a9d0e0000000000c5");
			Write("Assets/Tests/Decoy.cs", "namespace Aaa\n{\n\tpublic class Base3 : UnityEngine.MonoBehaviour\n\t{\n\t}\n}\n");
			Write("Assets/Scripts/Host4.cs", "using UnityEngine;\nusing UnityEngine.Serialization;\npublic class GenBase<T> : MonoBehaviour\n{\n\t[FormerlySerializedAs(\"oldGen\")]\n\tpublic int G;\n}\npublic class Host4 : GenBase<Host4>\n{\n}\n", "5e1f7e57c0de4e5a9d0e0000000000c6");
			Write("Assets/Editor/EditorHolder.cs", "using UnityEngine;\npublic class EditorHolder : ScriptableObject\n{\n\tpublic Data.Record Record;\n}\n", "5e1f7e57c0de4e5a9d0e0000000000c3");
			const string header = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n";
			string Behaviour(long id, string guid, string body) => $"--- !u!114 &{id}\nMonoBehaviour:\n  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}\n{body}";
			Write("Assets/Source.prefab", header
				+ Behaviour(11, thingGuid, "  oldName: 1\n  Nested:\n    x: 2\n  Items:\n  - x: 3\n  - X: 4\n  oldAlias: 5\n  oldConstant: 6\n  otherNamespace: 7\n")
				+ Behaviour(12, otherGuid, "  oldName: 5\n")
				+ Behaviour(13, thingGuid, "  NewName: 6\n")
				+ "--- !u!4 &14\nTransform:\n  m_LocalPosition: {x: 0, y: 0, z: 0}\n"
				+ Behaviour(15, partialGuid, "  oldPartial: 1\n")
				+ Behaviour(16, probeGuid, "  oldName: 2\n")
				+ Behaviour(17, packageGuid, "  oldName: 3\n"), sourceGuid);
			// With a byte order mark, which Unity reads.
			Write("Assets/Marked.prefab", header + Behaviour(31, thingGuid, "  oldName: 1\n"), "5e1f7e57c0de4e5a9d0e0000000000bb", bom: true);
			Write("Assets/Tests/Things/Fixtures/Broken.prefab", header + Behaviour(41, missingGuid, "  oldName: 1\n") + Behaviour(42, thingGuid, "  oldName: 1\n"));
			// Outer nests Source as instance 100: Source's object 11 is
			// 100 ^ 11 in Outer, and 21 is a stripped copy of it.
			Write("Assets/Outer.prefab", header + $$"""
				--- !u!1001 &100
				PrefabInstance:
				  m_SourcePrefab: {fileID: 100100000, guid: {{sourceGuid}}, type: 3}
				--- !u!114 &21 stripped
				MonoBehaviour:
				  m_CorrespondingSourceObject: {fileID: 11, guid: {{sourceGuid}}, type: 3}
				  m_PrefabInstance: {fileID: 100}

				""", outerGuid);
			Write("Assets/Variant.prefab", header + $$"""
				--- !u!1001 &200
				PrefabInstance:
				  m_Modification:
				    m_Modifications:
				    - target: {fileID: 11, guid: {{sourceGuid}}, type: 3}
				      propertyPath: oldName
				      value: 7
				    - target: {fileID: 11, guid: {{sourceGuid}}, type: 3}
				      propertyPath: 'Items.Array.data[0].x'
				      value: 8
				    - target: {fileID: 12, guid: {{sourceGuid}}, type: 3}
				      propertyPath: oldName
				      value: 9
				    - target: {fileID: 14, guid: {{sourceGuid}}, type: 3}
				      propertyPath: m_LocalPosition.x
				      value: 1
				    - target: {fileID: 21, guid: {{outerGuid}}, type: 3}
				      propertyPath: Nested.x
				      value: 10
				    - target: {fileID: {{100 ^ 11}}, guid: {{outerGuid}}, type: 3}
				      propertyPath: oldName
				      value: 11
				    - target: {fileID: 999, guid: {{sourceGuid}}, type: 3}
				      propertyPath: NewName
				      value: 12
				    - target: {fileID: 11, guid: {{sourceGuid}}, type: 3}
				      propertyPath: m_Enabled
				      value: 0
				  m_SourcePrefab: {fileID: 100100000, guid: {{sourceGuid}}, type: 3}

				""", "5e1f7e57c0de4e5a9d0e0000000000b5");
			File.WriteAllBytes(Path.Combine(root, "Assets/Binary.asset"), new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 });
			Write("Assets/Host.prefab", header + Behaviour(61, "5e1f7e57c0de4e5a9d0e0000000000c1", "  oldBase: 1\n"));
			Write("Assets/Holder.asset", header + Behaviour(71, "5e1f7e57c0de4e5a9d0e0000000000c2",
				"  Value:\n    old: 2\n  Items:\n  - m_Name: x\n  Reference:\n    rid: 5\n  references:\n    version: 2\n    RefIds:\n"
				+ "    - rid: 5\n      type: {class: Entry, ns: Data, asm: Assembly-CSharp}\n      data:\n        oldEntry: 3\n"
				+ "  W:\n    oldValue:\n      Current: 1\n  B:\n    Value:\n      old: 2\n    Other: 3\n  oldRef:\n    rid: 5\n  oldProp: 4\n  oldPair: 5\n"
				// A list or a nested mapping under an element's first key belongs
				// to that key; Slot's own field old is no hit.
				+ "  Phases:\n  - Steps:\n    - oldStep: 1\n    After: 2\n  Slots:\n  - First:\n      old: 3\n    old: 4\n"));
			Write("Assets/Hosts.prefab", header + Behaviour(101, "5e1f7e57c0de4e5a9d0e0000000000c4", "  oldBase2: 1\n")
				+ Behaviour(102, "5e1f7e57c0de4e5a9d0e0000000000c5", "  oldBase3: 1\n")
				+ Behaviour(103, "5e1f7e57c0de4e5a9d0e0000000000c6", "  oldGen: 1\n"));
			Write("Assets/EditorHolder.asset", header + Behaviour(81, "5e1f7e57c0de4e5a9d0e0000000000c3", "  Record:\n    old: 4\n"));
			var problems = new List<string>();
			var model = FormerNames.LoadModel(root, problems);
			var result = FormerNames.Find(root, model, problems);
			var found = result.Hits.Select(h => $"{h.Asset}:{h.Owner}.{h.Field}:{h.Old}:{(h.Override ? "override" : "key")}").OrderBy(h => h, StringComparer.Ordinal).ToList();
			var expected = new[]
			{
				"Assets/EditorHolder.asset:Record.Current:old:key",
				"Assets/Holder.asset:Holder.PairA:oldPair:key",
				"Assets/Holder.asset:Holder.Prop:oldProp:key",
				"Assets/Holder.asset:Holder.m_ref:oldRef:key",
				"Assets/Holder.asset:Record.Current:old:key",
				"Assets/Holder.asset:Wrapper.Value:oldValue:key",
				"Assets/Holder.asset:Entry.Value:oldEntry:key",
				"Assets/Holder.asset:Item.Label:m_Name:key",
				"Assets/Holder.asset:Record.Current:old:key",
				"Assets/Holder.asset:Record.Current:old:key",
				"Assets/Holder.asset:Step.S:oldStep:key",
				"Assets/Host.prefab:Base.BaseField:oldBase:key",
				"Assets/Hosts.prefab:Base2.B2:oldBase2:key",
				"Assets/Hosts.prefab:Base3.B3:oldBase3:key",
				"Assets/Hosts.prefab:GenBase.G:oldGen:key",
				"Assets/Marked.prefab:Thing.NewName:oldName:key",
				"Assets/Source.prefab:PartialThing.PartialField:oldPartial:key",
				"Assets/Source.prefab:Thing+Inner.X:x:key",
				"Assets/Source.prefab:Thing+Inner.X:x:key",
				"Assets/Source.prefab:Thing.AliasField:oldAlias:key",
				"Assets/Source.prefab:Thing.ConstantField:oldConstant:key",
				"Assets/Source.prefab:Thing.NewName:oldName:key",
				"Assets/Tests/Things/Fixtures/Broken.prefab:Thing.NewName:oldName:key",
				"Assets/Variant.prefab:Thing+Inner.X:x:override",
				"Assets/Variant.prefab:Thing+Inner.X:x:override",
				"Assets/Variant.prefab:Thing.NewName:oldName:override",
				"Assets/Variant.prefab:Thing.NewName:oldName:override",
			};
			if (!found.SequenceEqual(expected.OrderBy(e => e, StringComparer.Ordinal)))
			{
				failures.Add($"former names: found [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
			}
			if (result.Unresolved.Count != 1 || !result.Unresolved[0].Contains("fileID: 999", StringComparison.Ordinal))
			{
				failures.Add($"former names: the modification of a missing object is not the one unresolved: [{string.Join(", ", result.Unresolved)}]");
			}
			// Another namespace's attribute is no alias, so its key is one no
			// field reads.
			var expectedProblems = new[] { "Assets/Binary.asset: not text YAML", "Assets/Source.prefab:14: Thing has no serialized field otherNamespace" };
			if (problems.Count != expectedProblems.Length || !expectedProblems.All(e => problems.Any(p => p.Contains(e, StringComparison.Ordinal))))
			{
				failures.Add($"former names: problems [{string.Join(", ", problems)}], expected [{string.Join(", ", expectedProblems)}]");
			}
			// The reader itself: what follows "- key:" belongs to that key, and the
			// element's next key comes back to the element.
			var shapes = Path.Combine(root, "shapes.yaml");
			File.WriteAllText(shapes, "--- !u!114 &1\nMonoBehaviour:\n  Phases:\n  - Steps:\n    - a: 1\n    After: 2\n  - First:\n      b: 3\n    c: 4\n");
			var phases = UnityYaml.Read(shapes)[0].Child("Phases");
			var first = phases?.Items.ElementAtOrDefault(0);
			var second = phases?.Items.ElementAtOrDefault(1);
			if (phases?.Items.Count != 2
				|| first?.Child("Steps")?.Items.SingleOrDefault()?.ChildValue("a") != "1" || first.Items.Count != 0 || first.ChildValue("After") != "2"
				|| second?.Child("First")?.ChildValue("b") != "3" || second.Child("b") != null || second.ChildValue("c") != "4")
			{
				failures.Add("former names: the YAML reader does not give an element's first key what follows it");
			}
			// Each attribute once, where it is written: one for two variables,
			// one on an auto-property's backing field.
			var attributes = FormerNames.Attributes(root, model);
			if (attributes.Count(a => a.Old == "oldPair") != 1 || attributes.Count(a => a.Old == "oldProp" && a.Field == "Prop") != 1)
			{
				failures.Add($"former names: the attribute list [{string.Join(", ", attributes.Select(a => $"{a.File}:{a.Line} {a.Old}"))}]");
			}
			// A key that matches no field is a problem, unless known-unresolved.txt lists it.
			Write("Assets/Stray.asset", header + Behaviour(111, "5e1f7e57c0de4e5a9d0e0000000000c2", "  nothing: 1\n"));
			problems.Clear();
			FormerNames.Find(root, model, problems);
			if (!problems.Any(p => p.Contains("Assets/Stray.asset", StringComparison.Ordinal) && p.Contains("no serialized field nothing", StringComparison.Ordinal)))
			{
				failures.Add($"former names: a key that matches no field is not a problem: [{string.Join(", ", problems)}]");
			}
			Write("tools/namecheck/known-unresolved.txt", "# Format: <type><TAB><member><TAB><reason>\nHolder\tnothing\ta self-test entry\n");
			problems.Clear();
			FormerNames.Find(root, model, problems);
			if (problems.Any(p => p.Contains("Assets/Stray.asset", StringComparison.Ordinal)))
			{
				failures.Add($"former names: a listed key that matches no field is a problem: [{string.Join(", ", problems)}]");
			}
			File.Delete(Path.Combine(root, "Assets/Stray.asset"));
			// A managed reference of a first-party type the model does not know
			// is a problem.
			Write("Assets/Unknown.asset", header + Behaviour(91, "5e1f7e57c0de4e5a9d0e0000000000c2",
				"  references:\n    version: 2\n    RefIds:\n    - rid: 1\n      type: {class: Gone, ns: Data, asm: Assembly-CSharp}\n      data:\n        x: 1\n"));
			problems.Clear();
			FormerNames.Find(root, model, problems);
			if (!problems.Any(p => p.Contains("Assets/Unknown.asset", StringComparison.Ordinal) && p.Contains("Data.Gone", StringComparison.Ordinal)))
			{
				failures.Add($"former names: an unknown managed reference type is not a problem: [{string.Join(", ", problems)}]");
			}
			File.Delete(Path.Combine(root, "Assets/Unknown.asset"));
			// A missing script outside a fixture is a problem.
			Write("Assets/Lost.prefab", header + Behaviour(51, missingGuid, "  oldName: 1\n"));
			problems.Clear();
			FormerNames.Find(root, model, problems);
			if (!problems.Any(p => p.Contains("Assets/Lost.prefab", StringComparison.Ordinal) && p.Contains("script is missing", StringComparison.Ordinal)))
			{
				failures.Add($"former names: a missing script is not a problem: [{string.Join(", ", problems)}]");
			}
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
		return failures;
	}

	// AssemblyNameStrings (32): the strings that name Assembly-CSharp as an
	// assembly, found in code, and the list of them, which may only shrink
	// and must be gone after the split. Read without the fixture: a few
	// probe files and a small Git repository.
	private static List<string> AssemblyNameStringCases()
	{
		var failures = new List<string>();
		// Every line marked `// site` holds one site, and no other line does.
		const string game = """
			using System;
			using System.Reflection;
			using System.Runtime.CompilerServices;
			using UnityEngine.Scripting.APIUpdating;
			[assembly: InternalsVisibleTo("Assembly-CSharp")]
			public static class Probe
			{
				// Type.GetType("Probe, Assembly-CSharp") in a comment names nothing.
				private const string Qualified = "Probe, Assembly-CSharp"; // site
				private const string Game = "Assembly-CSharp"; // site
				private static readonly string Fragment = ", " + Game;
				public static Type A() => Type.GetType(Qualified, true);
				public static Type B() => Type.GetType("Probe" + ", Assembly-CSharp"); // site
				public static Assembly C() => Assembly.Load("Assembly-CSharp"); // site
				public static bool D(Type t) => t.Assembly.GetName().Name == "Assembly-CSharp"; // site
				public static bool E(Type t) => t.AssemblyQualifiedName == "Probe, Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"; // site
				public static Type F(string name) => Type.GetType($"{name}, Assembly-CSharp"); // site
				public static Type G() => Type.GetType("System.Collections.Generic.List`1[[Probe, Assembly-CSharp]], mscorlib"); // site
				public static string H() => "Assembly-CSharp is not loaded";
				public static string I() => "Cannot find " + "Assembly-CSharp";
				public static string J(string name) => $"{name} is not in Assembly-CSharp";
				public static Type K() => Type.GetType("Probe, Assembly-CSharp-Editor");
				public static bool L(string name) => name switch { "Assembly-CSharp" => true, _ => false }; // site
			#if UNITY_IOS
				public static Assembly M() => Assembly.Load(@"Assembly-CSharp"); // site
			#else
				public static Assembly M() => null;
			#endif
				[MovedFrom(true, sourceAssembly: "Assembly-CSharp")]
				private sealed class Moved { }
			}
			""";
		// A test assembly, whose constants come from another of its files.
		const string tests = """
			using System;
			public static class ProbeTests
			{
				private const string Support = "Ns.Support, Assembly-CSharp"; // site
				public static Type A() => Type.GetType(Support, true);
				public static Type B() => Type.GetType(ProbeNames.Type + ", Assembly-CSharp"); // site
				public static string C() => ProbeNames.Where + "Assembly-CSharp";
				public static Type D() => Type.GetType(ProbeNames.Qualified);
			}
			""";
		const string names = """
			public static class ProbeNames
			{
				public const string Type = "Ns.T";
				public const string Where = "the game is in ";
				public const string Qualified = Type + ", Assembly-CSharp"; // site
			}
			""";
		static List<int> Marked(string text) => text.Split('\n').Select((line, index) => (line, index))
			.Where(l => l.line.Contains("// site", StringComparison.Ordinal)).Select(l => l.index + 1).ToList();
		var found = AssemblyNameStrings.Find(new[]
		{
			("Assembly-CSharp", "Assets/Scripts/Probe.cs", game),
			("Probe.Tests", "Assets/Tests/ProbeTests.cs", tests),
			("Probe.Tests", "Assets/Tests/ProbeNames.cs", names),
		});
		foreach (var (path, text) in new[] { ("Assets/Scripts/Probe.cs", game), ("Assets/Tests/ProbeTests.cs", tests), ("Assets/Tests/ProbeNames.cs", names) })
		{
			var lines = found.TryGetValue(path, out var sites) ? sites.Select(s => s.Line).ToList() : new List<int>();
			if (!lines.SequenceEqual(Marked(text)))
			{
				failures.Add($"assembly name strings: {path}: expected sites on lines {string.Join(", ", Marked(text))}; found {string.Join(", ", lines)}");
			}
		}

		var root = Path.Combine(Path.GetTempPath(), "namecheck-assembly-names-" + Guid.NewGuid().ToString("N"));
		try
		{
			void Write(string relative, string text)
			{
				var path = Path.Combine(root, relative);
				Directory.CreateDirectory(Path.GetDirectoryName(path)!);
				File.WriteAllText(path, text, new UTF8Encoding(false));
			}
			string Probe(int sites) => "public static class Probe\n{\n"
				+ string.Concat(Enumerable.Range(0, sites).Select(i => $"\tpublic static System.Type T{i}() => System.Type.GetType(\"Probe{i}, Assembly-CSharp\");\n")) + "}\n";
			var list = AssemblyNameStrings.ListPath;
			const string header = "# path|count\n";
			Write(".editorconfig", "[**/Vendored/**.cs]\ngenerated_code = true\n");
			Write("Assets/Scripts/Probe.cs", Probe(2));
			Write("Assets/Scripts/Vendored/Old.cs", "public static class Old { public const string Name = \"Old, Assembly-CSharp\"; }\n");
			Write(list, header + "Assets/Scripts/Probe.cs|2\n");
			RunGit(root, "init", "-q");
			RunGit(root, "add", "-A");
			RunGit(root, "-c", "user.name=Namecheck", "-c", "user.email=namecheck@example.invalid", "-c", "commit.gpgsign=false", "commit", "-qm", "Probe");
			void Expect(string name, params string[] expected)
			{
				var problems = new List<string>();
				AssemblyNameStrings.Run(root, "HEAD", false, problems);
				if (problems.Count != expected.Length || expected.Any(e => !problems.Any(p => p.Contains(e, StringComparison.Ordinal))))
				{
					failures.Add($"assembly name strings: {name}: expected only {string.Join(" | ", expected)}; got: {string.Join(" | ", problems)}");
				}
			}
			Expect("the listed strings, and a vendored one");
			Write("Assets/Scripts/Probe.cs", Probe(3));
			Expect("add a string", "Assets/Scripts/Probe.cs:3: \"Probe0, Assembly-CSharp\" names Assembly-CSharp as an assembly (3 in the file, 2 allowed",
				"Assets/Scripts/Probe.cs:4:", "Assets/Scripts/Probe.cs:5:");
			Write(list, header + "Assets/Scripts/Probe.cs|3\n");
			Expect("raise the list over the base's", $"{list}: the list grew for Assets/Scripts/Probe.cs (2 → 3); it may only shrink");
			Write("Assets/Scripts/Probe.cs", Probe(1));
			Write(list, header + "Assets/Scripts/Probe.cs|2\n");
			Expect("keep a removed string in the list", $"{list}: Assets/Scripts/Probe.cs 2 → 1; update the list");
			AssemblyNameStrings.Run(root, null, true, new List<string>());
			if (!File.ReadAllLines(Path.Combine(root, list)).Contains("Assets/Scripts/Probe.cs|1"))
			{
				failures.Add("assembly name strings: --update-snapshots does not write the count of the file");
			}
			Expect("the updated list");

			// After the split: the list must be gone, and no string is allowed.
			Write("Assets/Scripts/Game/RiseAndSwine.Game.asmdef", "{ \"name\": \"RiseAndSwine.Game\" }\n");
			Expect("keep the list after the split", $"{list}: the H4d split is done", "Assets/Scripts/Probe.cs:3: \"Probe0, Assembly-CSharp\" names Assembly-CSharp as an assembly (1 in the file, 0 allowed");
			AssemblyNameStrings.Run(root, null, true, new List<string>());
			if (File.Exists(Path.Combine(root, list)))
			{
				failures.Add("assembly name strings: --update-snapshots after the split does not delete the list");
			}
			Expect("name the assembly after the split", "Assets/Scripts/Probe.cs:3: \"Probe0, Assembly-CSharp\" names Assembly-CSharp as an assembly (1 in the file, 0 allowed");
			Write("Assets/Scripts/Probe.cs", Probe(0));
			Expect("no string and no list after the split");
		}
		finally
		{
			if (Directory.Exists(root))
			{
				Directory.Delete(root, true);
			}
		}
		return failures;
	}

	// FormerNames.PartFieldRows (`--serialized-part-fields`) on a small
	// tree: a field of the enum, one inherited from a base class, an array of
	// a [Serializable] class holding it under a former name, a private
	// [SerializeField] one; and what Unity does not write inside its owner
	// and the rows must leave out: a reference to another MonoBehaviour, a
	// class without [Serializable], a private field without [SerializeField],
	// a static one, a [SerializeReference] one; a [Serializable] class that
	// holds itself stops the walk. A [SerializeReference] field whose value
	// can hold the enum, as its own type or through a class that implements
	// its interface, is a problem; one whose values cannot is not.
	private static List<string> PartFieldCases()
	{
		var failures = new List<string>();
		var root = Path.Combine(Path.GetTempPath(), "namecheck-part-fields-" + Guid.NewGuid().ToString("N"));
		try
		{
			void Write(string relative, string text, string? guid = null)
			{
				var path = Path.Combine(root, relative);
				Directory.CreateDirectory(Path.GetDirectoryName(path)!);
				File.WriteAllText(path, text);
				if (guid != null)
				{
					File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n");
				}
			}
			Write("Assets/Scripts/LegacyPartType.cs", "namespace Game { public enum LegacyPartType { Unknown, Balloon } }\n");
			Write("Assets/Scripts/Holder.cs", """
				using System;
				using System.Collections.Generic;
				using UnityEngine;
				using UnityEngine.Serialization;
				namespace Game
				{
					[Serializable]
					public class Count
					{
						[FormerlySerializedAs("type")]
						public LegacyPartType PartType;
						public Count Next;
					}
					public class Plain
					{
						public LegacyPartType Hidden;
					}
					public interface IThing
					{
					}
					[Serializable]
					public class Thing : IThing
					{
						public Count m_count;
					}
					public interface ISafe
					{
					}
					[Serializable]
					public class Safe : ISafe
					{
						public int m_number;
						public Plain m_plain;
					}
					public class Goal : MonoBehaviour
					{
						public LegacyPartType m_extra;
					}
					public class Holder : Goal
					{
						public Count[] m_counts;
						public List<Count> m_list;
						[SerializeField]
						private LegacyPartType m_own;
						private LegacyPartType m_notSerialized;
						public static LegacyPartType s_static;
						public Plain m_plain;
						public Goal m_reference;
						[SerializeReference]
						public Count m_managed;
						[SerializeReference]
						public List<IThing> m_things;
						[SerializeReference]
						public ISafe m_safe;
					}
				}
				""", "5e1f7e57c0de4e5a9d0e0000000000d1");
			var problems = new List<string>();
			var model = FormerNames.LoadModel(root, problems);
			var rows = FormerNames.PartFieldRows(root, model, problems);
			var expected = new[]
			{
				"Assets/Scripts/Holder.cs m_counts[].PartType|type Count.PartType",
				"Assets/Scripts/Holder.cs m_extra Goal.m_extra",
				"Assets/Scripts/Holder.cs m_list[].PartType|type Count.PartType",
				"Assets/Scripts/Holder.cs m_own Holder.m_own",
			};
			var expectedProblems = new[]
			{
				"Assets/Scripts/Holder.cs: Holder.m_managed is a [SerializeReference] field whose value can hold a LegacyPartType field, which the part ID rewrite does not reach",
				"Assets/Scripts/Holder.cs: Holder.m_things is a [SerializeReference] field whose value can hold a LegacyPartType field, which the part ID rewrite does not reach",
			};
			if (!problems.SequenceEqual(expectedProblems) || !rows.SequenceEqual(expected))
			{
				failures.Add($"part fields: rows [{string.Join(", ", rows)}], problems [{string.Join(", ", problems)}]");
			}
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
		return failures;
	}

	// EventTopology on a small tree: the bus with both Connect overloads, a
	// wrapper, method groups, a handler held in a field, a lambda, an #if
	// branch that declares an event type of its own and connects with an
	// owner whose type another file's branch declares, an owned Connect with
	// no Disconnect (listed apart from the leaks), a TestSupport probe that
	// connects and disconnects unmatched (left out of the summary), and an
	// event type nothing uses; then the page is current, stale and missing
	// in turn.
	private static List<string> EventTopologyCases()
	{
		var failures = new List<string>();
		var root = Path.Combine(Path.GetTempPath(), "namecheck-event-topology-" + Guid.NewGuid().ToString("N"));
		try
		{
			const string bus = """
				using System.Collections;
				using UnityEngine;
				namespace RiseAndSwine.Core
				{
					public static class EventManager
					{
						public static void Send<T>(T data) where T : Event { }
						public static void Connect<T>(OnEvent<T> handler) where T : Event { }
						public static void Connect<T>(Object owner, OnEvent<T> handler) where T : Event { }
						public static void Disconnect<T>(OnEvent<T> handler) where T : Event { }
						public static void SendOnNextUpdate<T>(MonoBehaviour sender, T data) where T : Event { sender.StartCoroutine(SendCoroutine<T>(data)); }
						public static IEnumerator SendCoroutine<T>(T data) where T : Event { yield return 0; Send<T>(data); }
						public delegate void OnEvent<T>(T data) where T : Event;
						public interface Event { }
					}
				}
				""";
			const string probe = """
				using RiseAndSwine.Core;
				using UnityEngine;
				namespace RiseAndSwine.Probes
				{
					public struct Ping : EventManager.Event { }
					public class Holder { public class Pong : EventManager.Event { } }
					public struct Silent : EventManager.Event { }
				#if PROBE_BRANCH
					public struct Branch : EventManager.Event { }
				#endif
					public class Probe : MonoBehaviour
					{
						private static readonly EventManager.OnEvent<Ping> s_handler = OnStatic;
				#if PROBE_BRANCH
						private static readonly EventManager.OnEvent<Branch> s_onBranch = branch => { };
						private BranchOwner m_branchOwner;
				#endif
						private void Awake()
						{
							EventManager.Connect<Ping>(OnPing); // connect method group
							EventManager.Connect(s_handler); // connect field
							EventManager.Connect<Ping>(this, OnPing); // connect owned
							EventManager.Connect<Holder.Pong>(this, OnPong); // connect owned, never disconnected
						}
						private void OnEnable() => EventManager.Connect<Holder.Pong>(pong => { }); // connect lambda
						private void Start() => Relay(new Ping()); // send through Relay
						private void Fire()
						{
							EventManager.Send(new Ping()); // send directly
				#if PROBE_BRANCH
							EventManager.SendOnNextUpdate(this, new Holder.Pong()); // send next update
							EventManager.Send(new Branch()); // send branch event
							EventManager.Connect(m_branchOwner, s_onBranch); // connect with an owner only the branch declares
				#endif
						}
						private void OnDestroy() => EventManager.Disconnect(new EventManager.OnEvent<Ping>(OnPing)); // disconnect
						private static void Relay<T>(T data) where T : EventManager.Event => EventManager.Send(data);
						private void OnPing(Ping ping) { }
						private void OnPong(Holder.Pong pong) { }
						private static void OnStatic(Ping ping) { }
					}
				}
				""";
			var probePath = Path.Combine(root, "Assets/Scripts/Game/Probes/Probe.cs");
			Directory.CreateDirectory(Path.GetDirectoryName(probePath)!);
			Directory.CreateDirectory(Path.Combine(root, "Assets/Scripts/Game/Core"));
			File.WriteAllText(Path.Combine(root, "Assets/Scripts/Game/Core/EventManager.cs"), bus);
			File.WriteAllText(probePath, probe);
			// An owner type in another file of the same branch: the branch's
			// compilation does not have it, so the owned Connect binds by its
			// argument count.
			File.WriteAllText(Path.Combine(root, "Assets/Scripts/Game/Probes/BranchOwner.cs"),
				"#if PROBE_BRANCH\nnamespace RiseAndSwine.Probes { public class BranchOwner : UnityEngine.MonoBehaviour { } }\n#endif\n");
			const string testSupport = "Assets/Scripts/Game/TestSupport/ProbeTestSupport.cs";
			Directory.CreateDirectory(Path.Combine(root, "Assets/Scripts/Game/TestSupport"));
			File.WriteAllText(Path.Combine(root, testSupport), """
				using RiseAndSwine.Core;
				using RiseAndSwine.Probes;
				namespace RiseAndSwine.TestSupport
				{
					public static class ProbeTestSupport
					{
						public static void Check()
						{
							EventManager.Connect<Ping>(ping => { }); // a probe that never disconnects
							EventManager.Disconnect<Ping>(ping => { }); // a probe that disconnects what it never connected
						}
					}
				}
				""");
			var problems = new List<string>();
			var topology = EventTopology.Read(root, problems);
			if (topology == null || problems.Count > 0)
			{
				failures.Add($"event topology: the probe tree cannot be read: [{string.Join(", ", problems)}]");
				return failures;
			}
			var names = topology.Events.ToDictionary(e => e.Key, e => e.Name);
			var undeclared = string.Join(", ", topology.Events.Where(e => e.Declaration == null).Select(e => e.Name));
			if (undeclared.Length > 0)
			{
				failures.Add($"event topology: expected every event type to have its declaration, also one declared in an #if branch; {undeclared} has none");
			}
			var sites = topology.Sites
				.Select(site => $"{site.Kind} {names[site.Event]} by {site.Owner} #{site.Ordinal} in {site.Place.File} via {site.Via ?? "-"} handler {site.Handler?.Text ?? "-"} owner {site.OwnerType ?? "-"}")
				.OrderBy(site => site, StringComparer.Ordinal)
				.ToList();
			const string file = "Assets/Scripts/Game/Probes/Probe.cs";
			var expected = new[]
			{
				$"Connect Holder.Pong by Probe.OnEnable #0 in {file} via - handler lambda owner -",
				$"Connect Holder.Pong by Probe.Awake #0 in {file} via - handler Probe.OnPong owner Probe",
				$"Connect Ping by Probe.Awake #1 in {file} via - handler Probe.OnPing owner -",
				$"Connect Ping by Probe.Awake #2 in {file} via - handler s_handler = Probe.OnStatic owner -",
				$"Connect Ping by Probe.Awake #3 in {file} via - handler Probe.OnPing owner Probe",
				$"Connect Ping by ProbeTestSupport.Check #0 in {testSupport} via - handler lambda owner -",
				$"Send Branch by Probe.Fire #0 in {file} via - handler - owner -",
				$"Connect Branch by Probe.Fire #0 in {file} via - handler s_onBranch = lambda owner BranchOwner",
				$"Disconnect Ping by Probe.OnDestroy #0 in {file} via - handler Probe.OnPing owner -",
				$"Disconnect Ping by ProbeTestSupport.Check #0 in {testSupport} via - handler lambda owner -",
				$"Send Holder.Pong by Probe.Fire #0 in {file} via EventManager.SendOnNextUpdate handler - owner -",
				$"Send Ping by Probe.Fire #0 in {file} via - handler - owner -",
				$"Send Ping by Probe.Start #0 in {file} via Probe.Relay handler - owner -",
			}.OrderBy(site => site, StringComparer.Ordinal).ToList();
			if (!sites.SequenceEqual(expected))
			{
				failures.Add($"event topology: expected the sites [{string.Join(" | ", expected)}], got [{string.Join(" | ", sites)}]");
			}
			var wrappers = string.Join(", ", topology.Wrappers.Select(wrapper => $"{wrapper.Name}{(wrapper.Called ? "" : " (uncalled)")}"));
			if (wrappers != "EventManager.SendCoroutine, EventManager.SendOnNextUpdate, Probe.Relay")
			{
				failures.Add($"event topology: expected the wrappers SendCoroutine, SendOnNextUpdate and Relay, got {wrappers}");
			}
			var page = EventTopology.Render(topology);
			// The leaks are the two receivers with neither an owner nor a
			// Disconnect; the owned ones are listed apart with their owner, and
			// the TestSupport probe's Connect and Disconnect are in neither list.
			foreach (var text in new[]
					 {
						 "- 4 event types, 4 send sites, 7 connect sites (3 with an owner), 2 disconnect sites.",
						 "- Event types nothing outside `TestSupport` sends (1): [`Silent`](#silent).",
						 "- Event types nothing outside `TestSupport` receives (1): [`Silent`](#silent).",
						 "### Receivers with no owner and no matching Disconnect (2)",
						 $"| [`Holder.Pong`](#holderpong) | `lambda` ([Probe.cs](../{file})) | `Probe.OnEnable` ([Probe.cs](../{file})) |",
						 $"| [`Ping`](#ping) | `s_handler = Probe.OnStatic` ([Probe.cs](../{file})) | `Probe.Awake` (2nd) ([Probe.cs](../{file})) |",
						 "### Receivers that end with their owner and have no matching Disconnect (2)",
						 $"| [`Branch`](#branch) | `s_onBranch = lambda` ([Probe.cs](../{file})) | `BranchOwner` | `Probe.Fire` ([Probe.cs](../{file})) |",
						 $"| [`Holder.Pong`](#holderpong) | `Probe.OnPong` ([Probe.cs](../{file})) | `Probe` | `Probe.Awake` ([Probe.cs](../{file})) |",
						 $"| `Probe.OnPing` ([Probe.cs](../{file})) | `Probe.Awake` (1st) ([Probe.cs](../{file})) | none | Awake | `Probe.OnDestroy` ([Probe.cs](../{file})) |",
						 $"| `s_handler = Probe.OnStatic` ([Probe.cs](../{file})) | `Probe.Awake` (2nd) ([Probe.cs](../{file})) | none | Awake | **no Disconnect** |",
						 $"| `Probe.OnPing` ([Probe.cs](../{file})) | `Probe.Awake` (3rd) ([Probe.cs](../{file})) | `Probe` | Awake | `Probe.OnDestroy` ([Probe.cs](../{file})) |",
						 $"| `Probe.OnPong` ([Probe.cs](../{file})) | `Probe.Awake` ([Probe.cs](../{file})) | `Probe` | Awake | none; ends with its owner |",
						 "| none | OnEnable | **no Disconnect** |",
						 $"| `lambda` ([ProbeTestSupport.cs](../{testSupport})) | `ProbeTestSupport.Check` ([ProbeTestSupport.cs](../{testSupport})) | none | elsewhere | **no Disconnect** |",
					 })
			{
				if (!page.Contains(text, StringComparison.Ordinal))
				{
					failures.Add($"event topology: the page does not contain \"{text}\":\n{page}");
				}
			}
			var summary = page[..page.IndexOf("\n## Probes", StringComparison.Ordinal)];
			if (summary.Contains("ProbeTestSupport", StringComparison.Ordinal) || summary.Contains("Disconnects with no matching Connect", StringComparison.Ordinal))
			{
				failures.Add($"event topology: expected the summary to leave out the TestSupport probe's Connect and Disconnect:\n{summary}");
			}

			// The check: a current page passes, also after lines move; a new
			// sender, a new event type or a missing page fails, naming what changed.
			if (!EventTopology.Write(root, problems))
			{
				failures.Add($"event topology: cannot write the page: [{string.Join(", ", problems)}]");
				return failures;
			}
			void Expect(string name, string? expectedProblem)
			{
				problems.Clear();
				EventTopology.Check(root, problems);
				var ok = expectedProblem == null
					? problems.Count == 0
					: problems.Count == 1 && problems[0].Contains(expectedProblem, StringComparison.Ordinal) && problems[0].Contains(EventTopology.Regenerate, StringComparison.Ordinal);
				if (!ok)
				{
					failures.Add($"event topology: {name}: expected {expectedProblem ?? "no problem"}, got [{string.Join(", ", problems)}]");
				}
			}
			Expect("a current page", null);
			File.WriteAllText(probePath, "// A line that moves every site.\n" + probe);
			Expect("every site moved", null);
			File.WriteAllText(probePath, probe.Replace("// send directly", "EventManager.Send(new Ping()); // send again", StringComparison.Ordinal));
			Expect("a second send in one member", "docs/events.md: stale (events changed: Ping)");
			File.WriteAllText(probePath, probe.Replace("public struct Silent", "public struct Quiet : EventManager.Event { }\n\tpublic struct Silent", StringComparison.Ordinal));
			Expect("a new event type", "docs/events.md: stale (events new: Quiet)");
			File.Delete(Path.Combine(root, EventTopology.DocPath));
			Expect("no page", "docs/events.md: missing");
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
		return failures;
	}

	// GameStateTable on a small level: a request in every state, one under a
	// state condition, one whose state depends on the source state, one in a
	// method only its caller's switch section reaches, an early exit, a
	// request after another, one after a yield, one in a lambda with a
	// state that is not a constant, a mode that rewrites a state, a receiver
	// and an effect that reaches UnityEngine.Random; then the page is current,
	// stale and missing in turn.
	private static List<string> GameStateTableCases()
	{
		var failures = new List<string>();
		var root = Path.Combine(Path.GetTempPath(), "namecheck-game-states-" + Guid.NewGuid().ToString("N"));
		try
		{
			const string level = """
				using System;
				using System.Collections;
				using UnityEngine;
				namespace RiseAndSwine.Levels
				{
					public class GameStateChanged { public LevelManager.GameState state; }
					public sealed class LevelManager : MonoBehaviour
					{
						public enum GameState { Undefined, Building, Running, Paused, Continue, Done }
						private GameState m_gameState;
						private GameMode m_gameMode;
						private bool m_ready;
						public GameState gameState { get { return m_gameState; } private set { m_gameState = value; } }
						public void SetGameState(GameState newState) { gameState = m_gameMode.SetGameState(gameState, newState); }
						private void OnDestroy() { SetGameState(GameState.Undefined); }
						public void Update()
						{
							switch (gameState)
							{
								case GameState.Running:
									UpdateRunning();
									break;
							}
							if (gameState == GameState.Building)
							{
								SetGameState(GameState.Running); // under a state condition
							}
							GameState toggle = gameState == GameState.Paused ? GameState.Continue : GameState.Paused;
							if (gameState != GameState.Building && gameState != GameState.Running)
							{
								SetGameState(toggle);
							}
						}
						private void UpdateRunning()
						{
							if (m_ready)
							{
								SetGameState(GameState.Done);
							}
						}
						private void Escape()
						{
							if (gameState == GameState.Done)
							{
								return;
							}
							SetGameState(GameState.Building);
							SetGameState(GameState.Paused);
						}
						private IEnumerator Ending()
						{
							SetGameState(GameState.Done);
							yield return null;
							SetGameState(GameState.Undefined);
						}
						private void Later(Action<Action> open)
						{
							GameState saved = gameState;
							open(() => SetGameState(saved));
						}
					}
					public abstract class GameMode
					{
						public abstract LevelManager.GameState SetGameState(LevelManager.GameState currentState, LevelManager.GameState newState);
					}
					public class PlainMode : GameMode
					{
						public override LevelManager.GameState SetGameState(LevelManager.GameState currentState, LevelManager.GameState newState)
						{
							switch (newState)
							{
								case LevelManager.GameState.Running:
									Launch();
									break;
								case LevelManager.GameState.Continue:
									if (currentState == LevelManager.GameState.Paused)
									{
										newState = LevelManager.GameState.Running;
									}
									else
									{
										newState = LevelManager.GameState.Building;
									}
									break;
							}
							return newState;
						}
						private void Launch() { UnityEngine.Random.Range(0, 1); }
					}
					public class Watcher : MonoBehaviour
					{
						private void OnStateChanged(GameStateChanged data)
						{
							if (data.state == LevelManager.GameState.Done)
							{
							}
						}
					}
				}
				""";
			var levelPath = Path.Combine(root, "Assets/Scripts/Game/Levels/LevelManager.cs");
			Directory.CreateDirectory(Path.GetDirectoryName(levelPath)!);
			File.WriteAllText(levelPath, level);
			// The tooling files come from the recorder's list (Editor-only
			// code); a driver in one of them makes a tooling request.
			const string recorder = """
				#if UNITY_EDITOR
				namespace RiseAndSwine.TestSupport
				{
					public static class GameStateRecorder
					{
						private static readonly string[] s_toolingFiles =
						{
							"Assets/Scripts/Game/TestSupport/",
							"Assets/Scripts/Desktop/Capture.cs",
						};
					}
				}
				#endif
				""";
			var recorderPath = Path.Combine(root, GameStateTable.RecorderPath);
			Directory.CreateDirectory(Path.GetDirectoryName(recorderPath)!);
			File.WriteAllText(recorderPath, recorder);
			File.WriteAllText(Path.Combine(root, "Assets/Scripts/Game/TestSupport/Driver.cs"), """
				namespace RiseAndSwine.TestSupport
				{
					public static class Driver
					{
						public static void Drive(RiseAndSwine.Levels.LevelManager manager) { manager.SetGameState(RiseAndSwine.Levels.LevelManager.GameState.Running); }
					}
				}
				""");
			var problems = new List<string>();
			var tooling = GameStateTable.ToolingFiles(root, problems);
			foreach (var (file, expectedTooling) in new[]
			{
				("Assets/Scripts/Game/TestSupport/Driver.cs", true),
				("Assets/Scripts/Desktop/Capture.cs", true),
				("Assets/Scripts/Desktop/Capture.cs.txt", false),
				("Assets/Scripts/Game/TestSupportExtra/Driver.cs", false),
			})
			{
				if (tooling == null || GameStateTable.IsTooling(tooling, file) != expectedTooling)
				{
					failures.Add($"game states: {file} must {(expectedTooling ? "" : "not ")}be tooling by the recorder's list [{string.Join(", ", tooling ?? [])}]");
				}
			}
			foreach (var (name, text, expectedProblem) in new[]
			{
				("a list that is not literals", recorder.Replace("\"Assets/Scripts/Desktop/Capture.cs\"", "Capture", StringComparison.Ordinal), "\"Capture\" is not a string literal path"),
				("a path outside Assets", recorder.Replace("\"Assets/Scripts/Desktop/Capture.cs\"", "\"Capture.cs\"", StringComparison.Ordinal), "\"\"Capture.cs\"\" is not a string literal path"),
				("an empty list", recorder.Replace("\"Assets/Scripts/Game/TestSupport/\",", "", StringComparison.Ordinal).Replace("\"Assets/Scripts/Desktop/Capture.cs\",", "", StringComparison.Ordinal), "expected an initializer"),
				("no list", recorder.Replace("s_toolingFiles", "s_otherFiles", StringComparison.Ordinal), "expected one such field, found 0"),
				("no recorder", null, ": missing"),
			})
			{
				if (text == null)
				{
					File.Delete(recorderPath);
				}
				else
				{
					File.WriteAllText(recorderPath, text);
				}
				var listProblems = new List<string>();
				if (GameStateTable.ToolingFiles(root, listProblems) != null || GameStateTable.Read(root, listProblems) != null
					|| listProblems.Count != 2 || !listProblems.All(problem => problem.StartsWith(GameStateTable.RecorderPath, StringComparison.Ordinal) && problem.Contains(expectedProblem, StringComparison.Ordinal)))
				{
					failures.Add($"game states: {name} in the recorder must fail with \"{expectedProblem}\", got [{string.Join(", ", listProblems)}]");
				}
			}
			File.WriteAllText(recorderPath, recorder);
			var table = GameStateTable.Read(root, problems);
			if (table == null || problems.Count > 0)
			{
				failures.Add($"game states: the probe level cannot be read: [{string.Join(", ", problems)}]");
				return failures;
			}
			var all = table.States.Aggregate(0UL, (mask, state) => mask | 1UL << state.Value);
			var requests = table.Requests
				.Select(request => $"{request.Owner} #{request.Ordinal}: from {GameStateTable.Set(table.States, request.From, all)} asks {GameStateTable.Requested(table.States, request, all)}")
				.ToList();
			var expected = new[]
			{
				"LevelManager.Ending #1: from any asks `Done`",
				"LevelManager.Ending #2: from any asks `Undefined`",
				"LevelManager.Escape #1: from any but `Done` asks `Building`",
				"LevelManager.Escape #2: from `Building` asks `Paused`",
				"LevelManager.Later #0: from any asks `saved` (not a constant)",
				"LevelManager.OnDestroy #0: from any asks `Undefined`",
				"LevelManager.Update #1: from `Building` asks `Running`",
				"LevelManager.Update #2: from any but `Building`, `Running` asks `Paused` from `Undefined`, `Continue`, `Done`; `Continue` from `Paused`",
				"LevelManager.UpdateRunning #0: from `Running` asks `Done`",
				"Driver.Drive #0: from any asks `Running`",
			};
			if (!requests.SequenceEqual(expected))
			{
				failures.Add($"game states: expected the requests [{string.Join(" | ", expected)}], got [{string.Join(" | ", requests)}]");
			}
			var toolRequests = string.Join(", ", table.Requests.Where(request => request.Tooling).Select(request => request.Owner));
			if (toolRequests != "Driver.Drive")
			{
				failures.Add($"game states: expected only Driver.Drive to be a tooling request, got [{toolRequests}]");
			}
			var mode = table.Modes.SingleOrDefault();
			if (mode == null || mode.Name != "PlainMode")
			{
				failures.Add($"game states: expected the one mode PlainMode, got [{string.Join(", ", table.Modes.Select(m => m.Name))}]");
				return failures;
			}
			const int running = 2, paused = 3, continued = 4, building = 1;
			if (mode.Stored[continued][paused] != 1UL << running || mode.Stored[continued][running] != 1UL << building || mode.Stored[running][paused] != 1UL << running)
			{
				failures.Add("game states: PlainMode must store Continue as Running from Paused and as Building otherwise, and Running as itself");
			}
			var effects = mode.Cases.TryGetValue(running, out var list) ? string.Join(" | ", list.Select(effect => $"{effect.Statement}: {string.Join("; ", effect.Reaches)}")) : "";
			if (effects != "Launch(): calls `UnityEngine.Random` (`PlainMode.Launch`)")
			{
				failures.Add($"game states: expected PlainMode's Running case to run Launch() and reach UnityEngine.Random, got [{effects}]");
			}
			var receivers = string.Join(", ", table.Receivers.Select(receiver => $"{receiver.Handler} {GameStateTable.Set(table.States, receiver.States, all)}"));
			if (receivers != "Watcher.OnStateChanged `Done`")
			{
				failures.Add($"game states: expected the receiver Watcher.OnStateChanged naming Done, got [{receivers}]");
			}
			var page = GameStateTable.Render(table);
			foreach (var text in new[]
					 {
						 "- Requested states no mode ever stores (1): `Continue`.",
						 "- Requests in game code whose state is not a constant (1): `LevelManager.Later` (`saved`).",
						 "| 1 `Building` |  | P | P | P |  |  |",
						 "| 3 `Paused` |  | P | P |  |  |  |",
					 })
			{
				if (!page.Contains(text, StringComparison.Ordinal))
				{
					failures.Add($"game states: the page does not contain \"{text}\":\n{page}");
				}
			}

			// The observed rows (check 28): within the bound, outside it, a
			// request only another mode makes, malformed (tooling rows too),
			// and a missing list.
			void Observe(string name, string rows, Func<GameStateTable.Table, GameStateTable.Table> narrow, params string[] expectedProblems)
			{
				foreach (var relative in GameStateTable.ObservedPaths)
				{
					var path = Path.Combine(root, relative);
					Directory.CreateDirectory(Path.GetDirectoryName(path)!);
					File.WriteAllText(path, relative == GameStateTable.ObservedPaths[0] ? rows : "# Nothing yet.\n");
				}
				problems.Clear();
				GameStateTable.CheckObserved(root, narrow(table), problems);
				var matched = problems.Count == expectedProblems.Length
					&& expectedProblems.All(expectedProblem => problems.Any(problem => problem.Contains(expectedProblem, StringComparison.Ordinal)));
				if (!matched)
				{
					failures.Add($"game states: observed {name}: expected [{string.Join(", ", expectedProblems)}], got [{string.Join(", ", problems)}]");
				}
			}
			GameStateTable.Table Same(GameStateTable.Table t) => t;
			GameStateTable.Table Constant(GameStateTable.Table t) => t with { Requests = t.Requests.Where(request => request.Dynamic == null).ToList() };
			Observe("rows within the bound", "# A comment.\n\nPlainMode Building Running Running\nPlainMode Paused Continue Running\ntool PlainMode Done Done Done\n", Same);
			Observe("a state the mode does not store", "PlainMode Paused Continue Building\n", Same,
				":1: \"PlainMode Paused Continue Building\": PlainMode does not store Building when Continue is requested from Paused");
			Observe("a request nothing makes", "PlainMode Running Running Running\ntool PlainMode Running Running Running\n", Constant,
				":1: \"PlainMode Running Running Running\": no game code request in PlainMode asks for Running from Running");
			// Every constant request moved into the code of a second mode that
			// stores what PlainMode stores: it asks only there.
			GameStateTable.Table OtherModes(GameStateTable.Table t) => Constant(t) with
			{
				Requests = Constant(t).Requests.Select(request => request with { Mode = "OtherMode" }).ToList(),
				Modes = t.Modes.Append(t.Modes[0] with { Name = "OtherMode" }).ToList(),
			};
			Observe("a request only another mode makes", "PlainMode Building Running Running\nOtherMode Building Running Running\n", OtherModes,
				":1: \"PlainMode Building Running Running\": no game code request in PlainMode asks for Running from Building");
			Observe("a request only a dynamic one covers", "PlainMode Running Running Running\n", Same);
			Observe("malformed rows",
				"OtherMode Building Running Running\nPlainMode Building Flying Running\nPlainMode Building\nPlainMode Building Running Running Running\n"
				+ "tool PlainMode Building\ntool OtherMode Building Running Running\ntool PlainMode Done Done Nowhere\ntool PlainMode Building Running Running Running\n", Same,
				":1: \"OtherMode Building Running Running\": OtherMode is not a game mode",
				":2: \"PlainMode Building Flying Running\": Flying is not a LevelManager.GameState member",
				":3: \"PlainMode Building\": expected a mode",
				":4: \"PlainMode Building Running Running Running\": expected a mode",
				":5: \"tool PlainMode Building\": expected a mode",
				":6: \"tool OtherMode Building Running Running\": OtherMode is not a game mode",
				":7: \"tool PlainMode Done Done Nowhere\": Nowhere is not a LevelManager.GameState member",
				":8: \"tool PlainMode Building Running Running Running\": expected a mode");
			Observe("empty lists", "# Nothing yet.\n", Same);
			File.Delete(Path.Combine(root, GameStateTable.ObservedPaths[1]));
			problems.Clear();
			GameStateTable.CheckObserved(root, table, problems);
			if (problems.Count != 1 || !problems[0].StartsWith(GameStateTable.ObservedPaths[1] + ": missing", StringComparison.Ordinal))
			{
				failures.Add($"game states: a missing sequence list must fail, got [{string.Join(", ", problems)}]");
			}
			File.WriteAllText(Path.Combine(root, GameStateTable.ObservedPaths[1]), "# Nothing yet.\n");
			problems.Clear();

			if (!GameStateTable.Write(root, problems))
			{
				failures.Add($"game states: cannot write the page: [{string.Join(", ", problems)}]");
				return failures;
			}
			void Expect(string name, string? expectedProblem)
			{
				problems.Clear();
				GameStateTable.Check(root, problems);
				var ok = expectedProblem == null
					? problems.Count == 0
					: problems.Count == 1 && problems[0].Contains(expectedProblem, StringComparison.Ordinal) && problems[0].Contains(GameStateTable.Regenerate, StringComparison.Ordinal);
				if (!ok)
				{
					failures.Add($"game states: {name}: expected {expectedProblem ?? "no problem"}, got [{string.Join(", ", problems)}]");
				}
			}
			Expect("a current page", null);
			File.WriteAllText(levelPath, "// A line that moves every request.\n" + level);
			Expect("every request moved", null);
			File.WriteAllText(levelPath, level.Replace("SetGameState(GameState.Running); // under a state condition", "SetGameState(GameState.Done);", StringComparison.Ordinal));
			Expect("a request that asks for another state", "docs/architecture/game-states.md: stale (states Running, Paused, Continue, Done)");
			File.Delete(Path.Combine(root, GameStateTable.DocPath));
			Expect("no page", "docs/architecture/game-states.md: missing");
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
		return failures;
	}

	// GameCode ports tools/format/first_party_files.py; both must say the same
	// about the same globs, .editorconfig files and file headers.
	private static List<string> GameCodeParity(string root)
	{
		var failures = new List<string>();
		var globs = new[]
		{
			"**/{Spine,SharpJson,MentalTools,Ionic,PlayFab}/**.cs", "**/e2d*.cs", "*.cs", "Assets/[ab]*.cs", "Assets/[!a]*.cs",
			"a\\,b.cs", "x,y.cs", "{a,{b,c}}.cs", "/Assets/X.cs", "file?.cs", "a}b.cs", "Assets/{Old,New}/**/[A-C]*.cs", "we ird.cs",
		};
		var paths = new[]
		{
			"Assets/Scripts/Assembly-CSharp/Spine/Bone.cs", "Assets/Scripts/Game/Spine.cs", "Assets/Scripts/Assembly-CSharp/e2dTerrain.cs",
			"Assets/a1.cs", "Assets/c1.cs", "Assets/Sub/a1.cs", "a,b.cs", "x,y.cs", "Assets/x,y.cs", "a.cs", "b.cs", "c.cs", "d.cs",
			"Assets/X.cs", "Sub/Assets/X.cs", "file1.cs", "file12.cs", "a}b.cs", "Assets/Old/Deep/B.cs", "Assets/New/C.cs", "Assets/Other/A.cs",
			"we ird.cs", "Assets/we ird.cs",
		};
		var temp = Path.Combine(Path.GetTempPath(), "namecheck-gamecode-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(temp);
		try
		{
			var editorconfig = "root = true\n\n[*.cs]\nindent_style = tab\n\n; a comment\n[**/{Spine,Ionic}/**.cs]\n\tgenerated_code = true\n[**/e2d*.cs]\nGenerated_Code=TRUE\n[*.md]\ngenerated_code = false\n";
			File.WriteAllText(Path.Combine(temp, ".editorconfig"), editorconfig);
			File.WriteAllText(Path.Combine(temp, "Generated.cs"), "// <auto-generated>\nclass G { }\n");
			File.WriteAllText(Path.Combine(temp, "Plain.cs"), "class P { }\n");
			var cases = new List<string>();
			foreach (var glob in globs)
			{
				var regex = GameCode.Glob(glob);
				cases.AddRange(paths.Select(path => $"{glob}\t{path}\t{regex.IsMatch(path)}"));
			}
			cases.Add("vendored\t" + string.Join("|", GameCode.VendoredGlobs(temp)));
			var vendored = GameCode.VendoredGlobs(temp).Select(g => (g, GameCode.Glob(g))).ToList();
			Directory.CreateDirectory(Path.Combine(temp, "Assets"));
			foreach (var file in new[] { "Generated.cs", "Plain.cs" })
			{
				File.Copy(Path.Combine(temp, file), Path.Combine(temp, "Assets", file));
				cases.Add($"reason\tAssets/{file}\t{GameCode.ExclusionReason(temp, "Assets/" + file, vendored) ?? "None"}");
			}
			File.WriteAllLines(Path.Combine(temp, "cases.txt"), cases);
			var script = "import sys, os\n"
				+ "sys.path.insert(0, os.path.join(sys.argv[1], 'tools', 'format'))\n"
				+ "import first_party_files as f\n"
				+ "temp = sys.argv[2]\n"
				+ "for line in open(os.path.join(temp, 'cases.txt'), encoding='utf-8').read().splitlines():\n"
				+ "    parts = line.split('\\t')\n"
				+ "    if parts[0] == 'vendored':\n"
				+ "        print('vendored\\t' + '|'.join(f.vendored_globs(temp)))\n"
				+ "    elif parts[0] == 'reason':\n"
				+ "        vendored = [(g, f.glob_regex(g)) for g in f.vendored_globs(temp)]\n"
				+ "        print('reason\\t' + parts[1] + '\\t' + str(f.exclusion_reason(temp, parts[1], vendored)))\n"
				+ "    else:\n"
				+ "        print(parts[0] + '\\t' + parts[1] + '\\t' + str(f.glob_regex(parts[0]).fullmatch(parts[1]) is not None))\n";
			File.WriteAllText(Path.Combine(temp, "parity.py"), script);
			var start = new System.Diagnostics.ProcessStartInfo("python3") { RedirectStandardOutput = true, RedirectStandardError = true };
			foreach (var arg in new[] { "-I", "-B", Path.Combine(temp, "parity.py"), root, temp })
			{
				start.ArgumentList.Add(arg);
			}
			using var process = System.Diagnostics.Process.Start(start)!;
			var output = process.StandardOutput.ReadToEnd().Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
			var error = process.StandardError.ReadToEnd();
			process.WaitForExit();
			if (process.ExitCode != 0)
			{
				failures.Add($"GameCode parity: first_party_files.py failed: {error.Trim()}");
				return failures;
			}
			for (var i = 0; i < Math.Max(cases.Count, output.Length); i++)
			{
				var mine = i < cases.Count ? cases[i] : "(none)";
				var theirs = i < output.Length ? output[i] : "(none)";
				if (mine != theirs)
				{
					failures.Add($"GameCode parity: GameCode says \"{mine}\", first_party_files.py says \"{theirs}\"");
				}
			}
			var missing = Path.Combine(temp, "no-editorconfig");
			Directory.CreateDirectory(missing);
			var problems = new List<string>();
			GameCode.Files(missing, problems);
			if (!problems.Any(p => p.Contains(".editorconfig: missing", StringComparison.Ordinal)))
			{
				failures.Add("GameCode parity: a missing .editorconfig is not a problem: " + string.Join(" | ", problems));
			}
		}
		finally
		{
			Directory.Delete(temp, recursive: true);
		}
		return failures;
	}

	private static void RunGit(string directory, params string[] args)
	{
		var start = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
		foreach (var arg in args)
		{
			start.ArgumentList.Add(arg);
		}
		using var process = System.Diagnostics.Process.Start(start)!;
		process.StandardOutput.ReadToEnd();
		var error = process.StandardError.ReadToEnd();
		process.WaitForExit();
		if (process.ExitCode != 0)
		{
			throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.Trim()}");
		}
	}

	// The modding API snapshot (ModdingApiChecks): the snapshot and version
	// rules through CheckAll, then the SemVer rules against a Git base in
	// which the fixture's snapshot is committed with a probe of each kind of
	// type the rules treat differently.
	private static void CheckModdingApi(string fixture, List<string> failures)
	{
		var versionFile = Script(fixture, "ModdingApi.cs");
		var modding = Path.GetDirectoryName(versionFile)!;
		var ns = NamespacePrefix(versionFile);
		var playback = Script(fixture, "AnimationPlayback.cs");
		var state = Script(fixture, "PlaybackState.cs");
		var enums = Script(fixture, "PlaybackEnums.cs");
		var snapshot = Path.Combine(fixture, ModdingApiChecks.SnapshotPath);
		var probe = Path.Combine(modding, "SelfTestApiProbe.cs");
		var current = ModdingApiChecks.ApiVersion.Parse(File.ReadLines(snapshot).First()["version ".Length..])!.Value;
		var patch = current with { Patch = current.Patch + 1 };
		var minor = new ModdingApiChecks.ApiVersion(current.Major, current.Minor + 1, 0);
		void SetVersion(ModdingApiChecks.ApiVersion version) => ReplaceOnce(versionFile, $"\"{current}\"", $"\"{version}\"");
		void WriteProbe(string code) => File.WriteAllText(probe, InNamespace(ns.TrimEnd('.'), code), new UTF8Encoding(false));
		var advice = "which the snapshot does not";

		Check(fixture, failures, "add a public method to the modding API without updating the snapshot",
			() => WriteProbe("public sealed partial class AnimationPlayback\n{\n\tpublic void SelfTestAdded() { }\n}\n"),
			() => File.Delete(probe),
			$"\"class {ns}AnimationPlayback | member | public void SelfTestAdded()\", {advice}");
		Check(fixture, failures, "rename a serialized field of AnimationPlayback without updating the snapshot",
			() => ReplaceOnce(playback, "private AnimationClip m_Clip;", "private AnimationClip m_SelfTestClip;"),
			Restorer(playback),
			$"no longer has \"class {ns}AnimationPlayback | serialized | m_Clip: UnityEngine.AnimationClip\"",
			$"\"class {ns}AnimationPlayback | serialized | m_SelfTestClip: UnityEngine.AnimationClip\", {advice}",
			// the prefabs and scenes that store the field lose it too
			"AnimationPlayback.m_Clip is not a serialized field");
		Check(fixture, failures, "bump ModdingApi.Version without updating the snapshot",
			() => SetVersion(patch),
			Restorer(versionFile),
			$"records version {current} but ModdingApi.Version is {patch}");
		Check(fixture, failures, "use a Unity type the stub does not declare in an API signature",
			() => WriteProbe("public sealed partial class AnimationPlayback\n{\n\tpublic UnityEngine.Rigidbody SelfTestBody => null;\n}\n"),
			() => File.Delete(probe),
			"SelfTestApiProbe.cs:5: UnityEngine.Rigidbody in the RiseAndSwine.Modding API does not resolve",
			$"\"class {ns}AnimationPlayback | member | public UnityEngine.Rigidbody SelfTestBody {{ get; }}\", {advice}");
		Check(fixture, failures, "declare a public method in an #if branch",
			() => WriteProbe("public sealed partial class AnimationPlayback\n{\n#if SELFTEST_API\n\tpublic void SelfTestEditorOnly() { }\n#endif\n}\n"),
			() => File.Delete(probe),
			"SelfTestApiProbe.cs: the RiseAndSwine.Modding API changes with #if (SELFTEST_API)");
		var reference = Path.Combine(fixture, "Assets/NameCheckApiReference");
		Check(fixture, failures, "add a folder to the modding assembly with an assembly reference",
			() =>
			{
				Directory.CreateDirectory(reference);
				File.WriteAllText(Path.Combine(reference, "SelfTest.asmref"), "{\n    \"reference\": \"RiseAndSwine.Modding\"\n}\n");
				File.WriteAllText(Path.Combine(reference, "SelfTestReferenced.cs"), "namespace SelfTest\n{\n\tpublic static class SelfTestReferenced\n\t{\n\t}\n}\n");
			},
			() => Directory.Delete(reference, recursive: true),
			$"\"class SelfTest.SelfTestReferenced | type | public static class SelfTest.SelfTestReferenced\", {advice}");

		var moved = Path.Combine(modding, "SelfTestMoved", Path.GetFileName(enums));
		CheckClean(fixture, failures, "move a modding file into a subfolder",
			() =>
			{
				Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
				File.Move(enums, moved);
				File.Move(enums + ".meta", moved + ".meta");
			},
			() =>
			{
				File.Move(moved, enums);
				File.Move(moved + ".meta", enums + ".meta");
				Directory.Delete(Path.GetDirectoryName(moved)!);
			});
		CheckClean(fixture, failures, "change only a method body and an internal member in the modding assembly",
			() =>
			{
				ReplaceOnce(state, "m_Completed = true;", "m_Completed = !false;");
				ReplaceOnce(state, "internal void ClearComplete()", "internal void SelfTestClearComplete()");
			},
			Restorer(state));
		CheckClean(fixture, failures, "add a [NonSerialized] field to a [Serializable] type of AnimationPlayback",
			() => ReplaceOnce(playback, "public bool Resolved;", "public bool Resolved;\n\n\t\t\t[NonSerialized]\n\t\t\tpublic int SelfTestCache;"),
			Restorer(playback));
		var nested = Path.Combine(modding, "SelfTestNested");
		// The modding API check leaves the nested assembly alone; only the
		// game code scope check asks what the new assembly is.
		Check(fixture, failures, "keep a folder with its own assembly definition inside the modding folder",
			() =>
			{
				Directory.CreateDirectory(nested);
				File.WriteAllText(Path.Combine(nested, "SelfTest.Nested.asmdef"), "{\n    \"name\": \"SelfTest.Nested\"\n}\n");
				File.WriteAllText(Path.Combine(nested, "SelfTestNested.cs"), "namespace SelfTest\n{\n\tpublic static class SelfTestNested\n\t{\n\t}\n}\n");
			},
			() => Directory.Delete(nested, recursive: true),
			"SelfTestNested.cs: SelfTest.Nested compiles it");

		// The cases against a Git base build on one another and on the commit
		// CheckPartTypeUsesAgainstBase makes, and they are quick: one worker
		// runs them all.
		if (!FirstWorker(ModdingApiGroup))
		{
			return;
		}

		// Against a base: the snapshot with the probe's API is committed (the
		// probe file itself stays untracked), and each case regenerates the
		// snapshot as its author would, so only the version rules can fail.
		var restoreOriginalSnapshot = Restorer(snapshot);
		var restoreOriginalSource = Restorer(versionFile, playback);
		WriteProbe("""
			public interface ISelfTestApi
			{
				void Run();
			}

			public abstract class SelfTestApiBase
			{
				public abstract void Run();

				public void Remove() { }

				protected void Widen() { }

				protected virtual void WidenVirtual() { }

				public void Generic<T>() where T : class, System.IDisposable { }

				[System.Obsolete("old")]
				public void Deprecated() { }

				[System.Obsolete("gone", true)]
				public void Gone() { }
			}

			public sealed class SelfTestApiSealed
			{
			}

			public class SelfTestApiOpen
			{
			}

			public enum SelfTestApiMode
			{
				First = 1,
			}

			""".Replace("\r\n", "\n"));
		var restoreSnapshot = restoreOriginalSnapshot;
		var restoreSource = Restorer(probe, versionFile, playback);
		var gitIdentity = new[] { "-c", "user.name=Namecheck", "-c", "user.email=namecheck@example.invalid", "-c", "commit.gpgsign=false" };
		var start = StyleChecks.Git(fixture, "rev-parse", "HEAD").Trim();
		List<string> Run(bool update = false)
		{
			var problems = new List<string>();
			ModdingApiChecks.Run(fixture, "HEAD", update, problems);
			return problems;
		}
		void Commit(string message, params string[] paths)
		{
			if (paths.Length > 0)
			{
				RunGit(fixture, ["add", "--", .. paths]);
			}
			RunGit(fixture, [.. gitIdentity, "commit", "-qm", message]);
		}
		void Case(string name, Action mutate, params string[] expected)
		{
			if (expected.Length > 0)
			{
				s_breakages++;
			}
			else
			{
				s_cleanChanges++;
			}
			mutate();
			Run(update: true);
			var problems = Run();
			if (problems.Count != expected.Length || expected.Any(e => !problems.Any(p => p.Contains(e, StringComparison.Ordinal))))
			{
				failures.Add($"modding API: {name}: expected {(expected.Length == 0 ? "no problem" : "only " + string.Join(" | ", expected))}; got: {string.Join(" | ", problems)}");
			}
			restoreSource();
			restoreSnapshot();
		}
		string Needs(string what, ModdingApiChecks.ApiVersion needed, ModdingApiChecks.ApiVersion actual) =>
			$"has {what} since the merge base ({current}), so ModdingApi.Version must be {needed} or later, not {actual}";
		const string Breaking = "a breaking change";
		const string Compatible = "a change that breaks nothing";
		try
		{
			Run(update: true);
			restoreSnapshot = Restorer(snapshot);
			RunGit(fixture, "add", ModdingApiChecks.SnapshotPath);
			RunGit(fixture, [.. gitIdentity, "commit", "-qm", "Modding API"]);

			Case("change nothing", () => { });
			Case("remove a public method without a bump",
				() => ReplaceOnce(probe, "public void Remove() { }", ""),
				Needs(Breaking, minor, current));
			Case("add a public method without a bump",
				() => ReplaceOnce(probe, "public void Remove() { }", "public void Remove() { }\n\tpublic void Added() { }"),
				Needs(Compatible, patch, current));
			Case("add a type without a bump",
				() => File.AppendAllText(probe, "namespace " + ns.TrimEnd('.') + "\n{\n\tpublic static class SelfTestApiAdded\n\t{\n\t}\n}\n"),
				Needs(Compatible, patch, current));
			Case("remove a deprecation without a bump",
				() => ReplaceOnce(probe, "[System.Obsolete(\"old\")]\n\tpublic void Deprecated()", "public void Deprecated()"),
				Needs(Compatible, patch, current));
			Case("add a member to an interface with a patch bump",
				() => { ReplaceOnce(probe, "\tvoid Run();", "\tvoid Run();\n\tvoid Stop();"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			Case("add an abstract method to an abstract class with a patch bump",
				() => { ReplaceOnce(probe, "public abstract void Run();", "public abstract void Run();\n\tpublic abstract void Stop();"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			Case("rename a serialized field of AnimationPlayback with a patch bump",
				() => { ReplaceOnce(playback, "private AnimationClip m_Clip;", "private AnimationClip m_SelfTestClip;"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			Case("change an enum value with a patch bump",
				() => { ReplaceOnce(probe, "First = 1,", "First = 2,"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			Case("make a member an Obsolete error with a patch bump",
				() => { ReplaceOnce(probe, "public void Remove() { }", "[System.Obsolete(\"gone\", true)]\n\tpublic void Remove() { }"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			Case("make an enum member an Obsolete error with a patch bump",
				() => { ReplaceOnce(probe, "First = 1,", "[System.Obsolete(\"gone\", true)]\n\tFirst = 1,"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			Case("widen a virtual method from protected to public with a patch bump",
				() => { ReplaceOnce(probe, "protected virtual void WidenVirtual()", "public virtual void WidenVirtual()"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			Case("add a constraint to a generic method with a patch bump",
				() => { ReplaceOnce(probe, "where T : class, System.IDisposable", "where T : class, System.IDisposable, new()"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			Case("seal a class with a patch bump",
				() => { ReplaceOnce(probe, "public class SelfTestApiOpen", "public sealed class SelfTestApiOpen"); SetVersion(patch); },
				Needs(Breaking, minor, patch));
			var earlier = current.Patch > 0 ? current with { Patch = current.Patch - 1 }
				: current.Minor > 0 ? current with { Minor = current.Minor - 1 }
				: current with { Major = current.Major - 1 };
			Case("move ModdingApi.Version back",
				() => SetVersion(earlier),
				$"ModdingApi.Version went back from {current} (the merge base) to {earlier}");

			Case("add a virtual method with a body to an abstract class with a patch bump",
				() => { ReplaceOnce(probe, "public abstract void Run();", "public abstract void Run();\n\tpublic virtual void Stop() { }"); SetVersion(patch); });
			Case("deprecate a member with a patch bump",
				() => { ReplaceOnce(probe, "public void Remove() { }", "[System.Obsolete(\"use Run\")]\n\tpublic void Remove() { }"); SetVersion(patch); });
			Case("add a type, an interface to a class and an enum member with a patch bump",
				() =>
				{
					ReplaceOnce(probe, "public sealed class SelfTestApiSealed\n{\n}", "public sealed class SelfTestApiSealed : System.IDisposable\n{\n\tpublic void Dispose() { }\n}\n\npublic static class SelfTestApiAdded\n{\n}");
					ReplaceOnce(probe, "First = 1,", "First = 1,\n\tSecond = 2,");
					SetVersion(patch);
				});
			Case("remove an Obsolete error with a patch bump",
				() => { ReplaceOnce(probe, "[System.Obsolete(\"gone\", true)]\n\tpublic void Gone()", "public void Gone()"); SetVersion(patch); });
			Case("widen a method that cannot be overridden from protected to public with a patch bump",
				() => { ReplaceOnce(probe, "protected void Widen()", "public void Widen()"); SetVersion(patch); });
			Case("unseal a class with a patch bump",
				() => { ReplaceOnce(probe, "public sealed class SelfTestApiSealed", "public class SelfTestApiSealed"); SetVersion(patch); });
			Case("drop a constraint of a generic method with a patch bump",
				() => { ReplaceOnce(probe, "where T : class, System.IDisposable", "where T : class"); SetVersion(patch); });
			Case("remove a public method with a minor bump",
				() => { ReplaceOnce(probe, "public void Remove() { }", ""); SetVersion(minor); });

			// A snapshot Git sees moved is followed; one the base had at a
			// path Git cannot connect to this one is not silently skipped.
			const string oldPath = "tools/namecheck/expected/modding-api-old.txt";
			RunGit(fixture, "mv", ModdingApiChecks.SnapshotPath, oldPath);
			Commit("Move the snapshot");
			RunGit(fixture, "mv", oldPath, ModdingApiChecks.SnapshotPath);
			Case("add a public method without a bump after moving the snapshot",
				() => ReplaceOnce(probe, "public void Remove() { }", "public void Remove() { }\n\tpublic void Added() { }"),
				Needs(Compatible, patch, current));
			RunGit(fixture, "mv", ModdingApiChecks.SnapshotPath, oldPath);
			const string checkSource = "tools/namecheck/ModdingApiChecks.cs";
			File.WriteAllText(Path.Combine(fixture, checkSource), "// the check\n");
			Commit("Run the check", checkSource);
			File.Copy(Path.Combine(fixture, oldPath), snapshot, overwrite: true);
			Case("lose the snapshot of a base that runs the check",
				() => { },
				"the merge base runs the modding API check but has no snapshot here");
			RunGit(fixture, "reset", "-q", "--hard", start);
			Commit("Modding API again", ModdingApiChecks.SnapshotPath);

			// From 1.0, a breaking change needs the next major version and
			// any other change the next minor one.
			var one = new ModdingApiChecks.ApiVersion(1, 0, 0);
			SetVersion(one);
			Run(update: true);
			Commit("Modding API 1.0", ModdingApiChecks.SnapshotPath);
			current = one;
			restoreSource = Restorer(probe, versionFile, playback);
			restoreSnapshot = Restorer(snapshot);
			var onePatch = new ModdingApiChecks.ApiVersion(1, 0, 1);
			var oneMinor = new ModdingApiChecks.ApiVersion(1, 1, 0);
			var two = new ModdingApiChecks.ApiVersion(2, 0, 0);
			Case("add a public method with a patch bump from 1.0",
				() => { ReplaceOnce(probe, "public void Remove() { }", "public void Remove() { }\n\tpublic void Added() { }"); SetVersion(onePatch); },
				Needs(Compatible, oneMinor, onePatch));
			Case("remove a public method with a minor bump from 1.0",
				() => { ReplaceOnce(probe, "public void Remove() { }", ""); SetVersion(oneMinor); },
				Needs(Breaking, two, oneMinor));
			Case("add a public method with a minor bump from 1.0",
				() => { ReplaceOnce(probe, "public void Remove() { }", "public void Remove() { }\n\tpublic void Added() { }"); SetVersion(oneMinor); });
			Case("remove a public method with a major bump from 1.0",
				() => { ReplaceOnce(probe, "public void Remove() { }", ""); SetVersion(two); });
			Case("fix behaviour with a patch bump from 1.0",
				() => SetVersion(onePatch));
		}
		finally
		{
			File.Delete(probe);
			RunGit(fixture, "reset", "-q", "--hard", start);
			restoreOriginalSource();
			restoreOriginalSnapshot();
		}
		s_groupsRun.Add(ModdingApiGroup);
	}

	private static void ReplaceOnce(string path, string oldText, string newText)
	{
		var text = File.ReadAllText(path);
		var at = text.IndexOf(oldText, StringComparison.Ordinal);
		if (at < 0 || text.IndexOf(oldText, at + 1, StringComparison.Ordinal) >= 0)
		{
			throw new InvalidOperationException($"{Path.GetFileName(path)} does not contain {oldText} exactly once");
		}
		File.WriteAllText(path, text[..at] + newText + text[(at + oldText.Length)..]);
	}

	/// <summary>"Ns." for the namespace a file declares, or "".</summary>
	private static string NamespacePrefix(string path)
	{
		var declared = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot().DescendantNodes()
			.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax>().FirstOrDefault();
		return declared == null ? "" : declared.Name + ".";
	}

	/// <summary>The 1-based line of the first occurrence of a text in a file.</summary>
	private static int LineOf(string path, string text)
	{
		var lines = File.ReadAllLines(path);
		var index = Array.FindIndex(lines, l => l.Contains(text, StringComparison.Ordinal));
		if (index < 0)
		{
			throw new InvalidOperationException($"{Path.GetFileName(path)} does not contain {text}");
		}
		return index + 1;
	}

	// The save key site listing is the before/after proof of a key migration
	// (H3e-4): a change of a key's text, of an argument's order or value, or
	// of a named key argument must change it, Editor-only code included, and
	// spelling a catalogue key as its literal must not. A root it cannot load
	// fails instead of listing nothing.
	private static void CheckKeySiteListing(string fixture, List<string> failures)
	{
		List<string>? before = null;
		void Case(string name, string file, string oldText, string newText, bool changes)
		{
			if (!Mine(name))
			{
				return;
			}
			s_breakages++;
			if (before == null && !Program.SaveKeySites(fixture, out before))
			{
				failures.Add($"{name}: the fixture's listing fails: {string.Join(" | ", before)}");
				before = null;
				return;
			}
			var path = Script(fixture, file);
			var restore = Restorer(path);
			try
			{
				Replace(path, oldText, newText);
				if (!Program.SaveKeySites(fixture, out var after))
				{
					failures.Add($"{name}: the listing fails: {string.Join(" | ", after)}");
				}
				else if (after.SequenceEqual(before!) == changes)
				{
					var moved = after.Except(before!).Concat(before!.Except(after)).Take(4);
					failures.Add($"{name}: the save key site listing {(changes ? "did not change" : "changed: " + string.Join(" | ", moved))}");
				}
			}
			finally
			{
				restore();
			}
		}
		Case("swap the arguments of a season key", "CakeRaceMode.cs",
			"ProgressKeys.CakeRaceSeasonId(week, year)", "ProgressKeys.CakeRaceSeasonId(year, week)", changes: true);
		Case("change a key Editor-only code saves through a SettingsData", "CakeRaceReplayTestSupport.cs",
			"const int trackIndex = 3;", "const int trackIndex = 4;", changes: true);
		Case("name the key argument of a save call", "WorkshopTutorial.cs",
			"GameProgress.SetBool(ProgressKeys.WorkshopVisited, true, GameProgress.Location.Local);",
			"GameProgress.SetBool(value: true, location: GameProgress.Location.Local, key: ProgressKeys.WorkshopVisited);", changes: false);
		Case("change a named key argument", "WorkshopTutorial.cs",
			"GameProgress.SetBool(ProgressKeys.WorkshopVisited, true, GameProgress.Location.Local);",
			"GameProgress.SetBool(value: true, location: GameProgress.Location.Local, key: ProgressKeys.WorkshopTutorial);", changes: true);
		Case("spell a catalogue key as its literal", "WorkshopButton.cs",
			"GameProgress.GetBool(ProgressKeys.WorkshopVisited,", "GameProgress.GetBool(\"Workshop_Visited\",", changes: false);
		Case("change the argument of a key helper", "LootCrateSlots.cs",
			"LootCrateSlot.GetSlotIdentifier(index);\n\t\t\tGameProgress.SetString(slotIdentifier, LootCrateSlotValues.NewSlot(",
			"LootCrateSlot.GetSlotIdentifier(index + 1);\n\t\t\tGameProgress.SetString(slotIdentifier, LootCrateSlotValues.NewSlot(", changes: true);
		// A probe file listed in two versions: only `version` differs.
		void ProbeCase(string name, Func<string, string> probe)
		{
			if (!Mine(name))
			{
				return;
			}
			s_breakages++;
			var path = Path.Combine(fixture, ProbeFolder, "KeySiteProbe.cs");
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			try
			{
				File.WriteAllText(path, probe("ProgressKeys.Scrap"));
				var first = Program.SaveKeySites(fixture, out var one);
				File.WriteAllText(path, probe("ProgressKeys.SnoutCoins"));
				var second = Program.SaveKeySites(fixture, out var two);
				if (!first || !second)
				{
					failures.Add($"{name}: the listing fails: {string.Join(" | ", first ? two : one)}");
				}
				else if (one.SequenceEqual(two))
				{
					failures.Add($"{name}: the save key site listing did not change");
				}
			}
			finally
			{
				File.Delete(path);
			}
		}
		ProbeCase("change the second key argument of a call", version => $$"""
			using RiseAndSwine.Saves;
			public static class KeySiteProbe
			{
				public static void Two([SaveKey] string first, [SaveKey] string second) { }
				public static void Call() { Two(ProgressKeys.Scrap, {{version}}); }
			}
			""");
		ProbeCase("change a key in a player-only branch", version => $$"""
			using RiseAndSwine.Saves;
			public static class KeySiteProbe
			{
			#if UNITY_EDITOR
				public static int Read() => GameProgress.GetInt(ProgressKeys.Scrap, 0, GameProgress.Location.Local, null);
			#else
				public static int Read() => GameProgress.GetInt({{version}}, 0, GameProgress.Location.Local, null);
			#endif
			}
			""");
		if (Mine("list the save key sites of a root without scripts"))
		{
			s_breakages++;
			var empty = Directory.CreateTempSubdirectory("namecheck-sites-").FullName;
			try
			{
				if (Program.SaveKeySites(empty, out _))
				{
					failures.Add("list the save key sites of a root without scripts: the listing succeeded");
				}
			}
			finally
			{
				Directory.Delete(empty, true);
			}
		}
	}

	// Probe files go in a folder of their own: game code (compiled into
	// Assembly-CSharp), whatever the game's folders are called.
	private const string ProbeFolder = "Assets/Scripts/NameCheckProbes";

	/// <summary>The one game script with this file name, wherever its folder is.</summary>
	// The allowance known-part-type-uses.txt gives a file, so the cases that
	// shrink a file's uses follow the list as each I2 step shortens it.
	private static int ListedPartTypeUses(string fixture, string file)
	{
		var relative = Path.GetRelativePath(fixture, Path.Combine(fixture, file)).Replace('\\', '/');
		foreach (var line in File.ReadLines(Path.Combine(fixture, PartTypeUses.ListPath)))
		{
			var columns = line.Split('|');
			if (!line.StartsWith('#') && columns.Length == 3 && columns[0] == relative)
			{
				return int.Parse(columns[1], System.Globalization.CultureInfo.InvariantCulture);
			}
		}
		throw new InvalidOperationException($"self-test fixture: {PartTypeUses.ListPath} has no row for {relative}");
	}

	private static string Script(string fixture, string fileName)
	{
		var found = Directory.EnumerateFiles(Path.Combine(fixture, "Assets/Scripts"), fileName, SearchOption.AllDirectories).ToList();
		if (found.Count != 1)
		{
			throw new InvalidOperationException($"self-test fixture: {found.Count} files are called {fileName}");
		}
		return found[0];
	}

	private const string SelfTestTemplateGuid = "5e1f7e57c0de4e5a9d0e000000000001";

	// A baked level in the fixture whose one record's template has a
	// component with this script GUID.
	private static void WriteLevel(string fixture, string scriptGuid)
	{
		var bakedLevelGuid = File.ReadLines(Script(fixture, "BakedLevel.cs") + ".meta")
			.First(line => line.StartsWith("guid: ", StringComparison.Ordinal))[6..].Trim();
		var template = Path.Combine(fixture, "Assets/Prefab/SelfTestTemplate.prefab");
		File.WriteAllText(template, Prefab("SelfTestTemplate", scriptGuid, ""));
		File.WriteAllText(template + ".meta", $"fileFormatVersion: 2\nguid: {SelfTestTemplateGuid}\nPrefabImporter:\n  externalObjects: {{}}\n");
		var level = Path.Combine(fixture, "Assets/LevelBaked/selftest/selftest.prefab");
		Directory.CreateDirectory(Path.GetDirectoryName(level)!);
		File.WriteAllText(level, Prefab("selftest", bakedLevelGuid,
			$"  m_sceneName: selftest\n  m_topLevelCount: 1\n  m_records:\n  - Name: SelfTestTemplate\n    ChildCount: 0\n"
			+ $"    Template: {{fileID: 100, guid: {SelfTestTemplateGuid}, type: 3}}\n    Data: 0\n"));
	}

	private static void RemoveLevel(string fixture)
	{
		File.Delete(Path.Combine(fixture, "Assets/Prefab/SelfTestTemplate.prefab"));
		File.Delete(Path.Combine(fixture, "Assets/Prefab/SelfTestTemplate.prefab.meta"));
		Directory.Delete(Path.Combine(fixture, "Assets/LevelBaked"), true);
	}

	// A prefab of one object with a Transform and one MonoBehaviour.
	private static string Prefab(string name, string scriptGuid, string fields) =>
		"%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n" +
		"--- !u!1 &100\nGameObject:\n  m_ObjectHideFlags: 0\n  serializedVersion: 6\n  m_Component:\n  - component: {fileID: 400}\n  - component: {fileID: 11400}\n" +
		$"  m_Layer: 0\n  m_Name: {name}\n  m_IsActive: 1\n" +
		"--- !u!4 &400\nTransform:\n  m_ObjectHideFlags: 0\n  m_GameObject: {fileID: 100}\n  m_Children: []\n  m_Father: {fileID: 0}\n" +
		"--- !u!114 &11400\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_GameObject: {fileID: 100}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n" +
		$"  m_Script: {{fileID: 11500000, guid: {scriptGuid}, type: 3}}\n  m_Name: \n  m_EditorClassIdentifier: \n" + fields;

	private static void BuildFixture(string root, string fixture)
	{
		CopyDirectory(Path.Combine(root, "Assets/Scripts"), Path.Combine(fixture, "Assets/Scripts"));
		// The test files with reads the wall clock check allows; the rest of
		// Assets/Tests stays out of the fixture.
		foreach (var path in WallClockTestChecks.Allowed.Select(a => a.Path).Where(p => !p.StartsWith("Assets/Scripts/", StringComparison.Ordinal)).Distinct())
		{
			CopyFile(Path.Combine(root, path), Path.Combine(fixture, path));
		}
		Directory.CreateDirectory(Path.Combine(fixture, ProbeFolder));
		// GameCode reads the vendored-code sections.
		CopyFile(Path.Combine(root, ".editorconfig"), Path.Combine(fixture, ".editorconfig"));
		// GameCode lists files with git ls-files, tracked or not ignored.
		RunGit(fixture, "init", "-q");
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
			Path.Combine(root, "Assets/Prefab/GenericButton.prefab"),
			Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab"));
		// Its GUID, which the prefab instance overrides of the self-test name.
		CopyFile(
			Path.Combine(root, "Assets/Prefab/GenericButton.prefab.meta"),
			Path.Combine(fixture, "Assets/Prefab/GenericButton.prefab.meta"));
		CopyFile(
			Path.Combine(root, "Assets/Scene/Scenes/UI/Workshop.unity"),
			Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity"));
		// The level and episode definitions LevelDefinitionData pins.
		foreach (var definition in Directory.EnumerateFiles(Path.Combine(root, LevelDefinitionData.Folder), "*.asset", SearchOption.AllDirectories))
		{
			CopyFile(definition, Path.Combine(fixture, Path.GetRelativePath(root, definition)));
		}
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
					 "level-set-members.txt", "known-unresolved.txt", "package-scripts.txt",
					 "known-legacy-animation-code.txt", "known-legacy-animation-assets.txt",
				 })
		{
			CopyFile(
				Path.Combine(root, "tools/namecheck", name),
				Path.Combine(fixture, "tools/namecheck", name));
		}
		CopyDirectory(Path.Combine(root, "tools/namecheck/expected"), Path.Combine(fixture, "tools/namecheck/expected"));
		CopyFile(Path.Combine(root, PartTypeUses.ListPath), Path.Combine(fixture, PartTypeUses.ListPath));
		CopyFile(Path.Combine(root, StaticStateChecks.ListPath), Path.Combine(fixture, StaticStateChecks.ListPath));
		CopyFile(Path.Combine(root, HiddenMessages.KnownPath), Path.Combine(fixture, HiddenMessages.KnownPath));
		// The fixture has the scripts and the test files the wall clock check
		// allows, so keep the list's rows of the files it has; the split
		// deletes the list.
		if (File.Exists(Path.Combine(root, AssemblyNameStrings.ListPath)))
		{
			Directory.CreateDirectory(Path.Combine(fixture, "tools/namecheck"));
			File.WriteAllLines(Path.Combine(fixture, AssemblyNameStrings.ListPath),
				File.ReadAllLines(Path.Combine(root, AssemblyNameStrings.ListPath))
					.Where(line => line.StartsWith('#')
						|| File.Exists(Path.Combine(fixture, line[..line.LastIndexOf('|')]))));
		}
		// A contraption blueprint (ContraptionBlueprints needs at least one).
		CopyFile(Path.Combine(root, FixtureBlueprint), Path.Combine(fixture, FixtureBlueprint));
		// The build scripts whose player defines are snapshotted.
		foreach (var path in PlayerBuildDefines.BuildScripts(root))
		{
			CopyFile(path, Path.Combine(fixture, Path.GetRelativePath(root, path)));
		}
	}

	// A component with the kinds of serialized fields, a derived class, a
	// custom editor whose OnEnable runs editorBody, and a static class whose
	// Probe runs body with a SelfTestPropertyProbe, a GameObject and a
	// Transform in scope, with more members after it.
	private static string PropertyProbe(string body, string members = "", string editorBody = "") =>
		"using System;\nusing System.Collections.Generic;\nusing UnityEditor;\nusing UnityEngine;\n\n"
		+ "public class SelfTestPropertyProbe : MonoBehaviour\n{\n"
		+ "\t[Serializable]\n\tpublic struct Icon\n\t{\n\t\tpublic string tag;\n\t\t[SerializeField] private int m_size;\n\t}\n\n"
		+ "\t[SerializeField] private Icon[] m_icons;\n\t[SerializeField] private List<Icon> m_list;\n\tpublic float offsetZ;\n"
		+ "\t[field: SerializeField] public int Count { get; private set; }\n\tprivate int m_hidden;\n\t[NonSerialized] public int skipped;\n"
		+ "\tprivate static readonly int s_shared = 1;\n}\n\n"
		+ "public class SelfTestPropertyProbeChild : SelfTestPropertyProbe\n{\n\t[SerializeField] private string m_childOnly;\n}\n\n"
		+ "[CustomEditor(typeof(SelfTestPropertyProbe))]\npublic class SelfTestPropertyProbeEditor : Editor\n{\n\tprivate void OnEnable()\n\t{\n"
		+ Indent(editorBody, 2) + "\t}\n}\n\n"
		+ "public static class SelfTestPropertyProbeUse\n{\n\tpublic static void Probe(SelfTestPropertyProbe probe, GameObject owner, Transform transform)\n\t{\n"
		+ Indent(body, 2) + "\t}\n" + Indent(members, 1) + "}\n";

	private static string Indent(string text, int tabs) =>
		string.Concat(text.Split('\n').Where(line => line.Length > 0).Select(line => new string('\t', tabs) + line + "\n"));

	private const string FixtureBlueprint = "Assets/Resources/menucontraptions/c1.bytes";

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
