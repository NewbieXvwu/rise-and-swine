using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Applies GraphicsOptions at run time: MSAA, AMD FSR 1.0 RCAS sharpening, the
// bicubic sprite keyword, VSync / frame-rate cap, rigidbody interpolation and
// the cartoon cursor. Created automatically on start-up.
//
// How RCAS is applied: RcasRendererFeature, on the project's URP renderer,
// sharpens the finished frame once, after the last camera of the stack and
// before URP copies it to the screen. The game cameras keep rendering to the
// screen and never change their target, so screen-to-world input is
// untouched. The settings panel and cheats (UI Toolkit) are drawn afterwards
// and stay unsharpened. This class only switches the feature on and off and
// sets its strength.
//
// History, so the old bugs stay fixed: an early version pointed every camera
// at a shared off-screen target from Camera.onPreCull (for supersampling as
// well). On Unity 6.6 / Metal that left the whole frame black except IMGUI,
// so it was removed together with SSAA, whose 1.5x render scale is not
// visible on Retina panels anyway. The Built-in pipeline version then drew
// RCAS from a presenter camera's command buffer; drawing it straight onto the
// screen turned the frame upside down on macOS with MSAA on (commit
// b9d80cf2). The renderer feature never draws to the screen itself.
public class DesktopGraphicsPipeline : MonoBehaviour
{
	public static DesktopGraphicsPipeline Instance { get; private set; }

	// True while frames go through the RCAS pass.
	public bool IsActive
	{
		get
		{
			return this.m_active;
		}
	}

