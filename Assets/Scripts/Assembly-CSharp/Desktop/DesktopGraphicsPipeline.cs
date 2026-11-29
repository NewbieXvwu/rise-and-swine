using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Applies GraphicsOptions at run time: MSAA, supersampling (SSAA), AMD FSR 1.0
// RCAS sharpening, the bicubic sprite keyword, VSync / frame-rate cap, rigidbody
// interpolation and the cartoon cursor. Created automatically on start-up.
//
// How SSAA / RCAS work without breaking input:
// Every game camera keeps targetTexture == null for the whole player loop, so
// Camera.ScreenToWorldPoint / ScreenPointToRay (GuiManager.RayCast, drag & drop,
// building grid...) keep using exact screen coordinates. Only while rendering,
// from Camera.onPreCull until the frame is presented, are the cameras pointed at
// one shared off-screen target (scaled by the SSAA factor, with MSAA). A
// presenter camera that renders last resolves that target to the screen
// (4-tap box downsample + RCAS), and the original targets are restored before
// any script runs again. There is no history buffer, so no temporal smearing.
public class DesktopGraphicsPipeline : MonoBehaviour
{
	public static DesktopGraphicsPipeline Instance { get; private set; }

	// True while frames go through the off-screen target.
	public bool IsActive
	{
		get
		{
			return this.m_active;
		}
	}

	// Size of the off-screen target relative to the screen (1 when SSAA is off).
	public float EffectiveScale
	{
		get
		{
			return (!this.m_active || this.m_target == null || Screen.width <= 0) ? 1f : ((float)this.m_target.width / (float)Screen.width);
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
		this.m_presenter.clearFlags = CameraClearFlags.Nothing;
		this.m_presenter.cullingMask = 0;
		this.m_presenter.depth = 10000f;
		this.m_presenter.orthographic = true;
		this.m_presenter.allowMSAA = false;
		this.m_presenter.allowHDR = false;
		this.m_presenter.useOcclusionCulling = false;
		this.m_presenter.enabled = false;
		Shader shader = Shader.Find("Hidden/RiseAndSwine/DesktopPost");
		if (shader != null && shader.isSupported)
		{
			this.m_material = new Material(shader);
			this.m_material.hideFlags = HideFlags.HideAndDontSave;
		}
		else
		{
			Debug.LogWarning("Hidden/RiseAndSwine/DesktopPost is missing or unsupported; SSAA and RCAS are disabled.");
		}
	}

	private void OnEnable()
	{
		Camera.onPreCull += this.HandlePreCull;
		GraphicsOptions.Changed += this.HandleOptionsChanged;
		SceneManager.sceneLoaded += this.HandleSceneLoaded;
		base.StartCoroutine(this.RestoreAtEndOfFrame());
		this.m_optionsDirty = true;
	}

	private void OnDisable()
	{
		Camera.onPreCull -= this.HandlePreCull;
		GraphicsOptions.Changed -= this.HandleOptionsChanged;
		SceneManager.sceneLoaded -= this.HandleSceneLoaded;
		this.RestoreCameraTargets();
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
		this.ReleaseTarget();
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
		this.UpdateTarget();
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
			if (rigidbody.isKinematic || rigidbody.GetComponentInParent<LootWheelSpinner>() != null)
			{
				continue;
			}
			rigidbody.interpolation = contraptionInterpolation;
		}
	}

