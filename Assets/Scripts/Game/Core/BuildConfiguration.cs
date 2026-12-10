using System;

namespace RiseAndSwine.Core
{
	/// <summary>The build settings read from Resources/gameConfig. Several of them describe Rovio's old build variants (China, AppUp, HD, content-limited); they stay because code still branches on them.</summary>
	[Serializable]
	public class BuildConfiguration
	{
		public bool EnableRovioNews { get; set; }

		public bool EnableCheats { get; set; }

		public bool LessCheats { get; set; }

		public bool EnableTrialModeSimulation { get; set; }

		public string SvnRevision { get; set; }

		public string ApplicationVersion { get; set; }

		public bool BuildTypeChina { get; set; }

		public bool BuildTypeAppUp { get; set; }

		public bool BuildTypeHD { get; set; }

		public bool BuildTypeContentLimited { get; set; }

		public bool DevelopmentBuild { get; set; }

		public bool ScriptDebugging { get; set; }
	}
}
