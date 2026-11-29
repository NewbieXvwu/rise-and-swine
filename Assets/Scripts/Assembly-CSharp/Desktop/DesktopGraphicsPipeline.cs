using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Applies GraphicsOptions at run time: MSAA, AMD FSR 1.0 RCAS sharpening, the
// bicubic sprite keyword, VSync / frame-rate cap, rigidbody interpolation and
// the cartoon cursor. Created automatically on start-up.
//
// How RCAS is applied: the game cameras render to the screen exactly as
// before and never change their target, so screen-to-world input is
// untouched. A presenter camera renders after all of them (it draws nothing
// itself); a command buffer at its AfterEverything event copies the finished
// frame into a temporary texture, sharpens it into a second one and copies
// that back.
// The settings panel and cheats (UI Toolkit) are drawn afterwards and stay
// unsharpened.
//
// An earlier version pointed every camera at a shared off-screen target from
// Camera.onPreCull (for supersampling as well). On Unity 6.6 / Metal that
// left the whole frame black except IMGUI, so it was removed together with
// SSAA, whose 1.5x render scale is not visible on Retina panels anyway.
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
		this.m_presenter = base.gameObject.AddComponent<Camera>();
		// Draws nothing of its own: it only culls an unused layer (an empty
		// mask could let the camera be skipped) and keeps what is on screen.
		// MSAA is allowed so that it renders straight into the back buffer
		// instead of an intermediate texture of its own.
		this.m_presenter.clearFlags = CameraClearFlags.Nothing;
		this.m_presenter.cullingMask = 1 << PresenterLayer;
		this.m_presenter.depth = 10000f;
		this.m_presenter.orthographic = true;
		this.m_presenter.allowMSAA = true;
		this.m_presenter.allowHDR = false;
		this.m_presenter.useOcclusionCulling = false;
		this.m_presenter.enabled = false;
		Shader shader = Shader.Find("Hidden/RiseAndSwine/DesktopPost");
		if (shader != null && shader.isSupported)
		{
			this.m_material = new Material(shader);
			this.m_material.hideFlags = HideFlags.HideAndDontSave;
			this.m_command = new CommandBuffer();
			this.m_command.name = "RS RCAS";
			// Screen -> texture and texture -> screen use Unity's own copy, which
			// handles the screen's orientation (it differs between OpenGL and
			// Metal / D3D, and with MSAA). RCAS itself runs texture to texture,
			// where the orientation never changes. Drawing RCAS straight onto the
			// screen turned the frame upside down on macOS with MSAA on.
			this.m_command.GetTemporaryRT(FrameId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.Default);
			this.m_command.GetTemporaryRT(SharpId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.Default);
			this.m_command.Blit(BuiltinRenderTextureType.CameraTarget, FrameId);
			this.m_command.Blit(FrameId, SharpId, this.m_material, 0);
			this.m_command.Blit(SharpId, BuiltinRenderTextureType.CameraTarget);
			this.m_command.ReleaseTemporaryRT(SharpId);
			this.m_command.ReleaseTemporaryRT(FrameId);
			this.m_presenter.AddCommandBuffer(CameraEvent.AfterEverything, this.m_command);
		}
		else
		{
			Debug.LogWarning("Hidden/RiseAndSwine/DesktopPost is missing or unsupported; RCAS is disabled.");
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
		if (this.m_command != null)
		{
			this.m_command.Release();
		}
		if (this.m_material != null)
		{
			UnityEngine.Object.Destroy(this.m_material);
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
		this.UpdatePresenter();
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

	private void UpdatePresenter()
	{
		this.SetBackbufferMsaa(GraphicsOptions.Msaa);
		bool active = this.m_material != null && GraphicsOptions.Rcas && Screen.width > 0 && Screen.height > 0;
		if (active)
		{
			// FsrRcasCon(): sharpness in stops -> linear (exp2(-stops)).
			this.m_material.SetFloat(RcasConId, Mathf.Pow(2f, -GraphicsOptions.RcasStops));
		}
		this.SetActive(active);
	}

	private void SetBackbufferMsaa(int samples)
	{
		if (this.m_appliedBackbufferMsaa == samples)
		{
			return;
		}
		this.m_appliedBackbufferMsaa = samples;
		if (QualitySettings.antiAliasing != samples)
		{
			QualitySettings.antiAliasing = samples;
		}
	}

	private void SetActive(bool active)
	{
		if (this.m_active == active)
		{
			return;
		}
		this.m_active = active;
		this.m_presenter.enabled = active;
	}

	// Last layer, which the project leaves unnamed and unused.
	private const int PresenterLayer = 31;

	private static readonly int FrameId = Shader.PropertyToID("_RS_Frame");

	private static readonly int SharpId = Shader.PropertyToID("_RS_Sharp");

	private static readonly int RcasConId = Shader.PropertyToID("_RS_RcasCon");

	private Camera m_presenter;

	private Material m_material;

	private CommandBuffer m_command;

	private bool m_active;

	private bool m_optionsDirty = true;

	private bool m_interpolationDirty = true;

	private bool m_appliedInterpolation = true;

	private int m_appliedBackbufferMsaa = -1;

	private Texture2D m_cursorTexture;

	private bool m_localeApplied;

}