	private void UpdateTarget()
	{
		bool flag = this.m_material != null && (GraphicsOptions.Ssaa || GraphicsOptions.Rcas) && Screen.width > 0 && Screen.height > 0;
		int msaa = GraphicsOptions.Msaa;
		if (!flag)
		{
			this.SetActive(false);
			this.SetBackbufferMsaa(msaa);
			return;
		}
		int num;
		int num2;
		this.ComputeTargetSize(out num, out num2);
		int num3 = Mathf.Max(1, msaa);
		RenderTextureDescriptor desc = new RenderTextureDescriptor(num, num2, RenderTextureFormat.Default, 24);
		desc.msaaSamples = num3;
		num3 = Mathf.Max(1, SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc));
		if (this.m_target == null || this.m_target.width != num || this.m_target.height != num2 || this.m_target.antiAliasing != num3)
		{
			this.ReleaseTarget();
			this.m_target = new RenderTexture(num, num2, 24, RenderTextureFormat.Default, RenderTextureReadWrite.Default);
			this.m_target.name = "RS Frame";
			this.m_target.antiAliasing = num3;
			this.m_target.filterMode = FilterMode.Bilinear;
			this.m_target.wrapMode = TextureWrapMode.Clamp;
			this.m_target.useMipMap = false;
			this.m_target.autoGenerateMips = false;
			if (!this.m_target.Create())
			{
				Debug.LogWarning("Could not create the supersampling target; SSAA and RCAS are disabled.");
				this.ReleaseTarget();
				this.SetActive(false);
				this.SetBackbufferMsaa(msaa);
				return;
			}
		}
		// The game is drawn into the off-screen target, so MSAA lives there.
		this.SetBackbufferMsaa(0);
		this.SetActive(true);
	}

	private void ComputeTargetSize(out int width, out int height)
	{
		float num = (!GraphicsOptions.Ssaa) ? 1f : GraphicsOptions.SsaaScale;
		float num2 = (float)Screen.width;
		float num3 = (float)Screen.height;
		// Keep the target within a sane pixel budget (and the GPU texture limit):
		// 1.5x on a 16" MacBook Pro fits, a 5K/6K display gets a smaller factor.
		float num4 = Mathf.Sqrt(MaxTargetPixels / (num2 * num3));
		float num5 = (float)SystemInfo.maxTextureSize / Mathf.Max(num2, num3);
		num = Mathf.Max(1f, Mathf.Min(num, Mathf.Min(num4, num5)));
		width = Mathf.Max(1, Mathf.RoundToInt(num2 * num));
		height = Mathf.Max(1, Mathf.RoundToInt(num3 * num));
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
		if (!active)
		{
			this.RestoreCameraTargets();
			this.ReleaseTarget();
		}
	}

	private void ReleaseTarget()
	{
		if (this.m_target != null)
		{
			this.RestoreCameraTargets();
			this.m_target.Release();
			UnityEngine.Object.Destroy(this.m_target);
			this.m_target = null;
		}
	}

	private void HandlePreCull(Camera camera)
	{
		if (!this.m_active || this.m_target == null || camera == this.m_presenter || camera.cameraType != CameraType.Game || camera.targetTexture != null)
		{
			return;
		}
		camera.targetTexture = this.m_target;
		this.m_redirected.Add(camera);
	}

	private void RestoreCameraTargets()
	{
		for (int i = 0; i < this.m_redirected.Count; i++)
		{
			Camera camera = this.m_redirected[i];
			if (camera != null && camera.targetTexture == this.m_target)
			{
				camera.targetTexture = null;
			}
		}
		this.m_redirected.Clear();
	}

	// Safety net in case the presenter did not render this frame.
	private IEnumerator RestoreAtEndOfFrame()
	{
		WaitForEndOfFrame wait = new WaitForEndOfFrame();
		for (;;)
		{
			yield return wait;
			this.RestoreCameraTargets();
		}
	}

	private void OnRenderImage(RenderTexture source, RenderTexture destination)
	{
		this.RestoreCameraTargets();
		if (!this.m_active || this.m_target == null || this.m_material == null)
		{
			Graphics.Blit(source, destination);
			return;
		}
		int width = source.width;
		int height = source.height;
		RenderTexture renderTexture = this.m_target;
		RenderTexture renderTexture2 = null;
		if (this.m_target.width != width || this.m_target.height != height)
		{
			renderTexture2 = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.Default, RenderTextureReadWrite.Default);
			renderTexture2.filterMode = FilterMode.Point;
			this.m_material.SetVector(DownsampleOffsetId, new Vector4(0.25f / (float)width, 0.25f / (float)height, 0f, 0f));
			Graphics.Blit(this.m_target, renderTexture2, this.m_material, 0);
			renderTexture = renderTexture2;
		}
		if (GraphicsOptions.Rcas)
		{
			// FsrRcasCon(): sharpness in stops -> linear (exp2(-stops)).
			FilterMode filterMode = renderTexture.filterMode;
			renderTexture.filterMode = FilterMode.Point;
			this.m_material.SetFloat(RcasConId, Mathf.Pow(2f, -GraphicsOptions.RcasStops));
			Graphics.Blit(renderTexture, destination, this.m_material, 1);
			renderTexture.filterMode = filterMode;
		}
		else
		{
			Graphics.Blit(renderTexture, destination);
		}
		if (renderTexture2 != null)
		{
			RenderTexture.ReleaseTemporary(renderTexture2);
		}
	}

	// ~1.5x of a 3456x2234 (16" MacBook Pro) panel.
	private const float MaxTargetPixels = 17500000f;

	private static readonly int DownsampleOffsetId = Shader.PropertyToID("_RS_DownsampleOffset");

	private static readonly int RcasConId = Shader.PropertyToID("_RS_RcasCon");

	private Camera m_presenter;

	private Material m_material;

	private RenderTexture m_target;

	private bool m_active;

	private bool m_optionsDirty = true;

	private bool m_interpolationDirty = true;

	private bool m_appliedInterpolation = true;

	private int m_appliedBackbufferMsaa = -1;

	private Texture2D m_cursorTexture;

	private bool m_localeApplied;

	private readonly List<Camera> m_redirected = new List<Camera>();
}