	// Release builds: drop the leftover Debug.Log chatter (Player.log I/O) but
	// keep warnings and errors, which is what bug reports need.
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void ConfigureLogging()
	{
		if (!Debug.isDebugBuild)
		{
			Debug.unityLogger.filterLogType = LogType.Warning;
		}
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Bootstrap()
	{
		if (DesktopGraphicsPipeline.Instance != null)
		{
			return;
		}
		GameObject gameObject = new GameObject("RS Graphics Pipeline");
		UnityEngine.Object.DontDestroyOnLoad(gameObject);
		gameObject.AddComponent<DesktopGraphicsPipeline>();
		gameObject.AddComponent<DesktopSettingsPanel>();
		gameObject.AddComponent<TextSharpener>();
	}

	private void Awake()
	{
		DesktopGraphicsPipeline.Instance = this;
		this.m_pipelineAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
		if (this.m_pipelineAsset == null)
		{
			Debug.LogError("The Universal Render Pipeline asset is missing; MSAA and RCAS options have no effect.");
		}
		else
		{
			this.m_assetMsaa = this.m_pipelineAsset.msaaSampleCount;
		}
	}

	private void OnEnable()
	{
		GraphicsOptions.Changed += this.HandleOptionsChanged;
		SceneManager.sceneLoaded += this.HandleSceneLoaded;
		this.m_optionsDirty = true;
	}

	private void OnDisable()
	{
		GraphicsOptions.Changed -= this.HandleOptionsChanged;
		SceneManager.sceneLoaded -= this.HandleSceneLoaded;
		this.SetActive(false);
	}

	private void OnApplicationQuit()
	{
		GraphicsOptions.FlushIfDue(true);
	}

	// iOS and Android usually kill a suspended app without OnApplicationQuit.
	private void OnApplicationPause(bool paused)
	{
		if (paused)
		{
			GraphicsOptions.FlushIfDue(true);
		}
	}

	private void OnDestroy()
	{
		RcasRendererFeature.Enabled = false;
		// MSAA is set on the pipeline asset itself; in the Editor that change
		// would outlive Play mode, so the asset gets its own value back.
		if (this.m_pipelineAsset != null)
		{
			this.m_pipelineAsset.msaaSampleCount = this.m_assetMsaa;
		}
		if (DesktopGraphicsPipeline.Instance == this)
		{
			DesktopGraphicsPipeline.Instance = null;
		}
	}

	private void HandleOptionsChanged()
	{
		this.m_optionsDirty = true;
	}

	private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
	{
		this.m_interpolationDirty = true;
	}

	private void LateUpdate()
	{
		GraphicsOptions.EnsureLoaded();
		GraphicsOptions.FlushIfDue(!DesktopSettingsPanel.IsOpen);
		if (Singleton<Localizer>.IsInstantiated() && UserSettings.IsReady && !this.m_localeApplied)
		{
			// The saved language can only be read once UserSettings is loaded,
			// which may be after the Localizer singleton picked the system one.
			this.m_localeApplied = true;
			Singleton<Localizer>.Instance.ApplyLocaleOverride();
		}
		if (this.m_optionsDirty)
		{
			this.m_optionsDirty = false;
			this.ApplyStaticOptions();
		}
		if (this.m_interpolationDirty)
		{
			this.m_interpolationDirty = false;
			DesktopGraphicsPipeline.ApplyRigidbodyInterpolation();
		}
		this.UpdateRcas();
	}

	// Options that do not depend on the screen size.
	private void ApplyStaticOptions()
	{
		if (GraphicsOptions.Bicubic)
		{
			Shader.EnableKeyword("RS_BICUBIC");
		}
		else
		{
			Shader.DisableKeyword("RS_BICUBIC");
		}
		this.ApplyFrameRate();
		if (this.m_appliedInterpolation != GraphicsOptions.PhysicsInterpolation)
		{
			this.m_appliedInterpolation = GraphicsOptions.PhysicsInterpolation;
			DesktopGraphicsPipeline.ApplyRigidbodyInterpolation();
		}
		this.ApplyCursor();
		this.m_appliedBackbufferMsaa = -1;
	}

	private void ApplyFrameRate()
	{
		int frameRateCap = GraphicsOptions.FrameRateCap;
		if (DeviceInfo.IsDesktop)
		{
			// Desktop: VSync follows the display (60/120/144/240 Hz ProMotion).
			// targetFrameRate is ignored by Unity while VSync is on.
			QualitySettings.vSyncCount = (!GraphicsOptions.VSync) ? 0 : 1;
			Application.targetFrameRate = (frameRateCap <= 0) ? -1 : frameRateCap;
			return;
		}
		// Mobile: there is no VSync switch and -1 means the platform default
		// (30 fps on many phones), so ask for the panel's refresh rate explicitly.
		int num = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
		if (num <= 0)
		{
			num = 60;
		}
		Application.targetFrameRate = (frameRateCap <= 0) ? num : Mathf.Min(frameRateCap, num);
	}

	private void ApplyCursor()
	{
		if (!DeviceInfo.IsDesktop)
		{
			return;
		}
		if (GraphicsOptions.CartoonCursor)
		{
			if (this.m_cursorTexture == null)
			{
				this.m_cursorTexture = Resources.Load<Texture2D>("cursor");
			}
			if (this.m_cursorTexture != null)
			{
				Cursor.SetCursor(this.m_cursorTexture, Vector2.zero, CursorMode.Auto);
				return;
			}
		}
		Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
	}

	// Contraption parts set their mode in EnsureRigidbody(); this covers the
	// dynamic props placed in levels (crates, planks, bridges, loose items...).
	public static void ApplyRigidbodyInterpolation()
	{
		RigidbodyInterpolation contraptionInterpolation = GraphicsOptions.ContraptionInterpolation;
		Rigidbody[] array = UnityEngine.Object.FindObjectsByType<Rigidbody>();
		for (int i = 0; i < array.Length; i++)
		{
			Rigidbody rigidbody = array[i];
			if (rigidbody.isKinematic || rigidbody.GetComponentInParent<LootWheel>(true) != null)
			{
				continue;
			}
			rigidbody.interpolation = contraptionInterpolation;
		}
	}

	private void UpdateRcas()
	{
		this.SetBackbufferMsaa(GraphicsOptions.Msaa);
		bool active = RcasRendererFeature.Available && GraphicsOptions.Rcas && Screen.width > 0 && Screen.height > 0;
		if (active)
		{
			// FsrRcasCon(): sharpness in stops -> linear (exp2(-stops)).
			RcasRendererFeature.Con = Mathf.Pow(2f, -GraphicsOptions.RcasStops);
		}
		this.SetActive(active);
	}

	// URP takes the sample count from its pipeline asset (for the camera
	// targets and the back buffer), not from QualitySettings.
	private void SetBackbufferMsaa(int samples)
	{
		if (this.m_appliedBackbufferMsaa == samples)
		{
			return;
		}
		this.m_appliedBackbufferMsaa = samples;
		int sampleCount = Mathf.Max(1, samples);
		if (this.m_pipelineAsset != null && this.m_pipelineAsset.msaaSampleCount != sampleCount)
		{
			this.m_pipelineAsset.msaaSampleCount = sampleCount;
		}
	}

	private void SetActive(bool active)
	{
		if (this.m_active == active)
		{
			return;
		}
		this.m_active = active;
		RcasRendererFeature.Enabled = active;
	}

	private UniversalRenderPipelineAsset m_pipelineAsset;

	private int m_assetMsaa = 1;

	private bool m_active;
	private bool m_optionsDirty = true;

	private bool m_interpolationDirty = true;

	private bool m_appliedInterpolation = true;

	private int m_appliedBackbufferMsaa = -1;

	private Texture2D m_cursorTexture;

	private bool m_localeApplied;

}
