using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using RiseAndSwine.ModLoader;

namespace RiseAndSwine.ModLoaderTests
{
	internal sealed class ModLoaderTestTempDir : IDisposable
	{
		private const string TempPrefix = "rs-modloader-test-";

		public ModLoaderTestTempDir()
		{
			RootPath = Path.Combine(Path.GetTempPath(), TempPrefix + Guid.NewGuid().ToString("N"));
			ModsPath = Path.Combine(RootPath, "mods");
			Directory.CreateDirectory(ModsPath);
		}

		public string RootPath { get; }

		public string ModsPath { get; }

		public string WriteModManifest(string folderName, string json)
		{
			string modDir = Path.Combine(ModsPath, folderName);
			Directory.CreateDirectory(modDir);
			string manifestPath = Path.Combine(modDir, ModManifest.ManifestFileName);
			File.WriteAllText(manifestPath, json, new UTF8Encoding(false));
			return modDir;
		}

		public string WriteRawModManifestBytes(string folderName, byte[] bytes)
		{
			string modDir = Path.Combine(ModsPath, folderName);
			Directory.CreateDirectory(modDir);
			string manifestPath = Path.Combine(modDir, ModManifest.ManifestFileName);
			File.WriteAllBytes(manifestPath, bytes);
			return modDir;
		}

		public string WriteFile(string relativeToRoot, string contents)
		{
			string fullPath = Path.Combine(RootPath, relativeToRoot);
			Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
			File.WriteAllText(fullPath, contents, new UTF8Encoding(false));
			return fullPath;
		}

		public void CreateSymlink(string linkRelativeToRoot, string targetFullPath, bool isDirectory)
		{
			string linkPath = Path.Combine(RootPath, linkRelativeToRoot);
			Directory.CreateDirectory(Path.GetDirectoryName(linkPath));

			if (Environment.OSVersion.Platform == PlatformID.Win32NT)
			{
				var winStart = new ProcessStartInfo("cmd.exe")
				{
					UseShellExecute = false,
					RedirectStandardError = true,
					RedirectStandardOutput = true,
					CreateNoWindow = true,
				};
				winStart.ArgumentList.Add("/c");
				winStart.ArgumentList.Add("mklink");
				if (isDirectory)
				{
					winStart.ArgumentList.Add("/D");
				}
				winStart.ArgumentList.Add(linkPath);
				winStart.ArgumentList.Add(targetFullPath);
				using (Process proc = Process.Start(winStart))
				{
					proc.WaitForExit();
					if (proc.ExitCode != 0)
					{
						Assert.Inconclusive("Windows mklink failed (likely missing symlink privilege): " + proc.StandardError.ReadToEnd());
					}
				}
				return;
			}

			var startInfo = new ProcessStartInfo("/bin/ln")
			{
				UseShellExecute = false,
				RedirectStandardError = true,
				RedirectStandardOutput = true,
				CreateNoWindow = true,
			};
			startInfo.ArgumentList.Add("-s");
			startInfo.ArgumentList.Add(targetFullPath);
			startInfo.ArgumentList.Add(linkPath);
			using (Process process = Process.Start(startInfo))
			{
				process.WaitForExit();
				Assert.That(process.ExitCode, Is.EqualTo(0), "Failed to create symlink: " + process.StandardError.ReadToEnd());
			}
		}

		public void Dispose()
		{
			if (Directory.Exists(RootPath))
			{
				Directory.Delete(RootPath, recursive: true);
			}
		}
	}

	internal sealed class RecordingModLog : IModLog
	{
		public List<(string ModId, string Message)> Warnings { get; } = new List<(string, string)>();

		public List<(string ModId, string Message)> Errors { get; } = new List<(string, string)>();

		public void LogWarning(string modId, string message)
		{
			Warnings.Add((modId, message));
		}

		public void LogError(string modId, string message)
		{
			Errors.Add((modId, message));
		}
	}
}
