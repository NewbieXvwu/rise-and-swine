using System.Diagnostics;
using UnityEngine;
using UnityEngine.UIElements;

// A small desktop overlay with the frame rate. It uses the same half-second
// sample window the old IMGUI label had. GraphicsOptions.ShowFps (the toggle in
// DesktopSettingsPanel) decides whether the overlay exists; on mobile the
// option reads false, so nothing is created.
public class FPSCounter : MonoBehaviour
{
	private const float UpdateInterval = 0.5f;

	private const int SortingOrder = 1000;

	private readonly Stopwatch stopwatch = new Stopwatch();

	private int frames;

	private string fps = string.Empty;

	private UIDocument document;

	private Label label;

	private void Awake()
	{
		DontDestroyOnLoad(base.gameObject);
		this.stopwatch.Start();
		GraphicsOptions.Changed += this.Sync;
		this.Sync();
	}

	private void OnDestroy()
	{
		GraphicsOptions.Changed -= this.Sync;
	}

	private void Update()
	{
		this.frames++;
		double elapsed = this.stopwatch.Elapsed.TotalSeconds;
		if (elapsed < UpdateInterval)
		{
			return;
		}
		this.fps = (this.frames / elapsed).ToString("f2");
		this.frames = 0;
		this.stopwatch.Restart();
		if (this.label != null)
		{
			this.label.text = this.fps;
		}
	}

	private void Sync()
	{
		if (!GraphicsOptions.ShowFps)
		{
			if (this.document != null)
			{
				this.document.enabled = false;
			}
			return;
		}
		if (this.document == null)
		{
			this.document = RuntimeUi.CreateDocument(base.gameObject, SortingOrder);
			VisualElement root = this.document.rootVisualElement;
			root.style.unityFontDefinition = RuntimeUi.PlainFont("en-EN");
			this.label = RuntimeUi.Text(this.fps, 13f, Color.white);
			this.label.name = "fps";
			this.label.style.position = Position.Absolute;
			this.label.style.left = 0f;
			this.label.style.bottom = 0f;
			this.label.style.width = 100f;
			this.label.style.height = 20f;
			this.label.style.unityTextAlign = TextAnchor.LowerLeft;
			this.label.style.whiteSpace = WhiteSpace.NoWrap;
			root.Add(this.label);
		}
		this.document.enabled = true;
	}
}
