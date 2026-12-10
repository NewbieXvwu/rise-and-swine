using System.Diagnostics;
using RiseAndSwine.Presentation;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseAndSwine.Core
{
	/// <summary>The optional frame rate overlay.</summary>
	// A small desktop overlay with the frame rate. It uses the same half-second
	// sample window the old IMGUI label had. GraphicsOptions.ShowFps (the toggle in
	// DesktopSettingsPanel) decides whether the overlay exists; on mobile the
	// option reads false, so nothing is created.
	public class FPSCounter : MonoBehaviour
	{
		// Size of the counter's label, in UI points.
		private const float LabelFontSize = 13f;

		private const float LabelWidth = 100f;

		private const float LabelHeight = 20f;

		private const float UpdateInterval = 0.5f;

		private const int SortingOrder = 1000;

		private readonly Stopwatch stopwatch = new Stopwatch();

		private int frames;

		private string fps = string.Empty;

		private UIDocument document;

		private Label label;

		private void Awake()
		{
			DontDestroyOnLoad(gameObject);
			stopwatch.Start();
			GraphicsOptions.Changed += Sync;
			Sync();
		}

		private void OnDestroy()
		{
			GraphicsOptions.Changed -= Sync;
		}

		private void Update()
		{
			frames++;
			double elapsed = stopwatch.Elapsed.TotalSeconds;
			if (elapsed < UpdateInterval)
			{
				return;
			}
			fps = (frames / elapsed).ToString("f2");
			frames = 0;
			stopwatch.Restart();
			if (label != null)
			{
				label.text = fps;
			}
		}

		private void Sync()
		{
			if (!GraphicsOptions.ShowFps)
			{
				if (document != null)
				{
					document.enabled = false;
				}
				return;
			}
			if (document == null)
			{
				document = RuntimeUi.CreateDocument(gameObject, SortingOrder);
				VisualElement root = document.rootVisualElement;
				root.style.unityFontDefinition = RuntimeUi.PlainFont("en-EN");
				label = RuntimeUi.Text(fps, LabelFontSize, Color.white);
				label.name = "fps";
				label.style.position = Position.Absolute;
				label.style.left = 0f;
				label.style.bottom = 0f;
				label.style.width = LabelWidth;
				label.style.height = LabelHeight;
				label.style.unityTextAlign = TextAnchor.LowerLeft;
				label.style.whiteSpace = WhiteSpace.NoWrap;
				root.Add(label);
			}
			document.enabled = true;
		}
	}
}
