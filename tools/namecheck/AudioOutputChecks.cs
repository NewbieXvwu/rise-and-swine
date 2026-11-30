using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Playback and playback-state reads go through Desktop/AudioOutput.cs. A
/// direct AudioSource.Play/Stop/Pause/PlayOneShot/PlayDelayed/PlayScheduled or
/// AudioSource.isPlaying/time/timeSamples call bypasses the silent clock, and a
/// direct AudioListener.pause/volume write bypasses its listener state.
/// Tests, Editor code and the two audio implementation files are exempt.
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

	public static void Run(string root, List<string> problems)
	{
		var scripts = Path.Combine(root, "Assets", "Scripts", "Assembly-CSharp");
		if (!Directory.Exists(scripts))
		{
			return;
		}
		var files = Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
			.Where(file => !Exempt(CodeModel.Relative(root, file)))
			.OrderBy(file => file, StringComparer.Ordinal)
			.ToList();
		if (files.Count == 0)
		{
			return;
		}

		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var trees = files.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file)).ToList();
		trees.Add(CSharpSyntaxTree.ParseText(Stub, options, path: Path.Combine(scripts, "AudioOutputChecksStub.cs")));
		var compilation = CSharpCompilation.Create(
			"AudioOutputChecks",
			trees,
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		foreach (var tree in trees)
		{
			if (!files.Contains(tree.FilePath))
			{
				continue;
			}
			var model = compilation.GetSemanticModel(tree);
			var relative = CodeModel.Relative(root, tree.FilePath);
			foreach (var member in tree.GetRoot().DescendantNodes().OfType<MemberAccessExpressionSyntax>())
			{
				var name = member.Name.Identifier.ValueText;
				var symbol = model.GetSymbolInfo(member).Symbol;
				var owner = symbol?.ContainingType?.ToDisplayString();
				var line = member.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				if (owner == AudioSourceType && SourceMembers.Contains(name))
				{
					problems.Add($"{relative}:{line}: AudioSource.{name} bypasses AudioOutput; use Desktop/AudioOutput.cs for playback and playback state");
				}
				else if (owner == AudioListenerType && ListenerMembers.Contains(name))
				{
					problems.Add($"{relative}:{line}: AudioListener.{name} bypasses AudioOutput; use AudioOutput.SetListenerPause/SetListenerVolume");
				}
				else if (symbol == null && SourceMembers.Contains(name) && IsAudioSourceReceiver(member.Expression, model))
				{
					problems.Add($"{relative}:{line}: AudioSource.{name} bypasses AudioOutput; use Desktop/AudioOutput.cs for playback and playback state");
				}
			}
		}
	}

	private static bool Exempt(string relative)
	{
		var path = relative.Replace('\\', '/');
		if (path is "Assets/Scripts/Assembly-CSharp/Desktop/AudioOutput.cs" or
			"Assets/Scripts/Assembly-CSharp/Desktop/SilentAudioWatcher.cs")
		{
			return true;
		}
		if (path.StartsWith("Assets/Scripts/Assembly-CSharp/TestSupport/", StringComparison.Ordinal))
		{
			return true;
		}
		foreach (var thirdParty in new[] { "Spine/", "PlayFab/", "Ionic/", "SharpJson/", "MentalTools/" })
		{
			if (path.StartsWith("Assets/Scripts/Assembly-CSharp/" + thirdParty, StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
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
