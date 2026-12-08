using System;
using UnityEngine;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Reports build capabilities of the mod loader on the current platform.
	/// </summary>
	public static class ModLoaderCapabilities
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_codeModsOverrideForTests = null;
		}

		private static bool? s_codeModsOverrideForTests;

		/// <summary>
		/// Whether this build supports loading managed code mod assemblies.
		/// False everywhere until code-mod loading lands in I6; EditMode tests
		/// override this via <see cref="OverrideCodeModsForTests" />.
		/// </summary>
		public static bool CodeMods => s_codeModsOverrideForTests ?? false;

		/// <summary>
		/// Unity BuildTarget folder name used for per-platform mod bundles
		/// under <c>bundles/&lt;BuildTarget&gt;/&lt;name&gt;</c>.
		/// </summary>
		public static string CurrentBundleTarget
		{
			get
			{
				switch (Application.platform)
				{
					case RuntimePlatform.OSXEditor:
					case RuntimePlatform.OSXPlayer:
						return "StandaloneOSX";
					case RuntimePlatform.WindowsEditor:
					case RuntimePlatform.WindowsPlayer:
						return "StandaloneWindows64";
					case RuntimePlatform.LinuxEditor:
					case RuntimePlatform.LinuxPlayer:
						return "StandaloneLinux64";
					case RuntimePlatform.IPhonePlayer:
						return "iOS";
					case RuntimePlatform.Android:
						return "Android";
					case RuntimePlatform.WebGLPlayer:
						return "WebGL";
					default:
						return Application.platform.ToString();
				}
			}
		}

		internal static IDisposable OverrideCodeModsForTests(bool enabled)
		{
			bool? previous = s_codeModsOverrideForTests;
			s_codeModsOverrideForTests = enabled;
			return new CodeModsOverrideScope(previous);
		}

		private sealed class CodeModsOverrideScope : IDisposable
		{
			private readonly bool? m_previous;
			private bool m_disposed;

			public CodeModsOverrideScope(bool? previous)
			{
				m_previous = previous;
			}

			public void Dispose()
			{
				if (m_disposed)
				{
					return;
				}
				m_disposed = true;
				s_codeModsOverrideForTests = m_previous;
			}
		}
	}
}
