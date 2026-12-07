using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Playback and playback-state reads go through Desktop/AudioOutput.cs. A
/// direct AudioSource.Play/Stop/Pause/PlayOneShot/PlayDelayed/PlayScheduled or
/// AudioSource.isPlaying/time/timeSamples call bypasses the silent clock, and a
/// direct AudioListener.pause/volume write bypasses its listener state.
/// Only game code is checked (GameCode: what Assembly-CSharp compiles, not
/// vendored code), in every #if branch; code in a TestSupport folder and code
/// inside the classes AudioOutput and SilentAudioWatcher (the implementation,
/// one class each in any namespace) is exempt.
///
/// The project does not compile outside Unity. A minimal UnityEngine stub lets
/// Roslyn bind exactly the audio members above (and leaves ParticleSystem,
/// Animation and other same-named methods unbound); a syntax fallback covers
/// GetComponent&lt;AudioSource&gt;().Play().
/// </summary>
internal static class AudioOutputChecks
{
	private const string AudioSourceType = "UnityEngine.AudioSource";
	private const string AudioListenerType = "UnityEngine.AudioListener";

	private const string Stub = @"namespace UnityEngine
{
	public class Object {}
	public class Component : Object { public T GetComponent<T>() { return default(T); } }
	public class Behaviour : Component { public bool enabled; public bool isActiveAndEnabled; }
	public class MonoBehaviour : Behaviour {}
	public class AudioClip : Object { public float length; public int frequency; }
	public class AudioSource : Behaviour
	{
		public AudioClip clip;
		public bool loop;
		public float pitch;
		public float volume;
		public bool mute;
		public bool isPlaying { get { return false; } }
		public float time { get; set; }
		public int timeSamples { get; set; }
		public void Play() {}
		public void Stop() {}
		public void Pause() {}
		public void UnPause() {}
		public void PlayOneShot(AudioClip clip) {}
		public void PlayOneShot(AudioClip clip, float volumeScale) {}
		public void PlayDelayed(float delay) {}
		public void PlayScheduled(double time) {}
		public static void PlayClipAtPoint(AudioClip clip, Vector3 position) {}
	}
	public struct Vector3 {}
	public class AudioListener : Behaviour
	{
		public static bool pause { get; set; }
		public static float volume { get; set; }
	}
}";

	private static readonly HashSet<string> SourceMembers = new(StringComparer.Ordinal)
	{
		"Play", "PlayOneShot", "PlayDelayed", "PlayScheduled", "PlayClipAtPoint",
		"Stop", "Pause", "UnPause", "isPlaying", "time", "timeSamples",
	};

	private static readonly HashSet<string> ListenerMembers = new(StringComparer.Ordinal)
	{
		"pause", "volume",
	};

	private static readonly HashSet<string> ComponentCalls = new(StringComparer.Ordinal)
	{
		"GetComponent", "GetComponentInChildren", "GetComponentInParent", "AddComponent",
	};

	// The classes that implement the audio output. Code inside them is exempt,
	// wherever their files are; any other type in the same file is checked.
	private static readonly string[] Implementations = { "AudioOutput", "SilentAudioWatcher" };

	public static void Run(string root, List<string> problems)
	{
		var scripts = Path.Combine(root, "Assets", "Scripts");
		var files = GameCode.Files(root, problems)
			.Where(file => !GameCode.IsTestSupport(CodeModel.Relative(root, file)))
			.ToList();
		if (files.Count == 0)
		{
			return;
		}

		// Every file in every combination of the symbols its #if directives
		// test (PhysicsQueryChecks.SymbolSets); the compilation binds each
		// variant against the other files as parsed without symbols.
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var variants = files.Select(file =>
		{
			var text = File.ReadAllText(file);
			return (File: file, Trees: PhysicsQueryChecks.SymbolSets(text)
				.Select(symbols => Sources.Parse(text, options.WithPreprocessorSymbols(symbols), file))
				.ToList());
		}).ToList();
		var exempt = Implementations.Select(name => (Name: name,
			Namespace: GameCode.OnlyClass(name, variants.SelectMany(v => v.Trees).Select(t => t.GetRoot()), problems, "the audio output check"))).ToList();
		var baseTrees = variants.Select(v => v.Trees[0]).ToList();
		var compilation = CSharpCompilation.Create(
			"AudioOutputChecks",
			baseTrees.Append(CSharpSyntaxTree.ParseText(Stub, options, path: Path.Combine(scripts, "AudioOutputChecksStub.cs"))),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		foreach (var (file, trees) in variants)
		{
			var relative = CodeModel.Relative(root, file);
			var found = new SortedSet<(int Line, string Message)>();
			foreach (var tree in trees)
			{
				var variant = tree == trees[0] ? compilation : compilation.ReplaceSyntaxTree(trees[0], tree);
				Collect(tree, variant.GetSemanticModel(tree), found, node => exempt.Any(e => GameCode.InsideClass(node, e.Name, e.Namespace)));
			}
			foreach (var (line, message) in found)
			{
				problems.Add($"{relative}:{line}: {message}");
			}
		}
	}

	private static void Collect(SyntaxTree tree, SemanticModel model, SortedSet<(int, string)> found, Func<SyntaxNode, bool> exempt)
	{
		foreach (var member in tree.GetRoot().DescendantNodes().OfType<MemberAccessExpressionSyntax>())
		{
			var name = member.Name.Identifier.ValueText;
			// Every finding below needs one of these names; binding the other
			// member accesses of all the game code cost most of the check.
			if (!SourceMembers.Contains(name) && !ListenerMembers.Contains(name))
			{
				continue;
			}
			if (exempt(member))
			{
				continue;
			}
			var symbol = model.GetSymbolInfo(member).Symbol;
			var owner = symbol?.ContainingType?.ToDisplayString();
			var line = member.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			if (owner == AudioSourceType && SourceMembers.Contains(name))
			{
				found.Add((line, $"AudioSource.{name} bypasses AudioOutput; use AudioOutput for playback and playback state"));
			}
			else if (owner == AudioListenerType && ListenerMembers.Contains(name))
			{
				found.Add((line, $"AudioListener.{name} bypasses AudioOutput; use AudioOutput.SetListenerPause/SetListenerVolume"));
			}
			else if (symbol == null && SourceMembers.Contains(name) && IsAudioSourceReceiver(member.Expression, model))
			{
				found.Add((line, $"AudioSource.{name} bypasses AudioOutput; use AudioOutput for playback and playback state"));
			}
		}
	}

	private static bool IsAudioSourceReceiver(ExpressionSyntax expression, SemanticModel model)
	{
		if (model.GetTypeInfo(expression).Type?.ToDisplayString() == AudioSourceType)
		{
			return true;
		}
		if (expression is InvocationExpressionSyntax invocation &&
			invocation.Expression is GenericNameSyntax generic)
		{
			return ComponentCalls.Contains(generic.Identifier.ValueText) &&
				generic.TypeArgumentList.Arguments.Any(argument => argument.ToString() == "AudioSource");
		}
		return false;
	}
}
