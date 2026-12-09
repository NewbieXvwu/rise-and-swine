using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace RiseAndSwine.Tests.Rendering
{
	/// <summary>Checks that every shader is one URP draws and Unity 7.0 keeps.</summary>
	// The project's shaders must be ones URP draws, and must survive Unity 7.0,
	// which drops the Built-in Render Pipeline together with fixed-function
	// ShaderLab. Unity's own parse of each shader is the authority for passes and
	// errors; only the fixed-function commands, which Unity still converts
	// silently, are found by reading the ShaderLab text.
	public class ShaderPipelineTests
	{
		// LightMode values a pass may have under URP. A pass without one counts
		// as SRPDefaultUnlit, which URP's forward renderer draws; anything else
		// (Vertex, ForwardBase, ForwardAdd, Deferred, the PrepassBase pair, which
		// surface shaders generate too) is a Built-in pipeline pass URP never
		// draws.
		private static readonly HashSet<string> UrpLightModes = new HashSet<string>
		{
			"", "SRPDefaultUnlit", "UniversalForward", "UniversalForwardOnly", "Universal2D", "UniversalGBuffer",
			"ShadowCaster", "DepthOnly", "DepthNormals", "DepthNormalsOnly", "Meta", "MotionVectors",
			"XRMotionVectors", "SceneSelectionPass", "Picking"
		};

		[Test]
		public void ShadersHaveNoErrors()
		{
			List<string> problems = new List<string>();
			foreach (string path in ShaderPipelineTests.ShaderPaths())
			{
				Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
				if (ShaderUtil.ShaderHasError(shader))
				{
					problems.Add(path + ": has errors");
				}
				foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(shader))
				{
					if (message.severity == ShaderCompilerMessageSeverity.Error)
					{
						problems.Add(path + ":" + message.line + ": " + message.message);
					}
				}
			}
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		[Test]
		public void EveryPassIsOneUrpDraws()
		{
			List<string> problems = new List<string>();
			ShaderTagId lightModeTag = new ShaderTagId("LightMode");
			foreach (string path in ShaderPipelineTests.ShaderPaths())
			{
				ShaderData data = ShaderUtil.GetShaderData(AssetDatabase.LoadAssetAtPath<Shader>(path));
				for (int i = 0; i < data.SubshaderCount; i++)
				{
					ShaderData.Subshader subshader = data.GetSubshader(i);
					for (int j = 0; j < subshader.PassCount; j++)
					{
						ShaderData.Pass pass = subshader.GetPass(j);
						string where = path + ": subshader " + i + " pass " + j + " (" + pass.Name + ")";
						if (pass.IsGrabPass)
						{
							problems.Add(where + ": GrabPass, which URP does not support");
							continue;
						}
						string lightMode = pass.FindTagValue(lightModeTag).name ?? string.Empty;
						if (!ShaderPipelineTests.UrpLightModes.Contains(lightMode))
						{
							problems.Add(where + ": LightMode \"" + lightMode + "\" is a Built-in pipeline pass URP never draws");
						}
						if (!pass.HasShaderStage(ShaderType.Vertex) || !pass.HasShaderStage(ShaderType.Fragment))
						{
							problems.Add(where + ": no vertex and fragment program (a fixed-function pass)");
						}
					}
				}
			}
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		[Test]
		public void NoFixedFunctionShaderLab()
		{
			List<string> problems = new List<string>();
			foreach (string path in ShaderPipelineTests.ShaderPaths())
			{
				problems.AddRange(ShaderLabScanner.FixedFunctionCommands(File.ReadAllText(path)).Select(found => path + ":" + found));
			}
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		[Test]
		public void ScannerIgnoresCommentsStringsAndPrograms()
		{
			const string shader =
				"Shader \"Fog { }\" {\n" +
				"\t// Fog { Mode Off }\n" +
				"\t/* SetTexture [_MainTex] */\n" +
				"\tSubShader { Pass {\n" +
				"\t\tCGPROGRAM\n" +
				"\t\tfloat Fog; float Lighting;\n" +
				"\t\tENDCG\n" +
				"\t\tFog\n" +
				"\t\t{ Mode Off }\n" +
				"\t\tLighting Off\n" +
				"\t} }\n" +
				"}\n";
			CollectionAssert.AreEqual(new[] { "8: Fog", "10: Lighting" }, ShaderLabScanner.FixedFunctionCommands(shader));
		}

		private static IEnumerable<string> ShaderPaths()
		{
			return AssetDatabase.FindAssets("t:Shader", new[] { "Assets" })
				.Select(AssetDatabase.GUIDToAssetPath)
				.Where(path => path.EndsWith(".shader"))
				.OrderBy(path => path);
		}

		// Reads ShaderLab, skipping comments, strings and the HLSL/CG program
		// blocks, and reports the fixed-function commands: Fog, SetTexture,
		// Material and BindChannels blocks, and the Lighting, AlphaTest,
		// ColorMaterial and SeparateSpecular commands.
		private static class ShaderLabScanner
		{
			private static readonly HashSet<string> BlockCommands = new HashSet<string> { "Fog", "Material", "BindChannels" };

			private static readonly HashSet<string> Commands = new HashSet<string> { "SetTexture", "Lighting", "AlphaTest", "ColorMaterial", "SeparateSpecular" };

			private static readonly Dictionary<string, string> ProgramEnds = new Dictionary<string, string>
			{
				{ "CGPROGRAM", "ENDCG" }, { "CGINCLUDE", "ENDCG" }, { "HLSLPROGRAM", "ENDHLSL" }, { "HLSLINCLUDE", "ENDHLSL" }, { "GLSLPROGRAM", "ENDGLSL" }
			};

			public static List<string> FixedFunctionCommands(string text)
			{
				List<KeyValuePair<int, string>> tokens = ShaderLabScanner.Tokens(text);
				List<string> found = new List<string>();
				for (int i = 0; i < tokens.Count; i++)
				{
					string token = tokens[i].Value;
					bool block = ShaderLabScanner.BlockCommands.Contains(token) && i + 1 < tokens.Count && tokens[i + 1].Value == "{";
					if (block || ShaderLabScanner.Commands.Contains(token))
					{
						found.Add(tokens[i].Key + ": " + token);
					}
				}
				return found;
			}

			// (line, token) pairs: identifiers and single punctuation characters.
			private static List<KeyValuePair<int, string>> Tokens(string text)
			{
				List<KeyValuePair<int, string>> tokens = new List<KeyValuePair<int, string>>();
				int line = 1;
				string programEnd = null;
				int i = 0;
				while (i < text.Length)
				{
					char c = text[i];
					if (c == '\n')
					{
						line++;
						i++;
					}
					else if (char.IsWhiteSpace(c))
					{
						i++;
					}
					else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
					{
						while (i < text.Length && text[i] != '\n')
						{
							i++;
						}
					}
					else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
					{
						int end = text.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
						end = (end < 0) ? text.Length : end + 2;
						line += ShaderLabScanner.Lines(text, i, end);
						i = end;
					}
					else if (c == '"')
					{
						int end = i + 1;
						while (end < text.Length && text[end] != '"' && text[end] != '\n')
						{
							end++;
						}
						i = end + 1;
					}
					else if (char.IsLetter(c) || c == '_')
					{
						int start = i;
						while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
						{
							i++;
						}
						string word = text.Substring(start, i - start);
						if (programEnd != null)
						{
							if (word == programEnd)
							{
								programEnd = null;
							}
						}
						else if (ShaderLabScanner.ProgramEnds.TryGetValue(word, out string end))
						{
							programEnd = end;
						}
						else
						{
							tokens.Add(new KeyValuePair<int, string>(line, word));
						}
					}
					else
					{
						if (programEnd == null)
						{
							tokens.Add(new KeyValuePair<int, string>(line, c.ToString()));
						}
						i++;
					}
				}
				return tokens;
			}

			private static int Lines(string text, int start, int end)
			{
				int count = 0;
				for (int i = start; i < end; i++)
				{
					if (text[i] == '\n')
					{
						count++;
					}
				}
				return count;
			}
		}
	}
}
