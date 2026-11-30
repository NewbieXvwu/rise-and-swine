using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Rendering rules for the Universal Render Pipeline (see
/// Assets/Editor/UrpMigration.cs).
///
/// Code: no camera callback or command-buffer hook that only the Built-in
/// pipeline calls. URP never calls them, so such code compiles and silently
/// does nothing.
///
/// Scenes and prefabs: every camera is a URP camera whose type matches the
/// clear flags it had under the Built-in pipeline (depth only or nothing:
/// Overlay, clearing depth only for depth only), and an Overlay camera sits in
/// a Base camera's stack when its file has a Base camera; URP draws an Overlay
/// camera only from a stack. A file without a Base camera (the achievement
/// popup) is stacked at run time by OverlayCameraStacking.
/// </summary>
internal static class RenderingChecks
{
	// UniversalAdditionalCameraData.cs.meta in the URP package.
	private const string UrpCameraDataGuid = "a79441f348de89743a2939f4d699eac1";

	private const int CameraClassId = 20;
	private const int MonoBehaviourClassId = 114;

	// Camera.clearFlags as serialized.
	private const int ClearDepthOnly = 3;
	private const int ClearNothing = 4;

	// UniversalAdditionalCameraData.m_CameraType.
	private const int BaseCamera = 0;
	private const int OverlayCamera = 1;

	private static readonly HashSet<string> BuiltInCameraCallbacks = new(StringComparer.Ordinal)
	{
		"OnPreCull", "OnPreRender", "OnPostRender", "OnRenderImage",
	};

	private static readonly HashSet<string> CommandBufferHooks = new(StringComparer.Ordinal)
	{
		"AddCommandBuffer", "AddCommandBufferAsync",
	};

	public static void Run(string root, List<string> problems)
	{
		CheckCode(root, problems);
		CheckCameras(root, problems);
	}

	private static void CheckCode(string root, List<string> problems)
	{
		var scripts = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scripts))
		{
			return;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		foreach (var file in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file);
			var relative = CodeModel.Relative(root, file);
			foreach (var node in tree.GetCompilationUnitRoot().DescendantNodes())
			{
				switch (node)
				{
					case MethodDeclarationSyntax method when BuiltInCameraCallbacks.Contains(method.Identifier.ValueText):
						problems.Add($"{relative}:{Line(method.Identifier)}: {method.Identifier.ValueText} is a Built-in pipeline camera callback; URP never calls it (use a renderer feature or RenderPipelineManager events)");
						break;
					case MemberAccessExpressionSyntax access when IsCameraEvent(access.Expression):
						problems.Add($"{relative}:{Line(access.Name.Identifier)}: CameraEvent.{access.Name.Identifier.ValueText} is a Built-in pipeline camera event; URP never runs it");
						break;
					case InvocationExpressionSyntax invocation when invocation.Expression is MemberAccessExpressionSyntax target &&
																	CommandBufferHooks.Contains(target.Name.Identifier.ValueText):
						problems.Add($"{relative}:{Line(target.Name.Identifier)}: {target.Name.Identifier.ValueText} attaches a command buffer to a Built-in pipeline camera event; URP never runs it");
						break;
				}
			}
		}
	}

	// CameraEvent, UnityEngine.Rendering.CameraEvent or global::...CameraEvent.
	private static bool IsCameraEvent(ExpressionSyntax expression) => expression switch
	{
		IdentifierNameSyntax name => name.Identifier.ValueText == "CameraEvent",
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "CameraEvent",
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText == "CameraEvent",
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText == "CameraEvent",
		_ => false,
	};

	private static int Line(SyntaxToken token) => token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	private sealed class CameraEntry
	{
		public long FileId { get; init; }
		public int Line { get; init; }
		public int ClearFlags { get; init; }
	}

	private sealed class CameraData
	{
		public int Line { get; init; }
		public int Type { get; init; }
		public bool ClearDepth { get; init; }
		public List<long> Stack { get; } = new();
	}

	private static void CheckCameras(string root, List<string> problems)
	{
		var assets = Path.Combine(root, "Assets");
		if (!Directory.Exists(assets))
		{
			return;
		}
		var files = Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories)
			.Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
						p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
			.OrderBy(p => p, StringComparer.Ordinal);
		foreach (var file in files)
		{
			List<YamlDocument> documents;
			try
			{
				documents = UnityYaml.Read(file);
			}
			catch (Exception e)
			{
				problems.Add($"{CodeModel.Relative(root, file)}: cannot parse YAML: {e.Message}");
				continue;
			}
			CheckCameraFile(CodeModel.Relative(root, file), documents, problems);
		}
	}

	private static void CheckCameraFile(string relative, List<YamlDocument> documents, List<string> problems)
	{
		// Keyed by the GameObject the component is on.
		var cameras = new Dictionary<long, CameraEntry>();
		var data = new Dictionary<long, CameraData>();
		foreach (var document in documents)
		{
			var gameObject = document.Child("m_GameObject") is { } owner ? UnityYaml.FileIdOf(owner.Value) : null;
			if (gameObject == null)
			{
				// Stripped prefab-instance stubs carry no fields of their own.
				continue;
			}
			if (document.ClassId == CameraClassId)
			{
				cameras[gameObject.Value] = new CameraEntry
				{
					FileId = document.FileId,
					Line = document.Line,
					ClearFlags = Int(document.Child("m_ClearFlags")?.Value, 1),
				};
			}
			else if (document.ClassId == MonoBehaviourClassId &&
					 document.Child("m_Script") is { } script &&
					 UnityYaml.ScriptGuid(script.Value) == UrpCameraDataGuid)
			{
				var entry = new CameraData
				{
					Line = document.Line,
					Type = Int(document.Child("m_CameraType")?.Value, BaseCamera),
					ClearDepth = Int(document.Child("m_ClearDepth")?.Value, 1) != 0,
				};
				if (document.Child("m_Cameras") is { } stack)
				{
					foreach (var item in stack.Items)
					{
						if (UnityYaml.FileIdOf(item.Value) is { } id && id != 0)
						{
							entry.Stack.Add(id);
						}
					}
				}
				data[gameObject.Value] = entry;
			}
		}
		if (cameras.Count == 0)
		{
			return;
		}

		// Only a Base camera's stack draws an Overlay camera.
		var stacked = data.Values.Where(d => d.Type == BaseCamera).SelectMany(d => d.Stack).ToHashSet();
		var hasBase = data.Values.Any(d => d.Type == BaseCamera);
		foreach (var (gameObject, camera) in cameras.OrderBy(c => c.Value.Line))
		{
			if (!data.TryGetValue(gameObject, out var urp))
			{
				problems.Add($"{relative}:{camera.Line}: camera {camera.FileId} has no UniversalAdditionalCameraData (run UrpMigration.Run())");
				continue;
			}
			var overlay = camera.ClearFlags is ClearDepthOnly or ClearNothing;
			if (overlay != (urp.Type == OverlayCamera))
			{
				problems.Add($"{relative}:{urp.Line}: camera {camera.FileId} has clear flags {camera.ClearFlags} but URP camera type {urp.Type}");
				continue;
			}
			if (overlay && urp.ClearDepth != (camera.ClearFlags == ClearDepthOnly))
			{
				problems.Add($"{relative}:{urp.Line}: overlay camera {camera.FileId} has clear flags {camera.ClearFlags} but m_ClearDepth {(urp.ClearDepth ? 1 : 0)}");
			}
			if (overlay && hasBase && !stacked.Contains(camera.FileId))
			{
				problems.Add($"{relative}:{urp.Line}: overlay camera {camera.FileId} is in no Base camera's stack");
			}
		}
	}

	private static int Int(string? value, int fallback) =>
		int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var result) ? result : fallback;
}
